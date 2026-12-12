using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

// One end of the link between a client and the server. All the messages of a tick travel in the same packet:
// with jitter, two packets sent at once arrive in any order, and the older one would be ignored.
// After the header with the acks, [length][message] for each message
public class Connection
{
    static readonly Stopwatch s_watch = Stopwatch.StartNew();

    public readonly DeliveryNotificationManager delivery = new DeliveryNotificationManager();

    readonly List<byte[]> m_waiting = new List<byte[]>();

    // ms since the game was opened, the same for the network threads
    public static int Now()
    {
        return (int)s_watch.ElapsedMilliseconds;
    }

    // It leaves in the packet of the next tick
    public void Send(byte[] message)
    {
        m_waiting.Add(message);
    }

    // Every tick, also without messages: the other side needs the acks
    public byte[] WritePacket()
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        delivery.WriteSequenceNumber(writer);
        delivery.WritePendingAcks(writer);
        foreach (byte[] message in m_waiting)
        {
            writer.Write((ushort)message.Length);
            writer.Write(message);
        }
        m_waiting.Clear();

        return stream.ToArray();
    }

    // The messages inside. None if the packet is old, or if it is not one of ours
    public List<byte[]> ReadPacket(byte[] data)
    {
        List<byte[]> messages = new List<byte[]>();
        BinaryReader reader = new BinaryReader(new MemoryStream(data));
        try
        {
            if (!delivery.ProcessSequenceNumber(reader)) return messages;
            delivery.ProcessAcks(reader);

            while (reader.BaseStream.Position < data.Length)
            {
                int length = reader.ReadUInt16();
                byte[] message = reader.ReadBytes(length);
                if (message.Length < length) throw new EndOfStreamException();
                messages.Add(message);
            }
        }
        catch (EndOfStreamException) { UnityEngine.Debug.Log("[NET] Dropped a broken packet (" + data.Length + " bytes)"); }
        return messages;
    }
}
