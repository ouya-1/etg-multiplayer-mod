using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.local.etg.reportedissuesprobe", "Reported Issues Probe", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed class ReportedIssuesProbe : BaseUnityPlugin
{
    private string output;
    private StreamWriter trace;
    private EtgMultiplayerPlugin mod;
    private int checks;
    // #241: the first verdict wins; the run tail's Finish(PASS) must not overwrite Finish(FAIL)
    // written by a frame-wait timeout (done.txt is the probe receipt).
    private bool finished;
    private void Awake()
    {
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Not an isolated probe runtime.");
        // 存档隔离：preloader patcher 在本机不可用，统一在此覆盖 SavePath（见 ProbeIsolationEvidence）。
        ProbeIsolationEvidence.EnsureIsolatedSavePath(output);
        ProbeIsolationEvidence.Record(output);
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        TestDesktopGuard.Install();
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        trace = new StreamWriter(Path.Combine(output, "generation.tsv"));
        trace.AutoFlush = true;
    }
    private object Call(string name, params object[] values)
    { return AccessTools.Method(typeof(EtgMultiplayerPlugin), name).Invoke(mod, values); }
    private T Field<T>(string name)
    {
        Type type = typeof(EtgMultiplayerPlugin);
        FieldInfo field = AccessTools.Field(type, name);
        if (field != null) return (T)field.GetValue(mod);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
        return (T)property.GetValue(mod, null);
    }
    // Test-only seam: locate the single instance by type, independent of the plugin's field name.
    private static FieldInfo SessionCoreField(Type type)
    {
        Type core = type.Assembly.GetType("EtgMultiplayer.SessionAuthorityCore", true);
        FieldInfo[] owners = Array.FindAll(type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public),
            delegate(FieldInfo candidate) { return candidate.FieldType == core; });
        if (owners.Length != 1) throw new InvalidOperationException("Expected one SessionAuthorityCore, found " + owners.Length);
        return owners[0];
    }
    private void Set(string name, object value)
    {
        Type type = typeof(EtgMultiplayerPlugin);
        object target = mod;
        FieldInfo field = AccessTools.Field(type, name);
        if (field == null)
        {
            PropertyInfo alias = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (alias == null || !alias.CanRead) throw new MissingMemberException(type.FullName, name);
            FieldInfo owner = SessionCoreField(type);
            target = owner.GetValue(target);
            if (target == null) throw new InvalidOperationException("SessionAuthorityCore is not initialized");
            field = owner.FieldType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null || field.FieldType != alias.PropertyType) throw new MissingFieldException(owner.FieldType.FullName, name);
        }
        field.SetValue(target, value);
    }
    private void Check(bool result, string message)
    {
        trace.WriteLine("CHECK " + result + " " + message);
        checks++;
        if (!result) throw new InvalidOperationException(message);
    }
    private void View(string name)
    {
        Type type = typeof(EtgMultiplayerPlugin).GetNestedType("NetworkMenuView", BindingFlags.NonPublic);
        Call("SetNetworkMenuView", Enum.Parse(type, name));
    }
    private void Edit(NetworkAddressTextbox box, KeyCode key, bool control)
    {
        AccessTools.Method(typeof(NetworkAddressTextbox), "ApplyEditKey").Invoke(box, new object[] { key, control });
    }
    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + 90f;
        while (!GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
            || UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>() == null)
        {
            if (Time.realtimeSinceStartup > deadline) { Finish("FAIL startup timeout"); yield break; }
            yield return null;
        }
        mod = EtgMultiplayerPlugin.Instance;
        yield return null;
        IEnumerator tests = Run();
        while (true)
        {
            bool more;
            try { more = tests.MoveNext(); }
            catch (Exception e) { Finish("FAIL " + e); yield break; }
            if (!more) break;
            object next = tests.Current;
            if (next is WaitForEndOfFrame)
            {
                // #241: this probe has its own pump; intercept so an unpresented frame fails the
                // run with a named receipt instead of hanging (the Finish guard keeps the first verdict).
                next = FourPlayerFrameWaitBound.PresentedFrame(this, "reported-issue", 2f, null,
                    delegate(string message) { Finish("FAIL " + message); });
                if (finished) yield break;
            }
            yield return next;
        }
        Finish("PASS " + checks + " reported-issue runtime checks");
    }
    private IEnumerator Run()
    {
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        Call("OpenNativeNetworkMenu", menu);
        View("SteamBrowser");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-live-input") >= 0)
        {
            string[] fields = { "browserSearch", "networkSteamRoomNameInput", "networkAddressInput" };
            string[] views = { "SteamBrowser", "SteamCreate", "Join" };
            for (int i = 0; i < fields.Length; i++)
            {
                View(views[i]);
                NetworkAddressTextbox live = Field<NetworkAddressTextbox>(fields[i]);
                live.Text = "abc";
                live.Focus();
                live.CursorIndex = 3;
                live.ClearSelection();
                File.WriteAllText(Path.Combine(output, "live-input-stage.txt"), fields[i]);
                float deadline = Time.realtimeSinceStartup + 120f;
                while (live.Text == "abc" && Time.realtimeSinceStartup < deadline) yield return null;
                Check(live.Text == "ab", fields[i] + " real keyboard backspace changes abc to ab");
                yield return new WaitForSeconds(1f);
            }
            Field<NetworkAddressTextbox>("networkSteamRoomNameInput").Text = "";
            View("SteamBrowser");
            string[] clickViews = { "SteamCreate", "SteamBrowser", "SteamCreate" };
            for (int i = 0; i < clickViews.Length; i++)
            {
                File.WriteAllText(Path.Combine(output, "live-input-stage.txt"), "click-" + i + "-" + clickViews[i]);
                float deadline = Time.realtimeSinceStartup + 120f;
                while (Field<object>("networkMenuView").ToString() != clickViews[i]
                    && Time.realtimeSinceStartup < deadline) yield return null;
                Check(Field<object>("networkMenuView").ToString() == clickViews[i],
                    "system mouse navigation " + i + " reached " + clickViews[i]);
                yield return null;
                bool enabled = Field<dfButton>("networkSteamCreateButton").IsEnabled;
                Check(enabled == (clickViews[i] == "SteamBrowser"),
                    "Create enabled only for browser with incomplete creation form, step " + i);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "create-click-" + i + ".png"));
                yield return new WaitForSeconds(1f);
            }
        }
        foreach (string field in new[] { "browserSearch", "networkSteamRoomNameInput", "networkAddressInput" })
        {
            NetworkAddressTextbox box = Field<NetworkAddressTextbox>(field);
            Check(box != null, field + " uses the shared editable textbox");
            box.Text = "abc";
            box.CursorIndex = 3;
            box.ClearSelection();
            yield return null;
            Edit(box, KeyCode.Backspace, false);
            Check(box.Text == "ab", field + " backspace deletes one character");
            Edit(box, KeyCode.Backspace, false);
            Check(box.Text == "ab", field + " duplicate key route does not delete twice");
            yield return null;
            box.SelectAll();
            Edit(box, KeyCode.Backspace, true);
            Check(box.Text == "", field + " selected text is removed with Ctrl+Backspace");
            yield return null;
            Edit(box, KeyCode.Backspace, false);
            Check(box.Text == "", field + " empty backspace is harmless");
            box.Text = "abcd";
            box.CursorIndex = 1;
            box.ClearSelection();
            Edit(box, KeyCode.Delete, false);
            Check(box.Text == "acd", field + " forward delete uses the cursor");
            yield return null;
            box.ReadOnly = true;
            Edit(box, KeyCode.Backspace, false);
            Check(box.Text == "acd", field + " read-only text is not changed");
            box.ReadOnly = false;
        }
        View("SteamCreate");
        Field<NetworkAddressTextbox>("networkSteamRoomNameInput").Text = "";
        Call("TickSteamCreatePage");
        Check(!Field<dfButton>("networkSteamCreateButton").IsEnabled, "empty creation form disables submit");
        View("SteamBrowser");
        Check(Field<dfButton>("networkSteamCreateButton").IsEnabled, "returning to browser restores Create");
        Field<NetworkAddressTextbox>("browserSearch").Text = "no matches";
        Call("UpdateBrowser");
        Check(Field<dfButton>("networkSteamCreateButton").IsEnabled, "empty search results do not disable Create");
        View("SteamCreate");
        Set("steamRoomVisibility", SteamRoomVisibility.Unselected);
        Call("TickSteamCreatePage");
        View("SteamBrowser");
        Check(Field<dfButton>("networkSteamCreateButton").IsEnabled, "unselected visibility cannot leak disabled state");

        Set("hostFloorCounter", 1);
        Set("hostFloorLoading", false);
        Set("localLayoutFloor", 1);
        Set("localLayoutEpoch", 1u);
        Set("localLayoutHash", 123u);
        Type floorType = AccessTools.Field(typeof(EtgMultiplayerPlugin), "currentFloorDescriptor").FieldType;
        object floor = Activator.CreateInstance(floorType);
        AccessTools.Field(floorType, "generation").SetValue(floor, 1);
        AccessTools.Field(floorType, "epoch").SetValue(floor, 1u);
        Set("currentFloorDescriptor", floor);
        Type peerType = typeof(EtgMultiplayerPlugin).GetNestedType("Peer", BindingFlags.NonPublic);
        object peer = Activator.CreateInstance(peerType);
        AccessTools.Field(peerType, "layoutFloor").SetValue(peer, 1);
        AccessTools.Field(peerType, "layoutHash").SetValue(peer, 0u);
        Check(!(bool)Call("PeerLayoutAllowsBegin", peer), "missing layout hash does not satisfy gameplay barrier");
        AccessTools.Field(peerType, "layoutHash").SetValue(peer, 123u);
        Check((bool)Call("PeerLayoutAllowsBegin", peer), "equal layout hash satisfies gameplay barrier");
        AccessTools.Field(peerType, "layoutHash").SetValue(peer, 456u);
        Check(!(bool)Call("PeerLayoutAllowsBegin", peer), "different layout hash blocks gameplay");
        Set("currentFloorDescriptor", null);
        yield return null;
    }
    private void Finish(string result)
    {
        if (finished) return;
        finished = true;
        trace.WriteLine(result);
        trace.Dispose();
        File.WriteAllText(Path.Combine(output, "done.txt"), result);
        Application.Quit();
    }
}
