using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LobbyUI : MonoBehaviour
{
    const int DefaultPort = 9050;
    const float ServerStartTimeout = 2f;   // seconds
    const float ConnectTimeout = 5f;       // seconds
    const int MaxPokemons = 6;

    // Shown on the menu when the game scene sends us back, for example when the server is gone
    public static string PendingStatus = "";

    [Header("Network: the room and the game")]
    public SocketsUDPServer udpServer;
    public SocketsUDPClient udpClient;

    [Header("Network: the chat")]
    public SocketsTCPServer tcpServer;
    public SocketsTCPClient tcpClient;

    [Header("Screens")]
    public GameObject menuPanel;
    public GameObject waitingRoomPanel;

    [Header("Menu")]
    public TMP_InputField levelInput;
    public TMP_InputField pokemonInput;
    public TMP_InputField hostNameInput;
    public TMP_InputField hostPortInput;
    public TMP_Text localIpText;
    public TMP_InputField playerNameInput;
    public TMP_InputField serverIpInput;
    public TMP_InputField serverPortInput;
    public TMP_Text statusText;

    [Header("Waiting room")]
    public TMP_Text roomTitleText;
    public TMP_Text playerListText;
    public TMP_Text chatHistoryText;
    public TMP_InputField chatInput;
    public GameObject startButton;

    enum State { Menu, StartingServer, Connecting, InRoom, InGame }

    State m_state = State.Menu;
    bool m_hosting;
    float m_connectTimer;
    string m_roomTitle = "";
    string m_chatStatus = "";
    bool m_focusChat;

    bool ServersRunning { get { return udpServer.IsRunning && tcpServer.IsRunning; } }
    bool ServersListening { get { return udpServer.IsListening && tcpServer.IsListening; } }

    // The room works without the chat, for example if a firewall only blocks TCP
    string ChatStatus
    {
        get
        {
            if (tcpClient.IsConnected) return "";
            return tcpClient.IsRunning ? "Connecting to the chat..." : "The chat is not available";
        }
    }

    void Awake()
    {
        tcpClient.OnChatMessageReceived += OnChatMessageReceived;
        udpClient.OnWelcome += OnWelcome;
        udpClient.OnPingMeasured += OnPingMeasured;
        udpClient.OnPlayersUpdated += OnPlayersUpdated;
        udpClient.OnGameStarted += OnGameStarted;
        udpServer.OnPlayerGone += OnPlayerGone;

        chatInput.onSubmit.AddListener(OnChatSubmitted);

        // Other players write these texts, so TMP tags must not be interpreted
        playerListText.richText = false;
        chatHistoryText.richText = false;
    }

    void Start()
    {
        localIpText.text = GetLocalIp();
        ShowMenu(PendingStatus);
        PendingStatus = "";
    }

    void OnDestroy()
    {
        if (tcpClient != null) tcpClient.OnChatMessageReceived -= OnChatMessageReceived;
        if (udpServer != null) udpServer.OnPlayerGone -= OnPlayerGone;
        if (udpClient != null)
        {
            udpClient.OnWelcome -= OnWelcome;
            udpClient.OnPingMeasured -= OnPingMeasured;
            udpClient.OnPlayersUpdated -= OnPlayersUpdated;
            udpClient.OnGameStarted -= OnGameStarted;
        }
    }

    void Update()
    {
        if (m_state == State.Connecting)
        {
            // Without this timeout UDP would keep trying to join forever
            m_connectTimer += Time.unscaledDeltaTime;

            if (!udpClient.IsRunning) BackToMenu(udpClient.RefuseReason ?? "Could not connect to the server");
            else if (m_connectTimer > ConnectTimeout) BackToMenu("The server did not answer");
        }
        else if (m_state == State.InRoom)
        {
            // Stopped without the Leave button: the server is gone
            if (!udpClient.IsRunning) BackToMenu("The connection with the server was lost");
            else if (m_chatStatus != ChatStatus) ShowChat();
        }

        if (m_focusChat)
        {
            m_focusChat = false;
            chatInput.ActivateInputField();
        }
    }

    public void HostGame()
    {
        if (m_state != State.Menu) return;

        int port;
        if (!ReadPort(hostPortInput, out port)) return;

        int level;
        List<Pokemon> team;
        if (!ReadTeam(out level, out team)) return;

        // TCP and UDP ports are independent, both servers use the same number
        m_hosting = true;
        udpServer.port = port;
        tcpServer.port = port;
        udpServer.StartNetwork();
        tcpServer.StartNetwork();

        m_state = State.StartingServer;
        SetStatus("Starting the server on port " + port + "...");
        string playerName = hostNameInput.text.Trim();
        StartCoroutine(JoinOwnServer(playerName.Length > 0 ? playerName : "Host", port, level, team));
    }

    public void JoinGame()
    {
        if (m_state != State.Menu) return;

        int port;
        if (!ReadPort(serverPortInput, out port)) return;

        int level;
        List<Pokemon> team;
        if (!ReadTeam(out level, out team)) return;

        string ip = serverIpInput.text.Trim();
        if (ip.Length == 0 || ip == "localhost") ip = "127.0.0.1";

        IPAddress parsed;
        if (!IPAddress.TryParse(ip, out parsed))
        {
            SetStatus("'" + ip + "' is not a valid IP address");
            return;
        }

        m_hosting = false;
        StartClient(ip, port, playerNameInput.text.Trim(), level, team);
    }

    public void SendChat()
    {
        if (m_state != State.InRoom || !tcpClient.IsConnected) return;

        string text = chatInput.text;
        chatInput.text = "";
        m_focusChat = true;   // the input field loses focus on submit

        tcpClient.SendChatMessage(text);
    }

    // Only the host has the button. Its game scene creates the round and tells the others
    public void StartGame()
    {
        if (m_state == State.InRoom && m_hosting) EnterGame();
    }

    public void LeaveGame()
    {
        BackToMenu("");
    }

    // The servers bind on their own threads, wait for them before joining
    IEnumerator JoinOwnServer(string playerName, int port, int level, List<Pokemon> team)
    {
        float waited = 0f;
        while (ServersRunning && !ServersListening && waited < ServerStartTimeout)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!ServersListening)
        {
            BackToMenu("Could not start the server. Is port " + port + " already in use?");
            yield break;
        }

        StartClient("127.0.0.1", port, playerName, level, team);
    }

    void StartClient(string ip, int port, string playerName, int level, List<Pokemon> team)
    {
        udpClient.serverIp = ip;
        udpClient.port = port;
        udpClient.userName = playerName;
        udpClient.level = level;
        udpClient.pokemons = team;
        udpClient.StartNetwork();

        m_roomTitle = (m_hosting ? "Hosting on " + GetLocalIp() : "Connected to " + ip) + ":" + port;

        m_connectTimer = 0f;
        m_state = State.Connecting;
        SetStatus("Connecting to " + ip + ":" + port + "...");
    }

    void StopNetwork()
    {
        StopAllCoroutines();

        // Client first, so its LEAVE: still reaches the server
        tcpClient.Disconnect();
        udpClient.Disconnect();

        if (m_hosting)
        {
            tcpServer.Disconnect();
            udpServer.Disconnect();
        }
        m_hosting = false;
    }

    void OnWelcome(WelcomeDTO welcome)
    {
        if (m_state != State.Connecting) return;

        tcpClient.serverIp = udpClient.serverIp;
        tcpClient.port = udpClient.port;
        tcpClient.userName = welcome.name;
        tcpClient.StartNetwork();
        ShowWaitingRoom();
    }

    void OnPingMeasured(int ms)
    {
        if (m_state == State.InRoom) roomTitleText.text = m_roomTitle + "   -   ping " + ms + " ms";
    }

    void OnPlayersUpdated(List<string> players)
    {
        if (m_state == State.InRoom)
            playerListText.text = FormatPlayers(players);
    }

    // Name and level on one line, the team below
    string FormatPlayers(List<string> players)
    {
        List<string> entries = new List<string>();
        foreach (string name in players)
        {
            PlayerDTO2 dto;
            if (!udpClient.PlayerData.TryGetValue(name, out dto)) { entries.Add(name); continue; }

            string pokemons = Messages.PokemonNames(dto);
            entries.Add(name + " - level " + dto.level + "\n" + (pokemons.Length > 0 ? pokemons : "no Pokemon"));
        }
        return "Players (" + players.Count + ")\n\n" + string.Join("\n\n", entries);
    }

    void OnChatMessageReceived(string line)
    {
        if (m_state == State.InRoom) ShowChat();
    }

    void ShowChat()
    {
        m_chatStatus = ChatStatus;
        chatHistoryText.text = string.Join("\n", tcpClient.ChatHistory) +
            (m_chatStatus.Length > 0 ? "\n" + m_chatStatus : "");

        if (tcpClient.IsConnected && !chatInput.interactable) m_focusChat = true;
        chatInput.interactable = tcpClient.IsConnected;
    }

    void OnPlayerGone(ClientProxy player, string reason)
    {
        tcpServer.Announce(player.Name + " " + reason);
    }

    void OnGameStarted(GameStartDTO game)
    {
        if (m_state == State.InRoom && !m_hosting) EnterGame();
    }

    // The UDP connection has to survive the scene change. The chat closes with the rest of the menu
    void EnterGame()
    {
        m_state = State.InGame;
        DontDestroyOnLoad(udpClient.gameObject);
        if (m_hosting) DontDestroyOnLoad(udpServer.gameObject);
        SceneManager.LoadScene(LeafLeapGame.SceneName);
    }

    void OnChatSubmitted(string text)
    {
        SendChat();
    }

    void ShowMenu(string status)
    {
        m_state = State.Menu;
        menuPanel.SetActive(true);
        waitingRoomPanel.SetActive(false);
        SetStatus(status);
    }

    void ShowWaitingRoom()
    {
        m_state = State.InRoom;
        menuPanel.SetActive(false);
        waitingRoomPanel.SetActive(true);

        roomTitleText.text = m_roomTitle;
        playerListText.text = "";
        chatInput.text = "";
        startButton.SetActive(m_hosting);
        m_focusChat = true;
        ShowChat();
    }

    void BackToMenu(string status)
    {
        StopNetwork();
        ShowMenu(status);
    }

    void SetStatus(string text)
    {
        statusText.text = text;
    }

    bool ReadPort(TMP_InputField input, out int port)
    {
        string text = input.text.Trim();
        if (text.Length == 0) { port = DefaultPort; return true; }

        if (int.TryParse(text, out port) && port > 0 && port <= 65535) return true;

        SetStatus("The port has to be a number between 1 and 65535");
        return false;
    }

    bool ReadTeam(out int level, out List<Pokemon> team)
    {
        team = new List<Pokemon>();
        foreach (string name in pokemonInput.text.Split(','))
            if (name.Trim().Length > 0 && team.Count < MaxPokemons) team.Add(new Pokemon { name = name.Trim() });

        string text = levelInput.text.Trim();
        if (text.Length == 0) { level = 1; return true; }

        if (int.TryParse(text, out level) && level >= 1 && level <= 100) return true;

        SetStatus("The level has to be a number between 1 and 100");
        return false;
    }

    // Connect() on a UDP socket sends nothing, it only picks the interface the system would use
    static string GetLocalIp()
    {
        try
        {
            using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                socket.Connect("8.8.8.8", 65530);
                return ((IPEndPoint)socket.LocalEndPoint).Address.ToString();
            }
        }
        catch (SocketException)
        {
            return "127.0.0.1";   // no network
        }
    }
}
