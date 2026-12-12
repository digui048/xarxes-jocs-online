using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Numbers the packets that leave and finds out which of them arrived, from the acks of the other side.
// The header of every packet: [sequence][hasAcks], and with acks [start][count]
public class DeliveryNotificationManager
{
    const float RttSmoothing = 0.1f;
    const float LossSmoothing = 0.02f;

    // A packet in the middle is known to be lost as soon as a later one is acked. The deadline is only for
    // when no acks come at all, so it can be longer than the worst round trip of the simulator
    public float timeout = 1f;

    public Func<float> clock = () => Time.time;
    public Action<int> onDeliverySuccess, onDeliveryFailure;
    public float rtt;                             // seconds, with the wait for the packet that brings the ack
    public int dispatched, delivered, dropped;

    int m_nextOutgoing;
    int m_nextExpected;
    float m_loss;
    readonly List<(int sequence, float time)> m_inFlight = new List<(int, float)>();   // oldest first
    readonly List<AckRange> m_pendingAcks = new List<AckRange>();

    public int InFlight { get { return m_inFlight.Count; } }
    public int PendingAcks { get { return m_pendingAcks.Count; } }

    // 0 to 1, of the last packets. A lost ack looks like a lost packet
    public float Loss { get { return m_loss; } }

    public int WriteSequenceNumber(BinaryWriter writer)
    {
        int sequence = m_nextOutgoing++;
        writer.Write(sequence);
        m_inFlight.Add((sequence, clock()));
        dispatched++;
        return sequence;
    }

    // One range in each packet, the oldest
    public void WritePendingAcks(BinaryWriter writer)
    {
        bool hasAcks = m_pendingAcks.Count > 0;
        writer.Write(hasAcks);
        if (!hasAcks) return;

        writer.Write(m_pendingAcks[0].start);
        writer.Write(m_pendingAcks[0].count);
        m_pendingAcks.RemoveAt(0);
    }

    // False if a newer packet came before this one, which has to be ignored
    public bool ProcessSequenceNumber(BinaryReader reader)
    {
        int sequence = reader.ReadInt32();
        if (sequence < m_nextExpected) return false;

        m_nextExpected = sequence + 1;
        if (m_pendingAcks.Count == 0 || !m_pendingAcks[m_pendingAcks.Count - 1].Extend(sequence))
            m_pendingAcks.Add(new AckRange(sequence));
        return true;
    }

    public void ProcessAcks(BinaryReader reader)
    {
        if (!reader.ReadBoolean()) return;
        int acked = reader.ReadInt32();
        int end = acked + reader.ReadByte();

        while (acked < end && m_inFlight.Count > 0)
        {
            (int sequence, float time) = m_inFlight[0];
            if (sequence > acked)
            {
                acked = sequence;   // the ones before ran out of time
                continue;
            }

            m_inFlight.RemoveAt(0);
            if (sequence < acked) Failure(sequence);   // jumped by the acks, it never arrived
            else
            {
                Success(sequence, time);
                acked++;
            }
        }
    }

    // Every frame
    public void ProcessTimedOutPackets()
    {
        while (m_inFlight.Count > 0 && clock() - m_inFlight[0].time > timeout)
        {
            int sequence = m_inFlight[0].sequence;
            m_inFlight.RemoveAt(0);
            Failure(sequence);
        }
    }

    void Success(int sequence, float time)
    {
        float measured = clock() - time;
        rtt = delivered == 0 ? measured : Mathf.Lerp(rtt, measured, RttSmoothing);
        m_loss = Mathf.Lerp(m_loss, 0f, LossSmoothing);
        delivered++;
        if (onDeliverySuccess != null) onDeliverySuccess(sequence);
    }

    void Failure(int sequence)
    {
        m_loss = Mathf.Lerp(m_loss, 1f, LossSmoothing);
        dropped++;
        if (onDeliveryFailure != null) onDeliveryFailure(sequence);
    }

    // Consecutive packets that arrived
    class AckRange
    {
        public readonly int start;
        public byte count = 1;

        public AckRange(int sequence) { start = sequence; }

        public bool Extend(int sequence)
        {
            if (sequence != start + count || count == byte.MaxValue) return false;
            count++;
            return true;
        }
    }
}
