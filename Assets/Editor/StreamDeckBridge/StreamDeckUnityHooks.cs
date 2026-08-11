using UnityEditor;
using UnityEngine;

namespace StreamDeckBridge
{
    [InitializeOnLoad]
    public static class StreamDeckUnityHooks
    {
        static StreamDeckUnityHooks()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            Debug.Log($"[StreamDeck] PlayModeStateChange: {state} | IsRunning: {StreamDeckServer.IsRunning}");

            switch (state)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    Debug.Log("[StreamDeck] Sending playState=playing");
                    StreamDeckServer.Send(StreamDeckProtocol.PlayState("playing"));
                    break;

                case PlayModeStateChange.EnteredEditMode:
                    Debug.Log("[StreamDeck] Sending playState=stopped");
                    StreamDeckServer.Send(StreamDeckProtocol.PlayState("stopped"));
                    StreamDeckServer.Send(StreamDeckProtocol.PauseState(false));
                    break;
            }
        }
    }
}