using System;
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
    /// Parses COLMAP points3D.txt, cameras.txt, and images.txt.
    /// All file reads are streamed line-by-line to avoid large GC pressure.
    /// Heavy parsing is split across frames via a coroutine with a time budget.
    /// </summary>
    public class PointCloudLoader : MonoBehaviour
    {
        [Header("Events")]
        public UnityEvent<float>         OnProgress    = new UnityEvent<float>();
        public UnityEvent<PointCloudData> OnLoaded     = new UnityEvent<PointCloudData>();
        public UnityEvent<string>        OnError       = new UnityEvent<string>();

        [Header("Budget")]
        [Tooltip("Max milliseconds spent parsing per frame.")]
        public float MsPerFrame = 12f;

        // -----------------------------------------------------------------------
        public void LoadPoints3D(string path)         => StartCoroutine(ParsePoints3D(path));
        public void LoadCameras(string path)          => StartCoroutine(ParseCameras(path, null));
        public void LoadImages(string path, PointCloudData data) => StartCoroutine(ParseImages(path, data));

        // -----------------------------------------------------------------------
        private IEnumerator ParsePoints3D(string path)
        {
            var data = new PointCloudData();

            if (!File.Exists(path))
            {
                OnError.Invoke($"File not found: {path}");
                yield break;
            }

            long totalBytes = new FileInfo(path).Length;
            long readBytes  = 0;
            var  timer      = System.Diagnostics.Stopwatch.StartNew();

            using (var reader = new StreamReader(path, Encoding.UTF8, true, 1 << 20))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    readBytes += line.Length + 1;

                    if (line.StartsWith("#"))
                    {
                        data.HeaderLines.Add(line);
                    }
                    else
                    {
                        line = line.Trim();
                        if (line.Length == 0) continue;

                        var p = ParsePoint3DLine(line);
                        if (p.HasValue) data.Points.Add(p.Value);
                    }

                    if (timer.ElapsedMilliseconds > MsPerFrame)
                    {
                        OnProgress.Invoke((float)readBytes / totalBytes * 0.9f);
                        timer.Restart();
                        yield return null;
                    }
                }
            }

            data.BuildArrays();
            OnProgress.Invoke(1f);
            OnLoaded.Invoke(data);
        }

        private static Point3D? ParsePoint3DLine(string line)
        {
            // Format: POINT3D_ID X Y Z R G B ERROR [TRACK...]
            try
            {
                // Fast manual split — avoids string.Split allocation overhead
                var parts = SplitWhitespace(line);
                if (parts.Count < 8) return null;

                var pt = new Point3D
                {
                    point3DId = int.Parse(parts[0]),
                    x         = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                    y         = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
                    z         = float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture),
                    r         = byte.Parse(parts[4]),
                    g         = byte.Parse(parts[5]),
                    b         = byte.Parse(parts[6]),
                    error     = float.Parse(parts[7], System.Globalization.CultureInfo.InvariantCulture),
                };

                if (parts.Count > 8)
                {
                    var sb = new StringBuilder();
                    for (int i = 8; i < parts.Count; i++)
                    {
                        if (i > 8) sb.Append(' ');
                        sb.Append(parts[i]);
                    }
                    pt.track = sb.ToString();
                }

                return pt;
            }
            catch { return null; }
        }

        // -----------------------------------------------------------------------
        private IEnumerator ParseCameras(string path, PointCloudData data)
        {
            if (!File.Exists(path))
            {
                OnError.Invoke($"Cameras file not found: {path}");
                yield break;
            }

            if (data == null) data = new PointCloudData();

            using (var reader = new StreamReader(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("#") || line.Trim().Length == 0) continue;
                    var cam = ParseCameraLine(line);
                    if (cam != null) data.Cameras.Add(cam);
                }
            }

            yield return null;
        }

        private static CameraModel ParseCameraLine(string line)
        {
            try
            {
                var parts = SplitWhitespace(line.Trim());
                if (parts.Count < 5) return null;

                var cam = new CameraModel
                {
                    cameraId   = int.Parse(parts[0]),
                    model      = parts[1],
                    width      = int.Parse(parts[2]),
                    height     = int.Parse(parts[3]),
                    parameters = new float[parts.Count - 4]
                };
                for (int i = 0; i < cam.parameters.Length; i++)
                    cam.parameters[i] = float.Parse(parts[4 + i],
                        System.Globalization.CultureInfo.InvariantCulture);
                return cam;
            }
            catch { return null; }
        }

        // -----------------------------------------------------------------------
        private IEnumerator ParseImages(string path, PointCloudData data)
        {
            if (!File.Exists(path))
            {
                OnError.Invoke($"Images file not found: {path}");
                yield break;
            }

            long totalBytes = new FileInfo(path).Length;
            long readBytes  = 0;
            var  timer      = System.Diagnostics.Stopwatch.StartNew();
            bool expectPoints2D = false;
            ImageEntry current  = null;

            using (var reader = new StreamReader(path, Encoding.UTF8, true, 1 << 20))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    readBytes += line.Length + 1;

                    if (line.StartsWith("#"))
                    {
                        data.ImageHeaders.Add(line);
                        continue;
                    }

                    line = line.Trim();
                    if (line.Length == 0) continue;

                    if (!expectPoints2D)
                    {
                        current = ParseImageLine(line);
                        if (current != null)
                        {
                            data.Images.Add(current);
                            expectPoints2D = true;
                        }
                    }
                    else
                    {
                        // This line is the POINTS2D row for the previous image
                        if (current != null) current.points2DRaw = line;
                        expectPoints2D = false;
                    }

                    if (timer.ElapsedMilliseconds > MsPerFrame)
                    {
                        OnProgress.Invoke((float)readBytes / totalBytes);
                        timer.Restart();
                        yield return null;
                    }
                }
            }

            yield return null;
        }

        private static ImageEntry ParseImageLine(string line)
        {
            try
            {
                var parts = SplitWhitespace(line);
                if (parts.Count < 10) return null;

                var img = new ImageEntry
                {
                    imageId  = int.Parse(parts[0]),
                    qw       = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                    qx       = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
                    qy       = float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture),
                    qz       = float.Parse(parts[4], System.Globalization.CultureInfo.InvariantCulture),
                    tx       = float.Parse(parts[5], System.Globalization.CultureInfo.InvariantCulture),
                    ty       = float.Parse(parts[6], System.Globalization.CultureInfo.InvariantCulture),
                    tz       = float.Parse(parts[7], System.Globalization.CultureInfo.InvariantCulture),
                    cameraId = int.Parse(parts[8]),
                    name     = parts[9]
                };
                return img;
            }
            catch { return null; }
        }

        // -----------------------------------------------------------------------
        /// <summary>Allocation-minimised whitespace splitter.</summary>
        private static List<string> SplitWhitespace(string s)
        {
            var result = new List<string>();
            int start  = -1;
            for (int i = 0; i <= s.Length; i++)
            {
                bool ws = i == s.Length || s[i] == ' ' || s[i] == '\t';
                if (!ws && start < 0) start = i;
                else if (ws && start >= 0)
                {
                    result.Add(s.Substring(start, i - start));
                    start = -1;
                }
            }
            return result;
        }
    }
}
