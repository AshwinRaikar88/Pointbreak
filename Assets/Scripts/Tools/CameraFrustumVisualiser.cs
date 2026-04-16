using System.Collections.Generic;
using UnityEngine;
using Pointbreak.Core;

namespace Pointbreak.Tools
{
    /// <summary>
    /// Spawns wireframe frustum (pyramid) GameObjects for each loaded COLMAP image,
    /// matching the orange transparent pyramids from the JS editor.
    /// Call Build() after images and cameras are loaded.
    /// </summary>
    public class CameraFrustumVisualiser : MonoBehaviour
    {
        [Header("Appearance")]
        public Color   FrustumColor  = new Color(1f, 0.68f, 0.36f, 0.5f);
        public float   SizeScale     = 0.1f;
        public Material FrustumMaterial;   // assign a transparent material in inspector

        private readonly List<GameObject> _frustums = new List<GameObject>();

        // ---- public API ------------------------------------------------------
        public void Build(PointCloudData data)
        {
            Clear();

            var cameraMap = new Dictionary<int, CameraModel>();
            foreach (var c in data.Cameras) cameraMap[c.cameraId] = c;

            foreach (var img in data.Images)
            {
                if (!cameraMap.TryGetValue(img.cameraId, out var cam)) continue;

                var q   = new Quaternion(-img.qx, -img.qy, -img.qz, img.qw);
                var t   = new Vector3(img.tx, img.ty, img.tz);
                var invT = -(Matrix4x4.Rotate(q).transpose.MultiplyVector(t));

                var go = BuildFrustum(cam);
                go.transform.SetParent(transform, false);
                go.transform.position   = invT;
                go.transform.rotation  = q;
                _frustums.Add(go);
            }
        }

        public void Clear()
        {
            foreach (var g in _frustums) if (g) Destroy(g);
            _frustums.Clear();
        }

        public void UpdateTransform(Matrix4x4 trs)
        {
            // Apply the cumulative TRS so frustums move with the point cloud
            foreach (var g in _frustums)
            {
                if (g == null) continue;
                // Store original pos/rot in userData isn't available in Unity;
                // instead the parent transform handles global TRS.
                // Simpler: move the parent.
            }
            transform.localToWorldMatrix.SetColumn(3, trs.GetColumn(3));
            transform.SetPositionAndRotation(
                new Vector3(trs.m03, trs.m13, trs.m23),
                trs.rotation
            );
        }

        // ---- geometry -------------------------------------------------------
        private GameObject BuildFrustum(CameraModel cam)
        {
            float fx = cam.parameters.Length > 0 ? cam.parameters[0] : 500f;
            float wScale = SizeScale * fx / cam.width;
            float hScale = SizeScale * fx / cam.height;
            float depth  = wScale + hScale;

            // 5 verts: 4 corners + apex
            var vertices = new Vector3[]
            {
                new Vector3(-wScale, -hScale, -depth),
                new Vector3( wScale, -hScale, -depth),
                new Vector3( wScale,  hScale, -depth),
                new Vector3(-wScale,  hScale, -depth),
                Vector3.zero
            };

            var triangles = new int[]
            {
                0,1,4,  1,2,4,  2,3,4,  3,0,4,  // four side faces
                0,2,1,  0,3,2                     // base (two tris)
            };

            var mesh = new Mesh { name = "Frustum" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            var go  = new GameObject("CameraFrustum");
            var mf  = go.AddComponent<MeshFilter>();
            var mr  = go.AddComponent<MeshRenderer>();
            mf.sharedMesh     = mesh;
            mr.sharedMaterial = FrustumMaterial != null
                ? FrustumMaterial
                : CreateFrustumMaterial();

            return go;
        }

        private Material CreateFrustumMaterial()
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = FrustumColor;
            mat.SetFloat("_Mode", 3);   // Transparent
            mat.SetInt("_SrcBlend",  (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend",  (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            return mat;
        }
    }
}
