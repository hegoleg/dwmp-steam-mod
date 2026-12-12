using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using CombatSandbox.Demo;
using UnityEngine;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Proximity voice over Steam Voice + the existing P2P transport.
    /// Steam captures/encodes the microphone; decoded PCM is played from a
    /// spatial AudioSource placed on the speaker's soldier.
    /// </summary>
    internal static class VoiceChat
    {
        private const int MaxCompressed = 16 * 1024;
        private const int MaxPcm = 64 * 1024;
        private const uint SampleRate = 22050;
        private const float MinDistance = 2f;
        private const float MaxDistance = 35f;
        private const float PollInterval = 0.02f;
        private const float SpeakingHold = 0.35f;

        internal static bool Enabled = true;
        internal static float Volume = 1f;

        private static IntPtr user;
        private static IntPtr compressedBuffer;
        private static IntPtr pcmBuffer;
        private static bool initializedBuffers;
        private static bool talking;
        private static float nextPollAt;
        private static uint sequence;
        private static readonly Dictionary<int, Speaker> speakers =
            new Dictionary<int, Speaker>();

        private sealed class Speaker
        {
            public AudioSource Source;
            public float LastPacketAt;
        }

        internal static void Init()
        {
            if (!initializedBuffers)
            {
                try
                {
                    compressedBuffer = Marshal.AllocHGlobal(MaxCompressed);
                    pcmBuffer = Marshal.AllocHGlobal(MaxPcm);
                    initializedBuffers = true;
                }
                catch (Exception ex)
                {
                    Plugin.Warn("Voice buffer allocation failed: " + ex.Message);
                    return;
                }
            }
            if (user == IntPtr.Zero)
            {
                try
                {
                    user = SteamNative.SteamAPI_SteamUser_v023();
                }
                catch (Exception ex)
                {
                    Plugin.Warn("Voice user interface failed: " + ex.Message);
                }
            }
        }

        internal static void SetEnabled(bool enabled)
        {
            Enabled = enabled;
            if (!enabled)
            {
                StopTalking();
            }
        }

        internal static bool CanTalk()
        {
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (!Enabled || manager == null || !manager.UseSteam ||
                !manager.Connected || !manager.battleActive)
            {
                return false;
            }
            return LocalUnitId(manager) > 0;
        }

        internal static bool StartTalking()
        {
            if (talking)
            {
                return true;
            }
            if (!CanTalk())
            {
                return false;
            }
            Init();
            if (user == IntPtr.Zero)
            {
                Plugin.Warn("Voice chat: Steam user interface is unavailable.");
                return false;
            }
            try
            {
                SteamNative.SteamAPI_ISteamUser_StartVoiceRecording(user);
                talking = true;
                nextPollAt = 0f;
                Plugin.Info("Voice: recording started.");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Warn("Voice recording failed: " + ex.Message);
                return false;
            }
        }

        internal static void StopTalking()
        {
            if (!talking)
            {
                return;
            }
            talking = false;
            if (user != IntPtr.Zero)
            {
                try
                {
                    SteamNative.SteamAPI_ISteamUser_StopVoiceRecording(user);
                }
                catch
                {
                }
            }
            Plugin.Info("Voice: recording stopped.");
        }

        internal static void Tick()
        {
            UpdateSpeakerPositions();
            if (!talking)
            {
                return;
            }
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null || manager.PanelOpen ||
                !Input.GetKey(KeyCode.V) || !CanTalk())
            {
                StopTalking();
                return;
            }
            if (Time.unscaledTime < nextPollAt)
            {
                return;
            }
            nextPollAt = Time.unscaledTime + PollInterval;
            PollAndSend();
        }

        private static void PollAndSend()
        {
            if (user == IntPtr.Zero)
            {
                return;
            }
            for (int guard = 0; guard < 4; guard++)
            {
                uint available;
                int result = SteamNative.SteamAPI_ISteamUser_GetAvailableVoice(
                    user, out available, IntPtr.Zero, 0);
                if (result != 0 || available == 0)
                {
                    return;
                }
                if (available > MaxCompressed)
                {
                    available = MaxCompressed;
                }
                uint written;
                result = SteamNative.SteamAPI_ISteamUser_GetVoice(
                    user, true, compressedBuffer, (uint)MaxCompressed, out written,
                    false, IntPtr.Zero, 0, out uint ignored, 0);
                if (result != 0 || written == 0)
                {
                    return;
                }
                byte[] data = new byte[written];
                Marshal.Copy(compressedBuffer, data, 0, data.Length);
                SendCaptured(data);
            }
        }

        private static void SendCaptured(byte[] data)
        {
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null || data == null || data.Length == 0)
            {
                return;
            }
            sequence++;
            if (manager.IsHost)
            {
                manager.SendHostVoice(data, sequence);
            }
            else if (manager.IsClient)
            {
                manager.SendVoiceToHost(data, sequence);
            }
            if (sequence == 1 || sequence % 250 == 0)
            {
                Plugin.VerboseInfo("Voice: sent packet " + sequence + " (" + data.Length + " bytes)");
            }
        }

        internal static void HandlePacket(ClientSession from, BinaryReader r)
        {
            int speaker = r.ReadInt32();
            uint packetSequence = r.ReadUInt32();
            int length = r.ReadInt32();
            if (length <= 0 || length > MaxCompressed)
            {
                return;
            }
            byte[] compressed = r.ReadBytes(length);
            if (compressed == null || compressed.Length != length)
            {
                return;
            }
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null)
            {
                return;
            }
            if (from != null)
            {
                speaker = from.Id;
                Play(speaker, compressed);
                manager.RelayClientVoice(from, speaker, packetSequence, compressed);
            }
            else
            {
                Play(speaker, compressed);
            }
        }

        private static int LocalUnitId(MultiplayerManager manager)
        {
            return manager.IsHost ? manager.HostPossessedId : manager.LocalPossessedId;
        }

        private static int FindUnitId(MultiplayerManager manager, int speaker)
        {
            if (manager.IsHost)
            {
                if (speaker == 0)
                {
                    return manager.HostPossessedId;
                }
                for (int i = 0; i < manager.Clients.Count; i++)
                {
                    ClientSession client = manager.Clients[i];
                    if (client != null && client.Id == speaker)
                    {
                        return client.ControlledId;
                    }
                }
                return -1;
            }
            if (speaker == manager.LocalSessionId)
            {
                return manager.LocalPossessedId;
            }
            for (int i = 0; i < manager.ClientPlayers.Count; i++)
            {
                PlayerInfo player = manager.ClientPlayers[i];
                if (player != null && player.Id == speaker)
                {
                    return player.ControlledId > 0
                        ? player.ControlledId
                        : (player.IsHost ? manager.HostPossessedId : -1);
                }
            }
            return speaker == 0 ? manager.HostPossessedId : -1;
        }

        private static bool TryGetPosition(int speaker, out Vector3 position)
        {
            position = Vector3.zero;
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null)
            {
                return false;
            }
            if (!manager.IsHost && speaker == manager.LocalSessionId)
            {
                return false;
            }
            int unitId = FindUnitId(manager, speaker);
            if (unitId <= 0)
            {
                return false;
            }
            if (manager.IsHost)
            {
                CombatBrain brain;
                if (manager.BrainsById.TryGetValue(unitId, out brain) && brain)
                {
                    position = brain.transform.position + Vector3.up * 1.5f;
                    return true;
                }
            }
            else
            {
                ReplicaUnit replica;
                if (manager.Replicas.TryGetValue(unitId, out replica) && replica)
                {
                    position = replica.transform.position + Vector3.up * 1.5f;
                    return true;
                }
            }
            return false;
        }

        private static Speaker GetSpeaker(int speakerId)
        {
            Speaker speaker;
            if (speakers.TryGetValue(speakerId, out speaker) && speaker.Source != null)
            {
                return speaker;
            }
            GameObject go = new GameObject("DWMP Voice " + speakerId);
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager != null)
            {
                go.transform.SetParent(manager.transform, false);
            }
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = MinDistance;
            source.maxDistance = MaxDistance;
            source.dopplerLevel = 0f;
            source.priority = 32;
            source.volume = 1f;
            speaker = new Speaker { Source = source };
            speakers[speakerId] = speaker;
            return speaker;
        }

        private static void Play(int speaker, byte[] compressed)
        {
            MultiplayerManager manager = MultiplayerManager.Instance;
            if (manager == null || compressed == null || compressed.Length == 0)
            {
                return;
            }
            if (!manager.IsHost && speaker == manager.LocalSessionId)
            {
                return;
            }
            Vector3 position;
            if (!TryGetPosition(speaker, out position))
            {
                return;
            }
            Init();
            if (user == IntPtr.Zero || compressedBuffer == IntPtr.Zero)
            {
                return;
            }
            if (compressed.Length > MaxCompressed)
            {
                return;
            }
            Marshal.Copy(compressed, 0, compressedBuffer, compressed.Length);
            uint written;
            int result = SteamNative.SteamAPI_ISteamUser_DecompressVoice(
                user, compressedBuffer, (uint)compressed.Length, pcmBuffer,
                (uint)MaxPcm, out written, SampleRate);
            if (result != 0 || written < 2)
            {
                Plugin.VerboseInfo("Voice: decompress failed (" + result + ")");
                return;
            }
            int sampleCount = (int)(written / 2);
            float[] samples = new float[sampleCount];
            unsafe
            {
                short* pcm = (short*)pcmBuffer.ToPointer();
                for (int i = 0; i < sampleCount; i++)
                {
                    samples[i] = pcm[i] / 32768f;
                }
            }
            int fade = Mathf.Min(32, sampleCount / 4);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                samples[i] *= k;
                samples[sampleCount - 1 - i] *= k;
            }
            AudioClip clip = AudioClip.Create(
                "DWMP Voice " + speaker, sampleCount, 1, (int)SampleRate, false);
            clip.SetData(samples, 0);
            Speaker target = GetSpeaker(speaker);
            bool firstPacket = target.LastPacketAt <= 0f;
            target.Source.transform.position = position;
            target.LastPacketAt = Time.unscaledTime;
            target.Source.PlayOneShot(clip, Volume);
            UnityEngine.Object.Destroy(clip, clip.length + 0.1f);
            if (firstPacket)
            {
                Plugin.Info("Voice: first packet from speaker " + speaker
                    + " (" + compressed.Length + " -> " + written + " bytes)");
            }
        }

        private static void UpdateSpeakerPositions()
        {
            if (speakers.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<int, Speaker> pair in speakers)
            {
                Speaker speaker = pair.Value;
                if (speaker == null || speaker.Source == null)
                {
                    continue;
                }
                Vector3 position;
                if (TryGetPosition(pair.Key, out position))
                {
                    speaker.Source.transform.position = position;
                }
            }
        }

        internal static bool IsSpeaking(int speakerId)
        {
            Speaker speaker;
            if (speakers.TryGetValue(speakerId, out speaker) && speaker != null)
            {
                return Time.unscaledTime - speaker.LastPacketAt < SpeakingHold;
            }
            return false;
        }

        internal static void Reset()
        {
            StopTalking();
            foreach (Speaker speaker in speakers.Values)
            {
                if (speaker != null && speaker.Source != null)
                {
                    UnityEngine.Object.Destroy(speaker.Source.gameObject);
                }
            }
            speakers.Clear();
            sequence = 0;
        }

        internal static void Shutdown()
        {
            Reset();
            if (compressedBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(compressedBuffer);
                compressedBuffer = IntPtr.Zero;
            }
            if (pcmBuffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(pcmBuffer);
                pcmBuffer = IntPtr.Zero;
            }
            initializedBuffers = false;
            user = IntPtr.Zero;
        }
    }
}
