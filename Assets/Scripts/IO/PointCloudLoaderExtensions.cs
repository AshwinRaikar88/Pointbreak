using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using Pointbreak.Core;

namespace Pointbreak.IO
{
    /// <summary>
    /// Extension coroutines for PointCloudLoader — separated to keep the main
    /// loader file focused on point parsing.
    /// </summary>
    public static class PointCloudLoaderExtensions
    {
        /// <summary>
        /// Parses cameras.txt and appends entries into an existing PointCloudData.
        /// Call via:  yield return StartCoroutine(loader.LoadCamerasInto(path, data));
        /// </summary>
        public static IEnumerator LoadCamerasInto(this PointCloudLoader loader,
                                                  string path, PointCloudData data)
        {
            if (!File.Exists(path))
            {
                loader.OnError.Invoke($"cameras.txt not found: {path}");
                yield break;
            }

            data.Cameras.Clear();

            using (var reader = new StreamReader(path, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("#") || line.Trim().Length == 0) continue;

                    var parts = line.Trim().Split(new char[]{' ', '\t'},
                        System.StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 5) continue;

                    var cam = new CameraModel
                    {
                        cameraId   = int.Parse(parts[0]),
                        model      = parts[1],
                        width      = int.Parse(parts[2]),
                        height     = int.Parse(parts[3]),
                        parameters = new float[parts.Length - 4]
                    };
                    for (int i = 0; i < cam.parameters.Length; i++)
                        cam.parameters[i] = float.Parse(parts[4 + i],
                            System.Globalization.CultureInfo.InvariantCulture);

                    data.Cameras.Add(cam);
                }
            }

            yield return null;
        }
    }
}
