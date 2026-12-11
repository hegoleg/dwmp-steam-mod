using System;
using System.IO;
using System.Reflection;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    internal struct TreatmentState
    {
        public int Aid;
        public int Care;
        public float Progress;
        public int Patient;
        public int Bandages;
        public int Tourniquets;
        public int Injectors;

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Aid);
            w.Write((byte)Care);
            w.Write(Progress);
            w.Write(Patient);
            w.Write((byte)Bandages);
            w.Write((byte)Tourniquets);
            w.Write((byte)Injectors);
        }

        public static TreatmentState Read(BinaryReader r)
        {
            return new TreatmentState
            {
                Aid = r.ReadByte(), Care = r.ReadByte(), Progress = r.ReadSingle(),
                Patient = r.ReadInt32(), Bandages = r.ReadByte(),
                Tourniquets = r.ReadByte(), Injectors = r.ReadByte()
            };
        }
    }

    internal static class SoldierViewSync
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo Aid = typeof(CombatBrain).GetField("aid", PrivateInstance);
        private static readonly FieldInfo AidElapsed = typeof(CombatBrain).GetField("aidTime", PrivateInstance);
        private static readonly FieldInfo AidDuration = typeof(CombatBrain).GetField("aidDuration", PrivateInstance);
        private static readonly FieldInfo IsTreating = typeof(CombatBrain).GetField("treating", PrivateInstance);
        private static readonly FieldInfo Care = typeof(CombatBrain).GetField("care", PrivateInstance);
        private static readonly FieldInfo TreatElapsed = typeof(CombatBrain).GetField("treatTime", PrivateInstance);
        private static readonly FieldInfo TreatDuration = typeof(CombatBrain).GetField("treatDuration", PrivateInstance);
        private static readonly FieldInfo Patient = typeof(CombatBrain).GetField("treatPatient", PrivateInstance);
        private static readonly object[] AidKinds = Enum.GetValues(Aid.FieldType).AsObjects();
        private static readonly object[] CareKinds = Enum.GetValues(Care.FieldType).AsObjects();
        private static readonly FieldInfo LastShot = typeof(BattleDirector).GetField("lastOwnShot", PrivateInstance);

        private static readonly FieldInfo[] CameraInertia =
        {
            CameraField("climbPending"), CameraField("yawPending"), CameraField("burstClimb"),
            CameraField("burstComp"), CameraField("recoverPending")
        };

        private static FieldInfo CameraField(string name) => typeof(BattleDirector).GetField(name, PrivateInstance);

        private static object[] AsObjects(this Array values)
        {
            var copy = new object[values.Length];
            for (int i = 0; i < copy.Length; i++) copy[i] = values.GetValue(i);
            return copy;
        }

        public static TreatmentState ReadTreatment(CombatBrain brain)
        {
            int aid = brain.Aiding ? Convert.ToInt32(Aid.GetValue(brain)) : 0;
            float progress = aid != 0 ? brain.AidProgress : brain.TreatProgress;
            int care = aid == 0 && progress > 0f ? Convert.ToInt32(Care.GetValue(brain)) : 0;
            return new TreatmentState
            {
                Aid = aid, Care = care, Progress = progress,
                Patient = care != 0 ? MultiplayerManager.Instance.GetBrainId(Patient.GetValue(brain) as CombatBrain) : -1,
                Bandages = Mathf.Clamp(brain.Bandages, 0, 255),
                Tourniquets = Mathf.Clamp(brain.Tourniquets, 0, 255),
                Injectors = Mathf.Clamp(brain.Injectors, 0, 255)
            };
        }

        public static void ApplyTreatment(CombatBrain brain, TreatmentState state)
        {
            brain.Bandages = state.Bandages;
            brain.Tourniquets = state.Tourniquets;
            brain.Injectors = state.Injectors;
            if (state.Aid != 0 || brain.Aiding)
            {
                Aid.SetValue(brain, AidKinds[Mathf.Clamp(state.Aid, 0, AidKinds.Length - 1)]);
                AidDuration.SetValue(brain, 1f);
                AidElapsed.SetValue(brain, state.Aid != 0 ? state.Progress : 0f);
            }
            if (state.Care != 0 || brain.TreatProgress > 0f)
            {
                Care.SetValue(brain, CareKinds[Mathf.Clamp(state.Care, 0, CareKinds.Length - 1)]);
                IsTreating.SetValue(brain, state.Care != 0);
                TreatDuration.SetValue(brain, 1f);
                TreatElapsed.SetValue(brain, state.Care != 0 ? state.Progress : 0f);
                MultiplayerManager.Instance.BrainsById.TryGetValue(state.Patient, out CombatBrain patient);
                Patient.SetValue(brain, state.Care != 0 ? patient : null);
            }
        }

        public static void ResetCamera(BattleDirector director, CombatBrain brain)
        {
            LastShot?.SetValue(director, brain.LastShotTime);
            foreach (FieldInfo field in CameraInertia) field?.SetValue(director, 0f);
            CameraField("cheekSet")?.SetValue(director, false);
            CameraField("punch")?.SetValue(director, Vector3.zero);
            CameraField("punchVelocity")?.SetValue(director, Vector3.zero);
        }

    }

    internal sealed partial class MultiplayerManager
    {
        private void WriteTreatmentSnapshot(BinaryWriter w, CombatBrain brain)
        {
            SoldierViewSync.ReadTreatment(brain).Write(w);
        }

        private void ResetPossessionView(CombatBrain brain)
        {
            SoldierViewSync.ResetCamera(Director, brain);
            brain.Input = NeutralInput(brain);
            brain.TriggerPulled = -10f;
        }

        private bool testSightAligned;
        private bool testAidVisible;
        private bool testAidSent;
        private float testAidSentAt = -10f;
        private int testSoldierSwitches;
        private float nextTestSoldierSwitchAt;
        private static readonly FieldInfo NativeAidBar = typeof(BattleUI).GetField("tAidLine",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo NativeSelectSoldier = typeof(BattleDirector).GetMethod("SoldierUnder",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private bool testTeammateSelectable;

        private void QueueSoldierViewTest(CombatBrain brain, ref PlayerInput input)
        {
            input.Move = Vector3.zero;
            if (!testAidSent && brain.Body != null && brain.Body.GetComponent<WoundBleeding>() is WoundBleeding bleeding &&
                bleeding.OpenWounds > 0)
            {
                testAidSent = true;
                testAidSentAt = Time.time;
                nextTestSoldierSwitchAt = Time.unscaledTime + 5f;
                Plugin.Info("TEST: client presses bandage");
            }
            if (testAidSent && testSoldierSwitches == 0) input.BandageAt = testAidSentAt;
        }

        private void ApplyLocalSightPose()
        {
            if (!IsClient || !Connected || !battleActive || localDrone != null || Director == null ||
                !Director.Possessed || confirmedClientUnitId != LocalPossessedId) return;

            CombatBrain brain = Director.Possessed;
            CarriedRifle rifle = brain.Body != null ? brain.Body.Rifle : null;
            bool aligned = Director.FirstPerson && brain.Input.Aim && rifle && rifle.enabled && rifle.Held &&
                Vector3.Distance(rifle.transform.position, brain.Body.Body.Hands[1].transform.position) < 0.4f;
            if (!testClient || !Plugin.TestSoldierView) return;
            if (aligned && !testSightAligned)
            {
                testSightAligned = true;
                Plugin.Info("TEST: native first-person rifle renderer active, weapon follows the hand");
            }
            if (!testAidVisible && brain.AidProgress > 0f)
            {
                BattleUI ui = UnityEngine.Object.FindFirstObjectByType<BattleUI>();
                if (ui != null && NativeAidBar?.GetValue(ui) is Component bar &&
                    bar.gameObject.activeInHierarchy && bar.transform is RectTransform meter && meter.sizeDelta.x > 0f)
                {
                    testAidVisible = true;
                    Plugin.Info("TEST: native bandage progress bar visible at " + brain.AidProgress);
                }
            }
            if (!testTeammateSelectable && NativeSelectSoldier != null)
            {
                foreach (CombatBrain teammate in CombatBrain.All)
                {
                    if (!teammate || teammate == brain || teammate.Team != LocalSide || !teammate.Alive) continue;
                    Vector3 head = teammate.Body.Body.Head.transform.position;
                    var ray = new Ray(head + Vector3.up * 0.9f, Vector3.down);
                    if (NativeSelectSoldier.Invoke(Director, new object[] { ray }) as CombatBrain != teammate) continue;
                    testTeammateSelectable = true;
                    Plugin.Info("TEST: native spectator selection resolved own soldier " + GetBrainId(teammate));
                    break;
                }
            }
            if (testAidSent && testSoldierSwitches < 3 && Time.unscaledTime >= nextTestSoldierSwitchAt)
            {
                int before = LocalPossessedId;
                PossessNextForLocalPlayer();
                if (LocalPossessedId != before)
                {
                    testSoldierSwitches++;
                    Plugin.Info("TEST: client switched own soldier from " + before + " to " + LocalPossessedId);
                }
                nextTestSoldierSwitchAt = Time.unscaledTime + 0.8f;
            }
            else if (testSoldierSwitches == 3 && Cooperative && brain.Team == 1 &&
                Time.unscaledTime >= nextTestSoldierSwitchAt)
            {
                testSoldierSwitches++;
                SendSide(0);
                if (Director.Possessed && Director.Possessed.Team == 0)
                    Plugin.Info("TEST: client picked Alpha through the side button action");
            }
        }

        private static void ApplyRemoteSightPose(CombatBrain brain, InputPacket input)
        {
            ArenaTarget body = brain.Body;
            CarriedRifle rifle = body != null ? body.Rifle : null;
            if (!rifle || !rifle.Held) return;
            rifle.Elevation = Mathf.Clamp(input.SightElevation, -5f, 30f);
            rifle.Windage = Mathf.Clamp(input.SightWindage, -10f, 10f);
            if (!input.Aim || !input.FirstPerson || body.Vehicle || body.Phase != ActiveRagdollPhase.Walking ||
                rifle.ReloadProgress > 0f) return;

            Vector3 forward = input.SightDirection;
            float length = forward.sqrMagnitude;
            if (!(length > 0.5f && length < 1.5f)) return;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Quaternion look = Quaternion.LookRotation(forward);
            RagdollBody ragdoll = body.Body;
            if (rifle.Pistol)
            {
                rifle.DriveToEye(ragdoll.Head.transform.position + Vector3.up * 0.05f, look);
            }
            else
            {
                Vector3 eye = rifle.Rocket
                    ? ragdoll.Chest.transform.position + Vector3.up * 0.25f +
                        Vector3.Cross(Vector3.up, flat) * 0.11f + flat * 0.3f
                    : CarriedRifle.ShoulderPocket(ragdoll.Chest.transform, flat, body.Prone) + look * rifle.EyeFromButt;
                rifle.DriveToEye(eye, look);
            }
        }
    }
}