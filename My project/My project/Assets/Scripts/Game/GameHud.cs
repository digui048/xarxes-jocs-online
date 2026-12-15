using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The texts and panels on top of the game. The heights and the seeds come from the replicated world
public class GameHud : MonoBehaviour
{
    const float TextInterval = 0.1f;   // seconds

    static readonly Color ChargingColor = new Color(0.3f, 0.8f, 1f);
    static readonly Color ReadyColor = new Color(1f, 0.85f, 0.1f);
    static readonly Color ReadyFlash = new Color(1f, 0.45f, 0.1f);

    public LeafLeapGame game;

    public TMP_Text infoText;
    public TMP_Text timerText;
    public GameObject rankingPanel;
    public TMP_Text rankingText;
    public GameObject shotsPanel;
    public TMP_Text shotsText;
    public GameObject resultsPanel;
    public TMP_Text resultsText;
    public GameObject playAgainButton;
    public RectTransform chargePanel;
    public Image chargeFill;
    public TMP_Text chargeText;
    public Outline chargeGlow;

    float m_nextTexts;

    void Update()
    {
        if (game.Linking == null) return;   // on the way back to the menu

        bool playing = game.Phase <= GamePhase.Playing;
        timerText.text = playing ? "0:" + Mathf.CeilToInt(game.TimeLeft).ToString("00") : "";
        rankingPanel.SetActive(game.Phase != GamePhase.Results);
        chargePanel.gameObject.SetActive(playing && game.Me != null);
        if (chargePanel.gameObject.activeSelf) ShowCharge(game.Me.State);

        if (Time.time < m_nextTexts) return;
        m_nextTexts = Time.time + TextInterval;

        infoText.text = InfoLine();
        rankingText.text = string.Join("\n", game.Climbers().ConvertAll(RankingLine));
        shotsPanel.SetActive(game.Shots > 0);
        shotsText.text = Seeds(game.Shots) + " to throw: click on a rival";
    }

    public void ShowResults(List<ResultDTO> results, bool host)
    {
        resultsPanel.SetActive(true);
        playAgainButton.SetActive(host);

        List<string> lines = new List<string> { "Results", "" };
        List<string> winners = new List<string>();
        for (int i = 0; i < results.Count; i++)
        {
            ResultDTO r = results[i];
            lines.Add((i + 1) + ".   " + r.name + "   " + r.metres + " m");
            if (r.metres == results[0].metres) winners.Add(r.name);
        }
        lines.Add("");
        if (winners.Count == 1) lines.Add(winners[0] + " wins!");
        else if (winners.Count > 1) lines.Add(string.Join(" and ", winners) + " win!");
        if (!host) lines.Add("Waiting for the host to play again");
        resultsText.text = string.Join("\n", lines);
    }

    string InfoLine()
    {
        string text = "Leaf Leap";
        if (game.Me != null) text += "   -   you are the " + CapsuleColors.Name(game.Me.PlayerColor) + " capsule   -   " + game.Me.Metres + " m";
        else if (game.MyId == 0) text += "   -   you are watching, you play the next round";
        if (game.Phase == GamePhase.TimeUp) text += "   -   time is up!";
        return text;
    }

    string RankingLine(NetClimber c)
    {
        return CapsuleColors.Paint(c.playerName, c.PlayerColor) + "   " + c.Metres + " m" + (c.seeds > 0 ? "   " + Seeds(c.seeds) : "");
    }

    static string Seeds(int count)
    {
        return count + (count == 1 ? " seed" : " seeds");
    }

    // The bar fills with every right jump and pulses once the super jump is ready
    void ShowCharge(ClimberState me)
    {
        int steps = me.charged ? Climbing.ChargeSteps : me.streak + me.seedCharge;
        chargeFill.rectTransform.anchorMax = new Vector2((float)steps / Climbing.ChargeSteps, 1f);
        chargeGlow.enabled = me.charged;
        if (me.charged)
        {
            float pulse = Mathf.PingPong(Time.time * 4f, 1f);
            chargeText.text = "SPACE: SUPER JUMP!";
            chargeText.color = Color.Lerp(ReadyColor, Color.white, pulse);
            chargeFill.color = Color.Lerp(ReadyColor, ReadyFlash, pulse);
            chargeGlow.effectColor = Color.Lerp(ReadyColor, ReadyFlash, pulse);
            chargePanel.localScale = Vector3.one * (1f + 0.08f * pulse);
        }
        else
        {
            chargeText.text = "Super jump   " + steps + " / " + Climbing.ChargeSteps;
            chargeText.color = Color.white;
            chargeFill.color = ChargingColor;
            chargePanel.localScale = Vector3.one;
        }
    }
}
