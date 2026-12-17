using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class RaceManager : MonoBehaviour
{
    public enum RaceState { Intro, Countdown, Racing, Finished }
    public static RaceManager Instance { get; private set; }

    public TrackData TrackData { get; private set; }
    public TrackBuilder TrackBuilder { get; private set; }
    public VehicleController1912 Player { get; private set; }
    public RaceHUD HUD { get; private set; }
    public DriftScoreTracker DriftTracker { get; private set; }
    public int DriftScore { get; private set; }
    public bool IsDriftRace => GameManager.Instance != null && GameManager.Instance.SelectedRaceType == RaceType.Drift;
    public List<AIDriver1912> AI { get; private set; } = new List<AIDriver1912>();
    public RaceState State { get; private set; }
    public float Elapsed { get; private set; }
    public int CheckpointIndex { get; private set; }
    public int CompletedLaps { get; private set; }
    public int CurrentPosition { get; private set; } = 1;
    public int RacersCount
    {
        get
        {
            PruneNetworkCars();
            return networkMode && networkCars.Count > 0 ? networkCars.Count : AI.Count + 1;
        }
    }
    public bool IsNetworkRace => networkMode;
    public int Reward { get; private set; }
    public bool PlayerFinished { get; private set; }
    public bool PlayerWon { get; private set; }
    public string NextInstruction { get; private set; } = "Прямо";
    public float PlayerRaceProgress => playerContinuousProgress;
    public float PlayerLaneOffset { get; private set; }
    public int PlayerGridSlot { get; private set; } = -1;

    private bool networkMode;
    private bool networkSessionEnded;
    private float playerContinuousProgress;
    private float lastPlayerTrackProgress = -1f;
    private double networkStartTime;
    private int nextNetworkFinishOrder = 1;
    private readonly List<NetworkPlayerCar> networkCars = new List<NetworkPlayerCar>();
    private readonly HashSet<NetworkPlayerCar> releasedNetworkCars = new HashSet<NetworkPlayerCar>();
    private const float FinishBrakeDelay = 0.65f;
    private const float FinishBrakeRamp = 1.6f;
    private const float FinishSettleTimeout = 8f;
    private bool finishPending;
    private bool finishResult;
    private float finishSettleTimer;
    private float finishStoppedTimer;
    private Vector3 lastPlayerTrackPosition;

    private void Awake()
    {
        Instance = this;
        EnsureServices();
        NetworkManager networkManager = NetworkManager.Singleton;
        networkMode = networkManager != null && networkManager.IsListening;
        if (networkMode)
        {
            if (LobbyManager.Instance == null)
            {
                const string message = "Сетевая гонка без LobbyManager; синхронный старт невозможен.";
                Debug.LogError("[Race] " + message);
                State = RaceState.Finished;
                if (LanSessionController.Instance != null)
                    LanSessionController.Instance.EndSessionForEveryone(message);
                else
                    networkManager.Shutdown();
                return;
            }
            GameManager.Instance.SelectedTrackId = LobbyManager.Instance.TrackId.Value.ToString();
            GameManager.Instance.SelectedRaceType = (RaceType)LobbyManager.Instance.RaceType.Value;
            GameManager.Instance.NetworkRaceLaps = LobbyManager.Instance.RaceLaps.Value;
        }
        else
        {
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string sceneTrackId = sceneName switch
            {
                "Race_Alps" => "alps_pass",
                "Race_Monaco" => "monaco_finish",
                "Race_Moscow" => "moscow_highway",
                "Race_Finland" => "finland_coast",
                "Race_Runtime" => GameManager.Instance.SelectedTrackId,
                _ => "winter_departure"
            };
            if (GameManager.LoadTrack(sceneTrackId) != null)
                GameManager.Instance.SelectedTrackId = sceneTrackId;
        }
        TrackData = Resources.Load<TrackData>($"Tracks/{GameManager.Instance.SelectedTrackId}");
        if (TrackData == null)
            TrackData = Resources.Load<TrackData>("Tracks/winter_departure");
        Debug.Log($"[Race] Scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} track={TrackData.id} network={networkMode} laps={GameManager.Instance.GetRaceLaps()}");
        GameObject trackRoot = new GameObject("Track");
        TrackBuilder = trackRoot.AddComponent<TrackBuilder>();
        TrackBuilder.Build(TrackData);
        RaceEnvironmentController environment = TrackBuilder.GetComponentInChildren<RaceEnvironmentController>();
        if (environment != null)
        {
            if (networkMode && LobbyManager.Instance != null)
                environment.Reconfigure((WeatherPreset)LobbyManager.Instance.WeatherPreset.Value, TimeOfDayPreset.Auto);
            else if (GameManager.Instance != null && GameManager.Instance.Settings != null)
                environment.Reconfigure(GameManager.Instance.Settings.weather, GameManager.Instance.Settings.timeOfDay);
        }
        foreach (Checkpoint checkpoint in TrackBuilder.GetComponentsInChildren<Checkpoint>())
            checkpoint.raceManager = this;
        GameManager.Instance.Profile.racesStarted++;
        if (networkMode)
            StartCoroutine(SetupNetworkRace());
        else
        {
            SpawnRacers();
            BeginAfterSetup();
        }
    }

    private void EnsureServices()
    {
        if (GameManager.Instance == null)
            new GameObject("GameManager").AddComponent<GameManager>();
        if (AchievementSystem.Instance == null)
            new GameObject("AchievementSystem").AddComponent<AchievementSystem>();
    }

    private void SpawnRacers()
    {
        string vehicleId = GameManager.Instance.SelectedVehicleId;
        GameObject playerPrefab = Resources.Load<GameObject>($"Vehicles/{vehicleId}");
        if (playerPrefab == null)
            playerPrefab = Resources.Load<GameObject>("Vehicles/russo_balt_c24_55");
        VehicleController1912 playerVehicle = playerPrefab != null ? Instantiate(playerPrefab).GetComponent<VehicleController1912>() : null;
        string[] rivals = { "benz_1912_racer_concept", "ford_model_t_1912", "fiat_s76_1910", "mercedes_37_90_1912" };
        int aiCount = GameManager.Instance.GetRaceAiCount();
        if (playerVehicle != null)
        {
            Player = playerVehicle;
            Player.isPlayer = true;
            Player.SetNitroInstalled(GameManager.Instance.HasNitro(vehicleId));
            Player.ApplyWheelDesign(GameManager.Instance.GetEquippedWheel(vehicleId));
            Player.SetBodyColor(GameManager.Instance.Settings != null ? GameManager.Instance.Settings.vehicleColorIndex : 0);
            Player.SetTransmissionMode(GameManager.Instance.Settings.automaticTransmission);
            // Leave the player alone in the protected rear row, using the exact same GridPose as the AI.
            PlayerGridSlot = aiCount + aiCount % 2;
            TrackBuilder.GridPose(PlayerGridSlot, out Vector3 playerPosition, out Quaternion playerRotation);
            Player.transform.SetPositionAndRotation(playerPosition, playerRotation);
            PlayerLaneOffset = LaneOffsetFromGridPose(PlayerGridSlot, playerPosition);
            Player.SetSurfaceGrip(TrackData.surfaceGrip);
            if (IsDriftRace)
            {
                Player.SetDriftSetup(true);
                DriftTracker = Player.gameObject.AddComponent<DriftScoreTracker>();
                DriftTracker.vehicle = Player;
                DriftTracker.race = this;
            }
            Player.StartEngineImmediately();
            PrepareLocalGrid(Player);
        }

        for (int i = 0; i < aiCount; i++)
        {
            GameObject prefab = Resources.Load<GameObject>($"Vehicles/{rivals[i % rivals.Length]}");
            VehicleController1912 vehicle = prefab != null ? Instantiate(prefab).GetComponent<VehicleController1912>() : null;
            if (vehicle == null)
                continue;
            vehicle.isPlayer = false;
            vehicle.SetNitroInstalled(false);
            vehicle.SetSurfaceGrip(TrackData.surfaceGrip);
            TrackBuilder.GridPose(i, out Vector3 position, out Quaternion rotation);
            vehicle.transform.SetPositionAndRotation(position, rotation);
            PrepareLocalGrid(vehicle);
            vehicle.StartEngineImmediately();
            AIDriver1912 ai = vehicle.gameObject.AddComponent<AIDriver1912>();
            ai.vehicle = vehicle;
            ai.track = TrackBuilder;
            ai.race = this;
            ai.gridSlot = i;
            ai.laneOffset = LaneOffsetFromGridPose(i, position);
            ai.skill = GameManager.Instance.GetAISkill(i, aiCount);
            AI.Add(ai);
        }
    }

    private void PrepareLocalGrid(VehicleController1912 vehicle)
    {
        Rigidbody body = vehicle.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.position = vehicle.transform.position;
        body.rotation = vehicle.transform.rotation;
        vehicle.SetInput(default);
        vehicle.SetSimulationEnabled(false);
        VehicleInput1912 vehicleInput = vehicle.GetComponent<VehicleInput1912>();
        if (vehicleInput != null) vehicleInput.enabled = false;
        foreach (Collider collider in vehicle.GetComponentsInChildren<Collider>())
            collider.enabled = true;
    }

    public static float GridReleaseDelay(int slot)
    {
        // The first row gets a clean launch. The following pair starts a fraction later so
        // the cars in the tightly packed grid do not surge into one another before sorting out.
        int row = Mathf.Max(0, slot) / 2;
        int column = Mathf.Max(0, slot) % 2;
        return row == 0 ? 0f : 0.42f + column * 0.18f + (row - 1) * 0.12f;
    }

    private float LaneOffsetFromGridPose(int slot, Vector3 position)
    {
        float nearest = NearestTrackProgress(position);
        return Vector3.Dot(position - TrackBuilder.PointAt(nearest), TrackBuilder.RightAt(nearest));
    }

    private IEnumerator SetupNetworkRace()
    {
        // Do not start a countdown while any peer's car is still spawning or loading.
        float setupDeadline = Time.realtimeSinceStartup + 30f;
        while (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
            && !networkSessionEnded && !(LanSessionController.Instance != null && LanSessionController.Instance.IsSessionEnding))
        {
            networkCars.Clear();
            networkCars.AddRange(UnityEngine.Object.FindObjectsByType<NetworkPlayerCar>());
            int expected = NetworkManager.Singleton.ConnectedClientsIds.Count;
            bool allReady = expected > 0 && networkCars.Count >= expected;
            foreach (NetworkPlayerCar car in networkCars)
                if (!car.IsSpawned || car.vehicle == null) allReady = false;
            if (!NetworkManager.Singleton.IsServer)
            {
                NetworkPlayerCar waitingCar = networkCars.Find(car => car.IsOwner);
                if (waitingCar == null || !waitingCar.IsSpawned || waitingCar.vehicle == null || waitingCar.GridSlot.Value < 0)
                    allReady = false;
            }
            if (allReady)
                break;
            if (Time.realtimeSinceStartup >= setupDeadline && NetworkManager.Singleton.IsServer)
            {
                LanSessionController.Instance?.EndSessionForEveryone("Не все игроки загрузили трассу. Сетевая гонка остановлена.");
                yield break;
            }
            yield return null;
        }
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || networkSessionEnded
            || (LanSessionController.Instance != null && LanSessionController.Instance.IsSessionEnding))
            yield break;

        networkCars.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
        if (NetworkManager.Singleton.IsServer)
        {
            for (int i = 0; i < networkCars.Count; i++)
            {
                if (networkCars[i].vehicle != null)
                    networkCars[i].vehicle.SetSurfaceGrip(TrackData.surfaceGrip);
                networkCars[i].PlaceOnGrid(i);
            }
            LobbyManager.Instance.ServerMarkRaceReady(0);
        }
        NetworkPlayerCar localCar = networkCars.Find(car => car.IsOwner);
        Player = localCar?.vehicle;
        if (localCar != null)
        {
            PlayerGridSlot = localCar.GridSlot.Value;
            if (PlayerGridSlot >= 0)
                PlayerLaneOffset = LaneOffsetFromGridPose(PlayerGridSlot, localCar.transform.position);
        }
        BeginAfterSetup();
    }

    private void BeginAfterSetup()
    {
        if (networkSessionEnded || (LanSessionController.Instance != null && LanSessionController.Instance.IsSessionEnding))
            return;
        // Checkpoint 0 contains the grid; the next required trigger is checkpoint 1.
        CheckpointIndex = 1;
        CompletedLaps = 0;
        InitializePlayerProgress();
        networkStartTime = 0d;
        nextNetworkFinishOrder = 1;
        releasedNetworkCars.Clear();
        finishPending = false;
        finishResult = false;
        finishSettleTimer = 0f;
        finishStoppedTimer = 0f;
        SetupCamera();
        if (!networkMode || NetworkManager.Singleton.IsClient)
            HUD = RaceHUD.Create(this);
        State = RaceState.Intro;
        if (networkMode)
            BeginNetworkCountdown();
        else if (GameManager.Instance.SkipRaceStory)
        {
            GameManager.Instance.SkipRaceStory = false;
            BeginCountdown();
        }
        else
        {
            StoryUI.Show(TrackData.storyTitle, TrackData.storyText, TrackData.previewResource, BeginCountdown);
        }
    }

    private void SetupCamera()
    {
        if (Player == null) return;
        Camera camera = Camera.main;
        if (camera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camera = cameraObject.GetComponent<Camera>();
            camera.tag = "MainCamera";
        }
        CameraController1912 controller = camera.GetComponent<CameraController1912>() ?? camera.gameObject.AddComponent<CameraController1912>();
        controller.vehicle = Player;
        controller.targetCamera = camera;
        controller.SetCamera((CameraMode)GameManager.Instance.SelectedCameraMode, false);
        VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
        if (playerInput != null)
        {
            playerInput.cameraController = controller;
            playerInput.enabled = false;
        }
    }

    private void BeginCountdown()
    {
        StartCoroutine(Countdown());
    }

    private void BeginNetworkCountdown()
    {
        State = RaceState.Countdown;
        HUD?.SetCountdown("Ожидание игроков");
        if (LobbyManager.Instance == null)
        {
            const string message = "Сетевая гонка без LobbyManager; синхронный старт невозможен.";
            Debug.LogError("[Race] " + message);
            LanSessionController.Instance?.EndSessionForEveryone(message);
            return;
        }
        // Clients acknowledge only after the server has placed their car on the grid.
        if (!NetworkManager.Singleton.IsServer)
            LobbyManager.Instance.MarkRaceReadyServerRpc(LobbyManager.Instance.RaceSessionNonce.Value);
    }

    private void UpdateNetworkCountdown()
    {
        if (LobbyManager.Instance == null)
        {
            LanSessionController.Instance?.EndSessionForEveryone("Синхронизация лобби потеряна. Сетевая гонка остановлена.");
            return;
        }
        if (NetworkManager.Singleton == null)
            return;
        double startTime = LobbyManager.Instance.RaceStartServerTime.Value;
        if (startTime <= 0d)
        {
            HUD?.SetCountdown("Ожидание игроков");
            return;
        }
        double remaining = startTime - NetworkManager.Singleton.ServerTime.Time;
        if (remaining > 0d)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt((float)remaining), 1, 3);
            HUD?.SetCountdown(count.ToString());
            return;
        }
        BeginNetworkRacing(startTime);
    }

    private void BeginNetworkRacing(double sharedStartTime)
    {
        networkStartTime = sharedStartTime;
        State = RaceState.Racing;
        Elapsed = Mathf.Max(0f, (float)(NetworkManager.Singleton.ServerTime.Time - sharedStartTime));
        ReleaseGrid();
        HUD?.SetCountdown("СТАРТ!");
        Invoke(nameof(ClearNetworkCountdown), 0.8f);
        HUD?.SetMessage("Двигатель заведён · W — газ · R — задний ход · N · усиление", 4f);
    }

    private void ClearNetworkCountdown()
    {
        HUD?.SetCountdown("");
    }

    private IEnumerator Countdown()
    {
        State = RaceState.Countdown;
        HUD?.SetCountdown("3");
        yield return new WaitForSeconds(1f);
        HUD?.SetCountdown("2");
        yield return new WaitForSeconds(1f);
        HUD?.SetCountdown("1");
        yield return new WaitForSeconds(1f);
        HUD?.SetCountdown("СТАРТ!");
        State = RaceState.Racing;
        Elapsed = 0f;
        ReleaseGrid();
        HUD?.SetMessage("W — газ · R — задний ход · N · усиление", 4f);
        yield return new WaitForSeconds(0.8f);
        HUD?.SetCountdown("");
    }

    private void PruneNetworkCars()
    {
        networkCars.RemoveAll(car => car == null || !car.IsSpawned);
    }

    public int RegisterNetworkFinish(NetworkPlayerCar car)
    {
        if (!networkMode || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer || car == null)
            return 0;
        if (car.FinishOrder.Value > 0)
            return car.FinishOrder.Value;
        car.FinishOrder.Value = nextNetworkFinishOrder++;
        return car.FinishOrder.Value;
    }

    private void ReleaseGrid()
    {
        releasedNetworkCars.Clear();
        if (networkMode)
        {
            // LAN has no staggered rows: the server unlocks every car and every owner enables input
            // in the same frame that the shared countdown reaches zero.
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                PruneNetworkCars();
                foreach (NetworkPlayerCar car in networkCars)
                {
                    if (car == null || car.GridSlot.Value < 0)
                        continue;
                    car.SetGridPhase(false);
                    releasedNetworkCars.Add(car);
                }
            }
            EnablePlayerInput();
            return;
        }

        // Release the player and every rival in the same physics frame as the start signal.
        if (Player != null)
        {
            ReleaseLocalVehicle(Player);
            EnablePlayerInput();
        }
        foreach (AIDriver1912 ai in AI)
        {
            if (ai != null && ai.vehicle != null)
                ReleaseLocalVehicle(ai.vehicle);
        }
    }

    private void ReleaseLocalVehicle(VehicleController1912 vehicle)
    {
        Rigidbody body = vehicle.GetComponent<Rigidbody>();
        if (body == null)
            return;
        body.isKinematic = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.WakeUp();
        vehicle.SetSimulationEnabled(true);
    }

    private void UpdateNetworkGridRelease()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;
        PruneNetworkCars();
        double now = NetworkManager.Singleton.ServerTime.Time;
        foreach (NetworkPlayerCar car in networkCars)
        {
            if (car == null || releasedNetworkCars.Contains(car) || car.GridSlot.Value < 0)
                continue;
            if (now + 0.0001d < networkStartTime)
                continue;
            car.SetGridPhase(false);
            releasedNetworkCars.Add(car);
        }
    }

    private void UpdateNetworkPlayerInput()
    {
        if (Player == null || NetworkManager.Singleton == null)
            return;
        NetworkPlayerCar localCar = networkCars.Find(car => car.IsOwner);
        if (localCar == null)
            return;
        if (localCar.GridSlot.Value >= 0)
        {
            PlayerGridSlot = localCar.GridSlot.Value;
            PlayerLaneOffset = LaneOffsetFromGridPose(PlayerGridSlot, Player.transform.position);
        }
        if (PlayerGridSlot < 0)
            return;
        if (NetworkManager.Singleton.ServerTime.Time >= networkStartTime)
            EnablePlayerInput();
    }

    private void EnablePlayerInput()
    {
        if (finishPending || State == RaceState.Finished || FindAnyObjectByType<PauseMenuUI>() != null)
            return;
        VehicleInput1912 playerInput = Player != null ? Player.GetComponent<VehicleInput1912>() : null;
        if (playerInput != null) playerInput.enabled = true;
    }

    private void Update()
    {
        if (networkSessionEnded)
            return;
        if (Player != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && Time.timeScale > 0f && State != RaceState.Finished)
        {
            Pause();
            return;
        }
        if (networkMode && State == RaceState.Countdown)
        {
            UpdateNetworkCountdown();
            return;
        }
        if (State != RaceState.Racing)
            return;
        if (finishPending && !networkMode)
        {
            UpdateLocalFinishSettle();
            return;
        }
        if (networkMode)
        {
            PruneNetworkCars();
            if (LobbyManager.Instance == null)
            {
                LanSessionController.Instance?.EndSessionForEveryone("Синхронизация лобби потеряна. Сетевая гонка остановлена.");
                return;
            }
            if (NetworkManager.Singleton == null)
                return;
            double serverNow = NetworkManager.Singleton.ServerTime.Time;
            if (!finishPending)
                Elapsed = Mathf.Max(0f, (float)(serverNow - LobbyManager.Instance.RaceStartServerTime.Value));
            UpdateNetworkGridRelease();
            if (NetworkManager.Singleton.IsServer
                && serverNow - LobbyManager.Instance.RaceStartServerTime.Value >= GameManager.Instance.GetRaceTimeLimit(TrackData))
            {
                foreach (NetworkPlayerCar car in networkCars)
                    if (car.FinishOrder.Value <= 0)
                        car.MarkServerDnf();
            }
            NetworkPlayerCar localCar = networkCars.Find(car => car.IsOwner);
            if (localCar != null)
            {
                CheckpointIndex = localCar.CheckpointIndex.Value;
                CompletedLaps = localCar.CompletedLaps.Value;
                playerContinuousProgress = localCar.RaceProgress.Value;
                UpdateNetworkPlayerInput();
                if (localCar.DidNotFinish.Value && !PlayerFinished)
                {
                    FinishRace(false);
                    return;
                }
                if (localCar.FinishOrder.Value > 0 && !PlayerFinished)
                    BeginFinishSettle(true);
                if (finishPending && localCar.FinishSettled.Value)
                {
                    FinishRace(true);
                    return;
                }
            }
        }
        else
        {
            Elapsed += Time.deltaTime;
            if (Player != null)
                UpdatePlayerContinuousProgress();
        }
        UpdatePosition();
        UpdateRoadbook();
        UpdateEngineFailureState();
        if (!networkMode && Player != null && Elapsed >= GameManager.Instance.GetRaceTimeLimit(TrackData) && !PlayerFinished)
            FinishRace(false);
    }

    private void UpdateEngineFailureState()
    {
        if (networkMode || Player == null)
            return;
        if (Player.engineBlown && !engineFailureAnnounced)
        {
            engineFailureAnnounced = true;
            HUD?.SetMessage("Двигатель перегрет и заглох! Остановитесь и отремонтируйте машину", 7f);
        }
        else if (!Player.engineBlown)
        {
            engineFailureAnnounced = false;
        }
    }

    private void BeginFinishSettle(bool finished)
    {
        if (finishPending || State != RaceState.Racing || Player == null)
            return;
        finishPending = true;
        finishResult = finished;
        finishSettleTimer = 0f;
        finishStoppedTimer = 0f;
        PlayerFinished = finished;
        Player.SetInput(default);
        VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
        if (playerInput != null) playerInput.enabled = false;
        UpdatePosition();
        HUD?.SetMessage("Финиш · плавное торможение", 2.5f);
        // Watch the car finish from outside instead of through the windscreen.
        if (!networkMode)
            StartFinishCamera();
    }

    private void StartFinishCamera()
    {
        Camera viewCamera = Camera.main;
        if (viewCamera == null)
            return;
        CameraController1912 controller = viewCamera.GetComponent<CameraController1912>();
        if (controller != null)
            controller.SetCamera(CameraMode.Cinematic, false);
    }

    private void UpdateLocalFinishSettle()
    {
        finishSettleTimer += Time.deltaTime;
        float brake = Mathf.SmoothStep(0f, 1f, (finishSettleTimer - FinishBrakeDelay) / FinishBrakeRamp);
        Player.SetInput(new VehicleController1912.VehicleInput { brake = brake });
        if (finishSettleTimer > 1.4f && Player.PlanarSpeedMps < 0.12f)
            finishStoppedTimer += Time.deltaTime;
        else
            finishStoppedTimer = 0f;
        UpdatePosition();
        if ((finishStoppedTimer >= 0.35f && finishSettleTimer >= 1.6f) || finishSettleTimer >= FinishSettleTimeout)
            FinishRace(finishResult);
    }

    private void UpdatePosition()
    {
        float playerProgress = playerContinuousProgress;
        if (networkMode)
        {
            PruneNetworkCars();
            NetworkPlayerCar localCar = networkCars.Find(car => car.IsOwner);
            if (localCar != null)
                playerProgress = localCar.RaceProgress.Value;
        }
        int position = 1;
        if (networkMode)
        {
            NetworkPlayerCar localCar = networkCars.Find(car => car.IsOwner);
            bool localFinished = localCar != null && localCar.FinishOrder.Value > 0;
            foreach (NetworkPlayerCar car in networkCars)
            {
                if (car.IsOwner)
                    continue;
                bool carFinished = car.FinishOrder.Value > 0;
                bool ahead;
                if (localFinished || carFinished)
                    ahead = carFinished && (!localFinished || car.FinishOrder.Value < localCar.FinishOrder.Value);
                else
                    ahead = car.RaceProgress.Value > playerProgress + 0.0001f;
                if (ahead)
                    position++;
            }
        }
        else
        {
            foreach (AIDriver1912 ai in AI)
                if (ai != null && ai.RaceProgress > playerProgress + 0.0001f)
                    position++;
        }
        CurrentPosition = position;
    }

    public void CollectVehicles(List<VehicleController1912> destination)
    {
        destination.Clear();
        if (Player != null) destination.Add(Player);
        if (networkMode)
        {
            foreach (NetworkPlayerCar car in networkCars)
                if (car != null && car.vehicle != null && car.vehicle != Player) destination.Add(car.vehicle);
        }
        else
        {
            foreach (AIDriver1912 ai in AI)
                if (ai != null && ai.vehicle != null) destination.Add(ai.vehicle);
        }
    }

    internal static float SignedTrackProgress(float nearest)
    {
        return nearest > 0.75f ? nearest - 1f : nearest;
    }

    private void InitializePlayerProgress()
    {
        if (Player == null || TrackBuilder == null || TrackBuilder.Samples.Count == 0)
        {
            playerContinuousProgress = 0f;
            lastPlayerTrackProgress = -1f;
            return;
        }
        float nearest = NearestTrackProgress(Player.transform.position);
        playerContinuousProgress = SignedTrackProgress(nearest);
        lastPlayerTrackProgress = nearest;
        Rigidbody body = Player.GetComponent<Rigidbody>();
        lastPlayerTrackPosition = body != null ? body.position : Player.transform.position;
    }

    private void UpdatePlayerContinuousProgress()
    {
        if (Player == null || TrackBuilder == null || TrackBuilder.Samples.Count == 0)
            return;
        float nearest = NearestTrackProgress(Player.transform.position);
        if (lastPlayerTrackProgress < 0f)
        {
            lastPlayerTrackProgress = nearest;
            return;
        }
        float delta = Mathf.Repeat(nearest - lastPlayerTrackProgress + 0.5f, 1f) - 0.5f;
        float forwardAlignment = Vector3.Dot(Player.transform.forward, TrackBuilder.TangentAt(nearest));
        if (Mathf.Abs(delta) < 0.035f && forwardAlignment > 0.15f)
            playerContinuousProgress += Mathf.Max(0f, delta);
        lastPlayerTrackProgress = nearest;
        Rigidbody body = Player.GetComponent<Rigidbody>();
        lastPlayerTrackPosition = body != null ? body.position : Player.transform.position;
    }

    private static float NearestTrackProgress(Vector3 position)
    {
        TrackBuilder track = Instance != null ? Instance.TrackBuilder : null;
        if (track == null || track.Samples.Count == 0)
            return 0f;
        float bestDistance = float.PositiveInfinity;
        float bestProgress = 0f;
        for (int i = 0; i < track.Samples.Count; i++)
        {
            Vector3 a = track.Samples[i];
            Vector3 b = track.Samples[(i + 1) % track.Samples.Count];
            Vector3 segment = b - a;
            float lengthSquared = segment.sqrMagnitude;
            float t = lengthSquared > 0.0001f ? Mathf.Clamp01(Vector3.Dot(position - a, segment) / lengthSquared) : 0f;
            float candidateDistance = Vector3.SqrMagnitude(position - (a + segment * t));
            if (candidateDistance < bestDistance)
            {
                bestDistance = candidateDistance;
                bestProgress = (i + t) / track.Samples.Count;
            }
        }
        return bestProgress;
    }

    private void UpdateRoadbook()
    {
        if (TrackBuilder == null) return;
        float progress = Mathf.Repeat(playerContinuousProgress, 1f);
        Vector3 current = TrackBuilder.TangentAt(progress);
        Vector3 next = TrackBuilder.TangentAt(progress + 0.035f);
        float angle = Vector3.SignedAngle(current, next, Vector3.up);
        NextInstruction = angle > 18f ? "Поворот направо" : angle < -18f ? "Поворот налево" : "Прямо";
    }

    public void PlayerCheckpoint(int index, VehicleController1912 vehicle = null)
    {
        // Network progress is calculated and replicated by the server for every car.
        if (networkMode)
            return;
        if (vehicle != null)
        {
            float alignment = Vector3.Dot(vehicle.transform.forward, TrackBuilder.TangentAt(index / (float)TrackBuilder.checkpointCount));
            if (alignment < 0.1f)
            {
                HUD?.SetMessage("Неверное направление", 1.2f);
                return;
            }
        }
        int expectedIndex = CheckpointIndex >= TrackBuilder.checkpointCount ? 0 : CheckpointIndex;
        if (State != RaceState.Racing || index != expectedIndex)
            return;
        if (index == 0)
        {
            // Checkpoint 0 is valid only after all intermediate checkpoints and a swept crossing of its plane.
            Vector3 currentPosition = vehicle != null ? vehicle.transform.position : Player.transform.position;
            Rigidbody body = vehicle != null ? vehicle.GetComponent<Rigidbody>() : null;
            if (body != null) currentPosition = body.position;
            if (CheckpointIndex != TrackBuilder.checkpointCount || !CrossedFinishPlane(currentPosition))
                return;
            CompletedLaps++;
            CheckpointIndex = 1;
            int raceLaps = GameManager.Instance.GetRaceLaps();
            if (CompletedLaps >= raceLaps)
            {
                playerContinuousProgress = CompletedLaps;
                BeginFinishSettle(true);
            }
            else
            {
                HUD?.SetMessage($"Круг {CompletedLaps + 1}/{raceLaps}", 2.5f);
            }
            return;
        }
        CheckpointIndex = index + 1;
        HUD?.SetMessage($"Контроль {CheckpointIndex}/{TrackBuilder.checkpointCount}", 1.2f);
    }

    private bool CrossedFinishPlane(Vector3 currentPosition)
    {
        Vector3 planePoint = TrackBuilder.PointAt(0f);
        Vector3 planeTangent = TrackBuilder.TangentAt(0f);
        if (planeTangent.sqrMagnitude < 0.0001f)
            return false;
        planeTangent.Normalize();
        float previousSide = Vector3.Dot(lastPlayerTrackPosition - planePoint, planeTangent);
        float currentSide = Vector3.Dot(currentPosition - planePoint, planeTangent);
        if (!(previousSide <= 0f && currentSide > 0f) || Vector3.Dot(Player.transform.forward, planeTangent) <= 0.1f)
            return false;
        float denominator = currentSide - previousSide;
        float t = denominator > 0.00001f ? Mathf.Clamp01(-previousSide / denominator) : 1f;
        Vector3 crossing = Vector3.Lerp(lastPlayerTrackPosition, currentPosition, t);
        Vector3 offset = crossing - planePoint;
        float lateral = Vector3.Dot(offset, TrackBuilder.RightAt(0f));
        float height = Vector3.Dot(offset, Vector3.Cross(planeTangent, TrackBuilder.RightAt(0f)).normalized);
        return Mathf.Abs(lateral) <= TrackData.roadWidth * 0.5f + 0.75f && Mathf.Abs(height) <= 3f;
    }

    public const float RepairPrice = 50f;

    /// <summary>The very first race of a fresh profile always has free roadside repairs.</summary>
    public bool FirstRaceFreeRepairs => !networkMode && Profile != null && Profile.racesStarted <= 1;

    /// <summary>True when the current repair costs nothing.</summary>
    public bool IsRepairFree
    {
        get
        {
            if (networkMode || Profile == null)
                return false;
            // A broke driver never gets stuck with a burnt engine on his very first repair.
            if (FirstRaceFreeRepairs || (Profile.repairs == 0 && Profile.credits < RepairPrice))
                return true;
            return false;
        }
    }

    public string RepairLabel => IsRepairFree ? "Ремонт · бесплатно" : $"Ремонт · {RepairPrice:F0}";

    private ProfileData Profile => GameManager.Instance != null ? GameManager.Instance.Profile : null;
    private bool repairInProgress;
    private bool engineFailureAnnounced;

    public void PlayerRepair()
    {
        if (networkMode)
        {
            HUD?.SetMessage("Ремонт недоступен в сетевой гонке", 2f);
            return;
        }
        if (Player == null || repairInProgress || State != RaceState.Racing)
            return;
        bool needed = Player.engineBlown || Player.damage >= 1f || Player.temperature >= Player.heatWarningTemperature;
        if (!needed)
        {
            HUD?.SetMessage("Ремонт не требуется", 2f);
            return;
        }
        if (Player.PlanarSpeedMps > 3f)
        {
            HUD?.SetMessage("Остановитесь на обочине для ремонта", 2.5f);
            return;
        }
        bool free = IsRepairFree;
        if (!free && (Profile == null || Profile.credits < RepairPrice))
        {
            HUD?.SetMessage($"Не хватает на ремонт · нужно {RepairPrice:F0} ₽", 2.5f);
            return;
        }
        StartCoroutine(RepairSequence(free));
    }

    private IEnumerator RepairSequence(bool free)
    {
        repairInProgress = true;
        if (!free && Profile != null)
            Profile.credits = Mathf.Max(0f, Profile.credits - RepairPrice);

        Player.SetInput(default);
        VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
        if (playerInput != null) playerInput.enabled = false;

        Rigidbody body = Player.GetComponent<Rigidbody>();
        bool wasKinematic = body == null || body.isKinematic;
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }

        Camera viewCamera = Camera.main;
        CameraController1912 cameraController = viewCamera != null ? viewCamera.GetComponent<CameraController1912>() : null;
        Vector3 cameraStart = viewCamera != null ? viewCamera.transform.position : Vector3.zero;
        Quaternion cameraStartRotation = viewCamera != null ? viewCamera.transform.rotation : Quaternion.identity;
        if (cameraController != null)
            cameraController.enabled = false;

        EngineRepairStance stance = EngineRepairStance.Begin(Player);
        Vector3 vehicleForward = Player.transform.forward;
        Vector3 vehicleRight = Player.transform.right;
        Vector3 focus;
        Vector3 cameraEnd;
        if (stance != null && stance.HasDriver)
        {
            HUD?.SetMessage("Водитель выходит из машины и открывает капот...", 2.6f);
            focus = stance.WorkPoint + Vector3.up * 0.25f;
            cameraEnd = stance.StandPoint - vehicleForward * 3.2f - vehicleRight * 1.9f + Vector3.up * 2.35f;
        }
        else
        {
            HUD?.SetMessage("Водитель открывает капот...", 2.6f);
            focus = Player.transform.position + vehicleForward * 1.4f + Vector3.up * 1.1f;
            cameraEnd = Player.transform.position + vehicleForward * 1.1f - vehicleRight * 1.6f + Vector3.up * 1.6f;
        }

        float blendTimer = 0f;
        const float blendDuration = 1.2f;
        while (blendTimer < blendDuration)
        {
            blendTimer += Time.deltaTime;
            if (viewCamera != null)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blendTimer / blendDuration));
                Vector3 lookAt = Vector3.Lerp(cameraStart + vehicleForward * 6f + Vector3.up * 1.2f, focus, t);
                viewCamera.transform.position = Vector3.Lerp(cameraStart, cameraEnd, t);
                viewCamera.transform.rotation = Quaternion.Slerp(cameraStartRotation,
                    Quaternion.LookRotation(lookAt - viewCamera.transform.position, Vector3.up), t);
            }
            yield return null;
        }

        HUD?.SetMessage("Ремонт двигателя и ходовой...", 3f);
        yield return new WaitForSeconds(2.4f);
        HUD?.SetMessage(Player.engineBlown ? "Меняем прокладку и чистим радиатор..." : "Подтягиваем двигатель и ходовую...", 2.6f);
        yield return new WaitForSeconds(2.4f);
        HUD?.SetMessage("Заливаем масло и воду...", 2f);
        yield return new WaitForSeconds(1.4f);

        Player.Repair(80f);
        Player.StartEngineImmediately();
        if (Profile != null)
        {
            Profile.repairs++;
            if (free)
                HUD?.SetMessage("Ремонт бесплатный · первая гонка", 2.2f);
        }
        GameManager.Instance.Save();

        if (stance != null && stance.HasDriver)
        {
            HUD?.SetMessage("Водитель закрывает капот и садится за руль", 2.2f);
            stance.Release();
        }
        HUD?.SetMessage("Ремонт завершён · можно ехать", 2.4f);

        float returnTimer = 0f;
        const float returnDuration = 1.1f;
        while (returnTimer < returnDuration)
        {
            returnTimer += Time.deltaTime;
            if (viewCamera != null)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(returnTimer / returnDuration));
                viewCamera.transform.position = Vector3.Lerp(cameraEnd, cameraStart, t);
                viewCamera.transform.rotation = Quaternion.Slerp(
                    Quaternion.LookRotation(focus - cameraEnd, Vector3.up), cameraStartRotation, t);
            }
            yield return null;
        }

        if (cameraController != null)
        {
            cameraController.enabled = true;
            if (viewCamera != null)
            {
                viewCamera.transform.SetPositionAndRotation(cameraStart, cameraStartRotation);
                cameraController.SnapToVehicle();
            }
        }
        if (body != null && !wasKinematic)
        {
            body.isKinematic = false;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }
        if (playerInput != null) playerInput.enabled = true;
        repairInProgress = false;
    }

    public void Pause()
    {
        if (networkSessionEnded || State == RaceState.Finished)
            return;
        PauseMenuUI.Show(this);
    }

    /// <summary>
    /// Stops a failed network session without awarding results. NetworkManager remains
    /// responsible for despawning stale objects; this method only stops local control
    /// and authoritative simulation before the session UI returns to MainMenu.
    /// </summary>
    public void AbortNetworkRace(string reason)
    {
        if (networkSessionEnded)
            return;
        networkSessionEnded = true;
        State = RaceState.Finished;
        Time.timeScale = 1f;
        StopAllCoroutines();
        if (Player != null)
        {
            Player.SetInput(default);
            VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
            if (playerInput != null) playerInput.enabled = false;
        }
        foreach (NetworkPlayerCar car in networkCars)
        {
            if (car == null) continue;
            VehicleInput1912 carInput = car.GetComponent<VehicleInput1912>();
            if (carInput != null) carInput.enabled = false;
            car.vehicle?.SetInput(default);
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                car.SetGridPhase(true);
        }
        releasedNetworkCars.Clear();
        HUD?.SetMessage(string.IsNullOrWhiteSpace(reason) ? "Сетевое соединение потеряно." : reason, 10f);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        networkSessionEnded = true;
        if (Player != null)
        {
            Player.SetInput(default);
            VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
            if (playerInput != null) playerInput.enabled = false;
        }
        networkCars.Clear();
        releasedNetworkCars.Clear();
        AI.Clear();
    }

    private void FinishRace(bool finished)
    {
        if (State == RaceState.Finished || Player == null)
            return;
        PlayerFinished = finished;
        PlayerWon = finished && CurrentPosition == 1;
        State = RaceState.Finished;
        Reward = finished ? TrackData.reward + Mathf.Max(0, 6 - CurrentPosition) * 75 : 0;
        if (finished && DriftTracker != null)
            Reward += Mathf.RoundToInt(DriftTracker.TotalScore * 0.05f);
        GameManager.Instance.Profile.credits += Reward;
        GameManager.Instance.Profile.racesFinished++;
        if (PlayerWon)
        {
            GameManager.Instance.Profile.racesWon++;
            AchievementSystem.Instance.Unlock("winner");
        }
        if (finished)
            AchievementSystem.Instance.Unlock("first_finish");
        BestTimeRecord best = GameManager.Instance.Profile.bestTimes.Find(x => x.trackId == TrackData.id);
        if (finished && (best == null || Elapsed < best.seconds))
        {
            if (best == null)
            {
                best = new BestTimeRecord { trackId = TrackData.id };
                GameManager.Instance.Profile.bestTimes.Add(best);
            }
            best.seconds = Elapsed;
        }
        if (finished && TrackData.id == "alps_pass")
            AchievementSystem.Instance.Unlock("alps");
        if (finished && TrackData.id == "monaco_finish")
            AchievementSystem.Instance.Unlock("monaco");
        if (finished)
            GameManager.Instance.RegisterTrackCompletion(TrackData.id);
        else
            GameManager.Instance.Save();
        Player.SetInput(new VehicleController1912.VehicleInput());
        VehicleInput1912 playerInput = Player.GetComponent<VehicleInput1912>();
        if (playerInput != null) playerInput.enabled = false;
        if (networkMode)
        {
            NetworkPlayerCar localCar = networkCars.Find(car => car != null && car.IsOwner);
            if (localCar != null) localCar.StopAtFinish();
        }
        else
        {
            Player.SetSimulationEnabled(false);
            Rigidbody body = Player.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }
        StartCoroutine(ShowResults());
    }

    private IEnumerator ShowResults()
    {
        yield return new WaitForSeconds(1.5f);
        ResultsUI.Show(this);
    }

    public void SetDriftScore(int score)
    {
        DriftScore = Mathf.Max(0, score);
    }

    public void ReturnToMenu()
    {
        Time.timeScale = 1f;
        LanSessionController session = LanSessionController.Instance;
        if (session != null && (session.Network.IsListening || session.IsSessionEnding))
            session.ShutdownSession();
        else
            SceneManager.LoadScene("MainMenu");
    }
}
