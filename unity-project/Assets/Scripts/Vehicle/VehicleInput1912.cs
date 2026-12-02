using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class VehicleInput1912 : MonoBehaviour
{
    public VehicleController1912 vehicle;
    public CameraController1912 cameraController;

    private VehicleController1912.VehicleInput currentInput;

    public VehicleController1912.VehicleInput CurrentInput => currentInput;
    public float SteeringVisualAngle => ReadSteeringVisualAngle();

    private void Awake()
    {
        if (vehicle == null)
            vehicle = GetComponent<VehicleController1912>();
        if (cameraController == null)
            cameraController = FindAnyObjectByType<CameraController1912>();
    }

    private void OnEnable()
    {
        currentInput = new VehicleController1912.VehicleInput();
        vehicle?.SetInput(currentInput);
    }

    private void OnDisable()
    {
        currentInput = new VehicleController1912.VehicleInput();
        vehicle?.SetInput(currentInput);
        cameraController?.SetOrbitInput(Vector2.zero);
    }

    private void Update()
    {
        if (vehicle == null)
            return;
        if (FindAnyObjectByType<PauseMenuUI>() != null)
        {
            currentInput = new VehicleController1912.VehicleInput();
            vehicle.SetInput(currentInput);
            return;
        }

        Keyboard keyboard = Keyboard.current;
        Gamepad pad = Gamepad.current;
        SettingsData settings = GameManager.Instance != null ? GameManager.Instance.Settings : null;
        float throttle = keyboard != null && IsPressed(keyboard, settings != null ? settings.keyThrottle : Key.W, Key.W) ? 1f : 0f;
        float brake = keyboard != null && IsPressed(keyboard, settings != null ? settings.keyBrake : Key.S, Key.S) ? 1f : 0f;
        float steer = 0f;
        if (keyboard != null)
        {
            if (IsPressed(keyboard, settings != null ? settings.keySteerRight : Key.D, Key.D)) steer += 1f;
            if (IsPressed(keyboard, settings != null ? settings.keySteerLeft : Key.A, Key.A)) steer -= 1f;
        }
        float clutch = keyboard != null && IsPressed(keyboard, settings != null ? settings.keyClutch : Key.LeftShift, Key.LeftShift) ? 1f : 0f;
        float handbrake = keyboard != null && IsPressed(keyboard, settings != null ? settings.keyHandbrake : Key.Space, Key.Space) ? 1f : 0f;
        bool boost = keyboard != null && IsPressed(keyboard, settings != null ? settings.keyBoost : Key.N, Key.N);

        if (pad != null)
        {
            throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
            brake = Mathf.Max(brake, pad.leftTrigger.ReadValue());
            steer = Mathf.Clamp(steer + pad.leftStick.x.ReadValue(), -1f, 1f);
            clutch = Mathf.Max(clutch, pad.leftShoulder.isPressed ? 1f : 0f);
            handbrake = Mathf.Max(handbrake, pad.buttonSouth.isPressed ? 1f : 0f);
            boost = boost || pad.buttonWest.isPressed;
            cameraController?.SetOrbitInput(pad.rightStick.ReadValue());
        }
        else
        {
            cameraController?.SetOrbitInput(Vector2.zero);
        }

        float sensitivity = settings != null ? Mathf.Clamp(settings.steeringSensitivity, 0.5f, 1.5f) : 1f;
        currentInput = new VehicleController1912.VehicleInput
        {
            throttle = Mathf.Clamp01(throttle),
            brake = Mathf.Clamp01(brake),
            steer = Mathf.Clamp(steer * sensitivity, -1f, 1f),
            clutch = Mathf.Clamp01(clutch),
            handbrake = Mathf.Clamp01(handbrake),
            boost = boost
        };
        vehicle.SetInput(currentInput);

        if (keyboard != null)
        {
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyGear1 : Key.Digit1, Key.Digit1)) ShiftTo(1);
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyGear2 : Key.Digit2, Key.Digit2)) ShiftTo(2);
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyGear3 : Key.Digit3, Key.Digit3)) ShiftTo(3);
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyGear4 : Key.Digit4, Key.Digit4)) ShiftTo(4);
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyReverse : Key.R, Key.R)) ShiftTo(-1);
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyStartEngine : Key.F, Key.F)) vehicle.TryStartEngine();
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyReset : Key.Backspace, Key.Backspace)) ResetVehicle();
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyCamera : Key.C, Key.C)) cameraController?.CycleCamera();
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyHorn : Key.H, Key.H)) GetComponent<EngineAudio1912>()?.PlayHorn();
            if (WasPressedThisFrame(keyboard, settings != null ? settings.keyPause : Key.Escape, Key.Escape) || keyboard.pKey.wasPressedThisFrame) PauseRace();
        }

        if (pad != null)
        {
            if (pad.dpad.up.wasPressedThisFrame) ShiftTo(vehicle.gear + 1);
            if (pad.dpad.down.wasPressedThisFrame) ShiftTo(vehicle.gear - 1);
            if (pad.leftShoulder.wasPressedThisFrame) ShiftTo(vehicle.gear + 1);
            if (pad.rightShoulder.wasPressedThisFrame) ShiftTo(vehicle.gear - 1);
            if (pad.buttonNorth.wasPressedThisFrame) vehicle.TryStartEngine();
            if (pad.buttonEast.wasPressedThisFrame) ResetVehicle();
            if (pad.rightStickButton.wasPressedThisFrame) cameraController?.CycleCamera();
            if (pad.leftStickButton.wasPressedThisFrame) GetComponent<EngineAudio1912>()?.PlayHorn();
            if (pad.startButton.wasPressedThisFrame) PauseRace();
        }
    }

    public void ShiftTo(int gear)
    {
        if (vehicle == null)
            return;
        int previousGear = vehicle.gear;
        vehicle.ShiftTo(gear);
        if (vehicle.gear == previousGear)
            return;
    }

    public void ResetVehicle()
    {
        vehicle?.ResetVehicle();
        cameraController?.SnapToVehicle();
    }

    private void PauseRace()
    {
        RaceManager race = RaceManager.Instance;
        if (race == null || race.State == RaceManager.RaceState.Finished || FindAnyObjectByType<PauseMenuUI>() != null)
            return;

        currentInput = new VehicleController1912.VehicleInput();
        vehicle?.SetInput(currentInput);
        race.Pause();
    }

    private static bool IsPressed(Keyboard keyboard, Key key, Key fallback)
    {
        Key resolved = key == Key.None ? fallback : key;
        UnityEngine.InputSystem.Controls.KeyControl control = keyboard[resolved];
        return control != null && control.isPressed;
    }

    private static bool WasPressedThisFrame(Keyboard keyboard, Key key, Key fallback)
    {
        Key resolved = key == Key.None ? fallback : key;
        UnityEngine.InputSystem.Controls.KeyControl control = keyboard[resolved];
        return control != null && control.wasPressedThisFrame;
    }

    private float ReadSteeringVisualAngle()
    {
        return vehicle != null ? vehicle.SteeringVisualAngle : 0f;
    }
}
