using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public class Transform { public Vector3 position; }
}
public class ArkController
{
    public Transform transform = new Transform();
    public int enteredRanges;
    public int interactions;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Interact(PlayerController interactor) { interactions++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnEnteredRange(PlayerController interactor) { enteredRanges++; }
}
public static class TextBoxManager
{
    public sealed class Notice
    {
        public Vector3 position;
        public Transform parent;
        public float duration;
        public string text;
        public bool instant, showContinue;
    }
    public static readonly List<Notice> notices = new List<Notice>();
    public static void ShowInfoBox(Vector3 position, Transform parent, float duration, string text,
        bool instant = true, bool showContinueText = false)
    {
        notices.Add(new Notice { position = position, parent = parent, duration = duration,
            text = text, instant = instant, showContinue = showContinueText });
    }
}
public class Room
{
    public object nearest;
    public object GetNearestInteractable(int point, float radius, PlayerController player)
    {
        return radius == 1f && player != null && point == player.CenterPosition ? nearest : null;
    }
}
public class PlayerController { public Room CurrentRoom; public int CenterPosition; }
public class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance;
    public LevelOverrideState CurrentLevelOverrideState;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
namespace EtgMultiplayer
{
public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted, IsClient, hosting;
    private int pastDoorRefusals, mySlot;
    private const int PastDoorRefusalLogLimit = 3;
    private int requests;
    private int scenes;
    private ArkController sceneArk;
    private static int checks;
    private void RequestVictorySettlement() { requests++; }
    private void BeginArkScene(ArkController ark) { scenes++; sceneArk = ark; }
    private void LogBoth(string text) { }

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    private static int Run()
    {
        ArkController ark = new ArkController();
        PlayerController player = new PlayerController { CurrentRoom = new Room { nearest = ark } };
        GameManager.Instance = new GameManager { PrimaryPlayer = player,
            CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES };
        Check(ArkInteractPrefix(ark, player), "unmodded native flow");
        Instance = new EtgMultiplayerPlugin { hosting = true };
        Check(ArkInteractPrefix(ark, player), "inactive session native flow");
        Instance.sessionStarted = true;
        Check(ArkInteractPrefix(ark, player) && Instance.requests == 0 && Instance.scenes == 1
            && Instance.sceneArk == ark, "host starts shared Ark scene and continues native route without victory");
        Instance.scenes = 0;
        Instance.IsClient = true;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0 && Instance.scenes == 0, "client cannot start native route or shared scene");
        Instance.IsClient = false;
        player.CurrentRoom.nearest = new ArkController();
        Check(!ArkInteractPrefix(ark, player) && Instance.scenes == 0, "unselected chest cannot start route");
        player.CurrentRoom.nearest = ark;
        GameManager.Instance.IsLoadingLevel = true;
        Check(!ArkInteractPrefix(ark, player) && Instance.scenes == 0, "loading cannot start route");
        GameManager.Instance.IsLoadingLevel = false;
        Check(!ArkInteractPrefix(ark, null) && Instance.scenes == 0, "missing player cannot start route");
        Room room = player.CurrentRoom;
        player.CurrentRoom = null;
        Check(!ArkInteractPrefix(ark, player) && Instance.scenes == 0, "missing room cannot start route");
        player.CurrentRoom = room;
        Check(!ArkInteractPrefix(ark, new PlayerController { CurrentRoom = room }) && Instance.scenes == 0, "foreign player cannot start route");
        Check(!ArkInteractPrefix(null, player) && Instance.scenes == 0, "missing chest cannot start route");
        Instance.hosting = false;
        Check(!ArkInteractPrefix(ark, player) && Instance.scenes == 0, "nonhost cannot start route");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        Check(ArkInteractPrefix(ark, player), "other host Ark flow unchanged");
        Instance.IsClient = true;
        Check(!ArkInteractPrefix(ark, player), "other client Ark guard retained");
        Check(Instance.requests == 0 && Instance.scenes == 0, "rejected and ordinary interactions never settle victory");
        Harmony harmony = new Harmony("etgm.1018.ark.entry.standin");
        Instance.InstallArkEntryTestHooks(harmony);
        Instance = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        ark.Interact(player);
        Check(ark.interactions == 1 && Instance.scenes == 1 && Instance.requests == 0,
            "installed host prefix admits original interaction and begins shared scene");
        Instance.IsClient = true;
        ark.Interact(player);
        Check(ark.interactions == 1 && Instance.scenes == 1 && Instance.requests == 0,
            "installed client prefix prevents original interaction");
        Instance = null;
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 0, "unmodded Ark range has no multiplayer notice");
        Instance = new EtgMultiplayerPlugin { hosting = true };
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 0, "inactive session Ark range has no multiplayer notice");
        Instance.sessionStarted = true;
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        ark.transform.position = new Vector3(10f, 20f, 3f);
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 1 && TextBoxManager.notices[0].text
            == "由主机瞄准选择全队目的地，资格按主机原版进度判定；到达真正终点后结算。",
            "host END_TIMES range explains native aiming eligibility and actual endpoint");
        TextBoxManager.Notice notice = TextBoxManager.notices[0];
        Check(notice.parent == ark.transform && notice.position.x == 10f && notice.position.y == 22f
            && notice.position.z == 3f && notice.duration == 5f && notice.instant && !notice.showContinue,
            "range notice uses current Ark anchor and timed information API");
        Check(Instance.requests == 0, "range notice does not request victory");
        TextBoxManager.notices.Clear();
        Instance.IsClient = true;
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 1 && TextBoxManager.notices[0].text == notice.text
            && Instance.requests == 0 && Instance.scenes == 0, "client END_TIMES range explains host route without starting scene");
        TextBoxManager.notices.Clear();
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 1 && TextBoxManager.notices[0].text
            == "该入口只能由主机发起，客机不能自行进入。" && Instance.requests == 0,
            "other client Ark range explains host authority without claiming settlement");
        TextBoxManager.notices.Clear();
        Instance.IsClient = false;
        ark.OnEnteredRange(player);
        Check(TextBoxManager.notices.Count == 0 && Instance.requests == 0,
            "other host Ark range preserves native flow without multiplayer notice");
        Check(ark.enteredRanges == 6, "real Harmony postfix keeps original CLR range callback");
        Console.WriteLine("ARK_ENTRY checks=" + checks + " failures=0 boundary=CLR_STANDINS_NOT_NATIVE");
        return 0;
    }
}
}
