using System.IO;
using UnityEngine;

// The capsule of a player. The server moves it with the keys of that player, and on the other screens it
// glides towards the last known position. Its player predicts it instead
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

    ClimberState m_state;            // in the server, or the last one that came from there
    int m_lastInput = -1;            // already counted in m_state
    byte m_column;                   // its beanstalk
    byte m_color;
    Vector3 m_position;
    bool m_placed;
    bool m_mine;
    PredictedClimber m_prediction;   // only if it is mine, and the host does not need it
    int m_seedsShown;
    float m_pulse;

    public override bool Moves { get { return true; } }
    public ClimberState State { get { return m_prediction != null ? m_prediction.State : m_state; } }
    public int Level { get { return State.level; } }
    public PredictedClimber Prediction { get { return m_prediction; } }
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

    public void SetMine(bool predict, Beanstalks stalks)
    {
        m_mine = true;
        if (predict) m_prediction = new PredictedClimber(m_state, stalks, m_column);
    }

    // Mine is drawn where it is right now, also between two ticks
    public void DrawMine(float part, Beanstalks stalks)
    {
        transform.position = m_prediction != null ? m_prediction.Draw(part) : Climbing.Position(m_state, part, stalks, m_column);
    }

    // Server: one tick of its player
    public void Move(InputDTO input, Beanstalks stalks)
    {
        m_lastInput = input.number;
        m_state = Climbing.Move(m_state, input.key, stalks, m_column);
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
        int side = State.side;
        return Quaternion.Euler(0f, side == 0 ? FacingCamera : side * 90f, 0f);
    }

    public override void Write(BinaryWriter w)
    {
        w.Write(m_position.x);
        w.Write(m_position.y);
        w.Write(m_position.z);
        m_state.Write(w);
        w.Write(m_lastInput);
        w.Write(m_column);
        w.Write(m_color);
        w.Write((byte)seeds);
        w.Write(playerName);
    }

    public override void Read(BinaryReader r)
    {
        Vector3 position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        m_state = ClimberState.Read(r);
        m_lastInput = r.ReadInt32();
        m_column = r.ReadByte();
        byte color = r.ReadByte();
        seeds = r.ReadByte();
        playerName = r.ReadString();

        if (!m_placed || color != m_color) SetColor(color);
        SetPosition(position);
        if (m_prediction != null) m_prediction.Reconcile(m_state, m_lastInput);
    }

    void Update()
    {
        float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
        int action = (int)State.Action;
        Vector3 shape = action < Shapes.Length ? Shapes[action] : Vector3.one;

        if (seeds > m_seedsShown) m_pulse = SeedPulse;
        m_seedsShown = seeds;
        m_pulse = Mathf.Max(0f, m_pulse - SeedPulse * SeedPulseFade * Time.deltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, shape * (Size * (1f + m_pulse)), blend);

        transform.rotation = Quaternion.Slerp(transform.rotation, Facing(), blend);
        if (!m_mine) transform.position = Vector3.Lerp(transform.position, m_position, blend);
    }
}
