using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public enum ReplicationAction : byte { Create = 1, Update = 2, Destroy = 3 }

// The game marks what happened to each object, and once per tick all of it goes out in one packet:
// [Replication][sequence][count], and for each object [id][action][type][fields], a Destroy only [id][action]
public class ReplicationManagerServer
{
    const float RepeatTime = 1f;   // seconds that a Create or a Destroy is repeated, in case some are lost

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

    public byte[] WritePacket()
    {
        foreach (int id in m_repeat.Keys.ToList())
        {
            if (clock() > m_repeat[id].until) m_repeat.Remove(id);
            else m_pending[id] = m_repeat[id].action;
        }

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)MsgType.Replication);
        writer.Write(m_sequence++);
        writer.Write(m_pending.Count);

        foreach (KeyValuePair<int, ReplicationAction> entry in m_pending)
        {
            writer.Write(entry.Key);
            writer.Write((byte)entry.Value);
            if (entry.Value == ReplicationAction.Destroy) continue;

            NetObject obj = m_linking.Find(entry.Key).GetComponent<NetObject>();
            writer.Write(obj.type);
            obj.Write(writer);
        }

        m_pending.Clear();
        return stream.ToArray();
    }
}
