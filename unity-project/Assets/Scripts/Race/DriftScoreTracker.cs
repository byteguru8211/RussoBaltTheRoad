using UnityEngine;

/// <summary>
/// Scores real slides on the drift ring. A drift counts while the car is rolling and its nose
/// points well away from its direction of travel; the longer the slide, the higher the multiplier.
/// Points are banked when the car straightens out, so a spin or a wall ends the combo.
/// </summary>
[DisallowMultipleComponent]
public class DriftScoreTracker : MonoBehaviour
{
    public VehicleController1912 vehicle;
    public RaceManager race;

    private const float MinimumDriftSpeedKmh = 24f;
    private const float MinimumDriftAngle = 11f;
    private const float GraceSeconds = 0.85f;
    private const float MaximumMultiplier = 8f;

    public int TotalScore { get; private set; }
    public int BestBank { get; private set; }
    public int PendingScore { get; private set; }
    public float Multiplier { get; private set; } = 1f;
    public float DriftAngle { get; private set; }
    public bool IsDrifting { get; private set; }
    public float BestDriftSeconds { get; private set; }

    private float driftTimer;
    private float graceTimer;
    private float pendingFloat;
    private float totalDriftSeconds;
    private float lastDamage;

    private void Start()
    {
        if (vehicle != null)
            lastDamage = vehicle.damage;
    }

    private void Update()
    {
        if (vehicle == null || race == null || race.State != RaceManager.RaceState.Racing)
        {
            if (IsDrifting)
                EndDrift(false);
            return;
        }

        float dt = Time.deltaTime;
        float speed = Mathf.Abs(vehicle.SpeedKmh);
        float slip = Mathf.Abs(vehicle.DriftAngleDegrees);
        DriftAngle = slip;
        bool sliding = speed >= MinimumDriftSpeedKmh && slip >= MinimumDriftAngle && vehicle.gear > 0;

        // A wall hit ends the run immediately: the player has to earn the combo again.
        if (vehicle.damage > lastDamage + 0.5f)
        {
            lastDamage = vehicle.damage;
            EndDrift(true);
            return;
        }
        lastDamage = vehicle.damage;

        if (sliding)
        {
            driftTimer += dt;
            totalDriftSeconds += dt;
            graceTimer = 0f;
            IsDrifting = true;
            float angleFactor = Mathf.Clamp01((slip - MinimumDriftAngle) / 42f);
            float speedFactor = Mathf.Clamp01(speed / 85f);
            pendingFloat += angleFactor * speedFactor * 95f * dt;
            Multiplier = Mathf.Clamp(1f + driftTimer * 0.45f, 1f, MaximumMultiplier);
            PendingScore = Mathf.RoundToInt(pendingFloat * Multiplier);
            return;
        }

        if (!IsDrifting)
            return;

        graceTimer += dt;
        if (graceTimer < GraceSeconds)
        {
            // Short straight between two corners keeps the combo alive.
            pendingFloat += 0f;
            return;
        }
        EndDrift(false);
    }

    private void EndDrift(bool crashed)
    {
        if (pendingFloat >= 1f)
        {
            int bank = crashed ? Mathf.RoundToInt(pendingFloat * 0.25f) : Mathf.RoundToInt(pendingFloat * Multiplier);
            TotalScore += bank;
            BestBank = Mathf.Max(BestBank, bank);
            BestDriftSeconds = Mathf.Max(BestDriftSeconds, driftTimer);
            if (race != null)
                race.SetDriftScore(TotalScore);
        }
        pendingFloat = 0f;
        PendingScore = 0;
        driftTimer = 0f;
        graceTimer = 0f;
        Multiplier = 1f;
        IsDrifting = false;
    }
}
