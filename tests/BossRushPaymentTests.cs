using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public Vector2 XY() { return this; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
    }
    public class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime; }
}

public static class TextBoxManager
{
    public sealed class InfoBox
    {
        public UnityEngine.Vector3 position;
        public UnityEngine.Transform anchor;
        public float duration;
        public string text;
    }
    public static readonly List<InfoBox> Calls = new List<InfoBox>();
    public static void ShowInfoBox(UnityEngine.Vector3 position, UnityEngine.Transform anchor, float duration, string text,
        bool instant = true, bool showContinueText = false)
    {
        Calls.Add(new InfoBox { position = position, anchor = anchor, duration = duration, text = text });
    }
}
public struct ShortcutDefinition
{
    public bool IsBossRush, IsSuperBossRush;
}
public class PlayerController
{
    public UnityEngine.Vector2 SpriteBottomCenter;
}
public class Renderer { public bool enabled = true; }
public class SpeculativeRigidbody
{
    public Renderer renderer = new Renderer();
    public PlayerController player;
    public T GetComponent<T>() where T : class { return player as T; }
    public bool ContainsPoint(UnityEngine.Vector2 point, int mask, bool triggers) { return true; }
}
public class CollisionData { }
public class GameManager
{
    public static GameManager Instance;
    public bool IsFoyer = true, IsLoadingLevel, IsPaused;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class PaymentAccount
{
    public float metas;
    public int deductions, flags;
}
public class PaymentNpc
{
    public PaymentAccount account;
    public ShortcutElevatorController elevator;
    public int announcements, quotes, activations;
    public bool awaitingPayment;
    public void SendPlaymakerEvent(string eventName)
    {
        if (eventName != "announceBossRush") return;
        announcements++;
        quotes++;
        awaitingPayment = account.metas >= 3f;
    }
    public void AcceptCost()
    {
        if (!awaitingPayment) return;
        account.metas -= 3f;
        account.deductions++;
        awaitingPayment = false;
        activations++;
        elevator.SetBossRushPaymentValid();
    }
    public void FirstFreeUnlock()
    {
        account.flags++;
        activations++;
        elevator.SetBossRushPaymentValid();
    }
}
public class ShortcutElevatorController
{
    private List<ShortcutDefinition> availableShortcuts = new List<ShortcutDefinition>();
    private int m_selectedShortcutIndex;
    private bool m_bossRushValid, m_isRotating, m_isDeparting;
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public PaymentNpc npc;
    public int departures;
    public void Configure(bool normal, bool super, bool paid)
    {
        availableShortcuts.Clear();
        availableShortcuts.Add(new ShortcutDefinition { IsBossRush = normal, IsSuperBossRush = super });
        m_selectedShortcutIndex = 0;
        m_bossRushValid = paid;
        m_isRotating = m_isDeparting = false;
    }
    public bool Paid { get { return m_bossRushValid; } }
    public void SetBossRushPaymentValid() { m_bossRushValid = true; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleRushTriggerEntered(SpeculativeRigidbody specRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)
    {
        if (!availableShortcuts[m_selectedShortcutIndex].IsBossRush || m_bossRushValid) return;
        npc.SendPlaymakerEvent("announceBossRush");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnElevatorTriggerEnter(SpeculativeRigidbody otherSpecRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)
    {
        departures++;
    }
    public void EnterPaymentZone() { HandleRushTriggerEntered(null, null, null); }
    public void EnterElevator()
    {
        OnElevatorTriggerEnter(new SpeculativeRigidbody { player = GameManager.Instance.PrimaryPlayer },
            new SpeculativeRigidbody(), new CollisionData());
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private bool IsClient, hosting, sessionStarted;
        private int mySlot, lobbyStage;
        private byte lobbyLoadMembers, lobbyMembers, lobbyFoyerMask, lobbyHoldMask;
        public static string lastMenuEnglish, lastMenuChinese;
        public void Role(bool client, bool active)
        {
            Instance = this;
            IsClient = client;
            hosting = !client;
            sessionStarted = active;
            mySlot = client ? 1 : 0;
            lobbyStage = 0;
            lobbyLoadMembers = 0;
            lobbyMembers = lobbyFoyerMask = 3;
            lobbyHoldMask = 0;
            TextBoxManager.Calls.Clear();
            lastMenuEnglish = lastMenuChinese = null;
        }
        public void Install(Harmony harmony) { InstallFoyerBossRushHooks(harmony); }
        private static string MenuText(string english, string chinese)
        {
            lastMenuEnglish = english;
            lastMenuChinese = chinese;
            return chinese;
        }
        private void ObserveFoyerSlot(int slot, out UnityEngine.Vector2 point, out bool connected)
        {
            point = new UnityEngine.Vector2(0f, 0f);
            connected = true;
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}

internal static class BossRushPaymentTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static ShortcutElevatorController Elevator(PaymentAccount account, bool normal, bool super, bool paid)
    {
        ShortcutElevatorController elevator = new ShortcutElevatorController();
        elevator.transform.position = new UnityEngine.Vector3(4f, 7f, -3f);
        elevator.Configure(normal, super, paid);
        elevator.npc = new PaymentNpc { account = account, elevator = elevator };
        return elevator;
    }
    public static int Main()
    {
        Harmony harmony = new Harmony("etgm.629.payment.clr.standins");
        EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
        installer.Install(harmony);
        MethodInfo trigger = typeof(ShortcutElevatorController).GetMethod("HandleRushTriggerEntered", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo departure = typeof(ShortcutElevatorController).GetMethod("OnElevatorTriggerEnter", BindingFlags.Instance | BindingFlags.NonPublic);
        Patches triggerPatches = Harmony.GetPatchInfo(trigger);
        Check(triggerPatches != null && triggerPatches.Prefixes.Any(patch => patch.PatchMethod.Name == "FoyerBossRushPaymentPrefix"),
            "real-product-installer-patches-payment-trigger-not-only-departure");
        Check(Harmony.GetPatchInfo(departure).Prefixes.Any(patch => patch.PatchMethod.Name == "FoyerBossRushPrefix"),
            "existing-departure-prefix-remains-installed");

        foreach (bool active in new[] { false, true })
        foreach (float metas in new[] { 0f, 2f, 3f, 8f })
        {
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.Role(true, active);
            PaymentAccount account = new PaymentAccount { metas = metas };
            ShortcutElevatorController elevator = Elevator(account, true, false, false);
            elevator.EnterPaymentZone();
            elevator.npc.AcceptCost();
            string suffix = (active ? "active-" : "foyer-before-session-") + metas;
            Check(elevator.npc.announcements == 0 && elevator.npc.quotes == 0,
                "client-payment-trigger-stops-before-native-quote-" + suffix);
            Check(account.metas == metas && account.deductions == 0 && account.flags == 0,
                "client-original-account-and-unlock-not-written-" + suffix);
            Check(!elevator.Paid && elevator.npc.activations == 0,
                "client-no-useless-local-payment-gate-" + suffix);
            Check(TextBoxManager.Calls.Count == 1
                && TextBoxManager.Calls[0].text == "Boss Rush由主机发起并支付，客机无需付款"
                && EtgMultiplayerPlugin.lastMenuEnglish == "Boss Rush is started and paid for by the host; clients do not need to pay."
                && EtgMultiplayerPlugin.lastMenuChinese == TextBoxManager.Calls[0].text
                && ReferenceEquals(TextBoxManager.Calls[0].anchor, elevator.transform)
                && TextBoxManager.Calls[0].position.x == elevator.transform.position.x
                && TextBoxManager.Calls[0].position.y == elevator.transform.position.y + 2f
                && TextBoxManager.Calls[0].position.z == elevator.transform.position.z
                && TextBoxManager.Calls[0].duration == 5f,
                "client-visible-info-box-original-text-anchor-offset-duration-" + suffix);
            elevator.EnterElevator();
            Check(elevator.departures == 0, "client-existing-no-local-departure-" + suffix);
        }

        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        host.Role(false, false);
        PaymentAccount hostAccount = new PaymentAccount { metas = 8f };
        ShortcutElevatorController hostElevator = Elevator(hostAccount, true, false, false);
        hostElevator.EnterPaymentZone();
        Check(hostElevator.npc.announcements == 1 && hostAccount.metas == 8f,
            "host-native-quote-remains-before-explicit-accept");
        hostElevator.npc.AcceptCost();
        Check(hostAccount.metas == 5f && hostAccount.deductions == 1 && hostElevator.Paid,
            "host-pays-original-modeled-three-to-own-local-gate");
        Check(TextBoxManager.Calls.Count == 0, "host-payment-does-not-open-client-refusal-ui");
        hostElevator.EnterPaymentZone();
        hostElevator.npc.AcceptCost();
        Check(hostAccount.metas == 5f && hostAccount.deductions == 1 && hostElevator.npc.announcements == 1,
            "already-paid-host-retains-original-no-second-quote");

        PaymentAccount poorAccount = new PaymentAccount { metas = 2f };
        ShortcutElevatorController poorElevator = Elevator(poorAccount, true, false, false);
        poorElevator.EnterPaymentZone();
        poorElevator.npc.AcceptCost();
        Check(poorAccount.metas == 2f && poorAccount.deductions == 0 && !poorElevator.Paid,
            "host-original-insufficient-meta-model-not-bypassed");
        PaymentAccount freeAccount = new PaymentAccount { metas = 0f };
        ShortcutElevatorController freeElevator = Elevator(freeAccount, true, false, false);
        freeElevator.npc.FirstFreeUnlock();
        freeElevator.EnterPaymentZone();
        Check(freeAccount.metas == 0f && freeAccount.deductions == 0 && freeAccount.flags == 1 && freeElevator.Paid,
            "original-first-free-unlock-path-is-outside-new-trigger-hook");

        EtgMultiplayerPlugin clientPlugin = new EtgMultiplayerPlugin();
        clientPlugin.Role(true, false);
        PaymentAccount clientAccount = new PaymentAccount { metas = 12f };
        ShortcutElevatorController clientElevator = Elevator(clientAccount, true, false, false);
        clientElevator.EnterPaymentZone();
        clientElevator.npc.AcceptCost();
        Check(clientAccount.metas == 12f && hostAccount.metas == 5f && !clientElevator.Paid && hostElevator.Paid,
            "client-refusal-neither-charges-host-nor-migrates-local-gate");
        foreach (bool super in new[] { false, true })
        {
            ShortcutElevatorController other = Elevator(clientAccount, false, super, false);
            int before = TextBoxManager.Calls.Count;
            other.EnterPaymentZone();
            Check(TextBoxManager.Calls.Count == before && other.npc.announcements == 0,
                super ? "super-selection-native-payment-trigger-remains-noop" : "ordinary-shortcut-native-payment-trigger-remains-noop");
        }
        ShortcutElevatorController paidClient = Elevator(clientAccount, true, false, true);
        int priorNotices = TextBoxManager.Calls.Count;
        paidClient.EnterPaymentZone();
        Check(paidClient.Paid && TextBoxManager.Calls.Count == priorNotices && paidClient.npc.announcements == 0,
            "already-paid-client-native-noop-preserved");

        GameManager.Instance.IsFoyer = false;
        ShortcutElevatorController outside = Elevator(clientAccount, true, false, false);
        outside.EnterPaymentZone();
        Check(outside.npc.announcements == 1 && TextBoxManager.Calls.Count == priorNotices,
            "nonfoyer-original-entry-not-intercepted");
        GameManager.Instance.IsFoyer = true;
        EtgMultiplayerPlugin.Instance = null;
        PaymentAccount offlineAccount = new PaymentAccount { metas = 3f };
        ShortcutElevatorController offline = Elevator(offlineAccount, true, false, false);
        offline.EnterPaymentZone();
        offline.npc.AcceptCost();
        Check(offlineAccount.metas == 0f && offline.Paid, "no-plugin-original-payment-remains-unchanged");

        Console.WriteLine("BOSS_RUSH_PAYMENT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
