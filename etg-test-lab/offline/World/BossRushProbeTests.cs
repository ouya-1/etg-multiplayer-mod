using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

public sealed partial class RealPlayProbe
{
    private struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero = new Vector2();
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    private sealed class PixelCollider
    {
        public bool Enabled = true, IsTrigger, compatible = true;
        public Vector2 UnitCenter;
        public bool CanCollideWith(PixelCollider other) { return compatible && other.compatible; }
    }
    private sealed class CollisionData { }
    private sealed class SpeculativeRigidbody
    {
        public delegate void OnTriggerDelegate(SpeculativeRigidbody other, SpeculativeRigidbody source, CollisionData data);
        public OnTriggerDelegate OnEnterTrigger;
        public List<PixelCollider> PixelColliders = new List<PixelCollider>();
        public void Enter(SpeculativeRigidbody other, SpeculativeRigidbody source)
        {
            if (OnEnterTrigger != null) OnEnterTrigger(other, source, new CollisionData());
        }
    }
    private sealed class PlayerController
    {
        public Vector2 CenterPosition;
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public bool IsInputOverridden, usingForcedInput;
        public Vector2 forcedInput;
    }
    private struct ShortcutDefinition { public bool IsBossRush, IsSuperBossRush; }
    private sealed class ShortcutElevatorController
    {
        public SpeculativeRigidbody BossRushTriggerZone;
        public ShortcutDefinition selected = new ShortcutDefinition { IsBossRush = true };
        public int payments;
        public void SetBossRushPaymentValid() { payments++; }
    }
    private string role = "A", FullRunRouteName = "BossRush", paymentArgument;
    private bool FullRunMode = true;
    private string Arg(string name) { return name == "-etgm-bossrush-skip-payment" ? paymentArgument : null; }
    private static ShortcutDefinition FullRunRushChoice(ShortcutElevatorController elevator) { return elevator.selected; }
    private static void PaymentBypass()
    {
        foreach (string scenario in new[] { "authorized", "default", "false", "case", "client", "mainline", "not-fullrun", "ordinary-selection", "super" })
        {
            RealPlayProbe p = new RealPlayProbe { paymentArgument = "true" };
            ShortcutElevatorController elevator = new ShortcutElevatorController();
            switch (scenario)
            {
                case "default": p.paymentArgument = null; break;
                case "false": p.paymentArgument = "false"; break;
                case "case": p.paymentArgument = "True"; break;
                case "client": p.role = "B"; break;
                case "mainline": p.FullRunRouteName = "Mainline"; break;
                case "not-fullrun": p.FullRunMode = false; break;
                case "ordinary-selection": elevator.selected.IsBossRush = false; break;
                case "super": elevator.selected.IsSuperBossRush = true; break;
            }
            bool rejected = false;
            try { p.ApplyFullRunRushPaymentBypass(elevator); } catch (Exception) { rejected = true; }
            bool allowed = scenario == "authorized";
            Require(rejected != allowed && elevator.payments == (allowed ? 1 : 0), "payment bypass " + scenario);
        }
    }
    private static class Time { public static float realtimeSinceStartup; }
    private sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public bool IsFoyer = true, IsLoadingLevel;
    }
    private readonly List<Vector2> combatPath = new List<Vector2>();
    private int combatPathAt, moves, captures;
    private float combatRepathAt;
    private PlayerController combatPlayer = new PlayerController();
    private string output = "unused";
    private bool moveThrows;
    private static void Check(bool condition, string label) { if (!condition) throw new Exception(label); }
    private void Log(string text) { }
    private void CaptureProbeScreenshot(string path) { captures++; }
    private void CombatMoveTo(Vector2 point, float tolerance)
    {
        moves++; combatPlayer.usingForcedInput = true;
        if (moveThrows) throw new InvalidOperationException("movement failure");
    }
    private static void Announcement()
    {
        foreach (string outcome in new[] { "contact", "timeout", "loading", "scene", "move-error", "cancel" })
        {
            Time.realtimeSinceStartup = 0;
            GameManager.Instance = new GameManager();
            RealPlayProbe p = new RealPlayProbe();
            p.combatPlayer.specRigidbody.PixelColliders.Add(new PixelCollider());
            SpeculativeRigidbody zone = new SpeculativeRigidbody();
            zone.PixelColliders.Add(new PixelCollider { IsTrigger = true });
            int nativeCalls = 0;
            SpeculativeRigidbody.OnTriggerDelegate native = delegate { nativeCalls++; };
            zone.OnEnterTrigger = native;
            IEnumerator run = p.ApproachFullRunRushAnnouncement(
                new ShortcutElevatorController { BossRushTriggerZone = zone });
            Require(run.MoveNext() && p.moves == 1 && p.captures == 0, "announcement waits for native contact");
            zone.Enter(new SpeculativeRigidbody(), zone);
            Require(run.MoveNext(), "foreign player contact ignored");
            zone.Enter(p.combatPlayer.specRigidbody, new SpeculativeRigidbody());
            Require(run.MoveNext(), "foreign zone contact ignored");
            p.combatPlayer.IsInputOverridden = true;
            int moves = p.moves;
            Require(run.MoveNext() && p.moves == moves && !p.combatPlayer.usingForcedInput,
                "announcement respects native input override");
            p.combatPlayer.IsInputOverridden = false;
            bool failed = false;
            try
            {
                switch (outcome)
                {
                    case "contact":
                        zone.Enter(p.combatPlayer.specRigidbody, zone);
                        Require(!run.MoveNext() && p.captures == 1, "native contact finishes announcement");
                        break;
                    case "timeout": Time.realtimeSinceStartup = 31f; run.MoveNext(); break;
                    case "loading": GameManager.Instance.IsLoadingLevel = true; run.MoveNext(); break;
                    case "scene": GameManager.Instance.IsFoyer = false; run.MoveNext(); break;
                    case "move-error": p.moveThrows = true; run.MoveNext(); break;
                    case "cancel": ((IDisposable)run).Dispose(); break;
                }
            }
            catch (TimeoutException) { failed = outcome == "timeout"; }
            catch (InvalidOperationException) { failed = outcome == "loading" || outcome == "scene" || outcome == "move-error"; }
            Require(failed == (outcome != "contact" && outcome != "cancel"), "announcement outcome " + outcome);
            Require(zone.OnEnterTrigger == native && nativeCalls >= 2, "announcement preserves native subscription " + outcome);
            Require(!p.combatPlayer.usingForcedInput, "announcement releases movement " + outcome);
            if (outcome != "contact") Require(p.captures == 0, "no false announcement receipt " + outcome);
        }
    }
    private sealed class Point { public int x, y; }
    private sealed class Area { public Point basePosition = new Point(); }
    private sealed class RoomHandler
    {
        public Area area = new Area();
        public string name;
        public string GetRoomName() { return name; }
    }
    private sealed class FullRunBossExit { public int floor; public RoomHandler source; public string status = "PASS"; }
    private readonly Dictionary<int, List<RoomHandler>> fullRunRushBosses = new Dictionary<int, List<RoomHandler>>();
    private readonly HashSet<string> fullRunRushClears = new HashSet<string>();
    private readonly List<FullRunBossExit> fullRunBossExits = new List<FullRunBossExit>();
    private bool fullRunRushEntry = true, fullRunRushSettlement = true;
    private int combatBossRooms, writes;
    private void WriteFullRunRushBosses() { writes++; }
    private static int checks;
    private static void Require(bool condition, string label)
    {
        if (!condition) throw new Exception("FAIL: " + label);
        checks++;
    }
    private static RealPlayProbe Complete()
    {
        RealPlayProbe p = new RealPlayProbe();
        for (int world = 1; world <= 5; world++)
        {
            List<RoomHandler> rooms = new List<RoomHandler>();
            p.fullRunRushBosses.Add(world, rooms);
            for (int boss = 0; boss < (world == 5 ? 1 : 3); boss++)
            {
                RoomHandler room = new RoomHandler { name = "Boss" + boss };
                room.area.basePosition.x = boss * 20;
                room.area.basePosition.y = world * 20;
                rooms.Add(room);
                p.fullRunRushClears.Add(FullRunRushRoomKey(world, room));
                if (world < 5) p.fullRunBossExits.Add(new FullRunBossExit { floor = world, source = room });
                p.combatBossRooms++;
            }
        }
        return p;
    }
    private static IEnumerable<TypeDefinition> Types(TypeDefinition t)
    {
        yield return t;
        foreach (TypeDefinition child in t.NestedTypes)
            foreach (TypeDefinition nested in Types(child)) yield return nested;
    }
    private static List<MethodReference> Calls(TypeDefinition root, string name)
    {
        List<MethodReference> result = new List<MethodReference>();
        foreach (TypeDefinition t in Types(root))
            foreach (MethodDefinition m in t.Methods)
                if (m.HasBody && (m.Name == name || m.Name.Contains("<" + name + ">")
                    || t.Name.Contains("<" + name + ">")))
                    foreach (Instruction i in m.Body.Instructions)
                        if (i.Operand is MethodReference) result.Add((MethodReference)i.Operand);
        Require(result.Count > 0, "compiled method found " + name);
        return result;
    }
    private static void ReflectionContract(string path, string productPath)
    {
        using (AssemblyDefinition probe = AssemblyDefinition.ReadAssembly(path))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(productPath))
        {
            MethodDefinition target = product.MainModule.Types.SelectMany(Types)
                .SelectMany(t => t.Methods).Single(m => m.Name == "NativeBossRushFloorMatches");
            List<Instruction> calls = probe.MainModule.Types.SelectMany(Types)
                .SelectMany(t => t.Methods).Where(m => m.HasBody)
                .SelectMany(m => m.Body.Instructions)
                .Where(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == target.Name).ToList();
            Require(calls.Count == 1, "one native flow reflection call");
            Instruction count = calls[0].Next;
            Require(count.OpCode == OpCodes.Ldc_I4_3 && target.Parameters.Count == 3
                && count.Next.OpCode == OpCodes.Newarr
                && ((TypeReference)count.Next.Operand).FullName == "System.Object",
                "native flow reflection arity matches product");
            TypeDefinition root = probe.MainModule.Types.Single(t => t.Name == "RealPlayProbe");
            Require(Calls(root, "Run").Any(m => m.Name == "GetLastLoadedLevelDefinition"),
                "native flow check reads loaded definition");
        }
    }
    private static void NativeWiring(string path)
    {
        using (AssemblyDefinition a = AssemblyDefinition.ReadAssembly(path))
        {
            TypeDefinition root = a.MainModule.Types.Single(t => t.Name == "RealPlayProbe");
            foreach (string name in new[] { "EnterFullRunBossRush", "EnterFullRunRushRoom", "WalkFullRunRushFoyer",
                "ApproachFullRunRushAnnouncement", "PulseFullRunRushInteract", "RunFullRunBossRushFloor", "FullRunRushChoice",
                "FullRunRushTerminal", "FullRunRushVictoryOwnsInput" })
            {
                List<MethodReference> calls = Calls(root, name);
                string[] forbidden = { "SetBossRushPaymentValid", "TriggerShortcut", "LoadCustomFlowForDebug",
                    "LoadCustomLevel", "LoadNextLevel", "DelayedLoadBossrushFloor", "DebugLoadBossrushFloor",
                    "WarpToPoint", "SetTarget", "HandleTriggerEntered", "HandleWarpCooldown", "HandleRushTriggerEntered", "SendPlaymakerEvent",
                    "SetFlag", "ForceKill", "ApplyDamage", "RequestVictorySettlement", "StartSession" };
                Require(!calls.Any(m => forbidden.Contains(m.Name)), "no fixture-native bypass in " + name);
            }
            List<MethodReference> entry = Calls(root, "EnterFullRunBossRush");
            foreach (string name in new[] { "EnterFullRunRushRoom", "WalkFullRunRushFoyer", "ApproachFullRunRushAnnouncement", "PulseFullRunRushInteract", "CombatMoveTo", "Barrier" })
                Require(entry.Any(m => m.Name == name), "native input entry wiring " + name);
            Require(!entry.Any(m => m.Name == "PressFullRunInteract"), "ordinary NPC conversation is not Boss Rush announcement");
            Require(entry.Any(m => m.Name == "ApplyFullRunRushPaymentBypass")
                && entry.Any(m => m.Name == "get_FullRunRushSkipPayment"), "explicit payment exception wired");
            List<MethodReference> bypass = Calls(root, "ApplyFullRunRushPaymentBypass");
            Require(bypass.Count(m => m.Name == "SetBossRushPaymentValid") == 1
                && bypass.Any(m => m.Name == "Check")
                && !bypass.Any(m => new[] { "TriggerShortcut", "LoadNextLevel", "LoadCustomLevel", "SetFlag", "WarpToPoint",
                    "DelayedLoadBossrushFloor", "LoadCustomFlowForDebug", "StartSession", "SendPlaymakerEvent" }.Contains(m.Name)),
                "payment exception changes only payment validity");
            List<MethodReference> announcement = Calls(root, "ApproachFullRunRushAnnouncement");
            Require(announcement.Any(m => m.Name == "TryFullRunRushTriggerPoint")
                && announcement.Any(m => m.Name == "CombatMoveTo"), "announcement uses native collision geometry and input");
            List<MethodReference> roomEntry = Calls(root, "EnterFullRunRushRoom");
            Require(roomEntry.Any(m => m.Name == "FullRunWalkingReachable")
                && roomEntry.Any(m => m.Name == "CombatMoveTo")
                && roomEntry.Any(m => m.Name == "TryFullRunRushTriggerPoint")
                && roomEntry.Any(m => m.Name == "GetAbsoluteRoomFromPosition"),
                "room entry follows reachable paired native trigger");
            List<MethodReference> floor = Calls(root, "RunFullRunBossRushFloor");
            foreach (string name in new[] { "CombatRoute", "WalkCombatRoom", "WalkFullRunBossExitRoute", "RunFullRunPedestals", "FullRunBoardElevator" })
                Require(floor.Any(m => m.Name == name), "multi-boss floor wiring " + name);
            Require(Calls(root, "RunCombatFloor").Any(m => m.Name == "RunFullRunBossRushFloor"), "unified combat entry");
            Require(Calls(root, "Start").Any(m => m.Name == "Run")
                && Calls(root, "Run").Any(m => m.Name == "EnterFullRunBossRush"), "unified foyer entry");
            Require(Calls(root, "RecordCombatEvidence").Any(m => m.Name == "FinishFullRunBossRush"), "completion uses room-set validation");
            Require(Calls(root, "LateUpdate").Any(m => m.Name == "ObserveFullRunRushFrames"), "capture independent of combat input");
            List<MethodReference> frames = Calls(root, "ObserveFullRunRushFrames");
            Require(frames.Any(m => m.Name == "FullRunRushCaptureDue")
                && frames.Any(m => m.Name == "CaptureProbeScreenshot")
                && frames.Any(m => m.Name == "AppendAllText"), "bounded capture uses existing image and metadata pipeline");
            List<MethodReference> visuals = Calls(root, "CaptureEnemyVisuals");
            Require(visuals.Any(m => m.Name == "ProbeObservationWorld")
                && visuals.Any(m => m.Name == "GetAbsoluteRoomFromPosition"),
                "enemy capture uses synchronized world and physical room fallback");
            Require(Calls(root, "ObserveCombatState").Any(m => m.Name == "CombatActorRoomName"),
                "actor diagnostics include native transform room");
            Require(Calls(root, "WalkCombatRoom").Any(m => m.Name == "FullRunRushVictoryOwnsInput")
                && Calls(root, "WalkCombatRoom").Any(m => m.Name == "CombatTick"),
                "fight loop retains ownership branch and combat checks");
            Require(Calls(root, "FullRunRushTerminal").Any(m => m.Name == "FullRunRushVictoryOwnsInput"),
                "terminal completion shares current-room victory ownership");
            foreach (string name in new[] { "FullRunRushVictoryOwnsInput", "FullRunRushTerminal" })
            {
                MethodDefinition method = root.Methods.Single(m => m.Name == name);
                Require(!method.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld || i.OpCode == OpCodes.Stsfld),
                    "victory predicate writes no callback or product state " + name);
            }
        }
    }
    public static int Main(string[] args)
    {
        try
        {
            ReflectionContract(args[0], args[1]);
            if (args.Length > 2 && args[2] == "--reflection-only")
            {
                Console.WriteLine("PASS reflection contract");
                return 0;
            }
            PaymentBypass();
            Announcement();
            PlayerController player = new PlayerController { CenterPosition = new Vector2(1, 2) };
            PixelCollider playerBody = new PixelCollider { UnitCenter = new Vector2(1, 1) };
            player.specRigidbody.PixelColliders.Add(playerBody);
            SpeculativeRigidbody doorway = new SpeculativeRigidbody();
            doorway.PixelColliders.Add(new PixelCollider { UnitCenter = new Vector2(51, 39) });
            PixelCollider trigger = new PixelCollider { IsTrigger = true, UnitCenter = new Vector2(52, 42) };
            doorway.PixelColliders.Add(trigger);
            Vector2 point;
            Require(TryFullRunRushTriggerPoint(doorway, player, out point) && point.x == 52,
                "entry uses trigger not primary body");
            Require(point.y == 43, "entry compensates player collider offset");
            trigger.Enabled = false;
            Require(!TryFullRunRushTriggerPoint(doorway, player, out point), "disabled trigger rejected");
            trigger.Enabled = true; trigger.compatible = false;
            Require(!TryFullRunRushTriggerPoint(doorway, player, out point), "incompatible trigger rejected");
            trigger.compatible = true; playerBody.Enabled = false;
            Require(!TryFullRunRushTriggerPoint(doorway, player, out point), "disabled player collider rejected");
            playerBody.Enabled = true; trigger.IsTrigger = false;
            Require(!TryFullRunRushTriggerPoint(doorway, player, out point), "no trigger rejected");
            Require(!EntryPrerequisite("A", false), "host still requires native unlock");
            Require(EntryPrerequisite("A", true) && RotatesEntry("A"), "unlocked host selects native shortcut");
            foreach (string peer in new[] { "B", "C", "D" })
            {
                Require(EntryPrerequisite(peer, false), "fresh client unlock " + peer);
                Require(EntryPrerequisite(peer, true), "unlocked client admitted " + peer);
                Require(!RotatesEntry(peer), "client does not rotate " + peer);
            }
            Require(FullRunRushCaptureDue(100, -1, 1f, -1f, 1, -1, 0), "first capture");
            Require(!FullRunRushCaptureDue(100, 100, 1.5f, 1f, 1, 1, 1), "same time bucket");
            Require(FullRunRushCaptureDue(101, 100, 2f, 1f, 1, 1, 1), "next time bucket");
            Require(FullRunRushCaptureDue(100, 100, 1.5f, 1f, 2, 1, 1), "capture phase change");
            Require(!FullRunRushCaptureDue(101, 100, 1.1f, 1f, 2, 1, 1), "capture throttle");
            Require(!FullRunRushCaptureDue(101, 100, 2f, 1f, 2, 1, 240), "capture cap");
            Require(!FullRunRushCaptureDue(101, 100, float.NaN, 1f, 2, 1, 1)
                && !FullRunRushCaptureDue(101, 100, float.PositiveInfinity, 1f, 2, 1, 1), "invalid capture clock");
            RealPlayProbe p = Complete();
            Require(p.FinishFullRunBossRush() && p.writes == 1, "all thirteen rooms and twelve egresses complete");
            foreach (string defect in new[] { "entry", "settlement", "uncleared", "extra-clear", "foreign-clear", "missing-exit",
                "duplicate-exit", "failed-exit", "pending-exit", "foreign-exit", "combat-count", "wrong-world",
                "missing-world", "two-terminal-rooms", "empty-world" })
            {
                p = Complete();
                switch (defect)
                {
                    case "entry": p.fullRunRushEntry = false; break;
                    case "settlement": p.fullRunRushSettlement = false; break;
                    case "uncleared": p.fullRunRushClears.Remove(p.fullRunRushClears.First()); break;
                    case "extra-clear": p.fullRunRushClears.Add("extra"); break;
                    case "foreign-clear": p.fullRunRushClears.Remove(p.fullRunRushClears.First()); p.fullRunRushClears.Add("extra"); break;
                    case "missing-exit": p.fullRunBossExits.RemoveAt(0); break;
                    case "duplicate-exit": p.fullRunBossExits.Add(p.fullRunBossExits[0]); break;
                    case "failed-exit": p.fullRunBossExits[0].status = "FAIL"; break;
                    case "pending-exit": p.fullRunBossExits[0].status = "PENDING"; break;
                    case "foreign-exit": p.fullRunBossExits[0].source = p.fullRunRushBosses[5][0]; break;
                    case "combat-count": p.combatBossRooms = 5; break;
                    case "wrong-world": p.fullRunRushBosses.Add(0, p.fullRunRushBosses[1]); p.fullRunRushBosses.Remove(1); break;
                    case "missing-world": p.fullRunRushBosses.Remove(1); break;
                    case "two-terminal-rooms": p.fullRunRushBosses[5].Add(p.fullRunRushBosses[5][0]); break;
                    case "empty-world": p.fullRunRushBosses[1].Clear(); break;
                }
                Require(!p.FinishFullRunBossRush(), "reject " + defect);
            }
            NativeWiring(args[0]);
            Console.WriteLine("PASS " + checks + " Boss Rush probe checks; nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
