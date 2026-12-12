using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class LeafLeapGame : MonoBehaviour
{
    public const string SceneName = "LeafLeap";
    const string MenuScene = "MainMenu";
    const byte ClimberType = 0;              // index in netPrefabs

    const float RoundTime = 30f;             // seconds
    const int MetresPerLeaf = 10;

    const float JumpTime = 0.25f;            // seconds
    const float JumpArc = 0.8f;
    const float FallTime = 0.35f;            // seconds, plus FallTimePerLevel for each leaf lost
    const float FallTimePerLevel = 0.04f;
    const float MissPenalty = 0.3f;          // seconds without control after a fall
    const int ChargeSteps = 10;              // to charge the super jump: 1 for each right jump in a row...
    const int SeedSteps = 3;                 // ...and 3 for each seed, which a wrong jump does not take away
    const int SuperJumpLeaves = 3;
    const float SuperJumpTime = 0.45f;
    const float SuperJumpArc = 1.6f;

    const float SendInterval = 0.05f;        // 20 states per second
    const float MaxResultsWait = 2f;         // seconds the host waits after the end for the last states
    const float MinTimeToPlay = 5f;          // who joins with less than this only watches until the next round
    const float ResultsRepeat = 1f;          // seconds between copies of the results
    const float RankingInterval = 0.2f;
    const float CameraAbove = 3f;
    const float CameraDistance = 12f;
    const float CameraMargin = 2.5f;         // to each side of the beanstalks
    const float CameraSpeed = 5f;
    const float FacingCamera = 180f;

    static readonly Color ChargingColor = new Color(0.3f, 0.8f, 1f);
    static readonly Color ReadyColor = new Color(1f, 0.85f, 0.1f);
    static readonly Color ReadyFlash = new Color(1f, 0.45f, 0.1f);

    public TMP_Text infoText;
    public TMP_Text timerText;
    public TMP_Text rankingText;
    public GameObject resultsPanel;
    public TMP_Text resultsText;
    public GameObject playAgainButton;
    public RectTransform chargePanel;
    public UnityEngine.UI.Image chargeFill;
    public TMP_Text chargeText;
    public UnityEngine.UI.Outline chargeGlow;
    public Camera gameCamera;
    public Material baseMaterial;   // a URP Lit asset, so builds include the shader

    public WorldServer worldServer;
    public WorldClient worldClient;
    public SeedSpawner seedSpawner;
    public List<GameObject> netPrefabs;   // the same list for the server and the clients

    enum Phase { Playing, TimeUp, Results }

    SocketsUDPClient m_client;
    SocketsUDPServer m_server;   // only on the host
    GameStartDTO m_game;
    Beanstalks m_stalks;
    bool m_leaving;

    Phase m_phase = Phase.Playing;
    float m_roundEnd;
    GameOverDTO m_results;
    float m_nextResults;
    float m_nextRanking;

    NetClimber m_me;
    int m_level;                 // 0 is the ground
    ClimberAction m_action;
    int m_streak;
    int m_seedCharge;
    int m_seedsTaken;
    bool m_charged;
    float m_facing = FacingCamera;
    Vector3 m_jumpFrom;
    Vector3 m_jumpTo;
    float m_jumpArc;
    float m_jumpStart;
    float m_jumpDuration;
    float m_busyUntil;
    float m_nextSend;
    int m_sequence;

    public LinkingContext Linking { get { return m_server != null ? worldServer.Linking : worldClient.Linking; } }
    public int MyId { get { return m_game.yourId; } }

    void Start()
    {
        m_client = FindFirstObjectByType<SocketsUDPClient>();
        m_server = FindFirstObjectByType<SocketsUDPServer>();
        if (m_client == null || !m_client.IsRunning)
        {
            BackToMenu("The connection with the server was lost");
            return;
        }

        if (m_server != null) StartAsHost();
        else StartAsClient();
        m_client.OnGameOver += OnGameOver;

        gameCamera.transform.position = new Vector3(0f, CameraAbove, -CameraDistance);
        resultsPanel.SetActive(false);
        ShowInfo();
    }

    void OnDestroy()
    {
        if (m_server != null) m_server.OnPlayerJoined -= OnPlayerJoined;
        if (m_client == null) return;
        m_client.OnGameOver -= OnGameOver;
        m_client.OnGameStarted -= OnNewRound;
    }

    void StartAsHost()
    {
        m_game = m_server.NewRound(RoundTime);
        m_roundEnd = m_server.RoundEnd;
        m_stalks = new Beanstalks(m_game.seed, baseMaterial);

        worldServer.Begin(m_server, netPrefabs);
        seedSpawner.Begin(worldServer, m_stalks);
        foreach (ClientProxy player in m_server.Clients) AddPlayer(player);
        m_server.OnPlayerJoined += OnPlayerJoined;
    }

    void StartAsClient()
    {
        m_game = m_client.CurrentGame;
        m_roundEnd = m_client.RoundEnd;
        m_stalks = new Beanstalks(m_game.seed, baseMaterial);

        worldClient.Begin(m_client, netPrefabs);
        m_client.OnGameStarted += OnNewRound;
    }

    // Host only: somebody joined in the middle of the round
    void OnPlayerJoined(ClientProxy player)
    {
        if (m_phase == Phase.Playing && m_roundEnd - Time.time >= MinTimeToPlay) AddPlayer(player);
    }

    // Host only: a capsule, on the first beanstalk that nobody is using
    void AddPlayer(ClientProxy player)
    {
        List<NetClimber> climbers = Climbers();
        int column = 0;
        while (climbers.Exists(c => c.Column == column)) column++;

        NetClimber climber = (NetClimber)worldServer.Spawn(ClimberType);
        climber.SetPlayer(player.data, column);
        climber.SetPose(m_stalks.Stand(column, 0), FacingCamera);
        seedSpawner.AddClimber(climber);

        player.objectId = climber.id;
        if (player.playerId == m_client.PlayerId) m_game.yourId = climber.id;
    }

    void Update()
    {
        if (m_leaving) return;
        if (m_client == null || !m_client.IsRunning)
        {
            BackToMenu("The connection with the server was lost");
            return;
        }

        foreach (NetClimber climber in Climbers()) m_stalks.Build(climber.Column);

        float timeLeft = m_roundEnd - Time.time;
        bool ready = FindMyClimber();
        if (m_phase == Phase.Playing)
        {
            if (timeLeft <= 0f)
            {
                m_phase = Phase.TimeUp;
                if (m_server != null) seedSpawner.Stop();
                ShowInfo();
            }
            else if (ready)
            {
                TakeSeeds();
                ReadInput();
            }
        }
        if (m_server != null) DecideRound(timeLeft);

        if (ready)
        {
            MoveMe();
            SendState();
        }
        FollowWithCamera();
        ShowCharge();
        ShowRanking();
        timerText.text = m_phase == Phase.Playing ? "0:" + Mathf.CeilToInt(timeLeft).ToString("00") : "";
    }

    // On the clients the capsule arrives with the first packet of the server
    bool FindMyClimber()
    {
        if (m_me != null) return true;

        GameObject go = Linking.Find(m_game.yourId);
        if (go == null) return false;

        m_me = go.GetComponent<NetClimber>();
        m_me.isMine = true;
        m_jumpFrom = m_jumpTo = m_stalks.Stand(m_me.Column, m_level);
        ShowInfo();
        return true;
    }

    public void Leave()
    {
        BackToMenu("");
    }

    // Host only: the scene starts again with a new beanstalk, and takes the others with it
    public void PlayAgain()
    {
        if (m_server != null && m_phase == Phase.Results) SceneManager.LoadScene(SceneName);
    }

    // The network objects were kept alive for this scene, so they go away here.
    // Their OnDestroy() sends LEAVE: and stops the server
    void BackToMenu(string status)
    {
        if (m_leaving) return;
        m_leaving = true;
        UdpSender.StopSimulation();

        LobbyUI.PendingStatus = status;
        if (m_client != null) Destroy(m_client.gameObject);
        if (m_server != null) Destroy(m_server.gameObject);
        SceneManager.LoadScene(MenuScene);
    }

    void OnNewRound(GameStartDTO game)
    {
        SceneManager.LoadScene(SceneName);
    }

    // ---------------------------------------------------------------------------------- round

    // Only the host decides who won, from its own world. It waits for the last state of everybody, but
    // not forever, and repeats the results in case a datagram is lost
    void DecideRound(float timeLeft)
    {
        if (timeLeft > 0f || Time.time < m_nextResults) return;
        if (m_results.results == null)
        {
            if (timeLeft > -MaxResultsWait && !worldServer.EverybodyFinished(m_game.yourId)) return;
            worldServer.ApplyStates();   // the last ones may still be waiting for the next tick
            m_results = ComputeResults();
        }

        m_server.BroadcastGameOver(m_results);
        m_nextResults = Time.time + ResultsRepeat;
    }

    GameOverDTO ComputeResults()
    {
        List<ResultDTO> results = Climbers().ConvertAll(
            c => new ResultDTO { name = c.playerName, metres = c.level * MetresPerLeaf });
        return new GameOverDTO { seed = m_game.seed, results = results };
    }

    void OnGameOver(GameOverDTO results)
    {
        if (results.seed != m_game.seed) return;   // a late copy from the round before

        m_phase = Phase.Results;
        ShowInfo();
        resultsPanel.SetActive(true);
        playAgainButton.SetActive(m_server != null);

        List<string> lines = new List<string> { "Results", "" };
        List<string> winners = new List<string>();
        for (int i = 0; i < results.results.Count; i++)
        {
            ResultDTO r = results.results[i];
            lines.Add((i + 1) + ".   " + r.name + "   " + r.metres + " m");
            if (r.metres == results.results[0].metres) winners.Add(r.name);
        }
        lines.Add("");
        if (winners.Count == 1) lines.Add(winners[0] + " wins!");
        else if (winners.Count > 1) lines.Add(string.Join(" and ", winners) + " win!");
        if (m_server == null) lines.Add("Waiting for the host to play again");
        resultsText.text = string.Join("\n", lines);
    }

    // The ones still playing, highest first
    List<NetClimber> Climbers()
    {
        List<NetClimber> climbers = new List<NetClimber>();
        foreach (int id in Linking.Ids)
        {
            GameObject go = Linking.Find(id);
            NetClimber climber = go != null ? go.GetComponent<NetClimber>() : null;
            if (climber != null) climbers.Add(climber);
        }
        climbers.Sort((a, b) => b.level.CompareTo(a.level));
        return climbers;
    }

    // ------------------------------------------------------------------------------- climbing

    void ReadInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || Time.time < m_busyUntil) return;

        if (keyboard.spaceKey.wasPressedThisFrame && m_charged) SuperJump();
        else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) Jump(-1);
        else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) Jump(1);
    }

    // The right side climbs one leaf. The wrong one falls to the first leaf below on that side,
    // or to the ground, and breaks the streak
    void Jump(int side)
    {
        int target = m_level + 1;
        bool hit = target <= Beanstalks.Levels && m_stalks.Side(target) == side;
        if (!hit)
        {
            target = m_level;
            while (target > 0 && m_stalks.Side(target) != side) target--;
        }

        m_facing = side * 90f;
        if (hit)
        {
            m_streak++;
            CheckCharge();
            StartJump(ClimberAction.Jump, target, JumpTime, JumpArc, 0f);
        }
        else
        {
            m_streak = 0;
            StartJump(ClimberAction.Fall, target, FallTime + (m_level - target) * FallTimePerLevel, JumpArc, MissPenalty);
        }
    }

    void SuperJump()
    {
        int target = Mathf.Min(m_level + SuperJumpLeaves, Beanstalks.Levels);
        m_charged = false;
        m_streak = 0;
        m_seedCharge = 0;
        m_facing = m_stalks.Side(target) * 90f;
        StartJump(ClimberAction.SuperJump, target, SuperJumpTime, SuperJumpArc, 0f);
    }

    // The server counts the seeds of every capsule, also the ones of this PC
    void TakeSeeds()
    {
        if (m_me.seeds == m_seedsTaken) return;

        m_seedCharge += (m_me.seeds - m_seedsTaken) * SeedSteps;
        m_seedsTaken = m_me.seeds;
        CheckCharge();
    }

    void CheckCharge()
    {
        if (m_streak + m_seedCharge >= ChargeSteps) m_charged = true;
    }

    void StartJump(ClimberAction action, int target, float duration, float arc, float stun)
    {
        m_action = action;
        m_jumpFrom = m_me.transform.position;
        m_jumpTo = m_stalks.Stand(m_me.Column, target);
        m_jumpArc = arc;
        m_jumpStart = Time.time;
        m_jumpDuration = duration;
        m_busyUntil = m_jumpStart + duration + stun;
        m_level = target;
        ShowInfo();
    }

    void MoveMe()
    {
        float t = m_jumpDuration > 0f ? Mathf.Clamp01((Time.time - m_jumpStart) / m_jumpDuration) : 1f;
        Vector3 position = Vector3.Lerp(m_jumpFrom, m_jumpTo, t) + Vector3.up * (4f * t * (1f - t) * m_jumpArc);

        m_me.SetPose(position, m_facing);
        m_me.level = m_level;
        m_me.action = t < 1f ? m_action : ClimberAction.Idle;
    }

    // The host's capsule is already in the server's world
    void SendState()
    {
        if (m_server != null || Time.time < m_nextSend) return;

        m_nextSend = Mathf.Max(m_nextSend + SendInterval, Time.time);
        m_client.SendState(m_me.State(m_sequence++, m_phase != Phase.Playing));
    }

    // -------------------------------------------------------------------------------------- view

    // Follows my capsule, or the highest one if I am only watching, as far as needed to see every beanstalk
    void FollowWithCamera()
    {
        NetClimber target = m_me;
        if (target == null)
        {
            List<NetClimber> climbers = Climbers();
            if (climbers.Count == 0) return;
            target = climbers[0];
        }

        float halfWidth = (m_stalks.Right - m_stalks.Left) / 2f + CameraMargin;
        float widthPerMetre = Mathf.Tan(gameCamera.fieldOfView * Mathf.Deg2Rad / 2f) * gameCamera.aspect;
        Vector3 goal = new Vector3((m_stalks.Left + m_stalks.Right) / 2f, target.transform.position.y + CameraAbove,
            -Mathf.Max(CameraDistance, halfWidth / widthPerMetre));

        gameCamera.transform.position = Vector3.Lerp(gameCamera.transform.position, goal, 1f - Mathf.Exp(-CameraSpeed * Time.deltaTime));
    }

    void ShowInfo()
    {
        string text = "Leaf Leap";
        if (m_me != null) text += "   -   you are the " + CapsuleColors.Name(m_me.PlayerColor) + " capsule   -   " + m_level * MetresPerLeaf + " m";
        else if (m_game.yourId == 0) text += "   -   you are watching, you play the next round";
        if (m_phase == Phase.TimeUp) text += "   -   time is up!";
        infoText.text = text;
    }

    // The bar fills with every right jump and pulses once the super jump is ready
    void ShowCharge()
    {
        bool playing = m_phase == Phase.Playing && m_game.yourId != 0;
        chargePanel.gameObject.SetActive(playing);
        if (!playing) return;

        int steps = m_charged ? ChargeSteps : m_streak + m_seedCharge;
        float fill = (float)steps / ChargeSteps;
        chargeFill.rectTransform.anchorMax = new Vector2(fill, 1f);
        chargeGlow.enabled = m_charged;
        if (m_charged)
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
            chargeText.text = "Super jump   " + steps + " / " + ChargeSteps;
            chargeText.color = Color.white;
            chargeFill.color = ChargingColor;
            chargePanel.localScale = Vector3.one;
        }
    }

    // The heights and the seeds come from the replicated world
    void ShowRanking()
    {
        rankingText.transform.parent.gameObject.SetActive(m_phase != Phase.Results);
        if (Time.time < m_nextRanking) return;

        m_nextRanking = Time.time + RankingInterval;
        rankingText.text = string.Join("\n", Climbers().ConvertAll(RankingLine));
    }

    string RankingLine(NetClimber c)
    {
        string seeds = c.seeds == 0 ? "" : "   " + c.seeds + (c.seeds == 1 ? " seed" : " seeds");
        return CapsuleColors.Paint(c.playerName, c.PlayerColor) + "   " + c.level * MetresPerLeaf + " m" + seeds;
    }
}
