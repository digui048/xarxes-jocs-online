using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class SocketsUDPClient : MonoBehaviour
{
    public string serverIp = "127.0.0.1";
    public int port = 9050;
    public string userName = "Player";
    public bool autoStart = true;
    public bool showDebugView = true;
    public int level = 1;
    public List<Pokemon> pokemons = new List<Pokemon> { new Pokemon { name = "Pikachu" }, new Pokemon { name = "Charmander" } };

    const float PingInterval = 0.25f; // seconds. On a bad network many are lost, and silence means disconnected
    const float HelloInterval = 1f;   // seconds
    const float ServerTimeout = 5f;   // seconds of silence before the server counts as gone
    const float MaxClockStep = 0.5f;  // seconds

    public List<string> CurrentPlayers { get; } = new List<string>();
    public Dictionary<string, PlayerDTO2> PlayerData { get; } = new Dictionary<string, PlayerDTO2>();
    public GameStartDTO CurrentGame { get; private set; }
    public float RoundEnd { get; private set; }     // on Time.time
    public string PlayerName { get; private set; }  // the server can change the one we asked for
    public int PlayerId { get; private set; }   // the server gives it in Welcome
    public int PingMs { get; private set; }
    public string RefuseReason { get; private set; }   // null if the server did not refuse us

    public event Action<WelcomeDTO> OnWelcome;
    public event Action<int> OnPingMeasured;
    public event Action<List<string>> OnPlayersUpdated;
    public event Action<GameStartDTO> OnGameStarted;
    public event Action<BinaryReader> OnReplication;
    public event Action<GameOverDTO> OnGameOver;

    const int MaxPacketSize = 64 * 1024;

    // time: when it arrived, taken on the network thread
    struct Packet { public byte[] data; public int time; }

    static readonly Stopwatch s_watch = Stopwatch.StartNew();

    Socket m_socket;
    UdpSender m_sender;
    EndPoint m_serverEndPoint;
    readonly List<Thread> m_threads = new List<Thread>();
    readonly ConcurrentQueue<Packet> m_inbox = new ConcurrentQueue<Packet>();
    readonly List<string> m_log = new List<string>();
    volatile bool m_running;
    volatile bool m_sessionOver;
    bool m_welcomed;
    bool m_hasPlayers;
    float m_clock;
    float m_lastHeard;
    float m_pingTimer;

    public bool IsRunning { get { return m_running; } }

    void Start()
    {
        Application.runInBackground = true;
        ParseCommandLine();
        if (autoStart) StartNetwork();
    }

    public void StartNetwork()
    {
        if (m_running) return;

        Packet old;
        while (m_inbox.TryDequeue(out old)) { }

        m_running = true;
        m_sessionOver = false;
        m_welcomed = false;
        m_hasPlayers = false;
        m_serverEndPoint = null;
        m_pingTimer = HelloInterval;   // the first Hello goes out at once
        PingMs = 0;
        RefuseReason = null;

        CurrentPlayers.Clear();
        PlayerData.Clear();
        CurrentGame = new GameStartDTO();

        StartThread(ClientThread);
    }

    public void Disconnect()
    {
        if (!m_running) return;
        m_running = false;

        // No connection to close: without this the server only notices through its timeout
        if (!m_sessionOver) SendLeave();

        if (m_socket != null) { try { m_socket.Close(); } catch { } m_socket = null; }
        m_sender = null;

        Thread[] threads;
        lock (m_threads) { threads = m_threads.ToArray(); m_threads.Clear(); }
        foreach (Thread t in threads) if (t != Thread.CurrentThread) t.Join(500);

        CurrentPlayers.Clear();
        PlayerData.Clear();
        Log("[CLIENT] Stopped");
    }

    void OnDestroy() { Disconnect(); }

    void Update()
    {
        // If our own window freezes the server cannot be heard, so that time does not count as silence
        m_clock += Mathf.Min(Time.unscaledDeltaTime, MaxClockStep);

        Packet packet;
        while (m_running && m_inbox.TryDequeue(out packet))
            OnPacketReceived(packet.data, packet.time);

        if (m_running && m_welcomed && m_clock - m_lastHeard > ServerTimeout)
        {
            Log("[CLIENT] The server has been silent for " + ServerTimeout + " s");
            m_sessionOver = true;
        }

        // Refused, timed out, or the receive loop ended by itself
        if (m_sessionOver)
        {
            Disconnect();
            m_sessionOver = false;
        }

        if (m_running) Heartbeat();
        SendDelayed();
    }

    void Heartbeat()
    {
        if (m_serverEndPoint == null) return;

        m_pingTimer += Time.unscaledDeltaTime;   // unscaled so timeScale 0 does not stop the pings
        bool inRoom = m_welcomed && m_hasPlayers;
        if (m_pingTimer < (inRoom ? PingInterval : HelloInterval)) return;
        m_pingTimer = 0f;

        // Any of the answers can be lost, so the Hello is repeated until both have arrived
        if (inRoom) SendPacket(Messages.Ping(new PingDTO { time = Now(), pingMs = PingMs }));
        else SendPacket(Messages.Hello(new HelloDTO { version = Messages.GameVersion, player = MyData() }));
    }

    static int Now()
    {
        return (int)s_watch.ElapsedMilliseconds;
    }

    void ClientThread()
    {
        m_socket = StartClient();
        m_sender = new UdpSender(m_socket);

        try { m_serverEndPoint = ServerEndPoint(); }
        catch (FormatException)
        {
            Log("[CLIENT] '" + serverIp + "' is not a valid IP address");
            if (m_running) m_sessionOver = true;
            return;
        }

        Log("[CLIENT] Ready, server is " + m_serverEndPoint);

        Socket socket = m_socket;
        ReceiveLoop();

        // The loop ended by itself, not because of Disconnect()
        if (m_running && socket == m_socket) m_sessionOver = true;
    }

    public void SendPacket(byte[] payload)
    {
        if (m_sender == null || m_serverEndPoint == null || payload == null) return;

        try { m_sender.Send(payload, m_serverEndPoint); }
        catch (SocketException e) { Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void SendDelayed()
    {
        if (m_sender == null) return;

        try { m_sender.Update(); }
        catch (SocketException e) { Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void SendLeave()
    {
        if (m_sender == null || m_serverEndPoint == null) return;

        try { m_sender.SendNow(Messages.Text("LEAVE:"), m_serverEndPoint); }
        catch (SocketException e) { Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    public void SendState(ClimberStateDTO state)
    {
        SendPacket(Messages.ClimberState(state));
    }

    void ReceiveLoop()
    {
        byte[] buffer = new byte[MaxPacketSize];

        while (m_running)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            int received;
            try { received = ReceiveRaw(m_socket, buffer, ref from); }
            catch (SocketException e)
            {
                // Windows reports a closed server port here
                if (e.SocketErrorCode == SocketError.ConnectionReset)
                {
                    Log("[CLIENT] No server on " + m_serverEndPoint);
                    return;
                }
                if (m_running) Log("[CLIENT] Receive failed: " + e.SocketErrorCode);
                return;
            }
            catch (ObjectDisposedException) { return; }
            if (received == 0 || !from.Equals(m_serverEndPoint)) continue;

            byte[] payload = new byte[received];
            Array.Copy(buffer, payload, received);

            m_inbox.Enqueue(new Packet { data = payload, time = Now() });
        }
    }

    void OnPacketReceived(byte[] data, int time)
    {
        m_lastHeard = m_clock;
        NetDebugOverlay.CountReceived(data.Length);

        MsgType msgType;
        BinaryReader reader;
        if (!Messages.Open(data, out msgType, out reader))
        {
            Log("[CLIENT] Dropped a packet of an unknown type (" + data.Length + " bytes)");
            return;
        }

        switch (msgType)
        {
            case MsgType.Text:
                string text = Messages.ReadText(reader);
                if (text != null) OnTextReceived(text);
                else Log("[CLIENT] Dropped a broken Text message");
                break;
            case MsgType.Welcome:
                WelcomeDTO welcome;
                if (Messages.ReadWelcome(reader, out welcome)) OnWelcomed(welcome);
                else Log("[CLIENT] Dropped a broken Welcome message");
                break;
            case MsgType.Refuse:
                string reason = Messages.ReadText(reader);
                if (reason != null && !m_welcomed) OnRefused(reason);
                break;
            case MsgType.Pong:
                PingDTO pong;
                if (Messages.ReadPing(reader, out pong)) OnPong(time - pong.time);
                else Log("[CLIENT] Dropped a broken Pong message");
                break;
            case MsgType.Player:
                PlayerDTO2 dto;
                if (Messages.ReadPlayer(reader, out dto)) PlayerData[dto.playerName] = dto;
                else Log("[CLIENT] Dropped a broken Player message");
                break;
            case MsgType.Replication:
                if (OnReplication != null) OnReplication(reader);
                break;
            case MsgType.GameOver:
                GameOverDTO results;
                if (!Messages.ReadGameOver(reader, out results)) Log("[CLIENT] Dropped a broken GameOver message");
                else if (OnGameOver != null) OnGameOver(results);
                break;
            case MsgType.GameStart:
                GameStartDTO game;
                if (Messages.ReadGameStart(reader, out game)) OnGameStart(game);
                else Log("[CLIENT] Dropped a broken GameStart message");
                break;
            default:
                Log("[CLIENT] Unexpected " + msgType + " message, dropped");
                break;
        }
    }

    void OnWelcomed(WelcomeDTO welcome)
    {
        if (m_welcomed) return;   // every repeated Hello is answered

        m_welcomed = true;
        PlayerId = welcome.playerId;
        PlayerName = welcome.name;
        Log("[CLIENT] Welcome, I am player " + welcome.playerId + ", " + welcome.name);
        if (OnWelcome != null) OnWelcome(welcome);
    }

    void OnRefused(string reason)
    {
        Log("[CLIENT] Refused: " + reason);
        RefuseReason = reason;
        m_sessionOver = true;
    }

    void OnPong(int ms)
    {
        PingMs = ms;
        if (OnPingMeasured != null) OnPingMeasured(ms);
    }

    void OnGameStart(GameStartDTO game)
    {
        if (!m_welcomed) return;   // they can arrive in the other order, the server will repeat it

        SendPacket(Messages.Ready(new ReadyDTO { seed = game.seed }));
        if (game.seed == CurrentGame.seed) return;

        CurrentGame = game;
        RoundEnd = Time.time + game.timeLeft;
        Log("[CLIENT] Round started, the ID of my capsule is " + game.yourId);
        if (OnGameStarted != null) OnGameStarted(game);
    }

    void OnTextReceived(string text)
    {
        if (text.StartsWith("PLAYERS:", StringComparison.Ordinal))
        {
            string names = text.Substring("PLAYERS:".Length);

            bool changed = string.Join(",", CurrentPlayers) != names;
            CurrentPlayers.Clear();
            if (names.Length > 0) CurrentPlayers.AddRange(names.Split(','));   // "" would give one empty name

            // Forget the data of players that are not in the room any more
            List<string> gone = new List<string>();
            foreach (string name in PlayerData.Keys) if (!CurrentPlayers.Contains(name)) gone.Add(name);
            foreach (string name in gone) PlayerData.Remove(name);

            m_hasPlayers = true;

            if (changed) Log("[CLIENT] Players: " + names);
            if (OnPlayersUpdated != null) OnPlayersUpdated(CurrentPlayers);
        }
        else
        {
            Log("[CLIENT] Received: " + text);
        }
    }

    void StartThread(ThreadStart work)
    {
        Thread t = new Thread(work);
        t.IsBackground = true;
        lock (m_threads) m_threads.Add(t);
        t.Start();
    }

    public void Log(string message)
    {
        Debug.Log(message);
        lock (m_log) { m_log.Add(message); if (m_log.Count > 100) m_log.RemoveAt(0); }
    }


    void ParseCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-ip" && i + 1 < args.Length) serverIp = args[++i];
            else if (args[i] == "-port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
            else if (args[i] == "-name" && i + 1 < args.Length) userName = args[++i];
            else if (args[i] == "-autostart") autoStart = true;
            else if (args[i] == "-noautostart") autoStart = false;
        }
    }

    void OnGUI()
    {
        if (!showDebugView) return;

        GUILayout.BeginArea(new Rect(10, 10, Screen.width - 20, Screen.height - 20));
        GUILayout.Label("UDP CLIENT   port " + port + "   name " + userName);

        // Read once so the layout does not change in the middle of OnGUI
        bool running = m_running;

        GUILayout.BeginHorizontal();
        if (!running)
        {
            GUILayout.Label("Name:", GUILayout.Width(45));
            userName = GUILayout.TextField(userName, GUILayout.Width(100));
            GUILayout.Label("Server IP:", GUILayout.Width(70));
            serverIp = GUILayout.TextField(serverIp, GUILayout.Width(120));
            if (GUILayout.Button("Join", GUILayout.Width(110))) StartNetwork();
        }
        else if (GUILayout.Button("Leave", GUILayout.Width(110))) Disconnect();
        GUILayout.EndHorizontal();

        if (running) GUILayout.Label("Players: " + string.Join(", ", CurrentPlayers));

        lock (m_log)
            for (int i = Mathf.Max(0, m_log.Count - 18); i < m_log.Count; i++)
                GUILayout.Label(m_log[i]);

        GUILayout.EndArea();
    }

    Socket StartClient()
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Any, 0));   // any free port, so it can receive before sending
        return socket;
    }

    EndPoint ServerEndPoint()
    {
        return new IPEndPoint(IPAddress.Parse(serverIp), port);
    }

    PlayerDTO2 MyData()
    {
        PlayerDTO2 dto = new PlayerDTO2();
        dto.playerName = userName;
        dto.level = level;
        dto.ownedPokemons = new List<Pokemon>();
        foreach (Pokemon p in pokemons)
            if (p != null && !string.IsNullOrEmpty(p.name)) dto.ownedPokemons.Add(p);
        return dto;
    }

    int ReceiveRaw(Socket socket, byte[] buffer, ref EndPoint from)
    {
        return socket.ReceiveFrom(buffer, ref from);
    }
}
