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
    const int MaxChatLength = 200;
    const int MaxPacketSize = 64 * 1024;
    const float MaxClockStep = 0.5f;          // seconds
    const float CrashSilence = 1f;            // seconds. Somebody who is still there sends 20 packets in that time
    const int LeaveCopies = 3;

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
    int m_roundSeed;         // 0 in the waiting room
    GameOverDTO m_results;   // of the current round, once it has finished
    float m_nextTick;

    public bool IsRunning { get { return m_running; } }
    public bool IsListening { get { return m_running && m_listening; } }

    // How much of the time until the next tick has passed, from 0 to 1
    public float TickPart { get { return Mathf.Clamp01(1f - (m_nextTick - Time.unscaledTime) / Connection.TickInterval); } }

    public event Action OnTick;   // the last moment to add messages to the packets of this tick
    public event Action<ClientProxy> OnPlayerJoined;
    public event Action<ClientProxy> OnPlayerGone;

    public float RoundStart { get; private set; }   // after the countdown. Both on Time.unscaledTime
    public float RoundEnd { get; private set; }
    public int CurrentTick { get; private set; }
    public bool HasResults { get { return m_results.results != null; } }
    public IReadOnlyList<ClientProxy> Clients { get { return m_clients; } }

    // It lasts as long as the server, so a new round does not reuse the IDs
    public LinkingContext Linking { get; private set; }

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
        StartThread(ServerThread);
    }

    public void Disconnect()
    {
        if (!m_running) return;
        m_running = false;
        m_listening = false;

        // The socket closes now, so there is no time to know if it arrives
        for (int i = 0; i < LeaveCopies; i++) SendLeave();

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
            m_nextTick = Mathf.Max(m_nextTick + Connection.TickInterval, Time.unscaledTime);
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
        CurrentTick++;
        if (OnTick != null) OnTick();
        foreach (ClientProxy c in m_clients)
        {
            AnswerPing(c);
            byte[] world = c.replication.WritePacket(CurrentTick);
            if (world != null) c.connection.Send(world);

            int packet;
            byte[] data = c.connection.WritePacket(out packet);
            if (world != null) c.replication.OnSent(packet);
            SendPacket(data, c.address);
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

    void SendLeave()
    {
        if (m_sender == null) return;

        foreach (ClientProxy c in m_clients)
        {
            c.connection.Send(Messages.Leave());
            try { m_sender.SendNow(c.connection.WritePacket(out _), c.address); }
            catch (SocketException e) { Debug.Log("[SERVER] Send failed: " + e.SocketErrorCode); }
            catch (ObjectDisposedException) { }
        }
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
                break;   // a copy, the Welcome is already on its way
            case MsgType.Ping:
                PingDTO ping;
                if (!Messages.ReadPing(reader, out ping)) break;
                client.pingMs = ping.pingMs;
                client.ping = ping;
                client.pingArrived = time;
                break;
            case MsgType.Chat:
                string text = Messages.ReadText(reader);
                if (!string.IsNullOrWhiteSpace(text)) OnChat(text.Trim(), client);
                break;
            case MsgType.Ready:
                ReadyDTO ready;
                if (Messages.ReadReady(reader, out ready) && ready.seed == m_roundSeed) OnReady(client);
                break;
            case MsgType.Leave:
                RemoveClient(client, "left");
                break;
            case MsgType.Shot:
                ShotDTO shot;
                if (Messages.ReadShot(reader, out shot) && client.ready) client.shots.Enqueue(shot);
                break;
            case MsgType.Input:
                InputDTO input;
                if (Messages.ReadInput(reader, out input) && client.ready) client.inputs.Enqueue(input);
                break;
            default:
                Debug.Log("[SERVER] Unexpected " + msgType + " message, dropped");
                break;
        }
    }

    void OnHello(HelloDTO hello, EndPoint from, Connection connection)
    {
        if (hello.version == Messages.GameVersion)
        {
            hello.player.playerName = CleanName(hello.player.playerName);
            RemoveCrashed(hello.player.playerName, from);
        }

        string reason = RefuseReason(hello);
        if (reason != null)
        {
            Debug.Log("[SERVER] Refused " + from + ": " + reason);
            connection.Send(Messages.Refuse(reason));
            SendPacket(connection.WritePacket(out _), from);
            return;
        }

        hello.player.color = FreeColor(hello.player.color);
        ClientProxy client = new ClientProxy
        {
            address = from, connection = connection, replication = new ReplicationManagerServer(Linking),
            playerId = m_nextId++, data = hello.player, lastSeen = m_clock,
        };
        connection.delivery.onDeliverySuccess += client.replication.HandleDeliverySuccess;
        connection.delivery.onDeliveryFailure += client.replication.HandleDeliveryFailure;
        m_clients.Add(client);
        Debug.Log("[SERVER] " + client.Name + " joined from " + from + " as player " + client.playerId);

        connection.SendReliable(Messages.Welcome(new WelcomeDTO { playerId = client.playerId, name = client.Name }));
        BroadcastPlayers();
        if (OnPlayerJoined != null) OnPlayerJoined(client);

        if (m_roundSeed != 0) SendGameStart(client);
        if (HasResults) connection.SendReliable(Messages.GameOver(m_results));
    }

    void OnChat(string text, ClientProxy client)
    {
        if (text.Length > MaxChatLength) text = text.Substring(0, MaxChatLength);
        Announce(client.Name + ": " + text);
    }

    void Announce(string line)
    {
        Debug.Log("[SERVER] " + line);
        BroadcastReliable(Messages.Chat(line));
    }

    // The inputs that came before this were for the capsule of the last round
    void OnReady(ClientProxy client)
    {
        client.ready = true;
        client.replication.Begin();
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
        name = name.Replace("<", "").Replace(">", "").Trim();   // they are the tags of the texts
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

    // Nobody has a capsule yet. The game creates them and then calls StartRound
    public GameStartDTO NewRound(float countdown, float duration)
    {
        m_roundSeed = new System.Random().Next(1, int.MaxValue);
        RoundStart = Time.unscaledTime + countdown;
        RoundEnd = RoundStart + duration;
        m_results = new GameOverDTO();
        foreach (ClientProxy c in m_clients)
        {
            c.objectId = 0;
            c.ready = false;
            c.finished = false;
            c.inputs.Clear();
            c.shots.Clear();
            c.replication.Stop();
        }
        Debug.Log("[SERVER] Round started with " + m_clients.Count + " players");
        return new GameStartDTO { seed = m_roundSeed, timeLeft = countdown + duration };
    }

    public void StartRound()
    {
        foreach (ClientProxy c in m_clients) SendGameStart(c);
    }

    void SendGameStart(ClientProxy client)
    {
        client.connection.SendReliable(Messages.GameStart(new GameStartDTO
        {
            seed = m_roundSeed, timeLeft = Mathf.Max(0f, RoundEnd - Time.unscaledTime), yourId = client.objectId,
        }));
    }

    public void SendShotResult(ShotResultDTO result)
    {
        BroadcastReliable(Messages.ShotResult(result));
    }

    // Who joins from now on gets them too
    public void EndRound(GameOverDTO results)
    {
        m_results = results;
        BroadcastReliable(Messages.GameOver(results));
    }

    void RemoveClient(ClientProxy client, string reason)
    {
        m_clients.Remove(client);
        BroadcastPlayers();

        Announce(client.Name + " " + reason);
        if (OnPlayerGone != null) OnPlayerGone(client);
    }

    // Somebody whose game crashed can come back with the same name, without waiting for the timeout
    void RemoveCrashed(string name, EndPoint from)
    {
        ClientProxy old = FindClient(name);
        if (old == null || SilenceOf(old) < CrashSilence) return;
        if (((IPEndPoint)old.address).Address.Equals(((IPEndPoint)from).Address)) RemoveClient(old, "timed out");
    }

    // A crash sends no Leave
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

    void BroadcastPlayers()
    {
        BroadcastReliable(Messages.PlayerList(m_clients.ConvertAll(c => c.data)));
    }

    void BroadcastReliable(byte[] message)
    {
        foreach (ClientProxy c in m_clients) c.connection.SendReliable(message);
    }
}
