using System;
using System.Collections.Generic;

public sealed partial class RealPlayProbe
{
    private struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
    }
    private sealed class HealthHaver { public bool IsDead, PreventAllDamage; }
    private sealed class PlayerController
    {
        public RoomHandler CurrentRoom;
        public HealthHaver healthHaver = new HealthHaver();
        public bool forceFire = true, forceFireDown = true, forceFireUp = true, usingForcedInput = true;
        public Vector2? forceAimPoint = new Vector2 { x = 7, y = 9 };
        public Vector2 forcedInput = new Vector2 { x = 1 };
    }
    private sealed class DraGunRoomPlaceable { }
    private sealed class RoomHandler
    {
        public bool dragun = true;
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : new()
        { return dragun ? new List<T> { new T() } : new List<T>(); }
    }
    private sealed class FullRunStage { public int world = 5; public string departure = "bossrush-victory"; }
    private sealed class GameManager
    {
        public static GameManager Instance;
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer;
    }
    private bool FullRunMode = true, fullRunNativeVictory, combatHolding = true;
    private string FullRunRouteName = "BossRush", role = "B";
    private string[] roles = { "A", "B", "C", "D" };
    private FullRunStage fullRunStage = new FullRunStage();
    private PlayerController combatPlayer = new PlayerController { CurrentRoom = new RoomHandler() };
    private int enemies, combatTicks;
    private readonly Dictionary<string, object> fields = new Dictionary<string, object>
    {
        { "sessionStarted", true }, { "hostFloorCounter", 5 }, { "myFloor", 5 },
        { "settlementFinalized", true }, { "settlementReason", (byte)2 },
        { "settlementPending", false }, { "settlementVisible", true }, { "localDowned", false }
    };
    private T Field<T>(string name) { return (T)fields[name]; }
    private List<int> CombatEnemies(RoomHandler room)
    { return enemies == 0 ? new List<int>() : new List<int> { 1 }; }
    private string CombatProtectionContext(PlayerController player) { return "test context"; }
    private static int checks, failures;
    private static void Require(bool value, string label)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + label); }
    }
    private static RealPlayProbe Fixture(string peer)
    {
        RealPlayProbe p = new RealPlayProbe { role = peer };
        GameManager.Instance = new GameManager { PrimaryPlayer = p.combatPlayer };
        return p;
    }
    private bool InputUnchanged()
    {
        return combatHolding && combatPlayer.forceFire && combatPlayer.forceFireDown && combatPlayer.forceFireUp
            && combatPlayer.forceAimPoint.HasValue && combatPlayer.usingForcedInput && combatPlayer.forcedInput.x == 1;
    }
    private bool InputReleased()
    {
        return !combatHolding && !combatPlayer.forceFire && !combatPlayer.forceFireDown && !combatPlayer.forceFireUp
            && !combatPlayer.forceAimPoint.HasValue && !combatPlayer.usingForcedInput
            && combatPlayer.forcedInput.x == 0 && combatPlayer.forcedInput.y == 0;
    }
    private static void Receipts()
    {
        foreach (string peer in new[] { "B", "C", "D" })
        {
            RealPlayProbe p = Fixture(peer);
            RoomHandler room = p.combatPlayer.CurrentRoom;
            p.combatPlayer.healthHaver.PreventAllDamage = true;
            Require(p.FullRunRushVictoryOwnsInput(room) && p.FullRunRushTerminal(room), "client receipt without local callback " + peer);
            bool failed = false;
            try { p.DriveFight(room); } catch (InvalidOperationException) { failed = true; }
            Require(!failed && p.combatTicks == 0 && p.InputReleased(), "client receipt releases input " + peer);
            Require(p.combatPlayer.healthHaver.PreventAllDamage && !p.fullRunNativeVictory,
                "client receipt preserves native protection and callback provenance " + peer);
            p.fields["settlementVisible"] = false;
            Require(p.FullRunRushVictoryOwnsInput(room) && !p.FullRunRushTerminal(room), "hidden result still owns input " + peer);
        }
        RealPlayProbe host = Fixture("A");
        RoomHandler boss = host.combatPlayer.CurrentRoom;
        Require(!host.FullRunRushVictoryOwnsInput(boss) && !host.FullRunRushTerminal(boss), "host receipt requires native callback");
        host.fullRunNativeVictory = true;
        Require(host.FullRunRushVictoryOwnsInput(boss) && host.FullRunRushTerminal(boss), "host native callback and final receipt");
        host.fields["settlementFinalized"] = false; host.fields["settlementPending"] = true;
        Require(host.FullRunRushVictoryOwnsInput(boss) && !host.FullRunRushTerminal(boss), "host pending native result owns input not completion");
        host.fields["settlementPending"] = false;
        Require(!host.FullRunRushVictoryOwnsInput(boss), "host native callback alone is not settlement");
        host.fields["settlementFinalized"] = true; host.fields["settlementReason"] = (byte)1; host.fields["settlementPending"] = true;
        Require(!host.FullRunRushVictoryOwnsInput(boss), "host contradictory defeat does not own victory input");
    }
    private static void Rejections()
    {
        foreach (string scenario in new[] { "not-fullrun", "mainline", "abbey", "no-stage", "wrong-stage-world",
            "wrong-departure", "no-manager", "loading", "no-session", "old-client-floor", "old-host-floor",
            "no-room", "no-player", "replaced-player", "foreign-room", "not-dragun", "live-enemy", "no-final",
            "client-pending", "defeat", "unknown-reason", "foreign-role", "unlisted-client",
            "no-health", "dead-at-victory", "downed-at-victory" })
        {
            RealPlayProbe p = Fixture("B");
            RoomHandler room = p.combatPlayer.CurrentRoom;
            switch (scenario)
            {
                case "not-fullrun": p.FullRunMode = false; break;
                case "mainline": p.FullRunRouteName = "Mainline"; break;
                case "abbey": p.FullRunRouteName = "Abbey"; break;
                case "no-stage": p.fullRunStage = null; break;
                case "wrong-stage-world": p.fullRunStage.world = 4; break;
                case "wrong-departure": p.fullRunStage.departure = "elevator"; break;
                case "no-manager": GameManager.Instance = null; break;
                case "loading": GameManager.Instance.IsLoadingLevel = true; break;
                case "no-session": p.fields["sessionStarted"] = false; break;
                case "old-client-floor": p.fields["myFloor"] = 4; break;
                case "old-host-floor": p.role = "A"; p.fullRunNativeVictory = true; p.fields["hostFloorCounter"] = 4; break;
                case "no-room": room = null; break;
                case "no-player": p.combatPlayer = null; break;
                case "replaced-player": GameManager.Instance.PrimaryPlayer = new PlayerController(); break;
                case "foreign-room": room = new RoomHandler(); break;
                case "not-dragun": room.dragun = false; break;
                case "live-enemy": p.enemies = 1; break;
                case "no-final": p.fields["settlementFinalized"] = false; break;
                case "client-pending": p.fields["settlementFinalized"] = false; p.fields["settlementPending"] = true; p.fullRunNativeVictory = true; break;
                case "defeat": p.fields["settlementReason"] = (byte)1; break;
                case "unknown-reason": p.fields["settlementReason"] = (byte)0; break;
                case "foreign-role": p.role = "X"; break;
                case "unlisted-client": p.role = "D"; p.roles = new[] { "A", "B" }; break;
                case "no-health": p.combatPlayer.healthHaver = null; break;
                case "dead-at-victory": p.combatPlayer.healthHaver.IsDead = true; break;
                case "downed-at-victory": p.fields["localDowned"] = true; break;
            }
            bool rejected = false;
            try { rejected = !p.FullRunRushVictoryOwnsInput(room) && !p.FullRunRushTerminal(room); }
            catch { }
            Require(rejected, "reject " + scenario);
        }
    }
    private static void CombatBoundary()
    {
        foreach (string peer in new[] { "A", "B", "C", "D" })
            foreach (bool nativeDead in new[] { false, true })
            {
                RealPlayProbe p = Fixture(peer);
                p.fullRunNativeVictory = peer == "A";
                p.fields["localDowned"] = !nativeDead;
                p.combatPlayer.healthHaver.IsDead = nativeDead;
                p.combatPlayer.healthHaver.PreventAllDamage = true;
                string error = "";
                try { p.DriveFight(p.combatPlayer.CurrentRoom); }
                catch (InvalidOperationException e) { error = e.Message; }
                Require(error == "Combat bot downed; survival not passed" && p.combatTicks == 0 && p.InputUnchanged(),
                    "final victory preserves survival " + peer + " " + nativeDead);
            }
        foreach (string scenario in new[] { "live-enemy", "pending", "defeat", "mainline", "host-no-callback", "ordinary" })
        {
            RealPlayProbe p = Fixture("B");
            RoomHandler room = p.combatPlayer.CurrentRoom;
            switch (scenario)
            {
                case "live-enemy": p.enemies = 1; break;
                case "pending": p.fields["settlementFinalized"] = false; p.fields["settlementPending"] = true; break;
                case "defeat": p.fields["settlementReason"] = (byte)1; break;
                case "mainline": p.FullRunRouteName = "Mainline"; break;
                case "host-no-callback": p.role = "A"; break;
                case "ordinary": p.fields["settlementFinalized"] = false; break;
            }
            p.combatPlayer.healthHaver.PreventAllDamage = true;
            string error = "";
            try { p.DriveFight(room); } catch (InvalidOperationException e) { error = e.Message; }
            Require(error.StartsWith("Combat requires native damage enabled; ") && p.InputUnchanged(),
                "damage guard preserved " + scenario);
            p.combatPlayer.healthHaver.PreventAllDamage = false;
            p.DriveFight(room);
            Require(p.combatTicks == 1 && p.InputUnchanged(), "ordinary fight continues " + scenario);
            p.fields["localDowned"] = true;
            error = "";
            try { p.DriveFight(room); } catch (InvalidOperationException e) { error = e.Message; }
            Require(error == "Combat bot downed; survival not passed", "survival guard preserved " + scenario);
        }
    }
    public static int Main()
    {
        try { Receipts(); Rejections(); CombatBoundary(); }
        catch (Exception e) { failures++; Console.WriteLine("UNEXPECTED " + e); }
        Console.WriteLine("BOSSRUSH_VICTORY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
