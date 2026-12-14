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

    const float PingInterval = 0.25f; // seconds
    const float HelloInterval = 0.25f;   // seconds
    const float ServerTimeout = 5f;   // seconds of silence before the server counts as gone
    const float MaxClockStep = 0.5f;  // seconds
    const int LeaveCopies = 3;
    const int MaxChatLines = 100;

    public List<PlayerDTO> Players { get; private set; } = new List<PlayerDTO>();
    public List<string> ChatHistory { get; } = new List<string>();
    public GameStartDTO CurrentGame { get; private set; }
    public GameOverDTO LastResults { get; private set; }   // they can arrive before the game scene is ready
    public float RoundEnd { get; private set; }     // on Time.unscaledTime
    public string PlayerName { get; private set; }  // the server can change the one we asked for
    public int PlayerId { get; private set; }   // the server gives it in Welcome
    public int PingMs { get; private set; }
    public string RefuseReason { get; private set; }   // null if the server did not refuse us

    // How much of the time until the next tick has passed, from 0 to 1
    public float TickPart { get { return Mathf.Clamp01(1f - (m_nextTick - Time.unscaledTime) / Connection.TickInterval); } }

    public event Action OnTick;   // the last moment to add messages to the packet of this tick
    public event Action<WelcomeDTO> OnWelcome;
    public event Action<int> OnPingMeasured;
    public event Action OnPlayersUpdated;
    public event Action OnChatUpdated;
    public event Action<GameStartDTO> OnGameStarted;
    public event Action<BinaryReader> OnReplication;
    public event Action<ShotResultDTO> OnShotResult;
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
        m_serverEndPoint = null;
        m_nextHello = 0f;
        m_nextPing = 0f;
        Connection = new Connection();
        PingMs = 0;
        RefuseReason = null;

        Players.Clear();
        ChatHistory.Clear();
        CurrentGame = new GameStartDTO();
        LastResults = new GameOverDTO();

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

        Players.Clear();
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
                m_nextTick = Mathf.Max(m_nextTick + Connection.TickInterval, Time.unscaledTime);
                Tick();
            }
        }
        SendDelayed();
    }

    void Tick()
    {
        if (!m_welcomed)
        {
            // The server does not know us yet, so this one is repeated by hand
            if (Time.unscaledTime < m_nextHello) return;
            m_nextHello = Time.unscaledTime + HelloInterval;
            PlayerDTO me = new PlayerDTO { playerName = userName, color = color };
            Connection.Send(Messages.Hello(new HelloDTO { version = Messages.GameVersion, player = me }));
        }
        else
        {
            if (Time.unscaledTime >= m_nextPing)
            {
                m_nextPing = Time.unscaledTime + PingInterval;
                Connection.Send(Messages.Ping(new PingDTO { time = Connection.Now(), pingMs = PingMs }));
            }
            if (OnTick != null) OnTick();
        }
        SendPacket(Connection.WritePacket(out _));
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
                Connection.Send(Messages.Leave());
                m_sender.SendNow(Connection.WritePacket(out _), m_serverEndPoint);
            }
        }
        catch (SocketException e) { Debug.Log("[CLIENT] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    // The server sends it back to everybody, so it is not added to the history here
    public void SendChat(string text)
    {
        if (m_welcomed && !string.IsNullOrWhiteSpace(text)) Connection.SendReliable(Messages.Chat(text));
    }

    public void SendReady()
    {
        Connection.SendReliable(Messages.Ready(new ReadyDTO { seed = CurrentGame.seed }));
    }

    public void SendInput(InputDTO input)
    {
        Connection.SendReliable(Messages.Input(input));
    }

    public void SendShot(ShotDTO shot)
    {
        Connection.SendReliable(Messages.Shot(shot));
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
            case MsgType.Chat:
                string line = Messages.ReadText(reader);
                if (line != null) OnChatLine(line);
                else Debug.Log("[CLIENT] Dropped a broken Chat message");
                break;
            case MsgType.Leave:
                Debug.Log("[CLIENT] The server has closed the room");
                m_sessionOver = true;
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
            case MsgType.PlayerList:
                List<PlayerDTO> players;
                if (Messages.ReadPlayerList(reader, out players)) OnPlayerList(players);
                else Debug.Log("[CLIENT] Dropped a broken PlayerList message");
                break;
            case MsgType.Replication:
                if (OnReplication != null) OnReplication(reader);
                break;
            case MsgType.ShotResult:
                ShotResultDTO shot;
                if (!Messages.ReadShotResult(reader, out shot)) Debug.Log("[CLIENT] Dropped a broken ShotResult message");
                else if (OnShotResult != null) OnShotResult(shot);
                break;
            case MsgType.GameOver:
                GameOverDTO results;
                if (Messages.ReadGameOver(reader, out results)) OnResults(results);
                else Debug.Log("[CLIENT] Dropped a broken GameOver message");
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
        CurrentGame = game;
        RoundEnd = Time.unscaledTime + game.timeLeft;
        Debug.Log("[CLIENT] Round started, the ID of my capsule is " + game.yourId);
        if (OnGameStarted != null) OnGameStarted(game);
    }

    void OnResults(GameOverDTO results)
    {
        LastResults = results;
        if (OnGameOver != null) OnGameOver(results);
    }

    void OnPlayerList(List<PlayerDTO> players)
    {
        Players = players;
        Debug.Log("[CLIENT] Players: " + string.Join(", ", players.ConvertAll(p => p.playerName)));
        if (OnPlayersUpdated != null) OnPlayersUpdated();
    }

    void OnChatLine(string line)
    {
        ChatHistory.Add(line);
        if (ChatHistory.Count > MaxChatLines) ChatHistory.RemoveAt(0);
        if (OnChatUpdated != null) OnChatUpdated();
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
