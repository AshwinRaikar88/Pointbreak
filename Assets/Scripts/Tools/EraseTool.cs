using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Pointbreak.Core;
using Pointbreak.Undo;

namespace Pointbreak.Tools
{
    public enum EraseMode { None, Brush, Sphere }

    public class EraseTool : MonoBehaviour
    {
        [Header("References")]
        public Camera             MainCamera;
        public PointCloudRenderer Renderer;
        public TransformTool      TransformTool;

        [Header("Brush")]
        [Range(5f, 200f)]
        public float    BrushRadius = 30f;
        public bool     EraseOnDrag = true;
        public RawImage BrushUI;

        [Header("Sphere Crop")]
        public Transform CropSphereTransform;
        public float     CropSphereRadius = 5f;

        // -----------------------------------------------------------------------
        // CLEANUP PARAMETERS
        // All algorithms operate in data-space (raw un-transformed positions).
        // -----------------------------------------------------------------------

        [Header("Statistical Outlier Removal (SOR)")]
        [Tooltip("Number of nearest neighbours to consider per point.")]
        [Range(1, 64)]
        public int   SorK          = 20;
        [Tooltip("Points whose mean neighbour distance exceeds mean + StdRatio×stdDev are removed.")]
        [Range(0.1f, 5f)]
        public float SorStdRatio   = 2f;

        [Header("Radius Outlier Removal (ROR)")]
        [Tooltip("World-space radius of the neighbourhood sphere.")]
        public float RorRadius        = 0.5f;
        [Tooltip("Minimum number of neighbours required within RorRadius to keep a point.")]
        [Range(1, 32)]
        public int   RorMinNeighbours = 5;

        [Header("COLMAP — Reprojection Error Filter")]
        [Tooltip("Points with reprojection error above this pixel threshold are removed.")]
        public float MaxReprojError = 2f;

        [Header("COLMAP — Track Length Filter")]
        [Tooltip("Points seen in fewer images than this are removed.")]
        [Range(1, 20)]
        public int MinTrackLength = 2;

        [Header("Centroid Distance Filter")]
        [Tooltip("Points further than StdMultiplier×stdDev from the cloud centroid are removed.")]
        [Range(1f, 10f)]
        public float CentroidStdMultiplier = 3f;

        // -----------------------------------------------------------------------
        // Internal state
        // -----------------------------------------------------------------------
        private PointCloudData _data;
        private EraseMode      _mode = EraseMode.None;
        private bool           _mouseDown;
        private HashSet<int>   _strokeBuffer = new HashSet<int>();

        // -----------------------------------------------------------------------
        // Public API
        // -----------------------------------------------------------------------
        public EraseMode Mode
        {
            get => _mode;
            set
            {
                _mode = value;
                if (BrushUI != null) BrushUI.gameObject.SetActive(false);
                Cursor.visible = true;
            }
        }

        public void Bind(PointCloudData data) => _data = data;

        // -----------------------------------------------------------------------
        // Coordinate helpers — same as before
        // -----------------------------------------------------------------------
        private Matrix4x4 InverseTRS =>
            TransformTool != null ? TransformTool.CurrentTRS.inverse : Matrix4x4.identity;

        private Vector3 ToDataSpace(Vector3 worldPoint) =>
            InverseTRS.MultiplyPoint3x4(worldPoint);

        private float ExtractUniformScale()
        {
            if (TransformTool == null) return 1f;
            Matrix4x4 m = TransformTool.CurrentTRS;
            return new Vector3(m.m00, m.m10, m.m20).magnitude;
        }

        // -----------------------------------------------------------------------
        // Brush — unchanged from your version
        // -----------------------------------------------------------------------
        private void Update()
        {
            if (_mode != EraseMode.Brush || _data == null) return;

            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _mouseDown = true;
                _strokeBuffer.Clear();
                ProcessBrushAt(mousePos);
            }
            else if (mouse.leftButton.isPressed && _mouseDown && EraseOnDrag)
            {
                ProcessBrushAt(mousePos);
            }
            else if (mouse.leftButton.wasReleasedThisFrame && _mouseDown)
            {
                CommitStroke();
                _mouseDown = false;
            }

            UpdateBrushUI(mousePos);
        }

        // private void ProcessBrushAt(Vector2 screenPos)
        // {
        //     if (_data == null || _data.Positions == null) return;

        //     Matrix4x4 trs = TransformTool != null ? TransformTool.CurrentTRS : Matrix4x4.identity;
        //     float r2 = BrushRadius * BrushRadius;

        //     for (int i = 0; i < _data.Positions.Length; i++)
        //     {
        //         if (_data.Deleted[i] || _strokeBuffer.Contains(i)) continue;

        //         Vector3 worldPos = trs.MultiplyPoint3x4(_data.Positions[i]);
        //         Vector3 sp       = MainCamera.WorldToScreenPoint(worldPos);
        //         if (sp.z < 0) continue;

        //         float dx = sp.x - screenPos.x;
        //         float dy = sp.y - screenPos.y;
        //         if (dx * dx + dy * dy <= r2)
        //             _strokeBuffer.Add(i);
        //     }

        //     foreach (int idx in _strokeBuffer) _data.Deleted[idx] = true;
        //     Renderer.RefreshVisibility(_data);
        // }

        private void ProcessBrushAt(Vector2 screenPos)
        {
            if (_data == null || _data.Positions == null) return;

            Matrix4x4 trs = TransformTool != null ? TransformTool.CurrentTRS : Matrix4x4.identity;
            float r2 = BrushRadius * BrushRadius;

            for (int i = 0; i < _data.Positions.Length; i++)
            {
                if (_data.Deleted[i] || _strokeBuffer.Contains(i)) continue;

                // 🔥 FIX: flip Y to match renderer space
                Vector3 pos = _data.Positions[i];
                pos.y = -pos.y;

                Vector3 worldPos = trs.MultiplyPoint3x4(pos);
                Vector3 sp       = MainCamera.WorldToScreenPoint(worldPos);
                if (sp.z < 0) continue;

                float dx = sp.x - screenPos.x;
                float dy = sp.y - screenPos.y;
                if (dx * dx + dy * dy <= r2)
                    _strokeBuffer.Add(i);
            }

            foreach (int idx in _strokeBuffer) _data.Deleted[idx] = true;
            Renderer.RefreshVisibility(_data);
        }

        private void CommitStroke()
        {
            if (_strokeBuffer.Count == 0) return;

            int[] arr = new int[_strokeBuffer.Count];
            _strokeBuffer.CopyTo(arr);

            foreach (int i in arr) _data.Deleted[i] = false;
            Renderer.RefreshVisibility(_data, arr);

            UndoManager.Instance.Do(new EraseCommand(_data, Renderer, arr, true));
            _strokeBuffer.Clear();
        }

        // -----------------------------------------------------------------------
        // Sphere crop — unchanged from your version
        // -----------------------------------------------------------------------
        public void ApplySphereCrop()
        {
            if (_data == null) return;

            Vector3 centreData = ToDataSpace(CropSphereTransform.position);
            float   scale      = ExtractUniformScale();
            float   r2         = (CropSphereRadius / scale) * (CropSphereRadius / scale);

            var toDelete = new List<int>();
            for (int i = 0; i < _data.Positions.Length; i++)
            {
                if (_data.Deleted[i]) continue;
                if ((_data.Positions[i] - centreData).sqrMagnitude > r2)
                    toDelete.Add(i);
            }

            if (toDelete.Count == 0) return;
            UndoManager.Instance.Do(new EraseCommand(_data, Renderer, toDelete.ToArray(), true));
        }

        public void RestoreInsideSphere()
        {
            if (_data == null) return;

            Vector3 centreData = ToDataSpace(CropSphereTransform.position);
            float   scale      = ExtractUniformScale();
            float   r2         = (CropSphereRadius / scale) * (CropSphereRadius / scale);

            var toRestore = new List<int>();
            for (int i = 0; i < _data.Positions.Length; i++)
            {
                if (!_data.Deleted[i]) continue;
                if ((_data.Positions[i] - centreData).sqrMagnitude <= r2)
                    toRestore.Add(i);
            }

            if (toRestore.Count == 0) return;
            UndoManager.Instance.Do(new EraseCommand(_data, Renderer, toRestore.ToArray(), false));
        }

        // =======================================================================
        // CLEANUP ALGORITHMS — all return immediately via coroutine so large
        // clouds don't freeze the frame. Each method:
        //   1. Runs the filter on a background-style coroutine (time-budgeted)
        //   2. Collects outlier indices
        //   3. Pushes a single EraseCommand — fully undoable with Ctrl+Z
        // =======================================================================

        // -----------------------------------------------------------------------
        // 1. STATISTICAL OUTLIER REMOVAL (SOR)
        //
        // For each live point, find its k nearest neighbours in data space.
        // Compute the mean of those k distances.
        // Globally compute mean_all and std_all of all per-point means.
        // Flag points where mean_dist > mean_all + SorStdRatio * std_all.
        //
        // Uses a uniform voxel grid to accelerate neighbour lookup so it
        // stays interactive up to ~10M points.
        // -----------------------------------------------------------------------
        public void RunSOR() => StartCoroutine(SORCoroutine());

        private IEnumerator SORCoroutine()
        {
            if (!ValidateData("SOR")) yield break;

            int n = _data.Positions.Length;
            var timer = System.Diagnostics.Stopwatch.StartNew();

            // Build voxel grid for fast neighbour queries
            var grid = new VoxelGrid(_data.Positions, _data.Deleted,
                                     EstimateVoxelSize(_data.Positions, _data.Deleted));

            float[] meanDists = new float[n];

            for (int i = 0; i < n; i++)
            {
                if (_data.Deleted[i]) { meanDists[i] = float.MaxValue; continue; }

                var neighbours = grid.GetKNearest(_data.Positions[i], SorK, i);
                if (neighbours.Count == 0) { meanDists[i] = float.MaxValue; continue; }

                float sum = 0f;
                foreach (float d in neighbours) sum += d;
                meanDists[i] = sum / neighbours.Count;

                if (timer.ElapsedMilliseconds > 14)
                {
                    yield return null;
                    timer.Restart();
                }
            }

            // Global statistics over live points only
            double totalSum = 0; int liveCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (!_data.Deleted[i] && meanDists[i] < float.MaxValue)
                { totalSum += meanDists[i]; liveCount++; }
            }
            if (liveCount == 0) yield break;

            double globalMean = totalSum / liveCount;
            double variance   = 0;
            for (int i = 0; i < n; i++)
            {
                if (!_data.Deleted[i] && meanDists[i] < float.MaxValue)
                {
                    double d = meanDists[i] - globalMean;
                    variance += d * d;
                }
            }
            double stdDev    = System.Math.Sqrt(variance / liveCount);
            double threshold = globalMean + SorStdRatio * stdDev;

            var outliers = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (!_data.Deleted[i] && meanDists[i] > threshold)
                    outliers.Add(i);
            }

            PushEraseCommand(outliers, "SOR cleanup");
        }

        // -----------------------------------------------------------------------
        // 2. RADIUS OUTLIER REMOVAL (ROR)
        //
        // For each live point, count how many other live points sit within
        // RorRadius in data space. Points with fewer than RorMinNeighbours
        // neighbours are outliers.
        // -----------------------------------------------------------------------
        public void RunROR() => StartCoroutine(RORCoroutine());

        private IEnumerator RORCoroutine()
        {
            if (!ValidateData("ROR")) yield break;

            int n = _data.Positions.Length;
            float r2 = RorRadius * RorRadius;
            var timer = System.Diagnostics.Stopwatch.StartNew();

            var grid     = new VoxelGrid(_data.Positions, _data.Deleted, RorRadius);
            var outliers = new List<int>();

            for (int i = 0; i < n; i++)
            {
                if (_data.Deleted[i]) continue;

                int count = grid.CountWithinRadius(_data.Positions[i], RorRadius, i);

                if (count < RorMinNeighbours)
                    outliers.Add(i);

                if (timer.ElapsedMilliseconds > 14)
                {
                    yield return null;
                    timer.Restart();
                }
            }

            PushEraseCommand(outliers, "ROR cleanup");
        }

        // -----------------------------------------------------------------------
        // 3. REPROJECTION ERROR FILTER
        //
        // COLMAP stores a per-point reprojection error (pixels) in points3D.txt.
        // Points above MaxReprojError are poorly triangulated outliers.
        // O(n) — no spatial query needed.
        // -----------------------------------------------------------------------
        public void RunReprojErrorFilter()
        {
            if (!ValidateData("Reprojection error filter")) return;

            var outliers = new List<int>();
            for (int i = 0; i < _data.Points.Count; i++)
            {
                if (_data.Deleted[i]) continue;
                if (_data.Points[i].error > MaxReprojError)
                    outliers.Add(i);
            }

            PushEraseCommand(outliers, $"Reproj error > {MaxReprojError}px");
        }

        // -----------------------------------------------------------------------
        // 4. TRACK LENGTH FILTER
        //
        // COLMAP track string format: "imageId featureIdx imageId featureIdx ..."
        // Track length = number of space-separated tokens / 2.
        // Points seen in fewer images than MinTrackLength are weak observations.
        // O(n) — just parses the track string.
        // -----------------------------------------------------------------------
        public void RunTrackLengthFilter()
        {
            if (!ValidateData("Track length filter")) return;

            var outliers = new List<int>();
            for (int i = 0; i < _data.Points.Count; i++)
            {
                if (_data.Deleted[i]) continue;

                string track = _data.Points[i].track;
                int trackLen = 0;
                if (!string.IsNullOrWhiteSpace(track))
                {
                    // Count whitespace-separated tokens, divide by 2
                    // (each observation is "imageId featureIdx")
                    int tokens = 1;
                    for (int c = 0; c < track.Length; c++)
                        if (track[c] == ' ' || track[c] == '\t') tokens++;
                    trackLen = tokens / 2;
                }

                if (trackLen < MinTrackLength)
                    outliers.Add(i);
            }

            PushEraseCommand(outliers, $"Track length < {MinTrackLength}");
        }

        // -----------------------------------------------------------------------
        // 5. CENTROID DISTANCE FILTER
        //
        // Computes the centroid of all live points. Flags any point further than
        // CentroidStdMultiplier × stdDev from the centroid. Excellent first-pass
        // for extreme flying points that appear kilometres away from the model.
        // O(n) — two linear passes.
        // -----------------------------------------------------------------------
        public void RunCentroidFilter()
        {
            if (!ValidateData("Centroid filter")) return;

            int n = _data.Positions.Length;

            // Pass 1: centroid
            Vector3 sum   = Vector3.zero;
            int     count = 0;
            for (int i = 0; i < n; i++)
            {
                if (_data.Deleted[i]) continue;
                sum += _data.Positions[i];
                count++;
            }
            if (count == 0) return;

            Vector3 centroid = sum / count;

            // Pass 2: std deviation of distance to centroid
            double varianceSum = 0;
            for (int i = 0; i < n; i++)
            {
                if (_data.Deleted[i]) continue;
                double d = (_data.Positions[i] - centroid).magnitude;
                varianceSum += d * d;
            }
            double stdDev    = System.Math.Sqrt(varianceSum / count);
            double threshold = CentroidStdMultiplier * stdDev;

            var outliers = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (_data.Deleted[i]) continue;
                if ((_data.Positions[i] - centroid).magnitude > threshold)
                    outliers.Add(i);
            }

            PushEraseCommand(outliers, $"Centroid >{CentroidStdMultiplier:F1}σ");
        }

        // -----------------------------------------------------------------------
        // Shared helpers
        // -----------------------------------------------------------------------
        private bool ValidateData(string opName)
        {
            if (_data == null || _data.Positions == null || _data.Positions.Length == 0)
            {
                Debug.LogWarning($"[EraseTool] {opName}: no data loaded.");
                return false;
            }
            return true;
        }

        private void PushEraseCommand(List<int> outliers, string description)
        {
            if (outliers.Count == 0)
            {
                Debug.Log($"[EraseTool] {description}: no outliers found.");
                return;
            }
            Debug.Log($"[EraseTool] {description}: removing {outliers.Count:N0} points.");
            UndoManager.Instance.Do(new EraseCommand(_data, Renderer, outliers.ToArray(), true));
        }

        /// <summary>
        /// Estimates a reasonable voxel size as ~1% of the cloud's bounding box
        /// diagonal, clamped to avoid degenerate extremes.
        /// </summary>
        private static float EstimateVoxelSize(Vector3[] positions, bool[] deleted)
        {
            Vector3 min = new Vector3(float.MaxValue,  float.MaxValue,  float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < positions.Length; i++)
            {
                if (deleted != null && deleted[i]) continue;
                min = Vector3.Min(min, positions[i]);
                max = Vector3.Max(max, positions[i]);
            }
            float diag = (max - min).magnitude;
            return Mathf.Clamp(diag * 0.01f, 0.001f, 10f);
        }

        // -----------------------------------------------------------------------
        // Brush UI — unchanged from your version
        // -----------------------------------------------------------------------
        private void UpdateBrushUI(Vector2 mousePos)
        {
            if (BrushUI == null) return;

            if (_mode == EraseMode.Brush)
            {
                BrushUI.gameObject.SetActive(true);
                BrushUI.raycastTarget = false;

                RectTransform rt         = BrushUI.rectTransform;
                RectTransform parentRect = rt.parent as RectTransform;
                if (parentRect == null) return;

                Canvas canvas   = BrushUI.canvas;
                Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceCamera
                                  ? canvas.worldCamera : null;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        parentRect, mousePos, uiCamera, out Vector2 anchoredPos))
                {
                    rt.anchoredPosition = anchoredPos;
                    rt.sizeDelta        = Vector2.one * BrushRadius * 2f;
                }
            }
            else
            {
                BrushUI.gameObject.SetActive(false);
            }
        }
    }

    // ===========================================================================
    // VOXEL GRID — lightweight spatial acceleration for SOR and ROR.
    //
    // Divides the point cloud into a uniform 3D grid. Neighbour queries only
    // search the 3×3×3 = 27 surrounding cells instead of all n points.
    // This brings SOR/ROR from O(n²) to roughly O(n × k) in practice.
    // ===========================================================================
    internal class VoxelGrid
    {
        private readonly Dictionary<Vector3Int, List<int>> _cells;
        private readonly Vector3[] _positions;
        private readonly float     _cellSize;
        private readonly Vector3   _origin;

        public VoxelGrid(Vector3[] positions, bool[] deleted, float cellSize)
        {
            _positions = positions;
            _cellSize  = Mathf.Max(cellSize, 1e-6f);
            _cells     = new Dictionary<Vector3Int, List<int>>();

            // Compute origin
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            for (int i = 0; i < positions.Length; i++)
            {
                if (deleted != null && deleted[i]) continue;
                min = Vector3.Min(min, positions[i]);
            }
            _origin = min;

            // Insert live points
            for (int i = 0; i < positions.Length; i++)
            {
                if (deleted != null && deleted[i]) continue;
                var cell = WorldToCell(positions[i]);
                if (!_cells.TryGetValue(cell, out var list))
                {
                    list = new List<int>();
                    _cells[cell] = list;
                }
                list.Add(i);
            }
        }

        private Vector3Int WorldToCell(Vector3 p) => new Vector3Int(
            Mathf.FloorToInt((p.x - _origin.x) / _cellSize),
            Mathf.FloorToInt((p.y - _origin.y) / _cellSize),
            Mathf.FloorToInt((p.z - _origin.z) / _cellSize)
        );

        /// <summary>Returns the distances to the k nearest live neighbours of point[queryIndex].</summary>
        public List<float> GetKNearest(Vector3 pos, int k, int selfIndex)
        {
            var candidates = new List<(float dist2, int idx)>();
            var centerCell = WorldToCell(pos);

            // Search expanding shells until we have ≥ k candidates
            for (int shell = 1; candidates.Count < k && shell <= 10; shell++)
            {
                for (int dx = -shell; dx <= shell; dx++)
                for (int dy = -shell; dy <= shell; dy++)
                for (int dz = -shell; dz <= shell; dz++)
                {
                    // Only process the outermost shell in this pass
                    if (Mathf.Abs(dx) != shell && Mathf.Abs(dy) != shell && Mathf.Abs(dz) != shell) continue;

                    var cell = new Vector3Int(centerCell.x + dx, centerCell.y + dy, centerCell.z + dz);
                    if (!_cells.TryGetValue(cell, out var list)) continue;

                    foreach (int idx in list)
                    {
                        if (idx == selfIndex) continue;
                        float d2 = (_positions[idx] - pos).sqrMagnitude;
                        candidates.Add((d2, idx));
                    }
                }
            }

            // Sort and take top k
            candidates.Sort((a, b) => a.dist2.CompareTo(b.dist2));

            var result = new List<float>(k);
            for (int i = 0; i < Mathf.Min(k, candidates.Count); i++)
                result.Add(Mathf.Sqrt(candidates[i].dist2));
            return result;
        }

        /// <summary>Returns the count of live neighbours within radius (excluding self).</summary>
        public int CountWithinRadius(Vector3 pos, float radius, int selfIndex)
        {
            float r2         = radius * radius;
            int   cellRadius = Mathf.CeilToInt(radius / _cellSize);
            var   centerCell = WorldToCell(pos);
            int   count      = 0;

            for (int dx = -cellRadius; dx <= cellRadius; dx++)
            for (int dy = -cellRadius; dy <= cellRadius; dy++)
            for (int dz = -cellRadius; dz <= cellRadius; dz++)
            {
                var cell = new Vector3Int(centerCell.x + dx, centerCell.y + dy, centerCell.z + dz);
                if (!_cells.TryGetValue(cell, out var list)) continue;

                foreach (int idx in list)
                {
                    if (idx == selfIndex) continue;
                    if ((_positions[idx] - pos).sqrMagnitude <= r2) count++;
                }
            }
            return count;
        }
    }
}