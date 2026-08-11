using System;
using UnityEngine;

namespace StreamDeckBridge
{
    public static class StreamDeckProtocol
    {
        [Serializable]
        class Msg<T>
        {
            public string type;
            public T value;
        }

        public static string PlayState(string state) =>
            JsonUtility.ToJson(new Msg<string> { type = "playState", value = state });

        public static string PauseState(bool value) =>
            JsonUtility.ToJson(new Msg<bool> { type = "pauseState", value = value });

        public static string Selection(string name) =>
            JsonUtility.ToJson(new Msg<string> { type = "selection", value = name });

        public static string Error(string message) =>
            JsonUtility.ToJson(new Msg<string> { type = "error", value = message });
    }
}