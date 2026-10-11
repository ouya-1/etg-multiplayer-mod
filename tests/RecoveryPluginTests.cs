using System;
using EtgMultiplayer;

// Only native containers and unrelated plugin services are fixtures. The barrier,
// Tick, handshake probe, income probes and cancellation callbacks are product code.
namespace UnityEngine { }
public sealed partial class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public sealed partial class Consumables { public int Currency; }
public sealed partial class PlayerController
{
    public Consumables carriedConsumables = new Consumables();
#if COIN_PICKUP_TEST
    public UnityEngine.Vector2 CenterPosition;
#endif
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly RecoveryReadiness recoveryReadiness = new RecoveryReadiness();
        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), participantId = Guid.NewGuid();
        private Guid branch = Guid.NewGuid(), incomeBranchAuthority;
        private uint sessionEpoch = 7, localOriginBinding = 2;
        private bool hosting = true, sessionStarted = true;
        private bool IsClient { get { return !hosting; } }
        private int myFloor = 1, hostFloorCounter = 1, hostSeed = 456;
        private byte mySlot = 1;
        private float sinceLastRx, followLoadTimer = -1f;
        private bool clientRecoveryRequired, clientHostResumeRequired, pendingStartSeen;
        // The floor-specific suite executes this provider's native/layout implementation.
        private bool explicitFloorReady = true;
        private bool ExplicitFloorRecoveryReady() { return explicitFloorReady; }
        private object clientLoadingFloor;
        private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private bool incomeBaselineInstalled, liveCoinsInstalled;
        private long incomeBaselineCancels;
        private RecoveryBaseline incomeInstalledNamespace;
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly WalletApplication wallet = new WalletApplication();
        private WalletApplication LocalWallet() { return wallet; }
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private const int CoinBaselineTerminalSize = 9;
        private const byte AckInMemory = 0, AckDurable = 1, AckRecoverRequired = 2;
        private Guid incomeBaselineId;
        private bool incomeWalletRestored;
        private long incomeBaselineRelabels, incomePendingNotReady, incomeRecoverRequired, incomeAppliedDelta;
        private long incomeBaselineInstalls;
        private int acknowledgements, liveCoinApplies;
        private byte lastAckState;
        private void SendIncomeAck(ulong sequence, byte state) { acknowledgements++; lastAckState = state; }
#if !RECOVERY_LIVE_COINS || COIN_NAMESPACE_CONTROL_PLUGIN
        private bool ApplyLiveCoinBaseline(byte[] packet, int offset, int count) { liveCoinApplies++; return true; }
#endif
        private Guid CurrentBranchId() { return branch; }
        private Guid IncomeBranch() { return IsClient && incomeBranchAuthority != Guid.Empty ? incomeBranchAuthority : branch; }
        private static void LogBoth(string message) { }
        private static int failures, checks;
        private static void Check(bool ok, string label)
        {
            checks++; if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        }
        private void InstallIncomeFixture()
        {
            wallet.BranchId = IncomeBranch();
            incomeBaselineInstalled = liveCoinsInstalled = true;
            incomeInstalledNamespace = recoveryReadiness.Current;
        }
        private static void BaselineReadinessCases()
        {
            string[] names = { "session-stopped", "slot-unassigned", "manager-missing", "foyer",
                "level-loading", "pending-start", "follow-timer", "loading-descriptor",
                "player-missing", "consumables-missing" };
            Action<EtgMultiplayerPlugin>[] block = {
                p => p.sessionStarted = false,
                p => p.mySlot = 0,
                p => GameManager.Instance = null,
                p => GameManager.Instance.IsFoyer = true,
                p => GameManager.Instance.IsLoadingLevel = true,
                p => p.pendingStartSeen = true,
                p => p.followLoadTimer = 0f,
                p => p.clientLoadingFloor = new object(),
                p => GameManager.Instance.PrimaryPlayer = null,
                p => GameManager.Instance.PrimaryPlayer.carriedConsumables = null
            };
            string[] variants = { "zero", "nonzero", "restored" };
            for (int variant = 0; variant < variants.Length; variant++)
            {
                for (int index = 0; index < names.Length; index++)
                {
                    GameManager native = new GameManager();
                    GameManager.Instance = native;
                    PlayerController player = native.PrimaryPlayer;
                    Consumables consumables = player.carriedConsumables;
                    consumables.Currency = 83;
                    EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                    p.hosting = false;
                    Guid oldBranch = Guid.NewGuid(), authority = Guid.NewGuid();
                    p.wallet.Reset(p.participantId, oldBranch);
                    p.incomeWalletRestored = variant == 2;
                    if (variant == 2) p.wallet.AdoptBaseline(12, 91, Guid.NewGuid());
                    ulong oldCommit = p.wallet.InMemoryAppliedCommit;
                    long oldEarned = p.wallet.InMemoryAppliedEarned;
                    ulong commit = variant == 0 ? 0UL : 7UL;
                    long earned = variant == 0 ? 0L : 50L;
                    string label = variants[variant] + "-" + names[index];
                    block[index](p);
                    p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                    Check(!p.incomeBaselineInstalled && !p.liveCoinsInstalled
                        && p.acknowledgements == 0 && p.liveCoinApplies == 0
                        && p.incomePendingNotReady == 1
                        && p.wallet.BranchId == oldBranch
                        && p.wallet.InMemoryAppliedCommit == oldCommit
                        && p.wallet.InMemoryAppliedEarned == oldEarned
                        && consumables.Currency == 83,
                        label + "-defers-entire-install");

                    GameManager.Instance = native;
                    native.PrimaryPlayer = player; player.carriedConsumables = consumables;
                    native.IsFoyer = native.IsLoadingLevel = false;
                    p.sessionStarted = true; p.mySlot = 1; p.pendingStartSeen = false;
                    p.followLoadTimer = -1f; p.clientLoadingFloor = null;
                    p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                    p.TickRecoveryBarrier();
                    int expectedCurrency = variant == 1 ? 133 : 83;
                    Check(p.recoveryReadiness.GameplayAllowed && p.wallet.BranchId == authority
                        && p.wallet.InMemoryAppliedCommit == commit && p.wallet.InMemoryAppliedEarned == earned
                        && p.liveCoinApplies == 1 && p.acknowledgements == 1
                        && consumables.Currency == expectedCurrency,
                        label + "-retry-installs-once");
                    p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                    Check(consumables.Currency == expectedCurrency && p.liveCoinApplies == 2
                        && p.acknowledgements == 2 && p.recoveryReadiness.InstallsCompleted == 1,
                        label + "-duplicate-never-recredits");
                }
            }
        }
        public static int Main()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.BeginRecoveryBarrier("fixture-start", 1);
            host.TickRecoveryBarrier();
            Guid id = host.recoveryReadiness.Current.BaselineId;
            for (int i = 0; i < 1000; i++) host.TickRecoveryBarrier();
            Check(host.recoveryReadiness.GameplayAllowed && host.recoveryReadiness.InstallsCompleted == 1
                && host.recoveryReadiness.Current.BaselineId == id, "host-stable-ticks-no-reinstall");
            host.hostFloorCounter = 2; host.TickRecoveryBarrier();
            Check(host.recoveryReadiness.Current.Floor == 2 && host.recoveryReadiness.InstallsCancelled == 1,
                "host-floor-invalidates-once");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.hosting = false;
            client.incomeBranchAuthority = Guid.NewGuid();
            client.BeginRecoveryBarrier("fresh-client", 1);
            client.InstallIncomeFixture();
            client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.GameplayAllowed, "fresh-client-without-recovery-journal-can-ready");
            Check(client.incomeBaselineCancels == 0, "fresh-install-is-not-cancelled-by-tick");
            client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.GameplayAllowed && client.recoveryReadiness.InstallsCompleted == 1,
                "client-stable-tick-keeps-authoritative-income-branch");
            RecoveryBaseline old = client.recoveryReadiness.Current;
            client.myFloor = 2; client.TickRecoveryBarrier();
            Check(!client.recoveryReadiness.GameplayAllowed && !client.IncomeDomainReady("income", old),
                "floor-change-rejects-old-income");
            client.InstallIncomeFixture(); client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.GameplayAllowed, "new-floor-domains-complete");
            client.localOriginBinding++;
            client.BeginRecoveryBarrier("reconnected-binding", 2);
            Check(!client.recoveryReadiness.GameplayAllowed && !client.incomeBaselineInstalled,
                "same-wire-reconnect-revokes-old-install");
            client.clientRecoveryRequired = true; client.clientRecoveryCompletedEpoch = client.sessionEpoch;
            client.InstallIncomeFixture(); client.TickRecoveryBarrier();
            Check(!client.recoveryReadiness.GameplayAllowed, "old-completed-epoch-cannot-bypass-pending-recovery");
            client.clientRecoveryRequired = false; client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.GameplayAllowed, "recovery-completion-unblocks");
            client.incomeBaselineInstalled = false;
            Check(!client.IncomeApplicationReady(), "incremental-income-still-needs-baseline");

            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin fresh = new EtgMultiplayerPlugin(); fresh.hosting = false;
            fresh.BeginRecoveryBarrier("fresh", 1);
            Guid authority = Guid.NewGuid();
            fresh.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            fresh.TickRecoveryBarrier();
            Check(fresh.recoveryReadiness.GameplayAllowed && fresh.wallet.InMemoryAppliedEarned == 50
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 50,
                "actual-first-nonzero-income-baseline-credits-once-and-readies");
            fresh.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 50,
                "actual-duplicate-baseline-does-not-credit");
            fresh.InstallIncomeBaseline(6, 40, 0, new byte[0], 0, 0, 0, 0, authority);
            fresh.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(fresh.wallet.InMemoryAppliedCommit == 7 && fresh.wallet.InMemoryAppliedEarned == 50
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 50,
                "reordered-baseline-cannot-rewind-and-recredit-wallet");
            fresh.InstallIncomeBaseline(7, 60, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(fresh.wallet.InMemoryAppliedEarned == 50
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 50,
                "conflicting-baseline-cannot-relabel-native-wallet");
            Check(fresh.lastAckState == AckRecoverRequired, "conflicting-baseline-requests-recovery");
            fresh.wallet.DurableAppliedCommit = 5;
            fresh.InstallIncomeBaseline(6, 40, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(fresh.lastAckState == AckInMemory, "stale-baseline-does-not-overclaim-durability");
            fresh.wallet.DurableAppliedCommit = 7;
            fresh.InstallIncomeBaseline(6, 40, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(fresh.lastAckState == AckDurable, "stale-baseline-covered-by-journal-is-durable");
            Check(!fresh.IncomeDomainReady("unregistered-domain", fresh.recoveryReadiness.Current),
                "unknown-income-domain-fails-closed");

            GameManager.Instance = new GameManager(); GameManager.Instance.IsLoadingLevel = true;
            EtgMultiplayerPlugin loading = new EtgMultiplayerPlugin(); loading.hosting = false;
            loading.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            Check(!loading.incomeBaselineInstalled && loading.acknowledgements == 0
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 0, "loading-defers-real-baseline");
            GameManager.Instance.IsLoadingLevel = false;
            loading.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            loading.TickRecoveryBarrier();
            Check(loading.recoveryReadiness.GameplayAllowed
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 50, "loading-retry-installs-once");

            GameManager.Instance = new GameManager(); GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 83;
            EtgMultiplayerPlugin restored = new EtgMultiplayerPlugin(); restored.hosting = false;
            restored.wallet.Reset(restored.participantId, Guid.NewGuid());
            restored.incomeWalletRestored = true;
            restored.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            restored.TickRecoveryBarrier();
            Check(restored.recoveryReadiness.GameplayAllowed && restored.wallet.InMemoryAppliedEarned == 50
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 83,
                "restored-wallet-exception-adopts-without-recredit");
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin waitingFloor = new EtgMultiplayerPlugin();
            waitingFloor.hosting = false; waitingFloor.explicitFloorReady = false;
            waitingFloor.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, authority);
            waitingFloor.TickRecoveryBarrier();
            Check(!waitingFloor.recoveryReadiness.GameplayAllowed,
                "installed-income-cannot-bypass-floor-provider");
            waitingFloor.explicitFloorReady = true;
            waitingFloor.TickRecoveryBarrier();
            Check(waitingFloor.recoveryReadiness.GameplayAllowed,
                "floor-provider-completion-unblocks-same-install");
            BaselineReadinessCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
