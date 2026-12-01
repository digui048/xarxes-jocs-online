using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public enum ReplicationAction : byte { Create = 1, Update = 2, Destroy = 3 }

// The game marks what happened to each object, and once per tick all of it goes out:
// [Replication][sequence][count], and for each object [id][action][type][fields], a Destroy only [id][action]
public class ReplicationManagerServer
{
    const float RepeatTime = 1f;       // seconds that a Create or a Destroy is repeated, in case some are lost
    const int MaxPacketSize = 1200;    // a bigger one would be split by the network, and lost if any part is lost
    const int HeaderSize = 9;

    readonly LinkingContext m_linking;
    readonly Dictionary<int, ReplicationAction> m_pending = new Dictionary<int, ReplicationAction>();
    readonly Dictionary<int, (ReplicationAction action, float until)> m_repeat =
        new Dictionary<int, (ReplicationAction, float)>();
    int m_sequence;

    public Func<float> clock = () => Time.time;   // the test scene uses its own

    public ReplicationManagerServer(LinkingContext linking) { m_linking = linking; }

    public void MarkCreate(int id)
    {
        Mark(id, ReplicationAction.Create);
    }

    public void MarkDestroy(int id)
    {
        Mark(id, ReplicationAction.Destroy);
    }

    // A Create or a Destroy of the same tick wins
    public void MarkUpdate(int id)
    {
        if (!m_pending.ContainsKey(id)) m_pending[id] = ReplicationAction.Update;
    }

    void Mark(int id, ReplicationAction action)
    {
        m_pending[id] = action;
        m_repeat[id] = (action, clock() + RepeatTime);
    }

    // Everything in one packet, whatever its size
    public byte[] WritePacket()
    {
        return Write(int.MaxValue)[0];
    }

    // In as many packets as it needs, each one with its own header
    public List<byte[]> WritePackets()
    {
        return Write(MaxPacketSize);
    }

    List<byte[]> Write(int maxSize)
    {
        foreach (int id in m_repeat.Keys.ToList())
        {
            if (clock() > m_repeat[id].until) m_repeat.Remove(id);
            else m_pending[id] = m_repeat[id].action;
        }

        List<byte[]> packets = new List<byte[]>();
        MemoryStream entries = new MemoryStream();
        int count = 0;

        foreach (KeyValuePair<int, ReplicationAction> pending in m_pending)
        {
            byte[] entry = WriteEntry(pending.Key, pending.Value);
            if (entry == null) continue;

            if (count > 0 && HeaderSize + entries.Length + entry.Length > maxSize)
            {
                packets.Add(WithHeader(entries, count));
                entries.SetLength(0);
                count = 0;
            }
            entries.Write(entry, 0, entry.Length);
            count++;
        }
        if (count > 0 || packets.Count == 0) packets.Add(WithHeader(entries, count));

        m_pending.Clear();
        return packets;
    }

    byte[] WithHeader(MemoryStream entries, int count)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)MsgType.Replication);
        writer.Write(m_sequence++);
        writer.Write(count);
        writer.Write(entries.ToArray());

        return stream.ToArray();
    }

    // null if the object does not exist any more
    byte[] WriteEntry(int id, ReplicationAction action)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write(id);
        writer.Write((byte)action);
        if (action == ReplicationAction.Destroy) return stream.ToArray();

        GameObject go = m_linking.Find(id);
        if (go == null) return null;

        NetObject obj = go.GetComponent<NetObject>();
        writer.Write(obj.type);
        obj.Write(writer);
        return stream.ToArray();
    }
}
