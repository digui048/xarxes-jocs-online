using UnityEngine;

// A seed on a leaf. It never moves, so the position that NetObject replicates is all it needs
public class NetSeed : NetObject
{
    const float SpinSpeed = 180f;   // degrees per second
    const float PulseSpeed = 5f;
    const float PulseSize = 0.15f;

    public Transform visual;   // turns and pulses on each screen, that is not replicated

    void Update()
    {
        visual.Rotate(0f, SpinSpeed * Time.deltaTime, 0f);
        visual.localScale = Vector3.one * (1f + PulseSize * Mathf.Sin(Time.time * PulseSpeed));
    }
}
