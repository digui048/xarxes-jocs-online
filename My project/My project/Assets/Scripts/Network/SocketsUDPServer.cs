using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

public class SocketsUDPServer : MonoBehaviour
{
    public int port = 9050;
    public float clientTimeout = 5f;   // seconds of silence before a client is dropped

    const int MaxPlayers = 6;
    const int MaxNameLength = 16;
    const int MaxPacketSize = 64 * 1024;
    const float MaxClockStep = 0.5f;          // seconds
    const float TickInterval = 0.05f;         // seconds, every client gets one packet per tick
    const float StartInterval = 0.2f;         // seconds between copies of GameStart, until the client says it is in
    const float PlayersInterval = 2f;         // seconds between copies of the player list in the waiting room

    // time: when it arrived, taken on the network thread
    struct Packet { public byte[] data; public EndPoint from; public int time; }

    Socket m_socket;
    UdpSender m_sender;
    readonly List<ClientProxy> m_clients = new List<ClientProxy>();   // in the order they joined
    readonly List<Thread> m_threads = new List<Thread>();
    readonly ConcurrentQueue<Packet> m_inbox = new ConcurrentQueue<Packet>();
    volatile bool m_running;
    volatile bool m_listening;
    float m_clock;
    int m_nextId;
    int m_roundSeed;   // 0 in the waiting room
    float m_nextTick;
    float m_nextStart;
    float m_nextPlayers;

    public bool IsRunning { get { return m_running; } }
    public bool IsListening { get { return m_running && m_listening; } }

    public event Action OnTick;   // the last moment to add messages to the packets of this tick
    public event Action<ClientProxy> OnPlayerJoined;
    public event Action<ClientProxy, string> OnPlayerGone;   // who, and "left" or "timed out"

    public float RoundEnd { get; private set; }   // on Time.time
    public IReadOnlyList<ClientProxy> Clients { get { return m_clients; } }

    // They last as long as the server, so a new round does not reuse the IDs or the sequence numbers
    public LinkingContext Linking { get; private set; }
    public ReplicationManagerServer Replication { get; private set; }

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
        m_nextId = 1;
        m_roundSeed = 0;
        Linking = new LinkingContext();
        Replication = new ReplicationManagerServer(Linking);
        StartThread(ServerThread);
    }

    public void Disconnect()
    {
        if (!m_running) return;
        m_running = false;
        m_listening = false;

        // Closing the socket unblocks ReceiveFrom(). No Shutdown(): UDP has no connection
        if (m_socket != null) { try { m_socket.Close(); } catch { } m_socket = null; }
        m_sender = null;

        m_clients.Clear();

        Thread[] threads;
        lock (m_threads) { threads = m_threads.ToArray(); m_threads.Clear(); }
        foreach (Thread t in threads) if (t != Thread.CurrentThread) t.Join(500);

        Debug.Log("[SERVER] Stopped");
    }

    void OnDestroy() { Disconnect(); }

    void Update()
    {
        // If our own window freezes nobody can be heard, so that time does not count as silence
        m_clock += Mathf.Min(Time.unscaledDeltaTime, MaxClockStep);

        Packet packet;
        while (m_inbox.TryDequeue(out packet))
            OnPacketReceived(packet.data, packet.from, packet.time);

        // After the queue, so the packets waiting in it already count
        if (m_running) CheckTimeouts();

        if (m_running && Time.unscaledTime >= m_nextTick)
        {
            m_nextTick = Mathf.Max(m_nextTick + TickInterval, Time.unscaledTime);
            Tick();
        }
        SendDelayed();
    }

    void ServerThread()
    {
        try { m_socket = StartServer(); }
        catch (SocketException e)
        {
            Debug.Log("[SERVER] Could not start: " + e.SocketErrorCode +
                (e.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? " (port " + port + " is still used by another instance)" : ""));
            m_running = false;
            return;
        }
        Debug.Log("[SERVER] Listening on " + port);
        m_sender = new UdpSender(m_socket);
        m_listening = true;

        ReceiveLoop();
    }

    void Tick()
    {
        if (m_roundSeed != 0) SendGameStarts();
        else RepeatPlayers();

        if (OnTick != null) OnTick();
        foreach (ClientProxy c in m_clients)
        {
            AnswerPing(c);
            SendPacket(c.connection.WritePacket(), c.address);
        }
    }

    void AnswerPing(ClientProxy client)
    {
        if (client.ping == null) return;

        int waited = Connection.Now() - client.pingArrived;
        client.connection.Send(Messages.Pong(new PongDTO { time = client.ping.Value.time, waited = waited }));
        client.ping = null;
    }

    void SendPacket(byte[] packet, EndPoint to)
    {
        if (m_sender == null) return;

        try { m_sender.Send(packet, to); }
        catch (SocketException e) { Debug.Log("[SERVER] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void SendDelayed()
    {
        if (m_sender == null) return;

        try { m_sender.Update(); }
        catch (SocketException e) { Debug.Log("[SERVER] Send failed: " + e.SocketErrorCode); }
        catch (ObjectDisposedException) { }
    }

    void ReceiveLoop()
    {
        byte[] buffer = new byte[MaxPacketSize];

        while (m_running)
        {
            // ReceiveFrom() fills it with the sender's address
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            int received;
            try { received = ReceiveRaw(m_socket, buffer, ref from); }
            catch (SocketException e)
            {
                // Windows reports an earlier SendTo to a closed port here, ignore it
                if (e.SocketErrorCode == SocketError.ConnectionReset) continue;
                if (m_running) Debug.Log("[SERVER] Receive failed: " + e.SocketErrorCode);
                return;
            }
            catch (ObjectDisposedException) { return; }
            if (received == 0) continue;

            byte[] data = new byte[received];
            Array.Copy(buffer, data, received);

            m_inbox.Enqueue(new Packet { data = data, from = from, time = Connection.Now() });
        }
    }

    void StartThread(ThreadStart work)
    {
        Thread t = new Thread(work);
        t.IsBackground = true;
        lock (m_threads) m_threads.Add(t);
        t.Start();
    }

    Socket StartServer()
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Any, port));   // no Listen: UDP has no connections
        return socket;
    }

    int ReceiveRaw(Socket socket, byte[] buffer, ref EndPoint from)
    {
        return socket.ReceiveFrom(buffer, ref from);
    }

    void OnPacketReceived(byte[] data, EndPoint from, int time)
    {
        NetDebugOverlay.CountReceived(data.Length);

        ClientProxy client = FindClient(from);
        if (client == null)
        {
            OnStrangerPacket(data, from);
            return;
        }

        // Any packet proves that the client is alive
        client.lastSeen = m_clock;
        foreach (byte[] message in client.connection.ReadPacket(data)) OnMessageReceived(message, client, time);
    }

    // Only a Hello can come from somebody who is not in the room. A player who was dropped gets no answer,
    // and times out on its side too
    void OnStrangerPacket(byte[] data, EndPoint from)
    {
        Connection connection = new Connection();
        foreach (byte[] message in connection.ReadPacket(data))
        {
            MsgType msgType;
            BinaryReader reader;
            HelloDTO hello;
            if (!Messages.Open(message, out msgType, out reader) || msgType != MsgType.Hello) continue;
            if (Messages.ReadHello(reader, out hello)) OnHello(hello, from, connection);
            else Debug.Log("[SERVER] Dropped a broken Hello message from " + from);
            return;
        }
    }

    void OnMessageReceived(byte[] message, ClientProxy client, int time)
    {
        MsgType msgType;
        BinaryReader reader;
        if (!Messages.Open(message, out msgType, out reader))
        {
            Debug.Log("[SERVER] Dropped a message of an unknown type from " + client.Name + " (" + message.Length + " bytes)");
            return;
        }

        switch (msgType)
        {
            case MsgType.Hello:
                Welcome(client);   // it repeats it until it gets the answer
                break;
            case MsgType.Ping:
                PingDTO ping;
                if (!Messages.ReadPing(reader, out ping)) break;
                client.pingMs = ping.pingMs;
                client.ping = ping;
                client.pingArrived = time;
                break;
            case MsgType.Ready:
                ReadyDTO ready;
                if (Messages.ReadReady(reader, out ready)) client.readySeed = ready.seed;
                break;
            case MsgType.Text:
                if (Messages.ReadText(reader) == "LEAVE:") RemoveClient(client, "left");
                break;
            case MsgType.ClimberState:
                ClimberStateDTO state;
                if (Messages.ReadClimberState(reader, out state)) OnClimberState(state, client);
                break;
            default:
                Debug.Log("[SERVER] Unexpected " + msgType + " message, dropped");
                break;
        }
    }

    void OnHello(HelloDTO hello, EndPoint from, Connection connection)
    {
        if (hello.version == Messages.GameVersion) hello.player.playerName = CleanName(hello.player.playerName);

        string reason = RefuseReason(hello);
        if (reason != null)
        {
            Debug.Log("[SERVER] Refused " + from + ": " + reason);
            connection.Send(Messages.Refuse(reason));
            SendPacket(connection.WritePacket(), from);
            return;
        }

        hello.player.color = FreeColor(hello.player.color);
        ClientProxy client = new ClientProxy
        {
            address = from, connection = connection, playerId = m_nextId++, data = hello.player, lastSeen = m_clock,
        };
        m_clients.Add(client);
        Debug.Log("[SERVER] " + client.Name + " joined from " + from + " as player " + client.playerId);
        if (OnPlayerJoined != null) OnPlayerJoined(client);
        Welcome(client);
    }

    void Welcome(ClientProxy client)
    {
        client.connection.Send(Messages.Welcome(new WelcomeDTO { playerId = client.playerId, name = client.Name }));
        BroadcastPlayers();
    }

    // Only of its own capsule, and never going back to an older one
    void OnClimberState(ClimberStateDTO state, ClientProxy client)
    {
        if (client.objectId == 0 || state.id != client.objectId) return;
        if (client.hasState && state.sequence <= client.state.sequence) return;

        client.state = state;
        client.hasState = true;
    }

    // null if the player can come in
    string RefuseReason(HelloDTO hello)
    {
        if (hello.version != Messages.GameVersion) return "The room uses another version of the game";
        if (m_clients.Count >= MaxPlayers) return "The room is full (" + MaxPlayers + " players)";
        if (FindClient(hello.player.playerName) != null) return "The name '" + hello.player.playerName + "' is already taken";
        return null;
    }

    string CleanName(string name)
    {
        // A comma would break the PLAYERS list, and < > are the tags of the texts
        name = name.Replace(",", "").Replace("<", "").Replace(">", "").Trim();
        if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength).Trim();
        if (name.Length > 0) return name;

        int number = 1;
        while (FindClient("Player " + number) != null) number++;
        return "Player " + number;
    }

    // The one it asked for, or the next one that nobody has
    byte FreeColor(int wanted)
    {
        int color = wanted % CapsuleColors.Count;
        for (int i = 0; i < CapsuleColors.Count && m_clients.Exists(c => c.data.color == color); i++)
            color = (color + 1) % CapsuleColors.Count;
        return (byte)color;
    }

    // Nobody has a capsule yet, the game creates them
    public GameStartDTO NewRound(float duration)
    {
        m_roundSeed = new System.Random().Next(1, int.MaxValue);
        RoundEnd = Time.time + duration;
        m_nextStart = 0f;
        foreach (ClientProxy c in m_clients)
        {
            c.objectId = 0;
            c.hasState = false;
        }
        Debug.Log("[SERVER] Round started with " + m_clients.Count + " players");
        return new GameStartDTO { seed = m_roundSeed, timeLeft = duration };
    }

    // To whoever has not said that it is in the round: its GameStart was lost, or it has just joined
    void SendGameStarts()
    {
        if (Time.unscaledTime < m_nextStart) return;
        m_nextStart = Time.unscaledTime + StartInterval;

        GameStartDTO game = new GameStartDTO { seed = m_roundSeed, timeLeft = Mathf.Max(0f, RoundEnd - Time.time) };
        foreach (ClientProxy c in m_clients)
        {
            if (c.readySeed == m_roundSeed) continue;
            game.yourId = c.objectId;
            c.connection.Send(Messages.GameStart(game));
        }
    }

    // The last one can be lost, and nothing else would correct it
    void RepeatPlayers()
    {
        if (Time.unscaledTime < m_nextPlayers) return;
        m_nextPlayers = Time.unscaledTime + PlayersInterval;
        BroadcastPlayers();
    }

    public void BroadcastGameOver(GameOverDTO results)
    {
        Broadcast(Messages.GameOver(results));
    }

    void RemoveClient(ClientProxy client, string reason)
    {
        m_clients.Remove(client);
        BroadcastPlayers();

        Debug.Log("[SERVER] " + client.Name + " " + reason);
        if (OnPlayerGone != null) OnPlayerGone(client, reason);
    }

    // A closed window or a crash sends no LEAVE:
    void CheckTimeouts()
    {
        foreach (ClientProxy c in m_clients) c.connection.delivery.ProcessTimedOutPackets();

        // backwards because we remove while looping
        for (int i = m_clients.Count - 1; i >= 0; i--)
            if (SilenceOf(m_clients[i]) > clientTimeout) RemoveClient(m_clients[i], "timed out");
    }

    public float SilenceOf(ClientProxy client)
    {
        return m_clock - client.lastSeen;
    }

    ClientProxy FindClient(EndPoint address)
    {
        return m_clients.Find(c => c.address.Equals(address));
    }

    ClientProxy FindClient(string name)
    {
        return m_clients.Find(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public string[] GetPlayerNames()
    {
        return m_clients.ConvertAll(c => c.Name).ToArray();
    }

    // Everybody's data goes before the list, so the clients have it when the list arrives
    void BroadcastPlayers()
    {
        foreach (ClientProxy c in m_clients) Broadcast(Messages.Player(c.data));
        Broadcast(Messages.Text("PLAYERS:" + string.Join(",", GetPlayerNames())));
    }

    public void Broadcast(byte[] message)
    {
        foreach (ClientProxy c in m_clients) c.connection.Send(message);
    }
}
