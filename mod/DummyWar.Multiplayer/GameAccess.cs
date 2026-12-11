using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;
using UnityEngine.UI;

namespace DummyWar.Multiplayer
{
    internal sealed class StepData
    {
        public int Order;
        public bool HasTarget;
        public Vector3 Target;
        public int TargetId = -1;
        public int When;
        public float Value;
        public int Ref = -1;

        public static StepData From(SandboxEditor.Step s)
        {
            return new StepData
            {
                Order = (int)s.Order,
                HasTarget = s.HasTarget,
                Target = s.Target,
                TargetId = s.TargetId,
                When = (int)s.When,
                Value = s.Value,
                Ref = s.Ref
            };
        }

        public SandboxEditor.Step ToStep()
        {
            return new SandboxEditor.Step
            {
                Order = (SandboxEditor.OrderKind)Order,
                HasTarget = HasTarget,
                Target = Target,
                TargetId = TargetId,
                When = (SandboxEditor.When)When,
                Value = Value,
                Ref = Ref
            };
        }
    }

    internal sealed class EntryData
    {
        public int Id;
        public int Kind;
        public int Team;
        public int Role;
        public string Name;
        public string Primary;
        public string Third;
        public string Vehicle;
        public string Look;
        public string Pistol;
        public string GrenadeType;
        public string DroneBag;
        public int Grenades = -1;
        public Vector3 At;
        public float Yaw;
        public int Group = -1;
        public int Ride = -1;
        public int Seat = -1;
        public List<StepData> Plan = new List<StepData>();
        public int Order;
        public bool HasTarget;
        public Vector3 Target;
        public int TargetId = -1;

        public static EntryData From(SandboxEditor.Entry e)
        {
            return new EntryData
            {
                Id = e.Id,
                Kind = (int)e.Kind,
                Team = e.Team,
                Role = (int)e.Role,
                Name = e.Name,
                Primary = e.Primary,
                Third = e.Third,
                Vehicle = e.Vehicle,
                Look = e.Look,
                Pistol = e.Pistol,
                GrenadeType = e.GrenadeType,
                DroneBag = e.DroneBag,
                Grenades = e.Grenades,
                At = e.At,
                Yaw = e.Yaw,
                Group = e.Group,
                Ride = e.Ride,
                Seat = e.Seat,
                Plan = (e.Plan ?? new List<SandboxEditor.Step>()).Select(StepData.From).ToList(),
                Order = (int)e.Order,
                HasTarget = e.HasTarget,
                Target = e.Target,
                TargetId = e.TargetId
            };
        }

        public void ApplyTo(SandboxEditor.Entry e)
        {
            e.Id = Id;
            e.Kind = (SandboxEditor.Kind)Kind;
            e.Team = Team;
            e.Role = (CombatBrain.Role)Role;
            e.Name = Name;
            e.Primary = Primary;
            e.Third = Third;
            e.Vehicle = Vehicle;
            e.Look = Look;
            e.Pistol = Pistol;
            e.GrenadeType = GrenadeType;
            e.DroneBag = DroneBag;
            e.Grenades = Grenades;
            e.At = At;
            e.Yaw = Yaw;
            e.Group = Group;
            e.Ride = Ride;
            e.Seat = Seat;
            e.Plan = Plan.Select(p => p.ToStep()).ToList();
            e.Order = (SandboxEditor.OrderKind)Order;
            e.HasTarget = HasTarget;
            e.Target = Target;
            e.TargetId = TargetId;
        }

        public bool SpawnDirty(EntryData other)
        {
            if (other == null)
            {
                return true;
            }
            return Id != other.Id || Kind != other.Kind || Team != other.Team || Role != other.Role ||
                   Name != other.Name || Primary != other.Primary || Third != other.Third ||
                   Vehicle != other.Vehicle || Look != other.Look || Pistol != other.Pistol ||
                   GrenadeType != other.GrenadeType || DroneBag != other.DroneBag ||
                   Grenades != other.Grenades || At != other.At || Mathf.Abs(Yaw - other.Yaw) > 0.01f ||
                   Ride != other.Ride || Seat != other.Seat;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            w.Write(Kind);
            w.Write(Team);
            w.Write(Role);
            Wire.WriteString(w, Name);
            Wire.WriteString(w, Primary);
            Wire.WriteString(w, Third);
            Wire.WriteString(w, Vehicle);
            Wire.WriteString(w, Look);
            Wire.WriteString(w, Pistol);
            Wire.WriteString(w, GrenadeType);
            Wire.WriteString(w, DroneBag);
            w.Write(Grenades);
            Wire.WriteVector3(w, At);
            w.Write(Yaw);
            w.Write(Group);
            w.Write(Ride);
            w.Write(Seat);
            w.Write(Plan.Count);
            foreach (StepData step in Plan)
            {
                w.Write(step.Order);
                w.Write(step.HasTarget);
                Wire.WriteVector3(w, step.Target);
                w.Write(step.TargetId);
                w.Write(step.When);
                w.Write(step.Value);
                w.Write(step.Ref);
            }
            w.Write(Order);
            w.Write(HasTarget);
            Wire.WriteVector3(w, Target);
            w.Write(TargetId);
        }

        public static EntryData Read(BinaryReader r)
        {
            EntryData e = new EntryData
            {
                Id = r.ReadInt32(),
                Kind = r.ReadInt32(),
                Team = r.ReadInt32(),
                Role = r.ReadInt32(),
                Name = Wire.ReadString(r),
                Primary = Wire.ReadString(r),
                Third = Wire.ReadString(r),
                Vehicle = Wire.ReadString(r),
                Look = Wire.ReadString(r),
                Pistol = Wire.ReadString(r),
                GrenadeType = Wire.ReadString(r),
                DroneBag = Wire.ReadString(r),
                Grenades = r.ReadInt32()
            };
            e.At = Wire.ReadVector3(r);
            e.Yaw = r.ReadSingle();
            e.Group = r.ReadInt32();
            e.Ride = r.ReadInt32();
            e.Seat = r.ReadInt32();
            int planCount = r.ReadInt32();
            if (planCount < 0 || planCount > 10000)
            {
                throw new Exception("Bad plan count");
            }
            for (int i = 0; i < planCount; i++)
            {
                e.Plan.Add(new StepData
                {
                    Order = r.ReadInt32(),
                    HasTarget = r.ReadBoolean(),
                    Target = Wire.ReadVector3(r),
                    TargetId = r.ReadInt32(),
                    When = r.ReadInt32(),
                    Value = r.ReadSingle(),
                    Ref = r.ReadInt32()
                });
            }
            e.Order = r.ReadInt32();
            e.HasTarget = r.ReadBoolean();
            e.Target = Wire.ReadVector3(r);
            e.TargetId = r.ReadInt32();
            return e;
        }
    }

    internal sealed class ScenarioData
    {
        public int Revision;
        public int NextId;
        public int NextGroup;
        public List<EntryData> Entries = new List<EntryData>();
        public string MissionName = "";
        public string Briefing = "";
        public string Objective = "";
        public int Win;
        public int PlayerId = -1;
        public string Roster0 = "";
        public string Roster1 = "";

        public static ScenarioData Read(BinaryReader r, int revision)
        {
            ScenarioData s = new ScenarioData();
            s.Revision = revision;
            s.NextId = r.ReadInt32();
            s.NextGroup = r.ReadInt32();
            int count = r.ReadInt32();
            if (count < 0 || count > 20000)
            {
                throw new Exception("Bad entry count " + count);
            }
            for (int i = 0; i < count; i++)
            {
                s.Entries.Add(EntryData.Read(r));
            }
            s.MissionName = Wire.ReadString(r);
            s.Briefing = Wire.ReadString(r);
            s.Objective = Wire.ReadString(r);
            s.Win = r.ReadInt32();
            s.PlayerId = r.ReadInt32();
            s.Roster0 = Wire.ReadString(r);
            s.Roster1 = Wire.ReadString(r);
            return s;
        }

        public void Write(BinaryWriter w, bool withRevision, int revision)
        {
            if (withRevision)
            {
                w.Write(revision);
            }
            w.Write(NextId);
            w.Write(NextGroup);
            w.Write(Entries.Count);
            foreach (EntryData entry in Entries)
            {
                entry.Write(w);
            }
            Wire.WriteString(w, MissionName);
            Wire.WriteString(w, Briefing);
            Wire.WriteString(w, Objective);
            w.Write(Win);
            w.Write(PlayerId);
            Wire.WriteString(w, Roster0);
            Wire.WriteString(w, Roster1);
        }
    }

    internal sealed class UnitDesc
    {
        public int Id;
        public int Team;
        public int Role;
        public string Name = "";
        public string Primary = "";
        public string Pistol = "";
        public string Third = "";
        public string GrenadeType = "";
        public string BombBag = "mixed";
        public string Uniform = "";
        public int Grenades;
        public Vector3 Position;
        public float Yaw;

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            w.Write(Team);
            w.Write(Role);
            Wire.WriteString(w, Name);
            Wire.WriteString(w, Primary);
            Wire.WriteString(w, Pistol);
            Wire.WriteString(w, Third);
            Wire.WriteString(w, GrenadeType);
            Wire.WriteString(w, BombBag);
            Wire.WriteString(w, Uniform);
            w.Write(Grenades);
            Wire.WriteVector3(w, Position);
            w.Write(Yaw);
        }

        public static UnitDesc Read(BinaryReader r)
        {
            return new UnitDesc
            {
                Id = r.ReadInt32(),
                Team = r.ReadInt32(),
                Role = r.ReadInt32(),
                Name = Wire.ReadString(r),
                Primary = Wire.ReadString(r),
                Pistol = Wire.ReadString(r),
                Third = Wire.ReadString(r),
                GrenadeType = Wire.ReadString(r),
                BombBag = Wire.ReadString(r),
                Uniform = Wire.ReadString(r),
                Grenades = r.ReadInt32(),
                Position = Wire.ReadVector3(r),
                Yaw = r.ReadSingle()
            };
        }
    }

    internal sealed class PartState
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    internal sealed class UnitState
    {
        public int Id;
        public bool Dead;
        public bool ClientControlled;
        public float Health;
        public int VehicleId = -1;
        public int VehicleSeat = -1;
        public int RideStage;
        public int HeldWeapon;
        public int Rounds;
        public int Spare;
        public float ReloadProgress;
        public float ReloadDuration;
        public int Rockets = -1;
        public int Grenades = -1;
        public bool Alive = true;
        public bool Downed;
        public ActiveRagdollPhase Phase;
        public float BloodLost;
        public float Consciousness;
        public float Pressure;
        public TreatmentState Treatment;
        public SyncWound[] Wounds = Array.Empty<SyncWound>();
        public List<PartState> Parts = new List<PartState>(15);
        public PartState[] HostArmPose;
        public bool[] HasRifle = new bool[4];
        public PartState[] Rifles = new PartState[4];
        public string[] WeaponIds = new string[4];
        public byte[] WeaponFlags = new byte[4];
    }

    internal sealed class VehicleState
    {
        public int Id;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public bool Wrecked;
        public bool HasGun;
        public float GunYaw;
        public float GunPitch;
        public float GunKick;
        public PartState[] Wheels = Array.Empty<PartState>();
        public bool HasSteering;
        public Quaternion Steering;
    }

    internal sealed class VehicleDesc
    {
        public int Id;
        public string Kind = "";
        public int Team;
        public Vector3 Position;
        public Quaternion Rotation;

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            Wire.WriteString(w, Kind);
            w.Write(Team);
            Wire.WriteVector3(w, Position);
            Wire.WriteQuaternion(w, Rotation);
        }

        public static VehicleDesc Read(BinaryReader r)
        {
            return new VehicleDesc
            {
                Id = r.ReadInt32(),
                Kind = Wire.ReadString(r),
                Team = r.ReadInt32(),
                Position = Wire.ReadVector3(r),
                Rotation = Wire.ReadQuaternion(r)
            };
        }
    }

    internal sealed class InputPacket
    {
        public int Id;
        public Vector3 Move;
        public Vector3 AimPoint;
        public Vector3 SightDirection;
        public float SightElevation;
        public float SightWindage;
        public bool Run;
        public bool Crouch;
        public bool Aim;
        public bool Fire;
        public bool Reload;
        public bool PickUp;
        public bool Drag;
        public bool Throw;
        public bool Jump;
        public bool Prone;
        public bool FirstPerson;
        public bool Brake;
        public bool SemiAuto;
        public int Weapon;
        public float Lean;
        public float Throttle;
        public float Steer;
        public float RestAt;
        public float UseAt;
        public float SeatAt;
        public float BandageAt;
        public float InjectAt;
        public float MedicAt;
        public int SeatTo;
        public float TriggerAt;
        public uint Seq;

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            Wire.WriteVector3(w, Move);
            Wire.WriteVector3(w, AimPoint);
            Wire.WriteVector3(w, SightDirection);
            w.Write(SightElevation);
            w.Write(SightWindage);
            w.Write(Run);
            w.Write(Crouch);
            w.Write(Aim);
            w.Write(Fire);
            w.Write(Reload);
            w.Write(PickUp);
            w.Write(Drag);
            w.Write(Throw);
            w.Write(Jump);
            w.Write(Prone);
            w.Write(FirstPerson);
            w.Write(Brake);
            w.Write(SemiAuto);
            w.Write(Weapon);
            w.Write(Lean);
            w.Write(Throttle);
            w.Write(Steer);
            w.Write(RestAt);
            w.Write(UseAt);
            w.Write(SeatAt);
            w.Write(BandageAt);
            w.Write(InjectAt);
            w.Write(MedicAt);
            w.Write(SeatTo);
            w.Write(TriggerAt);
            w.Write(Seq);
        }

        public static InputPacket Read(BinaryReader r)
        {
            return new InputPacket
            {
                Id = r.ReadInt32(),
                Move = Wire.ReadVector3(r),
                AimPoint = Wire.ReadVector3(r),
                SightDirection = Wire.ReadVector3(r),
                SightElevation = r.ReadSingle(),
                SightWindage = r.ReadSingle(),
                Run = r.ReadBoolean(),
                Crouch = r.ReadBoolean(),
                Aim = r.ReadBoolean(),
                Fire = r.ReadBoolean(),
                Reload = r.ReadBoolean(),
                PickUp = r.ReadBoolean(),
                Drag = r.ReadBoolean(),
                Throw = r.ReadBoolean(),
                Jump = r.ReadBoolean(),
                Prone = r.ReadBoolean(),
                FirstPerson = r.ReadBoolean(),
                Brake = r.ReadBoolean(),
                SemiAuto = r.ReadBoolean(),
                Weapon = r.ReadInt32(),
                Lean = r.ReadSingle(),
                Throttle = r.ReadSingle(),
                Steer = r.ReadSingle(),
                RestAt = r.ReadSingle(),
                UseAt = r.ReadSingle(),
                SeatAt = r.ReadSingle(),
                BandageAt = r.ReadSingle(),
                InjectAt = r.ReadSingle(),
                MedicAt = r.ReadSingle(),
                SeatTo = r.ReadInt32(),
                TriggerAt = r.ReadSingle(),
                Seq = r.ReadUInt32()
            };
        }
    }

    internal static class Wire
    {
        public static void WriteString(BinaryWriter w, string s)
        {
            w.Write(s ?? "");
        }

        public static string ReadString(BinaryReader r)
        {
            return r.ReadString();
        }

        public static void WriteVector3(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        public static Vector3 ReadVector3(BinaryReader r)
        {
            return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        }

        public static void WriteQuaternion(BinaryWriter w, Quaternion q)
        {
            w.Write(q.x);
            w.Write(q.y);
            w.Write(q.z);
            w.Write(q.w);
        }

        public static Quaternion ReadQuaternion(BinaryReader r)
        {
            return new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        }
    }

    internal static class GameAccess
    {
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static readonly FieldInfo EntriesField = typeof(SandboxEditor).GetField("entries", AnyInstance);
        public static readonly FieldInfo SelectedField = typeof(SandboxEditor).GetField("selected", AnyInstance);
        public static readonly FieldInfo EditingField = typeof(SandboxEditor).GetField("editing", AnyInstance);
        public static readonly FieldInfo NextIdField = typeof(SandboxEditor).GetField("nextId", AnyInstance);
        public static readonly FieldInfo NextGroupField = typeof(SandboxEditor).GetField("nextGroup", AnyInstance);
        public static readonly FieldInfo DirectorField = typeof(SandboxEditor).GetField("director", AnyInstance);
        public static readonly FieldInfo TeamField = typeof(SandboxEditor).GetField("team", AnyInstance);
        public static readonly FieldInfo TeamPillsField = typeof(SandboxEditor).GetField("teamPills", AnyInstance);
        public static readonly MethodInfo LiveMethod = typeof(SandboxEditor).GetMethod("Live", AnyInstance, null, new[] { typeof(SandboxEditor.Entry), typeof(bool) }, null);
        public static readonly MethodInfo UpdateUiMethod = typeof(SandboxEditor).GetMethod("UpdateUI", AnyInstance, null, Type.EmptyTypes, null);
        public static readonly FieldInfo CanvasField = typeof(SandboxEditor).GetField("canvas", AnyInstance);
        public static readonly MethodInfo KillMethod = typeof(SandboxEditor).GetMethod("Kill", AnyInstance, null, new[] { typeof(SandboxEditor.Entry) }, null);
        public static readonly FieldInfo RideStageField = typeof(ArenaTarget).GetField("rideStage", AnyInstance);
        public static readonly PropertyInfo VehicleProp = typeof(ArenaTarget).GetProperty("Vehicle", AnyInstance);
        public static readonly PropertyInfo VehicleSeatProp = typeof(ArenaTarget).GetProperty("VehicleSeat", AnyInstance);
        private static readonly PropertyInfo VehicleWreckedProp = typeof(Vehicle).GetProperty("Wrecked", AnyInstance);
        public static readonly PropertyInfo LastShotTimeProp = typeof(CombatBrain).GetProperty("LastShotTime", AnyInstance);
        public static readonly PropertyInfo DeadProp = typeof(RagdollBody).GetProperty("Dead", AnyInstance);
        public static readonly MethodInfo VehicleCreateMethod = typeof(Vehicle).GetMethod("Create",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
            new[] { typeof(Type), typeof(Vector3), typeof(Quaternion), typeof(int) }, null);
        public static readonly FieldInfo GunYawField = typeof(GunMount).GetField("yaw", AnyInstance);
        public static readonly FieldInfo GunPitchField = typeof(GunMount).GetField("pitch", AnyInstance);
        public static readonly FieldInfo GunKickField = typeof(GunMount).GetField("kick", AnyInstance);
        public static readonly FieldInfo VehicleWheelsField = typeof(Vehicle).GetField("wheelModels", AnyInstance);
        public static readonly FieldInfo VehicleSteeringField = typeof(Vehicle).GetField("steering", AnyInstance);

        public static List<SandboxEditor.Entry> Entries(SandboxEditor ed)
        {
            return EntriesField.GetValue(ed) as List<SandboxEditor.Entry>;
        }

        public static List<SandboxEditor.Entry> Selected(SandboxEditor ed)
        {
            return SelectedField.GetValue(ed) as List<SandboxEditor.Entry>;
        }

        public static bool Editing(SandboxEditor ed)
        {
            return ed != null && (bool)EditingField.GetValue(ed);
        }

        public static BattleDirector Director(SandboxEditor ed)
        {
            return DirectorField.GetValue(ed) as BattleDirector;
        }

        public static int GetEditorTeam(SandboxEditor ed)
        {
            return TeamField != null ? (int)TeamField.GetValue(ed) : 0;
        }

        public static void SetEditorTeam(SandboxEditor ed, int team)
        {
            TeamField?.SetValue(ed, Mathf.Clamp(team, 0, 1));
        }

        public static void RestrictEditorTeam(SandboxEditor ed, int side)
        {
            if (side >= 0)
            {
                SetEditorTeam(ed, side);
            }
            Image[] pills = TeamPillsField != null ? TeamPillsField.GetValue(ed) as Image[] : null;
            if (pills == null)
            {
                return;
            }
            for (int i = 0; i < pills.Length; i++)
            {
                if (pills[i] == null)
                {
                    continue;
                }
                Button button = pills[i].GetComponent<Button>();
                if (button != null)
                {
                    button.interactable = side < 0 || i == side;
                }
            }
        }

        public static void ShowEditorCanvas(SandboxEditor ed)
        {
            if (ed == null)
            {
                return;
            }
            try
            {
                Canvas canvas = CanvasField != null ? CanvasField.GetValue(ed) as Canvas : null;
                if (canvas != null)
                {
                    canvas.enabled = true;
                }
                if (UpdateUiMethod != null)
                {
                    UpdateUiMethod.Invoke(ed, null);
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("ShowEditorCanvas failed: " + ex.Message);
            }
        }

        public static void HideEditorCanvas(SandboxEditor ed)
        {
            try
            {
                if (UpdateUiMethod != null)
                {
                    UpdateUiMethod.Invoke(ed, null);
                }
                Canvas canvas = CanvasField != null ? CanvasField.GetValue(ed) as Canvas : null;
                if (canvas != null)
                {
                    canvas.enabled = false;
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("HideEditorCanvas failed: " + ex.Message);
            }
        }

        public static void SetNextIds(SandboxEditor ed, int nextId, int nextGroup)
        {
            int currentId = (int)NextIdField.GetValue(ed);
            int currentGroup = (int)NextGroupField.GetValue(ed);
            NextIdField.SetValue(ed, Mathf.Max(currentId, nextId));
            NextGroupField.SetValue(ed, Mathf.Max(currentGroup, nextGroup));
        }

        public static void Live(SandboxEditor ed, SandboxEditor.Entry entry, bool flash)
        {
            LiveMethod.Invoke(ed, new object[] { entry, flash });
        }

        public static void Kill(SandboxEditor ed, SandboxEditor.Entry entry)
        {
            KillMethod.Invoke(ed, new object[] { entry });
        }

        public static int NextId(SandboxEditor ed)
        {
            return (int)NextIdField.GetValue(ed);
        }

        public static int NextGroup(SandboxEditor ed)
        {
            return (int)NextGroupField.GetValue(ed);
        }

        public static void SetEditing(SandboxEditor ed, bool value)
        {
            EditingField.SetValue(ed, value);
        }

        public static int GetRideStage(ArenaTarget target)
        {
            return !target || !target.Vehicle ? 0 : target.Seated ? 1 : target.Dismounting ? 2 : 0;
        }

        public static void SetVehicleWrecked(Vehicle vehicle, bool wrecked)
        {
            if (vehicle.Wrecked != wrecked)
            {
                VehicleWreckedProp?.SetValue(vehicle, wrecked, null);
            }
        }

        public static void SetVehicle(ArenaTarget target, Vehicle vehicle, int seat, int rideStage)
        {
            if (target == null)
            {
                return;
            }
            Vehicle previous = target.Vehicle;
            int previousSeat = target.VehicleSeat;
            if (previous != null && previousSeat >= 0 && previousSeat < previous.Riders.Length &&
                previous.Riders[previousSeat] == target)
            {
                previous.Riders[previousSeat] = null;
            }
            if (vehicle != null && seat >= 0 && seat < vehicle.Riders.Length)
            {
                vehicle.Riders[seat] = target;
            }
            VehicleProp?.SetValue(target, vehicle, null);
            VehicleSeatProp?.SetValue(target, seat, null);
            if (RideStageField != null)
            {
                RideStageField.SetValue(target, vehicle ? rideStage : 0);
            }
        }

        private const BindingFlags RiflePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo RifleReloadStart = typeof(CarriedRifle).GetField("reloadStart", RiflePrivate);
        private static readonly FieldInfo RifleReloadDuration = typeof(CarriedRifle).GetField("reloadDuration", RiflePrivate);

        public static float GetReloadDuration(CarriedRifle rifle)
        {
            return (float)(RifleReloadDuration?.GetValue(rifle) ?? 0f);
        }

        public static void SetReplicaReload(CarriedRifle rifle, float progress, float duration)
        {
            if (progress <= 0f || duration <= 0f)
            {
                if (rifle.ReloadProgress != 0f) RifleReloadDuration?.SetValue(rifle, 0f);
                return;
            }
            if (rifle.ReloadProgress == 0f)
                rifle.BeginReload(duration);
            if (Mathf.Abs(rifle.ReloadProgress - progress) > 0.075f)
                RifleReloadStart?.SetValue(rifle, Time.time - progress * duration);
        }

        public static void SetLastShotTime(CombatBrain brain, float time)
        {
            try
            {
                LastShotTimeProp?.GetSetMethod(true)?.Invoke(brain, new object[] { time });
            }
            catch
            {
            }
        }

        public static void SetDead(RagdollBody body, bool dead)
        {
            if (body == null)
            {
                return;
            }
            try
            {
                MethodInfo setter = DeadProp?.GetSetMethod(true);
                if (setter != null)
                {
                    setter.Invoke(body, new object[] { dead });
                    return;
                }
            }
            catch
            {
            }
            try
            {
                if (dead)
                {
                    body.Kill();
                }
                else
                {
                    body.Revive();
                }
            }
            catch
            {
            }
        }

        public static Transform[] GetWheels(Vehicle vehicle)
        {
            if (vehicle == null || VehicleWheelsField == null)
            {
                return new Transform[0];
            }
            Transform[] wheels = VehicleWheelsField.GetValue(vehicle) as Transform[];
            return wheels ?? new Transform[0];
        }

        public static Transform GetSteering(Vehicle vehicle)
        {
            if (vehicle == null || VehicleSteeringField == null)
            {
                return null;
            }
            return VehicleSteeringField.GetValue(vehicle) as Transform;
        }

        public static void SetGunAngles(GunMount gun, float yaw, float pitch, float kick)
        {
            if (gun == null)
            {
                return;
            }
            try
            {
                GunYawField?.SetValue(gun, yaw);
                GunPitchField?.SetValue(gun, pitch);
                GunKickField?.SetValue(gun, kick);
                gun.Visual();
            }
            catch
            {
            }
        }

        public static Vehicle CreateVehicle(string typeName, Vector3 position, Quaternion rotation, int team)
        {
            if (VehicleCreateMethod == null || string.IsNullOrEmpty(typeName))
            {
                return null;
            }
            try
            {
                Type type = typeof(Vehicle).Assembly.GetType(typeName);
                if (type == null || !typeof(Vehicle).IsAssignableFrom(type))
                {
                    return null;
                }
                return VehicleCreateMethod.Invoke(null, new object[] { type, position, rotation, team }) as Vehicle;
            }
            catch (Exception ex)
            {
                Plugin.Warn("CreateVehicle failed: " + ex.Message);
                return null;
            }
        }

        public static string RosterJson(int team)
        {
            TeamRoster roster = BattleSetup.Teams != null && team >= 0 && team < BattleSetup.Teams.Length
                ? BattleSetup.Teams[team]
                : null;
            if (roster == null && team >= 0)
            {
                try
                {
                    if (Rosters.Teams != null && team < Rosters.Teams.Count)
                    {
                        roster = Rosters.Teams[team];
                    }
                }
                catch
                {
                }
            }
            return roster != null ? JsonUtility.ToJson(roster) : "";
        }

        public static bool ApplyRosterJson(int team, string json)
        {
            if (team < 0 || team >= BattleSetup.Teams.Length || string.IsNullOrEmpty(json))
            {
                return false;
            }
            try
            {
                TeamRoster roster = JsonUtility.FromJson<TeamRoster>(json);
                if (roster == null)
                {
                    return false;
                }
                BattleSetup.Teams[team] = roster;
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Warn("Bad roster json: " + ex.Message);
                return false;
            }
        }

        public static void RefreshBrainEquipment(CombatBrain brain, UnitDesc desc)
        {
            if (!brain)
            {
                return;
            }
            try
            {
                brain.name = string.IsNullOrEmpty(desc.Name) ? brain.name : desc.Name;
                brain.Team = Mathf.Clamp(desc.Team, 0, 1);
                brain.Duty = (CombatBrain.Role)desc.Role;
                brain.PlannedRole = (CombatBrain.Role)desc.Role;
                if (!string.IsNullOrEmpty(desc.Primary))
                {
                    brain.Equip(desc.Primary, desc.Pistol, desc.Grenades,
                        string.IsNullOrEmpty(desc.GrenadeType) ? null : desc.GrenadeType,
                        string.IsNullOrEmpty(desc.Third) ? "none" : desc.Third,
                        string.IsNullOrEmpty(desc.BombBag) ? "mixed" : desc.BombBag);
                }
                Bottom.ApplyRoleSafe(brain);
                if (!string.IsNullOrEmpty(desc.Uniform))
                {
                    UniformCatalog.Entry uniform = Factions.Uniform(desc.Uniform);
                    if (uniform != null)
                    {
                        RagdollBody prefabBody = null;
                        BattleDirector director = BattleDirector.Instance;
                        if (director != null && director.SoldierPrefab != null)
                        {
                            prefabBody = director.SoldierPrefab.GetComponent<RagdollBody>();
                        }
                        UniformSkin.Wear(brain.gameObject, uniform, prefabBody);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("RefreshBrainEquipment failed: " + ex.Message);
            }
        }

        public static UnitDesc DescribeBrain(CombatBrain brain)
        {
            if (brain == null)
            {
                return null;
            }
            ArenaTarget target = brain.Body;
            RagdollBody body = target != null ? target.Body : null;
            UniformSkin skin = brain.GetComponent<UniformSkin>();
            UnitDesc d = new UnitDesc
            {
                Id = 0,
                Team = brain.Team,
                Role = (int)brain.Duty,
                Name = brain.name ?? "",
                Primary = brain.Primary ? brain.Primary.Def.Id : "",
                Pistol = brain.Sidearm ? brain.Sidearm.Def.Id : "",
                Third = brain.Shotgun ? brain.Shotgun.Def.Id : "",
                GrenadeType = brain.GrenadeType != null ? brain.GrenadeType.Id : "",
                BombBag = brain.BombBag ?? "mixed",
                Uniform = skin != null ? skin.Uniform ?? "" : "",
                Grenades = brain.Grenades,
                Position = body != null && body.Pelvis != null ? body.Pelvis.Body.position : (brain.transform ? brain.transform.position : Vector3.zero),
                Yaw = body != null && body.Pelvis != null ? body.Pelvis.Body.rotation.eulerAngles.y : 0f
            };
            return d;
        }
    }

    internal static class Bottom
    {
        public static void ApplyRoleSafe(CombatBrain brain)
        {
            try
            {
                if (BattleDirector.Instance != null)
                {
                    BattleDirector.Instance.ApplyRole(brain);
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn("ApplyRole failed: " + ex.Message);
            }
        }
    }
}
