using TMPro;
using UnityEngine;

// A few words in the middle of the screen, for a moment: the countdown, who hits who
public class GameMessage : MonoBehaviour
{
    const float PopSize = 0.5f;    // how much bigger it starts
    const float PopTime = 0.2f;    // seconds

    public TMP_Text text;

    float m_pop;
    float m_hideAt;

    public void Show(string message, float seconds)
    {
        text.text = message;
        m_pop = 1f;
        m_hideAt = Time.unscaledTime + seconds;
        gameObject.SetActive(true);
    }

    void Update()
    {
        m_pop = Mathf.Max(0f, m_pop - Time.deltaTime / PopTime);
        transform.localScale = Vector3.one * (1f + PopSize * m_pop);
        if (Time.unscaledTime > m_hideAt) gameObject.SetActive(false);
    }
}
