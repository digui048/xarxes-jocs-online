using UnityEngine;

// The moment of the server that is on screen, in ticks. It goes some ticks behind the newest one that has
// arrived, so there is always another state to go to, also when a packet is lost or late
public class RenderClock
{
    const float Delay = 2f;         // ticks
    const float MaxError = 2f;      // ticks, after a longer cut it starts again from the newest one
    const float Correction = 0.05f; // part of the error that each packet takes away

    float m_tick;
    int m_newest;

    // Never after the newest one, nobody knows what comes next
    public float ShownTick { get { return Mathf.Min(m_tick, m_newest); } }

    // Once per frame
    public void Update(int newestTick, float deltaTime)
    {
        m_tick += deltaTime / Connection.TickInterval;
        if (newestTick == m_newest) return;

        m_newest = newestTick;
        float error = newestTick - Delay - m_tick;
        m_tick += Mathf.Abs(error) > MaxError ? error : error * Correction;
    }
}
