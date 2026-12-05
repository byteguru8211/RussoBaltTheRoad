using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum CameraMode
{
    Chase = 0,
    Hood = 1,
    Cockpit = 2,
    Cinematic = 3,
    Rear = 4
}

public enum WeatherPreset
{
    Auto,
    Clear,
    Cloudy,
    Rain,
    Snow,
    Fog
}

public enum TimeOfDayPreset
{
    Auto,
    Dawn,
    Day,
    Sunset,
    Night
}

public enum AIDifficulty
{
    Easy,
    Normal,
    Hard,
    Expert
}

public static class AIDifficultyInfo
{
    public static string DisplayName(AIDifficulty difficulty) => difficulty switch
    {
        AIDifficulty.Easy => "ЛЕГКО",
        AIDifficulty.Hard => "СЛОЖНО",
        AIDifficulty.Expert => "ЭКСПЕРТ",
        _ => "НОРМА"
    };

    public static float MinimumSkill(AIDifficulty difficulty) => difficulty switch
    {
        AIDifficulty.Easy => 0.66f,
        AIDifficulty.Hard => 0.87f,
        AIDifficulty.Expert => 0.92f,
        _ => 0.79f
    };

    public static float MaximumSkill(AIDifficulty difficulty) => difficulty switch
    {
        AIDifficulty.Easy => 0.83f,
        AIDifficulty.Hard => 0.96f,
        AIDifficulty.Expert => 0.98f,
        _ => 0.93f
    };
}

public static class KeyNames
{
    public static string Display(Key key)
    {
        switch (key)
        {
            case Key.None: return "—";
            case Key.Space: return "ПРОБЕЛ";
            case Key.Enter: case Key.NumpadEnter: return "ENTER";
            case Key.Tab: return "TAB";
            case Key.Escape: return "ESC";
            case Key.Backspace: return "BACKSPACE";
            case Key.LeftShift: case Key.RightShift: return "SHIFT";
            case Key.LeftCtrl: case Key.RightCtrl: return "CTRL";
            case Key.LeftAlt: case Key.RightAlt: return "ALT";
            case Key.LeftMeta: case Key.RightMeta: return "WIN";
            case Key.UpArrow: return "↑";
            case Key.DownArrow: return "↓";
            case Key.LeftArrow: return "←";
            case Key.RightArrow: return "→";
            case Key.Digit0: return "0";
            case Key.Digit1: return "1";
            case Key.Digit2: return "2";
            case Key.Digit3: return "3";
            case Key.Digit4: return "4";
            case Key.Digit5: return "5";
            case Key.Digit6: return "6";
            case Key.Digit7: return "7";
            case Key.Digit8: return "8";
            case Key.Digit9: return "9";
        }
        string name = key.ToString();
        if (name.StartsWith("Numpad", StringComparison.Ordinal)) name = name.Substring(6);
        return name.ToUpperInvariant();
    }
}

[Serializable]
public class SettingsData
{
    public float masterVolume = 0.8f;
    public float engineVolume = 0.85f;
    public float ambientVolume = 0.65f;
    public float musicVolume = 0.45f;
    public float steeringSensitivity = 1.0f;
    public bool cameraShake = true;
    public bool automaticClutch = true;
    public bool automaticTransmission = true;
    public bool subtitles = true;
    public int qualityLevel = 2;
    public CameraMode cameraMode = CameraMode.Chase;
    public string selectedVehicleId = "russo_balt_c24_55";
    public string selectedTrackId = "winter_departure";
    public WeatherPreset weather = WeatherPreset.Auto;
    public TimeOfDayPreset timeOfDay = TimeOfDayPreset.Auto;
    public int raceLaps;
    public AIDifficulty aiDifficulty = AIDifficulty.Normal;
    public int vehicleColorIndex = 3;

    // Key bindings (stored as InputSystem.Key). Empty/None falls back to default.
    public Key keyThrottle = Key.W;
    public Key keyBrake = Key.S;
    public Key keySteerLeft = Key.A;
    public Key keySteerRight = Key.D;
    public Key keyClutch = Key.LeftShift;
    public Key keyHandbrake = Key.Space;
    public Key keyBoost = Key.N;
    public Key keyReverse = Key.R;
    public Key keyStartEngine = Key.F;
    public Key keyReset = Key.Backspace;
    public Key keyCamera = Key.C;
    public Key keyHorn = Key.H;
    public Key keyPause = Key.Escape;
    public Key keyGear1 = Key.Digit1;
    public Key keyGear2 = Key.Digit2;
    public Key keyGear3 = Key.Digit3;
    public Key keyGear4 = Key.Digit4;

    public Key GetKey(string action, Key fallback)
    {
        Key value = action switch
        {
            "throttle" => keyThrottle,
            "brake" => keyBrake,
            "steerLeft" => keySteerLeft,
            "steerRight" => keySteerRight,
            "clutch" => keyClutch,
            "handbrake" => keyHandbrake,
            "boost" => keyBoost,
            "reverse" => keyReverse,
            "startEngine" => keyStartEngine,
            "reset" => keyReset,
            "camera" => keyCamera,
            "horn" => keyHorn,
            "pause" => keyPause,
            "gear1" => keyGear1,
            "gear2" => keyGear2,
            "gear3" => keyGear3,
            "gear4" => keyGear4,
            _ => fallback
        };
        return value == Key.None ? fallback : value;
    }

    public void SetKey(string action, Key key)
    {
        switch (action)
        {
            case "throttle": keyThrottle = key; break;
            case "brake": keyBrake = key; break;
            case "steerLeft": keySteerLeft = key; break;
            case "steerRight": keySteerRight = key; break;
            case "clutch": keyClutch = key; break;
            case "handbrake": keyHandbrake = key; break;
            case "boost": keyBoost = key; break;
            case "reverse": keyReverse = key; break;
            case "startEngine": keyStartEngine = key; break;
            case "reset": keyReset = key; break;
            case "camera": keyCamera = key; break;
            case "horn": keyHorn = key; break;
            case "pause": keyPause = key; break;
            case "gear1": keyGear1 = key; break;
            case "gear2": keyGear2 = key; break;
            case "gear3": keyGear3 = key; break;
            case "gear4": keyGear4 = key; break;
        }
    }

    public static readonly string[] ActionIds =
    {
        "throttle", "brake", "steerLeft", "steerRight", "clutch", "handbrake", "boost", "reverse",
        "startEngine", "reset", "camera", "horn", "pause", "gear1", "gear2", "gear3", "gear4"
    };

    // Rebinding swaps the previous key of the edited action into the conflicting
    // action, so no two actions can ever share one key. Returns the swapped action id.
    public string AssignKey(string action, Key key)
    {
        if (key == Key.None) return null;
        string conflict = null;
        foreach (string other in ActionIds)
        {
            if (other == action) continue;
            if (GetKey(other, Key.None) == key)
            {
                conflict = other;
                break;
            }
        }
        Key previous = GetKey(action, Key.None);
        if (conflict != null && previous != Key.None) SetKey(conflict, previous);
        SetKey(action, key);
        return conflict;
    }

    public SettingsData()
    {
        vehicleColorIndex = 3;
    }

    public bool IsValidCameraMode()
    {
        return Enum.IsDefined(typeof(CameraMode), cameraMode);
    }

    public void ApplyRuntimeSettings()
    {
        AudioListener.volume = FiniteVolume(masterVolume);
        int qualityCount = QualitySettings.names.Length;
        if (qualityCount > 0)
        {
            int qualityLevel = Mathf.Clamp(this.qualityLevel, 0, qualityCount - 1);
            if (QualitySettings.GetQualityLevel() != qualityLevel)
                QualitySettings.SetQualityLevel(qualityLevel, true);
        }
    }

    private static float FiniteVolume(float value)
    {
        return float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Clamp01(value);
    }
}
