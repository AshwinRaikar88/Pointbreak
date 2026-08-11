using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace StreamDeckBridge
{
    [InitializeOnLoad]
    public static class StreamDeckServer
    {
        public static bool IsRunning { get; private set; }
        public static int Port { get; private set; } = 8765;
        public static string LastError { get; private set; } = "";

        static TcpListener _listener;
        static TcpClient _activeClient;
        static NetworkStream _activeStream;
        static readonly ConcurrentQueue<string> _inbound = new();
        static readonly ConcurrentQueue<string> _outbound = new();
        static CancellationTokenSource _cts;

        static StreamDeckServer()
        {
            EditorApplication.update += ProcessQueue;
            if (StreamDeckPrefs.AutoStart)
                Start();
        }

        public static void Start(int port = -1)
        {
            if (IsRunning) Stop();
            if (port > 0) Port = port;

            _cts = new CancellationTokenSource();

            try
            {
                _listener = new TcpListener(IPAddress.Loopback, Port);
                _listener.Start();
                IsRunning = true;
                LastError = "";
            }
            catch (Exception e)
            {
                LastError = e.Message;
                IsRunning = false;
                return;
            }

            new Thread(() => AcceptLoop(_cts.Token))
            {
                IsBackground = true,
                Name = "StreamDeckBridge"
            }.Start();

            Debug.Log($"[StreamDeck] Server started on ws://localhost:{Port}");
        }

        public static void Stop()
        {
            _cts?.Cancel();
            _activeStream?.Close();
            _activeClient?.Close();
            _listener?.Stop();
            IsRunning = false;
            Debug.Log("[StreamDeck] Server stopped");
        }

        public static void Send(string json) => _outbound.Enqueue(json);

        // ── Main-thread queue pump ────────────────────────────────────────────
        static void ProcessQueue()
        {
            while (_inbound.TryDequeue(out var msg))
                CommandDispatcher.Dispatch(msg);

            while (_outbound.TryDequeue(out var msg))
            {
                Debug.Log($"[StreamDeck] ProcessQueue dequeued: {msg}");
                SendFrame(msg);
            }
        }

        // ── Accept loop ───────────────────────────────────────────────────────
        static void AcceptLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    _listener.Server.Poll(100000, SelectMode.SelectRead);
                    if (!_listener.Pending()) continue;

                    _activeStream?.Close();
                    _activeClient?.Close();

                    var client = _listener.AcceptTcpClient();
                    client.NoDelay = true;
                    client.Client.SetSocketOption(
                        SocketOptionLevel.Socket,
                        SocketOptionName.KeepAlive, true);

                    var stream = client.GetStream();

                    if (!DoHandshake(stream))
                    {
                        client.Close();
                        continue;
                    }

                    _activeClient = client;
                    _activeStream = stream;

                    new Thread(() => ReceiveLoop(stream, ct)) { IsBackground = true }.Start();
                    new Thread(() => PingLoop(stream, ct))    { IsBackground = true }.Start();
                }
                catch when (ct.IsCancellationRequested) { break; }
                catch (Exception e) { LastError = e.Message; }
            }
        }

        // ── WebSocket handshake ───────────────────────────────────────────────
        static bool DoHandshake(NetworkStream stream)
        {
            var buf = new byte[4096];
            int read = stream.Read(buf, 0, buf.Length);
            var request = Encoding.UTF8.GetString(buf, 0, read);

            var keyMatch = Regex.Match(request, "Sec-WebSocket-Key: (.+)");
            if (!keyMatch.Success) return false;

            var key = keyMatch.Groups[1].Value.Trim();
            var accept = Convert.ToBase64String(
                SHA1.Create().ComputeHash(
                    Encoding.UTF8.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));

            var response = "HTTP/1.1 101 Switching Protocols\r\n" +
                           "Upgrade: websocket\r\n" +
                           "Connection: Upgrade\r\n" +
                           $"Sec-WebSocket-Accept: {accept}\r\n\r\n";

            var bytes = Encoding.UTF8.GetBytes(response);
            stream.Write(bytes, 0, bytes.Length);
            return true;
        }

        // ── Ping loop ─────────────────────────────────────────────────────────
        static void PingLoop(NetworkStream stream, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    Thread.Sleep(5000);
                    if (_activeStream != stream) break; // stale connection
                    // WebSocket ping frame: FIN=1, opcode=9, no payload
                    stream.Write(new byte[] { 0x89, 0x00 }, 0, 2);
                }
                catch { break; }
            }
        }

        // ── Receive loop ──────────────────────────────────────────────────────
        static void ReceiveLoop(NetworkStream stream, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    int b0 = stream.ReadByte();
                    int b1 = stream.ReadByte();
                    if (b0 == -1 || b1 == -1) break;

                    bool masked = (b1 & 0x80) != 0;
                    int len = b1 & 0x7F;

                    if (len == 126)
                        len = (stream.ReadByte() << 8) | stream.ReadByte();
                    else if (len == 127)
                    {
                        for (int i = 0; i < 8; i++) stream.ReadByte();
                        len = 4096;
                    }

                    byte[] mask = new byte[4];
                    if (masked) stream.Read(mask, 0, 4);

                    byte[] data = new byte[len];
                    int total = 0;
                    while (total < len)
                        total += stream.Read(data, total, len - total);

                    if (masked)
                        for (int i = 0; i < len; i++)
                            data[i] ^= mask[i % 4];

                    int opcode = b0 & 0x0F;
                    if (opcode == 8) break;         // close
                    if (opcode == 10) continue;     // pong — ignore
                    if (opcode == 9)                // ping — send pong
                    {
                        try { stream.Write(new byte[] { 0x8A, 0x00 }, 0, 2); }
                        catch { break; }
                        continue;
                    }
                    if (opcode == 1)
                        _inbound.Enqueue(Encoding.UTF8.GetString(data));
                }
                catch when (ct.IsCancellationRequested) { break; }
                catch { break; }
            }
        }

        // ── Send frame ────────────────────────────────────────────────────────
        

        static void SendFrame(string json)
        {
            if (_activeStream == null)
            {
                Debug.LogWarning("[StreamDeck] SendFrame — _activeStream is NULL");
                return;
            }
            if (!(_activeClient?.Connected ?? false))
            {
                Debug.LogWarning("[StreamDeck] SendFrame — client not connected");
                return;
            }

            Debug.Log($"[StreamDeck] SendFrame sending: {json}");
            try
            {
                var data = Encoding.UTF8.GetBytes(json);
                var frame = new System.Collections.Generic.List<byte> { 0x81 };

                if (data.Length <= 125)
                    frame.Add((byte)data.Length);
                else if (data.Length <= 65535)
                {
                    frame.Add(126);
                    frame.Add((byte)(data.Length >> 8));
                    frame.Add((byte)(data.Length & 0xFF));
                }

                frame.AddRange(data);
                var bytes = frame.ToArray();
                _activeStream.Write(bytes, 0, bytes.Length);
                Debug.Log("[StreamDeck] SendFrame — write OK");
            }
            catch (Exception e)
            {
                Debug.LogError($"[StreamDeck] SendFrame EXCEPTION: {e.Message}");
                LastError = e.Message;
            }
        }
    }
}