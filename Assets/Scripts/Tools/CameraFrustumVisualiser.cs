using System.Collections.Generic;
using UnityEngine;
using Pointbreak.Core;

namespace Pointbreak.Tools
{
    public class CameraFrustumVisualiser : MonoBehaviour
    {
        [Header("Appearance")]
        public Color FrustumColor = new Color(1f, 0.68f, 0.36f, 0.5f);
        public float SizeScale = 1f;
        public Material FrustumMaterial;

        private readonly List<GameObject> _frustums = new List<GameObject>();

        // Store original COLMAP poses (IMPORTANT)
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Quaternion> _rotations = new List<Quaternion>();

        // ---- public API ------------------------------------------------------

        public void Build(PointCloudData data)
        {
            Clear();

            var cameraMap = new Dictionary<int, CameraModel>();
            foreach (var c in data.Cameras)
                cameraMap[c.cameraId] = c;

            foreach (var img in data.Images)
            {
                if (!cameraMap.TryGetValue(img.cameraId, out var cam))
                    continue;

                Quaternion q = new Quaternion(img.qx, img.qy, img.qz, img.qw);

                Vector3 t = new Vector3(img.tx, img.ty, img.tz);

                Matrix4x4 R = Matrix4x4.Rotate(q);
                Vector3 worldPos = -R.transpose.MultiplyVector(t);

                Quaternion worldRot = Quaternion.Inverse(q);

                var go = BuildFrustum(cam);
                go.transform.SetParent(transform, false);
                go.transform.position = worldPos;
                go.transform.rotation = worldRot;

                _frustums.Add(go);
            }

            Debug.Log($"[Frustum] Built {_frustums.Count} cameras");
        }

        public void Clear()
        {
            foreach (var g in _frustums)
                if (g) Destroy(g);

            _frustums.Clear();
            _positions.Clear();
            _rotations.Clear();
        }

        /// <summary>
        /// Apply TransformTool TRS (same as point cloud)
        /// </summary>
        public void UpdateTransform(Matrix4x4 trs)
        {
            for (int i = 0; i < _frustums.Count; i++)
            {
                var g = _frustums[i];
                if (g == null) continue;

                g.transform.position = trs.MultiplyPoint3x4(_positions[i]);
                g.transform.rotation = trs.rotation * _rotations[i];
            }
        }

        // ---- geometry --------------------------------------------------------

        private GameObject BuildFrustum(CameraModel cam)
        {
            float fx = cam.parameters.Length > 0 ? cam.parameters[0] : 500f;

            float w = (float)cam.width;
            float h = (float)cam.height;

            // More stable scaling
            float aspect = w / h;
            float depth = SizeScale;
            float height = depth;
            float width = height * aspect;

            var vertices = new Vector3[]
            {
                new Vector3(-width, -height, -depth),
                new Vector3( width, -height, -depth),
                new Vector3( width,  height, -depth),
                new Vector3(-width,  height, -depth),
                Vector3.zero
            };

            var triangles = new int[]
            {
                0,1,4, 1,2,4, 2,3,4, 3,0,4,
                0,2,1, 0,3,2
            };

            var mesh = new Mesh { name = "Frustum" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            var go = new GameObject("CameraFrustum");

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();

            mf.sharedMesh = mesh;
            mr.sharedMaterial = FrustumMaterial != null
                ? FrustumMaterial
                : CreateFrustumMaterial();

            return go;
        }

        private Material CreateFrustumMaterial()
        {
            var mat = new Material(Shader.Find("Unlit/Color"));
            mat.color = FrustumColor;
            return mat;
        }

        // ---- coordinate conversion ------------------------------------------

        private static Vector3 ColmapToUnity(Vector3 p)
        {
            return new Vector3(p.x, -p.y, p.z);
        }

        private static Quaternion ColmapToUnity(Quaternion q)
        {
            // Correct handedness conversion
            return new Quaternion(q.x, -q.y, q.z, -q.w);
        }
    }
}