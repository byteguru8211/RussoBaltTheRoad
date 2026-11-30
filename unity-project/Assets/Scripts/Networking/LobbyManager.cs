using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct LobbyEntry : INetworkSerializable, IEquatable<LobbyEntry>
{
    public ulong ClientId;
    public FixedString32Bytes Name;
    public bool Ready;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ClientId);
        serializer.SerializeValue(ref Name);
        serializer.SerializeValue(ref Ready);
    }

    public bool Equals(LobbyEntry other) => ClientId == other.ClientId && Name.Equals(other.Name) && Ready == other.Ready;
    public override bool Equals(object obj) => obj is LobbyEntry other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(ClientId, Name.GetHashCode(), Ready);
}

public class LobbyManager : NetworkBehaviour
{
    public static LobbyManager Instance { get; private set; }
    public NetworkList<LobbyEntry> Entries { get; } = new NetworkList<LobbyEntry>();
    public NetworkVariable<bool> RaceStarted = new NetworkVariable<bool>(false);
    public NetworkVariable<int> RaceSessionNonce = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<double> RaceStartServerTime = new NetworkVariable<double>(0d);
    public NetworkVariable<FixedString32Bytes> TrackId = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes("winter_departure"), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int> RaceType = new NetworkVariable<int>((int)global::RaceType.Circuit, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int> RaceLaps = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int> WeatherPreset = new NetworkVariable<int>((int)global::WeatherPreset.Auto, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<FixedString128Bytes> LobbyNotice = new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly HashSet<ulong> raceReadyClients = new HashSet<ulong>();
    private bool settingsSubscribed;

    private void SubscribeToSettings()
    {
        if (settingsSubscribed) return;
        TrackId.OnValueChanged += OnTrackChanged;
        RaceType.OnValueChanged += OnRaceTypeChanged;
        RaceLaps.OnValueChanged += OnRaceLapsChanged;
        WeatherPreset.OnValueChanged += OnWeatherChanged;
        settingsSubscribed = true;
    }

    private void UnsubscribeFromSettings()
    {
        if (!settingsSubscribed) return;
        TrackId.OnValueChanged -= OnTrackChanged;
        RaceType.OnValueChanged -= OnRaceTypeChanged;
        RaceLaps.OnValueChanged -= OnRaceLapsChanged;
        WeatherPreset.OnValueChanged -= OnWeatherChanged;
        settingsSubscribed = false;
    }

    private void OnTrackChanged(FixedString32Bytes previous, FixedString32Bytes current) => LogSettings();
    private void OnRaceTypeChanged(int previous, int current) => LogSettings();
    private void OnRaceLapsChanged(int previous, int current) => LogSettings();
    private void OnWeatherChanged(int previous, int current) => LogSettings();

    private void LogSettings()
    {
        Debug.Log($"[Lobby] Settings track={TrackId.Value} raceType={RaceType.Value} laps={RaceLaps.Value} weather={WeatherPreset.Value} role={(IsServer ? "server" : "client")}");
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        DontDestroyOnLoad(gameObject);
        Instance = this;
        SubscribeToSettings();
        LogSettings();
        if (IsServer)
        {
            InitializeFromHostSettings();
            RefreshRoster();
        }
        else if (GameManager.Instance != null)
            SetNameServerRpc(new FixedString32Bytes(SanitizeName(GameManager.Instance.Profile.playerName)));
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
        UnsubscribeFromSettings();
        raceReadyClients.Clear();
        base.OnNetworkDespawn();
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        UnsubscribeFromSettings();
        raceReadyClients.Clear();
        base.OnDestroy();
    }

    private void InitializeFromHostSettings()
    {
        if (!IsServer || GameManager.Instance == null)
            return;
        string trackId = GameManager.Instance.SelectedTrackId;
        TrackData track = GameManager.LoadTrack(trackId);
        if (track == null)
        {
            track = GameManager.LoadTrack("winter_departure");
            trackId = track != null ? track.id : "winter_departure";
        }
        global::RaceType raceType = Enum.IsDefined(typeof(global::RaceType), GameManager.Instance.SelectedRaceType)
            ? GameManager.Instance.SelectedRaceType
            : global::RaceType.Circuit;
        int laps = raceType == global::RaceType.Circuit
            ? Mathf.Clamp(GameManager.Instance.GetRaceLaps(), 1, 10)
            : 1;
        global::WeatherPreset weather = Enum.IsDefined(typeof(global::WeatherPreset), GameManager.Instance.Settings.weather)
            ? GameManager.Instance.Settings.weather
            : global::WeatherPreset.Auto;
        if (!TryValidateRaceSettings(trackId, raceType, laps, weather, out TrackData validTrack, out _))
        {
            raceType = global::RaceType.Circuit;
            laps = Mathf.Max(1, validTrack != null ? validTrack.laps : 1);
            weather = global::WeatherPreset.Auto;
            if (!TryValidateRaceSettings(trackId, raceType, laps, weather, out _, out _))
            {
                trackId = "winter_departure";
                laps = 1;
            }
        }
        ApplyServerSettings(trackId, raceType, laps, weather, false);
    }

    public static bool TryValidateRaceSettings(string trackId, global::RaceType raceType, int laps,
        global::WeatherPreset weather, out TrackData track, out string error)
    {
        track = null;
        if (string.IsNullOrWhiteSpace(trackId) || (track = GameManager.LoadTrack(trackId)) == null || track.id != trackId)
        {
            error = "Выбранная трасса не существует.";
            return false;
        }
        string sceneName = TrackData.SceneNameForTrack(track);
        if (string.IsNullOrWhiteSpace(sceneName) || !IsSceneAvailable(sceneName))
        {
            error = $"Сцена трассы недоступна: {sceneName}";
            return false;
        }
        if (!Enum.IsDefined(typeof(global::RaceType), raceType))
        {
            error = "Некорректный тип заезда.";
            return false;
        }
        if (!Enum.IsDefined(typeof(global::WeatherPreset), weather))
        {
            error = "Некорректная погода.";
            return false;
        }
        bool validLaps = raceType == global::RaceType.Circuit ? laps >= 1 && laps <= 10 : laps == 1;
        if (!validLaps)
        {
            error = raceType == global::RaceType.Circuit ? "Количество кругов: от 1 до 10." : "Для этого заезда доступен один круг.";
            return false;
        }
        error = "";
        return true;
    }

    private static bool IsSceneAvailable(string sceneName)
    {
        int sceneCount = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < sceneCount; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == sceneName)
                return true;
        }
        return false;
    }

    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Reliable)]
    public void NotifySessionEndedClientRpc(FixedString128Bytes reason, RpcParams rpcParams = default)
    {
        if (NetworkManager.Singleton == null || rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId)
            return;
        LanSessionController.Instance?.ReceiveSessionEnded(reason.ToString());
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
    public void ConfigureRaceServerRpc(FixedString32Bytes trackId, int raceType, int laps, int weather, RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || rpcParams.Receive.SenderClientId != 0
            || !NetworkManager.Singleton.ConnectedClientsIds.Contains(0UL) || RaceStarted.Value)
            return;
        string id = trackId.ToString();
        if (!Enum.IsDefined(typeof(global::RaceType), raceType) || !Enum.IsDefined(typeof(global::WeatherPreset), weather))
            return;
        if (!TryValidateRaceSettings(id, (global::RaceType)raceType, laps, (global::WeatherPreset)weather, out _, out string error))
        {
            Debug.LogWarning($"[Lobby] Настройки хоста отклонены: {error}", this);
            return;
        }
        ApplyServerSettings(id, (global::RaceType)raceType, laps, (global::WeatherPreset)weather, true);
    }

    private void ApplyServerSettings(string trackId, global::RaceType raceType, int laps,
        global::WeatherPreset weather, bool resetReady)
    {
        if (!IsServer)
            return;
        bool changed = TrackId.Value.ToString() != trackId || RaceType.Value != (int)raceType
            || RaceLaps.Value != laps || WeatherPreset.Value != (int)weather;
        if (!changed && !resetReady)
            return;
        RaceStarted.Value = false;
        RaceStartServerTime.Value = 0d;
        raceReadyClients.Clear();
        TrackId.Value = new FixedString32Bytes(trackId);
        RaceType.Value = (int)raceType;
        RaceLaps.Value = laps;
        WeatherPreset.Value = (int)weather;
        Debug.Log($"[Lobby] Settings track={trackId} raceType={(int)raceType} laps={laps} weather={(int)weather} role=server");
        if (resetReady)
        {
            ResetAllReady();
            LobbyNotice.Value = new FixedString128Bytes("Настройки изменены. Все пилоты должны отметиться готовыми.");
        }
    }

    private void ResetAllReady()
    {
        for (int i = 0; i < Entries.Count; i++)
        {
            LobbyEntry entry = Entries[i];
            if (!entry.Ready) continue;
            entry.Ready = false;
            Entries[i] = entry;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SetNameServerRpc(FixedString32Bytes name, RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || !NetworkManager.Singleton.ConnectedClientsIds.Contains(rpcParams.Receive.SenderClientId))
            return;
        int index = EnsureEntry(rpcParams.Receive.SenderClientId);
        LobbyEntry entry = Entries[index];
        entry.Name = new FixedString32Bytes(SanitizeName(name.ToString()));
        Entries[index] = entry;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ToggleReadyServerRpc(bool ready, RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || RaceStarted.Value
            || !NetworkManager.Singleton.ConnectedClientsIds.Contains(rpcParams.Receive.SenderClientId))
            return;
        Debug.Log($"[Lobby] Ready request client={rpcParams.Receive.SenderClientId} ready={ready}", this);
        int index = EnsureEntry(rpcParams.Receive.SenderClientId);
        LobbyEntry entry = Entries[index];
        entry.Ready = ready;
        Entries[index] = entry;
        bool allReady = Entries.Count > 0;
        foreach (LobbyEntry participant in Entries)
            if (!participant.Ready) allReady = false;
        if (allReady)
            LobbyNotice.Value = default;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void StartRaceServerRpc(RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || rpcParams.Receive.SenderClientId != 0 || RaceStarted.Value || Entries.Count == 0)
            return;
        Debug.Log($"[Lobby] Start request entries={Entries.Count}", this);
        if (Entries.Count != NetworkManager.Singleton.ConnectedClientsIds.Count)
            return;
        foreach (LobbyEntry entry in Entries)
            if (!entry.Ready) return;

        string trackId = TrackId.Value.ToString();
        if (!TryValidateRaceSettings(trackId, (global::RaceType)RaceType.Value, RaceLaps.Value,
            (global::WeatherPreset)WeatherPreset.Value, out TrackData track, out string error))
        {
            Debug.LogWarning($"[Lobby] Старт отклонён: {error}", this);
            return;
        }
        if (GameManager.Instance == null)
            return;
        GameManager.Instance.SelectedTrackId = track.id;
        GameManager.Instance.SelectedRaceType = (global::RaceType)RaceType.Value;
        GameManager.Instance.NetworkRaceLaps = RaceLaps.Value;
        if (VehicleCatalog.Find(GameManager.Instance.SelectedVehicleId) == null)
            return;
        RaceSessionNonce.Value = unchecked(RaceSessionNonce.Value + 1);
        RaceStarted.Value = true;
        // The server assigns this only after every peer has built its track and placed its cars.
        RaceStartServerTime.Value = 0d;
        raceReadyClients.Clear();
        LobbyNotice.Value = new FixedString128Bytes("Синхронизация старта…");
        NetworkManager.Singleton.SceneManager.LoadScene(TrackData.SceneNameForTrack(track), LoadSceneMode.Single);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void MarkRaceReadyServerRpc(int raceSessionNonce, RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || !RaceStarted.Value
            || raceSessionNonce != RaceSessionNonce.Value)
            return;
        ulong clientId = rpcParams.Receive.SenderClientId;
        if (!NetworkManager.Singleton.ConnectedClientsIds.Contains(clientId) || !IsClientCarReady(clientId))
            return;
        raceReadyClients.Add(clientId);
        TryScheduleCountdown();
    }

    public void ServerMarkRaceReady(ulong clientId)
    {
        if (!IsServer || NetworkManager.Singleton == null || !RaceStarted.Value)
            return;
        if (!NetworkManager.Singleton.ConnectedClientsIds.Contains(clientId) || !IsClientCarReady(clientId))
            return;
        raceReadyClients.Add(clientId);
        TryScheduleCountdown();
    }

    private bool IsClientCarReady(ulong clientId)
    {
        foreach (NetworkPlayerCar car in FindObjectsByType<NetworkPlayerCar>())
            if (car != null && car.IsSpawned && car.OwnerClientId == clientId)
                return car.vehicle != null && car.GridSlot.Value >= 0;
        return false;
    }

    public void TryScheduleCountdown()
    {
        if (!IsServer || NetworkManager.Singleton == null || !RaceStarted.Value || RaceStartServerTime.Value > 0d)
            return;
        foreach (ulong clientId in NetworkManager.Singleton.ConnectedClientsIds)
            if (!raceReadyClients.Contains(clientId)) return;
        RaceStartServerTime.Value = NetworkManager.Singleton.ServerTime.Time + 4d;
    }

    public void RefreshRoster()
    {
        if (!IsServer || NetworkManager.Singleton == null)
            return;

        // Remove only departed clients. A roster change invalidates every ready flag so
        // no player can start against a stale participant list.
        bool hadEntries = Entries.Count > 0;
        bool rosterChanged = false;
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            ulong clientId = Entries[i].ClientId;
            bool connected = NetworkManager.Singleton.ConnectedClientsIds.Contains(clientId);
            bool duplicate = false;
            for (int j = 0; j < i; j++)
                if (Entries[j].ClientId == clientId) duplicate = true;
            if (!connected || duplicate)
            {
                Entries.RemoveAt(i);
                rosterChanged = true;
            }
        }

        int rosterIndex = 0;
        foreach (ulong clientId in NetworkManager.Singleton.ConnectedClientsIds)
        {
            int index = FindEntryIndex(clientId);
            if (index < 0)
            {
                string name = clientId == 0 && GameManager.Instance != null
                    ? SanitizeName(GameManager.Instance.Profile.playerName)
                    : $"Гонщик {clientId + 1}";
                Entries.Insert(Mathf.Min(rosterIndex, Entries.Count), new LobbyEntry
                {
                    ClientId = clientId,
                    Name = new FixedString32Bytes(name),
                    Ready = clientId == 0
                });
                rosterChanged = true;
            }
            rosterIndex++;
        }
        if (hadEntries && rosterChanged && !RaceStarted.Value)
        {
            ResetAllReady();
            LobbyNotice.Value = new FixedString128Bytes("Состав лобби изменился. Готовность сброшена.");
        }
        TryScheduleCountdown();
    }

    private int EnsureEntry(ulong clientId)
    {
        int index = FindEntryIndex(clientId);
        if (index >= 0)
            return index;
        string name = clientId == 0 && GameManager.Instance != null
            ? SanitizeName(GameManager.Instance.Profile.playerName)
            : $"Гонщик {clientId + 1}";
        Entries.Add(new LobbyEntry { ClientId = clientId, Name = new FixedString32Bytes(name), Ready = clientId == 0 });
        return Entries.Count - 1;
    }

    private int FindEntryIndex(ulong clientId)
    {
        for (int i = 0; i < Entries.Count; i++)
            if (Entries[i].ClientId == clientId) return i;
        return -1;
    }

    public static string SanitizeName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Гонщик";
        StringBuilder clean = new StringBuilder();
        bool pendingSpace = false;
        foreach (char character in value.Trim())
        {
            if (char.IsControl(character))
                continue;
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = clean.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                clean.Append(' ');
                pendingSpace = false;
            }
            clean.Append(character);
        }
        string name = clean.ToString().Trim();
        if (name.Length == 0)
            return "Гонщик";
        // FixedString32Bytes needs room for its terminating zero; Cyrillic occupies two UTF-8 bytes.
        while (Encoding.UTF8.GetByteCount(name) > 31)
            name = name.Substring(0, name.Length - 1);
        return name;
    }
}
