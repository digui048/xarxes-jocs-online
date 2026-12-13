using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Feeds the debug overlay with what happens in the game. F1 shows and hides it
public class GameDebug : MonoBehaviour
{
    const float MaxLatency = 0.3f;   // seconds
    const float MaxJitter = 0.1f;    // seconds
    const float MaxLoss = 0.5f;      // 0 to 1

    // A new round loads the scene again, these have to survive it
    static bool s_visible;
    static bool s_controlsAdded;

    public NetDebugOverlay overlay;
    public LeafLeapGame game;

    SocketsUDPClient m_client;
    SocketsUDPServer m_server;   // only on the host
    readonly HashSet<string> m_shown = new HashSet<string>();
    readonly HashSet<string> m_lines = new HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        s_visible = false;
        s_controlsAdded = false;
        UdpSender.StopSimulation();
    }

    void Start()
    {
        m_client = FindFirstObjectByType<SocketsUDPClient>();
        m_server = FindFirstObjectByType<SocketsUDPServer>();
        overlay.visible = s_visible;

        if (s_controlsAdded) return;
        s_controlsAdded = true;
        NetDebugOverlay.AddSlider("Latency (s)", () => UdpSender.latency, v => UdpSender.latency = v, 0f, MaxLatency);
        NetDebugOverlay.AddSlider("Jitter (s)", () => UdpSender.jitter, v => UdpSender.jitter = v, 0f, MaxJitter);
        NetDebugOverlay.AddSlider("Loss (0 to 1)", () => UdpSender.dropChance, v => UdpSender.dropChance = v, 0f, MaxLoss);
        NetDebugOverlay.AddButton("Disconnect", Disconnect);
    }

    void OnDestroy()
    {
        foreach (string key in m_shown) NetDebugOverlay.SetLine(key, null);
    }

    // The button outlives the scene, so it looks for the game of the moment
    static void Disconnect()
    {
        LeafLeapGame current = FindFirstObjectByType<LeafLeapGame>();
        if (current != null) current.Leave();
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) s_visible = !s_visible;
        overlay.visible = s_visible;

        m_lines.Clear();
        if (s_visible && m_client != null && game.Linking != null) ShowState();

        // Lines of players and objects that are gone
        foreach (string key in m_shown) if (!m_lines.Contains(key)) NetDebugOverlay.SetLine(key, null);
        m_shown.Clear();
        m_shown.UnionWith(m_lines);
    }

    void ShowState()
    {
        NetDebugOverlay.NetworkedObjects = game.Linking.Count;
        Line("Me", m_client.PlayerName + ", player " + m_client.PlayerId + ", object " + game.MyId + ", " + Quality(m_client.PingMs, m_client.Connection));

        PredictedClimber mine = game.Prediction;
        if (mine != null) Line("Prediction", mine.Pending + " inputs without answer, " + mine.Corrections + " corrections");

        if (m_server != null)
            foreach (ClientProxy c in m_server.Clients)
                Line("Client " + c.playerId, c.Name + ", " + c.address + ", object " + c.objectId +
                    ", " + Quality(c.pingMs, c.connection) + ", silent " + m_server.SilenceOf(c).ToString("0.0") + " s");

        foreach (int id in game.Linking.Ids)
        {
            GameObject go = game.Linking.Find(id);
            if (go == null) continue;

            Line("Object " + id, "type " + go.GetComponent<NetObject>().type + ", " + go.name + " " + go.transform.position.ToString("0.0"));
            NetDebugOverlay.Label(go, id.ToString());
        }
    }

    static string Quality(int pingMs, Connection connection)
    {
        return "ping " + pingMs + " ms, rtt " + Mathf.RoundToInt(connection.delivery.rtt * 1000f) +
            " ms, loss " + Mathf.RoundToInt(connection.delivery.Loss * 100f) + " %";
    }

    void Line(string key, string text)
    {
        m_lines.Add(key);
        NetDebugOverlay.SetLine(key, text);
    }
}
