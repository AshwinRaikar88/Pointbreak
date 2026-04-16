using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pointbreak.Core
{
    /// <summary>
    /// Represents a single 3D point with colour and COLMAP metadata.
    /// </summary>
    [Serializable]
    public struct Point3D
    {
        public int    point3DId;
        public float  x, y, z;
        public byte   r, g, b;
        public float  error;
        public string track;   // raw COLMAP track string preserved verbatim

        public Vector3 Position => new Vector3(x, y, z);
        public Color32 Color32  => new Color32(r, g, b, 255);
    }

    /// <summary>
    /// Represents a COLMAP camera model entry.
    /// </summary>
    [Serializable]
    public class CameraModel
    {
        public int    cameraId;
        public string model;
        public int    width, height;
        public float[] parameters;   // fx, fy, cx, cy …
    }

    /// <summary>
    /// Represents a COLMAP image entry.
    /// </summary>
    [Serializable]
    public class ImageEntry
    {
        public int    imageId;
        public float  qw, qx, qy, qz;   // rotation quaternion
        public float  tx, ty, tz;        // translation
        public int    cameraId;
        public string name;
        public string points2DRaw;       // preserved verbatim for round-trip export
    }

    /// <summary>
    /// Central container for all loaded data.  Passed by reference everywhere.
    /// </summary>
    public class PointCloudData
    {
        // --- raw parsed data --------------------------------------------------
        public List<Point3D>    Points       = new List<Point3D>();
        public List<string>     HeaderLines  = new List<string>();   // points3D header
        public List<CameraModel>Cameras      = new List<CameraModel>();
        public List<ImageEntry> Images       = new List<ImageEntry>();
        public List<string>     ImageHeaders = new List<string>();   // images.txt header

        // --- GPU buffers ------------------------------------------------------
        // Positions and colours are mirrored into ComputeBuffers for the shader.
        // The shader reads a per-point "deleted" flag from the colour alpha channel
        // (alpha == 0 means deleted / hidden).
        public Vector3[] Positions;
        public Color32[] Colors;     // alpha 0 = erased, 255 = live
        public bool[]    Deleted;    // CPU mirror for serialisation

        // --- state ------------------------------------------------------------
        public bool IsLoaded  => Points.Count > 0;
        public int  LiveCount { get {
            int n = 0;
            if (Deleted == null) return 0;
            foreach (var d in Deleted) if (!d) n++;
            return n;
        }}

        public void BuildArrays()
        {
            int n = Points.Count;
            Positions = new Vector3[n];
            Colors    = new Color32[n];
            Deleted   = new bool[n];

            for (int i = 0; i < n; i++)
            {
                var p = Points[i];
                Positions[i] = new Vector3(p.x, p.y, p.z);
                Colors[i]    = new Color32(p.r, p.g, p.b, 255);
                Deleted[i]   = false;
            }
        }

        /// <summary>Returns a bounding box over all (non-deleted) points.</summary>
        public Bounds ComputeBounds(bool liveOnly = false)
        {
            if (Positions == null || Positions.Length == 0)
                return new Bounds(Vector3.zero, Vector3.one);

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int i = 0; i < Positions.Length; i++)
            {
                if (liveOnly && (Deleted == null || Deleted[i])) continue;
                Vector3 p = Positions[i];
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }
    }
}
