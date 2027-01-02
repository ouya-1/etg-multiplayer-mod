using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool Lobby4kRequested()
    {
        return Argument(Environment.GetCommandLineArgs(), "-etgm-lobby-4k") == "1";
    }

    private void CheckLobbyFrameResolution(Texture2D frame, string stage)
    {
        if (!Lobby4kRequested()) return;
        Check(Screen.width == 3840 && Screen.height == 2160
            && frame.width == 3840 && frame.height == 2160,
            stage + " native 4K framebuffer: screen=" + Screen.width + "x" + Screen.height
                + " capture=" + frame.width + "x" + frame.height);
    }

    private IEnumerator RunNativeMenuEntry(MainMenuFoyerController menu)
    {
        int width = role == "A" ? 1280 : role == "B" ? 1920 : role == "C" ? 960 : 2560;
        int height = role == "A" ? 720 : role == "B" ? 1080 : role == "C" ? 540 : 1080;
        if (Lobby4kRequested()) { width = 3840; height = 2160; }
        typeof(EtgMultiplayerPlugin).GetField("winW", Hidden).SetValue(mod, width);
        typeof(EtgMultiplayerPlugin).GetField("winH", Hidden).SetValue(mod, height);
        Screen.SetResolution(width, height, false);
        yield return WaitFor("requested lobby resolution " + width + "x" + height, delegate
        {
            return Screen.width == width && Screen.height == height;
        }, 10f);
        if (failed) yield break;
        menu.XboxLiveButton.DoClick();
        yield return WaitFor("native title reveal", delegate
        {
            return (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                .Invoke(menu, new object[] { false });
        }, 15f);
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            menu.XboxLiveButton.DoClick();
        yield return WaitFor("the visible native multiplayer entry opens the lobby home", delegate
        {
            return Field<dfPanel>("networkMenu") != null && Field<dfPanel>("networkMenu").IsVisible;
        }, 10f);
        if (failed) yield break;
        yield return YieldUnscaled(0.5f);
        dfPanel panel = Field<dfPanel>("networkMenu");
        Check(panel != null && panel.IsVisible && dfGUIManager.GetModalControl() == panel,
            "lobby home opens as native modal");
        Check(Field<dfButton>("networkJoinButton").HasFocus && Field<dfButton>("networkContinueHostButton").IsVisible
            && Field<dfButton>("networkReconnectButton").IsVisible, "home shows LAN and both recovery actions");
        yield return CaptureLobbyPage("lobby-home");
        Field<dfButton>("networkSteamPublicButton").DoClick();
        yield return YieldUnscaled(0.3f);
        Check(Field<object>("networkMenuView").ToString() == "SteamBrowser", "public tab opens the browser");
        if (failed) yield break;
        yield return CaptureLobbyPage("lobby-browser-empty");
        // Fake rows exercise presentation only. Never join these IDs or send them
        // to Steam; the real IP handshake below is tested separately.
        InvokeWith("CancelSteamDirectory");
        typeof(EtgMultiplayerPlugin).GetField("directoryRefreshAt", Hidden).SetValue(mod, Time.unscaledTime + 1000f);
        List<SteamRoomListing> rooms = Field<List<SteamRoomListing>>("directoryRooms");
        for (int i = 0; i < 8; i++)
            rooms.Add(new SteamRoomListing { Id = "fixture-" + i,
                Name = i == 0 ? "用于测试的超长中文房间名称ABCDEFGHIJKLMN" : "测试房间 " + (i + 1),
                Host = "测试房主 " + i, Members = i % 3 + 1, Capacity = 4, Proto = WireProtocol.Revision,
                Phase = "lobby", Visibility = "public", Mode = "standard", Compatible = true, Joinable = true });
        typeof(EtgMultiplayerPlugin).GetField("browserFilterDirty", Hidden).SetValue(mod, true);
        yield return YieldUnscaled(0.3f);
        Field<dfButton[]>("networkSteamRoomRows")[0].DoClick();
        yield return YieldUnscaled(0.2f);
        Check(Field<string>("browserSelectedId") == "fixture-0", "selection is bound to lobby ID");
        Check(Field<dfButton>("browserJoin").IsEnabled, "selected compatible room enables Join");
        CheckLobbyNavigation(panel, "browser selection");
        yield return CaptureLobbyPage("lobby-browser-rows");
        Field<dfButton>("browserNext").Focus();
        yield return null;
        NativeMenuKey(Field<dfButton>("browserNext"), KeyCode.Return, '\0');
        yield return YieldUnscaled(0.2f);
        Check(Field<int>("browserPage") == 1, "browser local next-page control works");
        CheckLobbyNavigation(panel, "last browser page");
        Check(dfGUIManager.ActiveControl != Field<dfButton>("browserNext"),
            "keyboard focus moves off disabled next-page command");
        Field<dfButton>("browserPrevious").DoClick();
        Field<dfButton>("networkSteamCreateButton").DoClick();
        yield return YieldUnscaled(0.2f);
        Check(!Field<dfButton>("networkSteamCreateButton").IsEnabled, "visibility is mandatory before create");
        yield return CaptureLobbyPage("lobby-create-unselected");
        Field<dfButton>("networkSteamFriendsButton").DoClick();
        yield return YieldUnscaled(0.2f);
        Check(Field<SteamRoomVisibility>("steamRoomVisibility") == SteamRoomVisibility.Friends,
            "friends visibility selects the real model");
        Check(Field<dfButton>("networkSteamCreateButton").IsEnabled, "selected visibility enables create");
        CheckLobbyNavigation(panel, "create visibility chosen");
        // Do not create a real Steam room during the visual fixture.
        Field<dfButton>("networkBackButton").DoClick();
        yield return YieldUnscaled(0.2f);
        rooms.Clear();
        typeof(EtgMultiplayerPlugin).GetField("browserFilterDirty", Hidden).SetValue(mod, true);
        Field<dfButton>("networkBackButton").DoClick();
        yield return YieldUnscaled(0.3f);
        Check(Field<dfButton>("networkHostButton").IsVisible, "home exposes host creation independently of Steam");
        yield return CaptureLobbyPage("lobby-ip-entry");
        Field<dfButton>("networkJoinButton").DoClick();
        yield return YieldUnscaled(0.2f);
        dfTextbox address = Field<dfTextbox>("networkAddressInput");
        Check(address.IsVisible && address.HasFocus, "IP join owns native address focus");
        NativeAddressText(address, "127.0.0.1:70000");
        Field<dfButton>("networkConnectButton").DoClick();
        Check(!Field<bool>("HasManualPeer"), "invalid IP port cannot begin a connection");
        yield return CaptureLobbyPage("lobby-ip-invalid");
        Field<dfButton>("networkBackButton").DoClick();
        yield return YieldUnscaled(0.2f);
        Check(!Field<bool>("sessionStarted"), "browsing never starts gameplay");
        if (failed) yield break;
        if (role == "A") Field<dfButton>("networkHostButton").DoClick();
        else
        {
            Field<dfButton>("networkJoinButton").DoClick();
            yield return YieldUnscaled(0.2f);
            NativeAddressText(address, Argument(Environment.GetCommandLineArgs(), "-etgm-menu-target"));
            Field<dfButton>("networkConnectButton").DoClick();
        }
        yield return WaitFor("IP connection opens the shared team room", delegate
        {
            return Convert.ToBoolean(InvokeWith("TeamRoomOpen"))
                && Convert.ToBoolean(InvokeWith("SteamBoardActive"));
        }, 40f);
        if (failed) yield break;
        Check(Foyer.DoMainMenu && panel.IsVisible && !Field<bool>("sessionStarted"),
            "creating or joining a team does not enter native character selection");
        if (role == "A")
        {
            Field<dfButton>("networkSteamJoinButton").DoClick();
            Check(Field<bool>("hosting"), "first disband click requires confirmation");
            Field<dfButton>("networkSteamJoinButton").DoClick();
            Check(!Field<bool>("hosting") && Foyer.DoMainMenu, "confirmed disband returns to the IP menu");
            Field<dfButton>("networkHostButton").DoClick();
            Check(Convert.ToBoolean(InvokeWith("TeamRoomOpen")) && !Field<bool>("teamEntryCommitted"),
                "a recreated team cannot inherit an old entry grant");
        }
        // The launcher can now boot the next client without pretending a native
        // character was selected. The real selected barrier remains in RunFoyer.
        Mark("menu-ready");
        yield return WaitFor("four clients assembled in the menu", delegate { return AllMarked("menu-ready"); }, 240f);
        if (failed) yield break;
        yield return WaitFor("team roster arrives before character selection", delegate
        {
            return (Field<byte>("lobbyMembers") & 15) == 15;
        }, 20f);
        yield return YieldUnscaled(1f);
        Check(Foyer.DoMainMenu && !Field<bool>("sessionStarted")
            && !Field<bool>("clientTeamEntryGranted"), "no implicit entry grant in the team room");
        Check(Field<dfButton>("networkSteamStartButton").IsEnabled == (role == "A"),
            "only the host has an enabled team Start button");
        Check(Field<dfButton>("networkSteamHostButton").IsVisible == (role == "A"),
            "only the IP host can select its own LAN address");
        LobbyBoardEntry[] entries = (LobbyBoardEntry[])InvokeWith("TeamRoomEntries");
        Check(Array.TrueForAll(entries, delegate(LobbyBoardEntry entry) { return entry.Present; }),
            "all four team seats are occupied");
        if (role != "A")
            Check(!Convert.ToBoolean(InvokeWith("StartTeamCharacterSelection")),
                "client cannot bypass the disabled Start control");
        yield return CaptureLobbyPage("lobby-team-waiting");
        Mark("team-checked");
        yield return WaitFor("four team screens checked", delegate { return AllMarked("team-checked"); }, 30f);
        if (failed) yield break;
        yield return RunTeamRecoveryChecks();
        if (failed) yield break;
        if (role == "A") Field<dfButton>("networkSteamStartButton").DoClick();
        yield return WaitFor("explicit host Start enters native character selection on every client", delegate
        {
            return !Foyer.DoMainMenu && !panel.IsVisible && Foyer.Instance != null;
        }, 90f);
        Check(!Field<bool>("sessionStarted"), "entering character selection does not start dungeon gameplay");
        Check(Field<bool>("foyerLobbyCollapsed"), "native character selection is not covered by the assembly panel");
    }

    private void CheckLobbyNavigation(dfPanel panel, string stage)
    {
        List<dfControl> enabled = new List<dfControl>();
        foreach (dfControl control in panel.Controls)
            if (control.IsVisible && control.IsEnabled && control.CanFocus && control.IsInteractive)
                enabled.Add(control);
        Check(enabled.Count > 0, stage + " has focusable controls");
        if (enabled.Count == 0) return;
        dfControl saved = dfGUIManager.ActiveControl;
        dfControl current = enabled[0];
        HashSet<dfControl> visited = new HashSet<dfControl>();
        for (int i = 0; i < enabled.Count; i++)
        {
            Check(enabled.Contains(current) && visited.Add(current), stage + " unique enabled focus " + i);
            if (failed) break;
            UIKeyControls keys = current.GetComponent<UIKeyControls>();
            Check(keys != null && enabled.Contains(keys.up) && enabled.Contains(keys.down),
                stage + " arrow links are live for " + current.name);
            if (failed) break;
            current.Focus();
            NativeMenuKey(current, KeyCode.DownArrow, '\0');
            Check(dfGUIManager.ActiveControl == keys.down, stage + " native Down moves focus");
            current = keys.down;
        }
        Check(visited.Count == enabled.Count && current == enabled[0], stage + " ring reaches every command");
        if (saved != null && saved.IsVisible && saved.IsEnabled) saved.Focus();
    }

    private IEnumerator CaptureLobbyPage(string stage)
    {
        dfPanel panel = Field<dfPanel>("networkMenu");
        CheckLobbyControlLayout(panel, stage);
        Texture2D frame = null;
        string waitError = null;
        // #241: sample the presented frame inside the waiter (see helper onPresented); sampling one
        // Update after presentation read a blank lobby surface (N1a lobby-removal-terminal pixels=0).
        // The helper fail callback only records the message here; the single Check below reports it
        // once (a wait failure and a missing texture are the same failed capture, not two failures).
        yield return FourPlayerFrameWaitBound.PresentedFrame(this, "lobby-page-" + stage, 2f, Log,
            delegate(string message) { waitError = message; },
            delegate { frame = ScreenCapture.CaptureScreenshotAsTexture(1); });
        if (waitError != null || frame == null)
        {
            Check(false, waitError != null ? waitError : "lobby page frame missing after presented-frame wait: " + stage);
            yield break;
        }
        CheckLobbyFrameResolution(frame, stage);
        Color32[] pixels = frame.GetPixels32();
        int surfacePixels = 0;
        // 页底色 = UiTheme.Surface (26,20,35)：「黄铜与暗紫」之前是石绿 (29,42,34)，改版后这里要跟着换。
        foreach (Color32 p in pixels)
            if (Math.Abs(p.r - 26) <= 3 && Math.Abs(p.g - 20) <= 3 && Math.Abs(p.b - 35) <= 3)
                surfacePixels++;
        Check(surfacePixels > frame.width * frame.height / 5,
            stage + " actual lobby surface is rendered, pixels=" + surfacePixels);
        int glyphPixels = 0;
        Rect buttonRect = ControlScreenRect(Field<dfButton>("networkBackButton"));
        for (int y = Mathf.Max(0, (int)buttonRect.yMin); y < Mathf.Min(frame.height, (int)buttonRect.yMax); y++)
            for (int x = Mathf.Max(0, (int)buttonRect.xMin); x < Mathf.Min(frame.width, (int)buttonRect.xMax); x++)
            {
                Color32 p = pixels[y * frame.width + x];
                if (p.r > 180 && p.g > 180 && p.b > 170) glyphPixels++;
            }
        Check(glyphPixels > 8 && glyphPixels < buttonRect.width * buttonRect.height / 3,
            stage + " button has discrete glyph pixels, count=" + glyphPixels);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, stage + ".png"), frame.EncodeToPNG());
        UnityEngine.Object.Destroy(frame);
    }

    private void CheckLobbyControlLayout(dfPanel panel, string stage)
    {
        foreach (dfControl control in panel.Controls)
            if (control.IsVisible)
                Check(MenuControlOnScreen(control), stage + " control fits: " + control.name);
        List<dfControl> interactive = new List<dfControl>();
        foreach (dfControl control in panel.Controls)
            if (control.IsVisible && control.IsInteractive) interactive.Add(control);
        for (int i = 0; i < interactive.Count; i++)
            for (int j = i + 1; j < interactive.Count; j++)
                Check(!ControlScreenRect(interactive[i]).Overlaps(ControlScreenRect(interactive[j])),
                    stage + " hit targets do not overlap: " + interactive[i].name + "/" + interactive[j].name);
    }
}
