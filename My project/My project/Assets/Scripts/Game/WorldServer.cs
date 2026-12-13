using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Host only: the real world. It creates, moves and destroys the objects, and tells it to the replication of
// every client
public class WorldServer : MonoBehaviour
{
    SocketsUDPServer m_server;
    List<GameObject> m_prefabs;   // index = type

    public LinkingContext Linking { get { return m_server != null ? m_server.Linking : null; } }

    public void Begin(SocketsUDPServer server, List<GameObject> prefabs)
    {
        m_server = server;
        m_prefabs = prefabs;
        m_server.OnTick += Tick;
        m_server.OnPlayerGone += OnPlayerGone;
    }

    // The next round starts without the objects of this one
    void OnDestroy()
    {
        if (m_server == null) return;

        m_server.OnTick -= Tick;
        m_server.OnPlayerGone -= OnPlayerGone;
        foreach (int id in Linking.Ids.ToList()) Despawn(id);
    }

    public NetObject Spawn(byte type)
    {
        GameObject go = Instantiate(m_prefabs[type]);
        NetObject obj = go.GetComponent<NetObject>();
        obj.type = type;
        obj.id = Linking.Register(go);
        foreach (ClientProxy player in m_server.Clients) player.replication.MarkCreate(obj.id);
        return obj;
    }

    public void Despawn(int id)
    {
        if (!Linking.Ids.Contains(id)) return;

        GameObject go = Linking.Find(id);
        Linking.Unregister(id);
        foreach (ClientProxy player in m_server.Clients) player.replication.MarkDestroy(id);
        if (go != null) Destroy(go);   // already gone if the scene is closing
    }

    void OnPlayerGone(ClientProxy player)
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

    void Tick()
    {
        ApplyStates();
        foreach (int id in Linking.Ids)
        {
            if (!Linking.Find(id).GetComponent<NetObject>().Moves) continue;
            foreach (ClientProxy player in m_server.Clients) player.replication.MarkUpdate(id);
        }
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
