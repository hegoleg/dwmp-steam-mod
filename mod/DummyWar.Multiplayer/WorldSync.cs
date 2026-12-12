using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CombatSandbox.Demo;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DummyWar.Multiplayer
{
    internal sealed partial class MultiplayerManager
    {
        private enum WorldKind : byte { Grenade, Rocket, Fpv, Bomber, Vog }

        [Flags]
        private enum DroneCommand : byte { None = 0, Launch = 1, Action = 2, Return = 4, NextLoad = 8 }

        private sealed class WorldReplica
        {
            public WorldKind Kind;
            public GameObject Object;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Eye;
            public Quaternion Look;
            public AirDrone Drone;
            public CombatBrain Pilot;
            public AudioSource RotorSound;
            public List<Transform> Propellers;
            public float PropellerAngle;
            public byte State;
            public float Charge;
            public float Link;
            public float FlightTime;
            public float Altitude;
            public Vector3 Velocity;
            public string Callsign;
            public int Load;
            public string Ammo;
        }

        private static readonly BindingFlags BrainPrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo LaunchFpv = typeof(CombatBrain).GetMethod("Launch", BrainPrivate);
        private static readonly MethodInfo LaunchBomber = typeof(CombatBrain).GetMethod("LaunchBomber", BrainPrivate);
        private static readonly FieldInfo PendingFpv = typeof(CombatBrain).GetField("playerLaunch", BrainPrivate);
        private static readonly FieldInfo PendingBomber = typeof(CombatBrain).GetField("playerBomb", BrainPrivate);
        private static readonly FieldInfo LaunchFpvAt = typeof(CombatBrain).GetField("launchAt", BrainPrivate);
        private static readonly FieldInfo LaunchBomberAt = typeof(CombatBrain).GetField("bombLaunchAt", BrainPrivate);
        private static readonly PropertyInfo FpvView = typeof(DroneView).GetProperty(nameof(DroneView.Instance));
        private static readonly PropertyInfo DropView = typeof(BomberView).GetProperty(nameof(BomberView.Instance));
        private static readonly PropertyInfo BrainDrone = typeof(CombatBrain).GetProperty(nameof(CombatBrain.Drone));
        private static readonly PropertyInfo BrainBomber = typeof(CombatBrain).GetProperty(nameof(CombatBrain.Bomber));
        private static readonly MethodInfo ShowOwnHead = typeof(BattleDirector).GetMethod("ShowOwnHead", BrainPrivate);
        private static readonly MethodInfo SightsOff = typeof(BattleDirector).GetMethod("SightsOff", BrainPrivate);
        private static readonly FieldInfo AimBlend = typeof(BattleDirector).GetField("aimBlend", BrainPrivate);
        private static readonly PropertyInfo AircraftPilot = typeof(AirDrone).GetProperty(nameof(AirDrone.Pilot));
        private static readonly FieldInfo GogglesUpAt = typeof(CombatBrain).GetField("gogglesUpAt", BrainPrivate);
        private static readonly FieldInfo GogglesTilt = typeof(OperatorKit).GetField("down", BrainPrivate);
        private static readonly FieldInfo GogglesObject = typeof(OperatorKit).GetField("goggles", BrainPrivate);
        private static readonly object[] ShowHeadArgs = { true, false };

        private sealed class DroneViewBinding
        {
            public readonly FieldInfo EndUntil;
            public readonly FieldInfo Canvas;
            public readonly MethodInfo End;
            public readonly MethodInfo Render;
            public readonly PropertyInfo State;
            public readonly object InactiveState;
            private readonly PropertyInfo battery;
            private readonly PropertyInfo link;
            private readonly PropertyInfo flightTime;
            private readonly PropertyInfo altitude;
            private readonly PropertyInfo callsign;
            private static readonly PropertyInfo Velocity = typeof(AirDrone).GetProperty(nameof(AirDrone.Velocity));

            public DroneViewBinding(Type view, Type drone, object inactiveState)
            {
                EndUntil = view.GetField("endUntil", BrainPrivate);
                Canvas = view.GetField("canvas", BrainPrivate);
                End = view.GetMethod("End", BrainPrivate);
                Render = view.GetMethod("LateUpdate", BrainPrivate);
                State = drone.GetProperty("Now");
                InactiveState = inactiveState;
                battery = drone.GetProperty("Battery");
                link = drone.GetProperty("Link");
                flightTime = drone.GetProperty("FlightTime");
                altitude = drone.GetProperty("Altitude");
                callsign = drone.GetProperty("Callsign");
            }

            public void ApplyTelemetry(WorldReplica replica)
            {
                AirDrone drone = replica.Drone;
                battery.SetValue(drone, replica.Charge, null);
                link.SetValue(drone, replica.Link, null);
                flightTime.SetValue(drone, replica.FlightTime, null);
                altitude.SetValue(drone, replica.Altitude, null);
                callsign.SetValue(drone, replica.Callsign, null);
                Velocity.SetValue(drone, replica.Velocity, null);
            }
        }

        private static readonly DroneViewBinding FpvOverlay = new DroneViewBinding(typeof(DroneView), typeof(FpvDrone), FpvDrone.State.Done);
        private static readonly DroneViewBinding BomberOverlay = new DroneViewBinding(typeof(BomberView), typeof(BomberDrone), BomberDrone.State.Done);
        private static readonly FieldInfo BomberZoom = typeof(BomberView).GetField("zoom", BrainPrivate);
        private static readonly FieldInfo FpvPropellers = typeof(FpvDrone).GetField("props", BrainPrivate);
        private static readonly FieldInfo BomberPropellers = typeof(BomberDrone).GetField("props", BrainPrivate);

        private readonly Dictionary<int, WorldReplica> worldReplicas = new Dictionary<int, WorldReplica>();
        private readonly HashSet<int> receivedWorldIds = new HashSet<int>();
        private readonly List<int> missingWorldIds = new List<int>();
        private readonly List<CombatBrain> snapshotPilots = new List<CombatBrain>();
        private readonly HashSet<CombatBrain> replicaPilots = new HashSet<CombatBrain>();
        private readonly HashSet<CombatBrain> receivedPilots = new HashSet<CombatBrain>();
        // Reused by WriteWorldObjects every snapshot; List<T> keeps its capacity,
        // so a steady match allocates no new lists here.
        private readonly List<HandGrenade> worldGrenades = new List<HandGrenade>(32);
        private readonly List<Rocket> worldRockets = new List<Rocket>(16);
        private readonly List<Vog> worldVogs = new List<Vog>(16);
        private readonly List<AirDrone> worldDrones = new List<AirDrone>(8);
        private CombatBrain visibleDronePilot;
        private WorldReplica localDrone;
        private AirDrone remoteDrone;
        private CombatBrain pendingDronePilot;
        private float remoteDroneInputAt;
        private float remoteDroneLaunchAt = -1f;
        private float nextDroneInputAt;
        private float droneLookYaw;
        private float droneLookPitch;
        private Behaviour nativeDroneView;
        private DroneViewBinding droneOverlay;
        private bool viewWasEnabled;
        private float droneZoom = 1f;
        private Camera droneCamera;
        private float normalFieldOfView;
        private float normalNearClip;
        private bool testDroneSent;
        private bool testDroneAction;
        private bool testDroneHudRendered;
        private bool testHostDroneHeadVisible;
        private bool testClientGogglesOn;
        private float testDroneFlightAt;

        private static int DroneKind(CombatBrain brain)
        {
            if (brain == null) return 0;
            if (brain.Duty == CombatBrain.Role.Operator) return 1;
            if (brain.Duty == CombatBrain.Role.Bomber) return 2;
            return 0;
        }

        private void UpdateClientDrone()
        {
            CombatBrain pilot = Director != null ? Director.Possessed : null;
            if (!battleActive || !replicasReady || !pilot || !pilot.Alive || LocalPossessedId <= 0)
            {
                SetLocalDrone(null);
                return;
            }
            int kind = DroneKind(pilot);
            if (kind == 0)
            {
                SetLocalDrone(null);
                return;
            }

            DroneCommand command = DroneCommand.None;
            bool acceptsInput = !PanelOpen && Application.isFocused;
            if (acceptsInput && Keys.Down(Keys.Act.Drone))
            {
                if (kind == 1)
                {
                    PendingFpv?.SetValue(pilot, false);
                    LaunchFpvAt?.SetValue(pilot, -1f);
                }
                else
                {
                    PendingBomber?.SetValue(pilot, false);
                    LaunchBomberAt?.SetValue(pilot, -1f);
                }
                command |= localDrone == null ? DroneCommand.Launch : DroneCommand.Return;
            }
            if (acceptsInput && kind == 2 && (Keys.Down(Keys.Act.NextLoad) || (localDrone != null && Input.GetKeyDown(KeyCode.N))))
            {
                command |= DroneCommand.NextLoad;
            }

            if (testClient && Plugin.TestDroneRole.Length != 0)
            {
                if (!testDroneSent)
                {
                    testDroneSent = true;
                    command |= DroneCommand.Launch;
                    Plugin.Info("TEST: client requests drone launch");
                }
                if (localDrone != null && !testDroneAction && Time.unscaledTime - testDroneFlightAt > 3f)
                {
                    testDroneAction = true;
                    command |= DroneCommand.Action;
                }
            }

            Vector3 stick = Vector3.zero;
            bool boost = false;
            if (localDrone != null)
            {
                pilot.Input = new PlayerInput
                {
                    Crouch = true,
                    FirstPerson = Director.FirstPerson,
                    AimPoint = pilot.Body.Body.Chest.transform.position + 5f * pilot.Body.Body.Chest.transform.forward,
                    UseAt = -10f, SeatAt = -10f, RestAt = -10f, BandageAt = -10f, InjectAt = -10f, MedicAt = -10f
                };
                if (acceptsInput)
                {
                    if (Cursor.lockState != CursorLockMode.Locked)
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }
                    if (kind == 2)
                    {
                        float scroll = Input.GetAxis("Mouse ScrollWheel");
                        if (scroll != 0f) droneZoom = Mathf.Clamp(droneZoom * (scroll > 0f ? 1.25f : 0.8f), 1f, 12f);
                    }
                    float sensitivity = Director.LookSensitivity *
                        (kind == 1 ? 0.9f : 0.8f / Mathf.Sqrt(droneZoom));
                    droneLookYaw = Mathf.Repeat(droneLookYaw + Input.GetAxis("Mouse X") * sensitivity, 360f);
                    droneLookPitch = Mathf.Clamp(droneLookPitch - Input.GetAxis("Mouse Y") * sensitivity *
                        (GameSettings.InvertY ? -1f : 1f), kind == 1 ? -70f : 0f, kind == 1 ? 80f : 90f);
                    stick = new Vector3(Input.GetAxisRaw("Horizontal"),
                        (Input.GetKey(KeyCode.Space) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftControl) ? 1f : 0f),
                        Input.GetAxisRaw("Vertical"));
                    boost = Input.GetKey(KeyCode.LeftShift);
                    if (Input.GetMouseButtonDown(0)) command |= DroneCommand.Action;
                    if (Input.GetKeyDown(KeyCode.X) || (kind == 2 && Input.GetKeyDown(KeyCode.H))) command |= DroneCommand.Return;
                }
                if (testClient && Plugin.TestDroneRole.Length != 0)
                {
                    stick = new Vector3(0f, 1f, 0.6f);
                }
            }

            float now = Time.unscaledTime;
            if (command == DroneCommand.None && (localDrone == null || now < nextDroneInputAt)) return;
            nextDroneInputAt = now + 1f / 30f;
            Send(MsgType.DroneInput, w =>
            {
                w.Write(LocalPossessedId);
                w.Write((byte)command);
                Wire.WriteVector3(w, stick);
                w.Write(droneLookYaw);
                w.Write(droneLookPitch);
                w.Write(boost);
            });
        }

        private void HandleDroneInput(BinaryReader r)
        {
            if (!IsHost || !battleActive || !ClientControlledBrain || !ClientControlledBrain.Alive) return;
            int id = r.ReadInt32();
            if (id != ClientControlledId) return;
            CombatBrain pilot = ClientControlledBrain;
            int kind = DroneKind(pilot);
            if (kind == 0 || pilot.Captive != CombatBrain.Captivity.None) return;
            DroneCommand command = (DroneCommand)r.ReadByte();
            Vector3 stick = Wire.ReadVector3(r);
            float yaw = r.ReadSingle();
            float pitch = r.ReadSingle();
            bool boost = r.ReadBoolean();
            if (float.IsNaN(stick.sqrMagnitude) || float.IsInfinity(stick.sqrMagnitude) ||
                float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(pitch) || float.IsInfinity(pitch)) return;
            stick = Vector3.ClampMagnitude(stick, 1.6f);
            if ((command & DroneCommand.NextLoad) != 0 && kind == 2) pilot.NextBombAmmo();
            if ((command & DroneCommand.Launch) != 0 && remoteDroneLaunchAt < 0f &&
                pilot.Body != null && pilot.Body.Phase == ActiveRagdollPhase.Walking && !pilot.Body.Vehicle &&
                (kind == 1 ? pilot.PlayerLaunch() : pilot.PlayerBomb()))
            {
                // Retain the stock check, weapon stow and preparation pose, then start the aircraft
                // through the host below so vanilla cannot take over the host player's camera.
                (kind == 1 ? PendingFpv : PendingBomber).SetValue(pilot, false);
                pendingDronePilot = pilot;
                remoteDroneLaunchAt = Time.unscaledTime + 0.9f;
            }
            if (!remoteDrone || !remoteDrone.Flying) return;
            remoteDroneInputAt = Time.unscaledTime;
            if (remoteDrone is FpvDrone fpv)
            {
                fpv.Stick = stick;
                fpv.Yaw = Mathf.Repeat(yaw, 360f);
                fpv.Pitch = Mathf.Clamp(pitch, -70f, 80f);
                fpv.Boost = boost;
                if ((command & DroneCommand.Return) != 0) fpv.Fall("abandoned");
                else if ((command & DroneCommand.Action) != 0)
                {
                    fpv.Detonate();
                    if (testHost && Plugin.TestDroneRole.Length != 0) Plugin.Info("TEST: host detonated remote FPV");
                }
            }
            else if (remoteDrone is BomberDrone bomber && bomber.PlayerFlown)
            {
                bomber.Stick = stick;
                bomber.Yaw = Mathf.Repeat(yaw, 360f);
                bomber.Gimbal = -Mathf.Clamp(pitch, 0f, 90f);
                bomber.Fast = boost;
                if ((command & DroneCommand.Return) != 0)
                {
                    bomber.PlayerFlown = false;
                    bomber.GoHome();
                }
                else if ((command & DroneCommand.Action) != 0 && bomber.Release())
                {
                    if (testHost && Plugin.TestDroneRole.Length != 0) Plugin.Info("TEST: host dropped a grenade from remote bomber");
                }
            }
        }

        private void UpdateRemoteDrone()
        {
            bool testNativeFpv = Plugin.TestDroneRole == "fpv" || Plugin.TestDroneRole == "host-fpv";
            if (testHost && !testDroneSent && (testNativeFpv || Plugin.TestDroneRole == "host-bomber") &&
                Director != null && Director.Possessed && Director.FirstPerson && Director.Possessed.Body.Phase == ActiveRagdollPhase.Walking)
            {
                CombatBrain pilot = Director.Possessed;
                pilot.Duty = testNativeFpv ? CombatBrain.Role.Operator : CombatBrain.Role.Bomber;
                pilot.PlannedRole = pilot.Duty;
                Director.ApplyRole(pilot);
                testDroneSent = pilot.Duty == CombatBrain.Role.Operator ? pilot.PlayerLaunch() : pilot.PlayerBomb();
            }
            if (remoteDroneLaunchAt >= 0f && Time.unscaledTime >= remoteDroneLaunchAt)
            {
                remoteDroneLaunchAt = -1f;
                CombatBrain pilot = pendingDronePilot;
                if (pilot && pilot == ClientControlledBrain && pilot.Alive && pilot.Captive == CombatBrain.Captivity.None &&
                    pilot.Body != null && pilot.Body.Phase == ActiveRagdollPhase.Walking && !pilot.Body.Vehicle &&
                    DroneKind(pilot) != 0 && (float)(DroneKind(pilot) == 1 ? LaunchFpvAt : LaunchBomberAt).GetValue(pilot) > 0f)
                {
                    int kind = DroneKind(pilot);
                    PropertyInfo view = kind == 1 ? FpvView : DropView;
                    object current = view.GetValue(null, null);
                    try
                    {
                        // Use the game's stock, spawn and end callbacks without taking the host's camera.
                        view.SetValue(null, null, null);
                        if (kind == 1 && !pilot.Drone)
                        {
                            LaunchFpv.Invoke(pilot, new object[] { true });
                            remoteDrone = pilot.Drone;
                        }
                        else if (kind == 2 && !pilot.Bomber)
                        {
                            LaunchBomber.Invoke(pilot, new object[] { true });
                            remoteDrone = pilot.Bomber;
                        }
                    }
                    finally
                    {
                        view.SetValue(null, current, null);
                    }
                    remoteDroneInputAt = Time.unscaledTime;
                    if (remoteDrone && testHost && Plugin.TestDroneRole.Length != 0) Plugin.Info("TEST: host launched " + remoteDrone.name);
                }
                CancelDronePreparation();
            }
            if (!remoteDrone) return;
            if (!ClientControlledBrain || !ClientControlledBrain.Alive ||
                remoteDrone.Pilot != ClientControlledBrain || Time.unscaledTime - remoteDroneInputAt > 2f)
            {
                EndRemoteDrone();
            }
        }

        private void CancelDronePreparation()
        {
            CombatBrain pilot = pendingDronePilot;
            pendingDronePilot = null;
            remoteDroneLaunchAt = -1f;
            if (pilot)
            {
                LaunchFpvAt.SetValue(pilot, -1f);
                LaunchBomberAt.SetValue(pilot, -1f);
                if (!pilot.Drone && !pilot.Bomber) GogglesUpAt.SetValue(pilot, Time.time + 0.2f);
            }
        }

        private void EndRemoteDrone()
        {
            CancelDronePreparation();
            if (remoteDrone is FpvDrone fpv && fpv) fpv.Fall("signal lost");
            if (remoteDrone is BomberDrone bomber && bomber)
            {
                bomber.PlayerFlown = false;
                bomber.GoHome();
            }
            remoteDrone = null;
        }

        private void WriteWorldObjects(BinaryWriter w)
        {
            worldGrenades.Clear();
            HandGrenade[] found = Object.FindObjectsByType<HandGrenade>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i]) worldGrenades.Add(found[i]);
            }
            worldRockets.Clear();
            for (int i = 0; i < Rocket.All.Count; i++)
            {
                if (Rocket.All[i]) worldRockets.Add(Rocket.All[i]);
            }
            worldVogs.Clear();
            for (int i = 0; i < Vog.All.Count; i++)
            {
                if (Vog.All[i]) worldVogs.Add(Vog.All[i]);
            }
            worldDrones.Clear();
            for (int i = 0; i < AirDrone.Every.Count; i++)
            {
                if (AirDrone.Every[i]) worldDrones.Add(AirDrone.Every[i]);
            }
            w.Write(worldGrenades.Count + worldRockets.Count + worldVogs.Count + worldDrones.Count);
            foreach (HandGrenade grenade in worldGrenades)
            {
                WriteWorldPose(w, WorldKind.Grenade, grenade);
                Wire.WriteString(w, grenade.Def?.Id ?? "mk2");
            }
            foreach (Rocket rocket in worldRockets) WriteWorldPose(w, WorldKind.Rocket, rocket);
            foreach (Vog round in worldVogs) WriteWorldPose(w, WorldKind.Vog, round);
            foreach (AirDrone drone in worldDrones)
            {
                bool fpv = drone is FpvDrone;
                FpvDrone scout = drone as FpvDrone;
                BomberDrone bomber = drone as BomberDrone;
                WriteWorldPose(w, fpv ? WorldKind.Fpv : WorldKind.Bomber, drone);
                CombatBrain pilot = drone.Pilot;
                bool ownsDrone = pilot && (fpv ? pilot.Drone == scout : pilot.Bomber == bomber);
                w.Write(ownsDrone ? GetBrainId(pilot) : -1);
                w.Write(drone == remoteDrone && drone.Flying && (fpv ? scout.PlayerFlown : bomber.PlayerFlown));
                w.Write(fpv ? (byte)scout.Now : (byte)bomber.Now);
                w.Write(fpv ? scout.Battery : bomber.Battery);
                w.Write(fpv ? scout.Link : bomber.Link);
                w.Write(fpv ? scout.FlightTime : bomber.FlightTime);
                w.Write(fpv ? scout.Altitude : bomber.Altitude);
                Wire.WriteVector3(w, drone.Velocity);
                Wire.WriteString(w, fpv ? scout.Callsign : bomber.Callsign);
                w.Write(fpv ? 0 : bomber.Load);
                Wire.WriteString(w, fpv ? "" : bomber.Ammo?.Id ?? "mk2");
                Transform eye = fpv ? scout.Eye : bomber.Camera;
                Wire.WriteVector3(w, eye != null ? eye.position : drone.transform.position);
                Wire.WriteQuaternion(w, eye != null ? eye.rotation : drone.transform.rotation);
            }
            WritePilotPresentation(w);
        }

        private void WritePilotPresentation(BinaryWriter w)
        {
            // A native operator lowers the goggles during launch preparation, before any aircraft exists.
            snapshotPilots.Clear();
            foreach (CombatBrain pilot in CombatBrain.All)
            {
                if (pilot && DroneKind(pilot) != 0 && GetBrainId(pilot) > 0) snapshotPilots.Add(pilot);
            }
            w.Write(snapshotPilots.Count);
            foreach (CombatBrain pilot in snapshotPilots)
            {
                OperatorKit kit = pilot.GetComponent<OperatorKit>();
                float down = kit && GogglesTilt?.GetValue(kit) is float value ? value : 0f;
                w.Write(GetBrainId(pilot));
                w.Write(pilot.Alive && pilot.Piloting);
                w.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(down) * 255f));
                w.Write(pilot.Drones);
                w.Write(pilot.BombDrones);
            }
        }

        private void ReadPilotPresentation(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > 4096) throw new IOException("Invalid pilot count");
            receivedPilots.Clear();
            for (int i = 0; i < count; i++)
            {
                int id = r.ReadInt32();
                bool piloting = r.ReadBoolean();
                float down = r.ReadByte() / 255f;
                int fpvCount = r.ReadInt32();
                int bomberCount = r.ReadInt32();
                if (!BrainsById.TryGetValue(id, out CombatBrain pilot) || !pilot) continue;
                ApplyReplicaPilotPresentation(pilot, piloting, down);
                pilot.Drones = fpvCount;
                pilot.BombDrones = bomberCount;
                receivedPilots.Add(pilot);
            }
            foreach (CombatBrain pilot in replicaPilots)
            {
                if (pilot && !receivedPilots.Contains(pilot)) ApplyReplicaPilotPresentation(pilot, false, 0f);
            }
            replicaPilots.Clear();
            foreach (CombatBrain pilot in receivedPilots) replicaPilots.Add(pilot);
        }

        private static void ApplyReplicaPilotPresentation(CombatBrain pilot, bool piloting, float down)
        {
            // Replica brains are frozen. Give the stock OperatorKit the same preparation state as
            // the host, without setting playerLaunch/playerBomb or running local flight.
            LaunchFpvAt.SetValue(pilot, piloting && pilot.Duty == CombatBrain.Role.Operator && !pilot.Drone
                ? float.PositiveInfinity : -1f);
            LaunchBomberAt.SetValue(pilot, piloting && pilot.Duty == CombatBrain.Role.Bomber && !pilot.Bomber
                ? float.PositiveInfinity : -1f);
            OperatorKit kit = pilot.GetComponent<OperatorKit>();
            if (kit) GogglesTilt?.SetValue(kit, down);
        }

        private static void WriteWorldPose(BinaryWriter w, WorldKind kind, Component item)
        {
            w.Write((byte)kind);
            w.Write(item.GetInstanceID());
            Wire.WriteVector3(w, item.transform.position);
            Wire.WriteQuaternion(w, item.transform.rotation);
        }

        private void ReadWorldObjects(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > 2048) throw new IOException("Invalid world object count");
            receivedWorldIds.Clear();
            WorldReplica controlled = null;
            for (int i = 0; i < count; i++)
            {
                WorldKind kind = (WorldKind)r.ReadByte();
                int id = r.ReadInt32();
                Vector3 pos = Wire.ReadVector3(r);
                Quaternion rot = Wire.ReadQuaternion(r);
                int pilotId = -1;
                bool canControl = false;
                byte droneState = 0;
                float charge = 0f;
                float link = 0f;
                float flightTime = 0f;
                float altitude = 0f;
                Vector3 velocity = Vector3.zero;
                string callsign = "";
                int load = 0;
                string ammo = "";
                Vector3 eye = pos;
                Quaternion look = rot;
                switch (kind)
                {
                    case WorldKind.Grenade:
                        ammo = Wire.ReadString(r);
                        break;
                    case WorldKind.Rocket:
                    case WorldKind.Vog:
                        break;
                    case WorldKind.Fpv:
                    case WorldKind.Bomber:
                        pilotId = r.ReadInt32();
                        canControl = r.ReadBoolean();
                        droneState = r.ReadByte();
                        charge = r.ReadSingle();
                        link = r.ReadSingle();
                        flightTime = r.ReadSingle();
                        altitude = r.ReadSingle();
                        velocity = Wire.ReadVector3(r);
                        callsign = Wire.ReadString(r);
                        load = r.ReadInt32();
                        ammo = Wire.ReadString(r);
                        eye = Wire.ReadVector3(r);
                        look = Wire.ReadQuaternion(r);
                        break;
                    default:
                        throw new IOException("Invalid world object kind");
                }
                BrainsById.TryGetValue(pilotId, out CombatBrain pilot);
                if (!worldReplicas.TryGetValue(id, out WorldReplica replica))
                {
                    GameObject visual = CreateWorldObject(kind, pilot, pos, rot, ammo, load);
                    replica = new WorldReplica { Kind = kind, Object = visual, Drone = visual.GetComponent<AirDrone>() };
                    if (replica.Drone)
                    {
                        replica.RotorSound = visual.GetComponent<AudioSource>();
                        FieldInfo propellers = kind == WorldKind.Fpv ? FpvPropellers : BomberPropellers;
                        replica.Propellers = propellers.GetValue(replica.Drone) as List<Transform>;
                    }
                    worldReplicas.Add(id, replica);
                }
                SetReplicaPilot(replica, pilot);
                if (replica.Drone is BomberDrone drop && (replica.Load != load || replica.Ammo != ammo))
                {
                    drop.Reload(GrenadeCatalog.GetOr(ammo), load);
                }
                replica.Position = pos;
                replica.Rotation = rot;
                replica.Eye = eye;
                replica.Look = look;
                replica.State = droneState;
                replica.Charge = charge;
                replica.Link = link;
                replica.FlightTime = flightTime;
                replica.Altitude = altitude;
                replica.Velocity = velocity;
                replica.Callsign = callsign;
                replica.Load = load;
                replica.Ammo = ammo;
                receivedWorldIds.Add(id);
                if (canControl && pilotId == LocalPossessedId) controlled = replica;
            }

            ReadPilotPresentation(r);
            SetLocalDrone(controlled);
            if (localDrone != null && nativeDroneView) droneOverlay.ApplyTelemetry(localDrone);
            missingWorldIds.Clear();
            foreach (var pair in worldReplicas)
            {
                if (!receivedWorldIds.Contains(pair.Key))
                {
                    SetReplicaPilot(pair.Value, null);
                    Destroy(pair.Value.Object);
                    missingWorldIds.Add(pair.Key);
                }
            }
            foreach (int id in missingWorldIds) worldReplicas.Remove(id);
        }

        private static void SetReplicaPilot(WorldReplica replica, CombatBrain pilot)
        {
            if (!replica.Drone || replica.Pilot == pilot) return;
            PropertyInfo slot = replica.Kind == WorldKind.Fpv ? BrainDrone : BrainBomber;
            if (replica.Pilot && ReferenceEquals(slot.GetValue(replica.Pilot, null), replica.Drone))
            {
                slot.SetValue(replica.Pilot, null, null);
            }
            replica.Pilot = pilot;
            AircraftPilot.SetValue(replica.Drone, pilot, null);
            if (pilot) slot.SetValue(pilot, replica.Drone, null);
        }

        private void SetLocalDrone(WorldReplica controlled)
        {
            if (controlled == localDrone) return;
            RestoreDroneCamera();
            localDrone = controlled;
            if (controlled == null || !controlled.Drone || Director == null) return;
            Vector3 angles = controlled.Look.eulerAngles;
            droneLookYaw = angles.y;
            droneLookPitch = Mathf.DeltaAngle(0f, angles.x);
            droneZoom = 1f;
            testDroneFlightAt = Time.unscaledTime;
            testDroneHudRendered = false;
            droneCamera = Director.View;
            if (droneCamera)
            {
                normalFieldOfView = droneCamera.fieldOfView;
                normalNearClip = droneCamera.nearClipPlane;
                HelmetCam helmet = droneCamera.GetComponent<HelmetCam>();
                if (helmet) helmet.enabled = false;
            }
            ShowOwnHead.Invoke(Director, ShowHeadArgs);
            AimBlend.SetValue(Director, 0f);
            SightsOff.Invoke(Director, null);

            if (controlled.Drone is FpvDrone fpv && DroneView.Instance)
            {
                nativeDroneView = DroneView.Instance;
                droneOverlay = FpvOverlay;
                DroneView.Instance.Begin(fpv);
            }
            else if (controlled.Drone is BomberDrone bomber && BomberView.Instance)
            {
                nativeDroneView = BomberView.Instance;
                droneOverlay = BomberOverlay;
                BomberView.Instance.Begin(bomber);
            }
            if (nativeDroneView)
            {
                viewWasEnabled = nativeDroneView.enabled;
                nativeDroneView.enabled = false;
                HoldNativeDroneInput();
            }
        }

        private void HoldNativeDroneInput()
        {
            // The director sees its native pilot view and skips soldier controls. Its Drive call
            // only holds the crouch pose until the host accepts our separate flight input.
            droneOverlay.EndUntil.SetValue(nativeDroneView, float.PositiveInfinity);
            droneOverlay.State.SetValue(localDrone.Drone, droneOverlay.InactiveState, null);
        }

        private static GameObject CreateWorldObject(WorldKind kind, CombatBrain pilot, Vector3 pos, Quaternion rot, string ammo, int load)
        {
            GameObject visual;
            switch (kind)
            {
                case WorldKind.Fpv:
                    FpvDrone fpv = FpvDrone.Launch(pilot, pos, rot.eulerAngles.y, false, pos);
                    fpv.enabled = false;
                    visual = fpv.gameObject;
                    break;
                case WorldKind.Bomber:
                    BomberDrone bomber = BomberDrone.Launch(pilot, pos, rot.eulerAngles.y, false, pos, GrenadeCatalog.GetOr(ammo), load);
                    bomber.enabled = false;
                    visual = bomber.gameObject;
                    break;
                case WorldKind.Rocket:
                    Rocket rocket = Rocket.Fire(null, null, pos, rot * Vector3.forward, Vector3.zero);
                    rocket.enabled = false;
                    visual = rocket.gameObject;
                    break;
                case WorldKind.Vog:
                    Vog round = Vog.Fire(null, null, pos, rot * Vector3.forward, Vector3.zero);
                    round.enabled = false;
                    visual = round.gameObject;
                    break;
                default:
                    visual = HandGrenade.Model(null, false, GrenadeCatalog.GetOr(ammo), false).gameObject;
                    break;
            }
            foreach (Collider collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            if (kind != WorldKind.Fpv && kind != WorldKind.Bomber)
            {
                foreach (AudioSource audio in visual.GetComponentsInChildren<AudioSource>()) audio.enabled = false;
            }
            visual.transform.SetPositionAndRotation(pos, rot);
            return visual;
        }

        private void LateUpdate()
        {
            CaptureBattleSnapshot();
            RestoreHeadForActiveDroneView();
            ApplyLocalSightPose();
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 25f);
            foreach (WorldReplica item in worldReplicas.Values)
            {
                if (!item.Object) continue;
                Transform t = item.Object.transform;
                t.SetPositionAndRotation(Vector3.Lerp(t.position, item.Position, blend),
                    Quaternion.Slerp(t.rotation, item.Rotation, blend));
                if (item.Drone) UpdateDroneEffects(item);
            }

            if (localDrone == null || !localDrone.Drone || !nativeDroneView || !Connected) return;
            bool fpv = localDrone.Drone is FpvDrone;
            Transform eye = fpv ? ((FpvDrone)localDrone.Drone).Eye : ((BomberDrone)localDrone.Drone).Camera;
            if (eye != null)
            {
                Transform hull = localDrone.Object.transform;
                Vector3 localOffset = Quaternion.Inverse(localDrone.Rotation) * (localDrone.Eye - localDrone.Position);
                float bank = fpv ? Mathf.DeltaAngle(0f, localDrone.Look.eulerAngles.z) : 0f;
                eye.SetPositionAndRotation(hull.TransformPoint(localOffset), Quaternion.Euler(droneLookPitch, droneLookYaw, bank));
            }
            if (fpv)
            {
                ((FpvDrone)localDrone.Drone).Yaw = droneLookYaw;
                ((FpvDrone)localDrone.Drone).Pitch = droneLookPitch;
            }
            else
            {
                var bomber = (BomberDrone)localDrone.Drone;
                bomber.Yaw = droneLookYaw;
                bomber.Gimbal = -droneLookPitch;
                BomberZoom.SetValue(nativeDroneView, droneZoom);
            }
            object state = fpv ? (object)(FpvDrone.State)localDrone.State : (BomberDrone.State)localDrone.State;
            try
            {
                droneOverlay.State.SetValue(localDrone.Drone, state, null);
                droneOverlay.EndUntil.SetValue(nativeDroneView, -1f);
                droneOverlay.Render.Invoke(nativeDroneView, null);
                if (testClient && Plugin.TestDroneRole.Length != 0 && !testDroneHudRendered &&
                    droneOverlay.Canvas.GetValue(nativeDroneView) is Canvas canvas && canvas.enabled && canvas.gameObject.activeInHierarchy)
                {
                    testDroneHudRendered = true;
                    Plugin.Info("TEST: client opened native " + localDrone.Kind + " HUD");
                }
            }
            finally
            {
                HoldNativeDroneInput();
            }
        }

        private void RestoreHeadForActiveDroneView()
        {
            CombatBrain pilot = Director != null ? Director.Possessed : null;
            bool nativeHostView = IsHost && (DroneView.Busy || BomberView.Busy);
            bool replicaView = IsClient && localDrone != null && localDrone.Pilot == pilot && nativeDroneView;
            if (!pilot || !pilot.Alive || !Connected || !battleActive || (!nativeHostView && !replicaView))
            {
                visibleDronePilot = null;
                return;
            }

            // First-person Control hides the soldier's own head. A drone View takes over
            // without going through Control, so the head would otherwise stay in shadows only.
            ShowOwnHead.Invoke(Director, ShowHeadArgs);
            Transform head = pilot.Body.Body.Head.transform;
            if (visibleDronePilot != pilot)
            {
                visibleDronePilot = pilot;
                Transform goggles = head.Find("FPV goggles");
                foreach (Renderer renderer in head.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                    {
                        renderer.shadowCastingMode = goggles && renderer.transform.IsChildOf(goggles)
                            ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    }
                }
                if (nativeHostView && testHost && Plugin.TestDroneRole.Length != 0 && !testHostDroneHeadVisible)
                {
                    foreach (Renderer renderer in head.GetComponentsInChildren<Renderer>())
                    {
                        if (!renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                        testHostDroneHeadVisible = true;
                        Plugin.Info("TEST: native host drone view restored pilot head");
                        break;
                    }
                }
            }

            if (replicaView && testClient && Plugin.TestDroneRole == "fpv" && !testClientGogglesOn)
            {
                OperatorKit kit = pilot.GetComponent<OperatorKit>();
                if (kit && GogglesTilt?.GetValue(kit) is float down && down >= 0.95f &&
                    GogglesObject?.GetValue(kit) is Transform goggles)
                {
                    foreach (Renderer renderer in goggles.GetComponentsInChildren<Renderer>())
                    {
                        if (!renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                        testClientGogglesOn = true;
                        Plugin.Info("TEST: replica pilot goggles lowered and visible");
                        break;
                    }
                }
            }
        }

        private void UpdateDroneEffects(WorldReplica item)
        {
            bool fpv = item.Kind == WorldKind.Fpv;
            bool flying = fpv
                ? (FpvDrone.State)item.State != FpvDrone.State.Falling && (FpvDrone.State)item.State != FpvDrone.State.Done
                : (BomberDrone.State)item.State != BomberDrone.State.Falling && (BomberDrone.State)item.State != BomberDrone.State.Done;
            if (item.Propellers != null && flying)
            {
                item.PropellerAngle = Mathf.Repeat(item.PropellerAngle + Time.unscaledDeltaTime * (fpv ? 3420f : 2850f), 360f);
                Quaternion rotation = Quaternion.Euler(0f, item.PropellerAngle, 0f);
                foreach (Transform propeller in item.Propellers)
                {
                    if (propeller) propeller.localRotation = rotation;
                }
            }
            if (item.RotorSound)
            {
                bool viewed = item == localDrone;
                float speed = Mathf.Clamp01(item.Velocity.magnitude / 25f);
                item.RotorSound.pitch = Mathf.Lerp(fpv ? 0.85f : 0.9f, fpv ? 1.4f : 1.15f, speed);
                item.RotorSound.spatialBlend = viewed ? 0f : 1f;
                float volume = flying ? (fpv ? 0.55f + speed * 0.3f : 0.32f + speed * 0.15f) * (viewed ? 0.3f : 1f) : 0f;
                item.RotorSound.volume = volume * GameSettings.EffectsVolume;
            }
        }

        private void RestoreDroneCamera()
        {
            if (nativeDroneView)
            {
                droneOverlay.End.Invoke(nativeDroneView, null);
                nativeDroneView.enabled = viewWasEnabled;
            }
            nativeDroneView = null;
            droneOverlay = null;
            if (droneCamera)
            {
                droneCamera.fieldOfView = normalFieldOfView;
                droneCamera.nearClipPlane = normalNearClip;
            }
            droneCamera = null;
        }

        private void ClearWorldObjects()
        {
            SetLocalDrone(null);
            foreach (WorldReplica replica in worldReplicas.Values)
            {
                SetReplicaPilot(replica, null);
                Destroy(replica.Object);
            }
            worldReplicas.Clear();
            foreach (CombatBrain pilot in replicaPilots)
            {
                if (pilot) ApplyReplicaPilotPresentation(pilot, false, 0f);
            }
            replicaPilots.Clear();
            receivedPilots.Clear();
            worldGrenades.Clear();
            worldRockets.Clear();
            worldVogs.Clear();
            worldDrones.Clear();
            visibleDronePilot = null;
            testDroneSent = false;
            testDroneAction = false;
            testHostDroneHeadVisible = false;
            testClientGogglesOn = false;
            EndRemoteDrone();
        }
    }
}
