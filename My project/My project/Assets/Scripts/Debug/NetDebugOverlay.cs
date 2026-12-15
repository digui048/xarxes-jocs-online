using System;
using System.Collections.Generic;
using UnityEngine;

// Text, sliders and buttons about the network, on top of the game
public class NetDebugOverlay : MonoBehaviour
{
    public bool visible = true;

    public static int NetworkedObjects;

    static int s_sent, s_received, s_sentBytes, s_receivedBytes;   // this second so far
    static int s_sentRate, s_receivedRate, s_sentBytesRate, s_receivedBytesRate;
    static float s_windowStart;
    static Rect s_panel;   // empty if it is hidden
    static readonly SortedDictionary<string, string> s_lines = new SortedDictionary<string, string>();
    static readonly List<(string label, Func<float> get, Action<float> set, float min, float max)> s_sliders =
        new List<(string, Func<float>, Action<float>, float, float)>();
    static readonly List<(string label, Action click)> s_buttons = new List<(string, Action)>();
    static readonly List<(Transform target, string text)> s_labels = new List<(Transform, string)>();

    public static void CountSent(int bytes) { s_sent++; s_sentBytes += bytes; }
    public static void CountReceived(int bytes) { s_received++; s_receivedBytes += bytes; }

    // One line per key. null removes it
    public static void SetLine(string key, string text)
    {
        if (text == null) s_lines.Remove(key); else s_lines[key] = text;
    }

    public static void AddSlider(string label, Func<float> get, Action<float> set, float min, float max)
    {
        s_sliders.Add((label, get, set, min, max));
    }

    public static void AddButton(string label, Action click) { s_buttons.Add((label, click)); }

    // For the clicks of the game. The mouse counts from below, the panel from above
    public static bool Covers(Vector2 mouse)
    {
        return s_panel.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
    }

    // Text above an object, only for this frame
    public static void Label(GameObject target, string text)
    {
        if (target != null) s_labels.Add((target.transform, text));
    }

    // Statics survive between Play sessions when domain reload is off
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        NetworkedObjects = 0;
        s_sent = s_received = s_sentBytes = s_receivedBytes = 0;
        s_sentRate = s_receivedRate = s_sentBytesRate = s_receivedBytesRate = 0;
        s_windowStart = 0;
        s_panel = Rect.zero;
        s_lines.Clear(); s_sliders.Clear(); s_buttons.Clear(); s_labels.Clear();
    }

    void Update()
    {
        if (Time.unscaledTime - s_windowStart >= 1f)
        {
            s_sentRate = s_sent; s_receivedRate = s_received;
            s_sentBytesRate = s_sentBytes; s_receivedBytesRate = s_receivedBytes;
            s_sent = s_received = s_sentBytes = s_receivedBytes = 0;
            s_windowStart = Time.unscaledTime;
        }
    }

    void OnGUI()
    {
        s_panel = visible ? new Rect(10, 10, 360, Screen.height - 20) : Rect.zero;
        if (visible)
        {
            DrawLabels();
            DrawPanel();
        }
        if (Event.current.type == EventType.Repaint) s_labels.Clear();   // they last one frame
    }

    void DrawLabels()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        foreach (var (target, text) in s_labels)
        {
            if (target == null) continue;
            Vector3 p = cam.WorldToScreenPoint(target.position + Vector3.up);
            if (p.z < 0) continue;   // behind the camera
            GUI.Label(new Rect(p.x - 50, Screen.height - p.y - 10, 100, 20), text,
                      new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter });
        }
    }

    void DrawPanel()
    {
        GUILayout.BeginArea(s_panel, GUI.skin.box);
        GUILayout.Label("<b>NETWORK</b>   (F1 hides)", new GUIStyle(GUI.skin.label) { richText = true });
        GUILayout.Label("Sent      " + s_sentRate + " packets/s, " + s_sentBytesRate + " bytes/s");
        GUILayout.Label("Received  " + s_receivedRate + " packets/s, " + s_receivedBytesRate + " bytes/s");
        GUILayout.Label("Networked objects  " + NetworkedObjects);

        foreach (var (label, get, set, min, max) in s_sliders)
        {
            float v = get();
            GUILayout.Label(label + "  " + v.ToString("0.000"));
            float nv = GUILayout.HorizontalSlider(v, min, max);
            if (!Mathf.Approximately(nv, v)) set(nv);
        }
        foreach (var (label, click) in s_buttons)
            if (GUILayout.Button(label)) click();

        // The last ones, with many players they do not fit
        foreach (var line in s_lines) GUILayout.Label(line.Key + "  " + line.Value);
        GUILayout.EndArea();
    }
}
