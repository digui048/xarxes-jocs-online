using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// The chat of the room while we play. Enter starts writing and sends
public class GameChat : MonoBehaviour
{
    const int MaxLines = 5;
    const float LineTime = 8f;       // seconds on screen
    const float ReopenTime = 0.1f;   // so the Enter that sends does not open it again
    const float ClosedAlpha = 0.6f;

    public TMP_InputField input;
    public CanvasGroup inputGroup;
    public GameObject historyPanel;
    public TMP_Text historyText;

    SocketsUDPClient m_client;
    float m_hideAt;
    float m_sentAt;

    // Then the keys are letters, not jumps
    public bool Writing { get { return input.isFocused; } }

    void Start()
    {
        input.onSubmit.AddListener(Send);
        historyText.richText = false;   // the others write it
        historyPanel.SetActive(false);

        m_client = FindFirstObjectByType<SocketsUDPClient>();
        if (m_client != null) m_client.OnChatUpdated += OnNewLine;
    }

    void OnDestroy()
    {
        if (m_client != null) m_client.OnChatUpdated -= OnNewLine;
    }

    void Update()
    {
        // While nobody writes, the clicks go to the rivals behind it
        inputGroup.alpha = Writing ? 1f : ClosedAlpha;
        inputGroup.blocksRaycasts = Writing;
        historyPanel.SetActive(historyText.text.Length > 0 && (Writing || Time.unscaledTime < m_hideAt));

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || Writing || Time.unscaledTime < m_sentAt + ReopenTime) return;
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) input.ActivateInputField();
    }

    void Send(string text)
    {
        input.text = "";
        m_sentAt = Time.unscaledTime;
        EventSystem.current.SetSelectedGameObject(null);
        if (m_client != null) m_client.SendChat(text);
    }

    void OnNewLine()
    {
        List<string> lines = m_client.ChatHistory;
        int first = Mathf.Max(0, lines.Count - MaxLines);
        historyText.text = string.Join("\n", lines.GetRange(first, lines.Count - first));
        m_hideAt = Time.unscaledTime + LineTime;
    }
}
