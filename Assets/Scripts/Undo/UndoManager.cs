using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Pointbreak.Core;

namespace Pointbreak.Undo
{
    /// <summary>
    /// Generic command interface for the undo stack.
    /// </summary>
    public interface ICommand
    {
        string Description { get; }
        void Execute();
        void Undo();
    }

    // -----------------------------------------------------------------------
    /// <summary>
    /// Records which point indices were erased in a single brush stroke or crop
    /// operation, so they can be restored atomically.
    /// </summary>
    public class EraseCommand : ICommand
    {
        public string Description => $"Erase {_indices.Length} points";

        private readonly PointCloudData    _data;
        private readonly PointCloudRenderer _renderer;
        private readonly int[]             _indices;
        private readonly bool              _deleteValue; // true = erase, false = restore

        public EraseCommand(PointCloudData data, PointCloudRenderer renderer,
                            int[] indices, bool deleteValue = true)
        {
            _data        = data;
            _renderer    = renderer;
            _indices     = indices;
            _deleteValue = deleteValue;
        }

        public void Execute()
        {
            foreach (int i in _indices) _data.Deleted[i] = _deleteValue;
            _renderer.RefreshVisibility(_data, _indices);
        }

        public void Undo()
        {
            foreach (int i in _indices) _data.Deleted[i] = !_deleteValue;
            _renderer.RefreshVisibility(_data, _indices);
        }
    }

    // -----------------------------------------------------------------------
    /// <summary>
    /// Records a translate/rotate transformation for undo.
    /// The renderer applies transforms via shader matrix, so undo = apply inverse.
    /// </summary>
    public class TransformCommand : ICommand
    {
        public string Description { get; }

        private readonly PointCloudRenderer _renderer;
        private readonly Matrix4x4          _before;
        private readonly Matrix4x4          _after;

        private System.Action<Matrix4x4> _applyFn;

        public TransformCommand(string desc, Matrix4x4 before, Matrix4x4 after,
                                System.Action<Matrix4x4> applyFn)
        {
            Description = desc;
            _before     = before;
            _after      = after;
            _applyFn    = applyFn;
        }

        public void Execute() => _applyFn(_after);
        public void Undo()    => _applyFn(_before);
    }

    // -----------------------------------------------------------------------
    /// <summary>
    /// Central undo/redo manager.  Lives as a singleton MonoBehaviour.
    /// </summary>
    public class UndoManager : MonoBehaviour
    {
        public static UndoManager Instance { get; private set; }

        [Header("Stack limits")]
        public int MaxHistory = 200;

        private readonly Stack<ICommand> _undoStack = new Stack<ICommand>();
        private readonly Stack<ICommand> _redoStack = new Stack<ICommand>();

        // Fired whenever the stack changes so UI can update button states
        public UnityEvent<string> OnStackChanged = new UnityEvent<string>();

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        // ---- public API ----------------------------------------------------

        /// <summary>Execute a command and push it onto the undo stack.</summary>
        public void Do(ICommand cmd)
        {
            cmd.Execute();
            _undoStack.Push(cmd);
            _redoStack.Clear();

            if (_undoStack.Count > MaxHistory)
            {
                // Trim oldest entry (requires rebuilding — acceptable at limit)
                var tmp = new Stack<ICommand>(_undoStack);
                tmp.Pop();
                _undoStack.Clear();
                foreach (var c in tmp) _undoStack.Push(c);
            }

            NotifyChanged();
        }

        public void UndoLast()
        {
            if (_undoStack.Count == 0) return;
            var cmd = _undoStack.Pop();
            cmd.Undo();
            _redoStack.Push(cmd);
            NotifyChanged();
        }

        public void RedoLast()
        {
            if (_redoStack.Count == 0) return;
            var cmd = _redoStack.Pop();
            cmd.Execute();
            _undoStack.Push(cmd);
            NotifyChanged();
        }

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;

        public string UndoDescription => CanUndo ? _undoStack.Peek().Description : "";
        public string RedoDescription => CanRedo ? _redoStack.Peek().Description : "";

        public void Clear()
        {
            _undoStack.Clear();
            _redoStack.Clear();
            NotifyChanged();
        }

        private void NotifyChanged()
        {
            string status = $"Undo: {(CanUndo ? UndoDescription : "—")}  " +
                            $"Redo: {(CanRedo ? RedoDescription : "—")}";
            OnStackChanged.Invoke(status);
        }

        private void Update()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            ctrl = Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
#endif
            if (ctrl && Input.GetKeyDown(KeyCode.Z))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                    RedoLast();
                else
                    UndoLast();
            }
        }
    }
}
