using System;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : global::EtgMultiplayer.CustomChestVisualFlow.IPort
    {
        private const byte EnvironmentTruthChestUnsealed = 8;

        private void InstallTruthChestHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(OpenTruthChest), "OpenChest"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TruthChestOpenPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "OnBroken"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TruthChestBrokenPostfix"));
        }

        public static bool TruthChestOpenPrefix(OpenTruthChest __instance, ref bool ___m_opened)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (___m_opened) return false;
            RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(
                __instance.Owner.transform.position.IntXY(VectorConversions.Floor));
            foreach (Chest chest in room.GetComponentsInRoom<Chest>())
            {
                if (!chest.IsTruthChest) continue;
                int id = EnvironmentId(EnvironmentChest, chest);
                if (plugin.IsClient)
                {
                    if (!plugin.TransportReady || !plugin.HasManualPeer) continue;
                    uint txn = plugin.ResolveEnvironmentTransaction();
                    byte[] packet = plugin.BuildEnvironmentRequestPacket(id, EnvironmentChest, 0f,
                        chest.transform.position, txn);
                    packet[24] = EnvironmentTruthChestUnsealed;
                    plugin.DispatchEnvironmentRequest(packet, id, txn);
                }
                else plugin.ApplyTruthChestRequest(id);
            }
            ___m_opened = true;
            return false;
        }

        private static Chest FindTruthChest(int id)
        {
            foreach (Chest chest in StaticReferenceManager.AllChests)
                if (chest != null && chest.IsTruthChest && EnvironmentId(EnvironmentChest, chest) == id)
                    return chest;
            return null;
        }

        private byte ApplyTruthChestRequest(int id)
        {
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state)
                && (state.destroyed || state.lastStatus == EnvironmentOpened
                    || state.lastStatus == EnvironmentChestCarried))
            {
                PublishEnvironmentState(state, state.lastStatus);
                return EnvironmentAckTerminal;
            }
            Chest chest = FindTruthChest(id);
            if (chest == null) return EnvironmentAckBusy;
            if (chest.IsBroken || chest.IsOpen)
            {
                PublishTruthChestState(chest, chest.IsBroken ? EnvironmentBroken : EnvironmentOpened);
                return EnvironmentAckTerminal;
            }
            ApplyTruthChestUnseal(chest);
            PublishTruthChestState(chest, EnvironmentTruthChestUnsealed);
            return EnvironmentAckApplied;
        }

        private void PublishTruthChestState(Chest chest, byte status)
        {
            int id = EnvironmentId(EnvironmentChest, chest);
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest, position = chest.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentChestCarried) return;
            state.truthChest = true;
            state.destroyed = status == EnvironmentBroken;
            state.coopChest = (string)AccessTools.Field(typeof(Chest), "overrideOpenAnimName").GetValue(chest) == "coop_chest_open";
            if (state.lastStatus != status || state.revision == 0)
            {
                state.revision++;
                if (state.revision == 0) state.revision = 1;
            }
            PublishEnvironmentState(state, status);
        }

        public static void TruthChestBrokenPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || !__instance.IsTruthChest || !__instance.IsBroken) return;
            plugin.PublishTruthChestState(__instance, EnvironmentBroken);
        }

        private static void ApplyTruthChestUnseal(Chest chest)
        {
            bool locked = chest.IsLocked || chest.IsSealed;
            chest.IsLocked = false;
            chest.IsSealed = false;
            if (!locked) return;
            Transform lockRoot = chest.transform.Find("lock");
            tk2dSpriteAnimator animator = lockRoot != null ? lockRoot.GetComponentInChildren<tk2dSpriteAnimator>() : null;
            if (animator == null) return;
            animator.StopAndResetFrame();
            animator.PlayAndDestroyObject("truth_lock_open");
        }

        private bool TryReplayTruthChestUnseal(int id)
        {
            if (IsChestCarrySourceTerminal(id)) return true;
            Chest chest = FindTruthChest(id);
            if (chest == null) return false;
            if (!chest.IsBroken) ApplyTruthChestUnseal(chest);
            return true;
        }

        private void RestoreTruthChestUnseal(Chest chest)
        {
            if (chest == null || !chest.IsTruthChest || chest.IsBroken) return;
            int id = EnvironmentId(EnvironmentChest, chest);
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state)
                && (state.lastStatus == EnvironmentTruthChestUnsealed || state.lastStatus == EnvironmentOpened))
                ApplyTruthChestUnseal(chest);
        }

        // The diagnostic cache census reads these three dictionaries from this named per-plugin holder.
        private sealed class CustomChestState
        {
            public readonly global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.HostCustomChestBinding> hostCustomChestBindings =
                new global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.HostCustomChestBinding>();
            public readonly global::System.Collections.Generic.Dictionary<Chest, int> hostCustomChestIdByInstance =
                new global::System.Collections.Generic.Dictionary<Chest, int>();
            public readonly global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.ClientCustomChestState> clientCustomChestStates =
                new global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.ClientCustomChestState>();
        }

        private readonly CustomChestState customChestState = new CustomChestState();

        global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.HostCustomChestBinding> global::EtgMultiplayer.CustomChestVisualFlow.IPort.Hosts { get { return customChestState.hostCustomChestBindings; } }
        global::System.Collections.Generic.Dictionary<Chest, int> global::EtgMultiplayer.CustomChestVisualFlow.IPort.InstanceIds { get { return customChestState.hostCustomChestIdByInstance; } }
        global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.CustomChestVisualFlow.ClientCustomChestState> global::EtgMultiplayer.CustomChestVisualFlow.IPort.Clients { get { return customChestState.clientCustomChestStates; } }
        bool global::EtgMultiplayer.CustomChestVisualFlow.IPort.IsClient { get { return IsClient; } }
        bool global::EtgMultiplayer.CustomChestVisualFlow.IPort.CanPublish { get { return sessionStarted && TransportReady; } }
        void global::EtgMultiplayer.CustomChestVisualFlow.IPort.FreezeId(Chest chest) { FreezeEnvironmentId(EnvironmentChest, chest); }
        int global::EtgMultiplayer.CustomChestVisualFlow.IPort.ChestId(Chest chest) { return EnvironmentId(EnvironmentChest, chest); }
        bool global::EtgMultiplayer.CustomChestVisualFlow.IPort.HasFinitePosition(Vector3 position) { return IsFinite(position.x) && IsFinite(position.y); }
        void global::EtgMultiplayer.CustomChestVisualFlow.IPort.Broadcast(byte[] packet) { BroadcastWorldPacket(packet); }
        Chest global::EtgMultiplayer.CustomChestVisualFlow.IPort.FindChest(int id, float x, float y)
        {
            return FindTruthChest(id) ?? FindChestCarrySource(id, new Vector2(x, y));
        }
        bool global::EtgMultiplayer.CustomChestVisualFlow.IPort.IsCoopChest(int id)
        {
            EnvironmentState state;
            return environmentState.environmentStates.TryGetValue(id, out state) && state.coopChest;
        }
        ChestEnd global::EtgMultiplayer.CustomChestVisualFlow.IPort.CurrentEnd(Chest chest, int id) { return CurrentChestEnd(chest, id); }
        ChestTerminalView global::EtgMultiplayer.CustomChestVisualFlow.IPort.View(Chest chest) { return ChestView(chest); }
        bool global::EtgMultiplayer.CustomChestVisualFlow.IPort.TrackOpened(Chest chest, string animation) { return TrackChestEnd(chest, ChestEnd.Opened, animation, false); }

        internal bool BindHostCustomChestVisual(Chest chest, string key)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.Bind(this, chest, key);
        }

        internal bool SetHostCustomChestOpenState(Chest chest, bool isOpen)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.SetOpen(this, chest, isOpen);
        }

        internal bool NotifyCustomChestOpenChanged(int chestId, bool isOpen)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.NotifyOpenChanged(this, chestId, isOpen);
        }

        internal bool TryGetBoundCustomChestVisualKey(Chest chest, out string key)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.TryGetBoundKey(this, chest, out key);
        }

        private void RepublishCustomChestVisuals()
        {
            global::EtgMultiplayer.CustomChestVisualFlow.Republish(this);
        }

        internal bool HandleCustomChestVisualState(byte[] packet)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.Receive(this, packet);
        }

        internal bool TryApplyCustomChestOpenVisual(int chestId, Chest chest, out string openAnimName)
        {
            return global::EtgMultiplayer.CustomChestVisualFlow.TryApplyOpenVisual(this, chestId, chest, out openAnimName);
        }

        internal void ClearCustomChestVisuals()
        {
            global::EtgMultiplayer.CustomChestVisualFlow.Clear(this);
        }
    }
}
