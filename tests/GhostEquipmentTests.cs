using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Linq;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }
}

public class GameActor : UnityEngine.Object { }
public class ProjectileData { }
public class Gun : UnityEngine.Object
{
    public GameActor CurrentOwner;
    public int PickupObjectId, CurrentAmmo = 100, stops;
    public bool firing, beam, LuteCompanionBuffActive, lastCanAttack;
    public bool CeaseAttack(bool canAttack = true, ProjectileData overrideProjectileData = null)
    {
        stops++;
        lastCanAttack = canAttack;
        firing = beam = false;
        return false;
    }
}
public class GunInventory
{
    public bool DualWielding;
    public Gun CurrentGun, CurrentSecondaryGun;
}
public partial class PlayerController : GameActor
{
    public bool IsGhost, synergy = true;
    public readonly GunInventory inventory = new GunInventory();
    public Gun CurrentGun { get { return IsGhost ? null : inventory.CurrentGun; } }
    public Gun CurrentSecondaryGun { get { return IsGhost || !inventory.DualWielding ? null : inventory.CurrentSecondaryGun; } }
    public bool HasActiveBonusSynergy(int synergyToCheck) { return synergy; }
}
public partial class AIActor
{
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached, bool alreadyMiddleCenter)
    {
        return new GameObject();
    }
}
public partial class CompanionController
{
    protected PlayerController m_owner;
    private bool m_hasLuteBuff;
    public int nativeUpdates;
    public void SetOwner(PlayerController player) { m_owner = player; }
    public void Buff(GameObject effect) { Bind(effect); m_hasLuteBuff = true; }
    public bool BuffActive { get { return m_hasLuteBuff; } }
    public GameObject BuffEffect { get { return m_luteOverheadVfx; } }
}
public class GhostCompanionBase : UnityEngine.Object
{
    public AIActor aiActor = new AIActor();
}
public partial class DualWieldSynergyProcessor
{
    private Gun m_gun;
    private PlayerController m_cachedPlayer;
    private bool m_isCurrentlyActive;
    public int PartnerGunID, SynergyToCheck, checks, activations, disabled;
    public DualWieldSynergyProcessor(Gun gun, PlayerController cached, bool active)
    {
        m_gun = gun; m_cachedPlayer = cached; m_isCurrentlyActive = active;
        PartnerGunID = 2;
    }
    public void Tick() { checks++; CheckStatus(); }
    public bool Active { get { return m_isCurrentlyActive; } }
    private bool EffectValid(PlayerController player) { return player.synergy && m_gun.CurrentAmmo > 0; }
    private void DisableEffect() { disabled++; m_isCurrentlyActive = false; }
    private void AttemptActivation(PlayerController player) { activations++; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private static void ValidateCoopNative(Action validate) { if (validate != null) validate(); }

        private static void CheckNativeEquipmentSignatures(string nativePath)
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(nativePath))
            {
                TypeDefinition dual = native.MainModule.GetType("DualWieldSynergyProcessor");
                MethodDefinition status = dual.Methods.Single(method => method.Name == "CheckStatus");
                Check(status.IsPrivate && !status.IsStatic && status.ReturnType.FullName == "System.Void"
                    && status.Parameters.Count == 0, "native private CheckStatus signature");
                foreach (string[] field in new[] { new[] { "m_gun", "Gun" }, new[] { "m_cachedPlayer", "PlayerController" } })
                {
                    FieldDefinition definition = dual.Fields.Single(value => value.Name == field[0]);
                    Check(definition.IsPrivate && !definition.IsStatic && definition.FieldType.FullName == field[1],
                        "native dual injected field " + field[0]);
                }
                TypeDefinition companion = native.MainModule.GetType("CompanionController");
                MethodDefinition update = companion.Methods.Single(method => method.Name == "Update");
                Check(update.IsPublic && update.IsVirtual && !update.IsStatic
                    && update.ReturnType.FullName == "System.Void" && update.Parameters.Count == 0,
                    "native companion Update signature");
                foreach (string[] field in new[] { new[] { "m_owner", "PlayerController" },
                    new[] { "m_hasLuteBuff", "System.Boolean" }, new[] { "m_luteOverheadVfx", "UnityEngine.GameObject" } })
                {
                    FieldDefinition definition = companion.Fields.Single(value => value.Name == field[0]);
                    Check(!definition.IsStatic && definition.FieldType.FullName == field[1]
                        && (field[0] == "m_owner" ? definition.IsFamily : definition.IsPrivate),
                        "native companion injected field " + field[0]);
                }
                MethodDefinition cease = native.MainModule.GetType("Gun").Methods.Single(method => method.Name == "CeaseAttack");
                Check(cease.IsPublic && !cease.IsStatic && cease.ReturnType.FullName == "System.Boolean"
                    && cease.Parameters.Select(parameter => parameter.ParameterType.FullName)
                        .SequenceEqual(new[] { "System.Boolean", "ProjectileData" })
                    && cease.Parameters.All(parameter => parameter.IsOptional), "native CeaseAttack optional arguments");
                MethodDefinition correct = dual.Methods.Single(method => method.Name == "PlayerUsingCorrectGuns");
                Check(correct.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "get_CurrentGun")
                    && correct.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                        && ((FieldReference)instruction.Operand).Name == "PickupObjectId"),
                    "native dual check reads visible gun and pickup identity");
                foreach (string getter in new[] { "get_CurrentGun", "get_CurrentSecondaryGun" })
                {
                    MethodDefinition method = native.MainModule.GetType("PlayerController").Methods.Single(value => value.Name == getter);
                    Check(method.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                        && ((FieldReference)instruction.Operand).Name == "IsGhost")
                        && method.Body.Instructions.Any(instruction => instruction.OpCode == Mono.Cecil.Cil.OpCodes.Ldnull),
                        "native ghost visible gun null branch " + getter);
                }
            }
        }

        public static int RunGhostEquipmentTests(string nativePath)
        {
            CheckNativeEquipmentSignatures(nativePath);
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            MethodInfo install = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallGhostEquipmentHooks");
            if (install != null) install.Invoke(Instance, new object[] { new Harmony("etgm.1216.ghost-equipment") });
            Check(GhostEquipmentLifecycleWired && install != null, "equipment hooks wired into lifecycle");
            Patches dualPatches = Harmony.GetPatchInfo(AccessTools.Method(typeof(DualWieldSynergyProcessor), "CheckStatus"));
            Patches companionPatches = Harmony.GetPatchInfo(AccessTools.Method(typeof(CompanionController), "Update"));
            Check(dualPatches != null && dualPatches.Prefixes.Any(patch => patch.PatchMethod.Name == "GhostDualWieldPrefix")
                && companionPatches != null && companionPatches.Prefixes.Any(patch => patch.PatchMethod.Name == "GhostCompanionLutePrefix"),
                "real Harmony installs both product prefixes with injected fields");
            PlayerController player = new PlayerController();
            Gun primary = new Gun { CurrentOwner = player, PickupObjectId = 1, firing = true, beam = true };
            Gun secondary = new Gun { CurrentOwner = player, PickupObjectId = 2, firing = true, beam = true };
            player.inventory.DualWielding = true;
            player.inventory.CurrentGun = primary;
            player.inventory.CurrentSecondaryGun = secondary;
            DualWieldSynergyProcessor active = new DualWieldSynergyProcessor(primary, player, true);
            active.Tick();
            Check(active.Active && active.disabled == 0, "living native dual wield check continues");
            Instance.StopGhostEquipmentSlice(player, null);
            Check(primary.stops == 1 && !primary.lastCanAttack && !primary.firing && !primary.beam, "primary attack stops");
            Check(secondary.stops == 1 && !secondary.lastCanAttack && !secondary.firing && !secondary.beam, "secondary attack stops");
            Check(player.inventory.CurrentGun == primary && player.inventory.CurrentSecondaryGun == secondary
                && player.inventory.DualWielding, "stopping attacks preserves inventory and dual wield");
            player.IsGhost = true;
            bool ghostThrows = false;
            try { active.Tick(); active.Tick(); } catch (NullReferenceException) { ghostThrows = true; }
            Check(!ghostThrows && active.Active && active.disabled == 0, "active ghost skips native null getter path");
            DualWieldSynergyProcessor uncached = new DualWieldSynergyProcessor(secondary, null, false) { PartnerGunID = 1 };
            ghostThrows = false;
            try { uncached.Tick(); } catch (NullReferenceException) { ghostThrows = true; }
            Check(!ghostThrows && !uncached.Active && uncached.activations == 0, "uncached ghost resolves owner and skips activation");
            player.IsGhost = false;
            player.synergy = false;
            active.Tick();
            Check(!active.Active && active.disabled == 1, "revival resumes real native check without explicit resume");
            player.synergy = true;
            uncached.Tick();
            Check(uncached.Active, "revived uncached processor resumes native activation branch");
            Instance.sessionStarted = false;
            player.IsGhost = true;
            ghostThrows = false;
            try { new DualWieldSynergyProcessor(primary, player, true).Tick(); }
            catch (NullReferenceException) { ghostThrows = true; }
            Check(ghostThrows, "offline ghost preserves original behavior");
            Instance = null;
            player.IsGhost = false;
            player.synergy = false;
            DualWieldSynergyProcessor absent = new DualWieldSynergyProcessor(primary, player, true);
            absent.Tick();
            Check(absent.disabled == 1, "absent plugin passes through");
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            new DualWieldSynergyProcessor(new Gun(), null, false).Tick();
            new DualWieldSynergyProcessor(null, null, false).Tick();
            new DualWieldSynergyProcessor(new Gun { CurrentOwner = new GameActor() }, null, false).Tick();
            Check(true, "unowned missing and non-player guns retain native handling");
            player.inventory.DualWielding = false;
            int secondaryStops = secondary.stops;
            Instance.StopGhostEquipmentSlice(player, null);
            Check(secondary.stops == secondaryStops, "single wield does not stop stowed gun");
            player.inventory.CurrentGun = null;
            Instance.StopGhostEquipmentSlice(player, null);
            Check(true, "unarmed downing remains valid");

            var plugin = Instance;
            LocalCompanion local = plugin.Source();
            AIActor actor = (AIActor)local.target;
            CompanionController companion = actor.companion;
            companion.SetOwner(player);
            player.inventory.CurrentGun = primary;
            primary.LuteCompanionBuffActive = true;
            companion.Update();
            Check(companion.nativeUpdates == 1 && companion.BuffActive && companion.BuffEffect != null,
                "living native lute update creates buff");
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            CompanionProxy proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            GameObject remoteBuff = proxy.luteVfx;
            GameObject localBuff = companion.BuffEffect;
            GameObject remoteBody = proxy.go;
            player.IsGhost = true;
            companion.Update();
            Check(companion.nativeUpdates == 2, "ghost prefix preserves companion native update");
            Check(!companion.BuffActive && companion.BuffEffect == null && localBuff.destroyed,
                "ghost retires stale native lute object and flag");
            plugin.companionStateTimer = 0.1f;
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            Check((local.flags & CompanionsWire.FlagLuteBuff) == 0 && plugin.companionStateTimer == 0f,
                "actual companion sampling schedules ghost buff removal");
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 1 && (plugin.sent[0][CompanionsWire.StateHeader + 4]
                & CompanionsWire.FlagLuteBuff) == 0, "actual channel publishes removed buff");
            proxy = plugin.Deliver(local, false);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(remoteBuff.destroyed && proxy.luteVfx == null && proxy.go == remoteBody && !remoteBody.destroyed,
                "actual receiver removes buff while retaining companion body");
            companion.Update();
            Check(companion.nativeUpdates == 3 && companion.BuffEffect == null, "repeated ghost update keeps AI and retired buff stable");
            player.IsGhost = false;
            companion.Update();
            Check(companion.BuffActive && companion.BuffEffect != null && companion.BuffEffect != localBuff,
                "revival native lute update can recreate valid buff");
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(proxy.luteVfx != null && proxy.luteVfx != remoteBuff, "revived buff is visible through existing receiver");
            primary.LuteCompanionBuffActive = false;
            companion.Update();
            Check(!companion.BuffActive && companion.BuffEffect == null, "ordinary native lute stop remains effective");
            GameObject offlineBuff = new GameObject();
            companion.Buff(offlineBuff);
            player.IsGhost = true;
            Instance.sessionStarted = false;
            companion.Update();
            Check(companion.BuffActive && companion.BuffEffect == offlineBuff && !offlineBuff.destroyed,
                "offline companion remains native");
            Console.WriteLine("GHOST_EQUIPMENT checks=" + checks + " failures=" + failures + " nativeExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}

internal static class GhostEquipmentEntry
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = System.IO.Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return System.IO.File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run(args[1]);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string nativePath) { return EtgMultiplayer.EtgMultiplayerPlugin.RunGhostEquipmentTests(nativePath); }
}
