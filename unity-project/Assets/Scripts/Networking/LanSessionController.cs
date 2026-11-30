using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public class LanSessionController : MonoBehaviour
{
    public static LanSessionController Instance { get; private set; }
    public NetworkManager Network { get; private set; }
    public UnityTransport Transport { get; private set; }
    public ushort Port = 7777;
    public static string BuildVersion => Application.version;
    public const int MaxPlayers = 6;

    private GameObject lobbyPrefab;
    private bool callbacksSubscribed;
    private bool destroying;
    private bool sessionEnding;
    private bool returningToMenu;

    public bool IsSessionEnding => sessionEnding || returningToMenu;
    public string LastDisconnectReason { get; private set; } = "";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Network = GetComponent<NetworkManager>();
        if (Network == null) Network = gameObject.AddComponent<NetworkManager>();
        Transport = GetComponent<UnityTransport>();
        if (Transport == null) Transport = gameObject.AddComponent<UnityTransport>();
        if (Network.NetworkConfig == null) Network.NetworkConfig = new NetworkConfig();
        Network.NetworkConfig.NetworkTransport = Transport;
        Network.NetworkConfig.PlayerPrefab = Resources.Load<GameObject>("Vehicles/network_russo_balt");
        lobbyPrefab = Resources.Load<GameObject>("Networking/LobbyManager");
        if (Network.NetworkConfig.PlayerPrefab != null)
            EnsureNetworkPrefab(Network.NetworkConfig.PlayerPrefab);
        if (lobbyPrefab != null)
            EnsureNetworkPrefab(lobbyPrefab);
        Network.NetworkConfig.TickRate = 50;
        Network.NetworkConfig.EnableSceneManagement = true;
        Network.NetworkConfig.ConnectionApproval = true;
        Network.NetworkConfig.ConnectionData = BuildConnectionPayload();
        if (!callbacksSubscribed)
        {
            Network.ConnectionApprovalCallback += ApproveConnection;
            Network.OnClientConnectedCallback += OnClientConnected;
            Network.OnClientDisconnectCallback += OnClientDisconnect;
            Network.OnClientStopped += OnClientStopped;
            callbacksSubscribed = true;
        }
    }

    private void Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-lanhost") Host("127.0.0.1");
            if (args[i] == "-lanjoin" && i + 1 < args.Length) Join(args[i + 1]);
        }
    }

    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        byte[] expected = BuildConnectionPayload();
        bool versionMatches = request.Payload != null && request.Payload.SequenceEqual(expected);
        bool lobbyOpen = LobbyManager.Instance == null || !LobbyManager.Instance.RaceStarted.Value;
        bool allowed = versionMatches && lobbyOpen && Network.ConnectedClientsIds.Count < MaxPlayers;
        response.Approved = allowed;
        response.CreatePlayerObject = allowed;
        if (!versionMatches)
            response.Reason = $"Несовместимая версия сборки. Требуется {BuildVersion}";
        else if (!lobbyOpen)
            response.Reason = "Гонка уже началась";
        else if (!allowed)
            response.Reason = "Лобби заполнено";
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"[LAN] Игрок подключился: {clientId}");
        if (Network.IsServer && LobbyManager.Instance != null)
            LobbyManager.Instance.RefreshRoster();
    }

    private void OnClientDisconnect(ulong clientId)
    {
        if (destroying || sessionEnding || returningToMenu || Network == null)
            return;
        // NGO recommends copying this during the callback; it can be cleared afterwards.
        string reason = Network.DisconnectReason;
        LastDisconnectReason = reason;
        Debug.Log($"[LAN] Игрок отключился: {clientId}. {(string.IsNullOrWhiteSpace(reason) ? "Причина не передана." : reason)}");
        bool localDisconnect = clientId == Network.LocalClientId;
        if (localDisconnect)
        {
            string sceneName = SceneManager.GetActiveScene().name;
            if (LobbyManager.Instance == null && sceneName != "Lobby" && !sceneName.StartsWith("Race_", StringComparison.Ordinal))
                return; // NetworkMenuUI is still connecting and will show the failure.
            BeginDisconnectReturn("Соединение с хостом потеряно. " + (string.IsNullOrWhiteSpace(reason) ? "Сеанс завершён." : reason));
            return;
        }
        if (!Network.IsServer || LobbyManager.Instance == null)
            return;

        string departedName = FindLobbyName(clientId);
        bool raceWasStarted = LobbyManager.Instance.RaceStarted.Value;
        LobbyManager.Instance.RefreshRoster();
        if (raceWasStarted)
        {
            string message = $"Игрок {departedName} отключился. Гонка остановлена, возврат в главное меню.";
            LobbyManager.Instance.LobbyNotice.Value = new FixedString128Bytes(message);
            EndSessionForEveryone(message);
        }
        else
        {
            LobbyManager.Instance.LobbyNotice.Value = new FixedString128Bytes($"Игрок {departedName} отключился. Готовность сброшена.");
            LobbyManager.Instance.TryScheduleCountdown();
        }
    }

    private void OnClientStopped(bool wasHost)
    {
        if (destroying || sessionEnding || returningToMenu) return;
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName != "Lobby" && !sceneName.StartsWith("Race_", StringComparison.Ordinal)) return;
        string reason = string.IsNullOrWhiteSpace(LastDisconnectReason) ? "Сетевое соединение остановлено." : LastDisconnectReason;
        BeginDisconnectReturn(reason);
    }

    private static string FindLobbyName(ulong clientId)
    {
        if (LobbyManager.Instance == null) return $"пилот {clientId + 1}";
        foreach (LobbyEntry entry in LobbyManager.Instance.Entries)
            if (entry.ClientId == clientId) return entry.Name.ToString();
        return $"пилот {clientId + 1}";
    }

    public void EndSessionForEveryone(string reason)
    {
        if (sessionEnding || returningToMenu || Network == null || !Network.IsListening)
            return;
        LastDisconnectReason = reason;
        if (Network.IsServer && LobbyManager.Instance != null)
            LobbyManager.Instance.NotifySessionEndedClientRpc(new FixedString128Bytes(reason ?? "Сетевая гонка остановлена."));
        BeginDisconnectReturn(reason);
    }

    public void ReceiveSessionEnded(string reason)
    {
        LastDisconnectReason = reason;
        BeginDisconnectReturn(reason);
    }

    private void BeginDisconnectReturn(string reason)
    {
        if (sessionEnding || returningToMenu)
            return;
        sessionEnding = true;
        Time.timeScale = 1f;
        RaceManager.Instance?.AbortNetworkRace(reason);
        NetworkMenuUI.Instance?.Close();
        NetworkDisconnectUI.Show(reason, ReturnToMainMenu);
        StartCoroutine(AutoReturnFromDisconnect());
    }

    private IEnumerator AutoReturnFromDisconnect()
    {
        float remaining = 4f;
        while (remaining > 0f)
        {
            remaining -= Time.unscaledDeltaTime;
            NetworkDisconnectUI.SetCountdown(Mathf.Max(0, Mathf.CeilToInt(remaining)));
            yield return null;
        }
        ReturnToMainMenu();
    }

    public void Host(string address = "127.0.0.1")
    {
        if (Network.IsListening || !ValidateNetworkPrefabs()) return;
        sessionEnding = false;
        returningToMenu = false;
        LastDisconnectReason = "";
        Network.NetworkConfig.ConnectionData = BuildConnectionPayload();
        Transport.SetConnectionData("127.0.0.1", Port, "0.0.0.0");
        if (!Network.StartHost()) return;
        if (lobbyPrefab == null)
        {
            Debug.LogError("[LAN] Отсутствует Resources/Networking/LobbyManager");
            sessionEnding = true;
            Network.Shutdown();
            sessionEnding = false;
            return;
        }
        GameObject lobby = Instantiate(lobbyPrefab);
        DontDestroyOnLoad(lobby);
        lobby.GetComponent<NetworkObject>().Spawn(true);
        Network.SceneManager.LoadScene("Lobby", LoadSceneMode.Single);
    }

    public void Join(string address)
    {
        if (Network.IsListening || string.IsNullOrWhiteSpace(address) || !ValidateNetworkPrefabs()) return;
        sessionEnding = false;
        returningToMenu = false;
        LastDisconnectReason = "";
        Network.NetworkConfig.ConnectionData = BuildConnectionPayload();
        Transport.SetConnectionData(address.Trim(), Port);
        Network.StartClient();
    }

    public void ShutdownSession()
    {
        if (returningToMenu)
            return;
        sessionEnding = true;
        returningToMenu = true;
        Time.timeScale = 1f;
        RaceManager.Instance?.AbortNetworkRace("Сеанс завершён.");
        NetworkDisconnectUI.Hide();
        NetworkMenuUI.Instance?.Close();
        if (Network != null && Network.IsListening)
            Network.Shutdown();
        LoadMainMenu();
    }

    private void ReturnToMainMenu()
    {
        if (returningToMenu)
            return;
        returningToMenu = true;
        Time.timeScale = 1f;
        if (Network != null && Network.IsListening)
            Network.Shutdown();
        NetworkDisconnectUI.Hide();
        LoadMainMenu();
    }

    private static void LoadMainMenu()
    {
        GameManager.Instance?.ResetRaceTransientState();
        if (SceneManager.GetActiveScene().name != "MainMenu")
            SceneManager.LoadScene("MainMenu", LoadSceneMode.Single);
    }

    public bool IsHost => Network != null && Network.IsHost;
    public bool IsClient => Network != null && Network.IsClient;
    public int PlayerCount => Network != null ? Network.ConnectedClientsIds.Count : 0;
    public string LocalAddress => Network != null && Network.IsHost ? GetAdvertisedAddress() : "—";

    private static string GetAdvertisedAddress()
    {
        try
        {
            foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up)
                    continue;
                foreach (UnicastIPAddressInformation address in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (address.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address.Address))
                        continue;
                    return address.Address.ToString();
                }
            }
        }
        catch (System.Exception)
        {
        }
        return "127.0.0.1";
    }

    private void EnsureNetworkPrefab(GameObject prefab)
    {
        if (prefab == null || Network.NetworkConfig.Prefabs.Contains(prefab))
            return;
        if (!Network.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = prefab }))
            Debug.LogError($"[LAN] Не удалось зарегистрировать сетевой префаб {prefab.name}");
    }

    private bool ValidateNetworkPrefabs()
    {
        if (Network.NetworkConfig.PlayerPrefab == null || lobbyPrefab == null)
        {
            Debug.LogError("[LAN] Не задан сетевой префаб игрока или лобби");
            return false;
        }
        uint playerHash = new NetworkPrefab { Prefab = Network.NetworkConfig.PlayerPrefab }.SourcePrefabGlobalObjectIdHash;
        uint lobbyHash = new NetworkPrefab { Prefab = lobbyPrefab }.SourcePrefabGlobalObjectIdHash;
        if (playerHash == 0u || lobbyHash == 0u)
        {
            Debug.LogError("[LAN] Сетевой префаб не является корректным asset-префабом. Пересоздайте network_russo_balt и LobbyManager в Unity.");
            return false;
        }
        if (playerHash == lobbyHash)
        {
            Debug.LogError($"[LAN] GlobalObjectIdHash {playerHash} совпадает у network_russo_balt и LobbyManager. Пересоздайте сетевые префабы в Unity.");
            return false;
        }
        Dictionary<uint, string> hashes = new Dictionary<uint, string>();
        foreach (NetworkPrefab entry in Network.NetworkConfig.Prefabs.Prefabs)
        {
            if (entry.Override != NetworkPrefabOverride.None || entry.Prefab == null)
                continue;
            uint hash = entry.SourcePrefabGlobalObjectIdHash;
            if (hashes.TryGetValue(hash, out string previous))
            {
                Debug.LogError($"[LAN] Дубликат GlobalObjectIdHash {hash}: {previous} и {entry.Prefab.name}. Пересоздайте сетевые префабы в Unity.");
                return false;
            }
            hashes.Add(hash, entry.Prefab.name);
        }
        return true;
    }

    private static byte[] BuildConnectionPayload() => Encoding.UTF8.GetBytes("RussoBaltTheRoad/" + BuildVersion);

    private void OnDestroy()
    {
        destroying = true;
        if (Instance == this) Instance = null;
        if (Network == null) return;
        if (callbacksSubscribed)
        {
            Network.ConnectionApprovalCallback -= ApproveConnection;
            Network.OnClientConnectedCallback -= OnClientConnected;
            Network.OnClientDisconnectCallback -= OnClientDisconnect;
            Network.OnClientStopped -= OnClientStopped;
            callbacksSubscribed = false;
        }
        if (Network.IsListening) Network.Shutdown();
        NetworkDisconnectUI.Hide();
    }

    /// <summary>Runtime-generated network failure screen; no scene/prefab wiring required.</summary>
    private static class NetworkDisconnectUI
    {
        private static GameObject root;
        private static Text countdownText;
        private static bool completed;

        public static void Show(string reason, Action returnAction)
        {
            Hide();
            completed = false;
            root = new GameObject("NetworkDisconnectUI");
            DontDestroyOnLoad(root);
            Build(string.IsNullOrWhiteSpace(reason) ? "Сетевое соединение потеряно." : reason.Trim(), returnAction);
        }

        public static void Hide()
        {
            if (root != null) Destroy(root);
            root = null;
            countdownText = null;
        }

        public static void SetCountdown(int seconds)
        {
            if (countdownText != null)
                countdownText.text = $"Возврат в главное меню через {seconds} с…";
        }

        private static void Build(string reason, Action returnAction)
        {
            Canvas canvas = UIUtils.CreateCanvas("NetworkDisconnectCanvas", 100);
            canvas.transform.SetParent(root.transform, false);
            UIUtils.Scrim(canvas.transform, "Shade", new Color(0.006f, 0.016f, 0.012f, 0.97f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform card = UIUtils.Card(canvas.transform, "DisconnectCard", UITheme.Dark,
                new Vector2(0.18f, 0.25f), new Vector2(0.82f, 0.76f), Vector2.zero, Vector2.zero).rectTransform;
            UIUtils.Text(card, "Kicker", "RUSSO-BALT  /  NETWORK SESSION", 17, UITheme.Brass, TextAnchor.MiddleCenter,
                new Vector2(0.06f, 0.82f), new Vector2(0.94f, 0.90f), Vector2.zero, Vector2.zero);
            UIUtils.Text(card, "Title", "СЕТЕВАЯ СЕССИЯ ОСТАНОВЛЕНА", 38, UITheme.Cream, TextAnchor.MiddleCenter,
                new Vector2(0.06f, 0.66f), new Vector2(0.94f, 0.80f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
            UIUtils.Text(card, "Reason", reason, 23, UITheme.Muted, TextAnchor.UpperCenter,
                new Vector2(0.10f, 0.36f), new Vector2(0.90f, 0.63f), Vector2.zero, Vector2.zero);
            countdownText = UIUtils.Text(card, "Countdown", "Возврат в главное меню через 4 с…", 19, UITheme.Brass, TextAnchor.MiddleCenter,
                new Vector2(0.06f, 0.24f), new Vector2(0.94f, 0.32f), Vector2.zero, Vector2.zero);
            UIUtils.Button(card, "Menu", "В главное меню", new Vector2(0.30f, 0.07f), new Vector2(0.70f, 0.18f),
                Vector2.zero, Vector2.zero, () => Leave(returnAction), 25);
        }

        private static void Leave(Action returnAction)
        {
            if (completed) return;
            completed = true;
            Hide();
            returnAction?.Invoke();
        }
    }
}
