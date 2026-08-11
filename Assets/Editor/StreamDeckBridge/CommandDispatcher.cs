using System;
using UnityEditor;
using UnityEngine;

namespace StreamDeckBridge
{
    public static class CommandDispatcher
    {
        public static void Dispatch(string rawJson)
        {
            Command cmd;
            try
            {
                cmd = JsonUtility.FromJson<Command>(rawJson);
            }
            catch (Exception e)
            {
                StreamDeckServer.Send(StreamDeckProtocol.Error($"Invalid JSON: {e.Message}"));
                return;
            }

            if (string.IsNullOrEmpty(cmd?.cmd))
            {
                StreamDeckServer.Send(StreamDeckProtocol.Error("Missing cmd field"));
                return;
            }

            try
            {
                switch (cmd.cmd.ToLower().Trim())
                {
                    case "play":
                        EditorCommands.Play();
                        // Hook fires automatically via StreamDeckUnityHooks
                        break;

                    case "stop":
                        EditorCommands.Stop();
                        // Hook fires automatically via StreamDeckUnityHooks
                        break;

                    case "pause":
                        EditorCommands.Pause();
                        StreamDeckServer.Send(
                            StreamDeckProtocol.PauseState(EditorCommands.IsPaused()));
                        break;

                    case "select":
                        EditorCommands.SelectObject(cmd.target);
                        StreamDeckServer.Send(
                            StreamDeckProtocol.Selection(cmd.target));
                        break;

                    case "menu":
                        EditorCommands.ExecuteMenu(cmd.target);
                        break;

                    case "window":
                        EditorCommands.FocusWindow(cmd.target);
                        break;

                    case "state":
                        var playState = EditorCommands.GetPlayState();
                        StreamDeckServer.Send(StreamDeckProtocol.PlayState(playState));
                        StreamDeckServer.Send(StreamDeckProtocol.PauseState(EditorCommands.IsPaused()));
                        break;

                    default:
                        StreamDeckServer.Send(StreamDeckProtocol.Error($"Unknown command: {cmd.cmd}"));
                        break;
                }
            }
            catch (Exception e)
            {
                StreamDeckServer.Send(StreamDeckProtocol.Error(e.Message));
            }
        }

        [Serializable]
        class Command
        {
            public string cmd;
            public string target;
        }
    }
}