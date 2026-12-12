using System;
using System.Collections.Generic;
using System.Reflection;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DummyWar.Multiplayer
{
    internal sealed class NetIdentity : MonoBehaviour
    {
        public int Id;
    }

    [DefaultExecutionOrder(-75)]
    internal sealed class ReplicaUnit : MonoBehaviour
    {
        public const int DrawnArmBoneCount = 6;

        // Target lead used until a snapshot cadence has been measured. Replicated
        // parts otherwise extrapolate by the time since Apply plus half an interval.
        public const float ExtrapolationSeconds = 0.05f;

        private const int RightDrawnHand = 5;
        private const float MaxExtrapolationSeconds = 0.12f;
        private const float MaxExtrapolationDistance = 1.5f;
        private const float MaxExtrapolationSpeed = 8f;
        private const float SnapDistance = 3f;
        private const float LocalEaseSpeed = 30f;
        private const float RemoteEaseSpeed = 19f;
        private const float DeadEaseSpeed = 35f;
        private const float VelocityBlend = 0.5f;
        private const float StopVelocitySqr = 0.01f;
        private const float MinVelocityElapsed = 0.005f;
        private const float MaxVelocityElapsed = 0.35f;
        private const float MinSnapshotInterval = 1f / 60f;
        private const float MaxSnapshotInterval = 0.25f;
        private const float SnapshotIntervalBlend = 0.2f;
        private const float MaxRotationDelta = 120f;
        private const float MaxRotationLead = 30f;
        private const float RotationSnapAngle = 140f;

        public int NetId;
        public CombatBrain Brain;
        public bool LocalControl => localControl;

        private static readonly PropertyInfo PhaseProperty = typeof(ArenaTarget).GetProperty(nameof(ArenaTarget.Phase));
        private static readonly PropertyInfo HeldProperty = typeof(CarriedRifle).GetProperty(nameof(CarriedRifle.Held));
        private static readonly PropertyInfo StowedProperty = typeof(CarriedRifle).GetProperty(nameof(CarriedRifle.Stowed));
        private RagdollBody body;
        private List<HitZone> parts = new List<HitZone>();
        private Vector3[] partPos = new Vector3[0];
        private Quaternion[] partRot = new Quaternion[0];
        private Vector3[] partVelocity = new Vector3[0];
        private Quaternion[] partRotationDelta = new Quaternion[0];
        private bool[] partSet = new bool[0];
        private float lastApplyTime;
        private float lastApplySpan;
        private float snapshotInterval;
        private CarriedRifle[] rifles = new CarriedRifle[4];
        private Vector3[] riflePos = new Vector3[4];
        private Quaternion[] rifleRot = new Quaternion[4];
        private bool[] rifleSet = new bool[4];
        private readonly Vector3[] gripPosition = new Vector3[4];
        private readonly Quaternion[] gripRotation = new Quaternion[4];
        private readonly bool[] gripSet = new bool[4];
        private readonly Transform[] drawnArms = new Transform[DrawnArmBoneCount];
        private PartState[] hostArmPose;
        private bool appliedHostArmPose;
        private bool reportedHostGripTest;
        private bool primed;
        private bool dead;
        private bool localControl;
        private ActiveRagdollPhase lastPhase;
        private bool phaseKnown;
        private ReplicaWounds wounds;
        private bool wasDowned;
        private int rightHandIndex = -1;

        private int lastVehicleId = -1;
        private int lastVehicleSeat = -1;
        private int lastRideStage;
        private ReplicaVehicle riderVehicleReplica;

        public void Init(CombatBrain brain)
        {
            Brain = brain;
            body = brain != null && brain.Body != null ? brain.Body.Body : null;
            parts = body != null && body.Parts != null ? body.Parts : new List<HitZone>();
            if (body != null && body.Hands != null && body.Hands.Length > 1)
                rightHandIndex = parts.IndexOf(body.Hands[1]);
            partPos = new Vector3[parts.Count];
            partRot = new Quaternion[parts.Count];
            partVelocity = new Vector3[parts.Count];
            partRotationDelta = new Quaternion[parts.Count];
            for (int i = 0; i < partRotationDelta.Length; i++)
                partRotationDelta[i] = Quaternion.identity;
            partSet = new bool[parts.Count];
            lastApplyTime = Time.unscaledTime;
            lastApplySpan = 0f;
            snapshotInterval = 0f;
            phaseKnown = false;
            primed = false;
            Freeze();
            FreezeRifles();
            wounds = new ReplicaWounds(brain.Body, parts);
        }

        private void Freeze()
        {
            if (Brain != null)
            {
                Brain.enabled = false;
                Brain.PlayerControlled = false;
            }
            if (Brain != null && Brain.Body != null)
            {
                Brain.Body.enabled = false;
            }
            Disable<ActiveBody>();
            Disable<WoundBleeding>();
            Disable<FleshDamage>();
            for (int i = 0; i < parts.Count; i++)
            {
                HitZone part = parts[i];
                if (part == null || part.Body == null)
                {
                    continue;
                }
                part.Body.velocity = Vector3.zero;
                part.Body.angularVelocity = Vector3.zero;
                part.Body.isKinematic = true;
                // Keep hit zones queryable for the native spectator selector and reticle.
                part.Body.detectCollisions = part.Shape != null;
                part.Body.interpolation = RigidbodyInterpolation.None;
                Collider[] cols = part.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && ShotQuery.ZoneOf(cols[c]) == null)
                    {
                        cols[c].enabled = false;
                    }
                }
            }
            Rigidbody rootBody = GetComponent<Rigidbody>();
            if (rootBody != null)
            {
                rootBody.isKinematic = true;
                rootBody.detectCollisions = false;
            }
        }

        private void Disable<T>() where T : Behaviour
        {
            T[] list = GetComponentsInChildren<T>(true);
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null)
                {
                    list[i].enabled = false;
                }
            }
        }

        private void FreezeRifles()
        {
            if (Brain == null)
            {
                return;
            }
            rifles[0] = Brain.Primary;
            rifles[1] = Brain.Sidearm;
            rifles[2] = Brain.Shotgun;
            rifles[3] = Brain.Launcher;
            foreach (CarriedRifle rifle in rifles) FreezeRifle(rifle);
        }

        private static void FreezeRifle(CarriedRifle rifle)
        {
            if (!rifle) return;
            rifle.enabled = false;
            Rigidbody rb = rifle.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.detectCollisions = false;
                rb.interpolation = RigidbodyInterpolation.None;
            }
            foreach (Collider collider in rifle.GetComponentsInChildren<Collider>(true))
            {
                if (collider != null) collider.enabled = false;
            }
        }

        public void SetLocalControl(bool on)
        {
            if (localControl == on) return;
            ResetMotion();
            if (on)
            {
                hostArmPose = null;
                RenderHostArmPose(1f);
                Array.Clear(gripSet, 0, gripSet.Length);
            }
            localControl = on;
            if (Brain != null) Brain.PlayerControlled = on;
            foreach (CarriedRifle rifle in rifles)
            {
                if (rifle) rifle.enabled = on;
            }
        }

        public void Apply(UnitState state)
        {
            if (state == null || Brain == null) return;

            float now = Time.unscaledTime;
            float elapsed = Mathf.Max(0f, now - lastApplyTime);
            lastApplyTime = now;
            bool changedPose = state.VehicleId != lastVehicleId || state.VehicleSeat != lastVehicleSeat ||
                state.Downed != wasDowned || state.Dead != dead;
            bool changedRideStage = state.RideStage != lastRideStage;
            bool changedPhase = phaseKnown && state.Phase != lastPhase;
            lastPhase = state.Phase;
            phaseKnown = true;
            if (changedPhase || changedRideStage) ResetMotion();
            PartState[] nextArmPose = localControl ? null : state.HostArmPose;
            if ((hostArmPose == null) != (nextArmPose == null))
                Array.Clear(gripSet, 0, gripSet.Length);
            hostArmPose = nextArmPose;
            wasDowned = state.Downed;
            dead = state.Dead;
            ArenaTarget target = Brain.Body;
            if (target != null)
            {
                target.Health = Mathf.Clamp(state.Health, 0f, 100f);
                if (body != null && body.Dead != state.Dead) GameAccess.SetDead(body, state.Dead);
                PhaseProperty?.SetValue(target, state.Phase, null);
                wounds.Apply(state);
            }
            SoldierViewSync.ApplyTreatment(Brain, state.Treatment);
            Brain.Grenades = state.Grenades;
            Brain.Rockets = state.Rockets;
            ApplyVehicleState(state);

            bool stalled = primed && elapsed > MaxVelocityElapsed;
            if (stalled) ResetMotion();
            bool canMeasure = primed && !changedPose && !changedPhase && !changedRideStage && !stalled &&
                elapsed >= MinVelocityElapsed;
            if (canMeasure)
            {
                float sample = Mathf.Clamp(elapsed, MinSnapshotInterval, MaxSnapshotInterval);
                snapshotInterval = snapshotInterval <= MinSnapshotInterval
                    ? sample
                    : Mathf.Lerp(snapshotInterval, sample, SnapshotIntervalBlend);
                lastApplySpan = elapsed;
            }

            int count = Mathf.Min(state.Parts.Count, parts.Count);
            for (int i = 0; i < count; i++)
            {
                PartState part = state.Parts[i];
                Vector3 previousPosition = partPos[i];
                Quaternion previousRotation = partRot[i];
                bool hadTarget = partSet[i];
                partPos[i] = part.Position;
                partRot[i] = part.Rotation;
                partSet[i] = true;
                if (!canMeasure || !hadTarget)
                {
                    // Changed pose/phase already reset motion. A duplicate Apply
                    // in the same frame keeps the previous estimate instead.
                    if (!hadTarget)
                    {
                        partVelocity[i] = Vector3.zero;
                        partRotationDelta[i] = Quaternion.identity;
                    }
                    continue;
                }
                Vector3 step = part.Position - previousPosition;
                if (step.sqrMagnitude > SnapDistance * SnapDistance)
                {
                    // Respawn or other discontinuity: let Update snap instead of
                    // launching the part with a huge implied velocity.
                    partVelocity[i] = Vector3.zero;
                    partRotationDelta[i] = Quaternion.identity;
                    continue;
                }
                // Snapshots are captured on the host's fixed cadence, while Apply
                // runs on render frames. Quantize the arrival gap to whole
                // snapshots so frame aliasing and jitter do not modulate speed.
                float span = elapsed;
                if (snapshotInterval > MinVelocityElapsed)
                {
                    int steps = Mathf.Max(1, Mathf.FloorToInt(elapsed / snapshotInterval + 0.25f));
                    float cadence = steps * snapshotInterval;
                    if (Mathf.Abs(cadence - elapsed) <= snapshotInterval * 0.75f)
                        span = cadence;
                }
                Vector3 instant = step / Mathf.Max(MinVelocityElapsed, span);
                if (instant.sqrMagnitude > MaxExtrapolationSpeed * MaxExtrapolationSpeed)
                    instant = instant.normalized * MaxExtrapolationSpeed;
                partVelocity[i] = instant.sqrMagnitude < StopVelocitySqr
                    ? Vector3.zero
                    : Vector3.Lerp(partVelocity[i], instant, VelocityBlend);
                partRotationDelta[i] = Quaternion.Angle(previousRotation, part.Rotation) <= MaxRotationDelta
                    ? part.Rotation * Quaternion.Inverse(previousRotation)
                    : Quaternion.identity;
            }
            for (int i = count; i < parts.Count; i++)
            {
                // A part missing from this state must not keep dead reckoning.
                partVelocity[i] = Vector3.zero;
                partRotationDelta[i] = Quaternion.identity;
            }

            for (int slot = 0; slot < rifles.Length; slot++)
            {
                rifleSet[slot] = state.HasRifle[slot];
                if (!rifleSet[slot])
                {
                    if (rifles[slot] != null) rifles[slot].gameObject.SetActive(false);
                    continue;
                }
                CarriedRifle rifle = EnsureWeapon(slot, state.WeaponIds[slot], target);
                if (rifle == null)
                {
                    rifleSet[slot] = false;
                    continue;
                }
                if (!rifle.gameObject.activeSelf) rifle.gameObject.SetActive(true);
                byte flags = state.WeaponFlags[slot];
                bool held = (flags & 1) != 0;
                bool stowed = (flags & 2) != 0;
                if (rifle.Held != held) HeldProperty?.SetValue(rifle, held, null);
                if (rifle.Stowed != stowed) StowedProperty?.SetValue(rifle, stowed, null);
                rifle.Holstered = (flags & 4) != 0;
                rifle.enabled = localControl;
                riflePos[slot] = state.Rifles[slot].Position;
                rifleRot[slot] = state.Rifles[slot].Rotation;
            }

            if (target != null)
            {
                int active = state.HeldWeapon;
                CarriedRifle rifle = active >= 0 && active < rifles.Length && rifleSet[active] ? rifles[active] : null;
                target.Rifle = rifle;
                if (rifle != null)
                {
                    rifle.Rounds = state.Rounds;
                    GameAccess.SetReplicaReload(rifle, state.ReloadProgress, state.ReloadDuration);
                    if (state.Spare >= 0 && rifle.Spare.Count != state.Spare)
                    {
                        rifle.Spare.Clear();
                        for (int i = 0; i < state.Spare; i++) rifle.Spare.Add(rifle.Def.Magazine);
                    }
                }
            }
            if (!primed || changedPose)
            {
                Array.Clear(gripSet, 0, gripSet.Length);
                Snap();
            }
        }

        private CarriedRifle EnsureWeapon(int slot, string id, ArenaTarget target)
        {
            CarriedRifle rifle = rifles[slot];
            if (rifle != null && rifle.Def != null && rifle.Def.Id == id) return rifle;
            WeaponDef def = WeaponCatalog.Get(id);
            if (def == null || target == null) return rifle;
            if (!rifle)
            {
                GameObject piece = new GameObject("Replicated weapon");
                piece.transform.SetParent(target.transform, false);
                rifle = piece.AddComponent<CarriedRifle>();
                rifle.Owner = target;
                rifles[slot] = rifle;
                switch (slot)
                {
                    case 0: Brain.Primary = rifle; break;
                    case 1: Brain.Sidearm = rifle; break;
                    case 2: Brain.Shotgun = rifle; break;
                    case 3: Brain.Launcher = rifle; break;
                }
            }
            rifle.SetWeapon(def);
            FreezeRifle(rifle);
            return rifle;
        }

        private void ApplyVehicleState(UnitState state)
        {
            if (!Brain.Body || (state.VehicleId == lastVehicleId && state.VehicleSeat == lastVehicleSeat &&
                state.RideStage == lastRideStage))
            {
                return;
            }
            Vehicle vehicle = null;
            int seat = state.VehicleSeat;
            if (state.VehicleId > 0 &&
                (!MultiplayerManager.Instance.TryGetVehicle(state.VehicleId, out vehicle) ||
                 seat < 0 || seat >= vehicle.Riders.Length))
            {
                return;
            }
            GameAccess.SetVehicle(Brain.Body, vehicle, seat, state.RideStage);
            Brain.CrewOf = vehicle;
            Brain.CrewSeat = seat;
            riderVehicleReplica = vehicle ? vehicle.GetComponent<ReplicaVehicle>() : null;
            lastVehicleId = state.VehicleId;
            lastVehicleSeat = seat;
            lastRideStage = state.RideStage;
        }

        private bool TryPlaceWithVehicle(Transform part, Vector3 position, Quaternion rotation)
        {
            if (!riderVehicleReplica || !riderVehicleReplica.TransformSnapshotPose(ref position, ref rotation))
            {
                return false;
            }
            part.SetPositionAndRotation(position, rotation);
            return true;
        }

        private void Snap()
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (partSet[i] && parts[i] != null)
                {
                    Transform part = parts[i].transform;
                    if (!TryPlaceWithVehicle(part, partPos[i], partRot[i]))
                        part.SetPositionAndRotation(partPos[i], partRot[i]);
                }
            }
            primed = true;
            ResetMotion();
        }

        private void ResetMotion()
        {
            if (partVelocity != null) Array.Clear(partVelocity, 0, partVelocity.Length);
            if (partRotationDelta != null)
            {
                for (int i = 0; i < partRotationDelta.Length; i++)
                    partRotationDelta[i] = Quaternion.identity;
            }
            lastApplySpan = 0f;
        }

        private void Update()
        {
            if (parts == null || parts.Count == 0)
            {
                return;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }
            wounds?.Step(dt);
            float speed = dead ? DeadEaseSpeed : localControl ? LocalEaseSpeed : RemoteEaseSpeed;
            float a = 1f - Mathf.Exp(-dt * speed);
            float elapsed = Mathf.Max(0f, Time.unscaledTime - lastApplyTime);
            float lead = snapshotInterval > MinVelocityElapsed ? 0.5f * snapshotInterval : ExtrapolationSeconds;
            float extrapolation = Mathf.Min(elapsed + lead, MaxExtrapolationSeconds);
            float spinBlend = lastApplySpan > MinVelocityElapsed
                ? Mathf.Max(0f, extrapolation / lastApplySpan)
                : 0f;
            for (int i = 0; i < parts.Count; i++)
            {
                HitZone part = parts[i];
                if (!partSet[i] || part == null)
                {
                    continue;
                }
                Transform t = part.transform;
                Vector3 position = partPos[i];
                Quaternion rotation = partRot[i];
                if (riderVehicleReplica && riderVehicleReplica.TransformSnapshotPose(ref position, ref rotation))
                {
                    // Move the old pose with the chassis before blending the new seat pose.
                    riderVehicleReplica.FollowChassis(t, position, rotation, a);
                    continue;
                }
                Vector3 leadOffset = partVelocity[i] * extrapolation;
                float leadSq = leadOffset.sqrMagnitude;
                if (leadSq > MaxExtrapolationDistance * MaxExtrapolationDistance)
                    leadOffset = leadOffset * (MaxExtrapolationDistance / Mathf.Sqrt(leadSq));
                Vector3 desiredPosition = position + leadOffset;
                Quaternion desiredRotation = rotation;
                if (spinBlend > 0f)
                {
                    partRotationDelta[i].ToAngleAxis(out float spinAngle, out Vector3 spinAxis);
                    float leadAngle = Mathf.Min(spinAngle * spinBlend, MaxRotationLead);
                    if (leadAngle > 0.001f)
                        desiredRotation = Quaternion.AngleAxis(leadAngle, spinAxis) * rotation;
                }
                if ((t.position - desiredPosition).sqrMagnitude > SnapDistance * SnapDistance ||
                    Quaternion.Angle(t.rotation, desiredRotation) > RotationSnapAngle)
                {
                    t.SetPositionAndRotation(desiredPosition, desiredRotation);
                }
                else
                {
                    t.SetPositionAndRotation(
                        Vector3.Lerp(t.position, desiredPosition, a),
                        Quaternion.Slerp(t.rotation, desiredRotation, a));
                }
            }
            RenderHostArmPose(a);
            for (int i = 0; i < 4; i++)
            {
                CarriedRifle rifle = rifles[i];
                if (!rifleSet[i] || rifle == null)
                {
                    gripSet[i] = false;
                    continue;
                }
                // Local weapons use the stock LateUpdate grip, hand settling and recoil.
                if (rifle.enabled && (rifle.Held || rifle.Stowed))
                {
                    gripSet[i] = false;
                    continue;
                }
                Transform t = rifle.transform;
                if (rifle.Held && rightHandIndex >= 0 && partSet[rightHandIndex] && parts[rightHandIndex] != null)
                {
                    // Blend only the sampled grip offset. The rifle always follows the rendered hand.
                    Transform hand = parts[rightHandIndex].transform;
                    Vector3 sampledHandPosition = partPos[rightHandIndex];
                    Quaternion sampledHandRotation = partRot[rightHandIndex];
                    PartState visualHand = hostArmPose?[RightDrawnHand];
                    if (visualHand != null && drawnArms[RightDrawnHand])
                    {
                        hand = drawnArms[RightDrawnHand];
                        sampledHandPosition += sampledHandRotation * visualHand.Position;
                        sampledHandRotation *= visualHand.Rotation;
                    }
                    Quaternion toSampleHand = Quaternion.Inverse(sampledHandRotation);
                    Vector3 offset = toSampleHand * (riflePos[i] - sampledHandPosition);
                    Quaternion orientation = toSampleHand * rifleRot[i];
                    float blend = gripSet[i] ? a : 1f;
                    gripPosition[i] = Vector3.Lerp(gripPosition[i], offset, blend);
                    gripRotation[i] = gripSet[i] ? Quaternion.Slerp(gripRotation[i], orientation, blend) : orientation;
                    gripSet[i] = true;
                    t.SetPositionAndRotation(hand.position + hand.rotation * gripPosition[i], hand.rotation * gripRotation[i]);
                    if (!reportedHostGripTest && Plugin.TestClient && Plugin.TestSoldierView &&
                        visualHand != null && hand == drawnArms[RightDrawnHand] &&
                        (visualHand.Position.sqrMagnitude > 0.0016f ||
                         Quaternion.Angle(visualHand.Rotation, Quaternion.identity) > 15f) &&
                        (hand.InverseTransformPoint(t.position) - offset).sqrMagnitude < 0.0009f &&
                        Quaternion.Angle(Quaternion.Inverse(hand.rotation) * t.rotation, orientation) < 5f)
                    {
                        reportedHostGripTest = true;
                        Plugin.Info("TEST: observer rifle matches the host's animated hand grip");
                    }
                    continue;
                }
                gripSet[i] = false;
                if (TryPlaceWithVehicle(t, riflePos[i], rifleRot[i])) continue;
                if ((t.position - riflePos[i]).sqrMagnitude > 25f)
                {
                    t.SetPositionAndRotation(riflePos[i], rifleRot[i]);
                }
                else
                {
                    t.SetPositionAndRotation(
                        Vector3.Lerp(t.position, riflePos[i], a),
                        Quaternion.Slerp(t.rotation, rifleRot[i], a));
                }
            }
        }

        // The stock weapon solver moves these skin bones while leaving their hit zones in place.
        internal static Transform FindDrawnArmBone(RagdollBody ragdoll, int index)
        {
            int side = index / 3;
            HitZone part = index % 3 == 0 ? ragdoll.UpperArms[side] :
                index % 3 == 1 ? ragdoll.Forearms[side] : ragdoll.Hands[side];
            return part ? part.transform.Find(UniformSkin.DrawnBoneName) : null;
        }

        private void RenderHostArmPose(float blend)
        {
            if (hostArmPose == null && !appliedHostArmPose) return;
            if (hostArmPose == null) blend = 1f;
            for (int i = 0; i < drawnArms.Length; i++)
            {
                Transform bone = drawnArms[i];
                if (!bone)
                {
                    bone = FindDrawnArmBone(body, i);
                    if (!bone) continue;
                    drawnArms[i] = bone;
                }
                PartState pose = hostArmPose?[i];
                bone.SetLocalPositionAndRotation(
                    Vector3.Lerp(bone.localPosition, pose?.Position ?? Vector3.zero, blend),
                    Quaternion.Slerp(bone.localRotation, pose?.Rotation ?? Quaternion.identity, blend));
            }
            appliedHostArmPose = hostArmPose != null;
        }
    }

    [DefaultExecutionOrder(-80)]
    internal sealed class ReplicaVehicle : MonoBehaviour
    {
        public int NetId;
        public Vehicle Vehicle;
        public Vector3 Velocity { get; private set; }
        public float Speed => Vector3.Dot(Velocity, transform.forward);

        private const int MaxSamples = 16;
        private readonly List<(float Time, VehicleState State)> samples =
            new List<(float Time, VehicleState State)>(MaxSamples);
        private Rigidbody vehicleBody;
        private Vector3 previousPosition;
        private Quaternion previousRotation;
        private Vector3 snapshotPosition;
        private Quaternion snapshotRotation;
        private float playbackTime;
        private float playbackDelay;
        private Transform[] wheelModels;
        private Transform steeringWheel;
        private bool buffering;

        public void Init(Vehicle vehicle)
        {
            Vehicle = vehicle;
            if (vehicle != null)
            {
                vehicle.enabled = false;
                RegisterVehicle();
                vehicleBody = vehicle.Body != null ? vehicle.Body : vehicle.GetComponent<Rigidbody>();
                if (vehicleBody)
                {
                    vehicleBody.velocity = Vector3.zero;
                    vehicleBody.angularVelocity = Vector3.zero;
                    vehicleBody.interpolation = RigidbodyInterpolation.None;
                    vehicleBody.isKinematic = true;
                    vehicleBody.detectCollisions = false;
                }
                wheelModels = GameAccess.GetWheels(vehicle);
                steeringWheel = GameAccess.GetSteering(vehicle);
                WheelCollider[] wheels = vehicle.GetComponentsInChildren<WheelCollider>(true);
                for (int i = 0; i < wheels.Length; i++)
                {
                    WheelCollider wheel = wheels[i];
                    if (!wheel)
                    {
                        continue;
                    }
                    if (i < wheelModels.Length && wheelModels[i])
                    {
                        wheelModels[i].SetPositionAndRotation(wheel.transform.position, wheel.transform.rotation);
                    }
                    wheel.enabled = false;
                }
            }
            previousPosition = transform.position;
            previousRotation = transform.rotation;
        }

        private void RegisterVehicle()
        {
            // Vehicle.OnDisable removes it from the list used by boarding and sandbox cleanup.
            if (Vehicle && !global::CombatSandbox.Demo.Vehicle.All.Contains(Vehicle))
            {
                global::CombatSandbox.Demo.Vehicle.All.Add(Vehicle);
            }
        }

        private void OnEnable()
        {
            RegisterVehicle();
        }

        private void OnDisable()
        {
            global::CombatSandbox.Demo.Vehicle.All.Remove(Vehicle);
        }

        public bool TransformSnapshotPose(ref Vector3 position, ref Quaternion rotation)
        {
            if (samples.Count == 0)
            {
                return false;
            }
            Quaternion renderedFromSnapshot = transform.rotation * Quaternion.Inverse(snapshotRotation);
            position = transform.position + renderedFromSnapshot * (position - snapshotPosition);
            rotation = renderedFromSnapshot * rotation;
            return true;
        }

        public void FollowChassis(Transform part, Vector3 targetPosition, Quaternion targetRotation, float blend)
        {
            Quaternion chassisMotion = transform.rotation * Quaternion.Inverse(previousRotation);
            Vector3 carriedPosition = transform.position + chassisMotion * (part.position - previousPosition);
            Quaternion carriedRotation = chassisMotion * part.rotation;
            part.SetPositionAndRotation(Vector3.Lerp(carriedPosition, targetPosition, blend),
                Quaternion.Slerp(carriedRotation, targetRotation, blend));
        }

        public void Apply(VehicleState state, float capturedAt, float interval)
        {
            if (samples.Count > 0)
            {
                var last = samples[samples.Count - 1];
                if (capturedAt <= last.Time) return;
                if ((state.Position - last.State.Position).sqrMagnitude > 400f ||
                    Quaternion.Angle(state.Rotation, last.State.Rotation) > 120f)
                    samples.Clear();
            }
            if (samples.Count == 0)
            {
                playbackTime = capturedAt;
                buffering = true;
            }
            playbackDelay = Mathf.Clamp(interval * 1.8f, 0.08f, 0.36f);
            if (samples.Count == MaxSamples)
            {
                samples.RemoveAt(0);
                playbackTime = Mathf.Max(playbackTime, samples[0].Time);
            }
            samples.Add((capturedAt, state));
            snapshotPosition = state.Position;
            snapshotRotation = state.Rotation;
            if (Vehicle != null)
            {
                GameAccess.SetVehicleWrecked(Vehicle, state.Wrecked);
            }
        }

        private void PresentParts(VehicleState from, VehicleState to, float blend)
        {
            if (to.HasGun && Vehicle && Vehicle.Gun != null)
            {
                GameAccess.SetGunAngles(Vehicle.Gun, from.GunYaw + Mathf.DeltaAngle(from.GunYaw, to.GunYaw) * blend,
                    Mathf.Lerp(from.GunPitch, to.GunPitch, blend), Mathf.Lerp(from.GunKick, to.GunKick, blend));
            }
            int count = Mathf.Min(wheelModels.Length, Mathf.Min(from.Wheels.Length, to.Wheels.Length));
            for (int i = 0; i < count; i++)
            {
                Transform wheel = wheelModels[i];
                PartState next = to.Wheels[i];
                if (!wheel || next.Position.sqrMagnitude <= 0.0001f) continue;
                PartState start = from.Wheels[i];
                if (start.Position.sqrMagnitude <= 0.0001f) start = next;
                wheel.localPosition = Vector3.Lerp(start.Position, next.Position, blend);
                wheel.localRotation = Quaternion.Slerp(start.Rotation, next.Rotation, blend);
            }
            if (steeringWheel && to.HasSteering)
            {
                steeringWheel.localRotation = from.HasSteering
                    ? Quaternion.Slerp(from.Steering, to.Steering, blend) : to.Steering;
            }
        }

        private void Present(Vector3 position, Quaternion rotation)
        {
            if (vehicleBody)
            {
                vehicleBody.position = position;
                vehicleBody.rotation = rotation;
            }
            transform.SetPositionAndRotation(position, rotation);
        }

        private void Update()
        {
            if (samples.Count == 0) return;
            float newest = samples[samples.Count - 1].Time;
            float buffered = newest - playbackTime;
            if (buffering && buffered >= playbackDelay) buffering = false;
            if (!buffering)
            {
                float rate = Mathf.Clamp(1f + (buffered - playbackDelay) * 2f, 0.9f, 1.15f);
                playbackTime = Mathf.Min(newest, playbackTime + Time.unscaledDeltaTime * rate);
                if (playbackTime >= newest) buffering = true;
            }
            while (samples.Count > 1 && samples[1].Time <= playbackTime) samples.RemoveAt(0);
            var from = samples[0];
            var to = samples.Count > 1 ? samples[1] : from;
            float blend = Mathf.InverseLerp(from.Time, to.Time, playbackTime);
            previousPosition = transform.position;
            previousRotation = transform.rotation;
            Present(Vector3.Lerp(from.State.Position, to.State.Position, blend),
                Quaternion.Slerp(from.State.Rotation, to.State.Rotation, blend));
            Velocity = Vector3.Lerp(from.State.Velocity, to.State.Velocity, blend);
            PresentParts(from.State, to.State, blend);
        }
    }
}
