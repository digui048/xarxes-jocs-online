using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public enum ReplicationAction : byte { Create = 1, Update = 2, Destroy = 3 }

// What one client has to know about the world. The game marks what happens to each object, and once per tick
// it goes out: [Replication][tick][count], and for each object [id][action][type][fields], a Destroy only [id][action].
// What was in a lost packet is marked again, until it arrives
public class ReplicationManagerServer
{
    const int MaxBytes = 600;   // of a packet, the rest is for the events. What does not fit waits for the next one

    readonly LinkingContext m_linking;
    readonly Dictionary<int, ReplicationAction> m_pending = new Dictionary<int, ReplicationAction>();
    readonly Dictionary<int, List<(int id, ReplicationAction action)>> m_carried =   // packet -> what it took
        new Dictionary<int, List<(int, ReplicationAction)>>();
    List<(int id, ReplicationAction action)> m_written;
    bool m_active;

    public ReplicationManagerServer(LinkingContext linking) { m_linking = linking; }

    // The client is ready for the world, and the first thing it needs is all that already exists
    public void Begin()
    {
        Stop();
        m_active = true;
        foreach (int id in m_linking.Ids) MarkCreate(id);
    }

    public void Stop()
    {
        m_active = false;
        m_pending.Clear();
        m_carried.Clear();
    }

    public void MarkCreate(int id)
    {
        if (m_active) m_pending[id] = ReplicationAction.Create;
    }

    public void MarkDestroy(int id)
    {
        if (m_active) m_pending[id] = ReplicationAction.Destroy;
    }

    // A Create or a Destroy of the same tick wins
    public void MarkUpdate(int id)
    {
        if (m_active && !m_pending.ContainsKey(id)) m_pending[id] = ReplicationAction.Update;
    }

    // tick: the moment of the server these states belong to. null if there is nothing to send
    public byte[] WritePacket(int tick)
    {
        MemoryStream entries = new MemoryStream();
        m_written = new List<(int, ReplicationAction)>();

        foreach (KeyValuePair<int, ReplicationAction> pending in m_pending.OrderBy(p => p.Value == ReplicationAction.Update))
        {
            byte[] entry = WriteEntry(pending.Key, pending.Value);
            if (m_written.Count > 0 && entries.Length + entry.Length > MaxBytes) break;

            entries.Write(entry, 0, entry.Length);
            m_written.Add((pending.Key, pending.Value));
        }
        if (m_written.Count == 0) return null;
        foreach ((int id, ReplicationAction action) in m_written) m_pending.Remove(id);

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)MsgType.Replication);
        writer.Write(tick);
        writer.Write((byte)m_written.Count);
        writer.Write(entries.ToArray());

        return stream.ToArray();
    }

    byte[] WriteEntry(int id, ReplicationAction action)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(id);
        writer.Write((byte)action);
        if (action != ReplicationAction.Destroy)
        {
            NetObject obj = m_linking.Find(id).GetComponent<NetObject>();
            writer.Write(obj.type);
            obj.Write(writer);
        }
        return stream.ToArray();
    }

    // The packet that took what WritePacket wrote
    public void OnSent(int packet)
    {
        m_carried[packet] = m_written;
    }

    public void HandleDeliverySuccess(int packet)
    {
        m_carried.Remove(packet);
    }

    // It is written again with the fields of that moment, so nothing old is sent. A Create or an Update of an
    // object that is gone is not needed any more, its Destroy is marked or on its way
    public void HandleDeliveryFailure(int packet)
    {
        List<(int id, ReplicationAction action)> lost;
        if (!m_carried.TryGetValue(packet, out lost)) return;
        m_carried.Remove(packet);

        foreach ((int id, ReplicationAction action) in lost)
        {
            if (action == ReplicationAction.Destroy) MarkDestroy(id);
            else if (m_linking.Find(id) == null) continue;
            else if (action == ReplicationAction.Create) MarkCreate(id);
            else MarkUpdate(id);
        }
    }
}
