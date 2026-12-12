using System.IO;
using UnityEngine;

public enum ClimberAction : byte { Idle = 0, Jump = 1, Fall = 2, SuperJump = 3 }

// The capsule of a player. It keeps the last known state, and what is on screen glides towards it
public class NetClimber : NetObject
{
    const float Smoothing = 20f;
    const float Size = 0.6f;
    const float SeedPulse = 0.5f;       // how much it grows when it takes a seed
    const float SeedPulseFade = 3f;     // per second

    static readonly Color[] Colors =
    {
        new Color(0.9f, 0.25f, 0.25f), new Color(0.25f, 0.45f, 0.95f), new Color(0.95f, 0.8f, 0.2f),
        new Color(0.65f, 0.3f, 0.85f), new Color(1f, 0.55f, 0.15f), new Color(0.2f, 0.8f, 0.8f),
    };
    static readonly string[] ColorNames = { "red", "blue", "yellow", "purple", "orange", "cyan" };

    // How the capsule is stretched during each action
    static readonly Vector3[] Shapes =
    {
        Vector3.one, new Vector3(0.85f, 1.15f, 0.85f), new Vector3(1.2f, 0.8f, 1.2f), new Vector3(0.7f, 1.4f, 0.7f),
    };

    public bool isMine;              // moved by this PC, the server's copy arrives one round trip late
    public int level;                // leaves climbed, 0 is the ground
    public ClimberAction action;
    public int seeds;                // taken in this round, only the server changes it
    public string playerName = "";

    byte m_column;                   // its beanstalk, and its colour
    Vector3 m_position;
    float m_rotY;
    bool m_placed;
    int m_seedsShown;
    float m_pulse;

    public int Column { get { return m_column; } }

    public static string ColorName(int column)
    {
        return ColorNames[column % ColorNames.Length];
    }

    public void SetColumn(int column)
    {
        m_column = (byte)column;
        name = "Climber " + ColorName(column);
        GetComponent<Renderer>().material.color = Colors[column % Colors.Length];
    }

    // The first time it appears there, after that it glides
    public void SetPose(Vector3 position, float rotY)
    {
        m_position = position;
        m_rotY = rotY;
        if (!isMine && m_placed) return;

        m_placed = true;
        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, rotY, 0f);
    }

    // Server: the state its player sent
    public void SetState(ClimberStateDTO state)
    {
        SetPose(new Vector3(state.x, state.y, state.z), state.rotY);
        level = state.level;
        action = state.action;
    }

    public ClimberStateDTO State(int sequence, bool finished)
    {
        return new ClimberStateDTO
        {
            sequence = sequence, id = id, x = m_position.x, y = m_position.y, z = m_position.z, rotY = m_rotY,
            level = level, action = action, finished = finished,
        };
    }

    public override void Write(BinaryWriter w)
    {
        w.Write(m_position.x);
        w.Write(m_position.y);
        w.Write(m_position.z);
        w.Write(m_rotY);
        w.Write(m_column);
        w.Write(level);
        w.Write((byte)action);
        w.Write((byte)seeds);
        w.Write(playerName);
    }

    public override void Read(BinaryReader r)
    {
        Vector3 position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        float rotY = r.ReadSingle();
        byte column = r.ReadByte();
        int newLevel = r.ReadInt32();
        ClimberAction newAction = (ClimberAction)r.ReadByte();
        seeds = r.ReadByte();
        playerName = r.ReadString();

        if (!m_placed || column != m_column) SetColumn(column);
        if (isMine) return;

        SetPose(position, rotY);
        level = newLevel;
        action = newAction;
    }

    void Update()
    {
        float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
        Vector3 shape = (int)action < Shapes.Length ? Shapes[(int)action] : Vector3.one;

        if (seeds > m_seedsShown) m_pulse = SeedPulse;
        m_seedsShown = seeds;
        m_pulse = Mathf.Max(0f, m_pulse - SeedPulse * SeedPulseFade * Time.deltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, shape * (Size * (1f + m_pulse)), blend);

        if (isMine) return;
        transform.position = Vector3.Lerp(transform.position, m_position, blend);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, m_rotY, 0f), blend);
    }
}
