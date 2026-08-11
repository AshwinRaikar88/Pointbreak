using UnityEditor;
using UnityEngine;

namespace StreamDeckBridge
{
    public class StreamDeckWindow : EditorWindow
    {
        [MenuItem("Window/StreamDeck Bridge")]
        public static void Open() => GetWindow<StreamDeckWindow>("StreamDeck Bridge");

        int _portInput;
        string _testTarget = "";
        Vector2 _scroll;

        void OnEnable() => _portInput = StreamDeckServer.Port;

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.Space(8);

            var statusColor = StreamDeckServer.IsRunning
                ? new Color(0.2f, 0.8f, 0.3f)
                : new Color(0.9f, 0.3f, 0.2f);
            var statusLabel = StreamDeckServer.IsRunning
                ? $"● Running  ws://localhost:{StreamDeckServer.Port}"
                : "● Stopped";

            var style = new GUIStyle(EditorStyles.helpBox)
                { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            style.normal.textColor = statusColor;
            EditorGUILayout.LabelField(statusLabel, style, GUILayout.Height(28));

            if (!string.IsNullOrEmpty(StreamDeckServer.LastError))
                EditorGUILayout.HelpBox(StreamDeckServer.LastError, MessageType.Error);

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Port", GUILayout.Width(36));
            _portInput = EditorGUILayout.IntField(_portInput, GUILayout.Width(60));

            if (StreamDeckServer.IsRunning)
            {
                if (GUILayout.Button("Restart", GUILayout.Width(70))) StreamDeckServer.Start(_portInput);
                if (GUILayout.Button("Stop",    GUILayout.Width(60))) StreamDeckServer.Stop();
            }
            else
            {
                if (GUILayout.Button("Start", GUILayout.Width(70))) StreamDeckServer.Start(_portInput);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Test Commands", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("▶ Play"))   EditorCommands.Play();
            if (GUILayout.Button("⏸ Pause"))  EditorCommands.Pause();
            if (GUILayout.Button("■ Stop"))   EditorCommands.Stop();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Target (object name / menu path / window id)");
            _testTarget = EditorGUILayout.TextField(_testTarget);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Select Object")) EditorCommands.SelectObject(_testTarget);
            if (GUILayout.Button("Run Menu Item")) EditorCommands.ExecuteMenu(_testTarget);
            if (GUILayout.Button("Focus Window"))  EditorCommands.FocusWindow(_testTarget);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Protocol (sent by Unity)", EditorStyles.boldLabel);
            EditorGUILayout.TextArea(
@"{ ""type"": ""playState"",  ""value"": ""playing"" | ""paused"" | ""stopped"" }
{ ""type"": ""pauseState"", ""value"": true | false }
{ ""type"": ""selection"",  ""value"": ""ObjectName"" }
{ ""type"": ""error"",      ""value"": ""message"" }

Commands (sent by Stream Deck):
{ ""cmd"": ""play"" | ""stop"" | ""pause"" | ""state"" }
{ ""cmd"": ""select"",  ""target"": ""Main Camera"" }
{ ""cmd"": ""menu"",    ""target"": ""File/Save Project"" }
{ ""cmd"": ""window"",  ""target"": ""scene"" }",
                new GUIStyle(EditorStyles.textArea) { fontSize = 11 },
                GUILayout.Height(160));

            EditorGUILayout.Space(8);
            EditorGUI.BeginChangeCheck();
            var autoStart = EditorGUILayout.Toggle("Auto-start on Editor launch", StreamDeckPrefs.AutoStart);
            if (EditorGUI.EndChangeCheck()) StreamDeckPrefs.AutoStart = autoStart;

            EditorGUILayout.EndScrollView();
        }

        void OnInspectorUpdate() => Repaint();
    }

    static class StreamDeckPrefs
    {
        const string KEY = "StreamDeckBridge.AutoStart";
        public static bool AutoStart
        {
            get => EditorPrefs.GetBool(KEY, true);
            set => EditorPrefs.SetBool(KEY, value);
        }
    }
}