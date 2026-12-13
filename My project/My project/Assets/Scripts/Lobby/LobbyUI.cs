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

    // Shown on the menu when the game scene sends us back, for example when the server is gone
    public static string PendingStatus = "";

    [Header("Network")]
    public SocketsUDPServer udpServer;
    public SocketsUDPClient udpClient;

    [Header("Screens")]
    public GameObject menuPanel;
    public GameObject waitingRoomPanel;

    [Header("Menu")]
    public ColorPicker colorPicker;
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
    bool m_focusChat;

    void Awake()
    {
        udpClient.OnWelcome += OnWelcome;
        udpClient.OnPingMeasured += OnPingMeasured;
        udpClient.OnPlayersUpdated += ShowPlayers;
        udpClient.OnChatUpdated += ShowChat;
        udpClient.OnGameStarted += OnGameStarted;

        chatInput.onSubmit.AddListener(OnChatSubmitted);

        // Other players write this text, so TMP tags must not be interpreted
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
        if (udpClient == null) return;

        udpClient.OnWelcome -= OnWelcome;
        udpClient.OnPingMeasured -= OnPingMeasured;
        udpClient.OnPlayersUpdated -= ShowPlayers;
        udpClient.OnChatUpdated -= ShowChat;
        udpClient.OnGameStarted -= OnGameStarted;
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
        else if (m_state == State.InRoom && !udpClient.IsRunning)
        {
            // Stopped without the Leave button: the server is gone
            BackToMenu("The connection with the server was lost");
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

        m_hosting = true;
        udpServer.port = port;
        udpServer.StartNetwork();

        m_state = State.StartingServer;
        SetStatus("Starting the server on port " + port + "...");
        string playerName = hostNameInput.text.Trim();
        StartCoroutine(JoinOwnServer(playerName.Length > 0 ? playerName : "Host", port));
    }

    public void JoinGame()
    {
        if (m_state != State.Menu) return;

        int port;
        if (!ReadPort(serverPortInput, out port)) return;

        string ip = serverIpInput.text.Trim();
        if (ip.Length == 0 || ip == "localhost") ip = "127.0.0.1";

        IPAddress parsed;
        if (!IPAddress.TryParse(ip, out parsed))
        {
            SetStatus("'" + ip + "' is not a valid IP address");
            return;
        }

        m_hosting = false;
        StartClient(ip, port, playerNameInput.text.Trim());
    }

    public void SendChat()
    {
        if (m_state != State.InRoom) return;

        string text = chatInput.text;
        chatInput.text = "";
        m_focusChat = true;   // the input field loses focus on submit

        udpClient.SendChat(text);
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

    // The server binds on its own thread, wait for it before joining
    IEnumerator JoinOwnServer(string playerName, int port)
    {
        float waited = 0f;
        while (udpServer.IsRunning && !udpServer.IsListening && waited < ServerStartTimeout)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!udpServer.IsListening)
        {
            BackToMenu("Could not start the server. Is port " + port + " already in use?");
            yield break;
        }

        StartClient("127.0.0.1", port, playerName);
    }

    void StartClient(string ip, int port, string playerName)
    {
        udpClient.serverIp = ip;
        udpClient.port = port;
        udpClient.userName = playerName;
        udpClient.color = colorPicker.Chosen;
        udpClient.StartNetwork();

        m_roomTitle = (m_hosting ? "Hosting on " + GetLocalIp() : "Connected to " + ip) + ":" + port;

        m_connectTimer = 0f;
        m_state = State.Connecting;
        SetStatus("Connecting to " + ip + ":" + port + "...");
    }

    void StopNetwork()
    {
        StopAllCoroutines();

        udpClient.Disconnect();
        if (m_hosting) udpServer.Disconnect();
        m_hosting = false;
    }

    void OnWelcome(WelcomeDTO welcome)
    {
        if (m_state == State.Connecting) ShowWaitingRoom();
    }

    void OnPingMeasured(int ms)
    {
        if (m_state == State.InRoom) roomTitleText.text = m_roomTitle + "   -   ping " + ms + " ms";
    }

    void ShowPlayers()
    {
        List<string> names = udpClient.Players.ConvertAll(p => CapsuleColors.Paint(p.playerName, p.color));
        playerListText.text = "Players (" + names.Count + ")\n\n" + string.Join("\n", names);
    }

    void ShowChat()
    {
        chatHistoryText.text = string.Join("\n", udpClient.ChatHistory);
    }

    void OnGameStarted(GameStartDTO game)
    {
        if (m_state == State.InRoom && !m_hosting) EnterGame();
    }

    // The connection has to survive the scene change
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
