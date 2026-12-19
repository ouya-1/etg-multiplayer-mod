using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using InControl;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private OneAxisInputControl foyerPressControl;
    private TwoAxisInputControl foyerMoveControl;
    private bool foyerPressArmed, foyerMoveArmed, foyerKeyboardConversation;
    private Vector2 foyerMoveVector;
    private int foyerPressCount, foyerPressFrame = -1, foyerPressObservedFrame = -1, foyerNativeInteractions;
    private int foyerSelectorTicks, foyerSelectionCalls;
    private static MethodInfo foyerAxesUpdate;

    private bool NativeFoyerMenuTest
    {
        get
        {
            string scenario = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
            return scenario == "menu" || scenario == "pause-exit";
        }
    }

    private void InstallFoyerInteractionHooks()
    {
        string scenario = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        if (scenario != "menu" && scenario != "pause-exit" && scenario != "promo") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.foyer-input");
        foyerAxesUpdate = AccessTools.Method(typeof(TwoAxisInputControl), "UpdateWithAxes");
        InputManager.OnUpdate += CommitFoyerInput;
        harmony.Patch(AccessTools.PropertyGetter(typeof(Input), "mousePosition"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("IsolateFoyerConversationPointer")));
        harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "Interact"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveFoyerInteract")));
        harmony.Patch(AccessTools.Method(typeof(Foyer), "OnSelectedCharacter"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveFoyerSelection")));
        foreach (Type nested in typeof(Foyer).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            if (nested.Name.Contains("HandleCharacterSelect") && AccessTools.Method(nested, "MoveNext") != null)
                harmony.Patch(AccessTools.Method(nested, "MoveNext"),
                    prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveFoyerSelector")));
    }

    public static bool IsolateFoyerConversationPointer(ref Vector3 __result)
    {
        if (activeScenario == null || !activeScenario.foyerKeyboardConversation) return true;
        __result = new Vector3(-1000f, -1000f, 0f);
        return false;
    }

    private static void CommitFoyerInput(ulong tick, float deltaTime)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        if (test.foyerPressArmed && Time.frameCount >= test.foyerPressFrame)
        {
            test.foyerPressControl.CommitWithState(true, tick, deltaTime);
            test.foyerPressArmed = false;
            test.foyerPressObservedFrame = Time.frameCount;
            test.foyerPressCount++;
            test.Log("FOYER-INPUT tick=" + tick + " pressed=" + test.foyerPressControl.WasPressed
                + " selectorTicks=" + test.foyerSelectorTicks);
        }
        if (test.foyerMoveArmed && test.foyerMoveControl != null)
            foyerAxesUpdate.Invoke(test.foyerMoveControl, new object[] {
                test.foyerMoveVector.x, test.foyerMoveVector.y, tick, deltaTime });
    }

    public static void ObserveFoyerSelector()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        test.foyerSelectorTicks++;
        if (test.foyerPressObservedFrame == Time.frameCount)
            test.Log("FOYER-SELECTOR input=" + test.foyerPressControl.WasPressed
                + " paused=" + GameManager.Instance.IsPaused + " selecting="
                + GameManager.Instance.IsSelectingCharacter + " selectedCalls=" + test.foyerSelectionCalls);
    }

    public static void ObserveFoyerSelection(FoyerCharacterSelectFlag flag)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        test.foyerSelectionCalls++;
        test.Log("FOYER-NATIVE-SELECT " + flag.CharacterPrefabPath + " ticks=" + test.foyerSelectorTicks);
    }

    public static void ObserveFoyerInteract(TalkDoerLite __instance, PlayerController interactor)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !GameManager.Instance.IsFoyer
            || __instance.GetComponent<FoyerCharacterSelectFlag>() == null
            || interactor != GameManager.Instance.PrimaryPlayer) return;
        test.foyerNativeInteractions++;
        test.Log("FOYER-NATIVE-INTERACT " + __instance.name + " player=" + interactor.characterIdentity);
    }

    private IEnumerator PressNativeFoyerAction(OneAxisInputControl control, string stage)
    {
        int before = foyerPressCount;
        foyerPressControl = control;
        InputManager.OnUpdate -= CommitFoyerInput;
        InputManager.OnUpdate += CommitFoyerInput;
        foyerPressFrame = Time.frameCount + 1;
        foyerPressArmed = true;
        yield return WaitFor(stage + " commits through the native input API",
            delegate { return foyerPressCount > before; }, 8f);
        while (Time.frameCount <= foyerPressObservedFrame) yield return null;
        foyerPressArmed = false;
        yield return null;
    }

    private void BeginNativeFoyerMovement(PlayerController player, Vector2 direction)
    {
        foyerMoveControl = BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions.Move;
        foyerMoveVector = direction;
        // Character creation installs new action sets after the previous input callback.
        InputManager.OnUpdate -= CommitFoyerInput;
        InputManager.OnUpdate += CommitFoyerInput;
        foyerMoveArmed = true;
    }

    private int NativeFoyerRoleSlot(string actorRole)
    {
        return NativeFoyerMenuTest
            ? int.Parse(File.ReadAllText(Path.Combine(root, actorRole + "/native-foyer-slot.txt")),
                CultureInfo.InvariantCulture)
            : Array.IndexOf(Roles, actorRole);
    }

    private bool TryNativeFoyerApproach(PlayerController player, TalkDoerLite talk, out Vector2 start)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        Vector2 center = talk.specRigidbody.UnitCenter;
        Vector2[] directions = new Vector2[] {
            Vector2.up, Vector2.right, Vector2.left, Vector2.down,
            new Vector2(1f, 1f).normalized, new Vector2(-1f, 1f).normalized };
        foreach (Vector2 direction in directions)
        {
            Vector2 from = center + direction * 4f, to = center + direction * 1.5f;
            bool clear = player.CurrentRoom != null
                && !ReferenceEquals(player.CurrentRoom.GetNearestInteractable(from, 1f, player), talk)
                && ReferenceEquals(player.CurrentRoom.GetNearestInteractable(to, 1f, player), talk);
            for (int step = 0; clear && step <= 20; step++)
                foreach (Vector2 offset in new Vector2[] {
                    new Vector2(-0.4f, -0.4f), new Vector2(0.4f, -0.4f),
                    new Vector2(-0.4f, 0.4f), new Vector2(0.4f, 0.4f) })
                {
                    IntVector2 cell = (Vector2.Lerp(from, to, step / 20f) + offset).ToIntVector2(VectorConversions.Floor);
                    if (!data.CheckInBoundsAndValid(cell) || data[cell].type != CellType.FLOOR) clear = false;
                }
            if (!clear) continue;
            RaycastResult hit;
            bool blocked = PhysicsEngine.Instance.Raycast(from, (to - from).normalized, Vector2.Distance(from, to),
                out hit, true, true, CollisionMask.LayerToMask(CollisionLayer.LowObstacle,
                    CollisionLayer.HighObstacle, CollisionLayer.PlayerBlocker),
                CollisionLayer.PlayerCollider, false, null, player.specRigidbody);
            RaycastResult.Pool.Free(ref hit);
            if (blocked) continue;
            start = from;
            return true;
        }
        start = Vector2.zero;
        return false;
    }

    private IEnumerator SelectInitialFoyerCharacter()
    {
        yield return WaitFor("native initial selector is ready", delegate
        {
            return Foyer.Instance.CurrentSelectedCharacterFlag != null
                && !FoyerInfoPanelController.IsTransitioning && !GameManager.Instance.IsPaused;
        }, 10f);
        if (failed) yield break;
        string desired = Characters[Array.IndexOf(Roles, role)];
        for (int shift = 0; shift < 16
            && Foyer.Instance.CurrentSelectedCharacterFlag.CharacterPrefabPath != desired; shift++)
        {
            FoyerCharacterSelectFlag previous = Foyer.Instance.CurrentSelectedCharacterFlag;
            yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(0).ActiveActions.SelectRight,
                "native selector right");
            if (failed) yield break;
            yield return WaitFor("native selector moves to the next character", delegate
            {
                return Foyer.Instance.CurrentSelectedCharacterFlag != null
                    && Foyer.Instance.CurrentSelectedCharacterFlag != previous
                    && !FoyerInfoPanelController.IsTransitioning;
            }, 5f);
            if (failed) yield break;
        }
        Check(Foyer.Instance.CurrentSelectedCharacterFlag.CharacterPrefabPath == desired
            && Foyer.Instance.CurrentSelectedCharacterFlag.CanBeSelected(),
            "native selector reaches the requested unlocked character");
        if (failed) yield break;
        Log("FOYER-INITIAL flag=" + Foyer.Instance.CurrentSelectedCharacterFlag.CharacterPrefabPath
            + " selectable=" + Foyer.Instance.CurrentSelectedCharacterFlag.CanBeSelected()
            + " ticks=" + foyerSelectorTicks + " timeScale=" + Time.timeScale);
        yield return Capture("foyer-initial-selector");
        if (failed) yield break;
        int selectedBefore = foyerSelectionCalls;
        yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(0).ActiveActions.MenuSelectAction,
            "initial character confirmation");
        if (failed) yield break;
        yield return WaitFor("the native selector invokes its character creation path",
            delegate { return foyerSelectionCalls > selectedBefore; }, 8f);
    }

    private IEnumerator SwitchNativeFoyerCharacter(string prefab, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        PlayerController desired = ((GameObject)BraveResources.Load(prefab)).GetComponent<PlayerController>();
        if (player.characterIdentity == desired.characterIdentity)
        {
            Log("FOYER-CHARACTER " + stage + " already=" + prefab);
            yield break;
        }
        FoyerCharacterSelectFlag flag = null;
        foreach (FoyerCharacterSelectFlag candidate in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (candidate.CharacterPrefabPath == prefab && !candidate.IsAlternateCostume
                && candidate.CanBeSelected()) { flag = candidate; break; }
        Check(flag != null && flag.talkDoer != null && flag.talkDoer.IsInteractable,
            stage + " exposes the native character NPC");
        if (failed) yield break;
        TalkDoerLite talk = flag.talkDoer;
        Vector2 center = talk.specRigidbody.UnitCenter;
        Vector2 approach;
        Check(TryNativeFoyerApproach(player, talk, out approach),
            stage + " has a native floor and collision checked approach");
        if (failed) yield break;
        player.WarpToPoint(approach - (player.CenterPosition - (Vector2)player.transform.position), false, true);
        yield return YieldUnscaled(0.2f);
        Vector2 start = player.CenterPosition;
        Check(player.CurrentRoom != null && !talk.IsPlayerInRange
            && !ReferenceEquals(player.CurrentRoom.GetNearestInteractable(start, 1f, player), talk),
            stage + " begins outside the native NPC interaction range");
        if (failed) yield break;
        BeginNativeFoyerMovement(player, (center - start).normalized);
        float until = Time.realtimeSinceStartup + 6f;
        bool inRange = false;
        try
        {
            while (Time.realtimeSinceStartup < until)
            {
                inRange = player.CurrentRoom != null
                    && ReferenceEquals(player.CurrentRoom.GetNearestInteractable(player.CenterPosition, 1f, player), talk)
                    && talk.IsPlayerInRange;
                if (inRange) break;
                foyerMoveVector = (center - player.CenterPosition).normalized;
                yield return null;
            }
        }
        finally { foyerMoveArmed = false; }
        Log("FOYER-MOVE " + stage + " start=" + start + " end=" + player.CenterPosition
            + " target=" + center + " inRange=" + inRange + " state=" + player.CurrentInputState
            + " overridden=" + player.IsInputOverridden + " axis=" + foyerMoveControl.Vector);
        if (!inRange || Vector2.Distance(start, player.CenterPosition) <= 0.4f)
            yield return Capture(stage + "-approach-failed");
        Check(inRange && Vector2.Distance(start, player.CenterPosition) > 0.4f,
            stage + " native movement enters the NPC interaction range");
        if (failed) yield break;
        int interactions = foyerNativeInteractions;
        int oldInstance = player.GetInstanceID();
        yield return ConfirmNativeFoyerCharacter(player, stage);
        if (failed) yield break;
        yield return WaitFor(stage + " native character swap completes", delegate
        {
            PlayerController current = GameManager.Instance.PrimaryPlayer;
            return current != null && current.GetInstanceID() != oldInstance
                && current.characterIdentity == desired.characterIdentity && !current.IsInputOverridden
                && current.CurrentInputState == PlayerInputState.FoyerInputOnly
                && !Foyer.IsCurrentlyPlayingCharacterSelect && Pixelator.Instance.fade >= 0.98f;
        }, 20f);
        if (failed) yield break;
        Check(foyerNativeInteractions > interactions, stage + " was driven by native TalkDoer interaction");
        Log("FOYER-CHARACTER " + stage + " actual=" + GameManager.Instance.PrimaryPlayer.characterIdentity
            + " interactions=" + foyerNativeInteractions);
    }

    private IEnumerator ConfirmNativeFoyerCharacter(PlayerController player, string stage)
    {
        // Keyboard fixture input must not inherit a hover from the user's desktop cursor.
        foyerKeyboardConversation = true;
        try
        {
            yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions.InteractAction,
                stage + " character interaction");
            if (failed) yield break;
            yield return WaitFor(stage + " displays the native character confirmation", delegate
            {
                return GameUIRoot.Instance.DisplayingConversationBar
                    && GameUIRoot.Instance.ConversationBar.textOption1.IsVisible
                    && GameUIRoot.Instance.ConversationBar.textOption1.IsEnabled;
            }, 10f);
            if (failed) yield break;
            yield return YieldUnscaled(0.6f);
            yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions.SelectUp,
                stage + " selects the affirmative response");
            if (failed) yield break;
            yield return WaitFor(stage + " has the native affirmative option selected", delegate
            {
                int response;
                return !GameUIRoot.Instance.GetPlayerConversationResponse(out response) && response == 0;
            }, 5f);
            if (failed) yield break;
            Log("FOYER-CONFIRM " + stage + " selected=0 option=" + GameUIRoot.Instance.ConversationBar.textOption1.Text);
            yield return Capture(stage + "-confirmation");
            if (failed) yield break;
            yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(player.PlayerIDX).ActiveActions.MenuSelectAction,
                stage + " confirms the native character choice");
            if (failed) yield break;
            yield return WaitFor(stage + " accepts the native affirmative response", delegate
            {
                int response;
                return GameUIRoot.Instance.GetPlayerConversationResponse(out response) && response == 0;
            }, 5f);
        }
        finally { foyerKeyboardConversation = false; }
    }

    private IEnumerator CheckFoyerCharacters(string[] prefabs, string stage)
    {
        byte[] expected = new byte[4];
        byte[] actual = new byte[4];
        string bindings = "";
        for (int i = 0; i < expected.Length; i++)
        {
            expected[NativeFoyerRoleSlot(Roles[i])] = (byte)((GameObject)BraveResources.Load(prefabs[i]))
                .GetComponent<PlayerController>().characterIdentity;
            bindings += (i == 0 ? "" : ",") + Roles[i] + ":" + NativeFoyerRoleSlot(Roles[i]);
        }
        string previousState = "";
        yield return WaitFor(stage + " character selection is authoritative on all seats", delegate
        {
            int ownSlot = Field<byte>("mySlot");
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            IDictionary remotes = Map("remotePlayers"), ghosts = Map("ghosts"), identities = Map("ghostIdentity");
            bool matches = Field<byte>("lobbyMembers") == 15 && Field<byte>("lobbyFoyerMask") == 15
                && remotes.Count == 3 && ghosts.Count == 3;
            string rendered = "";
            // lobbyCharacterMask is scratch storage for the optional duplicate rule, not the roster.
            for (int slot = 0; slot < 4; slot++)
            {
                object remote = remotes[slot];
                actual[slot] = slot == ownSlot
                    ? (local == null ? (byte)255 : (byte)local.characterIdentity)
                    : (remote == null || !Value<bool>(remote, "hasIdentity")
                        ? (byte)255 : Value<byte>(remote, "charIdentity"));
                matches &= actual[slot] == expected[slot];
                if (slot == ownSlot) continue;
                byte visible = identities.Contains(slot) ? (byte)identities[slot] : (byte)255;
                rendered += (rendered.Length == 0 ? "" : ",") + slot + ":" + visible;
                matches &= ghosts.Contains(slot) && visible == expected[slot];
            }
            string state = "members=" + Field<byte>("lobbyMembers") + " foyer=" + Field<byte>("lobbyFoyerMask")
                + " slot=" + ownSlot + " local=" + (local == null ? "null" : local.characterIdentity.ToString())
                + " remotes=" + remotes.Count + " ghosts=" + ghosts.Count + " rendered=" + rendered
                + " actual=" + string.Join(",", Array.ConvertAll(actual, delegate(byte value) { return value.ToString(); }))
                + " expected=" + string.Join(",", Array.ConvertAll(expected, delegate(byte value) { return value.ToString(); }))
                + " ruleScratch=" + string.Join(",", Array.ConvertAll(Field<byte[]>("lobbyCharacterMask"),
                    delegate(byte value) { return value.ToString(); })) + " roles=" + bindings;
            if (state != previousState)
            {
                Log("FOYER-CHARACTER-STATE " + stage + " " + state);
                previousState = state;
            }
            return matches;
        }, 20f);
        if (failed) yield break;
        Check(!Field<bool>("sessionStarted") && Field<byte>("lobbyConflictMask") == 0,
            stage + " duplicate characters neither conflict nor start the run");
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "foyer-interactions.tsv"), true))
            file.WriteLine(stage + "\t" + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + string.Join(",", Array.ConvertAll(actual, delegate(byte value) { return value.ToString(); }))
                + "\t" + foyerNativeInteractions + "\t" + foyerPressCount);
        yield return BossBarrier(stage);
    }

    private IEnumerator ExerciseFoyerCharactersAndFlood()
    {
        File.WriteAllText(Path.Combine(directory, "native-foyer-slot.txt"),
            Field<byte>("mySlot").ToString(CultureInfo.InvariantCulture));
        yield return BossBarrier("native-foyer-slots");
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "foyer-interactions.tsv"),
            "stage\ttime\tcharacters\tnativeInteractions\tinputPresses\n");
        yield return SwitchNativeFoyerCharacter("PlayerGuide", "foyer-duplicate-guide");
        if (failed) yield break;
        yield return CheckFoyerCharacters(new string[] {
            "PlayerGuide", "PlayerGuide", "PlayerGuide", "PlayerGuide" }, "foyer-duplicate-guide");
        if (failed) yield break;
        yield return Capture("foyer-duplicate-guide");
        yield return SwitchNativeFoyerCharacter("PlayerConvict", "foyer-repeat-convict");
        if (failed) yield break;
        yield return CheckFoyerCharacters(new string[] {
            "PlayerConvict", "PlayerConvict", "PlayerConvict", "PlayerConvict" }, "foyer-repeat-convict");
        if (failed) yield break;
        string[] beforeAssembly = (string[])Characters.Clone();
        beforeAssembly[3] = Characters[3] == "PlayerGuide" ? "PlayerMarine" : "PlayerGuide";
        yield return SwitchNativeFoyerCharacter(beforeAssembly[Array.IndexOf(Roles, role)],
            "foyer-before-assembly");
        if (failed) yield break;
        yield return CheckFoyerCharacters(beforeAssembly, "foyer-before-assembly");
        if (failed) yield break;
        if (role == "A") yield return CheckLobbyRequestRate();
        yield return BossBarrier("foyer-flood-before-assembly");
    }

    private IEnumerator NativePauseFromInput(string stage)
    {
        yield return PressNativeFoyerAction(BraveInput.GetInstanceForPlayer(0).ActiveActions.PauseAction, stage);
        if (failed) yield break;
        yield return WaitFor(stage + " opens the native pause menu", delegate
        {
            return GameManager.Instance.IsPaused && GameUIRoot.Instance.PauseMenuPanel.IsVisible
                && GameUIRoot.Instance.PauseMenuPanel.IsInteractive;
        }, 10f);
        if (failed) yield break;
        PauseMenuController pause = GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>();
        Check(pause.ExitToMainMenuButton.IsEnabled
            && pause.ExitToMainMenuButton.Text == (role == "A" ? "\u89e3\u6563\u623f\u95f4" : "\u9000\u51fa\u623f\u95f4"),
            stage + " displays the correct host/client room command");
        yield return CaptureNativePause(stage);
    }

    private IEnumerator WaitForNativeRoomExit(string stage)
    {
        yield return WaitFor(stage + " clears this end's session", delegate
        {
            return !Field<bool>("sessionStarted") && !Field<bool>("hosting") && !Field<bool>("HasManualPeer")
                && Map("ghosts").Count == 0 && !GameManager.Instance.IsPaused;
        }, 40f);
        if (failed) yield break;
        yield return WaitFor(stage + " opens the rendered room browser", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            dfPanel panel = Field<dfPanel>("networkMenu");
            return Foyer.DoMainMenu && !GameManager.Instance.IsLoadingLevel && menu != null
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu)
                && Field<object>("networkMenuView").ToString() == "SteamBrowser"
                && panel != null && panel.IsVisible && panel.IsInteractive && panel.GUIManager.RenderCamera.enabled
                && (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                    .Invoke(menu, new object[] { false });
        }, 40f);
        if (failed) yield break;
        yield return CaptureLobbyPage(stage);
    }

    private IEnumerator NativeMovementAfterPause(string stage)
    {
        PlayerController player = null;
        string previousState = "";
        yield return WaitFor(stage + " releases native input and pause ownership", delegate
        {
            player = GameManager.Instance.PrimaryPlayer;
            string state = "paused=" + GameManager.Instance.IsPaused + " timeScale=" + Time.timeScale
                + " input=" + (player == null ? "null" : player.CurrentInputState.ToString())
                + " overridden=" + (player != null && player.IsInputOverridden);
            if (state != previousState)
            {
                Log("PAUSE-INPUT " + stage + " " + state);
                previousState = state;
            }
            return player != null && !player.IsInputOverridden && !GameManager.Instance.IsPaused
                && player.CurrentInputState == PlayerInputState.AllInput && Time.timeScale > 0f;
        }, 10f);
        if (failed) yield break;
        Vector2 start = player.CenterPosition;
        BeginNativeFoyerMovement(player, Vector2.right);
        try { yield return YieldUnscaled(0.25f); }
        finally { foyerMoveArmed = false; }
        Check(Vector2.Distance(start, player.CenterPosition) > 0.25f,
            stage + " the native player actually moves after resuming");
    }

    private IEnumerator RunNativePauseExitFlow()
    {
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        yield return NativePauseFromInput("pause-all-open");
        if (failed) yield break;
        yield return BossBarrier("pause-all-open");
        if (failed) yield break;
        GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().ReturnToGameButton.DoClick();
        yield return WaitFor("native Continue resumes", delegate
        {
            return !GameManager.Instance.IsPaused && !GameUIRoot.Instance.PauseMenuPanel.IsVisible;
        }, 10f);
        if (failed) yield break;
        yield return NativeMovementAfterPause("pause-all-resumed");
        if (failed) yield break;
        yield return BossBarrier("pause-all-resumed");
        if (failed) yield break;
        if (role == "C")
        {
            yield return NativePauseFromInput("pause-client-exit");
            if (failed) yield break;
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().ExitToMainMenuButton.DoClick();
            yield return WaitForNativeRoomExit("pause-client-browser");
            if (failed) yield break;
            Mark("pause-client-left");
        }
        else
        {
            int departedSlot = NativeFoyerRoleSlot("C");
            yield return WaitFor("C leaves without ending the remaining party", delegate
            {
                return File.Exists(Path.Combine(root, "C/pause-client-left.ok"))
                    && !Map("remotePlayers").Contains(departedSlot) && !Map("ghosts").Contains(departedSlot);
            }, 70f);
            if (failed) yield break;
            Check(Field<bool>("sessionStarted") && Map("remotePlayers").Count == 2
                && (role == "A" ? Field<bool>("hosting") : Field<bool>("HasManualPeer"))
                && !GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel,
                "only the departing client's seat is released");
            if (role == "A") Check(!Map("lobbyHolds").Contains(departedSlot),
                "voluntary exit does not create a held seat");
            yield return NativeMovementAfterPause("pause-remaining-party");
        }
        yield return BossBarrier("pause-client-left-party-alive");
        if (failed) yield break;
        if (role == "A")
        {
            yield return NativePauseFromInput("pause-host-disband");
            if (failed) yield break;
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().ExitToMainMenuButton.DoClick();
        }
        yield return WaitForNativeRoomExit("pause-disband-browser");
        if (failed) yield break;
        yield return BossBarrier("pause-disband-browser");
        if (failed) yield break;
        Field<dfButton>("networkBackButton").DoClick();
        yield return WaitFor("Back restores the native main menu and focus", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return Foyer.DoMainMenu && Field<object>("networkMenuView").ToString() == "Closed"
                && menu != null && menu.NewGameButton.IsVisible && menu.NewGameButton.IsEnabled
                && menu.NewGameButton.GUIManager.RenderCamera.enabled && dfGUIManager.GetModalControl() == null;
        }, 15f);
        if (failed) yield break;
        yield return Capture("pause-native-main");
        File.WriteAllText(Path.Combine(directory, "pause-exit.tsv"),
            "nativePause\tresumeMovement\tclientLeave\tremainingParty\thostDisband\tnativeMainMenu\n"
            + "1\t1\t1\t1\t1\t1\n");
        yield return BossBarrier("pause-exit-complete");
    }
}
