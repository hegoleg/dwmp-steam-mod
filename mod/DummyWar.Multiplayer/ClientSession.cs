using CombatSandbox;
using CombatSandbox.Demo;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// One remote player on the host. The client side keeps its single host
    /// connection in MultiplayerManager; the host keeps one ClientSession per peer.
    /// </summary>
    internal sealed class ClientSession
    {
        public int Id;
        public INetPeer Peer;
        public ulong SteamId;
        public string Name = "Player";
        public int Side = 1;
        public int LastSide = -1;
        public int LastRosterIndex = -1;
        public bool Ready;
        public bool SceneReady;
        public bool BattleReady;
        public bool AutoPossess = true;

        public CombatBrain ControlledBrain;
        public int ControlledId = -1;
        // Kept after release/death so a late "give up" can still find the unit.
        public int LastUnitId = -1;
        // Loadout of the soldier this player last controlled, used to respawn
        // the same soldier even when the roster index is unavailable.
        public UnitDesc LastUnitDesc;

        public InputPacket LatestInput;
        public float LatestInputAt;
        public bool HasInput;
        public uint LastSeq;
        public float LastMessageAt;

        // The host-side input latches used to replay one-frame actions.
        public float LastPacketRestAt;
        public float LastPacketUseAt;
        public float LastPacketSeatAt;
        public float LastPacketBandageAt;
        public float LastPacketInjectAt;
        public float LastPacketMedicAt;
        public float SpawnAt;
        public float LastPacketTriggerAt;
        public float HostTriggerAt = -10f;
        public float LatchReload;
        public float LatchPickUp;
        public float LatchDrag;
        public float LatchThrow;
        public float LatchJump;
        public float LatchWeapon;
        public int LatchedWeapon;
        public float HostInputUseAt = -10f;
        public float HostInputSeatAt = -10f;
        public float HostInputBandageAt = -10f;
        public float HostInputInjectAt = -10f;
        public float HostInputMedicAt = -10f;
        public float HostInputRestAt = -10f;
        public int HostInputSeatTo;

        public bool Alive => Peer != null && Peer.Alive;

        public void ResetInput()
        {
            LatestInput = null;
            HasInput = false;
            LastPacketTriggerAt = 0f;
            HostTriggerAt = -10f;
            LastPacketUseAt = LastPacketSeatAt = LastPacketBandageAt = 0f;
            LastPacketInjectAt = LastPacketMedicAt = LastPacketRestAt = 0f;
            HostInputUseAt = HostInputSeatAt = HostInputBandageAt = -10f;
            HostInputInjectAt = HostInputMedicAt = HostInputRestAt = -10f;
            HostInputSeatTo = 0;
            LatchReload = LatchPickUp = LatchDrag = LatchThrow = LatchJump = LatchWeapon = 0f;
            LatchedWeapon = 0;
        }

        public void ResetBattle()
        {
            Ready = false;
            SceneReady = false;
            BattleReady = false;
            ControlledBrain = null;
            ControlledId = -1;
            LastUnitId = -1;
            LastUnitDesc = null;
            ResetInput();
        }
    }
}
