using UnityEngine;
using Pointbreak.Core;
using Pointbreak.Undo;

namespace Pointbreak.Tools
{
    /// <summary>
    /// Moveable, rotatable OBB crop volume.
    ///
    /// The visual is owned by the GameObject's own Transform + your wireframe
    /// MeshRenderer — no GL, no extra material needed.
    ///
    /// COORDINATE SPACE
    /// _data.Positions[] are in raw data space. TransformTool applies a TRS on
    /// the GPU so the cloud appears transformed, but the CPU array never moves.
    /// To test whether a rendered point is inside the box we must work in a
    /// common space. We do this by composing the two inverses:
    ///
    ///   combined = inverse(pointCloudTRS) * boxWorldToLocal
    ///
    /// Applying this to each raw position gives the position in the box's local
    /// space, and the test is the standard ±0.5 unit-cube check.
    /// </summary>
    public class BoxCropTool : MonoBehaviour
    {
        [Header("References")]
        public TransformTool TransformTool;  // assign in Inspector

        // ---- public read-only accessors (for label readouts) -----------------
        public Vector3 BoxPosition => transform.position;
        public Vector3 BoxSize     => transform.localScale;
        public Vector3 BoxRotation => transform.eulerAngles;

        // ---- convenience setters called from UI sliders ----------------------
        public void SetPositionX(float v) { var p = transform.position;   p.x = v;                    transform.position   = p; }
        public void SetPositionY(float v) { var p = transform.position;   p.y = v;                    transform.position   = p; }
        public void SetPositionZ(float v) { var p = transform.position;   p.z = v;                    transform.position   = p; }

        public void SetSizeX(float v) { var s = transform.localScale;  s.x = Mathf.Max(0.01f, v); transform.localScale  = s; }
        public void SetSizeY(float v) { var s = transform.localScale;  s.y = Mathf.Max(0.01f, v); transform.localScale  = s; }
        public void SetSizeZ(float v) { var s = transform.localScale;  s.z = Mathf.Max(0.01f, v); transform.localScale  = s; }

        public void SetRotationX(float v) { var e = transform.eulerAngles; e.x = v;                transform.eulerAngles = e; }
        public void SetRotationY(float v) { var e = transform.eulerAngles; e.y = v;                transform.eulerAngles = e; }
        public void SetRotationZ(float v) { var e = transform.eulerAngles; e.z = v;                transform.eulerAngles = e; }

        // ---- erase / restore -------------------------------------------------
        public void EraseInsideBox(PointCloudData data, PointCloudRenderer renderer)
        {
            if (data == null || data.Positions == null) return;
            var indices = CollectInside(data, mustBeAlive: true);
            if (indices.Count == 0) return;
            UndoManager.Instance.Do(new EraseCommand(data, renderer, indices.ToArray(), deleteValue: true));
        }

        public void RestoreInsideBox(PointCloudData data, PointCloudRenderer renderer)
        {
            if (data == null || data.Positions == null) return;
            var indices = CollectInside(data, mustBeAlive: false);
            if (indices.Count == 0) return;
            UndoManager.Instance.Do(new EraseCommand(data, renderer, indices.ToArray(), deleteValue: false));
        }

        // ---- OBB containment test -------------------------------------------
        private System.Collections.Generic.List<int> CollectInside(
            PointCloudData data, bool mustBeAlive)
        {
            var result = new System.Collections.Generic.List<int>();

            // Box's world-to-local matrix (accounts for box position/rotation/scale)
            Matrix4x4 boxW2L = transform.worldToLocalMatrix;

            // Point cloud TRS applied by the shader — we need its inverse so we
            // can map raw data positions into world space before testing the box.
            Matrix4x4 pcTRS  = TransformTool != null
                               ? TransformTool.CurrentTRS
                               : Matrix4x4.identity;

            // Combined: raw data space → world space (via pcTRS) → box local space
            // = boxW2L * pcTRS
            Matrix4x4 combined = boxW2L * pcTRS;

            for (int i = 0; i < data.Positions.Length; i++)
            {
                if ( mustBeAlive &&  data.Deleted[i]) continue;
                if (!mustBeAlive && !data.Deleted[i]) continue;

                // Raw position → box local space in one multiply
                Vector3 local = combined.MultiplyPoint3x4(data.Positions[i]);

                if (local.x >= -0.5f && local.x <= 0.5f &&
                    local.y >= -0.5f && local.y <= 0.5f &&
                    local.z >= -0.5f && local.z <= 0.5f)
                {
                    result.Add(i);
                }
            }

            return result;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Gizmos.color  = new Color(0.3f, 0.85f, 1f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            Gizmos.color  = new Color(0.3f, 0.85f, 1f, 0.04f);
            Gizmos.DrawCube(Vector3.zero, Vector3.one);
            Gizmos.matrix = Matrix4x4.identity;
        }
#endif
    }
}
