using System.Net;
using System.Net.Sockets;

// Every UDP send goes through here: it is counted for the debug overlay, and it goes through the
// network simulator if any of the sliders is not at 0
public class UdpSender
{
    // Set by the sliders, the same for the client and the server of this PC
    public static float latency, jitter, dropChance;

    readonly Socket m_socket;
    readonly NetSim m_sim;

    public UdpSender(Socket socket)
    {
        m_socket = socket;
        m_sim = new NetSim(socket);
    }

    public static void StopSimulation()
    {
        latency = jitter = dropChance = 0f;
    }

    public void Send(byte[] data, EndPoint to)
    {
        NetDebugOverlay.CountSent(data.Length);

        if (latency == 0f && jitter == 0f && dropChance == 0f)
        {
            m_socket.SendTo(data, to);
            return;
        }

        m_sim.latency = latency;
        m_sim.jitter = jitter;
        m_sim.dropChance = dropChance;
        m_sim.Send(data, to);
    }

    // For the last message before closing the socket, there is no later to send it
    public void SendNow(byte[] data, EndPoint to)
    {
        NetDebugOverlay.CountSent(data.Length);
        m_socket.SendTo(data, to);
    }

    // Every frame: the delayed packets whose time has come
    public void Update()
    {
        m_sim.Update();
    }
}
