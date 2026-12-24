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
            // BepInEx may run this Awake before the optional plugin's Awake.
            TryInstallStartupHook("WeaponWheelSelect", delegate {
                if (!TryInstallWeaponWheelGuard(harmony))
                    StartCoroutine(RetryWeaponWheelAfterStartup(harmony));
            });
        }

        private System.Collections.IEnumerator RetryWeaponWheelAfterStartup(Harmony harmony)
        {
            yield return null;
            TryInstallStartupHook("WeaponWheelSelect (late)", delegate { TryInstallWeaponWheelGuard(harmony); });
        }

        private const string WeaponWheelGuid = "morphious86.etg.radialgunselect";

        private static bool TryInstallWeaponWheelGuard(Harmony harmony)
        {
            BepInEx.PluginInfo info;
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(WeaponWheelGuid, out info)
                || info == null || info.Instance == null) return false;
            if (info.Metadata == null || info.Metadata.GUID != WeaponWheelGuid
                || info.Metadata.Version != new Version(1, 1, 0)) return true;
            Assembly assembly = info.Instance.GetType().Assembly;
            AssemblyName name = assembly.GetName();
            if (name.Name != "RadialGunSelect" || name.Version != new Version(1, 0, 0, 0)) return true;

            // The verified entry is a private static factory, not the public overload
            // or the compiler-generated iterator. Do not resolve or load a mod by name.
            Type owner = assembly.GetType("RadialGunSelect.HooksManager", false, false);
            if (owner == null || owner.Assembly != assembly) return true;
            MethodInfo target = UniqueWeaponWheelFactory(owner.GetMethods(
                BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Static));
            if (target != null)
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WeaponWheelFactoryPrefix"));
            return true;
        }

        private static bool ExactWheelParameter(ParameterInfo p, Type expected)
        {
            return p.ParameterType == expected && !p.IsIn && !p.IsOut && !p.IsOptional
                && p.GetRequiredCustomModifiers().Length == 0 && p.GetOptionalCustomModifiers().Length == 0;
        }

        private static MethodInfo UniqueWeaponWheelFactory(MethodInfo[] methods)
        {
            MethodInfo target = null;
            Type[] args = { typeof(Func<GameUIRoot, PlayerController, int, System.Collections.IEnumerator>),
                typeof(GameUIRoot), typeof(PlayerController), typeof(int) };
            foreach (MethodInfo method in methods)
            {
                if (method.Name != "HandleMetalGearGunSelect" || !method.IsStatic || !method.IsPrivate
                    || method.IsGenericMethod || method.ContainsGenericParameters
                    || method.CallingConvention != CallingConventions.Standard
                    || !ExactWheelParameter(method.ReturnParameter, typeof(System.Collections.IEnumerator))) continue;
                ParameterInfo[] p = method.GetParameters();
                if (p.Length != args.Length || !ExactWheelParameter(p[0], args[0]) || !ExactWheelParameter(p[1], args[1])
                    || !ExactWheelParameter(p[2], args[2]) || !ExactWheelParameter(p[3], args[3])) continue;
                if (target != null) return null;
                target = method;
            }
            return target;
        }

        private static bool WeaponWheelFactoryPrefix(Func<GameUIRoot, PlayerController, int, System.Collections.IEnumerator> __0,
            GameUIRoot __1, PlayerController __2, int __3, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            __result = __0(__1, __2, __3);
            return false;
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
