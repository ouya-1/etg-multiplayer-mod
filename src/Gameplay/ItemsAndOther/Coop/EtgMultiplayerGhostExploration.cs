using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> ghostVisibleRooms = new HashSet<RoomHandler>();
        private static readonly FieldInfo GhostRoomNativeVisible = AccessTools.Field(typeof(RoomHandler), "m_currentlyVisible");
        private readonly GhostExplorationAnchorCore ghostExplorationAnchor = new GhostExplorationAnchorCore();

        private sealed class GhostExplorationAnchorCore
        {
            private SpeculativeRigidbody ghostMovementBody;
            private RoomHandler ghostDepartureRoom;

            internal bool HasDepartureRoom { get { return ghostDepartureRoom != null; } }
            internal bool IsDepartureRoom(RoomHandler room) { return room == ghostDepartureRoom; }

            internal void ApplyDowning(EtgMultiplayerPlugin plugin, PlayerController player)
            {
                if (ghostMovementBody != null) ghostMovementBody.MovementRestrictor -= plugin.RestrictGhostMovement;
                ghostMovementBody = player.specRigidbody;
                ghostMovementBody.MovementRestrictor += plugin.RestrictGhostMovement;
                ghostDepartureRoom = plugin.localDownAnchor.GetAbsoluteRoom();
                if (ghostDepartureRoom != null && !IsPermanentSecretRoom(ghostDepartureRoom)) ghostDepartureRoom = null;
            }

            internal void ObserveInterior(RoomHandler interior)
            {
                if (interior != null && interior != ghostDepartureRoom) ghostDepartureRoom = null;
            }

            internal void DetachMovement(EtgMultiplayerPlugin plugin)
            {
                if (ghostMovementBody != null) ghostMovementBody.MovementRestrictor -= plugin.RestrictGhostMovement;
                ghostMovementBody = null;
            }

            internal void FinishClear() { ghostDepartureRoom = null; }
        }

        private long ghostMovementBlocked;

        private static bool IsPermanentSecretRoom(RoomHandler room)
        {
            return room.WasEverSecretRoom || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET;
        }

        private bool GhostRoomAllowed(RoomHandler room)
        {
            return room != null && (ghostExplorationAnchor.IsDepartureRoom(room)
                || !IsPermanentSecretRoom(room) && ghostExploredRooms.Contains(room));
        }

        private void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previousOffset,
            IntVector2 pixelOffset, ref bool validLocation)
        {
            GameManager gm = GameManager.Instance;
            if (!sessionStarted || !localDowned || !gm.PrimaryPlayer.IsGhost || !validLocation
                || gm.IsLoadingLevel || BraveUtility.isLoadingLevel) return;
            if (ghostExplorationAnchor.HasDepartureRoom)
            {
                RoomHandler interior = ResolveFootprintRoom(SampleRoomFootprint(gm.PrimaryPlayer), null);
                ghostExplorationAnchor.ObserveInterior(interior);
            }
            PixelCollider collider = body.PrimaryPixelCollider;
            IntVector2 lower = collider.LowerLeft;
            IntVector2 upper = collider.UpperRight;
            int minX = Mathf.FloorToInt((lower.x + pixelOffset.x) / 16f);
            int minY = Mathf.FloorToInt((lower.y + pixelOffset.y) / 16f);
            int maxX = Mathf.FloorToInt((upper.x + pixelOffset.x) / 16f);
            int maxY = Mathf.FloorToInt((upper.y + pixelOffset.y) / 16f);
            for (int cellX = minX; cellX <= maxX; cellX++)
                for (int cellY = minY; cellY <= maxY; cellY++)
                {
                    CellData cell = gm.Dungeon.data.GetCellSafe(new IntVector2(cellX, cellY));
                    bool allowed = false;
                    if (cell != null)
                    {
                        if (cell.isExitCell)
                            allowed = GhostRoomAllowed(cell.connectedRoom1) && GhostRoomAllowed(cell.connectedRoom2);
                        else if (cell.isDoorFrameCell && cell.occlusionData.occlusionParentDefintion != null)
                        {
                            RuntimeExitDefinition exit = cell.occlusionData.occlusionParentDefintion;
                            allowed = GhostRoomAllowed(exit.upstreamRoom) && GhostRoomAllowed(exit.downstreamRoom);
                        }
                        else allowed = GhostRoomAllowed(cell.parentRoom);
                    }
                    if (allowed) continue;
                    validLocation = false;
                    ghostMovementBlocked++;
                    return;
                }
        }

        private static bool IsNetworkGhost(PlayerController player)
        {
            return Instance != null && Instance.sessionStarted && player.IsGhost;
        }

        public static void GhostRoomEnter(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.PlayerEnter(player); return; }
            Instance.ShowGhostRoom(room, player);
            tk2dTileMap tilemap = room.OverrideTilemap != null ? room.OverrideTilemap : GameManager.Instance.Dungeon.MainTilemap;
            if (PhysicsEngine.Instance.TileMap != tilemap)
            {
                PhysicsEngine.Instance.ClearAllCachedTiles();
                PhysicsEngine.Instance.TileMap = tilemap;
            }
            GameManager.Instance.DungeonMusicController.NotifyEnteredNewRoom(room);
            Pixelator.Instance.ProcessRoomAdditionalExits(player.transform.position.IntXY(VectorConversions.Floor), room, false);
        }

        public static void GhostRoomVisible(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.OnBecameVisible(player); return; }
            Instance.ShowGhostRoom(room, player);
        }

        public static void GhostRoomExit(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.PlayerExit(player); return; }
            Instance.HideGhostRoom(room, player);
        }

        public static void GhostRoomInvisible(RoomHandler room, PlayerController player)
        {
            if (!IsNetworkGhost(player)) { room.OnBecameInvisible(player); return; }
            Instance.HideGhostRoom(room, player);
        }

        public static void GhostRoomCell(RoomHandler room, PlayerController player, IntVector2 cell, Vector2 corner)
        {
            if (!IsNetworkGhost(player)) { room.PlayerInCell(player, cell, corner); return; }
            Instance.ShowGhostRoom(room, player);
        }

        private void ShowGhostRoom(RoomHandler room, PlayerController player, bool restoring = false)
        {
            if (!restoring && !GhostRoomAllowed(room)) return;
            if (!ghostVisibleRooms.Add(room) && room.visibility == RoomHandler.VisibilityStatus.CURRENT) return;
            room.visibility = RoomHandler.VisibilityStatus.CURRENT;
            room.SetRoomActive(true);
            Pixelator.Instance.ProcessOcclusionChange(player.transform.position.IntXY(VectorConversions.Floor), 1f, room);
            foreach (ObjectVisibilityManager visibility in UnityEngine.Object.FindObjectsOfType<ObjectVisibilityManager>())
                if (visibility.parentRoom == room)
                    visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT, false);
        }

        private void HideGhostRoom(RoomHandler room, PlayerController player)
        {
            if (!ghostVisibleRooms.Remove(room) && room.visibility != RoomHandler.VisibilityStatus.CURRENT) return;
            if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom == room) return;
            foreach (Peer peer in remotePlayers.Values)
                if (ResolveRemoteRoom(peer) == room) return;
            room.visibility = RoomHandler.VisibilityStatus.VISITED;
            GhostRoomNativeVisible.SetValue(room, false);
            Pixelator.Instance.ProcessOcclusionChange(player.transform.position.IntXY(VectorConversions.Floor), 0.3f, room);
            foreach (ObjectVisibilityManager visibility in UnityEngine.Object.FindObjectsOfType<ObjectVisibilityManager>())
                if (visibility.parentRoom == room)
                    visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.VISITED, false);
        }

        private void ClearGhostExploration(PlayerController restoring = null)
        {
            ghostExplorationAnchor.DetachMovement(this);
            if (restoring != null && ghostVisibleRooms.Count > 0 && restoring.CurrentRoom != null)
            {
                ShowGhostRoom(restoring.CurrentRoom, restoring, true);
                GhostRoomNativeVisible.SetValue(restoring.CurrentRoom, true);
            }
            if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                foreach (RoomHandler room in new List<RoomHandler>(ghostVisibleRooms))
                    if (restoring == null || room != restoring.CurrentRoom)
                        HideGhostRoom(room, GameManager.Instance.PrimaryPlayer);
            ghostVisibleRooms.Clear();
            ghostExplorationAnchor.FinishClear();
        }

        public static IEnumerable<CodeInstruction> GhostRoomProcessingTranspiler(IEnumerable<CodeInstruction> original)
        {
            Dictionary<MethodInfo, MethodInfo> replacements = new Dictionary<MethodInfo, MethodInfo>();
            string[] native = { "PlayerEnter", "OnBecameVisible", "PlayerExit", "OnBecameInvisible", "PlayerInCell" };
            string[] replacement = { "GhostRoomEnter", "GhostRoomVisible", "GhostRoomExit", "GhostRoomInvisible", "GhostRoomCell" };
            for (int index = 0; index < native.Length; index++)
                replacements[AccessTools.Method(typeof(RoomHandler), native[index])] =
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement[index]);
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                MethodInfo target = copy.operand as MethodInfo;
                MethodInfo substitute;
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt)
                    && target != null && replacements.TryGetValue(target, out substitute))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = substitute;
                }
                yield return copy;
            }
        }

        // Existing partial callers use these names; the instance owns all presentation state.
        private readonly EtgMultiplayer.PlayerPresentationRuntime playerPresentationRuntime =
            new EtgMultiplayer.PlayerPresentationRuntime();
        private EtgMultiplayer.EtgMultiplayerPlugin.PlayerPresentationPort PresentationHost
        {
            get { return new EtgMultiplayer.EtgMultiplayerPlugin.PlayerPresentationPort(this); }
        }

        internal const int DeathPresentationOffset = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationOffset;
        internal const int DeathPresentationSize = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationSize;
        internal const byte DeathPresentationHollow = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationHollow;
        internal const byte DeathPresentationArmorless = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationArmorless;
        internal const byte DeathPresentationShip = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationShip;
        internal const byte DeathPresentationDowned = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationDowned;
        internal const byte DeathPresentationAltCostume = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationAltCostume;
        internal const byte DeathPresentationOverrideMask = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationOverrideMask;
        internal const int DeathPresentationOverrideShift = EtgMultiplayer.PlayerPresentationRuntime.DeathPresentationOverrideShift;
        internal const byte OverrideAnimNone = EtgMultiplayer.PlayerPresentationRuntime.OverrideAnimNone;
        internal const byte OverrideAnimRat = EtgMultiplayer.PlayerPresentationRuntime.OverrideAnimRat;
        internal const byte OverrideAnimCormorant = EtgMultiplayer.PlayerPresentationRuntime.OverrideAnimCormorant;
        internal const byte OverrideAnimPaydayMask = EtgMultiplayer.PlayerPresentationRuntime.OverrideAnimPaydayMask;

        internal const float OverrideAnimRetrySeconds = EtgMultiplayer.PlayerPresentationRuntime.OverrideAnimRetrySeconds;

        private static tk2dSpriteAnimation ResolveOverrideAnimationLibrary(byte kind)
        {
            return EtgMultiplayer.HollowPosePresentation.ResolveOverrideAnimationLibrary(kind);
        }

        private static bool PlayablePoseClip(tk2dSpriteAnimationClip clip)
        {
            return EtgMultiplayer.HollowPosePresentation.PlayablePoseClip(clip);
        }

        private static int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips, string name)
        {
            return EtgMultiplayer.HollowPosePresentation.PoseClipIndexByName(clips, name);
        }

        private static byte ClassifyOverrideAnimationLibrary(PlayerController player, tk2dSpriteAnimation lib)
        {
            return EtgMultiplayer.HollowPosePresentation.ClassifyOverrideAnimationLibrary(player, lib);
        }

        private void WriteDeathPresentation(byte[] packet, PlayerController player)
        {
            EtgMultiplayer.HollowPosePresentation.WriteDeathPresentation(packet, player, localDowned, localPoseOverrideKind,
                localVitals.deaths);
        }

        private static void IngestDeathPresentation(Peer peer, byte[] packet)
        {
            EtgMultiplayer.HollowPosePresentation.IngestDeathPresentation(peer, packet);
        }

        private System.Collections.Generic.Dictionary<int, EtgMultiplayer.RemotePresentation> remotePresentations
        { get { return playerPresentationRuntime.remotePresentations; } }
        private System.Collections.Generic.Dictionary<int, EtgMultiplayer.GhostBody> ghostBodies
        { get { return playerPresentationRuntime.ghostBodies; } }
        private System.Collections.Generic.Dictionary<int, double> lastFlashDamage
        { get { return playerPresentationRuntime.lastFlashDamage; } }
        private System.Collections.Generic.Dictionary<int, UnityEngine.Shader> metalSkinOriginalShader
        { get { return playerPresentationRuntime.metalSkinOriginalShader; } }
        private System.Collections.Generic.Dictionary<int, bool> metalSkinLast
        { get { return playerPresentationRuntime.metalSkinLast; } }
        private EtgMultiplayer.PlayerPresentationRuntime.PlayerOutlineColdFrameMarkerCore playerOutlineColdFrameMarker
        { get { return playerPresentationRuntime.playerOutlineColdFrameMarker; } }

        private EtgMultiplayer.RemotePresentation PresentationFor(int slot)
        { return playerPresentationRuntime.PresentationFor(slot); }
        private EtgMultiplayer.GhostBody GhostBodyFor(int key, UnityEngine.GameObject ghost)
        { return playerPresentationRuntime.GhostBodyFor(key, ghost); }
        private static tk2dBaseSprite FindBodySprite(UnityEngine.GameObject ghost)
        { return EtgMultiplayer.PlayerPresentationRuntime.FindBodySprite(ghost); }
        private tk2dBaseSprite BodySpriteFor(int key, UnityEngine.GameObject ghost)
        { return playerPresentationRuntime.BodySpriteFor(key, ghost); }
        private void TriggerRemoteHurtPresentation(int slot)
        { playerPresentationRuntime.TriggerRemoteHurtPresentation(PresentationHost, slot); }
        private int TickPresentation(float dt)
        { return playerPresentationRuntime.TickPresentation(PresentationHost, dt); }
        private void ReleasePresentation(int slot)
        { playerPresentationRuntime.ReleasePresentation(PresentationHost, slot); }
        private string DescribePresentation() { return playerPresentationRuntime.DescribePresentation(PresentationHost); }

        internal struct PlayerPresentationPort
        {
            private readonly EtgMultiplayer.EtgMultiplayerPlugin owner;
            internal PlayerPresentationPort(EtgMultiplayer.EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const float FloorGraceSeconds = EtgMultiplayer.EtgMultiplayerPlugin.GhostFloorMismatchGraceSeconds;
            internal const string MetalShaderName = EtgMultiplayer.EtgMultiplayerPlugin.MetalSkinShaderName;
            internal System.Collections.Generic.Dictionary<int, EtgMultiplayer.EtgMultiplayerPlugin.Peer> Peers
            { get { return owner.remotePlayers; } }
            internal bool TryGhost(int key, out UnityEngine.GameObject ghost)
            { return owner.ghosts.TryGetValue(key, out ghost); }
            internal int CurrentFloor { get { return owner.IsClient ? owner.myFloor : owner.hostFloorCounter; } }
            internal bool PoseFresh(EtgMultiplayer.EtgMultiplayerPlugin.Peer peer) { return owner.RemotePoseFresh(peer); }
            internal float FloorMismatchSeconds(EtgMultiplayer.EtgMultiplayerPlugin.Peer peer, bool sameFloor)
            { return owner.PeerFloorMismatchSeconds(peer, sameFloor); }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal uint LifeRevision { get { return owner.receivedCoopLifeRevision; } }
            internal bool TryGetDowned(int slot, out bool downed)
            {
                EtgMultiplayer.EtgMultiplayerPlugin.CoopLife life;
                bool found = owner.coopLives.TryGetValue(slot, out life);
                downed = found && life.downed;
                return found;
            }
            // Keep the original vitals record across the hurt sound, then observe its total again.
            internal struct DamageSource
            {
                private readonly EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals vitals;
                internal DamageSource(EtgMultiplayer.EtgMultiplayerPlugin plugin, int slot)
                { plugin.playerVitals.TryGetValue(slot, out vitals); }
                internal bool Exists { get { return vitals != null; } }
                internal double Taken { get { return vitals.damageTaken; } }
            }
            internal DamageSource DamageAt(int slot)
            { return new EtgMultiplayer.EtgMultiplayerPlugin.PlayerPresentationPort.DamageSource(owner, slot); }
            internal EtgMultiplayer.PastSceneWire.ViewFlags ViewFlags { get { return owner.pastSceneViewFlags; } }
            internal bool HighlightTeammates { get { return owner.HighlightTeammates; } }
            internal void TickLocalOutline() { owner.TickLocalOutline(); }
            internal void EnsureRemoteOutline(int slot, tk2dBaseSprite body, byte character)
            { owner.EnsureRemoteOutline(slot, body, character); }
            internal void SetRemoteOutlineVisible(int slot, bool visible) { owner.SetRemoteOutlineVisible(slot, visible); }
            internal void ApplyScarfVisibility(int slot, bool visible) { owner.ApplyScarfVisibility(slot, visible); }
            internal bool SetRemoteGunVisualsVisible(EtgMultiplayer.EtgMultiplayerPlugin.Peer peer,
                UnityEngine.GameObject ghost, bool visible)
            { return owner.SetRemoteGunVisualsVisible(peer, ghost, visible); }
            internal void RecordOutlineCpu(float ms, bool warm) { owner.RecordOutlineCpu(ms, warm); }
            internal void TickMeterPresentation(float dt) { owner.TickMeterPresentation(dt); }
            internal long FrameNudges { get { return owner.ghostFrameNudges; } }
            internal long FrameWouldRestart { get { return owner.ghostFrameWouldRestart; } }
            internal long OverrideColorApplied { get { return owner.remoteOverrideColorApplied; } }
            internal long OverrideColorMissing { get { return owner.remoteOverrideColorMissing; } }
            internal long OverrideColorChanges { get { return owner.remoteOverrideColorChanges; } }
            internal long FlatColorApplied { get { return owner.remoteFlatColorApplied; } }
            internal long FlatColorMissing { get { return owner.remoteFlatColorMissing; } }
            internal long FlatColorChanges { get { return owner.remoteFlatColorChanges; } }
            internal string DescribeOutlines() { return owner.DescribeOutlines(); }
            internal void ReleasePlayerCosmicBody(int slot) { owner.ReleasePlayerCosmicBody(slot); }
            internal void RestoreGhostFormMaterial(EtgMultiplayer.RemotePresentation state)
            { EtgMultiplayer.EtgMultiplayerPlugin.RestoreRemoteGhostFormMaterial(state); }
            internal void ReleaseScarfMesh(int slot) { owner.ReleaseScarfMesh(slot); }
            internal void ReleaseRemoteOutline(int slot, string reason, bool count)
            { owner.ReleaseRemoteOutline(slot, reason, count); }
        }
    }
}
