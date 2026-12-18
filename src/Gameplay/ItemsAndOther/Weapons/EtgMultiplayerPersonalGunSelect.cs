using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : GunLightReplication.IPort
    {
        private readonly HashSet<GameObject> personalGunSelectSources = new HashSet<GameObject>();

        private const byte MsgGunLightState = GunLightWire.Message;
        private readonly GunLightReplication.GunLightState gunLightState = new GunLightReplication.GunLightState();

        private void InstallGunLightHooks(Harmony harmony)
        {
            StartCoroutine(CaptureGunLightFrames());
        }

        private System.Collections.IEnumerator CaptureGunLightFrames()
        {
            return GunLightReplication.CaptureGunLightFrames(gunLightState, this,
                ProjectileSnapshotInterval, GameplayHeartbeatInterval);
        }

        private void HandleGunLightUplink(byte[] packet, Peer connection)
        {
            GunLightReplication.HandleUplink(gunLightState, this, packet, connection);
        }

        private bool ReceiveGunLight(byte[] packet) { return GunLightReplication.Receive(gunLightState, this, packet); }
        private void TickGunLight() { GunLightReplication.Tick(gunLightState, this); }
        private void ClearGunLightSlot(int slot) { GunLightReplication.ClearSlot(gunLightState, slot); }
        private void ClearGunLight() { GunLightReplication.Clear(gunLightState); }

        bool GunLightReplication.IPort.Ready { get { return sessionStarted && !ClientRecoveryBlocked && !GameManager.Instance.IsLoadingLevel; } }
        PlayerController GunLightReplication.IPort.LocalOwner { get { return LocalVitalsReady() ? GameManager.Instance.PrimaryPlayer : null; } }
        float GunLightReplication.IPort.Now { get { return Time.unscaledTime; } }
        uint GunLightReplication.IPort.SourceTick { get { return unchecked((uint)Environment.TickCount); } }
        byte GunLightReplication.IPort.LocalSlot { get { return IsClient ? mySlot : (byte)0; } }
        int GunLightReplication.IPort.LocalFloor { get { return IsClient ? myFloor : hostFloorCounter; } }
        ushort GunLightReplication.IPort.EquipmentRevision { get { return weaponsState.localEquipmentRevision; } }
        uint GunLightReplication.IPort.EnvelopeBinding { get { return currentEnvelopeBinding; } }
        ushort GunLightReplication.IPort.WireGunId(int localId) { return ToWireGunId(localId); }
        ushort GunLightReplication.IPort.LocalGunId(ushort wireId) { return FromWireGunId(wireId); }
        Peer GunLightReplication.IPort.Owner(int slot) { return PlayerShotPeer(slot); }

        void GunLightReplication.IPort.Send(byte[] packet)
        {
            if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
        }

        void GunLightReplication.IPort.Relay(byte[] packet, Peer connection)
        {
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        bool GunLightReplication.IPort.TryResolveAnchor(int slot, bool secondary, ushort gunId,
            ushort equipmentRevision, out Transform anchor, out bool visible)
        {
            return TryResolveRemoteGunEffectAnchor(slot, secondary, gunId, equipmentRevision, out anchor, out visible);
        }

        private bool TryResolveRemoteGunEffectAnchor(int slot, bool secondary, ushort gunId,
            ushort equipmentRevision, out Transform anchor, out bool visible)
        {
            anchor = null;
            visible = false;
            RemoteGunVisual visual;
            var visuals = secondary ? weaponsState.remoteSecondaryGunVisuals : weaponsState.remoteGunVisuals;
            if (!visuals.TryGetValue(slot, out visual)
                || !GunEffectAnchor.TrySelectVisual(visual.go, visual.sprite, visual.drawReady,
                    visual.gunId, gunId, out anchor)) return false;
            // TalkingGun can keep an existing box at this anchor even when the descriptor is stale.
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            return descriptor != null && GunEffectAnchor.TryResolveVisibility(secondary, gunId, equipmentRevision,
                descriptor.equipmentRevision, descriptor.gunId, descriptor.secondaryFlags, descriptor.secondaryGunId,
                visual.go, visual.sprite, out visible);
        }

        private void InstallPersonalGunSelectHooks(Harmony harmony)
        {
            MethodInfo routine = AccessTools.Method(typeof(GameUIRoot), "HandleMetalGearGunSelect",
                new Type[] { typeof(PlayerController), typeof(int) });
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(routine);
            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalGunSelectTranspiler"));
            harmony.Patch(moveNext,
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseInputTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PersonalGunSelectTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo register = AccessTools.Method(typeof(BraveTime), "RegisterTimeScaleMultiplier",
                new Type[] { typeof(float), typeof(GameObject) });
            MethodInfo clear = AccessTools.Method(typeof(BraveTime), "ClearMultiplier",
                new Type[] { typeof(GameObject) });
            MethodInfo personalRegister = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterPersonalGunSelectTimeScale");
            MethodInfo personalClear = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClearPersonalGunSelectTimeScale");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(register))
                    instruction.operand = personalRegister;
                else if (instruction.Calls(clear))
                    instruction.operand = personalClear;
                yield return instruction;
            }
        }

        private static void RegisterPersonalGunSelectTimeScale(float multiplier, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted)
            {
                plugin.personalGunSelectSources.Add(source);
                plugin.SetSteamNotice(MenuText("Multiplayer gun selection adds no slow motion; damage is still possible.",
                    "联机选枪不提供慢动作，开菜单仍可能受伤。"), 5f);
                return;
            }
            BraveTime.RegisterTimeScaleMultiplier(multiplier, source);
        }

        private static void ClearPersonalGunSelectTimeScale(GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.personalGunSelectSources.Remove(source))
                return;
            BraveTime.ClearMultiplier(source);
        }
    }
}
