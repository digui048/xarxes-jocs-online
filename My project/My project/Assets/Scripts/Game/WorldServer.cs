using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Host only: the real world. It creates, moves and destroys the objects, and tells it to the replication of
// every client
public class WorldServer : MonoBehaviour
{
    SocketsUDPServer m_server;
    List<GameObject> m_prefabs;   // index = type
    Beanstalks m_stalks;
    float m_start;

    public event Action<NetClimber> OnClimberMoved;   // once for each input

    public LinkingContext Linking { get { return m_server != null ? m_server.Linking : null; } }

    public void Begin(SocketsUDPServer server, List<GameObject> prefabs, Beanstalks stalks)
    {
        m_server = server;
        m_prefabs = prefabs;
        m_stalks = stalks;
        m_start = Time.unscaledTime;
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

    public bool EverybodyFinished()
    {
        foreach (ClientProxy player in m_server.Clients)
            if (player.objectId != 0 && !player.finished) return false;
        return true;
    }

    void Tick()
    {
        foreach (ClientProxy player in m_server.Clients) ApplyInputs(player);
        foreach (int id in Linking.Ids)
        {
            if (!Linking.Find(id).GetComponent<NetObject>().Moves) continue;
            foreach (ClientProxy player in m_server.Clients) player.replication.MarkUpdate(id);
        }
    }

    // After a loss several come together, and all of them count. But nobody can have played more ticks than
    // the ones that have passed, those wait
    void ApplyInputs(ClientProxy player)
    {
        GameObject go = Linking.Find(player.objectId);
        if (go == null) return;

        NetClimber climber = go.GetComponent<NetClimber>();
        int ticks = (int)((Time.unscaledTime - m_start) / Connection.TickInterval);
        while (player.inputs.Count > 0 && player.inputs.Peek().number <= ticks)
        {
            InputDTO input = player.inputs.Dequeue();
            if (m_server.HasResults) input.key = ClimberKey.None;
            climber.Move(input, m_stalks);
            if (input.finished) player.finished = true;
            if (OnClimberMoved != null) OnClimberMoved(climber);
        }
    }
}
