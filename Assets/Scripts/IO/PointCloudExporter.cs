using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using Pointbreak.Core;

namespace Pointbreak.IO
{
    /// <summary>
    /// Production-safe exporter for COLMAP text format.
    /// - No coroutine/yield + try/catch conflicts
    /// - Safe file handling
    /// - Maintains cross-file consistency
    /// </summary>
    public class PointCloudExporter : MonoBehaviour
    {
        public UnityEvent<float> OnProgress = new UnityEvent<float>();
        public UnityEvent<string> OnDone = new UnityEvent<string>();
        public UnityEvent<string> OnError = new UnityEvent<string>();

        [Tooltip("Max milliseconds writing per frame.")]
        public float MsPerFrame = 20f;

        // ============================================================
        public void ExportPoints3D(PointCloudData data, Matrix4x4 trs, string path)
            => StartCoroutine(WritePoints3D(data, trs, path));

        public void ExportImages(PointCloudData data, Matrix4x4 trs, string path)
            => StartCoroutine(WriteImages(data, trs, path));

        // ============================================================
        private IEnumerator WritePoints3D(PointCloudData data, Matrix4x4 trs, string path)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var ic = System.Globalization.CultureInfo.InvariantCulture;

            // Build live index list
            var liveIndices = new List<int>(data.Points.Count);
            for (int i = 0; i < data.Deleted.Length; i++)
                if (!data.Deleted[i]) liveIndices.Add(i);

            int total = liveIndices.Count;

            StreamWriter writer = null;

            // ---- SAFE FILE OPEN ----
            try
            {
                writer = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20);

                // Write header
                for (int h = 0; h < data.HeaderLines.Count - 1; h++)
                    writer.WriteLine(data.HeaderLines[h]);

                if (data.HeaderLines.Count > 0)
                {
                    string last = data.HeaderLines[data.HeaderLines.Count - 1];
                    last = System.Text.RegularExpressions.Regex.Replace(
                        last, @"Number of points: \d+", $"Number of points: {total}");
                    writer.WriteLine(last);
                }
            }
            catch (System.Exception ex)
            {
                OnError.Invoke($"points3D export failed: {ex.Message}");
                yield break;
            }

            // ---- WRITE LOOP (YIELD SAFE) ----
            for (int li = 0; li < total; li++)
            {
                int i = liveIndices[li];
                var pt = data.Points[i];

                Vector3 wp = trs.MultiplyPoint3x4(new Vector3(pt.x, pt.y, pt.z));

                writer.WriteLine(
                    $"{pt.point3DId} " +
                    $"{wp.x.ToString("F16", ic)} " +
                    $"{wp.y.ToString("F16", ic)} " +
                    $"{wp.z.ToString("F16", ic)} " +
                    $"{pt.r} {pt.g} {pt.b} " +
                    $"{pt.error.ToString("F16", ic)} " +
                    $"{pt.track}"
                );

                if (timer.ElapsedMilliseconds > MsPerFrame)
                {
                    OnProgress.Invoke((float)(li + 1) / total);
                    timer.Restart();
                    yield return null;
                }
            }

            writer?.Close();

            OnProgress.Invoke(1f);
            OnDone.Invoke(path);
        }

        // ============================================================
        private IEnumerator WriteImages(PointCloudData data, Matrix4x4 trs, string path)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var ic = System.Globalization.CultureInfo.InvariantCulture;

            // Build surviving ID set
            var survivingIds = new HashSet<int>(data.Points.Count);
            for (int i = 0; i < data.Points.Count; i++)
                if (!data.Deleted[i])
                    survivingIds.Add(data.Points[i].point3DId);

            StreamWriter writer = null;

            // ---- SAFE FILE OPEN ----
            try
            {
                writer = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20);

                foreach (var h in data.ImageHeaders)
                    writer.WriteLine(h);
            }
            catch (System.Exception ex)
            {
                OnError.Invoke($"images export failed: {ex.Message}");
                yield break;
            }

            int total = data.Images.Count;

            // ---- WRITE LOOP (YIELD SAFE) ----
            for (int i = 0; i < total; i++)
            {
                var img = data.Images[i];

                Quaternion q = new Quaternion(img.qx, img.qy, img.qz, img.qw);
                Vector3 t = new Vector3(img.tx, img.ty, img.tz);

                Matrix4x4 R = Matrix4x4.Rotate(q);
                Vector3 cp = -(R.transpose.MultiplyVector(t));

                Vector3 newCp = trs.MultiplyPoint3x4(cp);
                Quaternion qNew = Quaternion.Normalize(trs.rotation * q);

                Matrix4x4 Rnew = Matrix4x4.Rotate(qNew);
                Vector3 tNew = -(Rnew.MultiplyVector(newCp));

                writer.WriteLine(
                    $"{img.imageId} " +
                    $"{qNew.w.ToString("F16", ic)} " +
                    $"{qNew.x.ToString("F16", ic)} " +
                    $"{qNew.y.ToString("F16", ic)} " +
                    $"{qNew.z.ToString("F16", ic)} " +
                    $"{tNew.x.ToString("F16", ic)} " +
                    $"{tNew.y.ToString("F16", ic)} " +
                    $"{tNew.z.ToString("F16", ic)} " +
                    $"{img.cameraId} {img.name}"
                );

                writer.WriteLine(PatchPoints2D(img.points2DRaw, survivingIds));

                if (timer.ElapsedMilliseconds > MsPerFrame)
                {
                    OnProgress.Invoke((float)(i + 1) / total);
                    timer.Restart();
                    yield return null;
                }
            }

            writer?.Close();

            OnProgress.Invoke(1f);
            OnDone.Invoke(path);
        }

        // ============================================================
        private static string PatchPoints2D(string raw, HashSet<int> survivingIds)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            var tokens = raw.Split(new char[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);

            if (tokens.Length % 3 != 0)
                return raw;

            var sb = new StringBuilder(raw.Length);

            for (int t = 0; t < tokens.Length; t += 3)
            {
                if (t > 0) sb.Append(' ');

                sb.Append(tokens[t]);
                sb.Append(' ');
                sb.Append(tokens[t + 1]);
                sb.Append(' ');

                if (int.TryParse(tokens[t + 2], out int id))
                {
                    if (id != -1 && !survivingIds.Contains(id))
                        sb.Append(-1);
                    else
                        sb.Append(tokens[t + 2]);
                }
                else
                {
                    sb.Append(tokens[t + 2]);
                }
            }

            return sb.ToString();
        }
    }
}
