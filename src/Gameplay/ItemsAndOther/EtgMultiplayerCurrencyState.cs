using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerCurrencyState
    {
        internal int coinClaimLogBurst;
        internal float coinClaimLogNextAt;

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.WorldCoin> worldCoins =
            new Dictionary<uint, EtgMultiplayerPlugin.WorldCoin>();
        internal readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.AnnouncedCoin> announcedCoins =
            new Dictionary<uint, EtgMultiplayerPlugin.AnnouncedCoin>();
        internal readonly Queue<uint> pendingAnnounceSendQueue = new Queue<uint>();
        internal readonly List<uint> coinAnnounceScratchKeys = new List<uint>();
        internal readonly List<uint> coinAnnounceDeadKeys = new List<uint>();
        internal readonly HashSet<int> rejectedCoinObjects = new HashSet<int>();
        internal readonly List<EtgMultiplayerPlugin.RejectedCoinRef> rejectedCoinRefs =
            new List<EtgMultiplayerPlugin.RejectedCoinRef>();
        internal uint minUnadoptedCoinToken;
        internal int coinAnnounceRetryCursor;
        internal float coinAnnounceLastWakeAt = -10f;
        internal float rejectedCoinPruneAt;
        internal readonly Dictionary<Guid, EtgMultiplayerPlugin.AnnounceWindow> announceWindows =
            new Dictionary<Guid, EtgMultiplayerPlugin.AnnounceWindow>();
        internal readonly List<uint> announcePruneScratch = new List<uint>();
        internal readonly List<Guid> announceBucketPruneScratch = new List<Guid>();
        internal readonly Dictionary<ulong, EtgMultiplayerPlugin.PendingIncomeCommit> pendingIncomeCommits =
            new Dictionary<ulong, EtgMultiplayerPlugin.PendingIncomeCommit>();
        internal readonly Dictionary<uint, CoinClaimTransaction> clientClaims =
            new Dictionary<uint, CoinClaimTransaction>();

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.MetaClaimResend> metaClaimResends =
            new Dictionary<uint, EtgMultiplayerPlugin.MetaClaimResend>();
        // 客户端（含主机本端）当前层已独立拾取过的元货币 ID：防止重发或基线重放重新刷出副本。
        internal readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.CoinRemoveResend> coinRemoveResends =
            new Dictionary<uint, EtgMultiplayerPlugin.CoinRemoveResend>();
        internal long coinRemoveResendsSent;

        // V-5①g：**纯本地扣款**（商店）不经任何网络事务，因此也不会触发恢复日志写入 —— 若此时断线，
        // 重连会恢复到扣款前的余额（实测 `same-floor`：25 → 37，凭空多钱）。这里记住"上次落盘时的本地
        // 钱包值"，一变就标脏，由恢复日志定时保存。
        internal int clientWalletPersistValue = int.MinValue;
        internal long walletPersistAfterLocalChange;

        internal long metaClaimResendsSent;
        internal long metaClaimsSettled;
        internal long metaClaimsStarved;
        internal readonly List<EtgMultiplayerPlugin.CoinFlight> coinFlights = new List<EtgMultiplayerPlugin.CoinFlight>();
        internal readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();

        // R3 income authority.  `incomeLedger` is the host's monotonic commit
        // source; `incomeWallets` holds this process's own wallet (and, on the
        // host, one authoritative mirror per authorized participant so a
        // reconnect can be told the watermark it really has).
        internal readonly IncomeLedger incomeLedger = new IncomeLedger();
        internal readonly Dictionary<Guid, WalletApplication> incomeWallets =
            new Dictionary<Guid, WalletApplication>();
        internal readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        internal readonly CoinClaimRegistry coinClaims = new CoinClaimRegistry();

        internal readonly EtgMultiplayerPlugin.HostRecentTeamMint[] hostRecentTeamMints =
            new EtgMultiplayerPlugin.HostRecentTeamMint[EtgMultiplayerPlugin.HostRecentTeamMintCapacity];
        internal int hostRecentTeamMintCursor;
        internal readonly HashSet<int> personalSpawnedCoinIds = new HashSet<int>();
        internal int hostDeferredPersonalCurrency;
        internal float lastCoinSoundAt = -10f;
        internal float lastCoinBloopAt = -10f;

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.PendingPersonalCoinCredit> pendingPersonalCoinCredits =
            new Dictionary<uint, EtgMultiplayerPlugin.PendingPersonalCoinCredit>();
        internal readonly PersonalCoinCreditDedup personalCoinCreditDedup = new PersonalCoinCreditDedup();
        internal uint nextPersonalCoinSeq;
        internal long personalCoinsRegistered;
        internal long personalCoinsReturned;
        internal long personalCoinsCreditsApplied;
        internal long coinAnnounceTeamFolds;

        internal uint nextCoinId = 1;
        internal uint nextCoinAnnounceToken = 1;
        internal uint nextCoinClaimId = 1;

        internal ulong localCoinSourceEventId = 1UL;
        internal Guid incomeBaselineId = Guid.Empty;
        // The income branch is a *host-published* namespace, not a per-process
        // derivation: every grant, ACK and baseline names this branch, and a
        // commit from anything else is refused.  A client learns it from the
        // baseline install; until then it has none and asks for one.
        internal Guid incomeBranchAuthority = Guid.Empty;
        // True when this wallet was restored from a journal/checkpoint (its
        // native currency already contains the snapshot's income), false for a
        // fresh participant, which the baseline credits the team cumulative of.
        internal bool incomeWalletRestored;
        internal bool incomeBaselineInstalled;
        internal bool incomePersistPending;
        internal bool incomePersistInFlight;
        internal int incomePersistAttempts;
        internal float incomePersistAt;
        internal RecoveryFileWriter.Write incomeRecoveryWrite;
        internal byte[] writingIncomePayload, failedIncomeJournalBytes;
        internal string failedIncomeJournalPath;
        internal Guid failedIncomeJournalBranch;
        internal WalletApplication writingIncomeWallet;
        internal Guid writingIncomeBranch;
        internal ulong writingIncomeCommit;
        internal long writingIncomeCumulative;
        internal ulong persistCommitSeq;
        internal long persistCumulative;
        internal float coinBaselineRequestAt;
        internal float coinSnapshotAt;
        internal float coinExpiryScanAt;
        internal float coinSpawnResendAt;
        internal uint coinSpawnResendAfter;
        internal readonly List<uint> coinSpawnResendIds = new List<uint>();
        internal long coinSpawnsObserved;

        internal long coinObserveEntryLog;
        // Counts replica creation failures, coin-id exhaustion, and worldCoins/terminal capacity holds;
        // this includes recoverable announce backoff, not only missing coin sources.
        internal long coinSourceMisses;
        internal long coinCollectRejects;
        internal long coinAnnounceDuplicates;
        internal long coinAnnounceConflicts;
        internal long coinAnnounceAssetMisses;
        internal long coinAnnounceValueMismatches;
        internal long coinAnnounceRejects;
        internal long coinAnnounceStarved;
        internal long coinAnnounceRetries;
        internal long coinAnnounceCapacityRejects;
        internal long coinAnnouncePersonalExpired;
        internal long coinAnnounceVanished;
        internal long coinAnnounceInvalid;
        internal long coinAnnounceBelowCut;
        internal float coinAnnounceBelowCutLogAt = -10f;
        internal long coinAnnouncePressureWarnings;
        internal long coinTerminalStaleRejects;
        internal long coinTerminalCapacityHolds;
        internal long coinClaimRetries;
        internal long coinClaimDuplicatesAnswered;
        internal long coinClaimRejects;
        internal long coinClaimStarved;
        // P2-6 (H5): claims whose coin was already gone/terminal when they arrived.  Each now
        // gets a terminal answer (Rejected) so the claimant's transaction ends instead of
        // starving; before this the host returned silently and the claim was never answered.
        internal long coinClaimTerminalRejects;
        // P0-3: answers whose coin did not match the transaction; each one terminates its
        // transaction instead of retrying forever.
        internal long coinClaimMismatched;
        internal long coinClaimStalePoseAccepts;
        internal long coinClaimsReceived;
        // #239 R2: final "the coin is gone" answers (host: claims answered that way;
        // client: replicas retired because of one).
        internal long coinClaimGoneRejects;
        // #239 R1: coins that had been refused before the live pose let the claim
        // land; the first few print the before/after distance evidence.
        internal long coinClaimLateAccepts;
        // #239 plan v5 §2 AC2/A-G2: the accepted-claim distance the host actually produced, plus a
        // ring of the last 32 so the evidence is readable without a second native run.  Read-only
        // counters: they never decide anything (the 4-unit check is unchanged).
        internal readonly float[] coinClaimAcceptDistances = new float[32];
        internal int coinClaimAcceptRing;
        internal long coinClaimAcceptCount;
        internal float coinClaimAcceptDistanceMax = -1f;
        internal float coinClaimAcceptDistanceLast = -1f;
        internal long coinSpawnResends;
        internal long incomeCoveredDuplicates;
        internal long incomeProtocolErrors;
        internal long incomeStaleBranchRejects;
        internal long incomeRecoverRequired;
        internal long incomePendingNotReady;
        internal long incomeAppliedCommits;
        internal long incomeAppliedDelta;
        internal long incomePersistWrites;
        internal long incomePersistFailures;
        internal long incomeAcksSent;
        internal long incomeAcksDurable;
        internal long incomeAcksRejected;
        internal long incomeDeliveriesRetired;
        internal long incomeDeliveriesAbandoned;
        internal long incomeBaselineInstalls;
        internal long incomeBaselineRelabels;
        internal long incomeJournalLagging;
        internal long incomeBaselineRequestsServed;
        internal long liveBaselineInstalls;
        internal long liveBaselineCoins;

        internal long metaCoinsRegistered;
        internal long metaReplicasMade;
        internal long metaCoinClaimsServed;
        internal long metaCoinClaimsSent;
        internal long metaCoinsCollectedNative;
        internal long metaGhostTouches;
        internal long metaCoinErrors;

        internal bool liveCoinsInstalled = true;
        internal RecoveryBaseline incomeInstalledNamespace;
        internal long incomeBaselineCancels;
    }
}
