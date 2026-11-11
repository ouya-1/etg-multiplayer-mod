using System;
using System.Runtime.CompilerServices;
using HarmonyLib;

public sealed class ConversationBarController
{
    public int Hovers, Clicks;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleOptionHover(object control) { Hovers++; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleOptionClick(object control) { Clicks++; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Hover() { HandleOptionHover(null); }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Click() { HandleOptionClick(null); }
}

public sealed class BraveInput
{
    public int Advances, ParameterlessAdvances;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool WasAdvanceDialoguePressed(out bool suppressThisClick)
    {
        Advances++;
        suppressThisClick = true;
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool WasAdvanceDialoguePressed()
    {
        ParameterlessAdvances++;
        return true;
    }
}

public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool personalPauseActive;
}

public static class PersonalPauseInputHookTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL: " + name);
    }

    public static int Main(string[] args)
    {
        string omitted = args.Length == 0 ? "" : args[0];
        Harmony harmony = new Harmony("etgm419.personal-pause-input-hooks");
        foreach (string target in new[] { "HandleOptionHover", "HandleOptionClick" })
            if (target != omitted)
                harmony.Patch(AccessTools.Method(typeof(ConversationBarController), target),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseConversationInputPrefix"));
        if (omitted != "advance")
            harmony.Patch(AccessTools.Method(typeof(BraveInput), "WasAdvanceDialoguePressed",
                new[] { typeof(bool).MakeByRefType() }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalPauseDialogueAdvancePrefix"));

        ConversationBarController bar = new ConversationBarController();
        BraveInput input = new BraveInput();
        bool suppress;
        bar.Hover();
        bar.Click();
        Check(bar.Hovers == 1 && bar.Clicks == 1, "absent plugin keeps mouse input");
        Check(input.WasAdvanceDialoguePressed(out suppress) && suppress && input.Advances == 1,
            "absent plugin keeps advance and out value");

        EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin { personalPauseActive = true };
        for (int frame = 0; frame < 3; frame++)
        {
            bar.Hover();
            bar.Click();
            Check(bar.Hovers == 1, "personal menu blocks private hover frame " + frame);
            Check(bar.Clicks == 1, "personal menu blocks private click frame " + frame);
            suppress = true;
            Check(!input.WasAdvanceDialoguePressed(out suppress) && !suppress && input.Advances == 1,
                "personal menu blocks advance and writes false out frame " + frame);
        }
        Check(input.WasAdvanceDialoguePressed() && input.ParameterlessAdvances == 1,
            "parameterless story overload is untouched");

        EtgMultiplayerPlugin.Instance.personalPauseActive = false;
        bar.Hover();
        bar.Click();
        Check(bar.Hovers == 2 && bar.Clicks == 2, "closing menu restores mouse input");
        Check(input.WasAdvanceDialoguePressed(out suppress) && suppress && input.Advances == 2,
            "closing menu restores advance and out value");
        Console.WriteLine("PERSONAL-PAUSE INPUT HOOKS checks=" + checks + " failures=" + failures
            + " fake targets, real Harmony");
        return failures == 0 ? 0 : 1;
    }
}
