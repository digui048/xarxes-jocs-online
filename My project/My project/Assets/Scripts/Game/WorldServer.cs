using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Host only: the real world. It creates, moves and destroys the objects, and every tick it sends all of
// them to everybody
public class WorldServer : MonoBehaviour
{
    const float TickInterval = 0.05f;   // 20 ticks per second

    SocketsUDPServer m_server;
    List<GameObject> m_prefabs;   // index = type
    float m_nextTick;

    public LinkingContext Linking { get { return m_server != null ? m_server.Linking : null; } }

    public void Begin(SocketsUDPServer server, List<GameObject> prefabs)
    {
        m_server = server;
        m_prefabs = prefabs;
        m_server.OnPlayerJoined += OnPlayerJoined;
        m_server.OnPlayerGone += OnPlayerGone;
    }

    // The next round starts without the objects of this one, also on the other screens
    void OnDestroy()
    {
        if (m_server == null) return;

        m_server.OnPlayerJoined -= OnPlayerJoined;
        m_server.OnPlayerGone -= OnPlayerGone;
        foreach (int id in Linking.Ids.ToList()) Despawn(id);
    }

    public NetObject Spawn(byte type)
    {
        GameObject go = Instantiate(m_prefabs[type]);
        NetObject obj = go.GetComponent<NetObject>();
        obj.type = type;
        obj.id = Linking.Register(go);
        m_server.Replication.MarkCreate(obj.id);
        return obj;
    }

    public void Despawn(int id)
    {
        if (!Linking.Ids.Contains(id)) return;

        GameObject go = Linking.Find(id);
        Linking.Unregister(id);
        m_server.Replication.MarkDestroy(id);
        if (go != null) Destroy(go);   // already gone if the scene is closing
    }

    // The new one needs all that already exists. The others find it and just update it
    void OnPlayerJoined(ClientProxy player)
    {
        foreach (int id in Linking.Ids) m_server.Replication.MarkCreate(id);
    }

    void OnPlayerGone(ClientProxy player, string reason)
    {
        Despawn(player.objectId);
    }

    // True when the last state of every player has arrived
    public bool EverybodyFinished(int hostId)
    {
        foreach (ClientProxy player in m_server.Clients)
            if (player.objectId != 0 && player.objectId != hostId && !(player.hasState && player.state.finished)) return false;
        return true;
    }

    void Update()
    {
        if (m_server == null || Time.time < m_nextTick) return;

        m_nextTick = Mathf.Max(m_nextTick + TickInterval, Time.time);
        Tick();
    }

    void Tick()
    {
        ApplyStates();
        foreach (int id in Linking.Ids) m_server.Replication.MarkUpdate(id);
        foreach (byte[] packet in m_server.Replication.WritePackets()) m_server.BroadcastPacket(packet);
    }

    public void ApplyStates()
    {
        foreach (ClientProxy player in m_server.Clients)
        {
            GameObject go = Linking.Find(player.objectId);
            if (go != null && player.hasState) go.GetComponent<NetClimber>().SetState(player.state);
        }
    }
}
