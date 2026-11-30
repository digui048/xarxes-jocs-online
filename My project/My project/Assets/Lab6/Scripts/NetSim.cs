using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

// Wraps SendTo: delays, reorders and drops packets on purpose
public class NetSim
{
    public float latency = 0.1f, jitter = 0.03f, dropChance = 0.02f;   // seconds, seconds, 0 to 1

    readonly Socket m_socket;
    readonly List<(float at, byte[] data, EndPoint to)> m_queue = new List<(float, byte[], EndPoint)>();

    public NetSim(Socket socket) { m_socket = socket; }

    public int Pending { get { return m_queue.Count; } }

    public void Send(byte[] data, EndPoint to)
    {
        if (Random.value < dropChance) return;

        float delay = latency + Random.Range(-jitter, jitter);
        m_queue.Add((Time.time + delay, data, to));
    }

    // Forwards, so packets due in the same frame leave in order
    public void Update()
    {
        int i = 0;
        while (i < m_queue.Count)
        {
            if (Time.time < m_queue[i].at) { i++; continue; }

            // Out of the queue first: if SendTo fails, it is not tried again every frame
            byte[] data = m_queue[i].data;
            EndPoint to = m_queue[i].to;
            m_queue.RemoveAt(i);
            m_socket.SendTo(data, to);
        }
    }
}
