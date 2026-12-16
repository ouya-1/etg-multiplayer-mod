using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    // R3 currency (plan 6.2-6.6): one host-authoritative cumulative income commit
    // per real collection, per-participant wallets with a two-layer watermark, a
    // per-receiver durable acknowledgement, a claim transaction whose answer is
    // recorded, and a coin terminal ledger no late spawn can revive.
    //
    // What changed from the shipped C implementation:
    //   * income is a cumulative commit (`commitSeq` + `cumulativeEarned`) applied
    //     through the same function for a grant and for a snapshot, so a covered
    //     commit can never credit twice (the old per-grant amount + bounded grant
    //     id set did exactly that at the boundary);
    //   * the wallet watermark is two-layer: what the native wallet reflects
    //     (in memory) and what the journal file covers (durable).  An ACK reports
    //     the durable one, so it can never lead the file;
    //   * an acknowledgement names its receiver (participant + incarnation) and
    //     its branch, so one member's ACK no longer retires another's delivery and
    //     a disconnect is not an acknowledgement;
    //   * a claim carries a `claimId`; the host records the answer and replays it
    //     for a duplicate instead of granting twice or staying silent.  The
    //     "restore local income after 10s" fallback is gone;
    //   * a coin's origin is a host-verified `(sourceEventId, ordinal)` pair, and a
    //     coin announced by a client is minted for the host's own value of that
    //     pickup, never for the value the client reported;
    //   * `Grounded -> Collected | Expired` is first-wins and is compacted only
    //     behind a baseline cut.
    //
    // Message shapes (inner payloads, protocol 19; the 6B header is
    // Magic+type+revision, so fields start at offset 6):
    //   MsgCoinSpawn    host->all    floor: coinId u32 | pickupId u16 | amount u16 | x f32 | y f32 | revision u32 | sourceEventId u64 | ordinal u32 (38B)
    //   MsgCoinClaim    client->host floor: coinId u32 | claimId u32 | x f32 | y f32 (22B)
    //   MsgCoinAnnounce client->host floor: token u32 | pickupId u16 | amount u16 | x f32 | y f32 | sourceEventId u64 | ordinal u32 (34B)
    //   MsgCoinResult   host->client floor: claimId u32 | coinId u32 | outcome u8 | revision u32 | amount u16 | commitSeq u64 | cumulative i64 (37B)
    //                   outcome: 1 Accepted | 2 Rejected (retryable) | 3 Expired | 4 Duplicate |
    //                            5 RejectedGone (final: the host has no such coin; #239 R2)
    //   MsgCoinGrant    host->all    run  : branch 16B | commitSeq u64 | cumulative i64 | coinId u32 | contentHash u32 | amount u16 | collectorSlot u8 | sourceEventId u64 | ordinal u32 | terminalRevision u32 (65B)
    //   MsgCoinGrantAck client->host run  : branch 16B | commitSeq u64 | durableCommit u64 | durableEarned i64 | walletRevision u32 | state u8 (51B)
    //   MsgCoinAdopt    host->client floor: token u32 | coinId u32 | revision u32 (22B; coinId 0: revision=0 permanent rejection, revision=1 recoverable backoff)
    //   MsgCoinRemove   host->all    floor: coinId u32 | reason u8 | revision u32 (15B)
    //   MsgCoinLedger   host->all    run  : branch 16B | commitSeq u64 | cumulative i64 | contentHash u32 | coinId u32 | amount u16 | collectorSlot u8 | sourceEventId u64 | ordinal u32 (61B)
    //   MsgCoinBaseline host->all    run  : branch 16B | commitSeq u64 | cumulative i64 | cutRevision u32 | terminalCount u16 | [coinId u32, revision u32, state u8] | coinCount u16 | [coinId u32, pickupId u16, amount u16, x f32, y f32, revision u32, sourceEventId u64, ordinal u32, floor u16]
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgCoinSpawn = 0x40;
        private const byte MsgCoinClaim = 0x41;
        private const byte MsgCoinGrant = 0x42;
        private const byte MsgCoinRemove = 0x43;
        private const byte MsgCoinGrantAck = 0x44;
        private const byte MsgCoinLedger = 0x45;
        private const byte MsgCoinAnnounce = 0x46;
        private const byte MsgCoinAdopt = 0x47;
        // 0x4A/0x4B are the first ids free after the coin block: 0x48/0x49 are
        // the G-batch goop messages, and a collision here would be a silently
        // misrouted payload.
        private const byte MsgCoinResult = 0x4A;
        private const byte MsgCoinBaseline = 0x4B;

        // Exact sizes, derived from the field lists above: no padding, because
        // IsCompletePacket validates the length exactly and a declared size
        // larger than the fields would silently accept trailing garbage.
        private const int CoinSpawnPacketSize = 38;
        private const int CoinClaimPacketSize = 22;
        private const int CoinGrantPacketSize = 65;
        private const int CoinRemovePacketSize = 15;
        private const int CoinGrantAckPacketSize = 51;
        private const int CoinLedgerPacketSize = 65;
        private const int CoinAnnouncePacketSize = 38;
        private const int CoinAdoptPacketSize = 22;
        private const int CoinResultPacketSize = 37;
        private const int CoinBaselineTerminalSize = 9;
        private const int CoinBaselineCoinSize = 36;

        private const byte CoinPhaseGrounded = 1;
        private const byte CoinPhaseCollected = 3;
        private const byte CoinPhaseExpired = 4;

        // ACK states (plan 6.3/6.4): what the receiver reports back.
        private const byte AckInMemory = 0;        // applied to the native wallet, not yet in the file
        private const byte AckDurable = 1;         // the journal covers this commit
        private const byte AckRecoverRequired = 2; // this receiver's watermark is inconsistent
        private const byte AckNeedBaseline = 3;    // nothing installed yet: send the baseline

        // Claim validation: the toucher must really be at the coin.  4 units
        // covers the debris bounce drift around the registered spawn position.
        private const float CoinClaimMaxDistanceSq = 16f;
        // How old the authoritative pose sample may be before the claim's own
        // position is allowed to decide the distance check.  The pose stream is
        // unreliable, so with 10% loss the host's sample for a running player is
        // regularly most of a second old - a legitimate touch was rejected at
        // distance 8.6 that way (preserved FAIL, bad150 T05-02).
        private const float CoinClaimPoseFreshSeconds = 0.35f;
        private const float CoinClaimRetrySeconds = 0.35f;
        private const int CoinClaimAttemptBudget = 40;
        private const float CoinClaimSlowRetrySeconds = 2.5f;
        private const float CoinRejectedTouchRetrySeconds = 1f;
        private int coinClaimLogBurst;
        private float coinClaimLogNextAt;
        private const float CoinAnnounceRetrySeconds = 1f;
        private const float CoinBaselineRequestSeconds = 2f;
        private const float CoinExpiryScanSeconds = 0.5f;
        // Grounded, unclaimed coins are re-broadcast while they are young: a
        // spawn datagram is single-shot, so one lost packet left a client without
        // the coin for good (preserved FAIL: the death reward never reached C at
        // total value 10 under bad150).
        private const float CoinSpawnResendSeconds = 0.6f;
        private const float CoinSpawnResendWindowSeconds = 20f;
        private const int CoinSpawnResendBudget = 32;
        private const float CoinFlightSeconds = 0.3f;
        // 重播位姿的死区：小于这个距离不移动副本，避免 0.6s 一次的小抖动。
        private const float CoinWirePoseDeadZone = 0.25f;
        private const float CoinWirePoseDeadZoneSq = CoinWirePoseDeadZone * CoinWirePoseDeadZone;
        private const float CoinSnapshotSeconds = 5f;
        private const int CoinDeliveryAttemptBudget = 120;
        private const float CoinDeliverySlowRetrySeconds = 3f;
        private const float IncomePersistRetrySeconds = 1.5f;
        private const int IncomePersistMaxAttempts = 40;
        private const int MaxActiveAnnounceWindow = 16384;
        private const int CoinAnnounceRetryBudgetPerFrame = 16;
        private const int CoinAnnounceNewBudgetPerFrame = 24;
        private const int CoinAnnounceTotalBudgetPerFrame = 24;
        private const float CoinAnnounceWakeThrottleSeconds = 0.5f;
        private const float CoinAnnounceInactiveGraceSeconds = 3.0f;
        private const float RejectedCoinPruneSeconds = 1.0f;

        // Recovery file kind for the income journal (R3 format 3): a tiny
        // crash-safe record that carries only the durable watermark, so the
        // journal is not confused with the inventory journal or the checkpoint.
        private const byte RecoveryKindIncome = 3;

        private sealed class WorldCoin
        {
            public uint coinId;
            public ushort pickupObjectId; // Catalog wire ID, including across retries and namespace rollover.
            public int amount;
            public Vector2 position;
            public int floor;
            public byte phase;
            public byte collectorSlot;
            public float claimRetryAt;
            // #239 R2: claims this COIN opened on this client, counted across
            // transactions.  `CoinClaimAttemptBudget` used to bound only one open
            // transaction, and every refusal ends its transaction, so a host that
            // refused each touch restarted the budget at one forever.
            public int claimAttempts;
            public bool claimStarved;
            // Host side: claims refused for this coin (the `attempts=` field of the
            // reject line) and the one-shot evidence line for a coin that starts
            // being accepted after it had been refused.
            public int claimRejects;
            // #239 plan v5 §4 A: which slot's authoritative pose this coin is being attracted to
            // (-1 = native magnet owns it).  Written by the attract postfix, validated by
            // TickCoinAttract so a departed peer cannot leave the coin frozen forever.
            public int attractSlot = -1;
            public float attractSince;
            // Local-only recovery; never serialized or used to authorize a claim.
            public float remoteAttractUntil;
            public bool remoteAttractReleased;
            public float poseRepairUntil;
            public uint revision;
            public ulong sourceEventId;
            public uint ordinal;
            // 局外货币（元货币/Hege 点数币）标记：世界实体照常共享，收入账本一律跳过。
            public bool isMeta;
            // Per-player personal meta coin: true once THIS process has collected its own local copy.
            public bool localCollectedMeta;
            // Personal wallet-spilled coin (e.g., BankBagItem / SpawnCurrencyManual): synced for
            // teammates to see and even help rescue, but value returns STRICTLY to this owner slot
            // instead of entering the team income ledger. -1 = normal shared coin.
            public int personalOwnerSlot = -1;
            public float personalExpiresAt;
            public float personalElapsed;
            public float personalLifespan;
            public bool personalLocalNative;
            public bool personalMoverDisabled;
            public CurrencyPickup pickup; // this process's display copy
            public PickupMover cachedMover;
            public DebrisObject cachedDebris;
            public Renderer cachedRenderer;
            public tk2dBaseSprite cachedSprite;
            public int instanceId;
            public bool announced;      // this process asked the host to mint it
            public Guid announcedBy;    // host: which participant announced it
            public uint announceToken;  // host: the token that announced it
            public float spawnedAt;     // host local time, for the resend window
        }

        private sealed class CoinFlight
        {
            public WorldCoin coin;
            public Vector2 from;
            public float start;
            public byte collectorSlot;
        }

        // Host side: one published commit and its per-receiver delivery state.
        private sealed class PendingIncomeCommit
        {
            public ulong commitSeq;
            public long cumulativeEarned;
            public uint coinId;
            public byte[] packet;
            public float created;
            public readonly List<PendingIncomeDelivery> deliveries = new List<PendingIncomeDelivery>();
        }

        private sealed class AnnouncedCoin
        {
            public CurrencyPickup pickup;
            public uint token;
            public ulong sourceEventId;
            public uint ordinal;
            public ushort pickupObjectId; // Catalog wire ID, including across retries and namespace rollover.
            public int amount;
            public float nextAttemptAt;
            public float inactiveSince;
            public int attempts;
            public bool starved;
            public bool initialSendPending;
            public int personalOwnerSlot = -1;
            public uint adoptedCoinId, adoptedRevision;
        }

        private struct RejectedCoinRef
        {
            public int instanceId;
            public CurrencyPickup pickup;
        }

        private struct AnnounceReceipt
        {
            public uint CoinId;          // 0 = permanently rejected
            public uint Revision;
            public ulong SourceEventId;
            public uint Ordinal;
            public ushort PickupObjectId;
            public ushort ClientAmount;
            public byte State;           // 1 = Accepted, 2 = Rejected
        }

        private sealed class AnnounceWindow
        {
            public Guid Incarnation;
            public int Floor;
            public uint ConfirmedCut;
            public bool HasConfirmedCut;
            public int LastPressureThreshold;
            public readonly Dictionary<uint, AnnounceReceipt> Active = new Dictionary<uint, AnnounceReceipt>();
            public readonly Queue<uint> InsertOrder = new Queue<uint>();

            public void ResetFor(Guid incarnation, int floor)
            {
                Incarnation = incarnation;
                Floor = floor;
                ConfirmedCut = 0u;
                HasConfirmedCut = false;
                LastPressureThreshold = 0;
                Active.Clear();
                InsertOrder.Clear();
            }
        }

        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        private readonly Dictionary<uint, AnnouncedCoin> announcedCoins = new Dictionary<uint, AnnouncedCoin>();
        private readonly Queue<uint> pendingAnnounceSendQueue = new Queue<uint>();
        private readonly List<uint> coinAnnounceScratchKeys = new List<uint>();
        private readonly List<uint> coinAnnounceDeadKeys = new List<uint>();
        private readonly HashSet<int> rejectedCoinObjects = new HashSet<int>();
        private readonly List<RejectedCoinRef> rejectedCoinRefs = new List<RejectedCoinRef>();
        private uint minUnadoptedCoinToken;
        private int coinAnnounceRetryCursor;
        private float coinAnnounceLastWakeAt = -10f;
        private float rejectedCoinPruneAt;
        private readonly Dictionary<Guid, AnnounceWindow> announceWindows = new Dictionary<Guid, AnnounceWindow>();
        private readonly List<uint> announcePruneScratch = new List<uint>();
        private readonly List<Guid> announceBucketPruneScratch = new List<Guid>();
        private readonly Dictionary<ulong, PendingIncomeCommit> pendingIncomeCommits =
            new Dictionary<ulong, PendingIncomeCommit>();
        private readonly Dictionary<uint, CoinClaimTransaction> clientClaims =
            new Dictionary<uint, CoinClaimTransaction>();

        // V-4②（弱网复现）：元货币（霸权币）的 claim 以前是**单发**（`OnNativeMetaPickup` 客户端分支），
        // 丢了就永远不补；而主机侧"对象已消失"扫描**看不到任何信号**（客户端拾取不会销毁主机上的对象），
        // 于是那枚币在其它三端永久残留（20% 丢包实测：B 捡到、A/C/D 三端超时）。
        // 这里给元货币 claim 一条**只重发、不结算**的通道：本机档案已由原生拾取结算，
        // 重发只为让主机撤掉世界实体；**收敛判据必须是"主机的 remove 到达"（terminal）**，
        // 不能用 `pickup == null` —— 客户端本地实体在拾取瞬间就消失了。
        private sealed class MetaClaimResend
        {
            public uint claimId = 0u;
            public Vector2 at = default(Vector2);
            public float nextAttemptAt;
            public int attempts;
            public bool starved;
        }

        private readonly Dictionary<uint, MetaClaimResend> metaClaimResends =
            new Dictionary<uint, MetaClaimResend>();
        // 客户端（含主机本端）当前层已独立拾取过的元货币 ID：防止重发或基线重放重新刷出副本。
        private readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();
        // V-4②（后半）：主机的 remove **广播本身**也是单发的 —— claim 到了、主机也撤了实体，
        // 但丢包时没收到的那一端会永久保留实体（20% 实测：四端各自仍超时）。这里给主机的
        // remove 一条**有界重发**：登记后按 0.6s 节奏重播 2.4s（≈4 次），随后撤登记。
        private sealed class CoinRemoveResend
        {
            public byte[] packet;
            public float nextAt;
            public float until;
            public int sends;
        }

        private readonly Dictionary<uint, CoinRemoveResend> coinRemoveResends =
            new Dictionary<uint, CoinRemoveResend>();
        private const float CoinRemoveResendSeconds = 2.4f;
        private long coinRemoveResendsSent;

        // V-5①g：**纯本地扣款**（商店）不经任何网络事务，因此也不会触发恢复日志写入 —— 若此时断线，
        // 重连会恢复到扣款前的余额（实测 `same-floor`：25 → 37，凭空多钱）。这里记住"上次落盘时的本地
        // 钱包值"，一变就标脏，由恢复日志定时保存。
        private int clientWalletPersistValue = int.MinValue;
        private long walletPersistAfterLocalChange;

        // 主机撤实体后的统一出口：广播一次 + 登记有界重发（丢包兜底）。
        private void HostAnnounceCoinRemoval(uint coinId)
        {
            CoinRemoveResend resend;
            if (coinRemoveResends.TryGetValue(coinId, out resend))
            {
                BroadcastWorldPacket(resend.packet);
                return;
            }
            byte terminalState;
            uint revision;
            if (!coinTerminals.TryGet(coinId, out terminalState, out revision)
                || terminalState == CoinTerminalState.Grounded) return;
            byte[] packet = BuildCoinRemove(coinId, revision, terminalState);
            BroadcastWorldPacket(packet);
            float now = Time.unscaledTime;
            resend = new CoinRemoveResend();
            resend.packet = packet;
            resend.nextAt = now + CoinSpawnResendSeconds;
            resend.until = now + CoinRemoveResendSeconds;
            resend.sends = 1;
            coinRemoveResends[coinId] = resend;
        }
        private long metaClaimResendsSent;
        private long metaClaimsSettled;
        private long metaClaimsStarved;
        private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();
        private readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();

        // R3 income authority.  `incomeLedger` is the host's monotonic commit
        // source; `incomeWallets` holds this process's own wallet (and, on the
        // host, one authoritative mirror per authorized participant so a
        // reconnect can be told the watermark it really has).
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly Dictionary<Guid, WalletApplication> incomeWallets =
            new Dictionary<Guid, WalletApplication>();
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private readonly CoinClaimRegistry coinClaims = new CoinClaimRegistry();

        private sealed class PendingPersonalCoinCredit
        {
            public Guid branch;
            public uint coinId;
            public uint revision;
            public int ownerSlot;
            public byte collectorSlot;
            public Guid ownerParticipantId;
            public int amount;
            public byte[] packet;
            public float nextRetryAt;
            public int attempts;
        }

        private struct HostRecentTeamMint
        {
            public uint coinId;
            public uint revision;
            public int floor;
            public ushort pickupObjectId;
            public int amount;
            public Vector2 position;
            public float time;
            public uint foldedSlotMask;
        }

        private const int HostRecentTeamMintCapacity = 64;
        private const float HostTeamFoldWindowSeconds = 0.6f;
        private const float HostTeamFoldDistSq = 6.25f; // 2.5u^2
        private const float CoinMagnetMaxDistanceSq = 81f; // 9u^2
        private const float CoinAudioThrottleSeconds = 0.05f;
        private const float CoinBloopThrottleSeconds = 0.12f;

        private readonly HostRecentTeamMint[] hostRecentTeamMints = new HostRecentTeamMint[HostRecentTeamMintCapacity];
        private int hostRecentTeamMintCursor;
        private readonly HashSet<int> personalSpawnedCoinIds = new HashSet<int>();
        private int hostDeferredPersonalCurrency;
        private float lastCoinSoundAt = -10f;
        private float lastCoinBloopAt = -10f;

        private readonly Dictionary<uint, PendingPersonalCoinCredit> pendingPersonalCoinCredits =
            new Dictionary<uint, PendingPersonalCoinCredit>();
        private readonly PersonalCoinCreditDedup personalCoinCreditDedup = new PersonalCoinCreditDedup();
        private uint nextPersonalCoinSeq;
        private long personalCoinsRegistered;
        private long personalCoinsReturned;
        private long personalCoinsCreditsApplied;
        private long coinAnnounceTeamFolds;

        private uint nextCoinId = 1;
        private uint nextCoinAnnounceToken = 1;
        private uint nextCoinClaimId = 1;
        // P0-3: claim ids must be unique across participants sharing one host, not just
        // within one process.  Two clients that both counted 1,2,3... collided on the
        // host's single-uint claim registry, so an answer meant for one was delivered to
        // the other, which ignored it and retried forever (measured: 31/8447 successes,
        // one colliding pair repeated 472 times).  The id therefore carries the local
        // slot in its high byte: slot 0 uses [0,2^24), slot 1 [2^24,2^25), etc.  The wire
        // field stays a single uint, and no two slots can ever produce the same id.
        // 常量与算术都在 `CoinClaimIdNamespace`（`EtgMultiplayerIncome.cs`）—— 那份源码在
        // R3 契约门的链接集合里，离线夹具因此能直接断言"不同 slot 永不碰撞"。

        // P0-3: the id the claim carries on the wire.  The slot prefix makes two clients
        // that independently counted to the same number impossible to confuse on the host.
        private uint NextCoinClaimId()
        {
            // P0-3：命名空间算术只有一个实现（`CoinClaimIdNamespace`），离线夹具断言的就是它。
            uint counter = nextCoinClaimId & CoinClaimIdNamespace.CounterMask;
            if (counter == 0) counter = 1;             // 0 is not a valid claim id
            nextCoinClaimId = counter + 1;
            return CoinClaimIdNamespace.Compose((byte)(mySlot & 0xFF), counter);
        }
        private ulong localCoinSourceEventId = 1UL;
        private Guid incomeBaselineId = Guid.Empty;
        // The income branch is a *host-published* namespace, not a per-process
        // derivation: every grant, ACK and baseline names this branch, and a
        // commit from anything else is refused.  A client learns it from the
        // baseline install; until then it has none and asks for one.
        private Guid incomeBranchAuthority = Guid.Empty;
        // True when this wallet was restored from a journal/checkpoint (its
        // native currency already contains the snapshot's income), false for a
        // fresh participant, which the baseline credits the team cumulative of.
        private bool incomeWalletRestored;
        private bool incomeBaselineInstalled;
        private bool incomePersistPending;
        private bool incomePersistInFlight;
        private int incomePersistAttempts;
        private float incomePersistAt;
        private RecoveryFileWriter.Write incomeRecoveryWrite;
        private byte[] writingIncomePayload, failedIncomeJournalBytes;
        private string failedIncomeJournalPath;
        private Guid failedIncomeJournalBranch;
        private WalletApplication writingIncomeWallet;
        private Guid writingIncomeBranch;
        private ulong writingIncomeCommit;
        private long writingIncomeCumulative;
        private ulong persistCommitSeq;
        private long persistCumulative;
        private float coinBaselineRequestAt;
        private float coinSnapshotAt;
        private float coinExpiryScanAt;
        private float coinSpawnResendAt;
        private uint coinSpawnResendAfter;
        private readonly List<uint> coinSpawnResendIds = new List<uint>();
        private long coinSpawnsObserved;

        private long coinObserveEntryLog;
        // Counts replica creation failures, coin-id exhaustion, and worldCoins/terminal capacity holds;
        // this includes recoverable announce backoff, not only missing coin sources.
        private long coinSourceMisses;
        private long coinCollectRejects;
        private long coinAnnounceDuplicates;
        private long coinAnnounceConflicts;
        private long coinAnnounceAssetMisses;
        private long coinAnnounceValueMismatches;
        private long coinAnnounceRejects;
        private long coinAnnounceStarved;
        private long coinAnnounceRetries;
        private long coinAnnounceCapacityRejects;
        private long coinAnnouncePersonalExpired;
        private long coinAnnounceVanished;
        private long coinAnnounceInvalid;
        private long coinAnnounceBelowCut;
        private float coinAnnounceBelowCutLogAt = -10f;
        private long coinAnnouncePressureWarnings;
        private long coinTerminalStaleRejects;
        private long coinTerminalCapacityHolds;
        private long coinClaimRetries;
        private long coinClaimDuplicatesAnswered;
        private long coinClaimRejects;
        private long coinClaimStarved;
        // P2-6 (H5): claims whose coin was already gone/terminal when they arrived.  Each now
        // gets a terminal answer (Rejected) so the claimant's transaction ends instead of
        // starving; before this the host returned silently and the claim was never answered.
        private long coinClaimTerminalRejects;
        // P0-3: answers whose coin did not match the transaction; each one terminates its
        // transaction instead of retrying forever.
        private long coinClaimMismatched;
        private long coinClaimStalePoseAccepts;
        private long coinClaimsReceived;
        // #239 R2: final "the coin is gone" answers (host: claims answered that way;
        // client: replicas retired because of one).
        private long coinClaimGoneRejects;
        // #239 R1: coins that had been refused before the live pose let the claim
        // land; the first few print the before/after distance evidence.
        private long coinClaimLateAccepts;
        // #239 plan v5 §2 AC2/A-G2: the accepted-claim distance the host actually produced, plus a
        // ring of the last 32 so the evidence is readable without a second native run.  Read-only
        // counters: they never decide anything (the 4-unit check above is unchanged).
        private readonly float[] coinClaimAcceptDistances = new float[32];
        private int coinClaimAcceptRing;
        private long coinClaimAcceptCount;
        private float coinClaimAcceptDistanceMax = -1f;
        private float coinClaimAcceptDistanceLast = -1f;
        private long coinSpawnResends;
        private long incomeCoveredDuplicates;
        private long incomeProtocolErrors;
        private long incomeStaleBranchRejects;
        private long incomeRecoverRequired;
        private long incomePendingNotReady;
        private long incomeAppliedCommits;
        private long incomeAppliedDelta;
        private long incomePersistWrites;
        private long incomePersistFailures;
        private long incomeAcksSent;
        private long incomeAcksDurable;
        private long incomeAcksRejected;
        private long incomeDeliveriesRetired;
        private long incomeDeliveriesAbandoned;
        private long incomeBaselineInstalls;
        private long incomeBaselineRelabels;
        private long incomeJournalLagging;
        private long incomeBaselineRequestsServed;
        private long liveBaselineInstalls;
        private long liveBaselineCoins;

        private static bool IsTeamCoin(PickupObject pickup)
        {
            CurrencyPickup coin = pickup as CurrencyPickup;
            return coin != null && !coin.IsMetaCurrency;
        }

        // ---- pickup interception ----

        // Runs before CurrencyPickup.Pickup.  Networked team coins never take the
        // native credit path (the native code pays one local wallet and destroys
        // the coin); the touch becomes a claim and the wallet is credited by the
        // commit. Only no-session and meta-currency pickups remain native.
        // Admission refusal retains the entity, never a local-only credit.
        // Must stay PUBLIC: the hook is resolved with plain GetMethod,
        // and a null here silently killed the whole pickup-hook install.
        public static bool CurrencyPickupPrefix(CurrencyPickup __instance, PlayerController player, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.applyingPickupGrant) return true;
            if (__instance.IsMetaCurrency) return true;
            int instId = __instance.GetInstanceID();
            if (plugin.rejectedCoinObjects.Contains(instId) || plugin.ContainsAnnouncedCoin(instId)) return false;
            GameManager gm = GameManager.Instance;
            int localSlot = plugin.IsClient ? plugin.mySlot : 0;
            if (player == null || player.IsGhost || plugin.IsCoopDown(localSlot)
                || gm == null || gm.IsFoyer || gm.IsLoadingLevel
                || (plugin.IsClient && (plugin.pendingStartSeen || plugin.followLoadTimer >= 0f
                    || plugin.clientLoadingFloor != null)))
            {
                plugin.ResetCoinPickupLatch(__instance);
                return false;
            }
            uint coinId;
            if (!plugin.coinIdByObject.TryGetValue(instId, out coinId))
            {
                if (plugin.CoinWirePickupId(__instance) < 0)
                    return true;
                plugin.ObserveWorldCoin(__instance);
                if (!plugin.coinIdByObject.TryGetValue(instId, out coinId))
                {
                    plugin.ResetCoinPickupLatch(__instance);
                    return false;
                }
            }
            WorldCoin coin;
            if (!plugin.worldCoins.TryGetValue(coinId, out coin)
                || !ReferenceEquals(coin.pickup, __instance) || coin.phase != CoinPhaseGrounded
                || coin.floor != (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)
                || plugin.coinTerminals.IsTerminal(coinId)) return false;
            if (player != gm.PrimaryPlayer)
            {
                plugin.ResetCoinPickupLatch(__instance);
                return false;
            }
            if (plugin.IsClient)
            {
                plugin.BeginLocalCoinClaim(coin, player);
            }
            else
            {
                if (coin.personalOwnerSlot >= 0)
                    plugin.GrantPersonalCoinReturn(coin, 0, 0u, default(PeerHandle));
                else
                    plugin.GrantTeamIncome(coin, 0, 0u, default(PeerHandle));
                if (!plugin.coinTerminals.IsTerminal(coinId) && coin.pickup != null)
                    plugin.ResetCoinPickupLatch(coin.pickup);
            }
            // Never run the native credit for networked coins.
            return false;
        }

        // 元货币的“原生拾取”后置：`CurrencyPickupPrefix` 对局外货币故意返回 true（走原生，
        // 不进 team 账本），所以本体的拾取真的发生了——这里只负责让世界里的同一枚在四端撤除。
        // 普通币走 claim/grant，前缀返回 false，本后置的元货币判定直接跳过。
        public static void CurrencyPickupPostfix(CurrencyPickup __instance, PlayerController player)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || __instance == null) return;
                if (!__instance.IsMetaCurrency) return;
                plugin.OnNativeMetaPickup(__instance, player);
            }
            catch (Exception e)
            {
                EtgMultiplayerPlugin plugin2 = Instance;
                if (plugin2 != null && plugin2.metaCoinErrors < 4)
                {
                    plugin2.metaCoinErrors++;
                    plugin2.LogBoth("meta coin pickup postfix failed: " + e.Message);
                }
            }
        }

        private void OnNativeMetaPickup(CurrencyPickup coin, PlayerController player)
        {
            uint coinId;
            if (!coinIdByObject.TryGetValue(coin.GetInstanceID(), out coinId)) return;
            WorldCoin world;
            if (!worldCoins.TryGetValue(coinId, out world) || coinTerminals.IsTerminal(coinId)) return;
            if (GameManager.Instance == null || player != GameManager.Instance.PrimaryPlayer)
            {
                // 远端玩家的显示幽灵碰到它：不消费，只把拾取闩恢复，免得真玩家拿不到。
                ResetCoinPickupLatch(coin);
                metaGhostTouches++;
                return;
            }
            Vector2 livePos = coin.transform.position;
            if (IsFinite(livePos.x) && IsFinite(livePos.y)) world.position = livePos;
            world.localCollectedMeta = true;
            localCollectedMetaCoins.Add(coinId);
            coinIdByObject.Remove(coin.GetInstanceID());
            world.pickup = null;
            metaCoinsCollectedNative++;
            if (IsClient)
            {
                worldCoins.Remove(coinId);
                LogBoth("Meta coin " + coinId + " collected natively on client; peer copies preserved.");
                return;
            }
            LogBoth("Meta coin " + coinId + " collected natively on host; peer copies preserved.");
        }

        private long metaCoinsRegistered;
        private long metaReplicasMade;
        private long metaCoinClaimsServed;
        private long metaCoinClaimsSent;
        private long metaCoinsCollectedNative;
        private long metaGhostTouches;
        private long metaCoinErrors;

        // CurrencyPickup.m_hasBeenPickedUp is set by the native collision
        // handler before Pickup runs; a swallowed ghost touch must not leave
        // the latch closed for the real player.
        private static readonly System.Reflection.FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private void ResetCoinPickupLatch(CurrencyPickup coin)
        {
            if (CoinPickupLatch != null) CoinPickupLatch.SetValue(coin, false);
        }

        // ---- per-frame maintenance ----

        private void TickCurrency(float dt)
        {
            if (!sessionStarted) return;
            TryRolloverHostCoins();
            float now = Time.unscaledTime;
            // #239 A: bounded (<=64 coins/frame, no per-frame allocation) upkeep of the attract
            // target slots; the postfix itself owns the per-frame velocity redirection.
            TickCoinAttract(now);
            TickIncomePersist(now);
            TickCoinBaselineTransfers(now);

            // Grants retransmit per receiver until that receiver's *durable*
            // watermark covers the commit; a disconnect is not an
            // acknowledgement and a replaced connection is abandoned explicitly
            // (its watermark is repaired from the next baseline).
            if (hosting && pendingIncomeCommits.Count > 0)
            {
                List<ulong> finished = null;
                foreach (KeyValuePair<ulong, PendingIncomeCommit> pair in pendingIncomeCommits)
                {
                    PendingIncomeCommit pending = pair.Value;
                    bool open = false;
                    for (int i = 0; i < pending.deliveries.Count; i++)
                    {
                        PendingIncomeDelivery delivery = pending.deliveries[i];
                        if (delivery.State == DeliveryState.Durable
                            || delivery.State == DeliveryState.Disconnected) continue;
                        Peer peer = FindPeerBySlot(delivery.Slot);
                        if (peer == null || !delivery.Incarnation.Equals(peer.incarnationId))
                        {
                            // The connection that was owed this commit is gone.
                            // It is not an ACK: the member's watermark is only
                            // repaired by a baseline on reconnect.
                            delivery.State = DeliveryState.Disconnected;
                            incomeDeliveriesAbandoned++;
                            continue;
                        }
                        open = true;
                        if (now < delivery.NextRetryAt) continue;
                        delivery.Attempts++;
                        delivery.NextRetryAt = now + (delivery.Attempts > CoinDeliveryAttemptBudget
                            ? CoinDeliverySlowRetrySeconds : CoinClaimRetrySeconds);
                        delivery.State = DeliveryState.InFlight;
                        SendRunPacket(pending.packet, peer.handle);
                    }
                    if (!open)
                    {
                        if (finished == null) finished = new List<ulong>();
                        finished.Add(pair.Key);
                    }
                }
                if (finished != null)
                    for (int i = 0; i < finished.Count; i++)
                    {
                        pendingIncomeCommits.Remove(finished[i]);
                        incomeDeliveriesRetired++;
                    }
            }

            // V-4②（后半）：主机 remove 的有界重发。0.6s 一次、共 2.4s；到点撤登记
            // （不引入 ack 协议 —— 四端世界实体只要收到**任意一次** remove 就会撤掉）。
            if (hosting && coinRemoveResends.Count > 0)
            {
                List<uint> done = null;
                foreach (KeyValuePair<uint, CoinRemoveResend> pair in coinRemoveResends)
                {
                    CoinRemoveResend resend = pair.Value;
                    if (now >= resend.until)
                    {
                        if (done == null) done = new List<uint>();
                        done.Add(pair.Key);
                        continue;
                    }
                    if (now < resend.nextAt) continue;
                    resend.nextAt = now + CoinSpawnResendSeconds;
                    resend.sends++;
                    BroadcastWorldPacket(resend.packet);
                    coinRemoveResendsSent++;
                    // 只在**真正重播**时打一行：诊断行的计数往往在拾取之前就打完，光看计数
                    // 会把"没重播过"和"重播过但没打印"混为一谈（本轮已踩过）。
                    if (verboseLogs)
                        LogBoth("Coin " + pair.Key + " removal rebroadcast #" + resend.sends
                            + " (single-shot remove would have been lost under loss).");
                }
                if (done != null)
                    for (int i = 0; i < done.Count; i++) coinRemoveResends.Remove(done[i]);
            }

            if (IsClient && sessionStarted && GameManager.HasInstance)
            {
                PlayerController walletPlayer = GameManager.Instance.PrimaryPlayer;
                if (walletPlayer != null && walletPlayer.carriedConsumables != null)
                {
                    int walletNow = walletPlayer.carriedConsumables.Currency;
                    if (walletNow != clientWalletPersistValue)
                    {
                        clientWalletPersistValue = walletNow;
                        MarkClientRecoveryDirty();
                    }
                }
            }

            // V-4②：元货币 claim 的重发（只重发、不结算）。收敛判据 = **主机 remove 已到达**
            // （`coinTerminals.IsTerminal`，或世界记录已移除）；不能用 `pickup == null`，
            // 因为客户端在拾取瞬间就销毁了本地实体，那会把重发在第一帧就撤掉。
            if (IsClient && metaClaimResends.Count > 0)
            {
                List<uint> settled = null;
                foreach (KeyValuePair<uint, MetaClaimResend> pair in metaClaimResends)
                {
                    WorldCoin metaCoin;
                    if (!worldCoins.TryGetValue(pair.Key, out metaCoin) || coinTerminals.IsTerminal(pair.Key))
                    {
                        if (settled == null) settled = new List<uint>();
                        settled.Add(pair.Key);
                        continue;
                    }
                    MetaClaimResend resend = pair.Value;
                    if (now < resend.nextAttemptAt) continue;
                    resend.attempts++;
                    resend.nextAttemptAt = now + (resend.attempts > CoinClaimAttemptBudget
                        ? CoinClaimSlowRetrySeconds : CoinClaimRetrySeconds);
                    if (!resend.starved && resend.attempts > CoinClaimAttemptBudget)
                    {
                        resend.starved = true;
                        metaClaimsStarved++;
                        LogBoth("Meta coin claim " + resend.claimId + " still unanswered after "
                            + CoinClaimAttemptBudget + " attempts (coin " + pair.Key
                            + " stays in the world; slow retry continues)");
                    }
                    SendWorldPacket(BuildCoinClaim(pair.Key, resend.claimId, resend.at), manualPeer);
                    metaClaimResendsSent++;
                }
                if (settled != null)
                    for (int i = 0; i < settled.Count; i++)
                    {
                        MetaClaimResend done;
                        int attempts = metaClaimResends.TryGetValue(settled[i], out done) ? done.attempts : 0;
                        metaClaimResends.Remove(settled[i]);
                        metaClaimsSettled++;
                        LogBoth("Meta coin claim settled for coin " + settled[i] + " (host removal arrived): attempts="
                            + attempts);
                    }
            }

            // Client claims retry until the host answers (the answer may be a
            // rejection, which is still an answer).  Running out of the fast
            // budget is a visible pending state; the coin is never credited
            // locally and never un-latched silently.
            if (IsClient && clientClaims.Count > 0)
            {
                List<uint> resolved = null;
                foreach (KeyValuePair<uint, CoinClaimTransaction> pair in clientClaims)
                {
                    CoinClaimTransaction txn = pair.Value;
                    if (txn.State == CoinClaimTransaction.Expired)
                    {
                        if (now < txn.NextRetryAt) continue;
                        txn.State = CoinClaimTransaction.Open;
                    }
                    if (txn.State != CoinClaimTransaction.Open || now < txn.NextRetryAt) continue;
                    if (txn.Attempts >= CoinClaimAttemptBudget)
                    {
                        if (!txn.Latched)
                        {
                            if (resolved == null) resolved = new List<uint>();
                            resolved.Add(pair.Key);
                            continue;
                        }
                        txn.Attempts++;
                        txn.NextRetryAt = now + CoinClaimSlowRetrySeconds;
                        if (!txn.Starved)
                        {
                            txn.Starved = true;
                            coinClaimStarved++;
                            LogBoth("Coin claim " + txn.ClaimId + " still unanswered after "
                                + CoinClaimAttemptBudget + " attempts (coin " + txn.CoinId
                                + " stays held; recovery required)");
                        }
                    }
                    else
                    {
                        txn.Attempts++;
                        txn.NextRetryAt = now + CoinClaimRetrySeconds;
                    }
                    PlayerController claimer = GameManager.Instance.PrimaryPlayer;
                    if (claimer == null) continue;
                    coinClaimRetries++;
                    SendWorldPacket(BuildCoinClaim(txn.CoinId, txn.ClaimId, claimer.CenterPosition), manualPeer);
                }
                if (resolved != null)
                    for (int i = 0; i < resolved.Count; i++) clientClaims.Remove(resolved[i]);
            }

            // Client announcements retry until the host adopts (or explicitly
            // rejects) them; the 10-second local fallback is gone.
            TickClientAnnounces(now);

            // The baseline is asked for until it is installed: a grant that
            // arrives before it is held, and holding forever would be a silent
            // stall.
            TickCoinBaselineRecovery(now);

            if (hosting && hostDeferredPersonalCurrency > 0)
            {
                PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (hostPlayer != null && hostPlayer.carriedConsumables != null)
                {
                    hostPlayer.carriedConsumables.Currency += hostDeferredPersonalCurrency;
                    hostDeferredPersonalCurrency = 0;
                    TryPlayCoinAudio("Play_OBJ_coin_small_01", hostPlayer.gameObject);
                }
            }

            if (hosting && pendingPersonalCoinCredits.Count > 0)
            {
                Guid currentBranch = IncomeBranch();
                List<uint> retiredCredits = null;
                foreach (KeyValuePair<uint, PendingPersonalCoinCredit> pair in pendingPersonalCoinCredits)
                {
                    PendingPersonalCoinCredit credit = pair.Value;
                    if (!credit.branch.Equals(currentBranch))
                    {
                        if (retiredCredits == null) retiredCredits = new List<uint>();
                        retiredCredits.Add(pair.Key);
                        continue;
                    }
                    Peer ownerPeer = FindPeerForPersonalCredit(credit);
                    if (ownerPeer == null) continue; // Retain across disconnect/reconnect on same branch
                    if (ownerPeer.assignedSlot != credit.ownerSlot && ownerPeer.assignedSlot > 0)
                    {
                        credit.ownerSlot = ownerPeer.assignedSlot;
                        credit.packet = PersonalCoinRules.BuildPacket(Magic, ProtocolRevision,
                            PersonalCoinRules.SubTypeCredit, (byte)credit.ownerSlot, credit.collectorSlot,
                            credit.branch, credit.coinId, credit.revision, credit.amount);
                    }
                    if (now < credit.nextRetryAt) continue;
                    credit.attempts++;
                    credit.nextRetryAt = now + (credit.attempts > CoinDeliveryAttemptBudget
                        ? CoinDeliverySlowRetrySeconds : CoinClaimRetrySeconds);
                    SendRunPacket(credit.packet, ownerPeer.handle);
                }
                if (retiredCredits != null)
                    for (int i = 0; i < retiredCredits.Count; i++) pendingPersonalCoinCredits.Remove(retiredCredits[i]);
            }

            if (worldCoins.Count > 0)
            {
                float gameDt = BraveTime.DeltaTime;
                foreach (KeyValuePair<uint, WorldCoin> pair in worldCoins)
                {
                    WorldCoin coin = pair.Value;
                    if (coin.personalOwnerSlot < 0) continue;
                    if (coin.phase != CoinPhaseGrounded) continue;
                    if (coin.personalLifespan <= 0f)
                        coin.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                    if (gameDt > 0f)
                        coin.personalElapsed += gameDt;
                    if (coin.personalLocalNative) continue;
                    if (ReferenceEquals(coin.pickup, null) || coin.pickup == null) continue;
                    if (!coin.personalMoverDisabled)
                    {
                        coin.personalMoverDisabled = true;
                        PickupMover mover = coin.cachedMover != null ? coin.cachedMover : coin.pickup.GetComponent<PickupMover>();
                        coin.cachedMover = mover;
                        if (mover != null) mover.enabled = false;
                    }
                    Renderer rend = coin.cachedRenderer != null ? coin.cachedRenderer : coin.pickup.renderer;
                    if (rend != null && coin.personalLifespan > 0f)
                        rend.enabled = !PersonalCoinRules.ShouldFlickerHide(coin.personalElapsed, coin.personalLifespan);
                }
            }

            // A host replica that the native world destroyed (lifetime coin,
            // pit fall) is an expired terminal state, not an income event.
            if (hosting && now - coinExpiryScanAt > CoinExpiryScanSeconds)
            {
                coinExpiryScanAt = now;
                List<uint> gone = null;
                foreach (KeyValuePair<uint, WorldCoin> pair in worldCoins)
                {
                    WorldCoin coin = pair.Value;
                    if (MetaCoinRules.ShouldSkipHostExpiryScan(coin.isMeta, coin.localCollectedMeta)) continue;
                    bool expiredPersonal = coin.personalOwnerSlot >= 0 && coin.personalLifespan > 0f
                        && coin.personalElapsed >= coin.personalLifespan;
                    if (ReferenceEquals(coin.pickup, null) || coin.pickup == null || expiredPersonal)
                    {
                        // Unity-lifetime null: the native world destroyed it.
                        if (gone == null) gone = new List<uint>();
                        gone.Add(pair.Key);
                    }
                }
                if (gone != null)
                    for (int i = 0; i < gone.Count; i++)
                    {
                        WorldCoin coin;
                        if (!worldCoins.TryGetValue(gone[i], out coin)) continue;
                        TryExpireWorldCoin(coin, true);
                    }
            }

            // A grounded coin nobody has claimed yet is re-broadcast: a spawn is
            // single-shot, so one lost datagram left that client without the coin
            // entirely, while everyone else collected the same reward.  The
            // receive path is idempotent (a known coin id is ignored, a terminal
            // one is a stale reject), so repeating the spawn is safe.
            ResendGroundedCoinSpawns(now);

            // Steady-state watermark convergence: a pure snapshot the receivers
            // run through the same applicator.  It repairs a lost grant without
            // ever re-crediting, and it is what a reconnecting member uses.
            if (hosting && now - coinSnapshotAt > CoinSnapshotSeconds)
            {
                coinSnapshotAt = now;
                IncomeCommit snapshot = SyntheticCommit(IncomeBranch(), incomeLedger.CommitSeq,
                    incomeLedger.TotalCommitted, 0u, 1u);
                if (incomeLedger.CommitSeq != 0UL) BroadcastRunPacket(BuildCoinLedger(snapshot));
            }

            // Collect animation: the world coin flies to the collector on every
            // process; only the collector gets the local bloop.  The commit is
            // already applied - the animation never holds money.
            for (int i = coinFlights.Count - 1; i >= 0; i--)
            {
                CoinFlight flight = coinFlights[i];
                if (flight.coin.pickup == null) { RetireCoinView(flight.coin); coinFlights.RemoveAt(i); continue; }
                uint viewOwner;
                if (!coinIdByObject.TryGetValue(flight.coin.pickup.GetInstanceID(), out viewOwner)
                    || viewOwner != flight.coin.coinId)
                {
                    RetireCoinView(flight.coin);
                    coinFlights.RemoveAt(i);
                    continue;
                }
                float t = (now - flight.start) / CoinFlightSeconds;
                Vector2 target = CoinCollectorPosition(flight.collectorSlot, flight.coin.pickup.transform.position);
                if (t >= 1f)
                {
                    CurrencyPickup display = flight.coin.pickup as CurrencyPickup;
                    if (flight.collectorSlot == (IsClient ? mySlot : 0) && display != null
                        && GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null)
                    {
                        try
                        {
                            if (now - lastCoinBloopAt >= CoinBloopThrottleSeconds)
                            {
                                lastCoinBloopAt = now;
                                GameManager.Instance.PrimaryPlayer.BloopItemAboveHead(display.sprite, display.overrideBloopSpriteName);
                            }
                            string sfx = display.sprite != null && display.sprite.name.Contains("Silver")
                                ? "Play_OBJ_coin_medium_01" : "Play_OBJ_coin_small_01";
                            TryPlayCoinAudio(sfx, GameManager.Instance.PrimaryPlayer.gameObject);
                        }
                        catch (Exception) { }
                    }
                    coinIdByObject.Remove(flight.coin.pickup.GetInstanceID());
                    UnityEngine.Object.Destroy(flight.coin.pickup.gameObject);
                    if (worldCoins.ContainsKey(flight.coin.coinId)) worldCoins.Remove(flight.coin.coinId);
                    coinFlights.RemoveAt(i);
                    continue;
                }
                float eased = t * t * (3f - 2f * t);
                flight.coin.pickup.transform.position = Vector2.Lerp(flight.from, target, eased);
                DebrisObject debris = flight.coin.pickup.debris;
                if (debris != null) debris.specRigidbody.Velocity = Vector2.zero;
            }
        }

        private void ResetIncomeState()
        {
            WaitForIncomeRecoveryWrite();
            coinNamespace = 1;
            installingCoinNamespace = 0;
            replacingCoinNamespace = false;
            // A new run/branch: the ledger, the wallets and the terminal memory
            // all restart from the new branch, and the live coins are cleared
            // with the floor they stood on.
            incomeLedger.Reset(CurrentBranchId());
            incomeWallets.Clear();
            coinTerminals.Clear();
            coinClaims.Clear();
            pendingIncomeCommits.Clear();
            pendingPersonalCoinCredits.Clear();
            personalCoinCreditDedup.Reset(CurrentBranchId());
            hostDeferredPersonalCurrency = 0;
            personalSpawnedCoinIds.Clear();
            Array.Clear(hostRecentTeamMints, 0, hostRecentTeamMints.Length);
            hostRecentTeamMintCursor = 0;
            clientClaims.Clear();
            announcedCoins.Clear();
            pendingAnnounceSendQueue.Clear();
            minUnadoptedCoinToken = 0u;
            coinAnnounceRetryCursor = 0;
            coinAnnounceLastWakeAt = -10f;
            rejectedCoinRefs.Clear();
            announceWindows.Clear();
            incomeBaselineInstalled = false;
            incomeBaselineId = Guid.Empty;
            incomeBranchAuthority = Guid.Empty;
            incomeWalletRestored = false;
            incomePersistPending = false;
            incomePersistInFlight = false;
            incomePersistAttempts = 0;
            incomePersistAt = 0f;
            coinBaselineRequestAt = 0f;
            coinSnapshotAt = 0f;
            ResetCoinBaselineTransfers();
            WorldCoinReset();
        }

        private void WorldCoinReset()
        {
            coinSpawnResendAfter = 0;
            rejectedCoinObjects.Clear();
            rejectedCoinRefs.Clear();
            foreach (WorldCoin coin in worldCoins.Values)
                RetireCoinView(coin);
            foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);
            worldCoins.Clear();
            coinIdByObject.Clear();
            coinFlights.Clear();
            pendingCoinExpirations.Clear();
            coinRemoveResends.Clear();
            localCollectedMetaCoins.Clear();
            personalSpawnedCoinIds.Clear();
            Array.Clear(hostRecentTeamMints, 0, hostRecentTeamMints.Length);
            hostRecentTeamMintCursor = 0;
            coinAttractSnapshotFrame = -1;
            metaCoinClaimsSent = 0L;
        }

        private void ClearWorldCoins()
        {
            coinSpawnResendAfter = 0;
            rejectedCoinObjects.Clear();
            rejectedCoinRefs.Clear();
            // Floor-scoped world state: leaving the floor expires the live coins
            // but neither the income commits nor their terminal records.  The
            // floor-scoped coin channels are dropped with it, so no announce for
            // an event of this floor can still arrive and the host may compact
            // its source-dedup memory behind the commit it has reached.
            if (hosting)
            {
                foreach (WorldCoin coin in new List<WorldCoin>(worldCoins.Values))
                    TryExpireWorldCoin(coin, false);
                foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);
                coinFlights.Clear();
            }
            else
            {
                WorldCoinReset();
                pendingCoinSnapshot = null;
                coinBaselineRequestAt = 0f;
            }
            coinRemoveResends.Clear();
            coinBaselineDeliveries.Clear();
            clientClaims.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in announcedCoins)
                if (pair.Value.pickup != null) pair.Value.pickup.PreventPickup = false;
            announcedCoins.Clear();
            pendingAnnounceSendQueue.Clear();
            // 本归零依赖 WorldEnvelope 的 Floor 作用域拦截旧层滞后包（EtgMultiplayerWorld.cs:805），
            // 严禁在未移除本归零前将 MsgCoinAnnounce 改为 runScoped。
            nextCoinAnnounceToken = 1u;
            minUnadoptedCoinToken = 0u;
            coinAnnounceRetryCursor = 0;
            coinAnnounceLastWakeAt = -10f;
            localCollectedMetaCoins.Clear();
            if (hosting)
            {
                int compacted = incomeLedger.CompactSourceHistory(incomeLedger.CommitSeq);
                LogBoth("Income source history compacted behind commit " + incomeLedger.CommitSeq
                    + " (floor change, dropped=" + compacted + ").");
            }
        }

        private bool liveCoinsInstalled = true;
        private RecoveryBaseline incomeInstalledNamespace;
        private long incomeBaselineCancels;

        // ---- diagnostic summary ----

        private string DescribeIncomeState()
        {
            WalletApplication wallet = LocalWallet();
            return "commit=" + incomeLedger.CommitSeq + "/" + incomeLedger.TotalCommitted
                + " wallet=" + wallet.InMemoryAppliedCommit + "/" + wallet.InMemoryAppliedEarned
                + " durable=" + wallet.DurableAppliedCommit + "/" + wallet.DurableAppliedEarned
                + " persist=" + wallet.Persist
                + " baseline=" + (incomeBaselineInstalled ? "1" : "0")
                + " terminals=" + coinTerminals.Count + " live=" + worldCoins.Count
                + " claims=" + clientClaims.Count + " announced=" + announcedCoins.Count
                + " pending=" + pendingIncomeCommits.Count;
        }

        private string DescribeIncomeCounters()
        {
            return "incC=" + incomeAppliedCommits + "/" + incomeAppliedDelta
                + "/dup" + incomeCoveredDuplicates + "/nr" + incomePendingNotReady
                + "/rr" + incomeRecoverRequired + "/pe" + incomeProtocolErrors + "/sb" + incomeStaleBranchRejects
                + "/ack" + incomeAcksSent + ":d" + incomeAcksDurable + ":r" + incomeAcksRejected
                + "/ret" + incomeDeliveriesRetired + ":ab" + incomeDeliveriesAbandoned
                + "/bl" + incomeBaselineInstalls + ":req" + incomeBaselineRequestsServed + ":live" + liveBaselineInstalls
                + ":rl" + incomeBaselineRelabels + ":jl" + incomeJournalLagging
                + "/pw" + incomePersistWrites + ":pf" + incomePersistFailures
                + "/cl" + coinClaimRetries + ":dup" + coinClaimDuplicatesAnswered + ":rj" + coinClaimRejects
                + ":st" + coinClaimStarved + ":mr" + metaClaimResendsSent + ":ms" + metaClaimsSettled + ":mc" + metaCoinClaimsSent + ":cr" + coinRemoveResendsSent
                + "/an" + coinAnnounceDuplicates + ":cf" + coinAnnounceConflicts + ":miss" + coinAnnounceAssetMisses
                + ":val" + coinAnnounceValueMismatches + ":rj" + coinAnnounceRejects + ":st" + coinAnnounceStarved
                + ":rt" + coinAnnounceRetries + ":pe" + coinAnnouncePersonalExpired + ":vn" + coinAnnounceVanished
                + ":inv" + coinAnnounceInvalid + ":bc" + coinAnnounceBelowCut + ":pw" + coinAnnouncePressureWarnings
                + "/tm" + coinTerminalStaleRejects + ":cap" + coinTerminalCapacityHolds
                + "/cc" + coinCollectRejects
                + "/rs" + coinSpawnResends + ":sp" + coinClaimStalePoseAccepts
                + ":cr" + coinClaimsReceived
                + "/gone" + coinClaimGoneRejects + ":late" + coinClaimLateAccepts;
        }
    }
}
