using System.Collections.Generic;
using UnityEngine;

// My own capsule on a PC that is not the host. Every key is applied here at once, without waiting for the
// server, which is always some ticks behind. When its state arrives, the keys it had not seen yet are applied
// again on top of it
public class PredictedClimber
{
    const float CorrectionSpeed = 12f;
    const float MinCorrection = 0.001f;

    readonly Beanstalks m_stalks;
    readonly int m_column;
    readonly List<InputDTO> m_pending = new List<InputDTO>();   // sent, without answer. Oldest first
    Vector3 m_error;

    public ClimberState State { get; private set; }
    public int Pending { get { return m_pending.Count; } }
    public int Corrections { get; private set; }

    public PredictedClimber(ClimberState state, Beanstalks stalks, int column)
    {
        State = state;
        m_stalks = stalks;
        m_column = column;
    }

    public void Predict(InputDTO input)
    {
        m_pending.Add(input);
        State = Climbing.Move(State, input.key, m_stalks, m_column);
    }

    // lastInput: the last one that the server had applied
    public void Reconcile(ClimberState server, int lastInput)
    {
        Vector3 before = Climbing.Position(State, 0f, m_stalks, m_column);

        m_pending.RemoveAll(i => i.number <= lastInput);
        State = server;
        foreach (InputDTO input in m_pending) State = Climbing.Move(State, input.key, m_stalks, m_column);

        Vector3 error = before - Climbing.Position(State, 0f, m_stalks, m_column);
        if (error.magnitude < MinCorrection) return;
        m_error += error;
        Corrections++;
    }

    // Once per frame. After a correction it does not appear in the right place, it slides there
    public Vector3 Draw(float part)
    {
        m_error *= Mathf.Exp(-CorrectionSpeed * Time.deltaTime);
        return Climbing.Position(State, part, m_stalks, m_column) + m_error;
    }
}
