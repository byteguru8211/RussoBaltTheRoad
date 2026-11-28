using System;
using UnityEngine;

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
        AIDifficulty.Easy => 0.50f,
        AIDifficulty.Hard => 0.76f,
        AIDifficulty.Expert => 0.84f,
        _ => 0.64f
    };

    public static float MaximumSkill(AIDifficulty difficulty) => difficulty switch
    {
        AIDifficulty.Easy => 0.70f,
        AIDifficulty.Hard => 0.91f,
        AIDifficulty.Expert => 0.94f,
        _ => 0.84f
    };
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
