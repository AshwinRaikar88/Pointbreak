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
    public class PointCloudLoader : MonoBehaviour
    {
        [Header("Events")]
        public UnityEvent<float> OnProgress = new UnityEvent<float>();
        public UnityEvent<PointCloudData> OnLoaded = new UnityEvent<PointCloudData>();
        public UnityEvent<string> OnError = new UnityEvent<string>();

        [Header("Budget")]
        public float MsPerFrame = 12f;

        // =========================================================
        // PUBLIC API (RESTORED — fixes your compile errors)
        // =========================================================
        public void LoadPoints3D(string path)
        {
            Debug.Log($"[Loader] Loading points: {path}");
            StartCoroutine(ParsePoints3D(path));
        }

        public void LoadImages(string path, PointCloudData data)
        {
            Debug.Log($"[Loader] Loading images: {path}");
            StartCoroutine(ParseImages(path, data));
        }

        public void LoadCameras(string path, PointCloudData data)
        {
            Debug.Log($"[Loader] Loading cameras: {path}");
            StartCoroutine(ParseCameras(path, data));
        }

        // =========================================================
        // POINTS3D
        // =========================================================
        private IEnumerator ParsePoints3D(string path)
        {
            var data = new PointCloudData();

            if (!File.Exists(path))
            {
                OnError.Invoke($"File not found: {path}");
                yield break;
            }

            long totalBytes = new FileInfo(path).Length;
            long readBytes = 0;
            var timer = System.Diagnostics.Stopwatch.StartNew();

            int count = 0;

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
                        var p = ParsePoint3DLine(line);
                        if (p.HasValue)
                        {
                            data.Points.Add(p.Value);
                            count++;
                        }
                    }

                    // 🔥 LOG every ~10k points
                    if (count % 10000 == 0 && count > 0)
                        Debug.Log($"[Loader] Parsed {count} points");

                    if (timer.ElapsedMilliseconds > MsPerFrame)
                    {
                        OnProgress.Invoke((float)readBytes / totalBytes * 0.9f);
                        timer.Restart();
                        yield return null;
                    }
                }
            }

            Debug.Log($"[Loader] DONE points: {count}");

            data.BuildArrays();
            OnLoaded.Invoke(data);
        }

        private static Point3D? ParsePoint3DLine(string line)
        {
            try
            {
                var parts = SplitWhitespace(line);
                if (parts.Count < 8) return null;

                return new Point3D
                {
                    point3DId = int.Parse(parts[0]),
                    x = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                    y = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
                    z = float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture),
                    r = byte.Parse(parts[4]),
                    g = byte.Parse(parts[5]),
                    b = byte.Parse(parts[6]),
                    error = float.Parse(parts[7], System.Globalization.CultureInfo.InvariantCulture),
                    track = parts.Count > 8 ? string.Join(" ", parts.GetRange(8, parts.Count - 8)) : null
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Loader] Bad point line: {e.Message}");
                return null;
            }
        }

        // =========================================================
        // CAMERAS
        // =========================================================
        private IEnumerator ParseCameras(string path, PointCloudData data)
        {
            if (!File.Exists(path))
            {
                OnError.Invoke($"Cameras file not found: {path}");
                yield break;
            }

            int count = 0;

            using (var reader = new StreamReader(path))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("#") || line.Length == 0) continue;

                    var cam = ParseCameraLine(line);
                    if (cam != null)
                    {
                        data.Cameras.Add(cam);
                        count++;
                    }
                }
            }

            Debug.Log($"[Loader] DONE cameras: {count}");
            yield return null;
        }

        private static CameraModel ParseCameraLine(string line)
        {
            try
            {
                var parts = SplitWhitespace(line);
                if (parts.Count < 5) return null;

                var cam = new CameraModel
                {
                    cameraId = int.Parse(parts[0]),
                    model = parts[1],
                    width = int.Parse(parts[2]),
                    height = int.Parse(parts[3]),
                    parameters = new float[parts.Count - 4]
                };

                for (int i = 0; i < cam.parameters.Length; i++)
                    cam.parameters[i] = float.Parse(parts[4 + i],
                        System.Globalization.CultureInfo.InvariantCulture);

                return cam;
            }
            catch
            {
                return null;
            }
        }

        // =========================================================
        // IMAGES (FIXED CORE BUG)
        // =========================================================
        private IEnumerator ParseImages(string path, PointCloudData data)
        {
            if (!File.Exists(path))
            {
                OnError.Invoke($"Images file not found: {path}");
                yield break;
            }

            long totalBytes = new FileInfo(path).Length;
            long readBytes = 0;

            var timer = System.Diagnostics.Stopwatch.StartNew();

            ImageEntry current = null;
            bool readingPoints2D = false;

            int lineIndex = 0;
            int imageCount = 0;

            Debug.Log("[Loader] Parsing images started...");

            using (var reader = new StreamReader(path, Encoding.UTF8, true, 1 << 20))
            {
                string line;

                while ((line = reader.ReadLine()) != null)
                {
                    lineIndex++;
                    readBytes += line.Length + 1;
                    
                    if (lineIndex % 20 == 0)
                        Debug.Log($"Line {lineIndex}: {line.Substring(0, Mathf.Min(80, line.Length))}");

                    if (line.StartsWith("#"))
                    {
                        data.ImageHeaders.Add(line);
                        continue;
                    }

                    line = line.Trim();
                    if (string.IsNullOrEmpty(line)) continue;

                    // ---- IMAGE LINE ----
                    if (!readingPoints2D)
                    {
                        current = ParseImageLine(line);

                        if (current != null)
                        {
                            data.Images.Add(current);
                            imageCount++;
                            readingPoints2D = true;

                            if (imageCount % 50 == 0)
                                Debug.Log($"[Loader] Parsed images: {imageCount}");
                        }
                        else
                        {
                            Debug.LogWarning($"[Loader] Failed image parse at line {lineIndex}");
                        }
                    }
                    // ---- POINTS2D LINE ----
                    else
                    {
                        if (current != null)
                        {
                            current.points2DRaw = line;
                        }
                        readingPoints2D = false;
                    }

                    // ---- TIME SLICING ----
                    if (timer.ElapsedMilliseconds > MsPerFrame)
                    {
                        float p = (float)readBytes / totalBytes;
                        OnProgress.Invoke(p);

                        Debug.Log($"[Loader] Progress {p:P1} | images={imageCount}");

                        timer.Restart();
                        yield return null;
                    }
                }
            }

            Debug.Log($"[Loader] Images done. Total={data.Images.Count}");

            yield return null;
        }
        private static ImageEntry ParseImageLine(string line)
        {
            try
            {
                var p = SplitWhitespace(line);
                if (p.Count < 10) return null;

                return new ImageEntry
                {
                    imageId = int.Parse(p[0]),
                    qw = float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture),
                    qx = float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture),
                    qy = float.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture),
                    qz = float.Parse(p[4], System.Globalization.CultureInfo.InvariantCulture),
                    tx = float.Parse(p[5], System.Globalization.CultureInfo.InvariantCulture),
                    ty = float.Parse(p[6], System.Globalization.CultureInfo.InvariantCulture),
                    tz = float.Parse(p[7], System.Globalization.CultureInfo.InvariantCulture),
                    cameraId = int.Parse(p[8]),
                    name = p[9]
                };
            }
            catch
            {
                return null;
            }
        }

        // =========================================================
        private static List<string> SplitWhitespace(string s)
        {
            var result = new List<string>();
            int start = -1;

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