using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// Server-authoritative vehicle: every car is simulated on the server and replicated by
/// NetworkRigidbody. Owners only sample/send controls; they never write transforms or velocities.
/// There is deliberately no client-side vehicle prediction, so owner input has network latency.
/// </summary>
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(Rigidbody))]
public class NetworkPlayerCar : NetworkBehaviour
{
    [Serializable]
    public struct NetworkDriveInput : INetworkSerializable
    {
        public float Throttle;
        public float Brake;
        public float Steer;
        public float Clutch;
        public float Handbrake;
        public bool Boost;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Throttle);
            serializer.SerializeValue(ref Brake);
            serializer.SerializeValue(ref Steer);
            serializer.SerializeValue(ref Clutch);
            serializer.SerializeValue(ref Handbrake);
            serializer.SerializeValue(ref Boost);
        }
    }

    /// <summary>
    /// Discrete owner commands travel on a reliable, ordered RPC channel. Their local
    /// sequence numbers let the server discard duplicates and out-of-order packets.
    /// </summary>
    [Serializable]
    public struct VehicleNetworkAction : INetworkSerializable
    {
        public int ShiftRequestId;
        public int RequestedGear;
        public int StartRequestId;
        public int ResetRequestId;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ShiftRequestId);
            serializer.SerializeValue(ref RequestedGear);
            serializer.SerializeValue(ref StartRequestId);
            serializer.SerializeValue(ref ResetRequestId);
        }
    }

    [Serializable]
    public struct VehicleNetworkState : INetworkSerializable
    {
        public int Gear;
        public bool EngineRunning;
        public float Rpm;
        public float Throttle;
        public float Steer;
        public float Fuel;
        public float Temperature;
        public float Damage;
        public float Distance;
        public int RequestedGear;
        public float BoostCharge;
        public bool BoostActive;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Gear);
            serializer.SerializeValue(ref EngineRunning);
            serializer.SerializeValue(ref Rpm);
            serializer.SerializeValue(ref Throttle);
            serializer.SerializeValue(ref Steer);
            serializer.SerializeValue(ref Fuel);
            serializer.SerializeValue(ref Temperature);
            serializer.SerializeValue(ref Damage);
            serializer.SerializeValue(ref Distance);
            serializer.SerializeValue(ref RequestedGear);
            serializer.SerializeValue(ref BoostCharge);
            serializer.SerializeValue(ref BoostActive);
        }
    }

    public VehicleController1912 vehicle;
    public VehicleInput1912 input;
    public EngineAudio1912 engineAudio;
    public CameraController1912 cameraController;
    public NetworkVariable<int> GridSlot = new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<float> RaceProgress = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int> CheckpointIndex = new NetworkVariable<int>(1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int> CompletedLaps = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<bool> Finished = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    // Zero means unfinished; positive values are unique, server-assigned finish places.
    public NetworkVariable<int> FinishOrder = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<bool> FinishSettled = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<bool> DidNotFinish = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<VehicleNetworkState> State = new NetworkVariable<VehicleNetworkState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<FixedString32Bytes> DisplayName = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes("Гонщик"), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<bool> NetworkNitroInstalled = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<FixedString32Bytes> NetworkWheelId = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes("stock"), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Rigidbody body;
    private NetworkTransform networkTransform;
    private NetworkRigidbody networkRigidbody;
    private NetworkDriveInput serverInput;
    private double lastInputServerTime;
    private int processedShiftRequest;
    private int processedStartRequest;
    private int processedResetRequest;
    private int submittedShiftRequest;
    private int submittedStartRequest;
    private int submittedResetRequest;
    private float localOwnerThrottle = -1f;
    private float replicatedThrottle = -1f;
    private float lastStateLocalTime = -1f;
    private float nextDiagnosticsTime;
    private ulong inputPacketsSent;
    private ulong inputPacketsReceived;
    private bool stateSubscribed;
    private bool nitroSubscribed;
    private bool wheelSubscribed;
    private int nextCheckpoint = 1;
    private bool displayNameResolved;
    private float continuousProgress;
    private float lastTrackProgress = -1f;
    private Vector3 lastTrackPosition;
    private int nearestTrackSegmentHint = -1;
    private float finishSettleTimer;
    private float finishStoppedTimer;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        vehicle = GetComponent<VehicleController1912>();
        input = GetComponent<VehicleInput1912>();
        engineAudio = GetComponent<EngineAudio1912>();
        networkTransform = GetComponent<NetworkTransform>();
        if (networkTransform == null)
            networkTransform = gameObject.AddComponent<NetworkTransform>();
        networkTransform.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        networkTransform.Interpolate = true;
        networkTransform.SyncScaleX = false;
        networkTransform.SyncScaleY = false;
        networkTransform.SyncScaleZ = false;

        networkRigidbody = GetComponent<NetworkRigidbody>();
        if (networkRigidbody == null)
            networkRigidbody = gameObject.AddComponent<ServerVehicleRigidbody>();
        networkRigidbody.UseRigidBodyForMotion = true;
        networkRigidbody.AutoUpdateKinematicState = false;
        body.isKinematic = true;
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        processedShiftRequest = 0;
        processedStartRequest = 0;
        processedResetRequest = 0;
        lastInputServerTime = 0d;
        localOwnerThrottle = -1f;
        replicatedThrottle = -1f;
        lastStateLocalTime = -1f;
        nextDiagnosticsTime = 0f;
        inputPacketsSent = 0;
        inputPacketsReceived = 0;
        body = GetComponent<Rigidbody>();
        vehicle = GetComponent<VehicleController1912>();
        input = GetComponent<VehicleInput1912>();
        engineAudio = GetComponent<EngineAudio1912>();
        DontDestroyOnLoad(gameObject);
        if (GetComponent<NetworkNameplateUI>() == null)
            gameObject.AddComponent<NetworkNameplateUI>();
        foreach (Collider collider in GetComponentsInChildren<Collider>())
            collider.enabled = true;
        if (vehicle != null)
        {
            vehicle.isPlayer = IsOwner;
            vehicle.SetTransmissionMode(true);
            // Clients keep visuals/state alive, but only the server may simulate forces.
            vehicle.enabled = true;
            vehicle.SetSimulationEnabled(IsServer);
        }
        if (input != null)
            input.enabled = false;
        if (engineAudio != null)
            engineAudio.enabled = IsOwner;
        if (networkRigidbody != null)
            networkRigidbody.SetIsKinematic(true);
        SubscribeToNetworkState();
        OnNitroChanged(false, NetworkNitroInstalled.Value);
        OnWheelChanged(default, NetworkWheelId.Value);
        if (!IsServer)
            OnVehicleStateChanged(default, State.Value);

        if (IsOwner)
        {
            // Spawn-time engine/grid setup is server work, not a pending owner command.
            submittedShiftRequest = vehicle != null ? vehicle.ShiftRequestId : 0;
            submittedStartRequest = vehicle != null ? vehicle.StartRequestId : 0;
            submittedResetRequest = vehicle != null ? vehicle.ResetRequestId : 0;
            if (GameManager.Instance != null)
            {
                string vehicleId = GameManager.Instance.SelectedVehicleId;
                SubmitLoadoutServerRpc(new FixedString32Bytes(GameManager.Instance.GetEquippedWheel(vehicleId)));
            }
            Camera main = Camera.main;
            if (main != null)
            {
                cameraController = main.GetComponent<CameraController1912>();
                if (cameraController == null) cameraController = main.gameObject.AddComponent<CameraController1912>();
                cameraController.vehicle = vehicle;
                cameraController.targetCamera = main;
            }
        }
        if (IsServer)
        {
            ResolveDisplayName();
            SetGridPhase(true);
            if (RaceManager.Instance != null && RaceManager.Instance.TrackBuilder != null)
                InitializeTrackProgress();
        }
        LogDiagnostics();
    }

    private void SubscribeToNetworkState()
    {
        if (!nitroSubscribed)
        {
            NetworkNitroInstalled.OnValueChanged += OnNitroChanged;
            nitroSubscribed = true;
        }
        if (!wheelSubscribed)
        {
            NetworkWheelId.OnValueChanged += OnWheelChanged;
            wheelSubscribed = true;
        }
        if (!IsServer && !stateSubscribed)
        {
            State.OnValueChanged += OnVehicleStateChanged;
            stateSubscribed = true;
        }
    }

    private void UnsubscribeFromNetworkState()
    {
        if (stateSubscribed)
        {
            State.OnValueChanged -= OnVehicleStateChanged;
            stateSubscribed = false;
        }
        if (nitroSubscribed)
        {
            NetworkNitroInstalled.OnValueChanged -= OnNitroChanged;
            nitroSubscribed = false;
        }
        if (wheelSubscribed)
        {
            NetworkWheelId.OnValueChanged -= OnWheelChanged;
            wheelSubscribed = false;
        }
    }

    public override void OnNetworkDespawn()
    {
        UnsubscribeFromNetworkState();
        DisableLocalControl();
        base.OnNetworkDespawn();
    }

    public override void OnDestroy()
    {
        UnsubscribeFromNetworkState();
        DisableLocalControl();
        base.OnDestroy();
    }

    private void DisableLocalControl()
    {
        if (input != null)
            input.enabled = false;
        vehicle?.SetInput(default);
        if (cameraController != null && cameraController.vehicle == vehicle)
            cameraController.vehicle = null;
        if (engineAudio != null)
            engineAudio.enabled = false;
    }

    private void OnVehicleStateChanged(VehicleNetworkState previous, VehicleNetworkState current)
    {
        if (vehicle == null)
            return;
        if (IsOwner)
        {
            // State is visual/telemetry replication only for the owner. In particular,
            // a packet received before this frame's input sample must never erase W,
            // brake/steer, or the locally requested gear.
            VehicleController1912.VehicleInput localControls = input != null
                ? (input.enabled ? input.CurrentInput : default)
                : vehicle.CurrentInput;
            int localRequestedGear = vehicle.RequestedGear;
            vehicle.ApplyNetworkState(current.Gear, current.EngineRunning, current.Rpm, localControls.throttle,
                current.Fuel, current.Temperature, current.Damage, current.Steer, current.Distance,
                localRequestedGear, current.BoostCharge, current.BoostActive);
            vehicle.SetInput(localControls);
        }
        else
        {
            vehicle.ApplyNetworkState(current.Gear, current.EngineRunning, current.Rpm, current.Throttle,
                current.Fuel, current.Temperature, current.Damage, current.Steer, current.Distance,
                current.RequestedGear, current.BoostCharge, current.BoostActive);
        }
        replicatedThrottle = current.Throttle;
        lastStateLocalTime = Time.unscaledTime;
    }

    private void OnNitroChanged(bool previous, bool current)
    {
        vehicle?.SetNitroInstalled(current);
    }

    private void OnWheelChanged(FixedString32Bytes previous, FixedString32Bytes current)
    {
        vehicle?.ApplyWheelDesign(current.ToString());
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitLoadoutServerRpc(FixedString32Bytes wheelId, RpcParams rpcParams = default)
    {
        if (!IsServer || NetworkManager.Singleton == null || rpcParams.Receive.SenderClientId != OwnerClientId)
            return;
        string wheel = wheelId.ToString();
        if (WheelCatalog.Find(wheel) == null)
            wheel = "stock";
        // LAN has no authoritative client profile. Only the host's local profile may grant nitro.
        string vehicleId = GameManager.Instance != null ? GameManager.Instance.SelectedVehicleId : "";
        bool hostNitro = IsOwner && OwnerClientId == NetworkManager.ServerClientId
            && VehicleCatalog.Find(vehicleId) != null && GameManager.Instance.HasNitro(vehicleId);
        NetworkNitroInstalled.Value = hostNitro;
        NetworkWheelId.Value = new FixedString32Bytes(wheel);
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || vehicle == null || NetworkManager.Singleton == null)
            return;
        if (LanSessionController.Instance != null && LanSessionController.Instance.IsSessionEnding)
        {
            if (IsOwner && input != null) input.enabled = false;
            return;
        }
        if (IsServer)
        {
            if (!displayNameResolved)
                ResolveDisplayName();
            if (IsOwner)
            {
                // The host is also an owner: sample the same local input component as a client,
                // but keep simulation and all authoritative state on the server.
                serverInput = ToDriveInput(ReadOwnerControls());
                localOwnerThrottle = serverInput.Throttle;
                ObserveOwnerActions();
            }
            else
            {
                double now = NetworkManager.Singleton.ServerTime.Time;
                if (now - lastInputServerTime > 0.5d)
                    serverInput = default;
            }

            if (!NetworkNitroInstalled.Value)
                serverInput.Boost = false;

            bool raceRunning = IsServerRaceRunning();
            if (DidNotFinish.Value)
            {
                serverInput = default;
            }
            else if (Finished.Value)
            {
                finishSettleTimer += Time.fixedDeltaTime;
                float brake = Mathf.SmoothStep(0f, 1f, (finishSettleTimer - 0.65f) / 1.6f);
                serverInput = new NetworkDriveInput { Brake = brake };
                bool stopped = finishSettleTimer > 1.4f && vehicle.PlanarSpeedMps < 0.12f;
                finishStoppedTimer = stopped ? finishStoppedTimer + Time.fixedDeltaTime : 0f;
                if ((finishStoppedTimer >= 0.35f && finishSettleTimer >= 1.6f) || finishSettleTimer >= 8f)
                    StopAtFinish();
            }
            else if (!raceRunning)
            {
                serverInput = default;
            }
            vehicle.SetInput(ToVehicleInput(serverInput));
            if (raceRunning && !Finished.Value && !DidNotFinish.Value)
                UpdateServerProgress();
            PublishState();
            MaybeLogDiagnostics(raceRunning);
        }
        else if (IsOwner)
        {
            // VehicleInput1912 remains the sole local sampler. Read its fresh sample rather
            // than vehicle.CurrentInput, which may have been touched by replication earlier
            // in this frame. A disabled sampler (pause/countdown/finish) explicitly sends zero.
            VehicleController1912.VehicleInput controls = ReadOwnerControls();
            localOwnerThrottle = controls.throttle;
            SubmitInputServerRpc(ToDriveInput(controls));
            inputPacketsSent++;
            SubmitPendingActions();
            MaybeLogDiagnostics(IsServerRaceRunning());
        }
    }

    private VehicleController1912.VehicleInput ReadOwnerControls()
    {
        return input != null && input.enabled ? input.CurrentInput : default;
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitInputServerRpc(NetworkDriveInput controls, RpcParams rpcParams = default)
    {
        if (!IsServer || rpcParams.Receive.SenderClientId != OwnerClientId || vehicle == null)
            return;
        controls.Throttle = Sanitize01(controls.Throttle);
        controls.Brake = Sanitize01(controls.Brake);
        controls.Steer = Mathf.Clamp(Finite(controls.Steer), -1f, 1f);
        controls.Clutch = Sanitize01(controls.Clutch);
        controls.Handbrake = Sanitize01(controls.Handbrake);
        controls.Boost = controls.Boost && NetworkNitroInstalled.Value;
        serverInput = controls;
        replicatedThrottle = controls.Throttle;
        lastInputServerTime = NetworkManager.Singleton.ServerTime.Time;
        inputPacketsReceived++;
    }

    private void SubmitPendingActions()
    {
        if (vehicle == null)
            return;
        bool changed = vehicle.ShiftRequestId != submittedShiftRequest
            || vehicle.StartRequestId != submittedStartRequest
            || vehicle.ResetRequestId != submittedResetRequest;
        if (!changed)
            return;
        SubmitActionsServerRpc(new VehicleNetworkAction
        {
            ShiftRequestId = vehicle.ShiftRequestId,
            RequestedGear = vehicle.RequestedGear,
            StartRequestId = vehicle.StartRequestId,
            ResetRequestId = vehicle.ResetRequestId
        });
        submittedShiftRequest = vehicle.ShiftRequestId;
        submittedStartRequest = vehicle.StartRequestId;
        submittedResetRequest = vehicle.ResetRequestId;
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitActionsServerRpc(VehicleNetworkAction actions, RpcParams rpcParams = default)
    {
        if (!IsServer || rpcParams.Receive.SenderClientId != OwnerClientId || vehicle == null)
            return;
        actions.RequestedGear = Mathf.Clamp(actions.RequestedGear, -1, 4);
        if (IsNewerRequest(actions.ShiftRequestId, processedShiftRequest))
        {
            if (actions.RequestedGear != vehicle.gear)
                vehicle.ShiftTo(actions.RequestedGear);
            processedShiftRequest = actions.ShiftRequestId;
        }
        if (IsNewerRequest(actions.StartRequestId, processedStartRequest))
        {
            vehicle.TryStartEngine();
            processedStartRequest = actions.StartRequestId;
        }
        if (IsNewerRequest(actions.ResetRequestId, processedResetRequest))
        {
            vehicle.ResetVehicle();
            processedResetRequest = actions.ResetRequestId;
        }
    }

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestRepairServerRpc(RpcParams rpcParams = default)
    {
        if (!IsServer || rpcParams.Receive.SenderClientId != OwnerClientId || vehicle == null)
            return;
        // Paid repair has no trusted billing/profile path in a LAN race. Never apply it here.
        if (RaceManager.Instance == null || !RaceManager.Instance.IsNetworkRace)
            return;
        Debug.LogWarning("[NetworkCar] Платный ремонт недоступен в сетевой гонке; запрос отклонён.", this);
    }

    private void ObserveOwnerActions()
    {
        // VehicleInput1912 already applies these actions on the authoritative host copy.
        // The guards below prevent applying shift/start twice; reset has already happened
        // locally and therefore only advances its de-duplication watermark here.
        if (IsNewerRequest(vehicle.ShiftRequestId, processedShiftRequest))
        {
            if (vehicle.RequestedGear != vehicle.gear)
                vehicle.ShiftTo(vehicle.RequestedGear);
            processedShiftRequest = vehicle.ShiftRequestId;
        }
        if (IsNewerRequest(vehicle.StartRequestId, processedStartRequest))
        {
            vehicle.TryStartEngine();
            processedStartRequest = vehicle.StartRequestId;
        }
        if (IsNewerRequest(vehicle.ResetRequestId, processedResetRequest))
            processedResetRequest = vehicle.ResetRequestId;
    }

    private NetworkDriveInput ToDriveInput(VehicleController1912.VehicleInput controls)
    {
        return new NetworkDriveInput
        {
            Throttle = controls.throttle,
            Brake = controls.brake,
            Steer = controls.steer,
            Clutch = controls.clutch,
            Handbrake = controls.handbrake,
            Boost = controls.boost
        };
    }

    private void MaybeLogDiagnostics(bool raceRunning)
    {
        if (raceRunning)
            LogDiagnostics();
    }

    private void LogDiagnostics()
    {
        if (!IsSpawned || vehicle == null || Time.unscaledTime < nextDiagnosticsTime)
            return;
        nextDiagnosticsTime = Time.unscaledTime + 3f;
        double inputAge = IsServer && !IsOwner && lastInputServerTime > 0d
            ? Math.Max(0d, NetworkManager.Singleton.ServerTime.Time - lastInputServerTime)
            : 0d;
        float stateAge = lastStateLocalTime >= 0f ? Mathf.Max(0f, Time.unscaledTime - lastStateLocalTime) : -1f;
        string role = IsServer ? (IsOwner ? "host/owner" : "server/proxy") : (IsOwner ? "client/owner" : "client/proxy");
        Debug.Log($"[NetworkCar] owner={OwnerClientId} role={role} localThrottle={localOwnerThrottle:F2} serverThrottle={replicatedThrottle:F2} speed={vehicle.PlanarSpeedMps:F2} inputAge={inputAge:F2}s stateAge={stateAge:F2}s sent={inputPacketsSent} received={inputPacketsReceived}", this);
    }

    private static bool IsNewerRequest(int current, int previous)
    {
        uint serialDifference = unchecked((uint)(current - previous));
        return serialDifference != 0u && serialDifference < 0x80000000u;
    }

    private static VehicleController1912.VehicleInput ToVehicleInput(NetworkDriveInput controls)
    {
        return new VehicleController1912.VehicleInput
        {
            throttle = controls.Throttle,
            brake = controls.Brake,
            steer = controls.Steer,
            clutch = controls.Clutch,
            handbrake = controls.Handbrake,
            boost = controls.Boost
        };
    }

    private static float Finite(float value)
    {
        return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
    }

    private static float Sanitize01(float value) => Mathf.Clamp01(Finite(value));

    private void ResolveDisplayName()
    {
        if (!IsServer || displayNameResolved)
            return;
        string name = IsOwner && GameManager.Instance != null
            ? GameManager.Instance.Profile.playerName
            : $"Гонщик {OwnerClientId + 1}";
        if (LobbyManager.Instance != null)
        {
            foreach (LobbyEntry entry in LobbyManager.Instance.Entries)
            {
                if (entry.ClientId == OwnerClientId)
                {
                    DisplayName.Value = new FixedString32Bytes(LobbyManager.SanitizeName(entry.Name.ToString()));
                    displayNameResolved = true;
                    return;
                }
            }
        }
        if (IsOwner && GameManager.Instance != null)
        {
            DisplayName.Value = new FixedString32Bytes(LobbyManager.SanitizeName(GameManager.Instance.Profile.playerName));
            displayNameResolved = true;
            return;
        }
        if (LobbyManager.Instance == null)
            return;
        DisplayName.Value = new FixedString32Bytes(LobbyManager.SanitizeName(name));
    }

    public void PlaceOnGrid(int slot)
    {
        if (!IsServer || RaceManager.Instance == null || RaceManager.Instance.TrackBuilder == null)
            return;
        GridSlot.Value = Mathf.Max(0, slot);
        TrackBuilder track = RaceManager.Instance.TrackBuilder;
        track.GridPose(slot, out Vector3 position, out Quaternion rotation);
        if (vehicle != null) vehicle.StartEngineImmediately();
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        SetGridPhase(true);
        networkRigidbody.SetPosition(position);
        networkRigidbody.SetRotation(rotation);
        transform.SetPositionAndRotation(position, rotation);
        networkTransform.Teleport(position, rotation, transform.lossyScale);
        nextCheckpoint = 1;
        InitializeTrackProgress();
        CheckpointIndex.Value = 1;
        CompletedLaps.Value = 0;
        Finished.Value = false;
        FinishOrder.Value = 0;
        FinishSettled.Value = false;
        DidNotFinish.Value = false;
        finishSettleTimer = 0f;
        finishStoppedTimer = 0f;
    }

    private void InitializeTrackProgress()
    {
        float nearest = NearestTrackProgress(body.position);
        continuousProgress = RaceManager.SignedTrackProgress(nearest);
        lastTrackProgress = nearest;
        lastTrackPosition = body.position;
        nearestTrackSegmentHint = -1;
        RaceProgress.Value = continuousProgress;
    }

    public void MarkServerDnf()
    {
        if (!IsServer || vehicle == null || DidNotFinish.Value || FinishOrder.Value > 0)
            return;
        DidNotFinish.Value = true;
        StopAtFinish();
    }

    public void StopAtFinish()
    {
        if (!IsServer || vehicle == null || FinishSettled.Value) return;
        serverInput = default;
        vehicle.SetInput(default);
        vehicle.SetSimulationEnabled(false);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        networkRigidbody.SetIsKinematic(true);
        body.isKinematic = true;
        FinishSettled.Value = true;
    }

    public void SetGridPhase(bool locked)
    {
        if (!IsServer)
            return;
        if (vehicle != null)
            vehicle.SetSimulationEnabled(!locked);
        networkRigidbody.SetIsKinematic(locked);
        if (locked)
        {
            serverInput = default;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        else
        {
            serverInput = default;
            body.WakeUp();
        }
    }

    private bool IsServerRaceRunning()
    {
        if (RaceManager.Instance == null || NetworkManager.Singleton == null)
            return false;
        if (LobbyManager.Instance != null)
        {
            double start = LobbyManager.Instance.RaceStartServerTime.Value;
            return start > 0d && NetworkManager.Singleton.ServerTime.Time >= start;
        }
        return RaceManager.Instance.State == RaceManager.RaceState.Racing;
    }

    private void UpdateServerProgress()
    {
        RaceManager race = RaceManager.Instance;
        TrackBuilder track = race != null ? race.TrackBuilder : null;
        if (track == null || track.Samples.Count == 0)
            return;
        if (lastTrackProgress < 0f)
            InitializeTrackProgress();
        int checkpointCount = Mathf.Max(1, track.checkpointCount);
        int targetIndex = nextCheckpoint >= checkpointCount ? 0 : nextCheckpoint;
        bool checkpointReached;
        if (targetIndex == 0)
        {
            // The grid is behind this plane. A spherical checkpoint would finish cars before the line.
            checkpointReached = CrossedStartPlane(track, out _);
        }
        else
        {
            Vector3 target = track.PointAt(targetIndex / (float)checkpointCount);
            Vector3 offset = body.position - target;
            offset.y = 0f;
            float checkpointRadius = Mathf.Max(3.5f, track.track.roadWidth * 0.55f);
            float alignment = Vector3.Dot(body.transform.forward, track.TangentAt(targetIndex / (float)checkpointCount));
            checkpointReached = offset.sqrMagnitude <= checkpointRadius * checkpointRadius && alignment > 0.1f;
        }

        if (checkpointReached)
        {
            if (targetIndex == 0)
            {
                CompletedLaps.Value++;
                nextCheckpoint = 1;
            }
            else if (targetIndex == checkpointCount - 1)
            {
                nextCheckpoint = checkpointCount;
            }
            else
            {
                nextCheckpoint = targetIndex + 1;
            }
            CheckpointIndex.Value = nextCheckpoint;
            int raceLaps = GameManager.Instance != null
                ? GameManager.Instance.GetRaceLaps()
                : LobbyManager.Instance != null ? LobbyManager.Instance.RaceLaps.Value : 1;
            if (targetIndex == 0 && CompletedLaps.Value >= Mathf.Max(1, raceLaps) && !Finished.Value)
            {
                int finishOrder = race.RegisterNetworkFinish(this);
                if (finishOrder > 0)
                {
                    // Publish the order first; the server brakes the car through the arch before final fixation.
                    Finished.Value = true;
                    finishSettleTimer = 0f;
                    finishStoppedTimer = 0f;
                }
            }
        }

        UpdateContinuousProgress();
        // Keep the measured progress intact; FinishOrder, not a clamped lap value, decides finished places.
        RaceProgress.Value = continuousProgress;
    }

    private bool CrossedStartPlane(TrackBuilder track, out Vector3 crossingPoint)
    {
        crossingPoint = body.position;
        Vector3 planePoint = track.PointAt(0f);
        Vector3 planeTangent = track.TangentAt(0f);
        if (planeTangent.sqrMagnitude < 0.0001f)
            return false;
        planeTangent.Normalize();
        float previousSide = Vector3.Dot(lastTrackPosition - planePoint, planeTangent);
        float currentSide = Vector3.Dot(body.position - planePoint, planeTangent);
        if (!(previousSide <= 0f && currentSide > 0f) || Vector3.Dot(body.transform.forward, planeTangent) <= 0.1f)
            return false;

        float denominator = currentSide - previousSide;
        float t = denominator > 0.00001f ? Mathf.Clamp01(-previousSide / denominator) : 1f;
        crossingPoint = Vector3.Lerp(lastTrackPosition, body.position, t);
        Vector3 right = track.RightAt(0f);
        Vector3 planeUp = Vector3.Cross(planeTangent, right).normalized;
        Vector3 crossingOffset = crossingPoint - planePoint;
        float lateral = Vector3.Dot(crossingOffset, right);
        float height = Vector3.Dot(crossingOffset, planeUp);
        return Mathf.Abs(lateral) <= track.track.roadWidth * 0.5f + 0.75f && Mathf.Abs(height) <= 3f;
    }

    private void UpdateContinuousProgress()
    {
        float nearest = NearestTrackProgress(body.position);
        if (lastTrackProgress < 0f)
        {
            lastTrackProgress = nearest;
            lastTrackPosition = body.position;
            return;
        }
        float delta = Mathf.Repeat(nearest - lastTrackProgress + 0.5f, 1f) - 0.5f;
        TrackBuilder track = RaceManager.Instance.TrackBuilder;
        float alignment = Vector3.Dot(body.transform.forward, track.TangentAt(nearest));
        if (Mathf.Abs(delta) < 0.035f && alignment > 0.15f)
            continuousProgress += Mathf.Max(0f, delta);
        lastTrackProgress = nearest;
        lastTrackPosition = body.position;
    }

    private float NearestTrackProgress(Vector3 position)
    {
        List<Vector3> samples = RaceManager.Instance.TrackBuilder.Samples;
        int count = samples.Count;
        float bestSquared = float.PositiveInfinity;
        float bestProgress = 0f;
        if (nearestTrackSegmentHint >= 0)
        {
            for (int offset = -12; offset <= 12; offset++)
                EvaluateTrackSegment((nearestTrackSegmentHint + offset + count) % count, position, samples,
                    ref bestSquared, ref bestProgress);
        }
        if (nearestTrackSegmentHint < 0 || bestSquared > 400f)
        {
            nearestTrackSegmentHint = -1;
            bestSquared = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                EvaluateTrackSegment(i, position, samples, ref bestSquared, ref bestProgress);
        }
        return bestProgress;
    }

    private void EvaluateTrackSegment(int index, Vector3 position, List<Vector3> samples,
        ref float bestSquared, ref float bestProgress)
    {
        Vector3 a = samples[index];
        Vector3 b = samples[(index + 1) % samples.Count];
        Vector3 segment = b - a;
        float lengthSquared = segment.sqrMagnitude;
        float t = lengthSquared > 0.0001f ? Mathf.Clamp01(Vector3.Dot(position - a, segment) / lengthSquared) : 0f;
        float candidateSquared = Vector3.SqrMagnitude(position - (a + segment * t));
        if (candidateSquared >= bestSquared)
            return;
        bestSquared = candidateSquared;
        bestProgress = (index + t) / samples.Count;
        nearestTrackSegmentHint = index;
    }

    private void PublishState()
    {
        replicatedThrottle = vehicle.Throttle;
        State.Value = new VehicleNetworkState
        {
            Gear = vehicle.gear,
            EngineRunning = vehicle.engineRunning,
            Rpm = vehicle.rpm,
            Throttle = vehicle.Throttle,
            // Keep the existing normalized [-1, 1] wire field, but replicate the angle
            // actually shown on the wheels instead of the unsmoothed control input.
            Steer = Mathf.Clamp(vehicle.SteeringVisualAngle / Mathf.Max(1f, vehicle.maxSteerAngle), -1f, 1f),
            Fuel = vehicle.fuel,
            Temperature = vehicle.temperature,
            Damage = vehicle.damage,
            Distance = vehicle.distanceSinceReset,
            RequestedGear = vehicle.RequestedGear,
            BoostCharge = vehicle.BoostCharge,
            BoostActive = vehicle.BoostActive
        };
    }
}
