using UnityEngine;
using Pointbreak.Core;
using Pointbreak.Undo;

namespace Pointbreak.Tools
{
    /// <summary>
    /// Applies incremental translate/rotate to the point cloud via the renderer's
    /// shader TRS matrix.  Every committed change is pushed to UndoManager.
    ///
    /// The live preview happens immediately by updating the shader matrix;
    /// the undo command stores the before/after matrices.
    /// </summary>
    public class TransformTool : MonoBehaviour
    {
        [Header("References")]
        public PointCloudRenderer Renderer;

        // Cumulative transform (what the shader sees)
        private Matrix4x4 _currentTRS  = Matrix4x4.identity;
        private Matrix4x4 _committedTRS = Matrix4x4.identity;  // last pushed to undo

        // Pivot for rotation (centre of bounding box at load time)
        private Vector3 _pivot = Vector3.zero;

        // ---- public API ------------------------------------------------------
        public Matrix4x4 CurrentTRS => _currentTRS;

        public void SetPivot(Vector3 pivot) => _pivot = pivot;

        /// <summary>Preview translation (does NOT push undo).</summary>
        public void PreviewTranslation(Vector3 delta)
        {
            Matrix4x4 t = Matrix4x4.Translate(delta);
            _currentTRS = t * _committedTRS;
            Renderer?.SetTransform(_currentTRS);
        }

        /// <summary>Preview rotation around pivot (does NOT push undo).</summary>
        public void PreviewRotation(Vector3 eulerDelta)
        {
            Quaternion  q   = Quaternion.Euler(eulerDelta);
            Matrix4x4   tP  = Matrix4x4.Translate( _pivot);
            Matrix4x4   tNP = Matrix4x4.Translate(-_pivot);
            Matrix4x4   r   = Matrix4x4.Rotate(q);
            Matrix4x4   rot = tP * r * tNP;
            _currentTRS = rot * _committedTRS;
            Renderer?.SetTransform(_currentTRS);
        }

        /// <summary>
        /// Commits the current preview to the undo stack.
        /// Call this when the user releases a slider / presses Enter.
        /// </summary>
        public void CommitTransform(string description = "Transform")
        {
            Matrix4x4 before = _committedTRS;
            Matrix4x4 after  = _currentTRS;

            if (before == after) return;

            _committedTRS = after;

            var cmd = new TransformCommand(
                description,
                before,
                after,
                m =>
                {
                    _currentTRS   = m;
                    _committedTRS = m;
                    Renderer?.SetTransform(m);
                }
            );

            // Do not call cmd.Execute() — the transform is already live.
            // Register via a wrapper that skips re-execution.
            UndoManager.Instance.Do(new AlreadyExecutedCommand(cmd));
        }

        /// <summary>Resets transform to identity and pushes to undo.</summary>
        public void ResetTransform()
        {
            if (_currentTRS == Matrix4x4.identity) return;
            Matrix4x4 before = _currentTRS;

            _currentTRS   = Matrix4x4.identity;
            _committedTRS = Matrix4x4.identity;
            Renderer?.SetTransform(Matrix4x4.identity);

            var cmd = new TransformCommand(
                "Reset transform",
                before,
                Matrix4x4.identity,
                m =>
                {
                    _currentTRS   = m;
                    _committedTRS = m;
                    Renderer?.SetTransform(m);
                }
            );
            UndoManager.Instance.Do(new AlreadyExecutedCommand(cmd));
        }

        // ---- helper wrapper ---------------------------------------------------
        /// <summary>
        /// Wraps a command whose Execute() has already been applied.
        /// Undo/Redo still work normally; Execute() is a no-op.
        /// </summary>
        private class AlreadyExecutedCommand : ICommand
        {
            private readonly ICommand _inner;
            public string Description => _inner.Description;
            public AlreadyExecutedCommand(ICommand inner) { _inner = inner; }
            public void Execute() { /* already applied */ }
            public void Undo()    => _inner.Undo();
        }
    }
}
