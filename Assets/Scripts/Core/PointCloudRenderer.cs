using System.Runtime.InteropServices;
using UnityEngine;
using Pointbreak.Core;

namespace Pointbreak.Core
{
    /// <summary>
    /// Renders up to tens of millions of points using a ComputeBuffer + DrawProceduralIndirect.
    /// The GPU shader reads position, colour, and a per-point "visible" flag that is updated
    /// via a secondary ComputeBuffer.  No mesh is created — geometry is synthesised in the
    /// vertex shader as billboarded quads.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    public class PointCloudRenderer : MonoBehaviour
    {
        [Header("Rendering")]
        public Material PointMaterial;          // uses PointCloud.shader
        [Range(0.001f, 1f)]
        public float PointSize    = 0.055f;
        public bool  AttenuateSize = true;      // shrink with distance

        // GPU buffers
        private ComputeBuffer _positionBuffer;
        private ComputeBuffer _colorBuffer;
        private ComputeBuffer _visibleBuffer;   // uint per point: 1 = live, 0 = erased
        private ComputeBuffer _argsBuffer;

        private int   _pointCount;
        private bool  _buffersReady;

        private static readonly int PropPositions  = Shader.PropertyToID("_Positions");
        private static readonly int PropColors     = Shader.PropertyToID("_Colors");
        private static readonly int PropVisible    = Shader.PropertyToID("_Visible");
        private static readonly int PropPointSize  = Shader.PropertyToID("_PointSize");
        private static readonly int PropAttenuate  = Shader.PropertyToID("_Attenuate");
        private static readonly int PropTRS        = Shader.PropertyToID("_TRS");

        // Current cumulative transform applied via shader (avoids moving the data)
        private Matrix4x4 _trs = Matrix4x4.identity;

        // -----------------------------------------------------------------------
        public void Upload(PointCloudData data)
        {
            Release();

            _pointCount = data.Positions.Length;
            if (_pointCount == 0) return;

            // Position buffer (float3)
            _positionBuffer = new ComputeBuffer(_pointCount, sizeof(float) * 3);
            _positionBuffer.SetData(data.Positions);

            // Color buffer (RGBA32 packed as uint)
            uint[] packed = new uint[_pointCount];
            for (int i = 0; i < _pointCount; i++)
            {
                Color32 c = data.Colors[i];
                packed[i] = (uint)c.r | ((uint)c.g << 8) | ((uint)c.b << 16) | ((uint)c.a << 24);
            }
            _colorBuffer = new ComputeBuffer(_pointCount, sizeof(uint));
            _colorBuffer.SetData(packed);

            // Visible buffer (uint, 1 = visible)
            uint[] vis = new uint[_pointCount];
            for (int i = 0; i < _pointCount; i++) vis[i] = data.Deleted[i] ? 0u : 1u;
            _visibleBuffer = new ComputeBuffer(_pointCount, sizeof(uint));
            _visibleBuffer.SetData(vis);

            // Indirect draw args: 6 verts per quad (2 tris), instanceCount = pointCount
            uint[] args = new uint[] { 6, (uint)_pointCount, 0, 0, 0 };
            _argsBuffer = new ComputeBuffer(1, args.Length * sizeof(uint),
                                            ComputeBufferType.IndirectArguments);
            _argsBuffer.SetData(args);

            _buffersReady = true;
            PushShaderProperties();
        }

        /// <summary>
        /// Incrementally marks a range of points as erased/restored on the GPU.
        /// O(N) for the SetData call but avoids re-uploading positions/colours.
        /// For targeted patches pass indices; a full refresh passes null for a bulk update.
        /// </summary>
        public void RefreshVisibility(PointCloudData data, int[] indices = null)
        {
            if (!_buffersReady) return;

            if (indices == null)
            {
                // Full refresh
                uint[] vis = new uint[_pointCount];
                for (int i = 0; i < _pointCount; i++) vis[i] = data.Deleted[i] ? 0u : 1u;
                _visibleBuffer.SetData(vis);
            }
            else
            {
                // Partial — read back, patch, re-upload the minimal slice
                // (For real production code you'd use a ComputeShader for this.)
                uint[] vis = new uint[_pointCount];
                _visibleBuffer.GetData(vis);
                foreach (int idx in indices)
                    if (idx >= 0 && idx < _pointCount)
                        vis[idx] = data.Deleted[idx] ? 0u : 1u;
                _visibleBuffer.SetData(vis);
            }
        }

        public void SetTransform(Matrix4x4 trs)
        {
            _trs = trs;
            if (_buffersReady && PointMaterial != null)
                PointMaterial.SetMatrix(PropTRS, trs);
        }

        public void ResetTransform()
        {
            _trs = Matrix4x4.identity;
            if (_buffersReady && PointMaterial != null)
                PointMaterial.SetMatrix(PropTRS, _trs);
        }

        // -----------------------------------------------------------------------
        private void PushShaderProperties()
        {
            if (PointMaterial == null) return;
            PointMaterial.SetBuffer(PropPositions, _positionBuffer);
            PointMaterial.SetBuffer(PropColors,    _colorBuffer);
            PointMaterial.SetBuffer(PropVisible,   _visibleBuffer);
            PointMaterial.SetFloat (PropPointSize, PointSize);
            PointMaterial.SetInt   (PropAttenuate, AttenuateSize ? 1 : 0);
            PointMaterial.SetMatrix(PropTRS,       _trs);
        }

        private void Update()
        {
            if (!_buffersReady || PointMaterial == null) return;

            // Update live properties each frame
            PointMaterial.SetFloat(PropPointSize, PointSize);

            // DrawProceduralIndirect draws _pointCount billboard quads
            Graphics.DrawProceduralIndirect(
                PointMaterial,
                new Bounds(Vector3.zero, Vector3.one * 10000f),
                MeshTopology.Triangles,
                _argsBuffer,
                0,
                null, null,
                UnityEngine.Rendering.ShadowCastingMode.Off,
                false,
                gameObject.layer);
        }

        private void OnDisable() => Release();

        public void Release()
        {
            _buffersReady = false;
            _positionBuffer?.Release(); _positionBuffer = null;
            _colorBuffer?.Release();    _colorBuffer    = null;
            _visibleBuffer?.Release();  _visibleBuffer  = null;
            _argsBuffer?.Release();     _argsBuffer     = null;
        }

        private void OnDestroy() => Release();
    }
}
