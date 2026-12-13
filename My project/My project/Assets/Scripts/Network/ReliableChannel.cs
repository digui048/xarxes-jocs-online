using System;
using System.Collections.Generic;
using System.IO;

// Messages that have to arrive, once and in order. Every packet carries all the ones without an ack, so
// after a loss they are already in the next one: [type][count], and for each message [id][length][message]
public class ReliableChannel
{
    const int MaxMessages = 32;
    const int MaxBytes = 600;   // of a packet, the rest is for the world

    readonly MsgType m_type;
    readonly List<(int id, byte[] data)> m_unacked = new List<(int, byte[])>();   // oldest first
    readonly Dictionary<int, int> m_newestIn = new Dictionary<int, int>();        // packet -> its newest message
    int m_nextId;
    int m_newestWritten;
    int m_nextExpected;

    public int Unacked { get { return m_unacked.Count; } }

    public ReliableChannel(MsgType type) { m_type = type; }

    public void Send(byte[] data)
    {
        m_unacked.Add((m_nextId++, data));
    }

    // null if there is nothing to send
    public byte[] WritePacket()
    {
        if (m_unacked.Count == 0) return null;

        int count = 0;
        int bytes = 0;
        while (count < m_unacked.Count && count < MaxMessages && (count == 0 || bytes + m_unacked[count].data.Length <= MaxBytes))
            bytes += m_unacked[count++].data.Length;

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        writer.Write((byte)m_type);
        writer.Write((byte)count);
        for (int i = 0; i < count; i++)
        {
            writer.Write(m_unacked[i].id);
            writer.Write((ushort)m_unacked[i].data.Length);
            writer.Write(m_unacked[i].data);
        }
        m_newestWritten = m_unacked[count - 1].id;

        return stream.ToArray();
    }

    // The packet that took what WritePacket wrote
    public void OnSent(int packet)
    {
        m_newestIn[packet] = m_newestWritten;
    }

    public void HandleDeliverySuccess(int packet)
    {
        int newest;
        if (!m_newestIn.TryGetValue(packet, out newest)) return;

        m_newestIn.Remove(packet);
        m_unacked.RemoveAll(m => m.id <= newest);
    }

    // Its messages are still in the list, so there is nothing to send again here
    public void HandleDeliveryFailure(int packet)
    {
        m_newestIn.Remove(packet);
    }

    // After the type byte
    public void ReadPacket(BinaryReader reader, Action<byte[]> handle)
    {
        int count = reader.ReadByte();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            int length = reader.ReadUInt16();
            byte[] data = reader.ReadBytes(length);
            if (data.Length < length) throw new EndOfStreamException();

            if (id < m_nextExpected) continue;   // a copy
            m_nextExpected = id + 1;
            handle(data);
        }
    }
}
