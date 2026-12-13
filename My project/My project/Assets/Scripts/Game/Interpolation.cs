using System.Collections.Generic;
using UnityEngine;

// The last states of a capsule, with the tick of the server they belong to. On screen it goes from one to the
// next, so it has to be drawn some ticks late
public class Interpolation
{
    const int MaxStates = 20;   // 1 second

    readonly List<(int tick, Vector3 position, ClimberState state)> m_states =   // oldest first
        new List<(int, Vector3, ClimberState)>();

    public int Count { get { return m_states.Count; } }

    public void Add(int tick, Vector3 position, ClimberState state)
    {
        m_states.Add((tick, position, state));
        if (m_states.Count > MaxStates) m_states.RemoveAt(0);
    }

    // Between the two states around that moment. If there is nothing newer it waits there
    public Vector3 At(float tick)
    {
        int next = m_states.FindIndex(s => s.tick > tick);
        if (next == 0) return m_states[0].position;
        if (next < 0) return m_states[m_states.Count - 1].position;

        var a = m_states[next - 1];
        var b = m_states[next];
        return Vector3.Lerp(a.position, b.position, (tick - a.tick) / (b.tick - a.tick));
    }

    // What it was doing at that moment
    public ClimberState StateAt(float tick)
    {
        int last = m_states.FindLastIndex(s => s.tick <= tick);
        return m_states[Mathf.Max(0, last)].state;
    }
}
