using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// 2026-10-27 联机界面与远端呈现取证（refs #364 #365 #366）。只有 `-etgm-real-ui-capture true` 才启用，
// 缺省时下面每个入口第一行就返回，既有运行逐字不变。它是记录器：读产品字段、截图、写一行读数；
// 产品状态只动三处且都是本端、可复原的——F9 面板显示标志开一帧再关、取证窗口内的本机移动输入，
// 以及两段窗口之间把本端 RemotePlayerPlayout 关掉再恢复（同一局、同一网络剖面下对比旧外推与播放缓冲）。
// 结算段走产品自己的倒地入口（与四人 WIPE-ONLY 用例同一入口），不调用原版 Die。
public sealed partial class RealPlayProbe
{
    // 双方同一节拍左右往返：每段 0.9 秒、每个窗口 12 秒，两个窗口的「真实折返」次数相同，
    // 多出来的速度符号翻转就是呈现层自己造出来的回退。
    private const float UiNetSegmentSeconds = 0.9f;
    private const float UiNetWindowSeconds = 12f;
    // 单帧 x 位移小于这个值不参与方向判断（停顿、碰墙时的亚像素抖动不算翻转）。
    private const float UiNetFlipStep = 0.01f;
    private FieldInfo uiNetPeerClockField;
    private PropertyInfo uiNetClockStarted, uiNetClockDelay, uiNetClockLate;

    private bool UiNetCaptureMode { get { return Arg("-etgm-real-ui-capture") == "true"; } }

    // ScreenCapture 在本帧末尾才取画面：截图调用之后同一帧里切页/关面板，图里就是下一页。
    // 所以每次截图后先停一会儿，再动任何显示状态。
    private const float UiNetSettleAfterCapture = 0.5f;

    // 结算页会暂停游戏（timeScale 0），`new WaitForSeconds` 在暂停时永不完成——run b 的探针就停在
    // 「settlement finalized」之后整段不前进。截图段的停顿一律按真实时间等，与是否暂停无关。
    private IEnumerator UiNetWait(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator UiNetCaptureMenu()
    {
        if (!UiNetCaptureMode) yield break;
        // 主菜单「就绪」时原生淡入还没走完（实测 1 秒时几乎全黑），多等一会儿。
        yield return UiNetWait(4f);
        yield return WaitForPhotoFrame("ui-menu");
        CaptureProbeScreenshot(Path.Combine(output, "ui-menu.png"));
        yield return UiNetWait(UiNetSettleAfterCapture);
        Log("UINET-CAPTURE stage=menu");
        // 主机这一端顺带拍主菜单联机页：浏览（打开即是）/ 建房表单 / 方式选择 / IP 直连。
        // 只切换页面显示，不建房、不加入；浏览页只发一次只读的房间列表查询。拍完原样关回原生菜单。
        if (role != "A") yield break;
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        MethodInfo open = AccessTools.Method(typeof(EtgMultiplayerPlugin), "OpenNativeNetworkMenu");
        MethodInfo view = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetNetworkMenuView");
        MethodInfo close = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CloseNativeNetworkMenu");
        Check(menu != null && open != null && view != null && close != null, "native network menu entry points exist");
        Type views = view.GetParameters()[0].ParameterType;
        string[] pages = { "SteamBrowser", "SteamCreate", "Choose", "Join" };
        open.Invoke(mod, new object[] { menu });
        try
        {
            for (int i = 0; i < pages.Length; i++)
            {
                if (i > 0) view.Invoke(mod, new object[] { Enum.Parse(views, pages[i]) });
                yield return UiNetWait(i == 0 ? 3f : 1f);
                yield return WaitForPhotoFrame("ui-lobby-" + pages[i]);
                CaptureProbeScreenshot(Path.Combine(output, "ui-lobby-" + pages[i].ToLowerInvariant() + ".png"));
                yield return UiNetWait(UiNetSettleAfterCapture);
                Log("UINET-CAPTURE stage=lobby-" + pages[i]);
            }
        }
        finally { close.Invoke(mod, new object[] { true }); }
        yield return UiNetWait(1f);
    }

    private IEnumerator UiNetCaptureFoyer()
    {
        if (!UiNetCaptureMode) yield break;
        yield return UiNetWait(1f);
        yield return WaitForPhotoFrame("ui-foyer");
        CaptureProbeScreenshot(Path.Combine(output, "ui-foyer.png"));
        yield return UiNetWait(UiNetSettleAfterCapture);
        Log("UINET-CAPTURE stage=foyer");
    }

    private IEnumerator UiNetCaptureFloor()
    {
        if (!UiNetCaptureMode) yield break;
        // #364：地牢内不开面板的普通画面（常驻版本角标、HUD 队伍列表与延迟列）。
        yield return UiNetWait(0.5f);
        yield return WaitForPhotoFrame("ui-dungeon");
        CaptureProbeScreenshot(Path.Combine(output, "ui-dungeon.png"));
        yield return UiNetWait(UiNetSettleAfterCapture);
        Log("UINET-CAPTURE stage=dungeon");
        SetUiNetField("panelOpen", true);
        try
        {
            yield return UiNetWait(0.5f);
            yield return WaitForPhotoFrame("ui-panel");
            CaptureProbeScreenshot(Path.Combine(output, "ui-panel.png"));
            yield return UiNetWait(UiNetSettleAfterCapture);
        }
        finally { SetUiNetField("panelOpen", false); }
        Log("UINET-CAPTURE stage=panel");
        yield return Barrier("uinet-motion-on");
        yield return UiNetMotionWindow("on");
        SetUiNetPlayout(false);
        try
        {
            yield return Barrier("uinet-motion-off");
            yield return UiNetMotionWindow("off");
        }
        finally { SetUiNetPlayout(true); }
        yield return Barrier("uinet-motion-done");
    }

    private IEnumerator UiNetMotionWindow(string window)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        Check(player != null, "ui-net motion window has a local player (" + window + ")");
        long interpolatedBefore = UiNetCounter("playoutInterpolatedFrames");
        long extrapolatedBefore = UiNetCounter("playoutExtrapolatedFrames");
        long legacyBefore = UiNetCounter("playoutLegacyFrames");
        StringBuilder trace = new StringBuilder("t\tdt\tghostX\tghostY\tlocalX\tlocalY\tdelay\tlate\n");
        int frames = 0, ghostFrames = 0, flips = 0, localFlips = 0, zeroSteps = 0, snaps = 0, commanded = 0;
        int movingSteps = 0, lastSign = 0, lastLocalSign = 0, lastDirection = 0, clockSamples = 0;
        double speedSum = 0, speedSquares = 0, delaySum = 0, lateSum = 0;
        float maxStep = 0f;
        bool havePrevious = false, haveLocalPrevious = false;
        Vector3 previous = Vector3.zero, localPrevious = Vector3.zero;
        float started = Time.realtimeSinceStartup;
        player.usingForcedInput = true;
        try
        {
            while (true)
            {
                float t = Time.realtimeSinceStartup - started;
                if (t >= UiNetWindowSeconds) break;
                int direction = ((int)(t / UiNetSegmentSeconds)) % 2 == 0 ? 1 : -1;
                if (direction != lastDirection)
                {
                    if (lastDirection != 0) commanded++;
                    lastDirection = direction;
                }
                player.forcedInput = new Vector2(direction, 0f);
                yield return null;
                frames++;
                float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
                Vector3 local = player.transform.position;
                if (haveLocalPrevious)
                {
                    float localStep = local.x - localPrevious.x;
                    if (Mathf.Abs(localStep) > UiNetFlipStep)
                    {
                        int sign = localStep > 0f ? 1 : -1;
                        if (lastLocalSign != 0 && sign != lastLocalSign) localFlips++;
                        lastLocalSign = sign;
                    }
                }
                localPrevious = local;
                haveLocalPrevious = true;
                GameObject ghost = UiNetGhost();
                float delay = 0f, late = 0f;
                if (UiNetPlayoutClock(out delay, out late))
                {
                    delaySum += delay;
                    lateSum += late;
                    clockSamples++;
                }
                if (ghost == null)
                {
                    havePrevious = false;
                    continue;
                }
                ghostFrames++;
                Vector3 here = ghost.transform.position;
                if (havePrevious)
                {
                    Vector3 step = here - previous;
                    float length = new Vector2(step.x, step.y).magnitude;
                    if (length > 1f) snaps++;
                    else
                    {
                        if (length < 1e-5f) zeroSteps++;
                        else
                        {
                            movingSteps++;
                            double speed = length / dt;
                            speedSum += speed;
                            speedSquares += speed * speed;
                            if (length > maxStep) maxStep = length;
                        }
                        if (Mathf.Abs(step.x) > UiNetFlipStep)
                        {
                            int sign = step.x > 0f ? 1 : -1;
                            if (lastSign != 0 && sign != lastSign) flips++;
                            lastSign = sign;
                        }
                    }
                }
                previous = here;
                havePrevious = true;
                trace.Append(t.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(dt.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(here.x.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(here.y.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(local.x.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(local.y.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(delay.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(late.ToString("F4", CultureInfo.InvariantCulture)).Append('\n');
            }
        }
        finally
        {
            player.usingForcedInput = false;
            player.forcedInput = Vector2.zero;
        }
        File.WriteAllText(Path.Combine(output, "uinet-motion-" + window + ".tsv"), trace.ToString());
        double meanSpeed = movingSteps == 0 ? 0 : speedSum / movingSteps;
        double variance = movingSteps == 0 ? 0 : Math.Max(0, speedSquares / movingSteps - meanSpeed * meanSpeed);
        long interpolated = UiNetCounter("playoutInterpolatedFrames") - interpolatedBefore;
        long extrapolated = UiNetCounter("playoutExtrapolatedFrames") - extrapolatedBefore;
        long legacy = UiNetCounter("playoutLegacyFrames") - legacyBefore;
        Log("UINET-MOTION role=" + role + " window=" + window
            + " frames=" + frames + " ghostFrames=" + ghostFrames + " commanded=" + commanded
            + " flips=" + flips + " localFlips=" + localFlips + " zeroSteps=" + zeroSteps + " snaps=" + snaps
            + " maxStep=" + maxStep.ToString("F3", CultureInfo.InvariantCulture)
            + " meanSpeed=" + meanSpeed.ToString("F2", CultureInfo.InvariantCulture)
            + " speedCv=" + (meanSpeed <= 0 ? 0 : Math.Sqrt(variance) / meanSpeed).ToString("F3", CultureInfo.InvariantCulture)
            + " delayMs=" + (clockSamples == 0 ? -1 : delaySum * 1000 / clockSamples).ToString("F1", CultureInfo.InvariantCulture)
            + " lateMs=" + (clockSamples == 0 ? -1 : lateSum * 1000 / clockSamples).ToString("F1", CultureInfo.InvariantCulture)
            + " playout=" + interpolated + "/" + extrapolated + "/" + legacy);
        Check(ghostFrames * 2 > frames, "remote teammate body present for most of the " + window + " window ("
            + ghostFrames + "/" + frames + ")");
        Check(window == "on" ? interpolated + extrapolated > 0 : legacy > 0,
            "the " + window + " window drove the intended remote presentation path (playout="
            + interpolated + "/" + extrapolated + "/" + legacy + ")");
    }

    private IEnumerator UiNetCaptureSettlement()
    {
        if (!UiNetCaptureMode) yield break;
        // #364：原生暂停菜单上的版本角标。只在 A 端短暂原生暂停，拍完用原生 ForceUnpause 复原（它清本端时标倍率）。
        if (role == "A" && GameManager.Instance != null)
        {
            GameManager.Instance.Pause();
            try
            {
                yield return UiNetWait(1.5f);
                yield return WaitForPhotoFrame("ui-pause");
                CaptureProbeScreenshot(Path.Combine(output, "ui-pause.png"));
                yield return UiNetWait(UiNetSettleAfterCapture);
            }
            finally { if (GameManager.Instance != null && GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause(); }
            yield return UiNetWait(1f);
            Log("UINET-CAPTURE stage=pause pausedAfter=" + GameManager.Instance.IsPaused);
            Check(!GameManager.Instance.IsPaused, "pause capture restored the native unpaused state");
        }
        yield return Barrier("uinet-settle-ready");
        MethodInfo down = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ForceLocalPlayerDownForSettlement");
        Check(down != null, "product settlement downing entry exists");
        bool downed = (bool)down.Invoke(mod, null);
        Log("UINET-SETTLE downed=" + downed + " report=" + Field<string>("deathSummaryOpenReport"));
        Check(downed, "local player entered the multiplayer downed state for the settlement capture");
        yield return Barrier("uinet-settle-down");
        yield return Wait("uinet settlement visible", delegate {
            return Field<bool>("settlementVisible") && Field<long>("settlementCardsDrawn") > 0;
        }, 40f);
        yield return Wait("uinet settlement finalized", delegate { return Field<bool>("settlementFinalized"); }, 40f);
        yield return UiNetWait(1.5f);
        Log("UINET-SETTLE-BEFORE-PHOTO frame=" + Time.frameCount);
        yield return WaitForPhotoFrame("ui-settlement");
        Log("UINET-SETTLE-AFTER-PHOTO frame=" + Time.frameCount);
        CaptureProbeScreenshot(Path.Combine(output, "ui-settlement.png"));
        Log("UINET-SETTLE-CAPTURED");
        yield return UiNetWait(UiNetSettleAfterCapture);
        string cards = Field<string>("settlementCardReport");
        Log("UINET-SETTLE visible=" + Field<bool>("settlementVisible") + " finalized=" + Field<bool>("settlementFinalized")
            + " nativePage=" + Field<bool>("nativeDeathPageOwnsSettlement") + " cards=" + cards);
        Check(cards != null && cards.StartsWith("cards=" + roles.Length + " "),
            "custom settlement drew one card per participant (" + cards + ")");
        yield return Barrier("uinet-settle-done");
    }

    private void SetUiNetField(string name, object value)
    {
        AccessTools.Field(typeof(EtgMultiplayerPlugin), name).SetValue(mod, value);
    }

    private void SetUiNetPlayout(bool enabled)
    {
        object entry = AccessTools.Field(typeof(EtgMultiplayerPlugin), "cfgRemotePlayout").GetValue(mod);
        entry.GetType().GetProperty("Value").SetValue(entry, enabled, null);
        Log("UINET-PLAYOUT enabled=" + enabled);
    }

    private long UiNetCounter(string name)
    {
        return Convert.ToInt64(AccessTools.Field(typeof(EtgMultiplayerPlugin), name).GetValue(mod), CultureInfo.InvariantCulture);
    }

    private GameObject UiNetGhost()
    {
        IDictionary ghosts = AccessTools.Field(typeof(EtgMultiplayerPlugin), "ghosts").GetValue(mod) as IDictionary;
        if (ghosts == null) return null;
        foreach (object value in ghosts.Values)
        {
            GameObject ghost = value as GameObject;
            if (ghost != null) return ghost;
        }
        return null;
    }

    private bool UiNetPlayoutClock(out float delay, out float late)
    {
        delay = late = 0f;
        IDictionary peers = AccessTools.Field(typeof(EtgMultiplayerPlugin), "remotePlayers").GetValue(mod) as IDictionary;
        if (peers == null) return false;
        foreach (object peer in peers.Values)
        {
            if (peer == null) continue;
            if (uiNetPeerClockField == null) uiNetPeerClockField = AccessTools.Field(peer.GetType(), "playoutClock");
            object clock = uiNetPeerClockField == null ? null : uiNetPeerClockField.GetValue(peer);
            if (clock == null) continue;
            if (uiNetClockStarted == null)
            {
                Type type = clock.GetType();
                uiNetClockStarted = type.GetProperty("Started");
                uiNetClockDelay = type.GetProperty("Delay");
                uiNetClockLate = type.GetProperty("Lateness");
            }
            if (!(bool)uiNetClockStarted.GetValue(clock, null)) continue;
            delay = (float)uiNetClockDelay.GetValue(clock, null);
            late = (float)uiNetClockLate.GetValue(clock, null);
            return true;
        }
        return false;
    }
}
