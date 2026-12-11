using System;
using System.IO;
using System.Reflection;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    internal sealed partial class MultiplayerManager
    {
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        private static readonly FieldInfo SteamPlugin = typeof(SteamSound).GetField("plugin", StaticPrivate);
        private static readonly FieldInfo SteamPluginFrame = typeof(SteamSound).GetField("pluginFrame", StaticPrivate);
        private static readonly MethodInfo ShowHitMarker = typeof(BattleUI).GetMethod("OnHit", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo HitMarkerLethal = typeof(BattleUI).GetField("hitKill", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LastShotReaction = typeof(ReconstructionDemo).GetField("lastReaction", BindingFlags.Instance | BindingFlags.NonPublic);
        private ReconstructionDemo effectsHost;
        private int hostExplosionCount;
        private int shotsSent;
        private int shotsReceived;
        private int hitsReceived;
        private int explosionsReceived;
        private bool nativeAudioFallback;
        private bool testGlockReported;
        private string testAudioEvent;
        private int testAudioCounter;
        private float testAudioReportAt;

        private void WatchTestAudio(string kind)
        {
            if ((!testHost && !testClient) || !Plugin.TestCombatFeedback || Acoustics.Instance == null)
            {
                return;
            }

            testAudioEvent = kind;
            testAudioCounter = Acoustics.Instance.Played;
            testAudioReportAt = Time.unscaledTime + 1.25f;
        }

        private void RunCombatFeedbackTest()
        {
            if (!Plugin.TestCombatFeedback || !battleActive)
            {
                return;
            }

            if (testHost && !testGlockReported && ClientControlledBrain != null && ClientControlledBrain.Body != null)
            {
                ArenaTarget shooter = ClientControlledBrain.Body;
                CarriedRifle rifle = shooter.Rifle;
                if (rifle != null && rifle.Def.Id == "g17")
                {
                    testGlockReported = true;
                    WatchTestAudio("G17");
                    Director.Host.Report(rifle.Muzzle, rifle.Def, shooter);
                    Plugin.Info("TEST: native G17 sound report for client-controlled soldier");
                }
            }

            if (testAudioEvent != null && Acoustics.Instance != null && Time.unscaledTime >= testAudioReportAt)
            {
                Plugin.Info("TEST: " + testAudioEvent + " acoustics Played delta=" +
                    (Acoustics.Instance.Played - testAudioCounter) + " fallback=" + nativeAudioFallback);
                testAudioEvent = null;
            }
        }


        private void RepairAudioBackend()
        {
            if (nativeAudioFallback || SteamPlugin == null || SteamPluginFrame == null || !SteamSound.Plugin)
            {
                return;
            }

            Type managerType = Type.GetType("SteamAudio.SteamAudioManager, SteamAudioUnity", false);
            PropertyInfo simulator = managerType?.GetProperty("Simulator", BindingFlags.Static | BindingFlags.Public);
            if (simulator == null)
            {
                return;
            }

            try
            {
                if (simulator.GetValue(null, null) != null)
                {
                    return;
                }
            }
            catch (TargetInvocationException)
            {
                // The plugin getter dereferences its singleton even when startup failed.
            }

            SteamPlugin.SetValue(null, false);
            SteamPluginFrame.SetValue(null, 0);
            nativeAudioFallback = true;
            Plugin.Warn("Steam Audio initialization failed. Using Unity 3D audio for this run.");
        }

        private void ApplyShotHook()
        {
            ReconstructionDemo host = Director != null ? Director.Host : null;
            if (host == null || effectsHost == host)
            {
                return;
            }

            RemoveShotHook();
            effectsHost = host;
            hostExplosionCount = host.ExplosionCount;
            effectsHost.ShotFired += OnHostShotFired;
            ReconstructionDemo.Hit += OnHostBodyHit;
        }

        private void RemoveShotHook()
        {
            if (ReferenceEquals(effectsHost, null))
            {
                return;
            }

            effectsHost.ShotFired -= OnHostShotFired;
            ReconstructionDemo.Hit -= OnHostBodyHit;
            effectsHost = null;
        }

        private void OnHostShotFired(Vector3 muzzle, ArenaTarget shooter)
        {
            if (!IsHost || !Connected || !battleActive || effectsHost == null)
            {
                return;
            }

            int explosionCount = effectsHost.ExplosionCount;
            if (explosionCount != hostExplosionCount)
            {
                hostExplosionCount = explosionCount;
                WatchTestAudio("explosion");
                if (testHost && (Plugin.TestClientActions || Plugin.TestCloseExplosion || Plugin.TestDroneRole.Length != 0))
                {
                    Plugin.Info("TEST: host registered explosion at " + muzzle);
                }
                Send(MsgType.Explosion, w => Wire.WriteVector3(w, muzzle));
                return;
            }

            GunMount mounted = shooter != null && shooter.SeatRole == SeatRole.Gunner && shooter.Vehicle != null
                ? shooter.Vehicle.Gun : null;
            CarriedRifle rifle = shooter != null ? shooter.Rifle : null;
            WeaponDef def = mounted != null ? mounted.Def : rifle != null ? rifle.Def : null;
            Vector3 direction = mounted != null ? mounted.BoreRotation * Vector3.forward
                : rifle != null ? rifle.Bore : shooter != null ? shooter.transform.forward : Vector3.forward;
            int id = shooter != null ? GetBrainId(shooter.Brain) : -1;
            bool burst = mounted == null && rifle != null && def != null && Time.time - rifle.LastShotAt < def.Interval * 1.7f;
            Send(MsgType.Shot, w =>
            {
                w.Write(id);
                Wire.WriteVector3(w, muzzle);
                Wire.WriteVector3(w, direction);
                Wire.WriteString(w, def?.Id ?? "");
                w.Write(burst);
            });
            shotsSent++;
            if (Plugin.Verbose && shotsSent % 20 == 0)
            {
                Plugin.Info("Shots sent: " + shotsSent);
            }
        }

        private void HandleShot(BinaryReader r)
        {
            if (!IsClient || !battleActive)
            {
                return;
            }

            int id = r.ReadInt32();
            Vector3 muzzle = Wire.ReadVector3(r);
            Vector3 direction = Wire.ReadVector3(r);
            string weapon = Wire.ReadString(r);
            bool burst = r.ReadBoolean();
            if (weapon == "g17" && id == LocalPossessedId && !testGlockReported)
            {
                testGlockReported = true;
                WatchTestAudio("G17");
            }
            WeaponDef def = weapon == GunMount.Kpvt.Id ? GunMount.Kpvt
                : weapon == GunMount.M2.Id ? GunMount.M2 : WeaponCatalog.Get(weapon);
            ShotEffects.Instance?.Flash(muzzle, direction, def);
            if (Acoustics.Instance != null)
            {
                AudioClip clip = def != null ? WeaponSounds.ShotOf(def, UnityEngine.Random.Range(0, 64), burst) : null;
                float loudness = def != null ? def.Loudness * (clip ? WeaponSounds.LevelOf(def) : 1f) : 1f;
                Acoustics.Instance.Gunshot(muzzle, def?.Sound ?? GunSound.Rifle, loudness, id, def?.Pitch ?? 1f, clip);
            }

            if (id == LocalPossessedId && BrainsById.TryGetValue(id, out CombatBrain brain) && brain)
            {
                GameAccess.SetLastShotTime(brain, Time.time);
                CarriedRifle rifle = brain.Body != null ? brain.Body.Rifle : null;
                if (rifle != null && rifle.Def.Id == weapon)
                {
                    if (rifle.enabled)
                    {
                        int rounds = rifle.Rounds;
                        rifle.Fired();
                        rifle.Rounds = rounds;
                    }
                }
            }

            shotsReceived++;
            if (Plugin.Verbose && (shotsReceived == 1 || shotsReceived % 20 == 0))
            {
                Plugin.Info("Shots received: " + shotsReceived + ", last weapon=" + weapon);
            }
        }

        private void HandleExplosion(BinaryReader r)
        {
            if (!IsClient || !battleActive)
            {
                return;
            }

            Vector3 centre = Wire.ReadVector3(r);
            WatchTestAudio("explosion");
            ShotEffects.Instance?.Explosion(centre);
            Acoustics.Instance?.Explosion(centre);
            Director?.Shake(centre, 1f);
            explosionsReceived++;
            if (testClient && (Plugin.TestClientActions || Plugin.TestCloseExplosion || Plugin.TestDroneRole.Length != 0))
            {
                Plugin.Info("TEST: client received explosion at " + centre);
            }
            if (Plugin.Verbose && explosionsReceived % 5 == 0)
            {
                Plugin.Info("Explosions received: " + explosionsReceived);
            }
        }

        private void OnHostBodyHit(ArenaTarget shooter, HitZone zone)
        {
            if (!IsHost || !Connected || !battleActive || !zone || !zone.Owner)
            {
                return;
            }

            ArenaTarget target = zone.Owner.GetComponent<ArenaTarget>();
            int victimId = target != null ? GetBrainId(target.Brain) : -1;
            int part = zone.Owner.Parts.IndexOf(zone);
            if (victimId <= 0 || part < 0 || part > byte.MaxValue)
            {
                return;
            }

            ProtectiveResponse response = target.Response;
            bool currentImpact = response.Wound == zone && response.InjuryAge <= 0.05f;
            string reaction = LastShotReaction?.GetValue(effectsHost) as string;
            string targetPrefix = zone.Owner.name + ": ";
            bool armour = reaction != null && (reaction.StartsWith(targetPrefix + "Plate / ", StringComparison.Ordinal) ||
                reaction.StartsWith(targetPrefix + "Helmet / ", StringComparison.Ordinal));
            bool wound = !armour && (reaction != null || currentImpact);
            bool lethal = zone.Owner.Dead;
            Vector3 offset = currentImpact ? zone.transform.InverseTransformPoint(response.WoundPoint) : Vector3.zero;
            Vector3 outward = currentImpact ? zone.transform.InverseTransformDirection(response.WoundNormal)
                : shooter != null ? zone.transform.InverseTransformDirection((shooter.transform.position - zone.transform.position).normalized)
                : Vector3.forward;
            int shooterId = shooter != null ? GetBrainId(shooter.Brain) : -1;
            Send(MsgType.BodyHit, w =>
            {
                w.Write(shooterId);
                w.Write(victimId);
                w.Write((byte)part);
                Wire.WriteVector3(w, offset);
                Wire.WriteVector3(w, outward);
                w.Write(wound);
                w.Write(lethal);
            });
        }

        private void HandleBodyHit(BinaryReader r)
        {
            if (!IsClient || !battleActive)
            {
                return;
            }

            int shooterId = r.ReadInt32();
            int victimId = r.ReadInt32();
            int part = r.ReadByte();
            Vector3 offset = Wire.ReadVector3(r);
            Vector3 outward = Wire.ReadVector3(r);
            bool wound = r.ReadBoolean();
            bool lethal = r.ReadBoolean();
            if (!BrainsById.TryGetValue(victimId, out CombatBrain brain) || !brain ||
                brain.Body == null || brain.Body.Body == null || part >= brain.Body.Body.Parts.Count)
            {
                return;
            }

            HitZone zone = brain.Body.Body.Parts[part];
            if (zone == null)
            {
                return;
            }
            Vector3 point = zone.transform.TransformPoint(offset);
            Vector3 direction = zone.transform.TransformDirection(outward).normalized;
            BloodDroplets blood = Director != null && Director.Host != null ? Director.Host.Droplets : null;
            if (wound && blood != null)
            {
                // Play the impact without running native damage, triggers or blood loss a second time.
                for (int i = 0; i < 3; i++)
                {
                    blood.Emit(point, direction * (0.6f + i * 0.35f) + UnityEngine.Random.insideUnitSphere * 0.4f,
                        0.06f + 0.015f * i, 0f, DropKind.Puff, victimId, 0.55f);
                }
                for (int i = 0; i < 8; i++)
                {
                    blood.Emit(point, direction * (1.6f + i * 0.1f) + UnityEngine.Random.insideUnitSphere * 1.1f,
                        0.004f, 0f, DropKind.Spray, victimId, 1.1f);
                }
            }
            else
            {
                ShotEffects.Instance?.Puff(point, direction, -direction, !wound);
            }
            KitHoles.Hit(zone, point, -direction, wound ? 1f : 0.5f, false);
            Acoustics.Instance?.Impact(point, wound ? ImpactSound.Flesh : ImpactSound.Metal);
            if (shooterId == LocalPossessedId && shooterId > 0 && Director != null && Director.Possessed != null)
            {
                BattleUI ui = Director.GetComponent<BattleUI>();
                if (ui != null)
                {
                    ShowHitMarker?.Invoke(ui, new object[] { Director.Possessed.Body, zone });
                    if (lethal)
                    {
                        HitMarkerLethal?.SetValue(ui, true);
                    }
                }
            }

            hitsReceived++;
            if (Plugin.Verbose && (hitsReceived == 1 || hitsReceived % 20 == 0))
            {
                Plugin.Info("Body hits received: " + hitsReceived + ", blood=" + wound);
            }
        }
    }
}
