// #19 原生读数夹具（I19-C2）：在真实游戏进程里观察/触发产品已有的 #19 入口，不改产品行为。
// 由 tests/test_issue19_native.ps1 编译成 BepInEx 插件并启动：
//   -etgm-issue19-out DIR   输出目录（native-fixture-result.json / 截图 / 本文件日志）
//
// 固定用例（task-2 metis 计划 §五）：
//   I19-R1-TITLE          标题主菜单（MainMenuFoyerController）里的上传行存在可见、键鼠/手柄选中+触发
//   I19-R1-FOYER          Breach 原生暂停菜单里的上传行同上
//   I19-R1-RUN            第 1 层原生暂停菜单里的上传行同上
//   I19-ID-PREFIX-NATIVE  运行时 DiagnosticIdPrefix()==角色字母+WireProtocol.Revision、无会话 tag=00000000
// I19-NATIVE-ENV 的环境/还原半边由 tests/test_issue19_native.ps1 在进程退出后合并，不在这里判定。
//
// 边界（写进结果，不代表通过）：
//   * 不注入实体键鼠/实体手柄硬件：键盘走 dfControl.OnKeyDown（dfInputManager.processKeyEvent 调用的同一处理器），
//     手柄走 OneAxisInputControl 提交 + InControlInputAdapter.HandleControlAsDpad（ProcessRawDeviceInput 使用的同一处理器）。
//   * 只覆盖单机 S 前缀；H/C 角色前缀、真实会话 tag 轮换、真实上传/取回/撤回（无凭据）不在本夹具内。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using InControl;
using UnityEngine;

[BepInPlugin("com.local.etg.multiplayer.issue19native", "EtG #19 Native Scenario", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed class Issue19NativeScenario : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed class CaseRecord
    {
        public string Id;
        public bool Pass;
        public string Detail;
    }

    private static Issue19NativeScenario active;
    private readonly List<CaseRecord> cases = new List<CaseRecord>();
    private readonly List<string> screenshots = new List<string>();
    private readonly List<string> boundaries = new List<string>();
    private StreamWriter report;
    private string outDirectory;
    private string runId;
    private string startedUtc;
    private string fatalError = "";
    private EtgMultiplayerPlugin mod;
    private string currentCase = "";

    private OneAxisInputControl pressControl;
    private bool pressArmed;
    private int pressCount;
    private int pressFrame;

    private static readonly MethodInfo KeyDownMethod =
        typeof(dfControl).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly ConstructorInfo KeyArgsCtor = typeof(dfKeyEventArgs).GetConstructor(
        BindingFlags.Instance | BindingFlags.NonPublic, null,
        new Type[] { typeof(dfControl), typeof(KeyCode), typeof(bool), typeof(bool), typeof(bool) }, null);
    private static readonly MethodInfo HandleAsDpadMethod = typeof(InControlInputAdapter).GetMethod(
        "HandleControlAsDpad", StaticAny);
    private static readonly FieldInfo EnabledField = typeof(OneAxisInputControl).GetField("Enabled",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private void Awake()
    {
        active = this;
        try { InControl.InputManager.OnUpdate += CommitPress; } catch (Exception) { }
    }

    private void OnDestroy()
    {
        try { InControl.InputManager.OnUpdate -= CommitPress; } catch (Exception) { }
        if (active == this) active = null;
        try { if (report != null) { report.Flush(); report.Dispose(); report = null; } } catch (Exception) { }
    }

    private static void CommitPress(ulong tick, float deltaTime)
    {
        Issue19NativeScenario scenario = active;
        if (scenario == null || !scenario.pressArmed || Time.frameCount < scenario.pressFrame) return;
        scenario.pressControl.CommitWithState(true, tick, deltaTime);
        scenario.pressArmed = false;
        scenario.pressCount++;
    }

    private IEnumerator Start()
    {
        if (Argument("-etgm-issue19-out") == null) yield break;
        outDirectory = Argument("-etgm-issue19-out");
        try { Directory.CreateDirectory(outDirectory); } catch (Exception) { }
        report = new StreamWriter(Path.Combine(outDirectory, "native-fixture-log.txt"), false,
            new UTF8Encoding(false));
        report.AutoFlush = true;
        startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        runId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        Note("START runId=" + runId + " out=" + outDirectory);
        boundaries.Add("physical keyboard/mouse and physical gamepad hardware are not injected; "
            + "keyboard path uses dfControl.OnKeyDown (the same handler dfInputManager.processKeyEvent calls); "
            + "gamepad path commits an InControl OneAxisInputControl and calls "
            + "InControlInputAdapter.HandleControlAsDpad (the same handler ProcessRawDeviceInput uses).");
        boundaries.Add("only the solo S role prefix is covered natively; H/C prefixes and real session tag rotation are not.");
        boundaries.Add("no real upload/fetch/recall is attempted: the runner writes [Diagnostic] AppSecret empty, "
            + "so clicks must stop at the readable 'upload credentials not configured' failure state.");

        IEnumerator driver = RunAll();
        while (true)
        {
            bool moved = false;
            object current = null;
            try
            {
                moved = driver.MoveNext();
                if (moved) current = driver.Current;
            }
            catch (Exception e)
            {
                fatalError = "native fixture threw: " + Flatten(e);
                Note("FATAL " + fatalError);
                break;
            }
            if (!moved) break;
            yield return current;
        }

        EnsureExpectedCases();
        WriteResult();
        yield return null;
        yield return null;
        try { report.Flush(); report.Dispose(); report = null; } catch (Exception) { }
        Application.Quit();
    }

    private IEnumerator RunAll()
    {
        yield return WaitForEnvironment(90f);
        if (mod == null)
        {
            fatalError = "product plugin instance never appeared";
            Note("FATAL " + fatalError);
            yield break;
        }
        yield return Guard("I19-R1-TITLE", RunTitleCase());
        yield return Guard("I19-ID-PREFIX-NATIVE", RunIdPrefixCase());
        yield return Guard("I19-R1-FOYER", RunFoyerCase());
        yield return Guard("I19-R1-RUN", RunRunCase());
    }

    // 逐用例兜异常：缺记录时补一条 FAIL，不把 fixture 异常写成 PASS。
    private IEnumerator Guard(string caseId, IEnumerator body)
    {
        while (true)
        {
            bool moved;
            try { moved = body.MoveNext(); }
            catch (Exception e)
            {
                Note("FATAL " + caseId + ": " + Flatten(e));
                bool recorded = false;
                foreach (CaseRecord record in cases) if (record.Id == caseId) { recorded = true; break; }
                if (!recorded) Case(caseId, false, "exception: " + Flatten(e));
                yield break;
            }
            if (!moved) yield break;
            yield return body.Current;
        }
    }

    // ------------------------------------------------------------------ 用例
    private IEnumerator RunTitleCase()
    {
        currentCase = "I19-R1-TITLE";
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (menu == null) { Case(currentCase, false, "title MainMenuFoyerController missing"); yield break; }

        dfButton row = null;
        yield return WaitFor("title row installed", delegate
        {
            row = FindNamedButton("EtgmDiagnosticUploadTitleRow");
            return row != null;
        }, 25f);
        row = FindNamedButton("EtgmDiagnosticUploadTitleRow");
        if (row == null)
        {
            Case(currentCase, false, "EtgmDiagnosticUploadTitleRow not installed within 25s");
            yield break;
        }

        StringBuilder notes = new StringBuilder();
        bool ok = RowBasics(row, "title", notes);
        UIKeyControls rowKeys = row.GetComponent<UIKeyControls>();
        UIKeyControls quitKeys = menu.QuitGameButton != null ? menu.QuitGameButton.GetComponent<UIKeyControls>() : null;
        ok = Require(ok, rowKeys != null, "uiKeyControls", notes);
        ok = Require(ok, quitKeys != null, "quitGameKeyControls", notes);
        if (rowKeys != null && quitKeys != null)
        {
            ok = Require(ok, rowKeys.up == menu.QuitGameButton, "chain.up=QuitGameButton", notes);
            ok = Require(ok, rowKeys.down != null && rowKeys.down != row, "chain.down=firstNativeRow", notes);
            ok = Require(ok, quitKeys.down == row, "chain.QuitGameButton.down=row", notes);
            UIKeyControls downKeys = rowKeys.down != null ? rowKeys.down.GetComponent<UIKeyControls>() : null;
            ok = Require(ok, downKeys != null && downKeys.up == row, "chain.firstNativeRow.up=row", notes);
        }

        dfButton top = TopNativeRow(menu);
        ok = Require(ok, top != null, "topNativeRow", notes);
        if (top != null)
        {
            float dy = row.RelativePosition.y - (top.RelativePosition.y - 51f);
            ok = Require(ok, Mathf.Abs(dy) <= 1.5f,
                "positionAboveTop dy=" + F(dy) + " rowY=" + F(row.RelativePosition.y) + " topY=" + F(top.RelativePosition.y), notes);
            ok = Require(ok, Mathf.Abs(row.RelativePosition.x - menu.QuitGameButton.RelativePosition.x) <= 1.5f,
                "positionX=" + F(row.RelativePosition.x), notes);
        }

        row.Focus();
        yield return null;
        ok = Require(ok, dfGUIManager.ActiveControl == row, "focus.row", notes);
        ok = Require(ok, SendKeyExpect(row, KeyCode.UpArrow, menu.QuitGameButton), "keyboard.Up->QuitGameButton", notes);
        ok = Require(ok, SendKeyExpect(menu.QuitGameButton, KeyCode.DownArrow, row), "keyboard.QuitGameButton.Down->row", notes);
        if (rowKeys != null)
        {
            ok = Require(ok, SendKeyExpect(row, KeyCode.DownArrow, rowKeys.down), "keyboard.row.Down->firstNativeRow", notes);
            if (rowKeys.down != null)
                ok = Require(ok, SendKeyExpect(rowKeys.down, KeyCode.UpArrow, row), "keyboard.firstNativeRow.Up->row", notes);
        }
        ok = Require(ok, SubmitDpad(row, KeyCode.UpArrow, menu.QuitGameButton, "up"), "gamepad.Up->QuitGameButton", notes);
        if (rowKeys != null)
            ok = Require(ok, SubmitDpad(row, KeyCode.DownArrow, rowKeys.down, "down"), "gamepad.Down->firstNativeRow", notes);

        // R1 触发：手柄菜单确认键（HandleControl(Return) 同一处理器）→ DoClick → 可读失败态、不建请求线程
        row.Focus();
        yield return null;
        bool dispatched = SubmitDpad(row, KeyCode.Return, null, "select");
        ok = Require(ok, dispatched, "gamepad.Return dispatched", notes);
        yield return null;
        yield return null;
        ok = FailureStateAfterClick(row, "title", notes);
        Capture("title-row");
        yield return null;
        yield return null;
        Case(currentCase, ok, notes.ToString());
    }

    private IEnumerator RunIdPrefixCase()
    {
        currentCase = "I19-ID-PREFIX-NATIVE";
        StringBuilder notes = new StringBuilder();
        bool ok = true;
        string prefix = InvokeString("DiagnosticIdPrefix");
        string tag = InvokeString("DiagnosticSessionTag");
        string revision = WireProtocol.Revision.ToString(CultureInfo.InvariantCulture);
        ok = Require(ok, !string.IsNullOrEmpty(prefix), "prefix=" + (prefix ?? "null"), notes);
        ok = Require(ok, prefix == "S" + revision, "prefix==S+Revision expected=S" + revision, notes);
        ok = Require(ok, tag == "00000000", "sessionTag=00000000 actual=" + (tag ?? "null"), notes);
        ok = Require(ok, prefix != null && prefix.Length >= 2 && prefix[0] == 'S', "soloRoleLetter=S", notes);
        Case(currentCase, ok, notes.ToString());
        yield break;
    }

    private IEnumerator RunFoyerCase()
    {
        currentCase = "I19-R1-FOYER";
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (menu == null) { Case(currentCase, false, "title menu missing before NewGame"); yield break; }
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(menu, null);
        yield return WaitFor("character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 30f);
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag != null && flag.CanBeSelected() && !flag.IsAlternateCostume) { selected = flag; break; }
        if (selected == null) { Case(currentCase, false, "no selectable base character flag"); yield break; }
        Note("FOYER selected=" + selected.CharacterPrefabPath);
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return WaitFor("breach player ready", delegate
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null;
        }, 90f);
        GameManager gmCheck = GameManager.Instance;
        if (gmCheck == null || !gmCheck.IsFoyer || gmCheck.PrimaryPlayer == null)
        { Case(currentCase, false, "Breach (native foyer with player) not reached"); yield break; }

        yield return OpenNativePause();
        if (!GameManager.Instance.IsPaused) { Case(currentCase, false, "native pause menu did not open in Breach"); yield break; }

        StringBuilder notes = new StringBuilder();
        dfButton row = null;
        yield return WaitFor("foyer pause row", delegate
        {
            row = FindNamedButton("EtgmDiagnosticUploadRow");
            return row != null;
        }, 15f);
        row = FindNamedButton("EtgmDiagnosticUploadRow");
        bool ok = PauseRowChecks(row, "foyer", notes);
        yield return null;
        yield return null;
        ok = ConsumeClickResult(ok);
        Capture("foyer-pause-row");
        CloseNativePause();
        yield return WaitFor("breach resume", delegate { return !GameManager.Instance.IsPaused; }, 15f);
        Case(currentCase, ok, notes.ToString());
    }

    private IEnumerator RunRunCase()
    {
        currentCase = "I19-R1-RUN";
        GameManager.Instance.LoadNextLevel();
        yield return WaitFor("first floor ready", delegate
        {
            GameManager gm = GameManager.Instance;
            return gm != null && !gm.IsLoadingLevel && !gm.IsFoyer && gm.PrimaryPlayer != null && gm.Dungeon != null;
        }, 150f);
        GameManager gmCheck = GameManager.Instance;
        if (gmCheck == null || gmCheck.IsFoyer || gmCheck.Dungeon == null)
        { Case(currentCase, false, "first floor not reached from Breach"); yield break; }

        yield return OpenNativePause();
        if (!GameManager.Instance.IsPaused) { Case(currentCase, false, "native pause menu did not open on floor 1"); yield break; }

        StringBuilder notes = new StringBuilder();
        dfButton row = null;
        yield return WaitFor("run pause row", delegate
        {
            row = FindNamedButton("EtgmDiagnosticUploadRow");
            return row != null;
        }, 15f);
        row = FindNamedButton("EtgmDiagnosticUploadRow");
        bool ok = PauseRowChecks(row, "run", notes);
        yield return null;
        yield return null;
        ok = ConsumeClickResult(ok);
        Capture("run-pause-row");
        CloseNativePause();
        yield return WaitFor("floor resume", delegate { return !GameManager.Instance.IsPaused; }, 15f);
        Case(currentCase, ok, notes.ToString());
    }

    // ------------------------------------------------------------------ 行检查
    private bool RowBasics(dfButton row, string label, StringBuilder notes)
    {
        bool ok = row != null;
        ok = Require(ok, row != null, label + ".row=null", notes);
        if (row == null) return false;
        ok = Require(ok, row.IsVisible, label + ".visible", notes);
        ok = Require(ok, row.IsEnabled, label + ".enabled", notes);
        ok = Require(ok, row.IsInteractive, label + ".interactive", notes);
        ok = Require(ok, row.CanFocus, label + ".canFocus", notes);
        ok = Require(ok, row.Text != null && row.Text.Contains("\u8bca\u65ad\u65e5\u5fd7"),
            label + ".chineseText='" + Shorten(row.Text) + "'", notes);
        return ok;
    }

    private bool PauseRowChecks(dfButton row, string label, StringBuilder notes)
    {
        bool ok = RowBasics(row, label, notes);
        if (row == null) return false;
        UIKeyControls rowKeys = row.GetComponent<UIKeyControls>();
        ok = Require(ok, rowKeys != null, label + ".uiKeyControls", notes);
        if (rowKeys == null) return false;
        ok = Require(ok, rowKeys.up != null && rowKeys.up != row, label + ".chain.up", notes);
        ok = Require(ok, rowKeys.down != null && rowKeys.down != row, label + ".chain.down", notes);
        if (rowKeys.up != null)
        {
            UIKeyControls upKeys = rowKeys.up.GetComponent<UIKeyControls>();
            ok = Require(ok, upKeys != null && upKeys.down == row, label + ".chain.up.down=row", notes);
        }
        if (rowKeys.down != null)
        {
            UIKeyControls downKeys = rowKeys.down.GetComponent<UIKeyControls>();
            ok = Require(ok, downKeys != null && downKeys.up == row, label + ".chain.down.up=row", notes);
        }
        ok = Require(ok, row.RelativePosition.y > rowKeys.up.RelativePosition.y, label + ".belowLastNativeRow", notes);

        row.Focus();
        ok = Require(ok, dfGUIManager.ActiveControl == row, label + ".focus.row", notes);
        ok = Require(ok, SendKeyExpect(row, KeyCode.UpArrow, rowKeys.up), label + ".keyboard.Up->anchor", notes);
        ok = Require(ok, SendKeyExpect(rowKeys.up, KeyCode.DownArrow, row), label + ".keyboard.anchor.Down->row", notes);
        ok = Require(ok, SendKeyExpect(row, KeyCode.DownArrow, rowKeys.down), label + ".keyboard.Down->firstRow", notes);
        ok = Require(ok, SendKeyExpect(rowKeys.down, KeyCode.UpArrow, row), label + ".keyboard.firstRow.Up->row", notes);
        ok = Require(ok, SubmitDpad(row, KeyCode.UpArrow, rowKeys.up, label + ".padUp"), label + ".gamepad.Up->anchor", notes);
        ok = Require(ok, SubmitDpad(row, KeyCode.DownArrow, rowKeys.down, label + ".padDown"), label + ".gamepad.Down->firstRow", notes);

        row.Focus();
        row.DoClick();
        // 状态/文案由产品每帧 tick 刷新；调用方在返回后再等两帧读。
        pendingClickRow = row;
        pendingClickLabel = label;
        pendingClickOk = ok;
        pendingClickNotes = notes;
        return true;
    }

    private dfButton pendingClickRow;
    private string pendingClickLabel = "";
    private bool pendingClickOk;
    private StringBuilder pendingClickNotes;

    private bool ConsumeClickResult(bool ok)
    {
        dfButton row = pendingClickRow;
        StringBuilder notes = pendingClickNotes;
        pendingClickRow = null;
        if (row == null || notes == null) return ok;
        ok = FailureStateAfterClick(row, pendingClickLabel, notes);
        pendingClickNotes = null;
        return ok;
    }

    private bool FailureStateAfterClick(dfButton row, string label, StringBuilder notes)
    {
        string state = FieldString("diagnosticState");
        string text = row != null ? row.Text : null;
        bool worker = WorkerRunning();
        bool ok = Require(true, state == "Failed", label + ".stateAfterClick=" + state, notes);
        ok = Require(ok, text != null && (text.Contains("\u672a\u914d\u7f6e\u4e0a\u4f20\u51ed\u636e")
            || text.Contains("\u4e0a\u4f20\u5931\u8d25")),
            label + ".failureText='" + Shorten(text) + "'", notes);
        ok = Require(ok, !worker, label + ".noRequestThread", notes);
        return ok;
    }

    // ------------------------------------------------------------------ 原生暂停菜单
    private IEnumerator OpenNativePause()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null) yield break;
        GungeonActions actions = BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions;
        if (actions == null) yield break;
        yield return PressAction(actions.PauseAction, "pause");
        yield return WaitFor("pause panel visible", delegate
        {
            return GameManager.Instance.IsPaused && GameUIRoot.Instance.PauseMenuPanel.IsVisible
                && GameUIRoot.Instance.PauseMenuPanel.IsInteractive;
        }, 12f);
    }

    private void CloseNativePause()
    {
        try
        {
            PauseMenuController pause = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
            if (pause != null && pause.ReturnToGameButton != null) pause.ReturnToGameButton.DoClick();
        }
        catch (Exception e) { Note("CLOSE-PAUSE-FAIL " + Flatten(e)); }
    }

    private IEnumerator PressAction(OneAxisInputControl control, string tag)
    {
        if (control == null) { Note("PRESS skip " + tag + " (control null)"); yield break; }
        int before = pressCount;
        pressControl = control;
        pressFrame = Time.frameCount + 1;
        pressArmed = true;
        yield return WaitFor(tag + " committed", delegate { return pressCount > before; }, 8f);
        pressArmed = false;
        yield return null;
    }

    // ------------------------------------------------------------------ 键盘/手柄事件入口
    private static void SendKey(dfControl control, KeyCode key)
    {
        if (control == null || KeyDownMethod == null || KeyArgsCtor == null) return;
        dfKeyEventArgs args = (dfKeyEventArgs)KeyArgsCtor.Invoke(
            new object[] { control, key, false, false, false });
        KeyDownMethod.Invoke(control, new object[] { args });
    }

    private static bool SendKeyExpect(dfControl control, KeyCode key, dfControl expected)
    {
        if (control == null || expected == null) return false;
        control.Focus();
        SendKey(control, key);
        return dfGUIManager.ActiveControl == expected;
    }

    private bool SubmitDpad(dfControl target, KeyCode key, dfControl expected, string tag)
    {
        if (target == null || HandleAsDpadMethod == null) return false;
        OneAxisInputControl control = SyntheticControl();
        if (control == null) return false;
        try
        {
            control.CommitWithState(true, NextPadTick(), BraveTime.DeltaTime);
            object[] args = new object[] { control, target, key, false, false };
            HandleAsDpadMethod.Invoke(null, args);
            bool handled = (bool)args[3];
            bool focusOk = expected == null || dfGUIManager.ActiveControl == expected;
            Note("DPAD " + tag + " key=" + key + " handled=" + handled
                + " active=" + ControlName(dfGUIManager.ActiveControl) + " expected=" + ControlName(expected));
            control.CommitWithState(false, NextPadTick(), BraveTime.DeltaTime);
            return handled && focusOk;
        }
        catch (Exception e)
        {
            Note("DPAD-FAIL " + tag + ": " + Flatten(e));
            return false;
        }
    }

    private static ulong padTick = 100;
    private static ulong NextPadTick()
    {
        padTick += 1;
        return padTick;
    }

    private static OneAxisInputControl SyntheticControl()
    {
        try
        {
            OneAxisInputControl control = new OneAxisInputControl();
            if (EnabledField != null) EnabledField.SetValue(control, true);
            return control;
        }
        catch (Exception) { return null; }
    }

    // ------------------------------------------------------------------ 查找/反射
    private static dfButton FindNamedButton(string name)
    {
        dfButton[] found = UnityEngine.Object.FindObjectsOfType<dfButton>();
        foreach (dfButton button in found)
            if (button != null && button.name == name) return button;
        dfButton[] all = Resources.FindObjectsOfTypeAll(typeof(dfButton)) as dfButton[];
        if (all != null)
            foreach (dfButton button in all)
                if (button != null && button.name == name && button.gameObject != null
                    && button.gameObject.activeInHierarchy) return button;
        return null;
    }

    private static dfButton TopNativeRow(MainMenuFoyerController menu)
    {
        dfButton[] all = new dfButton[] { menu.ContinueGameButton, menu.NewGameButton,
            menu.XboxLiveButton, menu.ControlsButton, menu.QuitGameButton };
        dfButton top = null;
        foreach (dfButton button in all)
            if (button != null && button.IsVisible
                && (top == null || button.RelativePosition.y < top.RelativePosition.y)) top = button;
        return top;
    }

    private string InvokeString(string method)
    {
        try
        {
            MethodInfo info = typeof(EtgMultiplayerPlugin).GetMethod(method, Hidden);
            if (info == null) return null;
            object value = info.Invoke(mod, null);
            return value == null ? null : value.ToString();
        }
        catch (Exception e) { Note("INVOKE-FAIL " + method + ": " + Flatten(e)); return null; }
    }

    private object FieldObject(string name)
    {
        try
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            return field == null ? null : field.GetValue(mod);
        }
        catch (Exception) { return null; }
    }

    private string FieldString(string name)
    {
        object value = FieldObject(name);
        return value == null ? "null" : value.ToString();
    }

    private bool WorkerRunning()
    {
        Thread worker = FieldObject("diagnosticWorker") as Thread;
        return worker != null && worker.IsAlive;
    }

    private bool AppSecretEmpty()
    {
        object value = FieldObject("cfgDiagAppSecret");
        if (value == null) return false;
        try
        {
            PropertyInfo property = value.GetType().GetProperty("Value", AnyMember);
            if (property == null) return false;
            object secret = property.GetValue(value, null);
            return secret == null || string.IsNullOrEmpty(secret.ToString());
        }
        catch (Exception) { return false; }
    }

    // ------------------------------------------------------------------ 环境/证据
    private IEnumerator WaitForEnvironment(float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            mod = EtgMultiplayerPlugin.Instance;
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (mod != null && menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && Foyer.DoMainMenu && InControl.InputManager.IsSetup)
            {
                bool initialized = (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden)
                    .GetValue(menu);
                Note("ENV menu ready initialized=" + initialized);
                if (initialized) yield break;
            }
            yield return null;
        }
        mod = EtgMultiplayerPlugin.Instance;
        Note("ENV wait timed out mod=" + (mod != null));
    }

    private IEnumerator WaitFor(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (predicate()) yield break;
            yield return null;
        }
        Note("WAIT-TIMEOUT " + label);
    }

    private void Capture(string name)
    {
        string path = Path.Combine(outDirectory, name + ".png");
        try
        {
            ScreenCapture.CaptureScreenshot(path);
            screenshots.Add(name + ".png");
            Note("CAPTURE " + name + " screen=" + Screen.width + "x" + Screen.height);
        }
        catch (Exception e) { Note("CAPTURE-FAIL " + name + ": " + Flatten(e)); }
    }

    private void Case(string id, bool pass, string detail)
    {
        cases.Add(new CaseRecord { Id = id, Pass = pass, Detail = detail });
        Note((pass ? "PASS " : "FAIL ") + id + " " + detail);
    }

    private static bool Require(bool current, bool condition, string label, StringBuilder notes)
    {
        if (!condition)
        {
            if (notes.Length > 0) notes.Append("; ");
            notes.Append(label);
        }
        return current && condition;
    }

    private void EnsureExpectedCases()
    {
        string[] expected = new string[] { "I19-R1-TITLE", "I19-R1-FOYER", "I19-R1-RUN",
            "I19-ID-PREFIX-NATIVE" };
        foreach (string id in expected)
        {
            bool present = false;
            foreach (CaseRecord record in cases) if (record.Id == id) { present = true; break; }
            if (!present)
                Case(id, false, "case not executed in this run" + (fatalError.Length > 0 ? "; " + fatalError : ""));
        }
    }

    private void WriteResult()
    {
        try
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"schema\":1,\"caseSet\":\"I19-NATIVE\"");
            json.Append(",\"runId\":\"").Append(Json(runId)).Append('"');
            json.Append(",\"started\":\"").Append(Json(startedUtc)).Append('"');
            json.Append(",\"completed\":\"").Append(Json(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture))).Append('"');
            json.Append(",\"unityVersion\":\"").Append(Json(Application.unityVersion)).Append('"');
            json.Append(",\"screen\":\"").Append(Json(Screen.width + "x" + Screen.height)).Append('"');
            json.Append(",\"fatalError\":\"").Append(Json(fatalError)).Append('"');
            json.Append(",\"cases\":[");
            for (int i = 0; i < cases.Count; i++)
            {
                if (i > 0) json.Append(',');
                CaseRecord record = cases[i];
                json.Append("{\"id\":\"").Append(Json(record.Id)).Append('"');
                json.Append(",\"status\":\"").Append(record.Pass ? "PASS" : "FAIL").Append('"');
                json.Append(",\"detail\":\"").Append(Json(record.Detail)).Append("\"}");
            }
            json.Append(']');
            json.Append(",\"screenshots\":[");
            for (int i = 0; i < screenshots.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"').Append(Json(screenshots[i])).Append('"');
            }
            json.Append(']');
            json.Append(",\"facts\":{");
            json.Append("\"modInstance\":").Append(mod != null ? "true" : "false");
            json.Append(",\"protocolRevision\":").Append(WireProtocol.Revision.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"idPrefix\":\"").Append(Json(InvokeString("DiagnosticIdPrefix"))).Append('"');
            json.Append(",\"sessionTag\":\"").Append(Json(InvokeString("DiagnosticSessionTag"))).Append('"');
            json.Append(",\"appSecretEmpty\":").Append(AppSecretEmpty() ? "true" : "false");
            json.Append(",\"workerRunning\":").Append(WorkerRunning() ? "true" : "false");
            json.Append('}');
            json.Append(",\"boundaries\":[");
            for (int i = 0; i < boundaries.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"').Append(Json(boundaries[i])).Append('"');
            }
            json.Append("]}");
            string path = Path.Combine(outDirectory, "native-fixture-result.json");
            File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
            Note("RESULT written " + path);
        }
        catch (Exception e)
        {
            Note("RESULT-WRITE-FAIL " + Flatten(e));
        }
    }

    private static string Json(string value)
    {
        if (value == null) return "";
        StringBuilder text = new StringBuilder(value.Length + 16);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        return text.ToString();
    }

    private static string ControlName(dfControl control)
    {
        return control == null ? "null" : control.name;
    }

    private static string F(float value)
    {
        return value.ToString("F1", CultureInfo.InvariantCulture);
    }

    private static string Flatten(Exception e)
    {
        if (e == null) return "unknown";
        StringBuilder text = new StringBuilder();
        Exception current = e;
        int depth = 0;
        while (current != null && depth < 4)
        {
            if (depth > 0) text.Append(" <- ");
            text.Append(current.GetType().Name).Append(": ").Append(current.Message);
            current = current.InnerException;
            depth++;
        }
        return text.ToString();
    }

    private static string Shorten(string value)
    {
        if (value == null) return "null";
        string text = value.Replace("\r", " ").Replace("\n", " ");
        return text.Length <= 140 ? text : text.Substring(0, 140) + "...";
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) continue;
            return i + 1 < args.Length ? args[i + 1] : "";
        }
        return null;
    }

    private void Note(string message)
    {
        if (report == null) return;
        try
        {
            report.WriteLine("[i19] t=" + Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture)
                + " " + message);
        }
        catch (Exception) { }
    }
}
