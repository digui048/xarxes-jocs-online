using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class LeafLeapGame : MonoBehaviour
{
    public const string SceneName = "LeafLeap";
    const string MenuScene = "MainMenu";
    const byte ClimberType = 0;              // index in netPrefabs
    const byte SeedType = 1;

    const float CountdownTime = 3f;          // seconds
    const float RoundTime = 30f;
    const int MetresPerLeaf = 10;

    const float MaxResultsWait = 2f;         // seconds the host waits after the end for the last keys
    const float MinTimeToPlay = 5f;          // who joins with less than this only watches until the next round
    const float KeyMemory = 0.2f;            // seconds that a key waits for the capsule to land
    const float MessageTime = 1f;
    const float TextInterval = 0.1f;
    const float SeedReach = 0.5f;            // less than from one leaf to the next
    const float CameraAbove = 3f;
    const float CameraDistance = 12f;
    const float CameraMargin = 2.5f;         // to each side of the beanstalks
    const float CameraSpeed = 5f;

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
    public GameObject shotsPanel;
    public TMP_Text shotsText;
    public GameMessage message;
    public GameChat chat;
    public Camera gameCamera;
    public Material baseMaterial;   // a URP Lit asset, so builds include the shader

    public WorldServer worldServer;
    public WorldClient worldClient;
    public SeedSpawner seedSpawner;
    public List<GameObject> netPrefabs;   // the same list for the server and the clients

    enum Phase { Countdown, Playing, TimeUp, Results }

    SocketsUDPClient m_client;
    SocketsUDPServer m_server;   // only on the host
    GameStartDTO m_game;
    Beanstalks m_stalks;
    bool m_leaving;

    Phase m_phase = Phase.Countdown;
    float m_roundEnd;
    int m_count;                 // the number of the countdown on screen
    bool m_decided;              // host only, the results are out
    float m_nextTexts;

    NetClimber m_me;             // null until it arrives, or if I only watch
    ClientProxy m_host;          // host only, me in the server
    ClimberKey m_key;            // pressed, and not sent yet
    float m_keyTime;
    int m_nextInput;
    int m_thrown;                // seeds, also the ones the server has not answered yet
    readonly RenderClock m_clock = new RenderClock();   // for the other capsules

    public LinkingContext Linking { get { return m_server != null ? worldServer.Linking : worldClient.Linking; } }
    public int MyId { get { return m_game.yourId; } }
    public PredictedClimber Prediction { get { return m_me != null ? m_me.Prediction : null; } }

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
        if (m_client.LastResults.results != null) OnGameOver(m_client.LastResults);
    }

    void OnDestroy()
    {
        if (m_server != null)
        {
            m_server.OnPlayerJoined -= OnPlayerJoined;
            m_server.OnTick -= SendInput;
        }
        if (worldServer != null) worldServer.OnShotResult -= OnShotResult;
        if (m_client == null) return;
        m_client.OnGameOver -= OnGameOver;
        m_client.OnTick -= SendInput;
        m_client.OnShotResult -= OnShotResult;
        m_client.OnGameStarted -= OnNewRound;
    }

    void StartAsHost()
    {
        m_game = m_server.NewRound(CountdownTime, RoundTime);
        m_roundEnd = m_server.RoundEnd;
        m_stalks = new Beanstalks(m_game.seed, baseMaterial);

        m_server.OnTick += SendInput;   // before the world, so a key counts in this same tick
        worldServer.Begin(m_server, netPrefabs, m_stalks);
        worldServer.OnShotResult += OnShotResult;
        seedSpawner.Begin(worldServer, m_stalks, CountdownTime);
        foreach (ClientProxy player in m_server.Clients) AddPlayer(player);
        m_server.StartRound();
        m_server.OnPlayerJoined += OnPlayerJoined;
    }

    void StartAsClient()
    {
        m_game = m_client.CurrentGame;
        m_roundEnd = m_client.RoundEnd;
        m_stalks = new Beanstalks(m_game.seed, baseMaterial);

        worldClient.Begin(m_client, netPrefabs);
        m_client.OnTick += SendInput;
        m_client.OnShotResult += OnShotResult;
        m_client.OnGameStarted += OnNewRound;
    }

    // Host only: somebody joined in the middle of the round
    void OnPlayerJoined(ClientProxy player)
    {
        if (m_roundEnd - Time.unscaledTime >= MinTimeToPlay) AddPlayer(player);
    }

    // Host only: a capsule, on the first beanstalk that nobody is using
    void AddPlayer(ClientProxy player)
    {
        List<NetClimber> climbers = Climbers();
        int column = 0;
        while (climbers.Exists(c => c.Column == column)) column++;

        NetClimber climber = (NetClimber)worldServer.Spawn(ClimberType);
        climber.SetPlayer(player.data, column);
        climber.Remember(m_server.CurrentTick, m_stalks);
        seedSpawner.AddClimber(climber);

        player.objectId = climber.id;
        if (player.playerId != m_client.PlayerId) return;
        m_host = player;
        m_game.yourId = climber.id;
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

        float timeLeft = m_roundEnd - Time.unscaledTime;
        FindMyClimber();
        if (m_phase == Phase.Countdown) CountDown(timeLeft);
        if (m_phase == Phase.Playing)
        {
            if (timeLeft > 0f)
            {
                ReadKeys();
                ReadMouse();
            }
            else
            {
                m_phase = Phase.TimeUp;
                message.Show("TIME!", MessageTime);
                if (m_server != null) seedSpawner.Stop();
            }
        }
        if (m_server != null) DecideRound(timeLeft);

        ShowCharge();
        ShowTexts();
        timerText.text = m_phase <= Phase.Playing ? "0:" + Mathf.CeilToInt(Mathf.Min(timeLeft, RoundTime)).ToString("00") : "";
    }

    // After the Update of the client and the server, so the tick of this frame already counts
    void LateUpdate()
    {
        if (m_leaving) return;

        m_clock.Update(m_server != null ? m_server.CurrentTick : worldClient.NewestTick, Time.deltaTime);
        foreach (NetClimber climber in Climbers())
        {
            if (climber == m_me) climber.DrawMine(m_server != null ? m_server.TickPart : m_client.TickPart, m_stalks);
            else climber.DrawAt(m_clock.ShownTick);
        }
        FollowWithCamera();
    }

    // Who joins in the middle of the round does not see it
    void CountDown(float timeLeft)
    {
        int count = Mathf.Max(0, Mathf.CeilToInt(timeLeft - RoundTime));
        if (count != m_count) message.Show(count > 0 ? count.ToString() : "GO!", MessageTime);
        m_count = count;
        if (count == 0) m_phase = Phase.Playing;
    }

    // On the clients the capsule arrives with the first packet of the server
    void FindMyClimber()
    {
        if (m_me != null) return;

        m_me = FindClimber(m_game.yourId);
        if (m_me != null && m_server == null) m_me.StartPrediction(m_stalks);   // the host has no delay to hide
    }

    NetClimber FindClimber(int id)
    {
        GameObject go = Linking.Find(id);
        return go != null ? go.GetComponent<NetClimber>() : null;
    }

    void ReadKeys()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || chat.Writing) return;

        if (keyboard.spaceKey.wasPressedThisFrame) PressKey(ClimberKey.Super);
        else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) PressKey(ClimberKey.Left);
        else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) PressKey(ClimberKey.Right);
    }

    void PressKey(ClimberKey key)
    {
        m_key = key;
        m_keyTime = Time.unscaledTime;
    }

    // The last one pressed. If it comes a bit before landing, it waits until the capsule can jump
    ClimberKey TakeKey()
    {
        if (m_me.State.BusyNextTick && Time.unscaledTime - m_keyTime < KeyMemory) return ClimberKey.None;

        ClimberKey key = m_key;
        m_key = ClimberKey.None;
        return key;
    }

    // Each seed I have taken can be thrown once, towards the mouse
    void ReadMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame || m_me == null || m_thrown >= m_me.seeds) return;

        Vector2 at = mouse.position.ReadValue();
        if (EventSystem.current.IsPointerOverGameObject() || NetDebugOverlay.Covers(at)) return;

        // The beanstalks are on the plane z = 0
        Ray ray = gameCamera.ScreenPointToRay(at);
        Vector2 from = m_me.transform.position;
        Vector2 direction = ((Vector2)ray.GetPoint(-ray.origin.z / ray.direction.z) - from).normalized;
        Shoot(new ShotDTO
        {
            input = m_nextInput - 1, tick = m_clock.ShownTick, x = from.x, y = from.y, dirX = direction.x, dirY = direction.y,
        });
    }

    // The seed flies at once. The rival only falls when the server says so
    void Shoot(ShotDTO shot)
    {
        m_thrown++;
        ShowShot(shot, m_me, Shooting.FirstHit(shot, m_me, Climbers()));

        if (m_server != null) m_host.shots.Enqueue(shot);
        else m_client.SendShot(shot);
    }

    void OnShotResult(ShotResultDTO result)
    {
        NetClimber shooter = FindClimber(result.shooterId);
        NetClimber target = FindClimber(result.targetId);
        bool mine = result.shooterId == m_game.yourId;
        if (!mine) ShowShot(result.shot, shooter, target);   // mine is already on screen

        if (mine && target != null) message.Show("You hit " + target.playerName + "!", MessageTime);
        else if (shooter != null && result.targetId == m_game.yourId) message.Show(shooter.playerName + " hit you!", MessageTime);
    }

    void ShowShot(ShotDTO shot, NetClimber shooter, NetClimber target)
    {
        if (shooter != null) shooter.Pulse();
        FlyingSeed.Throw(netPrefabs[SeedType], new Vector3(shot.x, shot.y), new Vector3(shot.dirX, shot.dirY), target, shooter == m_me);
    }

    // On a client. The answer of the server takes a round trip
    void HideTakenSeed()
    {
        if (m_me.State.stood == 0) return;

        Vector3 leaf = m_stalks.Stand(m_me.Column, m_me.State.stood);
        foreach (NetSeed seed in Linking.FindAll<NetSeed>())
            if (Vector3.Distance(seed.transform.position, leaf) < SeedReach) seed.Hide();
    }

    // One per tick, also without a key: the capsule moves one tick with each of them. The host is already in
    // the server, so its own do not travel
    void SendInput()
    {
        if (m_me == null) return;

        InputDTO input = new InputDTO { number = m_nextInput++, key = TakeKey(), finished = m_phase > Phase.Playing };
        if (m_server != null) m_host.inputs.Enqueue(input);
        else
        {
            m_me.Prediction.Predict(input);
            HideTakenSeed();
            m_client.SendInput(input);
        }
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
    // Their OnDestroy() says goodbye and stops the server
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

    // Only the host decides who won, from its own world. It waits for the last keys of everybody, but not
    // forever
    void DecideRound(float timeLeft)
    {
        if (m_decided || timeLeft > 0f) return;
        if (timeLeft > -MaxResultsWait && !worldServer.EverybodyFinished()) return;

        m_server.EndRound(ComputeResults());
        m_decided = true;
    }

    GameOverDTO ComputeResults()
    {
        List<ResultDTO> results = Climbers().ConvertAll(
            c => new ResultDTO { name = c.playerName, metres = c.Level * MetresPerLeaf });
        return new GameOverDTO { seed = m_game.seed, results = results };
    }

    void OnGameOver(GameOverDTO results)
    {
        if (results.seed != m_game.seed) return;   // from the round before

        m_phase = Phase.Results;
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
        List<NetClimber> climbers = Linking.FindAll<NetClimber>();
        climbers.Sort((a, b) => b.Level.CompareTo(a.Level));
        return climbers;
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

    // The heights and the seeds come from the replicated world
    void ShowTexts()
    {
        rankingText.transform.parent.gameObject.SetActive(m_phase != Phase.Results);
        if (Time.time < m_nextTexts) return;

        m_nextTexts = Time.time + TextInterval;
        infoText.text = InfoLine();

        int shots = m_me != null && m_phase == Phase.Playing ? m_me.seeds - m_thrown : 0;
        shotsPanel.SetActive(shots > 0);
        shotsText.text = shots + (shots == 1 ? " seed" : " seeds") + " to throw: click on a rival";
        rankingText.text = string.Join("\n", Climbers().ConvertAll(RankingLine));
    }

    string InfoLine()
    {
        string text = "Leaf Leap";
        if (m_me != null) text += "   -   you are the " + CapsuleColors.Name(m_me.PlayerColor) + " capsule   -   " + m_me.Level * MetresPerLeaf + " m";
        else if (m_game.yourId == 0) text += "   -   you are watching, you play the next round";
        if (m_phase == Phase.TimeUp) text += "   -   time is up!";
        return text;
    }

    // The bar fills with every right jump and pulses once the super jump is ready
    void ShowCharge()
    {
        bool playing = m_phase <= Phase.Playing && m_me != null;
        chargePanel.gameObject.SetActive(playing);
        if (!playing) return;

        ClimberState me = m_me.State;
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

    string RankingLine(NetClimber c)
    {
        string seeds = c.seeds == 0 ? "" : "   " + c.seeds + (c.seeds == 1 ? " seed" : " seeds");
        return CapsuleColors.Paint(c.playerName, c.PlayerColor) + "   " + c.Level * MetresPerLeaf + " m" + seeds;
    }
}
