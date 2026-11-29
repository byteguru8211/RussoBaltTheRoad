using UnityEngine;

public class Checkpoint : MonoBehaviour
{
    public int index;
    public RaceManager raceManager;

    private void OnTriggerEnter(Collider other) => Report(other);

    private void OnTriggerStay(Collider other) => Report(other);

    private void Report(Collider other)
    {
        VehicleController1912 vehicle = other.GetComponentInParent<VehicleController1912>();
        if (raceManager != null && vehicle != null && vehicle.isPlayer)
            raceManager.PlayerCheckpoint(index, vehicle);
    }
}
