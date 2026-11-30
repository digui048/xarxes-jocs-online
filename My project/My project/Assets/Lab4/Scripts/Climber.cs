using UnityEngine;

// A capsule on this screen. Its owner moves it, on the other PCs it glides towards its last state
public class Climber : MonoBehaviour
{
    const float Smoothing = 20f;

    public bool isMine;

    Vector3 m_target;
    Quaternion m_targetRotation;

    void Awake()
    {
        m_target = transform.position;
        m_targetRotation = transform.rotation;
    }

    public void SetState(TransformDTO state)
    {
        m_target = new Vector3(state.x, state.y, state.z);
        m_targetRotation = Quaternion.Euler(0f, state.rotY, 0f);
    }

    void Update()
    {
        if (isMine) return;

        float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, m_target, blend);
        transform.rotation = Quaternion.Slerp(transform.rotation, m_targetRotation, blend);
    }
}
