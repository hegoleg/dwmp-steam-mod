using System;
using System.Collections.Generic;
using System.IO;
using CombatSandbox.Demo;
using UnityEngine;
using UnityEngine.AI;

namespace DummyWar.Multiplayer
{
    internal sealed class CaptureController : MonoBehaviour
    {
        private static readonly string[] Labels = new string[] { "A", "B", "C" };
        private const float CaptureRate = 0.10f;

        public readonly List<CapturePoint> Points = new List<CapturePoint>();
        public bool HostMode;
        public bool Active;
        public int Winner = -1;

        private MultiplayerManager manager;
        private GameObject root;
        private float lastTick;
        private float nextTick;

        public void Begin(bool host)
        {
            Stop();
            manager = MultiplayerManager.Instance;
            HostMode = host;
            Active = true;
            Winner = -1;
            BattleDirector director = BattleDirector.Instance;
            if (director == null)
            {
                return;
            }
            root = new GameObject("DWMP Capture Points");
            Vector3 a = director.Teams[0].Base != null ? director.Teams[0].Base.position : Vector3.zero;
            Vector3 b = director.Teams[1].Base != null ? director.Teams[1].Base.position : a + Vector3.forward * 80f;
            for (int i = 0; i < Labels.Length; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, 0.25f * (i + 1));
                p = Ground(p);
                CapturePoint point = CapturePoint.Build(root.transform, Labels[i], p, -1, false);
                point.Radius = 8f;
                Points.Add(point);
            }
            lastTick = Time.time;
            nextTick = Time.time + 0.2f;
            if (HostMode)
            {
                manager?.Notice("Capture points A / B / C placed between the bases.");
            }
            Plugin.Info("Capture points started (host=" + host + ") at " + string.Join(" | ", Points.ConvertAll(p => p.transform.position.ToString()).ToArray()));
        }

        public void Stop()
        {
            Active = false;
            Winner = -1;
            Points.Clear();
            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
                root = null;
            }
        }

        private static Vector3 Ground(Vector3 p)
        {
            Vector3 probe = new Vector3(p.x, p.y + 80f, p.z);
            NavMeshHit nav;
            if (NavMesh.SamplePosition(probe, out nav, 120f, -1))
            {
                p = nav.position;
            }
            else
            {
                RaycastHit hit;
                if (Physics.Raycast(probe, Vector3.down, out hit, 240f, -261, QueryTriggerInteraction.Ignore))
                {
                    p = hit.point;
                }
            }
            p.y += 0.03f;
            return p;
        }

        private void Update()
        {
            if (!Active || Winner >= 0 || !HostMode || manager == null || !manager.battleActive)
            {
                return;
            }
            if (Time.time < nextTick)
            {
                return;
            }
            float dt = Mathf.Clamp(Time.time - lastTick, 0.02f, 0.5f);
            lastTick = Time.time;
            nextTick = Time.time + 0.2f;
            TickHost(dt);
        }

        private void TickHost(float dt)
        {
            for (int i = 0; i < Points.Count; i++)
            {
                CapturePoint point = Points[i];
                if (point == null)
                {
                    continue;
                }
                int[] present = new int[2];
                Vector3 centre = point.transform.position;
                for (int b = 0; b < CombatBrain.All.Count; b++)
                {
                    CombatBrain brain = CombatBrain.All[b];
                    if (!brain || !brain.Alive || brain.Body == null || brain.Body.Body == null)
                    {
                        continue;
                    }
                    Vector3 at = brain.Body.Body.Pelvis.Body.position;
                    float dx = at.x - centre.x;
                    float dz = at.z - centre.z;
                    if (dx * dx + dz * dz <= point.Radius * point.Radius && Mathf.Abs(at.y - centre.y) < 4f)
                    {
                        present[Mathf.Clamp(brain.Team, 0, 1)]++;
                    }
                }
                point.Present[0] = present[0];
                point.Present[1] = present[1];
                int before = point.Owner;
                int eventCode = 0;
                if (present[0] > 0 && present[1] == 0)
                {
                    eventCode = point.Push(CaptureRate * Mathf.Clamp(present[0], 1, 3) * dt);
                }
                else if (present[1] > 0 && present[0] == 0)
                {
                    eventCode = point.Push(-CaptureRate * Mathf.Clamp(present[1], 1, 3) * dt);
                }
                if (eventCode == 2 && point.Owner >= 0)
                {
                    manager.Notice("Point " + point.Label + " captured by " + MultiplayerManager.SideName(point.Owner) + ".");
                }
                else if (eventCode == 1)
                {
                    manager.Notice("Point " + point.Label + " is contested.");
                }
            }

            int winner = -1;
            if (Points.Count > 0)
            {
                bool all0 = true;
                bool all1 = true;
                for (int i = 0; i < Points.Count; i++)
                {
                    CapturePoint p = Points[i];
                    if (p == null || p.Owner != 0) all0 = false;
                    if (p == null || p.Owner != 1) all1 = false;
                }
                if (all0) winner = 0;
                else if (all1) winner = 1;
            }
            if (winner >= 0)
            {
                Winner = winner;
                manager.Notice(MultiplayerManager.SideName(winner) + " captured all points - VICTORY!");
                manager.SetStatus(MultiplayerManager.SideName(winner) + " wins by capture.");
                SendState();
                manager.Send(MsgType.CaptureWin, w => w.Write(winner));
                Plugin.Info("Capture winner: " + winner);
                return;
            }
            SendState();
        }

        private void SendState()
        {
            if (manager == null || !manager.Connected)
            {
                return;
            }
            manager.Send(MsgType.CaptureState, w =>
            {
                w.Write(Points.Count);
                for (int i = 0; i < Points.Count; i++)
                {
                    CapturePoint p = Points[i];
                    w.Write(p != null ? p.Owner : -1);
                    w.Write(p != null ? p.Control : 0f);
                    w.Write(p != null ? p.Present[0] : 0);
                    w.Write(p != null ? p.Present[1] : 0);
                }
            });
        }

        public void ApplyState(BinaryReader r)
        {
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                int owner = r.ReadInt32();
                float control = r.ReadSingle();
                int p0 = r.ReadInt32();
                int p1 = r.ReadInt32();
                if (i >= Points.Count || Points[i] == null)
                {
                    continue;
                }
                CapturePoint point = Points[i];
                if (point.Owner != owner)
                {
                    point.SetOwner(owner);
                    if (owner >= 0 && manager != null)
                    {
                        manager.Notice("Point " + point.Label + " is held by " + MultiplayerManager.SideName(owner) + ".");
                    }
                }
                point.Control = control;
                point.Present[0] = p0;
                point.Present[1] = p1;
            }
        }

        public void ApplyWinner(int team)
        {
            Winner = team;
            if (manager != null)
            {
                manager.Notice(MultiplayerManager.SideName(team) + " captured all points - VICTORY!");
                manager.SetStatus(MultiplayerManager.SideName(team) + " wins by capture.");
            }
        }
    }
}
