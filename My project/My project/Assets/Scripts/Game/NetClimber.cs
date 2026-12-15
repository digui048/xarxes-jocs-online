using System.IO;
using UnityEngine;

// The capsule of a player. The server moves it with the keys of that player. Its player sees it ahead of the
// server, with prediction, and the others see it a bit late, with interpolation
public class NetClimber : NetObject
{
    const int MetresPerLeaf = 10;
    const float Smoothing = 20f;        // of the turns and the stretching
    const float Size = 0.6f;
    const float FacingCamera = 180f;
    const float PulseSize = 0.5f;       // how much it grows when it takes or throws a seed
    const float PulseFade = 3f;         // per second
    const float FlashFade = 4f;         // per second
    const float ReadyShine = 0.5f;      // 0 to 1
    const float ReadySpeed = 4f;

    static readonly Vector3 HitShape = new Vector3(1.4f, 0.6f, 1.4f);

    // How the capsule is stretched during each action
    static readonly Vector3[] Shapes =
    {
        Vector3.one, new Vector3(0.85f, 1.15f, 0.85f), new Vector3(1.2f, 0.8f, 1.2f), new Vector3(0.7f, 1.4f, 0.7f),
    };

    public string playerName = "";
    public int seeds;                // taken in this round
    public int thrown;               // of those. Only in the server

    ClimberState m_state;            // in the server, or the last one that came from there
    Vector3 m_position;              // at the end of that tick
    int m_lastInput = -1;            // already counted in m_state
    byte m_column;                   // its beanstalk
    byte m_color;
    PredictedClimber m_prediction;   // only if it is mine, and the host does not need it
    readonly Interpolation m_past = new Interpolation();
    bool m_drawn;
    int m_seedsShown;
    float m_pulse;                   // these two go from 1 to 0
    float m_flash;
    Material m_material;

    public override bool Moves { get { return true; } }
    public ClimberState State { get { return m_prediction != null ? m_prediction.State : m_state; } }
    public int Level { get { return State.level; } }
    public int Metres { get { return Level * MetresPerLeaf; } }
    public PredictedClimber Prediction { get { return m_prediction; } }
    public int LastInput { get { return m_lastInput; } }
    public int Column { get { return m_column; } }
    public int PlayerColor { get { return m_color; } }

    // Server: whose capsule it is, before it is sent for the first time
    public void SetPlayer(PlayerDTO player, int column)
    {
        playerName = player.playerName;
        m_column = (byte)column;
        SetColor(player.color);
    }

    public void StartPrediction(Beanstalks stalks)
    {
        m_prediction = new PredictedClimber(m_state, stalks, m_column);
    }

    // Once per frame. Mine is drawn where it is right now, part: of the next tick
    public void DrawMine(float part, Beanstalks stalks)
    {
        Draw(m_prediction != null ? m_prediction.Draw(part) : Climbing.Position(m_state, part, stalks, m_column), State);
    }

    // Once per frame. The others are drawn where they were at that tick of the server
    public void DrawAt(float tick)
    {
        if (m_past.Count > 0) Draw(m_past.At(tick), m_past.StateAt(tick));
    }

    public Vector3 PositionAt(float tick)
    {
        return m_past.At(tick);
    }

    public bool HasBeenAt(Vector2 point, float margin)
    {
        return m_past.HasBeenAt(point, margin);
    }

    // Server: one tick of its player
    public void Move(InputDTO input, Beanstalks stalks)
    {
        m_lastInput = input.number;
        m_state = Climbing.Move(m_state, input.key, stalks, m_column);
    }

    // Server: where it is at the end of this tick
    public void Remember(int tick, Beanstalks stalks)
    {
        m_position = Climbing.Position(m_state, 0f, stalks, m_column);
        m_past.Add(tick, m_position, m_state);
    }

    // Server
    public void TakeSeed()
    {
        seeds++;
        m_state = Climbing.TakeSeed(m_state);
    }

    // Server: a seed has hit it
    public void Fall(Beanstalks stalks)
    {
        m_state = Climbing.Hit(m_state, stalks, m_column);
    }

    public void Pulse()
    {
        m_pulse = 1f;
    }

    // A seed has reached it. The fall may still be on its way from the server
    public void Flash()
    {
        m_flash = 1f;
    }

    void SetColor(byte color)
    {
        m_color = color;
        name = "Climber " + CapsuleColors.Name(color);
        m_material = GetComponent<Renderer>().material;
        m_material.color = CapsuleColors.Get(color);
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

    public override void Read(BinaryReader r, int tick)
    {
        m_position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        m_state = ClimberState.Read(r);
        m_lastInput = r.ReadInt32();
        m_column = r.ReadByte();
        byte color = r.ReadByte();
        seeds = r.ReadByte();
        playerName = r.ReadString();

        if (m_past.Count == 0 || color != m_color) SetColor(color);
        m_past.Add(tick, m_position, m_state);
        if (m_prediction != null) m_prediction.Reconcile(m_state, m_lastInput);
    }

    void Draw(Vector3 position, ClimberState state)
    {
        float blend = m_drawn ? 1f - Mathf.Exp(-Smoothing * Time.deltaTime) : 1f;
        m_drawn = true;

        if (seeds > m_seedsShown) Pulse();
        m_seedsShown = seeds;
        m_pulse = Mathf.Max(0f, m_pulse - PulseFade * Time.deltaTime);
        m_flash = Mathf.Max(0f, m_flash - FlashFade * Time.deltaTime);

        // It shines while the super jump is ready, so the rivals know what is coming
        float shine = state.charged ? ReadyShine * Mathf.PingPong(Time.time * ReadySpeed, 1f) : 0f;
        m_material.color = Color.Lerp(CapsuleColors.Get(m_color), Color.white, Mathf.Max(m_flash, shine));

        int action = (int)state.Action;
        Vector3 shape = Vector3.Lerp(action < Shapes.Length ? Shapes[action] : Vector3.one, HitShape, m_flash);
        Quaternion facing = Quaternion.Euler(0f, state.side == 0 ? FacingCamera : state.side * 90f, 0f);

        transform.position = position;
        transform.rotation = Quaternion.Slerp(transform.rotation, facing, blend);
        transform.localScale = Vector3.Lerp(transform.localScale, shape * (Size * (1f + PulseSize * m_pulse)), blend);
    }
}
