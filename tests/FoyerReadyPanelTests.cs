using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class GUI { public static bool enabled; }
    public static class GUILayout
    {
        public static readonly List<string> Labels = new List<string>();
        public static readonly List<string> Buttons = new List<string>();
        public static readonly List<bool> ButtonEnabled = new List<bool>();
        public static bool Click;
        public static void Label(string text) { Labels.Add(text); }
        public static int Height(float value) { return 0; }
        public static bool Button(string text, params int[] options)
        {
            Buttons.Add(text);
            ButtonEnabled.Add(GUI.enabled);
            return GUI.enabled && Click;
        }
    }
}

namespace EtgMultiplayer
{
    // Only boundary state and calls are supplied here. DrawReadySlice is appended
    // by the runner from the actual DrawPanel if statement, never copied here.
    public partial class EtgMultiplayerPlugin
    {
        public bool hosting, IsClient, sessionStarted, foyerReady, charactersKnown, lobbyReadyPending;
        public int lobbyReady, lobbyStage, lobbyEpoch, mySlot, SetOwnCalls;
        public bool SetOwnDesired;
        private bool LocalFoyerReady() { return foyerReady; }
        private bool LobbyCharactersKnown() { return charactersKnown; }
        private void SetOwnLobbyReady(bool desired) { SetOwnCalls++; SetOwnDesired = desired; }
    }

    public static class FoyerReadyPanelTests
    {
        private const string Gathered = "已在出发入口集结", Gather = "请到出发入口集结";
        private const string Cancel = "取消本次出发", Pending = "正在确认取消...";
        // Fixed expectations for the old, real baseline branch: missing label,
        // manual button outside a client departure, and ready=true on toggle.
        private const string ManualFailures = "label.count,label.text,button.count,button.text,button.enabled,setOwn.count,setOwn.desired";
        private const string ToggleFailures = "label.count,label.text,button.text,setOwn.desired";
        private const string CancelFailures = "label.count,label.text,button.text";
        private sealed class Case
        {
            public string Name, Label, Button, Enabled, Desired, Legacy;
            public bool Host, Client, Ready, Pending, Known, Foyer, Started, Click, Initial, Final;
            public int Stage, Epoch, Slot, Calls;
            public Case(string name, bool host, bool client, bool ready, int stage,
                string label, string button, string enabled, int calls, string desired, bool final, string legacy,
                bool pending = false, int epoch = 1, int slot = 1, bool known = true,
                bool foyer = true, bool started = false, bool click = true, bool initial = true)
            {
                Name = name; Host = host; Client = client; Ready = ready; Stage = stage;
                Label = label; Button = button; Enabled = enabled; Calls = calls; Desired = desired; Final = final; Legacy = legacy;
                Pending = pending; Epoch = epoch; Slot = slot; Known = known; Foyer = foyer; Started = started; Click = click; Initial = initial;
            }
        }
        private static readonly Case[] Cases = {
            // name, host, client, ownReady, stage; explicit observable expectations
            new Case("host-unready-stage0", true, false, false, 0, Gather, "", "-", 0, "-", true, ManualFailures),
            new Case("host-ready-stage0", true, false, true, 0, Gathered, "", "-", 0, "-", true, ManualFailures),
            new Case("host-unready-stage1", true, false, false, 1, Gather, "", "-", 0, "-", true, ManualFailures),
            new Case("host-ready-stage1", true, false, true, 1, Gathered, "", "-", 0, "-", true, ManualFailures),
            new Case("host-unready-stage2", true, false, false, 2, Gather, "", "-", 0, "-", true, ManualFailures),
            new Case("host-ready-stage2", true, false, true, 2, Gathered, "", "-", 0, "-", true, ManualFailures),
            new Case("client-unready-stage0", false, true, false, 0, Gather, "", "-", 0, "-", true, ManualFailures),
            new Case("client-ready-stage0", false, true, true, 0, Gathered, "", "-", 0, "-", true, ManualFailures),
            new Case("client-unready-stage1", false, true, false, 1, Gather, Cancel, "true", 1, "false", true, ToggleFailures),
            new Case("client-ready-stage1", false, true, true, 1, Gathered, Cancel, "true", 1, "false", true, CancelFailures),
            new Case("client-unready-stage2", false, true, false, 2, Gather, Cancel, "true", 1, "false", true, ToggleFailures),
            new Case("client-ready-stage2", false, true, true, 2, Gathered, Cancel, "true", 1, "false", true, CancelFailures),
            new Case("client-pending", false, true, true, 1, Gathered, Pending, "false", 0, "-", true, CancelFailures, pending: true),
            new Case("client-epoch0", false, true, true, 1, Gathered, Cancel, "false", 0, "-", true, CancelFailures, epoch: 0),
            new Case("client-slot0", false, true, true, 2, Gathered, Cancel, "false", 0, "-", true, CancelFailures, slot: 0),
            new Case("client-unknown-unready", false, true, false, 1, Gather, Cancel, "false", 0, "-", true, CancelFailures, known: false),
            new Case("client-unknown-ready", false, true, true, 1, Gathered, Cancel, "true", 1, "false", true, CancelFailures, known: false),
            new Case("client-no-click", false, true, true, 2, Gathered, Cancel, "true", 0, "-", true, CancelFailures, click: false),
            new Case("client-cancel-restores-gui", false, true, false, 2, Gather, Cancel, "true", 1, "false", true, ToggleFailures, initial: false),
            new Case("host-readonly-preserves-gui", true, false, false, 0, Gather, "", "-", 0, "-", false, ManualFailures + ",gui.enabled", initial: false),
            new Case("client-stage0-preserves-gui", false, true, true, 0, Gathered, "", "-", 0, "-", false, ManualFailures + ",gui.enabled", initial: false),
            new Case("outside-local-foyer", false, true, true, 1, "", "", "-", 0, "-", false, "", foyer: false, initial: false),
            new Case("session-started", true, false, true, 1, "", "", "-", 0, "-", false, "", started: true, initial: false),
            new Case("not-connected-click", false, false, true, 2, "", "", "-", 0, "-", false, "", click: true, initial: false)
        };
        private static int Checks, Failures;
        private static string Bool(bool value) { return value ? "true" : "false"; }
        private static void Check(string name, string actual, string expected)
        {
            Checks++;
            bool passed = actual == expected;
            if (!passed) Failures++;
            Console.WriteLine("CHECK|" + name + "|" + (passed ? "PASS" : "FAIL"));
            if (!passed) Console.WriteLine("FAIL|" + name + "|expected=" + expected + "|actual=" + actual);
        }
        public static int Main()
        {
            foreach (Case c in Cases)
                foreach (string suffix in c.Legacy.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    Console.WriteLine("EXPECT_BASELINE_FAIL|" + c.Name + "." + suffix);
            foreach (Case c in Cases)
            {
                GUILayout.Labels.Clear(); GUILayout.Buttons.Clear(); GUILayout.ButtonEnabled.Clear();
                GUILayout.Click = c.Click; GUI.enabled = c.Initial;
                var plugin = new EtgMultiplayerPlugin {
                    hosting = c.Host, IsClient = c.Client, sessionStarted = c.Started,
                    foyerReady = c.Foyer, charactersKnown = c.Known, lobbyReadyPending = c.Pending,
                    lobbyStage = c.Stage, lobbyEpoch = c.Epoch, mySlot = c.Slot,
                    lobbyReady = c.Ready ? 1 << (c.Client ? c.Slot : 0) : 0
                };
                int before = Failures;
                plugin.DrawReadySlice();
                Check(c.Name + ".label.count", GUILayout.Labels.Count.ToString(), c.Label == "" ? "0" : "1");
                Check(c.Name + ".label.text", string.Join("", GUILayout.Labels.ToArray()), c.Label);
                Check(c.Name + ".button.count", GUILayout.Buttons.Count.ToString(), c.Button == "" ? "0" : "1");
                Check(c.Name + ".button.text", string.Join("", GUILayout.Buttons.ToArray()), c.Button);
                Check(c.Name + ".button.enabled", GUILayout.ButtonEnabled.Count == 0 ? "-" : Bool(GUILayout.ButtonEnabled[0]), c.Enabled);
                Check(c.Name + ".setOwn.count", plugin.SetOwnCalls.ToString(), c.Calls.ToString());
                Check(c.Name + ".setOwn.desired", plugin.SetOwnCalls == 0 ? "-" : Bool(plugin.SetOwnDesired), c.Desired);
                Check(c.Name + ".gui.enabled", Bool(GUI.enabled), Bool(c.Final));
                Console.WriteLine("CASE|" + c.Name + "|8|" + (Failures - before));
            }
            Console.WriteLine("SUMMARY|" + Checks + "|" + Failures);
            return Failures == 0 ? 0 : 1;
        }
    }
}
