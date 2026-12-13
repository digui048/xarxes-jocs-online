using System.IO;
using UnityEngine;

// The capsule of a player. Only the server moves it, with the keys of that player, and what is on screen
// glides towards the last known position
public class NetClimber : NetObject
{
    const float Smoothing = 20f;
    const float Size = 0.6f;
    const float FacingCamera = 180f;
    const float SeedPulse = 0.5f;       // how much it grows when it takes a seed
    const float SeedPulseFade = 3f;     // per second

    // How the capsule is stretched during each action
    static readonly Vector3[] Shapes =
    {
        Vector3.one, new Vector3(0.85f, 1.15f, 0.85f), new Vector3(1.2f, 0.8f, 1.2f), new Vector3(0.7f, 1.4f, 0.7f),
    };

    public string playerName = "";
    public int seeds;                // taken in this round

    ClimberState m_state;
    byte m_column;                   // its beanstalk
    byte m_color;
    Vector3 m_position;
    bool m_placed;
    int m_seedsShown;
    float m_pulse;

    public override bool Moves { get { return true; } }
    public ClimberState State { get { return m_state; } }
    public int Level { get { return m_state.level; } }
    public int Column { get { return m_column; } }
    public int PlayerColor { get { return m_color; } }

    // Server: whose capsule it is, before it is sent for the first time
    public void SetPlayer(PlayerDTO player, int column, Beanstalks stalks)
    {
        playerName = player.playerName;
        m_column = (byte)column;
        SetColor(player.color);
        SetPosition(Climbing.Position(m_state, 0f, stalks, m_column));
    }

    // Server: one tick of its player
    public void Move(ClimberKey key, Beanstalks stalks)
    {
        m_state = Climbing.Move(m_state, key, stalks, m_column);
        SetPosition(Climbing.Position(m_state, 0f, stalks, m_column));
    }

    // Server
    public void TakeSeed()
    {
        seeds++;
        m_state = Climbing.TakeSeed(m_state);
    }

    void SetColor(byte color)
    {
        m_color = color;
        name = "Climber " + CapsuleColors.Name(color);
        GetComponent<Renderer>().material.color = CapsuleColors.Get(color);
    }

    // The first time it appears there, after that it glides
    void SetPosition(Vector3 position)
    {
        m_position = position;
        if (m_placed) return;

        m_placed = true;
        transform.position = position;
        transform.rotation = Facing();
    }

    Quaternion Facing()
    {
        return Quaternion.Euler(0f, m_state.side == 0 ? FacingCamera : m_state.side * 90f, 0f);
    }

    public override void Write(BinaryWriter w)
    {
        w.Write(m_position.x);
        w.Write(m_position.y);
        w.Write(m_position.z);
        m_state.Write(w);
        w.Write(m_column);
        w.Write(m_color);
        w.Write((byte)seeds);
        w.Write(playerName);
    }

    public override void Read(BinaryReader r)
    {
        Vector3 position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        m_state = ClimberState.Read(r);
        m_column = r.ReadByte();
        byte color = r.ReadByte();
        seeds = r.ReadByte();
        playerName = r.ReadString();

        if (!m_placed || color != m_color) SetColor(color);
        SetPosition(position);
    }

    void Update()
    {
        float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
        Vector3 shape = (int)m_state.Action < Shapes.Length ? Shapes[(int)m_state.Action] : Vector3.one;

        if (seeds > m_seedsShown) m_pulse = SeedPulse;
        m_seedsShown = seeds;
        m_pulse = Mathf.Max(0f, m_pulse - SeedPulse * SeedPulseFade * Time.deltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, shape * (Size * (1f + m_pulse)), blend);

        transform.position = Vector3.Lerp(transform.position, m_position, blend);
        transform.rotation = Quaternion.Slerp(transform.rotation, Facing(), blend);
    }
}
