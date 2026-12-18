using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallGhostEquipmentHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DualWieldSynergyProcessor), "CheckStatus"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostDualWieldPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostCompanionLutePrefix"));
        }

        public static bool GhostDualWieldPrefix(Gun ___m_gun, PlayerController ___m_cachedPlayer)
        {
            PlayerController player = ___m_cachedPlayer;
            if (player == null && ___m_gun != null) player = ___m_gun.CurrentOwner as PlayerController;
            return player == null || !IsNetworkGhost(player);
        }

        public static void GhostCompanionLutePrefix(PlayerController ___m_owner,
            ref bool ___m_hasLuteBuff, ref GameObject ___m_luteOverheadVfx)
        {
            if (___m_owner == null || !IsNetworkGhost(___m_owner)) return;
            if (___m_luteOverheadVfx != null) UnityEngine.Object.Destroy(___m_luteOverheadVfx);
            ___m_luteOverheadVfx = null;
            ___m_hasLuteBuff = false;
        }

        private const byte MsgPlayerCosmic = PlayerCosmicWire.Message;

        internal sealed class PlayerCosmicView
        {
            internal Peer Owner;
            internal uint Binding;
            internal PlayerCosmicWire.Frame Frame;
            internal readonly PlayerCosmicVisual Visual = new PlayerCosmicVisual();
        }

        internal sealed class PlayerCosmicTailState
        {
            public readonly System.Collections.Generic.Dictionary<int, PlayerCosmicView> playerCosmicViews = new System.Collections.Generic.Dictionary<int, PlayerCosmicView>();
            public PlayerCosmicWire.Frame playerCosmicLast;
            public uint playerCosmicSequence;
            public float playerCosmicNextSend;
        }

        private readonly PlayerCosmicTailState playerCosmicTailState = new PlayerCosmicTailState();
        private Texture2D playerCosmicTexture;

        internal struct PlayerCosmicPort
        {
            private readonly EtgMultiplayerPlugin p;
            internal PlayerCosmicPort(EtgMultiplayerPlugin owner) { p = owner; }
            internal PlayerCosmicTailState State { get { return p.playerCosmicTailState; } }
            internal Texture2D Texture { get { return p.playerCosmicTexture; } set { p.playerCosmicTexture = value; } }
            internal bool Ready { get { return p.sessionStarted && p.LocalVitalsReady(); } }
            internal byte LocalSlot { get { return p.IsClient ? p.mySlot : (byte)0; } }
            internal uint Binding { get { return p.currentEnvelopeBinding; } }
            internal byte Revision { get { return ProtocolRevision; } }
            internal float Heartbeat { get { return GameplayHeartbeatInterval; } }
            internal Peer FindPeer(int slot) { return p.PlayerShotPeer(slot); }
            internal void Send(byte[] data) { if (p.IsClient) p.SendWorldPacket(data, p.manualPeer); else p.BroadcastWorldPacket(data); }
            internal void Relay(byte[] data, Peer peer) { p.RelayWrappedPoseForOrigin(data, (ushort)p.hostFloorCounter, peer); }
            internal tk2dBaseSprite Body(int slot)
            {
                GameObject ghost;
                return p.ghosts.TryGetValue(slot, out ghost) && ghost != null ? p.BodySpriteFor(slot, ghost) : null;
            }
            internal void RestoreShader(int slot, PlayerCosmicVisual visual)
            {
                Shader cached;
                if (p.metalSkinOriginalShader.TryGetValue(slot, out cached) && cached == visual.AppliedShader)
                    p.metalSkinOriginalShader[slot] = visual.OriginalShader;
            }
            internal bool GhostShip(int slot) { return p.ghostShips.Contains(slot); }
        }

        private Texture2D ResolvePlayerCosmicTexture() { return PlayerCosmicReplication.ResolvePlayerCosmicTexture(new PlayerCosmicPort(this)); }
        private PlayerCosmicWire.Frame CapturePlayerCosmic(PlayerController player) { return PlayerCosmicReplication.CapturePlayerCosmic(new PlayerCosmicPort(this), player); }
        private void TickPlayerCosmicSource() { PlayerCosmicReplication.TickPlayerCosmicSource(new PlayerCosmicPort(this)); }
        private void HandlePlayerCosmicUplink(byte[] packet, Peer connection) { PlayerCosmicReplication.HandlePlayerCosmicUplink(new PlayerCosmicPort(this), packet, connection); }
        private void ReceivePlayerCosmic(byte[] packet) { PlayerCosmicReplication.ReceivePlayerCosmic(new PlayerCosmicPort(this), packet); }
        private void TickPlayerCosmicBodies() { PlayerCosmicReplication.TickPlayerCosmicBodies(new PlayerCosmicPort(this)); }
        private void ReleasePlayerCosmicBody(int slot) { PlayerCosmicReplication.ReleasePlayerCosmicBody(new PlayerCosmicPort(this), slot); }
        private void ClearPlayerCosmicSlot(int slot) { PlayerCosmicReplication.ClearPlayerCosmicSlot(new PlayerCosmicPort(this), slot); }
        private void ClearPlayerCosmic() { PlayerCosmicReplication.ClearPlayerCosmic(new PlayerCosmicPort(this)); }
    }
}
