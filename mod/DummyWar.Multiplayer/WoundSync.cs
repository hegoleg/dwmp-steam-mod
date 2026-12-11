using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CombatSandbox;
using CombatSandbox.Demo;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    internal struct SyncWound
    {
        public byte Zone;
        public Vector3 Point;
        public float Severity;
        public byte Flags;

        public bool SameAs(SyncWound other)
        {
            return Zone == other.Zone && Point == other.Point &&
                Mathf.Abs(Severity - other.Severity) < 0.001f && Flags == other.Flags;
        }
    }

    internal sealed class ReplicaWounds
    {
        private static readonly PropertyInfo BloodLost = typeof(Physiology).GetProperty(nameof(Physiology.BloodLost));
        private static readonly PropertyInfo Consciousness = typeof(Physiology).GetProperty(nameof(Physiology.Consciousness));
        private readonly ArenaTarget target;
        private readonly IList<HitZone> parts;
        private readonly WoundBleeding bleeding;
        private SyncWound[] previous = Array.Empty<SyncWound>();

        public ReplicaWounds(ArenaTarget target, IList<HitZone> parts)
        {
            this.target = target;
            this.parts = parts;
            bleeding = target != null && target.Body != null ? target.Body.GetComponent<WoundBleeding>() : null;
        }

        public void Apply(UnitState state)
        {
            if (target == null) return;
            if (Mathf.Abs(target.Vitals.BloodLost - state.BloodLost) >= 0.001f)
                BloodLost?.SetValue(target.Vitals, state.BloodLost, null);
            if (Mathf.Abs(target.Vitals.Consciousness - state.Consciousness) >= 0.001f)
                Consciousness?.SetValue(target.Vitals, state.Consciousness, null);
            if (bleeding == null) return;
            bleeding.Pressure = state.Pressure;
            bleeding.Lying = state.Downed;
            bool changed = previous.Length != state.Wounds.Length;
            for (int i = 0; !changed && i < previous.Length; i++)
                changed = !previous[i].SameAs(state.Wounds[i]);
            if (!changed) return;

            bleeding.ResetWounds();
            foreach (SyncWound wound in state.Wounds)
            {
                if (wound.Zone >= parts.Count || parts[wound.Zone] == null) continue;
                HitZone zone = parts[wound.Zone];
                float scale = zone.Region == BodyRegion.Chest || zone.Region == BodyRegion.Head ? 1.3f :
                    zone.Region == BodyRegion.Thigh ? 1.1f :
                    zone.Region == BodyRegion.Hand || zone.Region == BodyRegion.Foot ? 0.65f : 0.85f;
                Vector3 direction = wound.Point.sqrMagnitude > 0.0001f
                    ? zone.transform.TransformDirection(wound.Point.normalized)
                    : -zone.transform.forward;
                bleeding.RegisterHit(zone, zone.transform.TransformPoint(wound.Point), direction,
                    32f * wound.Severity / scale, (wound.Flags & 1) != 0, (wound.Flags & 2) != 0);
            }
            foreach (SyncWound wound in state.Wounds)
            {
                if (wound.Zone >= parts.Count || parts[wound.Zone] == null) continue;
                if ((wound.Flags & 8) != 0) bleeding.Clamp(parts[wound.Zone]);
                else if ((wound.Flags & 4) != 0) bleeding.Bandage(parts[wound.Zone]);
            }
            if (Plugin.TestWoundClient || Plugin.TestCombatFeedback)
                Plugin.Info("TEST: replica wound state count=" + bleeding.WoundCount + ", open=" + bleeding.OpenWounds);
            previous = state.Wounds;
        }

        public void Step(float dt)
        {
            if (bleeding != null && previous.Length != 0) bleeding.Step(dt);
        }
    }

    internal sealed partial class MultiplayerManager
    {
        private readonly List<WoundBleeding.WoundInfo> woundBuffer = new List<WoundBleeding.WoundInfo>(WoundBleeding.Capacity);
        private readonly List<SyncWound> wireWounds = new List<SyncWound>(WoundBleeding.Capacity);

        private void WriteWoundSnapshot(BinaryWriter w, ArenaTarget target)
        {
            Physiology vitals = target != null ? target.Vitals : null;
            w.Write(vitals != null ? vitals.BloodLost : 0f);
            w.Write(vitals != null ? vitals.Consciousness : 0f);
            w.Write(vitals != null ? vitals.Pressure : 0f);
            WoundBleeding bleeding = target != null && target.Body != null ? target.Body.GetComponent<WoundBleeding>() : null;
            wireWounds.Clear();
            if (bleeding != null && target.Body.Parts != null)
            {
                bleeding.Wounds(woundBuffer);
                foreach (WoundBleeding.WoundInfo wound in woundBuffer)
                {
                    int index = target.Body.Parts.IndexOf(wound.Zone);
                    if (index < 0 || index > byte.MaxValue) continue;
                    wireWounds.Add(new SyncWound
                    {
                        Zone = (byte)index,
                        Point = wound.LocalPoint,
                        Severity = wound.Severity,
                        Flags = (byte)((wound.Arterial ? 1 : 0) | (wound.Venous ? 2 : 0) |
                            (wound.Bandaged ? 4 : 0) | (wound.Clamped ? 8 : 0))
                    });
                }
            }
            w.Write((byte)wireWounds.Count);
            foreach (SyncWound wound in wireWounds)
            {
                w.Write(wound.Zone);
                Wire.WriteVector3(w, wound.Point);
                w.Write(wound.Severity);
                w.Write(wound.Flags);
            }
        }

        private static void ReadWoundSnapshot(BinaryReader r, UnitState state)
        {
            state.BloodLost = r.ReadSingle();
            state.Consciousness = r.ReadSingle();
            state.Pressure = r.ReadSingle();
            int count = r.ReadByte();
            if (count > WoundBleeding.Capacity) throw new IOException("Invalid wound snapshot count");
            if (count == 0) return;
            state.Wounds = new SyncWound[count];
            for (int i = 0; i < count; i++)
            {
                state.Wounds[i] = new SyncWound
                {
                    Zone = r.ReadByte(),
                    Point = Wire.ReadVector3(r),
                    Severity = r.ReadSingle(),
                    Flags = r.ReadByte()
                };
            }
        }
    }
}
