using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }
    public ProfileData Profile { get; private set; }
    public SettingsData Settings { get; private set; }
    public string SelectedVehicleId { get; set; } = "russo_balt_c24_55";
    public string SelectedTrackId { get; set; } = "winter_departure";
    public RaceType SelectedRaceType { get; set; } = RaceType.Circuit;
    public int SelectedCameraMode { get; set; }
    public int NetworkRaceLaps { get; set; }
    public bool IsRaceActive { get; set; }
    public bool SkipRaceStory { get; set; }

    private const string RaceTypeSelectionKey = "russo_balt_selected_race_type";
    private const string CameraSelectionKey = "russo_balt_selected_camera";
    private const string StockWheelId = "stock";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Profile = SaveSystem.LoadProfile();
        Settings = SaveSystem.LoadSettings();
        SaveSystem.ApplySelection(Settings);
        RestoreSelections();
        ReconcileTrackUnlocks();
        ValidateSelections();
        AudioListener.volume = Settings.masterVolume;
        if (LanSessionController.Instance == null)
            new GameObject("LanSessionController").AddComponent<LanSessionController>();
        Application.targetFrameRate = 60;
        if (!Application.isEditor && !Application.isBatchMode)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            bool qaWindowed = Array.IndexOf(arguments, "-qaWindowed") >= 0;
            Screen.SetResolution(qaWindowed ? 960 : Display.main.systemWidth,
                qaWindowed ? 540 : Display.main.systemHeight,
                qaWindowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
        }
    }

    private void RestoreSelections()
    {
        int raceType = PlayerPrefs.GetInt(RaceTypeSelectionKey, (int)SelectedRaceType);
        SelectedRaceType = Enum.IsDefined(typeof(RaceType), raceType) ? (RaceType)raceType : RaceType.Circuit;
        SelectedCameraMode = Settings.IsValidCameraMode()
            ? (int)Settings.cameraMode
            : Mathf.Clamp(PlayerPrefs.GetInt(CameraSelectionKey, SelectedCameraMode), 0, (int)CameraMode.Rear);
    }

    private void SaveSelections()
    {
        PlayerPrefs.SetInt(RaceTypeSelectionKey, (int)SelectedRaceType);
        PlayerPrefs.SetInt(CameraSelectionKey, SelectedCameraMode);
        PlayerPrefs.Save();
    }

    public void Save()
    {
        ReconcileTrackUnlocks();
        ValidateSelections();
        Settings.cameraMode = Enum.IsDefined(typeof(CameraMode), SelectedCameraMode) ? (CameraMode)SelectedCameraMode : CameraMode.Chase;
        SaveSystem.SaveProfile(Profile);
        SaveSystem.SaveSettings(Settings);
        SaveSelections();
    }

    private void OnApplicationQuit()
    {
        Save();
    }

    public void RecordDistance(float meters)
    {
        Profile.totalDistanceKm += Mathf.Max(0f, meters) / 1000f;
    }

    public static List<TrackData> GetTracks()
    {
        List<TrackData> tracks = Resources.LoadAll<TrackData>("Tracks").ToList();
        tracks.RemoveAll(track => track == null || string.IsNullOrWhiteSpace(track.id));
        tracks.Sort((a, b) =>
        {
            int order = TrackData.ExpeditionOrder(a.id).CompareTo(TrackData.ExpeditionOrder(b.id));
            return order != 0 ? order : string.Compare(a.id, b.id, StringComparison.Ordinal);
        });
        return tracks;
    }

    public static TrackData LoadTrack(string trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return null;
        TrackData track = Resources.Load<TrackData>($"Tracks/{trackId}");
        return track != null && track.id == trackId ? track : null;
    }

    public TrackData GetSelectedTrack() => LoadTrack(SelectedTrackId);

    public bool IsVehicleUnlocked(string vehicleId)
    {
        return !string.IsNullOrWhiteSpace(vehicleId) && Profile != null
            && Profile.unlockedVehicles != null && Profile.unlockedVehicles.Contains(vehicleId);
    }

    public bool HasNitro(string vehicleId)
    {
        return !string.IsNullOrWhiteSpace(vehicleId) && Profile != null
            && Profile.nitroVehicles != null && Profile.nitroVehicles.Contains(vehicleId);
    }

    public bool TryPurchaseNitro(string vehicleId)
    {
        VehicleCatalog.VehicleInfo vehicle = VehicleCatalog.Find(vehicleId);
        if (Profile == null || vehicle == null || !IsVehicleUnlocked(vehicleId)
            || HasNitro(vehicleId) || vehicle.nitroPrice <= 0 || !CanAfford(vehicle.nitroPrice))
            return false;

        float previousCredits = Profile.credits;
        if (Profile.nitroVehicles == null)
            Profile.nitroVehicles = new List<string>();
        Profile.credits -= vehicle.nitroPrice;
        Profile.nitroVehicles.Add(vehicle.id);
        if (!CommitProfile())
        {
            Profile.credits = previousCredits;
            Profile.nitroVehicles.Remove(vehicle.id);
            return false;
        }
        return true;
    }

    public bool TryPurchaseWheel(string wheelId)
    {
        return Profile != null && VehicleCatalog.Find(SelectedVehicleId) != null && IsVehicleUnlocked(SelectedVehicleId)
            && PurchaseWheel(wheelId);
    }

    public bool TryPurchaseWheel(string vehicleId, string wheelId)
    {
        return Profile != null && VehicleCatalog.Find(vehicleId) != null && IsVehicleUnlocked(vehicleId)
            && PurchaseWheel(wheelId);
    }

    private bool PurchaseWheel(string wheelId)
    {
        if (Profile == null || string.IsNullOrWhiteSpace(wheelId))
            return false;
        var wheel = WheelCatalog.Find(wheelId);
        if (wheel == null || (Profile.unlockedWheels != null && Profile.unlockedWheels.Contains(wheelId))
            || wheel.price < 0 || !CanAfford(wheel.price))
            return false;

        float previousCredits = Profile.credits;
        if (Profile.unlockedWheels == null)
            Profile.unlockedWheels = new List<string> { StockWheelId };
        Profile.credits -= wheel.price;
        Profile.unlockedWheels.Add(wheelId);
        if (!CommitProfile())
        {
            Profile.credits = previousCredits;
            Profile.unlockedWheels.Remove(wheelId);
            return false;
        }
        return true;
    }

    public bool TryEquipWheel(string vehicleId, string wheelId)
    {
        if (Profile == null || VehicleCatalog.Find(vehicleId) == null || !IsVehicleUnlocked(vehicleId)
            || string.IsNullOrWhiteSpace(wheelId)
            || (wheelId != StockWheelId && WheelCatalog.Find(wheelId) == null)
            || Profile.unlockedWheels == null || !Profile.unlockedWheels.Contains(wheelId))
            return false;

        string previousWheel = null;
        bool hadPrevious = Profile.equippedWheels != null && Profile.equippedWheels.TryGetValue(vehicleId, out previousWheel);
        if (Profile.equippedWheels == null)
            Profile.equippedWheels = new Dictionary<string, string>(StringComparer.Ordinal);
        Profile.equippedWheels[vehicleId] = wheelId;
        if (!CommitProfile())
        {
            if (hadPrevious)
                Profile.equippedWheels[vehicleId] = previousWheel;
            else
                Profile.equippedWheels.Remove(vehicleId);
            return false;
        }
        return true;
    }

    public string GetEquippedWheel(string vehicleId)
    {
        if (Profile == null || string.IsNullOrWhiteSpace(vehicleId) || VehicleCatalog.Find(vehicleId) == null)
            return StockWheelId;
        if (Profile.equippedWheels != null && Profile.equippedWheels.TryGetValue(vehicleId, out string wheelId)
            && Profile.unlockedWheels != null && Profile.unlockedWheels.Contains(wheelId)
            && (wheelId == StockWheelId || WheelCatalog.Find(wheelId) != null))
            return wheelId;
        return StockWheelId;
    }

    private bool CommitProfile()
    {
        ReconcileTrackUnlocks();
        ValidateSelections();
        return SaveSystem.SaveProfile(Profile);
    }

    private bool CanAfford(float price)
    {
        return Profile != null && price >= 0f && !float.IsNaN(price) && !float.IsInfinity(price)
            && !float.IsNaN(Profile.credits) && !float.IsInfinity(Profile.credits) && Profile.credits >= price;
    }

    public bool HasCompletedTrack(string trackId)
    {
        return !string.IsNullOrWhiteSpace(trackId) && Profile.bestTimes.Exists(record => record != null && record.trackId == trackId && record.seconds > 0f);
    }

    public bool IsTrackUnlocked(string trackId)
    {
        TrackData track = LoadTrack(trackId);
        if (track == null) return false;
        if (Profile.unlockedTracks.Contains(track.id)) return true;
        string prerequisite = track.UnlockPrerequisite;
        return string.IsNullOrWhiteSpace(prerequisite) || HasCompletedTrack(prerequisite);
    }

    public string GetTrackUnlockRequirement(string trackId)
    {
        if (IsTrackUnlocked(trackId)) return "";
        TrackData track = LoadTrack(trackId);
        if (track == null) return "Маршрут недоступен";
        string prerequisite = track.UnlockPrerequisite;
        if (string.IsNullOrWhiteSpace(prerequisite)) return "Маршрут ещё не открыт";
        TrackData previous = LoadTrack(prerequisite);
        string previousName = previous != null ? previous.displayName : prerequisite;
        return $"Завершите «{previousName}»";
    }

    public void ReconcileTrackUnlocks()
    {
        if (Profile == null) return;
        foreach (TrackData track in GetTracks())
        {
            if (!Profile.unlockedTracks.Contains(track.id) && IsTrackUnlocked(track.id))
                Profile.unlockedTracks.Add(track.id);
        }
    }

    // RaceManager can call this immediately after recording a successful finish.
    public void RegisterTrackCompletion(string trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return;
        if (trackId == "winter_departure" && !Profile.unlockedTracks.Contains("alps_pass"))
            Profile.unlockedTracks.Add("alps_pass");
        if (trackId == "alps_pass" && !Profile.unlockedTracks.Contains("monaco_finish"))
            Profile.unlockedTracks.Add("monaco_finish");
        ReconcileTrackUnlocks();
        Save();
    }

    private void ValidateSelections()
    {
        if (Profile == null) return;
        if (VehicleCatalog.Find(SelectedVehicleId) == null || !IsVehicleUnlocked(SelectedVehicleId))
            SelectedVehicleId = Profile.unlockedVehicles.FirstOrDefault(id => VehicleCatalog.Find(id) != null) ?? "russo_balt_c24_55";
        if (!IsTrackUnlocked(SelectedTrackId))
        {
            TrackData firstOpen = GetTracks().FirstOrDefault(track => IsTrackUnlocked(track.id));
            SelectedTrackId = firstOpen?.id ?? "winter_departure";
        }
        if (!Enum.IsDefined(typeof(RaceType), SelectedRaceType)) SelectedRaceType = RaceType.Circuit;
        SelectedCameraMode = Mathf.Clamp(SelectedCameraMode, 0, (int)CameraMode.Rear);
    }

    public bool SelectRace(string trackId, RaceType raceType)
    {
        if (!IsTrackUnlocked(trackId) || !Enum.IsDefined(typeof(RaceType), raceType)) return false;
        SelectedTrackId = trackId;
        SelectedRaceType = raceType;
        Save();
        return true;
    }

    public bool TryPurchaseVehicle(string vehicleId)
    {
        VehicleCatalog.VehicleInfo vehicle = VehicleCatalog.Find(vehicleId);
        if (Profile == null || vehicle == null || IsVehicleUnlocked(vehicleId) || vehicle.price < 0 || !CanAfford(vehicle.price))
            return false;

        float previousCredits = Profile.credits;
        if (Profile.unlockedVehicles == null)
            Profile.unlockedVehicles = new List<string>();
        Profile.credits -= vehicle.price;
        Profile.unlockedVehicles.Add(vehicle.id);
        if (!CommitProfile())
        {
            Profile.credits = previousCredits;
            Profile.unlockedVehicles.Remove(vehicle.id);
            return false;
        }
        return true;
    }

    public bool TryPaintVehicle(string vehicleId, int colorIndex)
    {
        if (Profile == null || !IsVehicleUnlocked(vehicleId))
            return false;
        const float price = 75f;
        if (!CanAfford(price))
            return false;
        float previousCredits = Profile.credits;
        Profile.credits -= price;
        if (Settings != null)
        {
            Settings.vehicleColorIndex = Mathf.Clamp(colorIndex, 0, 5);
            SaveSystem.SaveSettings(Settings);
        }
        if (!CommitProfile())
        {
            Profile.credits = previousCredits;
            return false;
        }
        return true;
    }

    public bool SelectVehicle(string vehicleId)
    {
        if (!IsVehicleUnlocked(vehicleId) || VehicleCatalog.Find(vehicleId) == null) return false;
        SelectedVehicleId = vehicleId;
        Save();
        return true;
    }

    public void SelectCameraMode(int mode)
    {
        SelectedCameraMode = Mathf.Clamp(mode, 0, (int)CameraMode.Rear);
        Settings.cameraMode = (CameraMode)SelectedCameraMode;
        Save();
    }

    public bool CanStartRace()
    {
        return IsTrackUnlocked(SelectedTrackId) && IsVehicleUnlocked(SelectedVehicleId) && VehicleCatalog.Find(SelectedVehicleId) != null;
    }

    public int GetRaceLaps(TrackData track = null, RaceType? raceType = null)
    {
        track ??= GetSelectedTrack();
        raceType ??= SelectedRaceType;
        if (raceType.Value != RaceType.Circuit) return 1;
        int configuredLaps = NetworkRaceLaps > 0 ? NetworkRaceLaps : Settings.raceLaps;
        return configuredLaps > 0 ? Mathf.Clamp(configuredLaps, 1, 10) : RaceTypeInfo.Laps(track, raceType.Value);
    }

    public float GetRaceTimeLimit(TrackData track = null)
    {
        track ??= GetSelectedTrack();
        int defaultLaps = Mathf.Max(1, RaceTypeInfo.Laps(track, SelectedRaceType));
        return track.timeLimit * Mathf.Max(1f, GetRaceLaps(track) / (float)defaultLaps);
    }

    public void SetRaceLaps(int laps)
    {
        Settings.raceLaps = Mathf.Clamp(laps, 0, 10);
        Save();
    }

    public void SetAIDifficulty(AIDifficulty difficulty)
    {
        Settings.aiDifficulty = Enum.IsDefined(typeof(AIDifficulty), difficulty) ? difficulty : AIDifficulty.Normal;
        Save();
    }

    public float GetAISkill(int index, int count)
    {
        int rivals = Mathf.Max(1, count);
        float t = rivals > 1 ? Mathf.Clamp01(index / (float)(rivals - 1)) : 0.5f;
        return Mathf.Lerp(AIDifficultyInfo.MinimumSkill(Settings.aiDifficulty), AIDifficultyInfo.MaximumSkill(Settings.aiDifficulty), t);
    }

    public int GetRaceAiCount() => RaceTypeInfo.AiCount(GetSelectedTrack(), SelectedRaceType);
    public string GetRaceSceneName() => TrackData.SceneNameForTrack(GetSelectedTrack());

    public float GetBestTime(string trackId)
    {
        BestTimeRecord best = Profile.bestTimes.Find(record => record != null && record.trackId == trackId);
        return best != null && best.seconds > 0f ? best.seconds : 0f;
    }

    public void ResetRaceTransientState()
    {
        IsRaceActive = false;
        SkipRaceStory = false;
        NetworkRaceLaps = 0;
    }
}
