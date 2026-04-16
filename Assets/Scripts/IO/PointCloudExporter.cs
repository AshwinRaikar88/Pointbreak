using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using Pointbreak.Core;

namespace Pointbreak.IO
{
    public class PointCloudExporter : MonoBehaviour
    {
        public UnityEvent<float>  OnProgress = new UnityEvent<float>();
        public UnityEvent<string> OnDone     = new UnityEvent<string>();
        public UnityEvent<string> OnError    = new UnityEvent<string>();

        public float MsPerFrame = 20f;

        public void ExportPoints3D(PointCloudData data, Matrix4x4 trs, string outputPath)
            => StartCoroutine(WritePoints3D(data, trs, outputPath));

        public void ExportImages(PointCloudData data, Matrix4x4 trs, string outputPath)
            => StartCoroutine(WriteImages(data, trs, outputPath));

        // ============================================================
        private IEnumerator WritePoints3D(PointCloudData data, Matrix4x4 trs, string path)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var ic = System.Globalization.CultureInfo.InvariantCulture;

            var liveIndices = new System.Collections.Generic.List<int>(data.Points.Count);
            for (int i = 0; i < data.Deleted.Length; i++)
                if (!data.Deleted[i]) liveIndices.Add(i);

            int total = liveIndices.Count;

            StreamWriter writer = null;

            // ✅ ONLY file opening in try-catch
            try
            {
                writer = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20);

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
                OnError.Invoke(ex.Message);
                yield break;
            }

            // ✅ LOOP OUTSIDE try-catch
            for (int li = 0; li < liveIndices.Count; li++)
            {
                int i = liveIndices[li];
                var pt = data.Points[i];

                Vector4 wp = trs * new Vector4(pt.x, pt.y, pt.z, 1f);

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
                    OnProgress.Invoke((float)li / total);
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
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            var timer = System.Diagnostics.Stopwatch.StartNew();

            StreamWriter writer = null;

            try
            {
                writer = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 20);

                foreach (var h in data.ImageHeaders)
                    writer.WriteLine(h);
            }
            catch (System.Exception ex)
            {
                OnError.Invoke(ex.Message);
                yield break;
            }

            int total = data.Images.Count;

            // ✅ LOOP OUTSIDE try
            for (int i = 0; i < total; i++)
            {
                var img = data.Images[i];

                Quaternion q = new Quaternion(img.qx, img.qy, img.qz, img.qw);
                Vector3 t = new Vector3(img.tx, img.ty, img.tz);

                Matrix4x4 R = Matrix4x4.Rotate(q);
                Vector3 cp = -(R.transpose.MultiplyVector(t));

                Vector3 newCp = trs.MultiplyPoint3x4(cp);

                Quaternion qNew = trs.rotation * q;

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

                writer.WriteLine(img.points2DRaw ?? "");

                if (timer.ElapsedMilliseconds > MsPerFrame)
                {
                    OnProgress.Invoke((float)i / total);
                    timer.Restart();
                    yield return null;
                }
            }

            writer?.Close();

            OnProgress.Invoke(1f);
            OnDone.Invoke(path);
        }
    }
}