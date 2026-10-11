using System;
using System.Collections.Generic;

public class BindingSource { }
public sealed class ResponseBinding : BindingSource { public float value; public Action sampled; }
public sealed class PlayerAction
{
    public string Name = "move";
    public bool RejectResponse;
    public int Clears;
    public readonly List<BindingSource> UnfilteredBindings = new List<BindingSource>();
    public void ClearBindings() { Clears++; UnfilteredBindings.Clear(); }
    public bool AddBinding(BindingSource binding)
    {
        if (RejectResponse && binding is ResponseBinding) return false;
        UnfilteredBindings.Add(binding); return true;
    }
}
public sealed class GungeonActions
{
    public readonly List<PlayerAction> Actions = new List<PlayerAction>();
}
public sealed class PlayerController { public int PlayerIDX; }
public sealed class BraveInput
{
    public GungeonActions ActiveActions;
    public static BraveInput current = new BraveInput();
    public static int lastPlayer;
    public static BraveInput GetInstanceForPlayer(int id) { lastPlayer = id; return current; }
}
public sealed partial class RealPlayProbe
{
    private GungeonActions fullRunActions;
    private int fullRunBindingGeneration;
    private bool combatResponseActive;
    private readonly Dictionary<PlayerAction, List<BindingSource>> fullRunOriginal =
        new Dictionary<PlayerAction, List<BindingSource>>();
    private readonly Dictionary<PlayerAction, ResponseBinding> fullRunBindings =
        new Dictionary<PlayerAction, ResponseBinding>();
    private void Log(string message) { }
    private void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static int checks, failures;
    private static void Test(bool condition, string message)
    { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + message); } }
    private static bool Throws(Action action)
    { try { action(); return false; } catch (InvalidOperationException) { return true; } }
    private static GungeonActions Actions(params BindingSource[] defaults)
    {
        GungeonActions result = new GungeonActions();
        foreach (BindingSource binding in defaults)
        {
            PlayerAction action = new PlayerAction(); action.AddBinding(binding);
            result.Actions.Add(action);
        }
        return result;
    }
    public static int Main()
    {
        RealPlayProbe probe = new RealPlayProbe();
        PlayerController player = new PlayerController { PlayerIDX = 2 };
        BindingSource originalA = new BindingSource(), originalB = new BindingSource();
        GungeonActions first = Actions(originalA, originalB);
        BraveInput.current.ActiveActions = first;
        Test(!probe.FullRunBindingsCurrent(player), "unbound rejected");
        probe.EnsureFullRunBindings(player, "floor-1");
        Test(BraveInput.lastPlayer == 2 && probe.fullRunBindingGeneration == 1, "player and generation");
        Test(probe.FullRunBindingsCurrent(player), "current bindings installed");
        Test(first.Actions[0].UnfilteredBindings.Count == 1
            && first.Actions[0].UnfilteredBindings[0] is ResponseBinding, "native binding replaced once");
        ResponseBinding old = probe.fullRunBindings[first.Actions[0]];
        old.value = 1f; old.sampled = delegate { };
        probe.EnsureFullRunBindings(player, "response-1");
        Test(object.ReferenceEquals(probe.fullRunBindings[first.Actions[0]], old)
            && old.value == 1f && first.Actions[0].Clears == 1
            && probe.fullRunBindingGeneration == 1, "same input is untouched");

        BindingSource nextOriginal = new BindingSource();
        GungeonActions second = Actions(nextOriginal);
        BraveInput.current.ActiveActions = second;
        Test(!probe.FullRunBindingsCurrent(player), "replaced action set rejected");
        Test(Throws(delegate { probe.AssertFullRunBindings(player); }), "stale measured input rejected");
        probe.combatResponseActive = true;
        Test(Throws(delegate { probe.EnsureFullRunBindings(player, "during-sample"); }),
            "no mid-sample rebind");
        probe.combatResponseActive = false;
        probe.EnsureFullRunBindings(player, "floor-2");
        Test(probe.fullRunActions == second && probe.fullRunBindingGeneration == 2
            && probe.FullRunBindingsCurrent(player), "floor replacement rebound");
        Test(first.Actions[0].UnfilteredBindings.Count == 1
            && first.Actions[0].UnfilteredBindings[0] == originalA
            && first.Actions[1].UnfilteredBindings[0] == originalB, "old originals restored");
        Test(old.value == 0f && old.sampled == null, "stale input released");
        Test(probe.fullRunBindings.Count == 1 && probe.fullRunOriginal.Count == 1
            && probe.fullRunBindings[second.Actions[0]].value == 0f, "new generation has no old samples");
        probe.AssertFullRunBindings(player);

        ResponseBinding binding2 = probe.fullRunBindings[second.Actions[0]];
        second.Actions[0].ClearBindings();
        Test(!probe.FullRunBindingsCurrent(player), "removed binding rejected");
        Test(Throws(delegate { probe.EnsureFullRunBindings(player, "lost-registration"); }),
            "same set registration loss is not silently repaired");
        second.Actions[0].AddBinding(binding2);
        probe.RestoreFullRunBindings();
        Test(second.Actions[0].UnfilteredBindings.Count == 1
            && second.Actions[0].UnfilteredBindings[0] == nextOriginal, "current originals restored");
        Test(probe.fullRunActions == null && probe.fullRunBindings.Count == 0
            && probe.fullRunOriginal.Count == 0, "final cleanup state");
        probe.RestoreFullRunBindings();
        Test(second.Actions[0].UnfilteredBindings.Contains(nextOriginal), "idempotent cleanup");

        GungeonActions rejecting = Actions(originalA, originalB);
        rejecting.Actions[1].RejectResponse = true;
        BraveInput.current.ActiveActions = rejecting;
        Test(Throws(delegate { probe.EnsureFullRunBindings(player, "rejected"); }), "binding failure rejected");
        Test(rejecting.Actions[0].UnfilteredBindings.Contains(originalA)
            && rejecting.Actions[1].UnfilteredBindings.Contains(originalB)
            && probe.fullRunBindings.Count == 0 && probe.fullRunActions == null, "partial attach restores originals");
        BraveInput.current.ActiveActions = null;
        Test(Throws(delegate { probe.EnsureFullRunBindings(player, "uninitialized"); }), "missing native input rejected");
        Test(!probe.FullRunBindingsCurrent(null), "missing player rejected");
        Console.WriteLine("FULLRUN-BINDINGS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
