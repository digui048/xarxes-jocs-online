using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

// One end of the link between a client and the server. All the messages of a tick travel in the same packet:
// with jitter, two packets sent at once arrive in any order, and the older one would be ignored.
// After the header with the acks, [length][message] for each message
public class Connection
{
    public const float TickInterval = 0.05f;   // seconds, each side sends one packet per tick

    static readonly Stopwatch s_watch = Stopwatch.StartNew();

    public readonly DeliveryNotificationManager delivery = new DeliveryNotificationManager();

    readonly ReliableChannel m_events = new ReliableChannel(MsgType.Events);
    readonly List<byte[]> m_waiting = new List<byte[]>();

    public Connection()
    {
        delivery.onDeliverySuccess += m_events.HandleDeliverySuccess;
        delivery.onDeliveryFailure += m_events.HandleDeliveryFailure;
    }

    // ms since the game was opened, the same for the network threads
    public static int Now()
    {
        return (int)s_watch.ElapsedMilliseconds;
    }

    // It leaves in the packet of the next tick, and it can be lost
    public void Send(byte[] message)
    {
        m_waiting.Add(message);
    }

    // It leaves in every packet until the other side has it
    public void SendReliable(byte[] message)
    {
        m_events.Send(message);
    }

    // Every tick, also without messages: the other side needs the acks
    public byte[] WritePacket(out int packet)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);

        packet = delivery.WriteSequenceNumber(writer);
        delivery.WritePendingAcks(writer);

        // First, because the rest can depend on them
        byte[] events = m_events.WritePacket();
        if (events != null)
        {
            WriteMessage(writer, events);
            m_events.OnSent(packet);
        }
        foreach (byte[] message in m_waiting) WriteMessage(writer, message);
        m_waiting.Clear();

        return stream.ToArray();
    }

    static void WriteMessage(BinaryWriter writer, byte[] message)
    {
        writer.Write((ushort)message.Length);
        writer.Write(message);
    }

    // The new messages inside. None if the packet is old, or if it is not one of ours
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

                if (length > 0 && message[0] == (byte)MsgType.Events) ReadEvents(message, messages);
                else messages.Add(message);
            }
        }
        catch (EndOfStreamException) { UnityEngine.Debug.Log("[NET] Dropped a broken packet (" + data.Length + " bytes)"); }
        return messages;
    }

    void ReadEvents(byte[] message, List<byte[]> messages)
    {
        BinaryReader reader = new BinaryReader(new MemoryStream(message));
        reader.ReadByte();
        m_events.ReadPacket(reader, messages.Add);
    }
}
