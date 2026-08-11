using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace StreamDeckBridge
{
    public static class EditorCommands
    {
        // ── Play mode ─────────────────────────────────────────────────────────
        public static void Play()  => EditorApplication.isPlaying = true;
        public static void Stop()  => EditorApplication.isPlaying = false;
        public static bool IsPaused() => EditorApplication.isPaused;

        public static void Pause()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.isPaused = !EditorApplication.isPaused;
        }

        // ── Selection ─────────────────────────────────────────────────────────
        public static void SelectObject(string name)
        {
            if (string.IsNullOrEmpty(name)) return;

            var all = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            var match = all.FirstOrDefault(g => g.name == name)
                     ?? all.FirstOrDefault(g => g.name.Contains(name, StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                Selection.activeGameObject = match;
                EditorGUIUtility.PingObject(match);
                return;
            }

            var guids = AssetDatabase.FindAssets(name);
            if (guids.Length > 0)
            {
                var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                    AssetDatabase.GUIDToAssetPath(guids[0]));
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
                return;
            }

            throw new Exception($"No object found matching '{name}'");
        }

        // ── Menu items ────────────────────────────────────────────────────────
        public static void ExecuteMenu(string menuPath)
        {
            if (string.IsNullOrEmpty(menuPath))
                throw new ArgumentException("Menu path required");
            EditorApplication.ExecuteMenuItem(menuPath);
        }

        // ── Editor windows ────────────────────────────────────────────────────
        public static void FocusWindow(string windowId)
        {
            var type = ResolveWindowType(windowId)
                    ?? throw new Exception($"Unknown window: '{windowId}'");
            EditorWindow.GetWindow(type).Focus();
        }

        // ── State ─────────────────────────────────────────────────────────────
        public static string GetPlayState()
        {
            if (!EditorApplication.isPlaying) return "stopped";
            return EditorApplication.isPaused ? "paused" : "playing";
        }

        // ── Window resolver ───────────────────────────────────────────────────
        static Type ResolveWindowType(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            var aliases = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "scene",     "UnityEditor.SceneView" },
                { "game",      "UnityEditor.GameView" },
                { "hierarchy", "UnityEditor.SceneHierarchyWindow" },
                { "project",   "UnityEditor.ProjectBrowser" },
                { "inspector", "UnityEditor.InspectorWindow" },
                { "console",   "UnityEditor.ConsoleWindow" },
                { "profiler",  "UnityEditor.ProfilerWindow" },
                { "animation", "UnityEditor.AnimationWindow" },
                { "animator",  "UnityEditor.Graphs.AnimatorControllerTool" },
            };

            if (aliases.TryGetValue(id, out var typeName)) id = typeName;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(id, false, true);
                if (t != null && t.IsSubclassOf(typeof(EditorWindow)))
                    return t;
            }
            return null;
        }
    }
}