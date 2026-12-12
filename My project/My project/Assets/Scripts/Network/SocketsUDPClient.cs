using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

public class SocketsUDPClient : MonoBehaviour
{
    public string serverIp = "127.0.0.1";
    public int port = 9050;
    public string userName = "Player";
    public byte color;   // the one we ask for, the server can change it

    const float TickInterval = 0.05f; // seconds, one packet per tick
    const float PingInterval = 0.25f; // seconds
    const float HelloInterval = 1f;   // seconds
    const float ServerTimeout = 5f;   // seconds of silence before the server counts as gone
    const float MaxClockStep = 0.5f;  // seconds
    const int LeaveCopies = 3;

    public List<string> CurrentPlayers { get; } = new List<string>();
    public Dictionary<string, PlayerDTO> PlayerData { get; } = new Dictionary<string, PlayerDTO>();
    public GameStartDTO CurrentGame { get; private set; }
    public float RoundEnd { get; private set; }     // on Time.time
    public string PlayerName { get; private set; }  // the server can change the one we asked for
    public int PlayerId { get; private set; }   // the server gives it in Welcome
    public int PingMs { get; private set; }
    public string RefuseReason { get; private set; }   // null if the server did not refuse us

    public event Action OnTick;   // the last moment to add messages to the packet of this tick
    public event Action<WelcomeDTO> OnWelcome;
    public event Action<int> OnPingMeasured;
    public event Action<List<string>> OnPlayersUpdated;
    public event Action<GameStartDTO> OnGameStarted;
    public event Action<BinaryReader> OnReplication;
    public event Action<GameOverDTO> OnGameOver;

    const int MaxPacketSize = 64 * 1024;

    // time: when it arrived, taken on the network thread
    struct Packet { public byte[] data; public int time; }

    Socket m_socket;
    UdpSender m_sender;
    EndPoint m_serverEndPoint;
    readonly List<Thread> m_threads = new List<Thread>();
    readonly ConcurrentQueue<Packet> m_inbox = new ConcurrentQueue<Packet>();
    volatile bool m_running;
    volatile bool m_sessionOver;
    bool m_welcomed;
    bool m_hasPlayers;
    float m_clock;
    float m_lastHeard;
    float m_nextTick;
    float m_nextHello;
    float m_nextPing;

    public bool IsRunning { get { return m_running; } }
    public Connection Connection { get; private set; }

    void Start()
    {
        Application.runInBackground = true;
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
        m_nextHello = 0f;
        m_nextPing = 0f;
        Connection = new Connection();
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
        Debug.Log("[CLIENT] Stopped");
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
            Debug.Log("[CLIENT] The server has been silent for " + ServerTimeout + " s");
            m_sessionOver = true;
        }

        // Refused, timed out, or the receive loop ended by itself
        if (m_sessionOver)
        {
            Disconnect();
            m_sessionOver = false;
        }

        if (m_running)
        {
            Connection.delivery.ProcessTimedOutPackets();
            if (Time.unscaledTime >= m_nextTick && m_serverEndPoint != null)
            {
                m_nextTick = Mathf.Max(m_nextTick + TickInterval, Time.unscaledTime);
                Tick();
            }
        }
        SendDelayed();
    }

    void Tick()
    {
        // Any of the answers can be lost, so the Hello is repeated until both have arrived
        bool inRoom = m_welcomed && m_hasPlayers;
        if (!inRoom && Time.unscaledTime >= m_nextHello)
        {
            m_nextHello = Time.unscaledTime + HelloInterval;
            PlayerDTO me = new PlayerDTO { playerName = userName, color = color };
            Connection.Send(Messages.Hello(new HelloDTO { version = Messages.GameVersion, player = me }));
        }
        else if (!m_welcomed) return;   // the server does not know us yet

        if (inRoom && Time.unscaledTime >= m_nextPing)
        {
            m_nextPing = Time.unscaledTime + PingInterval;
            Connection.Send(Messages.Ping(new PingDTO { time = Connection.Now(), pingMs = PingMs }));
        }
        if (inRoom && OnTick != null) OnTick();
        SendPacket(Connection.WritePacket());
    }

    void ClientThread()
    {
        m_socket = StartClient();
        m_sender = new UdpSender(m_socket);

        try { m_serverEndPoint = ServerEndPoint(); }
        catch (FormatException)
        {
            Debug.Log("[CLIENT] '" + serverIp + "' is not a valid IP address");
            if (m_running) m_sessionOver = true;
            return;
        }

        Debug.Log("[CLIENT] Ready, server is " + m_serverEndPoint);

        Socket socket = m_socket;
        ReceiveLoop();

        // The loop ended by itself, not because of Disconnect()
        if (m_running && socket == m_socket) m_sessionOver = true;
    }

    void SendPacket(byte[] packet)
    {
        if (m_sender == null) return;

        try { m_sender.Send(packet, m_serverEndPoint); }
        catch (SocketException e) { Debug.Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void SendDelayed()
    {
        if (m_sender == null) return;

        try { m_sender.Update(); }
        catch (SocketException e) { Debug.Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void SendLeave()
    {
        if (m_sender == null || m_serverEndPoint == null) return;

        // The socket closes now, so there is no time to know if it arrives
        try
        {
            for (int i = 0; i < LeaveCopies; i++)
            {
                Connection.Send(Messages.Text("LEAVE:"));
                m_sender.SendNow(Connection.WritePacket(), m_serverEndPoint);
            }
        }
        catch (SocketException e) { Debug.Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    public void SendState(ClimberStateDTO state)
    {
        Connection.Send(Messages.ClimberState(state));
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
                    Debug.Log("[CLIENT] No server on " + m_serverEndPoint);
                    return;
                }
                if (m_running) Debug.Log("[CLIENT] Receive failed: " + e.SocketErrorCode);
                return;
            }
            catch (ObjectDisposedException) { return; }
            if (received == 0 || !from.Equals(m_serverEndPoint)) continue;

            byte[] data = new byte[received];
            Array.Copy(buffer, data, received);

            m_inbox.Enqueue(new Packet { data = data, time = Connection.Now() });
        }
    }

    void OnPacketReceived(byte[] data, int time)
    {
        m_lastHeard = m_clock;
        NetDebugOverlay.CountReceived(data.Length);
        foreach (byte[] message in Connection.ReadPacket(data)) OnMessageReceived(message, time);
    }

    void OnMessageReceived(byte[] message, int time)
    {
        MsgType msgType;
        BinaryReader reader;
        if (!Messages.Open(message, out msgType, out reader))
        {
            Debug.Log("[CLIENT] Dropped a message of an unknown type (" + message.Length + " bytes)");
            return;
        }

        switch (msgType)
        {
            case MsgType.Text:
                string text = Messages.ReadText(reader);
                if (text != null) OnTextReceived(text);
                else Debug.Log("[CLIENT] Dropped a broken Text message");
                break;
            case MsgType.Welcome:
                WelcomeDTO welcome;
                if (Messages.ReadWelcome(reader, out welcome)) OnWelcomed(welcome);
                else Debug.Log("[CLIENT] Dropped a broken Welcome message");
                break;
            case MsgType.Refuse:
                string reason = Messages.ReadText(reader);
                if (reason != null && !m_welcomed) OnRefused(reason);
                break;
            case MsgType.Pong:
                PongDTO pong;
                if (Messages.ReadPong(reader, out pong)) OnPong(time - pong.time - pong.waited);
                else Debug.Log("[CLIENT] Dropped a broken Pong message");
                break;
            case MsgType.Player:
                PlayerDTO dto;
                if (Messages.ReadPlayer(reader, out dto)) PlayerData[dto.playerName] = dto;
                else Debug.Log("[CLIENT] Dropped a broken Player message");
                break;
            case MsgType.Replication:
                if (OnReplication != null) OnReplication(reader);
                break;
            case MsgType.GameOver:
                GameOverDTO results;
                if (!Messages.ReadGameOver(reader, out results)) Debug.Log("[CLIENT] Dropped a broken GameOver message");
                else if (OnGameOver != null) OnGameOver(results);
                break;
            case MsgType.GameStart:
                GameStartDTO game;
                if (Messages.ReadGameStart(reader, out game)) OnGameStart(game);
                else Debug.Log("[CLIENT] Dropped a broken GameStart message");
                break;
            default:
                Debug.Log("[CLIENT] Unexpected " + msgType + " message, dropped");
                break;
        }
    }

    void OnWelcomed(WelcomeDTO welcome)
    {
        if (m_welcomed) return;   // every repeated Hello is answered

        m_welcomed = true;
        PlayerId = welcome.playerId;
        PlayerName = welcome.name;
        Debug.Log("[CLIENT] Welcome, I am player " + welcome.playerId + ", " + welcome.name);
        if (OnWelcome != null) OnWelcome(welcome);
    }

    void OnRefused(string reason)
    {
        Debug.Log("[CLIENT] Refused: " + reason);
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

        Connection.Send(Messages.Ready(new ReadyDTO { seed = game.seed }));
        if (game.seed == CurrentGame.seed) return;

        CurrentGame = game;
        RoundEnd = Time.time + game.timeLeft;
        Debug.Log("[CLIENT] Round started, the ID of my capsule is " + game.yourId);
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

            if (changed) Debug.Log("[CLIENT] Players: " + names);
            if (OnPlayersUpdated != null) OnPlayersUpdated(CurrentPlayers);
        }
        else
        {
            Debug.Log("[CLIENT] Received: " + text);
        }
    }

    void StartThread(ThreadStart work)
    {
        Thread t = new Thread(work);
        t.IsBackground = true;
        lock (m_threads) m_threads.Add(t);
        t.Start();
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

    int ReceiveRaw(Socket socket, byte[] buffer, ref EndPoint from)
    {
        return socket.ReceiveFrom(buffer, ref from);
    }
}
