using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class NetworkMenuUI : MonoBehaviour
{
    public static NetworkMenuUI Instance { get; private set; }
    private Canvas canvas;
    private RectTransform entryPanel;
    private RectTransform lobbyPanel;
    private InputField addressField;
    private InputField nameField;
    private InputField lobbyNameField;
    private Text statusText;
    private Text rosterText;
    private Text lobbyStatus;
    private Text addressText;
    private Text entrySelectionText;
    private Text lobbySelectionText;
    private Text settingsHint;
    private Text connectionText;
    private Button readyButton;
    private Button startButton;
    private Button hostButton;
    private Button joinButton;
    private Button trackButton;
    private Button lapsButton;
    private Button weatherButton;
    private List<TrackData> hostTracks = new List<TrackData>();
    private bool ready;
    private float refreshTimer;
    private bool connecting;
    private float connectStarted;

    public static void Show(Canvas parent)
    {
        if (Instance != null)
        {
            Destroy(Instance.gameObject);
            Instance = null;
        }
        GameObject go = new GameObject("NetworkMenuUI", typeof(NetworkMenuUI));
        DontDestroyOnLoad(go);
        Instance = go.GetComponent<NetworkMenuUI>();
        Instance.canvas = UIUtils.CreateCanvas("NetworkCanvas", 60);
        Instance.canvas.transform.SetParent(go.transform, false);
        Instance.Build();
    }

    private void Build()
    {
        UIUtils.Scrim(canvas.transform, "NetworkShade", new Color(0.006f, 0.016f, 0.012f, 0.94f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        connectionText = UIUtils.Text(canvas.transform, "Connection", "ПОДКЛЮЧЕНИЕ К ЛОББИ…", 28, UITheme.Brass, TextAnchor.MiddleCenter, new Vector2(0.30f, 0.45f), new Vector2(0.70f, 0.55f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        connectionText.gameObject.SetActive(false);
        entryPanel = UIUtils.Card(canvas.transform, "NetworkEntry", UITheme.Dark, new Vector2(0.18f, 0.10f), new Vector2(0.82f, 0.90f), Vector2.zero, Vector2.zero).rectTransform;
        UIUtils.Panel(entryPanel, "TopRule", UITheme.Brass, new Vector2(0.06f, 0.93f), new Vector2(0.94f, 0.935f), Vector2.zero, Vector2.zero, false);
        UIUtils.Text(entryPanel, "Title", "Сетевая игра", 48, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.07f, 0.84f), new Vector2(0.93f, 0.92f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        UIUtils.Text(entryPanel, "Subtitle", "LAN  ·  RadminVPN  ·  прямой IP  ·  UDP 7777", 20, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.07f, 0.79f), new Vector2(0.93f, 0.84f), Vector2.zero, Vector2.zero);
        entrySelectionText = UIUtils.Text(entryPanel, "Selection", "", 18, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.07f, 0.735f), new Vector2(0.93f, 0.785f), Vector2.zero, Vector2.zero);
        RefreshSelectionLabel();
        UIUtils.Text(entryPanel, "NameLabel", "ИМЯ ГОНЩИКА", 16, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.07f, 0.675f), new Vector2(0.45f, 0.715f), Vector2.zero, Vector2.zero);
        nameField = CreateInput(entryPanel, "Name", GameManager.Instance.Profile.playerName, new Vector2(0.07f, 0.615f), new Vector2(0.45f, 0.67f), SetLocalName);
        UIUtils.Text(entryPanel, "AddressLabel", "IP ИЛИ ИМЯ ХОСТА", 16, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.52f, 0.675f), new Vector2(0.93f, 0.715f), Vector2.zero, Vector2.zero);
        addressField = CreateInput(entryPanel, "Address", PlayerPrefs.GetString("russo_balt_lan_address", "127.0.0.1"), new Vector2(0.52f, 0.615f), new Vector2(0.93f, 0.67f), value => PlayerPrefs.SetString("russo_balt_lan_address", value.Trim()));
        hostButton = UIUtils.Button(entryPanel, "Host", "Создать игру", new Vector2(0.07f, 0.47f), new Vector2(0.45f, 0.56f), Vector2.zero, Vector2.zero, Host, 26);
        joinButton = UIUtils.Button(entryPanel, "Join", "Подключиться", new Vector2(0.52f, 0.47f), new Vector2(0.93f, 0.56f), Vector2.zero, Vector2.zero, Join, 26);
        statusText = UIUtils.Text(entryPanel, "Status", "Хост: создайте игру и сообщите игрокам свой RadminVPN IP.\nКлиент: введите адрес хоста. Все пилоты отмечаются готовыми до старта.", 19, UITheme.Muted, TextAnchor.UpperLeft, new Vector2(0.08f, 0.25f), new Vector2(0.92f, 0.42f), Vector2.zero, Vector2.zero);
        UIUtils.Text(entryPanel, "Hint", "Максимум 6 пилотов  ·  Порт 7777  ·  Имя сохраняется в профиле", 16, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.08f, 0.17f), new Vector2(0.92f, 0.22f), Vector2.zero, Vector2.zero);
        UIUtils.Button(entryPanel, "Back", "Назад", new Vector2(0.35f, 0.045f), new Vector2(0.65f, 0.13f), Vector2.zero, Vector2.zero, Leave, 23);
    }

    private InputField CreateInput(Transform parent, string name, string value, Vector2 min, Vector2 max, Action<string> changed)
    {
        InputField field = UIUtils.InputField(parent, name, value, Vector2.zero, changed);
        RectTransform rect = field.GetComponent<RectTransform>();
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return field;
    }

    private void RefreshSelectionLabel()
    {
        LobbyManager lobby = LobbyManager.Instance;
        string trackId = lobby != null ? lobby.TrackId.Value.ToString() : GameManager.Instance.SelectedTrackId;
        RaceType raceType = lobby != null ? (RaceType)lobby.RaceType.Value : GameManager.Instance.SelectedRaceType;
        int laps = lobby != null && lobby.RaceLaps.Value > 0 ? lobby.RaceLaps.Value : GameManager.Instance.GetRaceLaps();
        WeatherPreset weather = lobby != null ? (WeatherPreset)lobby.WeatherPreset.Value : GameManager.Instance.Settings.weather;
        TrackData track = GameManager.LoadTrack(trackId);
        string value = $"ЗАЕЗД  {RaceTypeInfo.DisplayName(raceType).ToUpperInvariant()}   ·   {(track != null ? track.displayName : "Маршрут не выбран")}   ·   {LapsLabel(laps)}   ·   {WeatherName(weather)}";
        if (entrySelectionText != null) entrySelectionText.text = value;
        if (lobbySelectionText != null) lobbySelectionText.text = value;
    }

    private static string LapsLabel(int laps)
    {
        int value = Mathf.Max(1, laps);
        if (value % 10 == 1 && value % 100 != 11) return $"{value} круг";
        if (value % 10 >= 2 && value % 10 <= 4 && (value % 100 < 12 || value % 100 > 14)) return $"{value} круга";
        return $"{value} кругов";
    }

    private static string WeatherName(WeatherPreset weather) => weather switch
    {
        WeatherPreset.Clear => "Ясно",
        WeatherPreset.Cloudy => "Облачно",
        WeatherPreset.Rain => "Дождь",
        WeatherPreset.Snow => "Снег",
        WeatherPreset.Fog => "Туман",
        _ => "Авто"
    };

    private void BeginConnection()
    {
        connecting = true;
        connectStarted = Time.unscaledTime;
        connectionText.text = "ПОДКЛЮЧЕНИЕ К ЛОББИ…";
        connectionText.gameObject.SetActive(true);
        entryPanel.gameObject.SetActive(false);
        hostButton.interactable = false;
        joinButton.interactable = false;
        refreshTimer = 0f;
    }

    private void FailConnection(string message)
    {
        connecting = false;
        connectionText.gameObject.SetActive(false);
        if (lobbyPanel != null)
        {
            Destroy(lobbyPanel.gameObject);
            lobbyPanel = null;
        }
        if (entryPanel != null) entryPanel.gameObject.SetActive(true);
        if (hostButton != null) hostButton.interactable = true;
        if (joinButton != null) joinButton.interactable = true;
        SetEntryStatus(message, true);
    }

    private void SetEntryStatus(string message, bool error)
    {
        if (statusText == null) return;
        statusText.text = message;
        statusText.color = error ? UITheme.Danger : UITheme.Muted;
    }

    private void SetLocalName(string value)
    {
        string clean = TrimName(value);
        if (string.IsNullOrWhiteSpace(clean)) clean = "Гонщик";
        GameManager.Instance.Profile.playerName = clean;
        GameManager.Instance.Save();
        if (nameField != null && nameField.text != clean) nameField.text = clean;
        if (lobbyNameField != null && lobbyNameField.text != clean) lobbyNameField.text = clean;
        if (LobbyManager.Instance != null)
            LobbyManager.Instance.SetNameServerRpc(new FixedString32Bytes(clean));
    }

    private static string TrimName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Гонщик";
        string clean = value.Replace("\n", " ").Replace("\r", " ").Trim();
        while (clean.Length > 1 && Encoding.UTF8.GetByteCount(clean) > 31)
            clean = clean.Substring(0, clean.Length - 1);
        return clean;
    }

    private void EnsureSession()
    {
        if (LanSessionController.Instance == null)
            new GameObject("LanSessionController").AddComponent<LanSessionController>();
    }

    private void Host()
    {
        if (!GameManager.Instance.CanStartRace())
        {
            SetEntryStatus("Сначала откройте маршрут и выберите автомобиль.", true);
            return;
        }
        SetLocalName(nameField.text);
        EnsureSession();
        BeginConnection();
        LanSessionController.Instance.Host("127.0.0.1");
        if (!LanSessionController.Instance.Network.IsListening)
            FailConnection("Не удалось открыть LAN-соединение.");
    }

    private void Join()
    {
        string address = addressField.text.Trim();
        UriHostNameType addressType = Uri.CheckHostName(address);
        if (addressType == UriHostNameType.Unknown || address.Contains(" "))
        {
            SetEntryStatus("Введите корректный IPv4, IPv6 или адрес RadminVPN.", true);
            addressField.Select();
            return;
        }
        SetLocalName(nameField.text);
        PlayerPrefs.SetString("russo_balt_lan_address", address);
        PlayerPrefs.Save();
        EnsureSession();
        BeginConnection();
        LanSessionController.Instance.Join(address);
        if (!LanSessionController.Instance.Network.IsListening)
            FailConnection("Клиент не запустился. Проверьте адрес и порт 7777.");
    }

    private void Update()
    {
        LanSessionController session = LanSessionController.Instance;
        if (session == null || session.IsSessionEnding) return;
        if (connecting)
        {
            if (LobbyManager.Instance != null && SceneManager.GetActiveScene().name == "Lobby")
            {
                connecting = false;
                connectionText.gameObject.SetActive(false);
                entryPanel.gameObject.SetActive(false);
                if (lobbyPanel == null) BuildLobby();
            }
            else if (!session.Network.IsListening)
            {
                string reason = string.IsNullOrWhiteSpace(session.LastDisconnectReason) ? "Соединение закрыто. Проверьте адрес хоста и повторите." : session.LastDisconnectReason;
                FailConnection(reason);
            }
            else if (Time.unscaledTime - connectStarted > 12f)
            {
                session.Network.Shutdown();
                FailConnection("Хост не ответил за 12 секунд. Проверьте RadminVPN, IP и порт 7777.");
            }
        }
        if (!session.Network.IsListening) return;
        if (SceneManager.GetActiveScene().name.StartsWith("Race_", StringComparison.Ordinal))
        {
            HideForRace();
            return;
        }
        if (SceneManager.GetActiveScene().name != "Lobby") return;
        if (lobbyPanel == null) BuildLobby();
        refreshTimer += Time.unscaledTime;
        if (refreshTimer < 0.35f) return;
        refreshTimer = 0f;
        RefreshLobby();
    }

    private void BuildLobby()
    {
        lobbyPanel = UIUtils.Card(canvas.transform, "LobbyPanel", UITheme.Dark, new Vector2(0.12f, 0.07f), new Vector2(0.88f, 0.93f), Vector2.zero, Vector2.zero).rectTransform;
        UIUtils.Text(lobbyPanel, "Title", "LAN · Лобби", 46, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.86f), new Vector2(0.95f, 0.94f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        addressText = UIUtils.Text(lobbyPanel, "Address", "", 18, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.80f), new Vector2(0.95f, 0.85f), Vector2.zero, Vector2.zero);
        lobbySelectionText = UIUtils.Text(lobbyPanel, "Selection", "", 18, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.745f), new Vector2(0.95f, 0.795f), Vector2.zero, Vector2.zero);
        RefreshSelectionLabel();
        bool isHost = LanSessionController.Instance != null && LanSessionController.Instance.IsHost;
        if (isHost)
        {
            // LAN hosts may choose every installed track; single-player unlock rules stay in RaceSelectionUI.
            hostTracks = GameManager.GetTracks();
            trackButton = UIUtils.Button(lobbyPanel, "Track", "Трасса", new Vector2(0.06f, 0.645f), new Vector2(0.42f, 0.715f), Vector2.zero, Vector2.zero, () => CycleTrack(1), 19);
            lapsButton = UIUtils.Button(lobbyPanel, "Laps", "Круги", new Vector2(0.45f, 0.645f), new Vector2(0.64f, 0.715f), Vector2.zero, Vector2.zero, CycleLaps, 19);
            weatherButton = UIUtils.Button(lobbyPanel, "Weather", "Погода", new Vector2(0.67f, 0.645f), new Vector2(0.94f, 0.715f), Vector2.zero, Vector2.zero, CycleWeather, 19);
            settingsHint = UIUtils.Text(lobbyPanel, "SettingsHint", "Настройки хоста · изменение сбрасывает готовность", 14, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.06f, 0.605f), new Vector2(0.94f, 0.635f), Vector2.zero, Vector2.zero);
        }
        else
        {
            settingsHint = UIUtils.Text(lobbyPanel, "SettingsHint", "Трассу, круги и погоду задаёт хост", 15, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.06f, 0.675f), new Vector2(0.94f, 0.72f), Vector2.zero, Vector2.zero);
        }
        rosterText = UIUtils.Text(lobbyPanel, "Roster", "Ожидание списка пилотов…", 24, UITheme.Cream, TextAnchor.UpperLeft, new Vector2(0.06f, 0.25f), new Vector2(0.94f, isHost ? 0.59f : 0.66f), Vector2.zero, Vector2.zero);
        UIUtils.Text(lobbyPanel, "NameLabel", "ИМЯ В ЛОББИ", 14, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.06f, 0.205f), new Vector2(0.35f, 0.24f), Vector2.zero, Vector2.zero);
        lobbyNameField = CreateInput(lobbyPanel, "Name", GameManager.Instance.Profile.playerName, new Vector2(0.06f, 0.15f), new Vector2(0.35f, 0.20f), SetLocalName);
        lobbyStatus = UIUtils.Text(lobbyPanel, "Status", "", 16, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.38f, 0.15f), new Vector2(0.62f, 0.20f), Vector2.zero, Vector2.zero);
        readyButton = UIUtils.Button(lobbyPanel, "Ready", "Отметить готовым", new Vector2(0.06f, 0.035f), new Vector2(0.28f, 0.115f), Vector2.zero, Vector2.zero, ToggleReady, 22);
        startButton = UIUtils.Button(lobbyPanel, "Start", "Начать гонку", new Vector2(0.31f, 0.035f), new Vector2(0.61f, 0.115f), Vector2.zero, Vector2.zero, StartRace, 22);
        UIUtils.Button(lobbyPanel, "Leave", "Выйти", new Vector2(0.65f, 0.035f), new Vector2(0.94f, 0.115f), Vector2.zero, Vector2.zero, Leave, 22);
        RefreshLobby();
    }

    private void CycleTrack(int direction)
    {
        if (!CanEditSettings() || hostTracks.Count == 0) return;
        string current = LobbyManager.Instance.TrackId.Value.ToString();
        int index = hostTracks.FindIndex(track => track.id == current);
        if (index < 0) index = 0;
        else index = (index + direction + hostTracks.Count) % hostTracks.Count;
        int laps = LobbyManager.Instance.RaceLaps.Value;
        if (LobbyManager.Instance.RaceType.Value != (int)RaceType.Circuit) laps = 1;
        SubmitHostSettings(hostTracks[index].id, LobbyManager.Instance.RaceType.Value, laps, LobbyManager.Instance.WeatherPreset.Value);
    }

    private void CycleLaps()
    {
        if (!CanEditSettings()) return;
        int current = LobbyManager.Instance.RaceLaps.Value;
        int laps = LobbyManager.Instance.RaceType.Value == (int)RaceType.Circuit ? current % 10 + 1 : 1;
        SubmitHostSettings(LobbyManager.Instance.TrackId.Value.ToString(), LobbyManager.Instance.RaceType.Value,
            laps, LobbyManager.Instance.WeatherPreset.Value);
    }

    private void CycleWeather()
    {
        if (!CanEditSettings()) return;
        WeatherPreset[] values = (WeatherPreset[])Enum.GetValues(typeof(WeatherPreset));
        int current = Array.IndexOf(values, (WeatherPreset)LobbyManager.Instance.WeatherPreset.Value);
        WeatherPreset next = values[(current + 1 + values.Length) % values.Length];
        SubmitHostSettings(LobbyManager.Instance.TrackId.Value.ToString(), LobbyManager.Instance.RaceType.Value,
            LobbyManager.Instance.RaceLaps.Value, (int)next);
    }

    private bool CanEditSettings()
    {
        return LobbyManager.Instance != null && !LobbyManager.Instance.RaceStarted.Value
            && LanSessionController.Instance != null && LanSessionController.Instance.IsHost
            && !LanSessionController.Instance.IsSessionEnding;
    }

    private void SubmitHostSettings(string trackId, int raceType, int laps, int weather)
    {
        if (!CanEditSettings()) return;
        LobbyManager.Instance.ConfigureRaceServerRpc(new FixedString32Bytes(trackId), raceType, laps, weather);
    }

    private void RefreshLobby()
    {
        LanSessionController session = LanSessionController.Instance;
        if (session == null || lobbyPanel == null) return;
        addressText.text = session.IsHost ? $"ХОСТ  {session.LocalAddress}:{session.Port}   ·   сообщите игрокам RadminVPN IP" : $"ПОДКЛЮЧЕНИЕ  {addressField.text.Trim()}:{session.Port}";
        RefreshSelectionLabel();
        LobbyManager lobby = LobbyManager.Instance;
        if (lobby == null)
        {
            rosterText.text = "Синхронизация лобби…";
            lobbyStatus.text = "Ожидание данных сервера";
            lobbyStatus.color = UITheme.Muted;
            return;
        }
        string text = "";
        int readyCount = 0;
        bool localReady = false;
        foreach (LobbyEntry entry in lobby.Entries)
        {
            if (entry.Ready) readyCount++;
            if (entry.ClientId == session.Network.LocalClientId) localReady = entry.Ready;
            text += $"{(entry.Ready ? "◆" : "◇")}  {entry.Name}  ·  {(entry.ClientId == 0 ? "хост" : "пилот")}\n";
        }
        ready = localReady;
        rosterText.text = string.IsNullOrEmpty(text) ? "Пилоты ещё не подключились…" : text.TrimEnd();
        bool allReady = lobby.Entries.Count > 0 && readyCount == lobby.Entries.Count;
        startButton.gameObject.SetActive(session.IsHost);
        startButton.interactable = allReady && !lobby.RaceStarted.Value;
        SetButtonLabel(startButton, allReady ? "Начать гонку" : $"Ждём готовности {readyCount}/{lobby.Entries.Count}");
        SetButtonLabel(readyButton, ready ? "Готов" : "Отметить готовым");
        readyButton.interactable = !lobby.RaceStarted.Value;
        if (trackButton != null)
        {
            TrackData track = GameManager.LoadTrack(lobby.TrackId.Value.ToString());
            SetButtonLabel(trackButton, track != null ? track.displayName : "Трасса");
            trackButton.interactable = !lobby.RaceStarted.Value;
        }
        if (lapsButton != null)
        {
            SetButtonLabel(lapsButton, LapsLabel(lobby.RaceLaps.Value));
            lapsButton.interactable = !lobby.RaceStarted.Value && lobby.RaceType.Value == (int)RaceType.Circuit;
        }
        if (weatherButton != null)
        {
            SetButtonLabel(weatherButton, WeatherName((WeatherPreset)lobby.WeatherPreset.Value));
            weatherButton.interactable = !lobby.RaceStarted.Value;
        }
        string status = session.IsHost ? (allReady ? "Все пилоты готовы" : "Старт доступен после готовности всех") : (ready ? "Ожидание хоста" : "Отметьтесь готовыми");
        string notice = lobby.LobbyNotice.Value.ToString();
        lobbyStatus.text = string.IsNullOrWhiteSpace(notice) ? status : notice + "\n" + status;
        lobbyStatus.color = allReady ? UITheme.Success : UITheme.Muted;
    }

    private static void SetButtonLabel(Button button, string value)
    {
        if (button == null) return;
        Transform label = button.transform.Find("Label");
        Text text = label != null ? label.GetComponent<Text>() : null;
        if (text != null) text.text = value;
    }

    private void ToggleReady()
    {
        if (LobbyManager.Instance == null || LobbyManager.Instance.RaceStarted.Value
            || LanSessionController.Instance == null || LanSessionController.Instance.IsSessionEnding) return;
        Debug.Log($"[LobbyUI] ToggleReady previous={ready} client={LanSessionController.Instance.Network.LocalClientId}", this);
        ready = !ready;
        LobbyManager.Instance.ToggleReadyServerRpc(ready);
        RefreshLobby();
    }

    private void StartRace()
    {
        if (!CanEditSettings() || !LanSessionController.Instance.IsHost) return;
        bool allReady = LobbyManager.Instance.Entries.Count > 0;
        foreach (LobbyEntry entry in LobbyManager.Instance.Entries)
            if (!entry.Ready) allReady = false;
        if (!allReady)
        {
            lobbyStatus.text = "Все пилоты должны отметиться готовыми";
            lobbyStatus.color = UITheme.Danger;
            return;
        }
        lobbyStatus.text = "Синхронизация старта…";
        lobbyStatus.color = UITheme.Brass;
        LobbyManager.Instance.StartRaceServerRpc();
    }

    private void Leave()
    {
        LanSessionController session = LanSessionController.Instance;
        if (session != null && session.Network != null && session.Network.IsListening)
            session.ShutdownSession();
        else
            Close();
    }

    public void HideForRace()
    {
        if (Instance == this) Instance = null;
        Destroy(gameObject);
    }

    public void Close()
    {
        if (Instance == this) Instance = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
