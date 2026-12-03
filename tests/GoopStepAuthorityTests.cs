using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace UnityEngine { public struct Vector2 { } }
public struct IntVector2 { public int x, y; }
public class GameActor { public int Contacts, Damage, Status; }
public sealed class AIActor : GameActor { }
public sealed class PlayerController : GameActor { }
public sealed class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public bool IsFoyer, IsLoadingLevel;
}
public sealed class DeadlyDeadlyGoopManager
{
    private sealed class GoopPositionData { public float remainingLifespan = 20; }
    private readonly GoopPositionData[] cells = { new GoopPositionData(), new GoopPositionData() };
    public Action BeforeWrite, AfterContact;
    public float Lifetime(int i) { return cells[i].remainingLifespan; }
    // Deliberately small native boundary: only the product hook decides authority.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool ProcessGameActor(GameActor actor)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (BeforeWrite != null) BeforeWrite();
            cells[i].remainingLifespan = 3;
        }
        actor.Contacts++;
        DoGoopEffect(actor, new IntVector2());
        DoTimelessGoopEffect(actor, new IntVector2());
        if (AfterContact != null) AfterContact();
        return true;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoGoopEffect(GameActor actor, IntVector2 point) { actor.Damage++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoTimelessGoopEffect(GameActor actor, IntVector2 point) { actor.Status++; }
    public void AddGoopCircle() { }
    public void AddGoopRing() { }
    public void AddGoopLine() { }
    public void AddGoopRect() { }
    public void RemoveGoopCircle() { }
    public void IgniteGoopCircle(Vector2 a, float b) { }
    public void FreezeGoopCircle(Vector2 a, float b) { }
    public void ElectrifyGoopCircle(Vector2 a, float b) { }
    public void IgniteGoopLine(Vector2 a, Vector2 b, float c) { }
    public void FreezeGoopLine(Vector2 a, Vector2 b, float c) { }
    public void ElectrifyGoopLine(Vector2 a, Vector2 b, float c) { }
    public void IgniteCell(IntVector2 a) { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting, goopNativeInstalling, applyingNetworkGoop;
        private int mySlot = 1;
        private const int MaxPeers = 3;
        private long goopNativeEffectsDuringInstall, goopNativeIgnitions, goopNativeIgnitionsDuringInstall;
        private void ProbeGoopNativeAdapter() { }
        private bool goopNativeAdapterReady, goopIgniteCellPublishable;
        private void InstallGoopCellHooks(Harmony harmony, MethodInfo igniteCell) { }
        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte kind, int x, int y, float fraction) { throw new InvalidOperationException("Unexpected cell capture in step fixture"); }
        private void LogBoth(string text) { }
        public static void GoopCirclePostfix() { }
        public static void GoopRingPostfix() { }
        public static void GoopLinePostfix() { }
        public static void GoopRectPostfix() { }
        public static void GoopRemoveCirclePostfix() { }
        public static void GoopTransformPostfix() { }
        public static void GoopTransformLinePostfix() { }
        private static int checks, failures;
        private static void Case(string name, Action test)
        {
            checks++;
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + ": " + e.GetBaseException().Message); }
        }
        private static void Require(bool condition) { if (!condition) throw new Exception("assertion failed"); }
        private static PlayerController Scene(out EtgMultiplayerPlugin plugin)
        {
            Instance = plugin = new EtgMultiplayerPlugin();
            PlayerController player = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            return player;
        }
        private static void NativeContract(string path)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                TypeDefinition manager = assembly.MainModule.GetType("DeadlyDeadlyGoopManager");
                MethodDefinition process = manager.Methods.Single(m => m.Name == "ProcessGameActor");
                var stores = process.Body.Instructions.Where(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld
                    && ((FieldReference)i.Operand).FullName ==
                    "System.Single DeadlyDeadlyGoopManager/GoopPositionData::remainingLifespan").ToArray();
                Case("native-exact-one-player-step-lifetime-store", () => Require(stores.Length == 1));
                Case("native-no-exception-regions-in-process", () => Require(process.Body.ExceptionHandlers.Count == 0));
                Case("native-process-instance-bool-actor-signature", () => Require(!process.IsStatic
                    && process.ReturnType.FullName == "System.Boolean" && process.Parameters.Count == 1
                    && process.Parameters[0].ParameterType.FullName == "GameActor"));
                var calls = process.Body.Instructions.Where(i => i.Operand is MethodReference)
                    .Select(i => ((MethodReference)i.Operand).Name).ToArray();
                Case("native-retains-player-poison-ammo-and-effects", () => Require(
                    calls.Contains("IncreasePoison") && calls.Contains("HandleAmmoDrain")
                    && calls.Contains("DoTimelessGoopEffect") && calls.Contains("InitialGoopEffect")));
                foreach (var instruction in process.Body.Instructions) Console.WriteLine("NATIVE_IL " + instruction);
            }
        }
        private static List<CodeInstruction> Rewrite(List<CodeInstruction> body, MethodBase method, ILGenerator generator)
        {
            MethodInfo transpiler = typeof(EtgMultiplayerPlugin).GetMethod("GoopPlayerStepTranspiler");
            Require(transpiler != null);
            return ((IEnumerable<CodeInstruction>)transpiler.Invoke(null, new object[] { body, method, generator })).ToList();
        }
        private static void ShapeCases()
        {
            FieldInfo field = typeof(DeadlyDeadlyGoopManager).GetNestedType("GoopPositionData", BindingFlags.NonPublic)
                .GetField("remainingLifespan");
            MethodInfo method = typeof(DeadlyDeadlyGoopManager).GetMethod("ProcessGameActor");
            foreach (string fault in new[] { "missing", "duplicate", "foreign-field", "exception-block", "wrong-method" })
                Case("reject-native-shape-" + fault, () => {
                    ILGenerator il = new DynamicMethod("shape", typeof(void), Type.EmptyTypes).GetILGenerator();
                    var store = new CodeInstruction(OpCodes.Stfld, field);
                    var body = new List<CodeInstruction> { store };
                    if (fault == "missing") body.Clear();
                    if (fault == "duplicate") body.Add(new CodeInstruction(store));
                    if (fault == "foreign-field") store.operand = typeof(GameActor).GetField("Contacts");
                    if (fault == "exception-block") store.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                    bool rejected = false;
                    try { Rewrite(body, fault == "wrong-method" ? typeof(DeadlyDeadlyGoopManager).GetMethod("AddGoopCircle") : method, il); }
                    catch (TargetInvocationException e) { rejected = e.InnerException is InvalidOperationException; }
                    Require(rejected);
                });
            Case("transpiler-preserves-input-and-incoming-label", () => {
                ILGenerator il = new DynamicMethod("shape", typeof(void), Type.EmptyTypes).GetILGenerator();
                Label label = il.DefineLabel();
                var store = new CodeInstruction(OpCodes.Stfld, field);
                store.labels.Add(label);
                var source = new List<CodeInstruction> { store };
                var output = Rewrite(source, method, il);
                Require(source.Count == 1 && store.opcode == OpCodes.Stfld && store.labels.SequenceEqual(new[] { label }));
                Require(output[0].labels.Contains(label) && !ReferenceEquals(output[0], store)
                    && output.Count(i => i.opcode == OpCodes.Stfld) == 1);
            });
        }
        public static int Main(string[] args)
        {
            NativeContract(args[0]);
            EtgMultiplayerPlugin plugin;
            PlayerController player = Scene(out plugin);
            var harmony = new Harmony("etgm.tests.goop-step");
            plugin.InstallGoopHooks(harmony);
            Case("actual-installer-registers-step-transpiler", () => Require(Harmony.GetPatchInfo(
                typeof(DeadlyDeadlyGoopManager).GetMethod("ProcessGameActor")).Transpilers.Count == 1));
            foreach (string mode in new[] { "client", "host", "offline", "absent", "client-install", "host-install",
                "client-replay", "host-replay", "loading", "foyer", "unbound", "remote", "enemy" })
                Case("native-step-" + mode, () => {
                    player = Scene(out plugin);
                    var manager = new DeadlyDeadlyGoopManager();
                    GameActor actor = player;
                    plugin.hosting = mode.StartsWith("host");
                    plugin.goopNativeInstalling = mode.EndsWith("install");
                    plugin.applyingNetworkGoop = mode.EndsWith("replay");
                    if (mode == "offline") plugin.sessionStarted = false;
                    if (mode == "absent") Instance = null;
                    if (mode == "loading") GameManager.Instance.IsLoadingLevel = true;
                    if (mode == "foyer") GameManager.Instance.IsFoyer = true;
                    if (mode == "unbound") plugin.mySlot = 0;
                    if (mode == "remote") actor = new PlayerController();
                    if (mode == "enemy") actor = new AIActor();
                    bool gameplay = mode == "client" || mode == "host" || mode == "offline" || mode == "absent";
                    bool world = mode == "host" || mode == "offline" || mode == "absent";
                    Require(manager.ProcessGameActor(actor) == gameplay);
                    Require(manager.Lifetime(0) == (world ? 3 : 20) && manager.Lifetime(1) == (world ? 3 : 20));
                    Require(actor.Contacts == (gameplay ? 1 : 0) && actor.Damage == (gameplay ? 1 : 0)
                        && actor.Status == (gameplay ? 1 : 0));
                });
            Case("host-to-client-between-native-stores", () => {
                player = Scene(out plugin); plugin.hosting = true;
                var manager = new DeadlyDeadlyGoopManager(); int calls = 0;
                manager.BeforeWrite = () => { if (++calls == 2) plugin.hosting = false; };
                Require(manager.ProcessGameActor(player) && manager.Lifetime(0) == 3 && manager.Lifetime(1) == 20);
                Require(player.Contacts == 1 && player.Damage == 1);
            });
            Case("native-exception-propagates-without-leaked-write-scope", () => {
                player = Scene(out plugin);
                var manager = new DeadlyDeadlyGoopManager();
                manager.AfterContact = () => { throw new InvalidOperationException("native-boundary-failure"); };
                bool threw = false;
                try { manager.ProcessGameActor(player); }
                catch (InvalidOperationException e) { threw = e.Message == "native-boundary-failure"; }
                Require(threw && manager.Lifetime(0) == 20);
                manager.AfterContact = null; plugin.hosting = true;
                Require(manager.ProcessGameActor(player) && manager.Lifetime(0) == 3);
            });
            Case("repeated-client-contacts-never-age-cells", () => {
                player = Scene(out plugin);
                var manager = new DeadlyDeadlyGoopManager();
                for (int i = 0; i < 1024; i++) Require(manager.ProcessGameActor(player));
                Require(manager.Lifetime(0) == 20 && player.Contacts == 1024 && player.Status == 1024);
            });
            foreach (string mode in new[] { "host", "client", "host-install", "host-replay", "offline", "absent" })
                Case("write-site-authority-" + mode, () => {
                    player = Scene(out plugin);
                    plugin.hosting = mode.StartsWith("host");
                    plugin.goopNativeInstalling = mode.EndsWith("install");
                    plugin.applyingNetworkGoop = mode.EndsWith("replay");
                    if (mode == "offline") plugin.sessionStarted = false;
                    if (mode == "absent") Instance = null;
                    var gate = typeof(EtgMultiplayerPlugin).GetMethod("GoopPlayerStepAllowed");
                    Require(gate != null);
                    Require((bool)gate.Invoke(null, null) == (mode == "host" || mode == "offline" || mode == "absent"));
                });
            ShapeCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " actualHarmony=true nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
