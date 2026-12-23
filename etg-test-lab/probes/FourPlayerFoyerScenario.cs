using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using EtgMultiplayer;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    // Reflective, null-safe counter read: a build without the content gate has no
    // such field, and the check must fail rather than throw (this fixture runs
    // against the pre-R5 candidate to produce the counterexample).
    // Reads this process's own content fingerprint through the product method
    // (private, instance), so the fixture can show both sides of the handshake
    // comparison without duplicating the enumeration.
    private uint LocalContentFingerprintProbe()
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("LocalContentFingerprint", Hidden);
        if (method == null) return 0u;
        try { return (uint)method.Invoke(mod, null); } catch { return 0u; }
    }

    private long ProductCounter(string name)
    {
        if (IsSessionMember(name)) return Convert.ToInt64(Field<object>(name));
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? -1L : Convert.ToInt64(field.GetValue(mod));
    }

    private string ProductValue(string name)
    {
        if (IsSessionMember(name)) return Field<object>(name).ToString();
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? "?" : Convert.ToString(field.GetValue(mod));
    }

    // Handshake state is logged *while* waiting, not after: a failing run must
    // still show why the roster never formed (deferred manifest, refusal,
    // missing gate), instead of only "connections=0" as the final line.
    private void LogHandshake(string label)
    {
        Log("HANDSHAKE " + label + " role=" + role + " slot=" + ProductValue("mySlot")
            + " link=" + ProductValue("link")
            + " fingerprint=0x" + LocalContentFingerprintProbe().ToString("X8")
            + " matches=" + ProductCounter("contentManifestMatches")
            + " refusals=" + ProductCounter("contentManifestRejections")
            + " deferred=" + ProductCounter("contentManifestDeferred")
            + " heldBack=" + ProductCounter("contentManifestHeldBack")
            + " verified=" + ProductValue("contentVerified")
            + " peers=" + Map("peers").Count + " remotes=" + Map("remotePlayers").Count);
    }

    private IEnumerator WaitForRoster(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        float nextLog = Time.realtimeSinceStartup + 1f;
        while (Time.realtimeSinceStartup < until)
        {
            bool ready = false;
            try { ready = predicate(); }
            catch (Exception e) { Check(false, label + " exception: " + e); }
            if (failed) yield break;
            if (ready) { Check(true, label); yield break; }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog += 2f;
                LogHandshake(label);
            }
            yield return null;
        }
        LogHandshake(label);
        Check(false, "timeout: " + label + " connections=" + Map("peers").Count
            + " remotes=" + Map("remotePlayers").Count + " ghosts=" + Map("ghosts").Count);
    }

    // Sends one hello probe on a throwaway socket and reads the answer.  `withContent`
    // selects a current hello carrying a foreign fingerprint versus a 40-byte hello
    // that cannot report content at all; both must be refused with reason 2.
    private static bool ContentProbe(System.Net.Sockets.UdpClient probe, IPEndPoint host, byte revision,
        uint fingerprint, bool withContent)
    {
        byte[] hello = new byte[withContent ? ContentManifest.HelloSize : ContentManifest.LegacyHelloSize];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, hello, 0, 4);
        hello[4] = 0x09; hello[5] = 0; hello[6] = revision;
        Guid identity = Guid.NewGuid(), process = Guid.NewGuid();
        Array.Copy(identity.ToByteArray(), 0, hello, 8, 16);
        Array.Copy(process.ToByteArray(), 0, hello, 24, 16);
        if (withContent)
        {
            Array.Copy(BitConverter.GetBytes(fingerprint), 0, hello, ContentManifest.HelloFingerprintOffset, 4);
            Array.Copy(Guid.NewGuid().ToByteArray(), 0, hello, ContentManifest.HelloAttemptOffset, 16);
        }
        probe.Send(hello, hello.Length, host);
        try
        {
            IPEndPoint from = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                byte[] answer = probe.Receive(ref from);
                if (answer.Length < 8 || answer[4] != 0x08) continue;
                return answer[6] == 2;
            }
        }
        catch (System.Net.Sockets.SocketException) { return false; }
        return false;
    }

    // 右侧"重复角色"规则行的可读判据：夹具跑英文端与中文端，两种写法都认。
    private bool RuleLineSays(string english, string chinese)
    {
        dfLabel[] lines = Field<dfLabel[]>("foyerLobbyRuleLines");
        if (lines == null || lines.Length < 2 || lines[1] == null) return false;
        string text = lines[1].Text ?? "";
        return text.IndexOf(english, StringComparison.Ordinal) >= 0
            || text.IndexOf(chinese, StringComparison.Ordinal) >= 0;
    }

    private IEnumerator AssembleNativeFoyer(int seed, byte members = 15)
    {
        yield return WaitFor("native assembly door", delegate
        {
            return Field<FoyerGungeonDoor>("foyerPartyDoor") != null
                && (Field<byte>("lobbyFoyerMask") & members) == members;
        }, 30f);
        if (failed) yield break;
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(seed);
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Vector2 point = door.specRigidbody.UnitCenter + Vector2.down * 1.5f;
        int slot = Field<byte>("mySlot");
        GameManager.Instance.PrimaryPlayer.WarpToPoint(point + new Vector2((slot % 2) - 0.5f, -(slot / 2)), false, true);
        yield return WaitFor("automatic native foyer departure", delegate
        {
            return Field<bool>("sessionStarted");
        }, 30f);
    }

    private IEnumerator RunFoyerScenario()
    {
        yield return WaitFor("native foyer main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "menu")
            yield return RunNativeMenuEntry(mainMenu);
        else typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        if (failed) yield break;
        yield return WaitFor("native selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        if (NativeFoyerMenuTest) yield return SelectInitialFoyerCharacter();
        else
        {
            FoyerCharacterSelectFlag chosen = null;
            foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
                if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                    && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
            Check(chosen != null, "native character remains selectable");
            if (failed) yield break;
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        }
        yield return WaitFor("native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        Mark("selected");
        yield return WaitForRoster("native foyer roster", delegate { return AllMarked("selected") && ReadyPlayers(0); }, 150f);
        if (failed) yield break;
        if (LobbyReliabilityTest)
        {
            yield return RunLobbyReliabilityScenario();
            yield break;
        }
        yield return WaitFor("loaded foyer mask", delegate { return Field<byte>("lobbyFoyerMask") == 15; }, 30f);
        if (failed) yield break;
        if (NativeFoyerMenuTest) yield return ExerciseFoyerCharactersAndFlood();
        if (failed) yield break;
        Check(Field<dfPanel>("foyerLobbyPanel") == null, "no floating lobby or ready/character/settings buttons");
        Check(!Convert.ToBoolean(InvokeWith("FoyerLobbyInputHeld")), "native movement is never held by lobby UI");
        Check(Field<byte>("lobbyRules") == FoyerLobbyRules.DefaultRules, "duplicate characters allowed");
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Check(door != null, "native entrance registered");
        if (failed) yield break;
        Vector2 center = door.specRigidbody.UnitCenter + Vector2.down * 1.5f;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == "A") player.WarpToPoint(center, false, true);
        yield return BossBarrier("native-one");
        yield return YieldUnscaled(2f);
        Check(!Field<bool>("sessionStarted"), "one at entrance does not start");
        yield return Capture("foyer-wait-one");
        if (role == "B" || role == "C") player.WarpToPoint(center + Vector2.right * (role == "B" ? 1 : -1), false, true);
        yield return BossBarrier("native-three");
        yield return YieldUnscaled(2f);
        Check(!Field<bool>("sessionStarted"), "three at entrance wait for fourth");
        yield return Capture("foyer-wait-three");
        if (NativeFoyerMenuTest)
        {
            if (role == "D") yield return SwitchNativeFoyerCharacter(Characters[3], "foyer-last-minute-switch");
            if (failed) yield break;
            yield return CheckFoyerCharacters(Characters, "foyer-last-minute-switch");
            if (failed) yield break;
            player = GameManager.Instance.PrimaryPlayer;
        }
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(438270);
        if (role == "D") player.WarpToPoint(center + Vector2.down, false, true);
        yield return WaitFor("automatic first floor", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
        if (failed) yield break;
        Check(role != "A" || Field<uint>("lobbyStartId") == 1, "single automatic commit");
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        Vector2 formation;
        Check(FindFormationSpot(Field<byte>("mySlot"), out formation), "first-floor formation has a valid cell");
        if (failed) yield break;
        player.WarpToPoint(formation, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return BossBarrier("foyer-floor-formation");
        yield return YieldUnscaled(1f);
        yield return WaitForEnemyConvergence("foyer-floor1");
        if (failed) yield break;
        yield return Capture("foyer-floor1");
        WriteState("foyer-floor1");
        yield return BossBarrier("foyer-complete");
    }

    // Archived pre-74 interaction contract, no longer dispatched by the fixture.
    private IEnumerator RunLegacyFoyerScenario()
    {
        yield return WaitFor("foyer gate main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "menu")
        {
            yield return RunNativeMenuEntry(mainMenu);
            if (failed) yield break;
        }
        else typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("foyer gate character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
        Check(chosen != null, "foyer gate character can be selected");
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("foyer gate native player", delegate
        {
            // Character selection stays native; panel input ownership is tested
            // separately after the full roster is connected.
            PlayerController spawned = GameManager.Instance.PrimaryPlayer;
            return spawned != null && spawned.gameObject.activeSelf;
        }, 20f);
        if (failed) yield break;
        Mark("selected");
        yield return WaitFor("four foyer gate character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitForRoster("foyer gate connected roster", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        FoyerGungeonDoor door = null;
        yield return WaitFor("native front door registered with the party gate", delegate
        {
            door = Field<FoyerGungeonDoor>("foyerPartyDoor");
            return door != null && door.specRigidbody != null;
        }, 10f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 point = door.specRigidbody.UnitCenter + Vector2.down * 1.5f;
        Vector2[] spots = new Vector2[] { point + Vector2.up * 1.5f, point + Vector2.left,
            point + Vector2.right, point + Vector2.down };
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(438270);
            player.WarpToPoint(spots[0], false, true);
        }
        yield return BossBarrier("foyer-one-position");
        yield return YieldUnscaled(3f);
        Check(GameManager.Instance.IsFoyer && !Field<bool>("sessionStarted") && !GameManager.Instance.IsLoadingLevel,
            "one participant at the native front door cannot leave the foyer");
        Check(Field<bool>("foyerLobbyCollapsed") && !Convert.ToBoolean(InvokeWith("FoyerLobbyInputHeld")),
            "the native foyer is initially visible with no assembly input lock");
        yield return Capture("foyer-native-selection");
        InvokeWith("SetFoyerLobbyCollapsed", false);
        yield return YieldUnscaled(0.6f);
        Check(Convert.ToBoolean(InvokeWith("FoyerLobbyInputHeld")),
            "the full-screen assembly panel owns the local player input while open");
        CheckLobbyNavigation(Field<dfPanel>("foyerLobbyPanel"), "expanded foyer");
        if (Lobby4kRequested())
            CheckLobbyControlLayout(Field<dfPanel>("foyerLobbyPanel"), "expanded 4K foyer");
        FoyerCharacterSelectFlag hintFlag = Foyer.Instance.CurrentSelectedCharacterFlag;
        if (hintFlag != null)
        {
            dfControl hint = typeof(FoyerCharacterSelectFlag).GetField("m_extantOverheadUIElement", Hidden)
                .GetValue(hintFlag) as dfControl;
            if (hint != null)
                Check(!hint.IsVisible, "expanded assembly does not overlap native character information");
        }
        InvokeWith("SetFoyerLobbyCollapsed", true);
        yield return YieldUnscaled(0.6f);
        Check(!player.IsInputOverridden && player.CurrentInputState != PlayerInputState.NoInput,
            "collapsing the assembly panel releases native player input");
        CheckLobbyNavigation(Field<dfPanel>("foyerLobbyPanel"), "collapsed foyer");
        if (Lobby4kRequested())
            CheckLobbyControlLayout(Field<dfPanel>("foyerLobbyPanel"), "collapsed 4K foyer");
        InvokeWith("SetFoyerLobbyCollapsed", false);
        yield return YieldUnscaled(0.6f);
        Check(Convert.ToBoolean(InvokeWith("FoyerLobbyInputHeld")),
            "re-opening the assembly panel takes the local player input again");
        if (failed) yield break;
        yield return Capture("foyer-wait-one");
        if (role == "B" || role == "C") player.WarpToPoint(spots[Field<byte>("mySlot")], false, true);
        yield return BossBarrier("foyer-three-position");
        yield return YieldUnscaled(3f);
        Check(GameManager.Instance.IsFoyer && !Field<bool>("sessionStarted") && !GameManager.Instance.IsLoadingLevel,
            "three participants still cannot start before the fourth is ready");
        if (failed) yield break;
        yield return Capture("foyer-wait-three");
        yield return BossBarrier("foyer-ready-for-fourth");
        // R5 (plan 8.2.6 first half): the join-time content gate.  Every client
        // sends the host two hello probes on a throwaway socket - one with a
        // foreign content fingerprint and one with none at all - and the host must
        // refuse both with the content reason before any slot assignment.  The
        // counters are read reflectively so the same fixture also runs against a
        // build that has no gate (a missing counter reports -1 and fails).
        Log("CONTENT-GATE role=" + role + " slot=" + Field<byte>("mySlot")
            + " fingerprint=0x" + LocalContentFingerprintProbe().ToString("X8")
            + " matches=" + ProductCounter("contentManifestMatches")
            + " rejections=" + ProductCounter("contentManifestRejections")
            + " rejectsReceived=" + ProductCounter("contentManifestRejectsReceived"));
        if (role != "A")
        {
            // 探针用的是夹具自己的套接字。带真实 UDP 故障计划的运行里，客户端的 `manualPeer`
            // 是**代理**的端口，而代理只接受来自已知客户端端点的数据报：夹具这个临时端口会被判成
            // "意外的客户端端点"，整轮随之无效（实测 `r1-20260918-042819-868`：代理报
            // `Unexpected client endpoint`，主机 `rejections=0 matches=94`）。内容闸门这件事
            // 与走哪条链路无关，所以探针直接打到权威端自己的监听端口——端口号由权威端写在共享
            // 文件里，探针等它出现再发，读不到就退回原来的（代理）终点，并如实记下来。
            int hostListen = 0;
            string portFile = Path.Combine(root, "foyer-host-listen.txt");
            float untilPort = Time.realtimeSinceStartup + 10f;
            while (hostListen <= 0 && Time.realtimeSinceStartup < untilPort)
            {
                if (File.Exists(portFile))
                {
                    int parsed;
                    if (int.TryParse(File.ReadAllText(portFile).Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out parsed) && parsed > 0) hostListen = parsed;
                }
                if (hostListen <= 0) yield return null;
            }
            Check(hostListen > 0, "the client learned the authority's direct listen port for the content probe");
            IPEndPoint hostEndpoint = hostListen > 0
                ? new IPEndPoint(IPAddress.Loopback, hostListen) : Field<PeerHandle>("manualPeer").endpoint;
            Log("CONTENT-PROBE role=" + role + " directPort=" + hostListen
                + " via=" + (hostListen > 0 ? "authority" : "proxy"));
            bool foreignRefused = false, missingRefused = false;
            int rosterBefore = Map("participants").Count;
            byte revision = (byte)typeof(EtgMultiplayerPlugin)
                .GetField("ProtocolRevision", Hidden | BindingFlags.Static).GetRawConstantValue();
            using (System.Net.Sockets.UdpClient probe = new System.Net.Sockets.UdpClient(0))
            {
                probe.Client.ReceiveTimeout = 2000;
                foreignRefused = ContentProbe(probe, hostEndpoint, revision, 0xDEADBEEFu, true);
                missingRefused = ContentProbe(probe, hostEndpoint, revision, 0u, false);
            }
            Check(foreignRefused, "the host refuses a peer with a foreign content manifest on " + role);
            Check(missingRefused, "the host refuses a peer that cannot report a content manifest on " + role);
            Check(Map("participants").Count == rosterBefore,
                "a refused content-manifest peer never enters the roster on " + role);
        }
        else
        {
            // 夹具探针要打的是权威端自己的监听端口（见客户端那一半的说明）。
            int listen = Field<int>("boundPort");
            if (listen > 0)
                File.WriteAllText(Path.Combine(root, "foyer-host-listen.txt"),
                    listen.ToString(CultureInfo.InvariantCulture));
            // The three clients send their probes in this same stage, so the host
            // waits for the refusals instead of racing them: the first meshes run
            // read the counter before the probe datagrams were processed and failed
            // on a fixture race, not on a product defect.
            float until = Time.realtimeSinceStartup + 8f;
            while (ProductCounter("contentManifestRejections") < 2 && Time.realtimeSinceStartup < until)
                yield return null;
            Check(ProductCounter("contentManifestRejections") >= 2,
                "the host recorded both content-manifest refusals");
            Check(ProductCounter("contentManifestMatches") >= 3,
                "the content manifest gate let the real clients through");
        }
        yield return BossBarrier("foyer-content-gate");
        if (role == "D") player.WarpToPoint(spots[3], false, true);
        yield return BossBarrier("foyer-all-at-door");
        yield return YieldUnscaled(1f);
        Check(GameManager.Instance.IsFoyer && !Field<bool>("sessionStarted"),
            "standing at the front door cannot bypass explicit lobby ready");
        if (failed) yield break;
        yield return WaitFor("four foyer lobby members", delegate
        {
            return (Field<byte>("lobbyMembers") & 15) == 15 && Field<uint>("lobbyEpoch") != 0;
        }, 30f);
        if (failed) yield break;
        typeof(EtgMultiplayerPlugin).GetMethod("SetOwnLobbyReady", Hidden)
            .Invoke(mod, new object[] { true });
        yield return WaitFor("own ready in host snapshot", delegate
        {
            return (Field<byte>("lobbyReady") & (1 << Field<byte>("mySlot"))) != 0;
        }, 15f);
        if (failed) yield break;
        Mark("lobby-ready");
        yield return WaitFor("all four prepared in foyer", delegate { return AllMarked("lobby-ready"); }, 30f);
        if (failed) yield break;
        // 设计 §5.2/§5.3：房主可编辑房间规则（首版一条：同角色策略），改动要清空所有人的准备并跨端一致；
        // 客户端连这个控件都没有——不过房主权限不靠藏按钮保证，`ToggleLobbyRules` 自己会再验一次权威。
        // 每一步都用跨端屏障对齐：房主的切换只有落到四端之后才算"看到"，否则夹具自己就会跑出竞态。
        {
            dfButton rulesButton = Field<dfButton>("foyerLobbyRulesButton");
            Check(rulesButton != null && rulesButton.IsVisible == (role == "A"),
                "the rules control exists for the host only on " + role);
            Check(RuleLineSays("allowed", "允许"), "the lobby starts with duplicate characters allowed on " + role);
            Mark("rules-default");
            yield return WaitFor("every end shows the default rule before the host edits it",
                delegate { return AllMarked("rules-default"); }, 30f);
            if (failed) yield break;
            if (role == "A") Invoke("ToggleLobbyRules");
            yield return WaitFor("the forbidden rule reaches every end", delegate
            {
                return Field<byte>("lobbyRules") == 0 && Field<byte>("lobbyReady") == 0
                    && RuleLineSays("forbidden", "禁止");
            }, 20f);
            if (failed) yield break;
            Check(Field<byte>("lobbyReady") == 0,
                "changing the room rule clears every readiness bit on " + role);
            Check(Field<byte>("lobbyRules") == 0, "the host rule bit is authoritative on " + role);
            Mark("rules-forbidden");
            yield return WaitFor("every end shows the forbidden rule", delegate
            {
                return AllMarked("rules-forbidden");
            }, 30f);
            if (failed) yield break;
            if (role == "A") Invoke("ToggleLobbyRules");
            yield return WaitFor("the rule change is reversible", delegate
            {
                return Field<byte>("lobbyRules") != 0 && RuleLineSays("allowed", "允许");
            }, 20f);
            if (failed) yield break;
            typeof(EtgMultiplayerPlugin).GetMethod("SetOwnLobbyReady", Hidden)
                .Invoke(mod, new object[] { true });
            yield return WaitFor("everyone re-readies after the rule change", delegate
            {
                return (Field<byte>("lobbyReady") & (1 << Field<byte>("mySlot"))) != 0;
            }, 20f);
            if (failed) yield break;
            Mark("lobby-rearmed");
            yield return WaitFor("all four re-armed before the host departs",
                delegate { return AllMarked("lobby-rearmed"); }, 30f);
            if (failed) yield break;
            yield return WaitFor("the host sees all four ready again", delegate
            {
                byte members = Field<byte>("lobbyMembers");
                return members != 0 && (Field<byte>("lobbyReady") & members) == (members & 15);
            }, 20f);
            if (failed) yield break;
        }
        if (role == "A") Invoke("OnSessionStartPressed");
        yield return WaitFor("all four enter the same native first floor after host start", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 60f);
        if (failed) yield break;
        Check(role == "A" ? Field<uint>("lobbyStartId") == 1 : Field<long>("nativeDescriptorLoads") == 1,
            "the host commits exactly one coordinated first-floor load");
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        Vector2 formation;
        Check(FindFormationSpot(Field<byte>("mySlot"), out formation), "the first-floor party has four valid distinct formation cells");
        if (failed) yield break;
        player.WarpToPoint(formation, false, true);
        yield return BossBarrier("foyer-floor-formation");
        yield return YieldUnscaled(0.8f);
        yield return WaitForEnemyConvergence("foyer-floor1");
        if (failed) yield break;
        WriteState("foyer-floor1");
        yield return Capture("foyer-floor1");
        yield return BossBarrier("foyer-complete");
    }
}
