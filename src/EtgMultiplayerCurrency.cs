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
        private const uint CoinTokenRingMod = 0x00FFFFFEu; // PersonalCoinRules.SequenceMask - 1u
        private const uint CoinTokenRingHalf = CoinTokenRingMod >> 1;             // 0x007FFFFF

        private static bool IsValidCoinToken(uint token)
        {
            return token >= 1u && token <= CoinTokenRingMod;
        }

        private static bool IsCoinTokenBefore(uint a, uint b)
        {
            if (a == b) return false;
            uint ua = a - 1u;
            uint ub = b - 1u;
            uint delta = ub >= ua ? (ub - ua) : (CoinTokenRingMod - ua + ub);
            return delta > 0u && delta < CoinTokenRingHalf;
        }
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

        // ---- wallet plumbing (plan 6.3) ----

        private WalletApplication LocalWallet()
        {
            return WalletFor(participantId);
        }

        // The income namespace this process must use: the host's own branch, or
        // the one the host published to this client.  Before a client has one it
        // falls back to its local derivation, which is only ever used to ask for
        // the real branch - no commit is accepted against it.
        private Guid IncomeBranch()
        {
            if (!IsClient) return CurrentBranchId();
            return incomeBranchAuthority != Guid.Empty ? incomeBranchAuthority : CurrentBranchId();
        }

        private WalletApplication WalletFor(Guid participant)
        {
            WalletApplication wallet;
            if (incomeWallets.TryGetValue(participant, out wallet)) return wallet;
            wallet = new WalletApplication();
            wallet.Reset(participant, CurrentBranchId());
            incomeWallets[participant] = wallet;
            return wallet;
        }

        private string IncomeJournalPath()
        {
            string directory = recoveryDirectory;
            if (string.IsNullOrEmpty(directory))
                directory = Path.Combine(Paths.ConfigPath, "EtgMultiplayerRecovery");
            return Path.Combine(directory, "income-" + participantId.ToString("N") + ".bin");
        }

        // A commit may only be applied to a wallet that exists, on the session's
        // own branch, with the installed baseline.  Anything else keeps the
        // commit pending instead of crediting a wallet that is not there
        // (plan 6.2 rule 3; the frozen path credited unconditionally).
        private bool IncomeApplicationReady(bool installingBaseline = false)
        {
            if (!sessionStarted || (!installingBaseline && !incomeBaselineInstalled)) return false;
            if (IsClient && mySlot <= 0) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return false;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.carriedConsumables == null) return false;
            return true;
        }

        private static uint CommitContentHash(Guid branch, ulong commitSeq, long cumulative, uint coinId,
            ulong sourceEventId, uint ordinal)
        {
            // FNV-1a 32 over the commit identity: it is what a duplicate announce
            // is compared against, so it must cover every field of the mint.
            uint hash = 2166136261u;
            // Reuse the consumed Guid array for two native-endian blocks (as in BitConverter).
            byte[] block = branch.ToByteArray();
            unchecked
            {
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;

                new StatsBytes { U64 = commitSeq }.Put64(block, 0);
                new StatsBytes { U64 = (ulong)cumulative }.Put64(block, 8);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;

                new StatsBytes { U32 = coinId }.Put32(block, 0);
                new StatsBytes { U64 = sourceEventId }.Put64(block, 4);
                new StatsBytes { U32 = ordinal }.Put32(block, 12);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        private static IncomeCommit SyntheticCommit(Guid branch, ulong commitSeq, long cumulative,
            uint coinId, uint contentHash)
        {
            IncomeCommit commit = new IncomeCommit();
            commit.BranchId = branch;
            commit.CommitSeq = commitSeq;
            commit.CumulativeEarned = cumulative;
            commit.CoinId = coinId;
            commit.ContentHash = contentHash == 0u ? 1u : contentHash;
            return commit;
        }

        // ---- observation ----

        // Every non-meta CurrencyPickup the native spawners create, from any
        // supported source (death rewards via HandleLootPinata, LootEngine
        // SpawnCurrency, SpawnCurrencyManual, boss coins), funnels through the
        // SpawnDebris postfix into here.  Meta currency (Hegemony credits) never
        // enters the team ledger.
        private void ObserveWorldCoin(CurrencyPickup coin)
        {
            // 进入即记一行（守卫之前）：判定"没被调用"还是"被守卫挡回"。写文件、不打日志。
            if (coin != null && !string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
            {
                GameManager gm0 = GameManager.Instance;
                SweepTrace(string.Format(
                    "observe id={0} session={1} client={2} spawning={3} loading={4} gm={5}",
                    coin.PickupObjectId, sessionStarted ? 1 : 0, IsClient ? 1 : 0,
                    spawningSharedPickup ? 1 : 0, IsLoadingLevelForCoins() ? 1 : 0,
                    gm0 == null ? "null" : (gm0.IsFoyer ? "foyer" : (gm0.IsLoadingLevel ? "loading" : "in-game"))));
            }
            // 安全诊断（只在会话开始后打日志：关卡生成期不能碰 LogBoth/ProfileLog，见
            // `CurrencyDebrisPostfix` 的注释）。用来区分"没被调用"与"被 GameManager 守卫静默挡回"。
            if (sessionStarted && coin != null && !coin.IsMetaCurrency && coinObserveEntryLog < 3)
            {
                coinObserveEntryLog++;
                LogBoth("ObserveWorldCoin entered: id=" + coin.PickupObjectId
                    + " client=" + IsClient + " spawning=" + spawningSharedPickup
                    + " gm=" + (GameManager.Instance == null ? "null"
                        : (GameManager.Instance.IsFoyer ? "foyer"
                            : (GameManager.Instance.IsLoadingLevel ? "loading" : "in-game"))));
            }
            if (!sessionStarted || spawningSharedPickup || coin == null) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return;
            if (coinIdByObject.ContainsKey(coin.GetInstanceID())
                || pendingLocalDrops.ContainsKey(coin.GetInstanceID())
                || netPickupsByObject.ContainsKey(coin.GetInstanceID())
                || ContainsAnnouncedCoin(coin.GetInstanceID())) return;
            coinSpawnsObserved++;
            int coinInstId = coin.GetInstanceID();
            bool isPersonal = (personalWalletCoinDepth > 0 || personalSpawnedCoinIds.Contains(coinInstId)) && !coin.IsMetaCurrency;
            if (isPersonal)
            {
                if (personalSpawnedCoinIds.Count >= 1024) personalSpawnedCoinIds.Clear();
                personalSpawnedCoinIds.Add(coinInstId);
            }
            if (IsClient)
            {
                // A coin minted by this client's local replay belongs to the
                // host's world ledger: announce it, hold native pickup until the
                // host answers, and never let the local value become the
                // authoritative amount (plan 6.4 rule 6).
                int wireId = CoinWirePickupId(coin);
                if (wireId < 0) return;
                uint token = nextCoinAnnounceToken++;
                if (nextCoinAnnounceToken == 0u || nextCoinAnnounceToken >= PersonalCoinRules.SequenceMask)
                    nextCoinAnnounceToken = 1u;
                AnnouncedCoin announced = new AnnouncedCoin();
                announced.pickup = coin;
                announced.token = token;
                announced.sourceEventId = localCoinSourceEventId++;
                if (localCoinSourceEventId == 0UL) localCoinSourceEventId = 1UL;
                announced.personalOwnerSlot = isPersonal ? mySlot : -1;
                announced.ordinal = isPersonal ? PersonalCoinRules.EncodePersonalOrdinal(mySlot, token) : 0u;
                announced.pickupObjectId = (ushort)wireId;
                announced.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
                announced.nextAttemptAt = Time.unscaledTime + CoinAnnounceRetrySeconds;
                announced.initialSendPending = true;
                announcedCoins[token] = announced;
                if (minUnadoptedCoinToken == 0u || IsCoinTokenBefore(token, minUnadoptedCoinToken))
                    minUnadoptedCoinToken = token;
                pendingAnnounceSendQueue.Enqueue(token);
                coin.PreventPickup = true;
                return;
            }
            RegisterHostWorldCoin(coin, (Vector2)coin.transform.position, isPersonal ? 0 : -1);
        }

        private int CoinWirePickupId(CurrencyPickup coin)
        {
            int id = coin.PickupObjectId;
            return pickupWireMap != null && PickupObjectDatabase.GetById(id) is CurrencyPickup
                ? pickupWireMap.ToWirePickupId(id) : -1;
        }

        private CurrencyPickup CoinPickupFromWire(ushort wireId)
        {
            int local = pickupWireMap == null ? -1 : pickupWireMap.FromWirePickupId(wireId);
            return local < 0 ? null : PickupObjectDatabase.GetById(local) as CurrencyPickup;
        }

        private bool ContainsAnnouncedCoin(int instanceId)
        {
            if (rejectedCoinObjects.Contains(instanceId)) return true;
            foreach (AnnouncedCoin announced in announcedCoins.Values)
                if (announced.pickup != null && announced.pickup.GetInstanceID() == instanceId) return true;
            return false;
        }

        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 position, int personalOwnerSlot = -1)
        {
            if (worldCoins.Count >= 4096 || nextCoinId == 0u)
            {
                // Keep the native entity for a later admission attempt; the
                // pickup prefix must not turn refusal into local-only income.
                coinSourceMisses++;
                return;
            }
            int wireId = CoinWirePickupId(coin);
            if (wireId < 0) return;
            TryAdvanceHostCoinCut();
            WorldCoin world = new WorldCoin();
            world.coinId = nextCoinId;
            world.pickupObjectId = (ushort)wireId;
            world.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
            world.position = position;
            world.floor = hostFloorCounter;
            world.phase = CoinPhaseGrounded;
            world.pickup = coin;
            world.isMeta = coin.IsMetaCurrency;
            world.personalOwnerSlot = personalOwnerSlot;
            if (world.isMeta) metaCoinsRegistered++;
            // 归因：主机原生登记的每一枚（诊断只写文件，热路径不打日志）。
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("host-register coin=" + world.coinId + " pick=" + world.pickupObjectId
                    + " inst=" + coin.GetInstanceID() + " pos=" + position
                    + " meta=" + (world.isMeta ? 1 : 0));
            // The host observed this coin natively: its origin is a host event,
            // so the value and the identity are both authoritative.
            world.spawnedAt = Time.unscaledTime;
            world.instanceId = coin.GetInstanceID();
            world.cachedMover = coin.GetComponent<PickupMover>();
            world.cachedDebris = coin.debris;
            world.cachedRenderer = coin.renderer;
            world.cachedSprite = coin.sprite;
            if (personalOwnerSlot >= 0)
            {
                uint seq = ++nextPersonalCoinSeq;
                if (seq == 0u || seq >= PersonalCoinRules.SequenceMask) { seq = 1u; nextPersonalCoinSeq = 1u; }
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(personalOwnerSlot, seq);
                world.personalLocalNative = true;
                world.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                if (world.cachedMover != null) world.cachedMover.enabled = false;
                world.personalMoverDisabled = true;
                personalCoinsRegistered++;
            }
            else
            {
                world.ordinal = 0u;
            }
            if (!coinTerminals.MarkGrounded(world.coinId, 0u))
            {
                // Without a terminal record, a late datagram could revive the
                // coin. Keep its native entity uncredited and retry on touch.
                coinTerminalCapacityHolds++;
                coinSourceMisses++;
                return;
            }
            nextCoinId++;
            world.sourceEventId = incomeLedger.NextSourceEvent();
            world.revision = coinTerminals.RevisionOf(world.coinId);
            world.phase = CoinPhaseGrounded;
            worldCoins[world.coinId] = world;
            coinIdByObject[world.instanceId] = world.coinId;
            if (!world.isMeta && personalOwnerSlot < 0)
            {
                RecordHostRecentTeamMint(world);
            }
            BroadcastWorldPacket(BuildCoinSpawn(world));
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

        // ---- claim transaction (plan 6.4 rules 1-3) ----

        // The touch opens a transaction with its own id.  Until an answer
        // arrives the coin stays un-pickable (no local mint, no second claim
        // path) and the transaction is retried; exhausting the fast budget is a
        // visible pending-recovery state, not a silent local credit.
        private void BeginLocalCoinClaim(WorldCoin coin, PlayerController player)
        {
            if (coinTerminals.IsTerminal(coin.coinId) || coin.phase != CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in clientClaims.Values)
                if (pending.CoinId == coin.coinId) return;
            if (Time.unscaledTime < coin.claimRetryAt)
            {
                if (coin.pickup != null) ResetCoinPickupLatch(coin.pickup);
                return;
            }
            // #239 R2: the 40-attempt budget only ever bounded ONE open transaction
            // (the retry tick of `clientClaims`).  A refusal is an answer, so the
            // refused transaction leaves `clientClaims` at once and the next touch
            // opens a fresh one whose `Attempts` is 1 again - that is why the budget
            // never fired for a coin the host kept refusing (clean9/clean7b: coin=27,
            // a new claim id every logged retry, for minutes).  Count per coin here and
            // fall back to the slow cadence past the budget.  The coin keeps retrying
            // slowly instead of locking out, so a real touch still lands.
            coin.claimAttempts++;
            if (coin.claimAttempts > CoinClaimAttemptBudget)
            {
                coin.claimRetryAt = Time.unscaledTime + CoinClaimSlowRetrySeconds;
                if (!coin.claimStarved)
                {
                    coin.claimStarved = true;
                    coinClaimStarved++;
                    LogBoth("Coin " + coin.coinId + " claim attempts reached the "
                        + CoinClaimAttemptBudget + "-attempt budget: fast re-claims stop,"
                        + " slow retry every " + CoinClaimSlowRetrySeconds + "s (attempts="
                        + coin.claimAttempts + " refusals=" + coin.claimRejects + ")");
                }
            }
            CoinClaimTransaction txn = new CoinClaimTransaction();
            txn.ClaimId = NextCoinClaimId();
            txn.CoinId = coin.coinId;
            txn.State = CoinClaimTransaction.Open;
            txn.Latched = true;
            txn.FirstSentAt = Time.unscaledTime;
            txn.OriginalReceivedAt = Time.unscaledTime;
            txn.Attempts = 1;
            txn.NextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
            clientClaims[txn.ClaimId] = txn;
            // Hold the coin: the native pickup path must not run while the
            // claim is unresolved.
            if (coin.pickup != null)
            {
                coin.pickup.PreventPickup = true;
                ResetCoinPickupLatch(coin.pickup);
            }
            SendWorldPacket(BuildCoinClaim(coin.coinId, txn.ClaimId, player.CenterPosition),
                manualPeer);
        }

        private bool ShouldLogCoinClaim()
        {
            float now = Time.unscaledTime;
            if (coinClaimLogBurst >= 8 && now < coinClaimLogNextAt) return false;
            if (coinClaimLogBurst < 8) coinClaimLogBurst++;
            coinClaimLogNextAt = now + 5f;
            return true;
        }

        private void ReleaseRejectedCoinClaim(CoinClaimTransaction txn)
        {
            WorldCoin coin;
            // A final refusal retires this display. A retained authority record
            // keeps its real terminal state; a missing record needs the baseline.
            if (txn.State == CoinClaimTransaction.Gone)
            {
                bool retained = txn.TerminalState != 0 && coinTerminals.InstallTerminal(txn.CoinId,
                    txn.TerminalState, txn.ResultRevision);
                DestroyCoinReplica(txn.CoinId);
                if (!retained)
                {
                    incomeBaselineInstalled = false;
                    liveCoinsInstalled = false;
                    if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-gone-incomplete");
                    RequestIncomeBaseline("coin-gone-ledger");
                }
                coinClaimGoneRejects++;
                LogBoth("Coin claim " + txn.ClaimId + " answered gone: coin=" + txn.CoinId
                    + " terminal=" + txn.TerminalState + " revision=" + txn.ResultRevision
                    + " attempts=" + txn.Attempts + " (no further claims)");
                return;
            }
            if (!worldCoins.TryGetValue(txn.CoinId, out coin) || coin.pickup == null
                || coinTerminals.IsTerminal(txn.CoinId) || coin.phase != CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in clientClaims.Values)
                if (pending.CoinId == txn.CoinId) return;
            float retryAt = Time.unscaledTime + CoinRejectedTouchRetrySeconds;
            // Rejected does not promise a correction. Pause only for the touch
            // cooldown, and never snap to a cached pose on the result alone.
            if (txn.State == CoinClaimTransaction.Rejected && !coin.isMeta && coin.personalOwnerSlot < 0)
            {
                coin.attractSlot = -1;
                coin.poseRepairUntil = retryAt;
            }
            // #239 R2: the refusal that ends a starved coin's transaction must not
            // shorten its slow cadence back to the ordinary touch cooldown.
            if (retryAt > coin.claimRetryAt) coin.claimRetryAt = retryAt;
            ResetCoinPickupLatch(coin.pickup);
            coin.pickup.PreventPickup = false;
        }

        private void HandleCoinClaim(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection)) return;
            if (!hosting || packet.Length != CoinClaimPacketSize || connection == null) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint claimId = BitConverter.ToUInt32(packet, 10);
            Vector2 at = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            if (claimId == 0u || connection.assignedSlot < 1 || connection.assignedSlot > 3
                || CoinClaimIdNamespace.SlotOf(claimId) != connection.assignedSlot
                || CoinClaimIdNamespace.CounterOf(claimId) == 0u || !IsFinite(at.x) || !IsFinite(at.y)) return;

            if (currentEnvelopeBinding != connection.originBinding) return;
            coinClaims.BindIncarnation((byte)connection.assignedSlot, connection.incarnationId);

            // A repeat of a claim id we already answered is answered from the
            // record: the coin is not granted twice and the claimant's latch
            // does get cleared (the frozen path returned nothing).
            CoinClaimResult previous;
            if (coinClaims.TryGet(claimId, out previous))
            {
                SendWorldPacket(BuildCoinResult(previous), connection.handle);
                // Accepted meta claims have no income commit: only a removal can
                // settle their retry. The receipt predates FinishCoin's revision.
                if (previous.Outcome == CoinClaimOutcome.Accepted && previous.CommitSeq == 0UL
                    && coinTerminals.IsTerminal(previous.CoinId)) HostAnnounceCoinRemoval(previous.CoinId);
                coinClaimDuplicatesAnswered++;
                // Worth a line: a claimant whose id collides with another
                // participant's gets an answer for a different coin, and its
                // transaction then retries forever (weak80 T05-02 path).
                if (ShouldLogCoinClaim()) LogBoth("Coin claim " + claimId + " duplicate answered: stored coin=" + previous.CoinId
                    + " outcome=" + CoinClaimOutcome.Name(previous.Outcome)
                    + " requested coin=" + coinId + " slot=" + connection.assignedSlot);
                return;
            }
            coinClaimsReceived++;

            WorldCoin coin;
            int slot = connection.assignedSlot;
            bool found = worldCoins.TryGetValue(coinId, out coin);
            byte terminalState;
            uint terminalRevision;
            bool terminal = coinTerminals.TryGet(coinId, out terminalState, out terminalRevision)
                && terminalState != CoinTerminalState.Grounded;
            // #239 R2: "this coin is not here (any more)" has to be answered
            // differently from "you are too far away".  `Rejected` re-arms the claim,
            // so answering a missing coin that way is what made one client re-claim a
            // coin the host had already retired for as long as it stayed in the world.
            // Coin ids are allocated monotonically and never reused, so an id below
            // `nextCoinId` was minted here and cannot come back: final.  An id this
            // host never minted is only an unknown/stale claim and stays retryable.
            bool gone = terminal || (!found && coinId != 0u && coinId < nextCoinId);
            bool valid = found && !terminal && slot > 0 && slot <= 3;
            // #239 R1: `coin.position` is the entry pose, written once when the coin
            // entered the world (`RegisterHostWorldCoin`).  `LootEngine` throws the
            // pickup and `PickupMover` drags it afterwards
            // (decompiled/LootEngine.cs:85-96/:127), so the live transform is the only
            // pose that says where the coin is now; the registered pose is only the
            // fallback for a process whose display copy is gone.  Widening
            // `CoinClaimMaxDistanceSq` would accept claims from across the room instead
            // of fixing the pose.
            Vector2 registeredPos = found ? coin.position : at;
            Vector2 livePos = registeredPos;
            if (found && coin.pickup != null)
            {
                Vector2 live = coin.pickup.transform.position;
                if (IsFinite(live.x) && IsFinite(live.y)) livePos = live;
            }
            Vector2 claimerPos = at;
            int claimerFloor = coin != null ? coin.floor : myFloor;
            float poseAge = -1f;
            Peer player;
            if (valid && remotePlayers.TryGetValue(slot, out player) && player.hasPos)
            {
                // Validate against the authoritative pose, never against the
                // claim packet's own position - unless that sample is stale.  The
                // pose stream is unreliable, so under packet loss the host's
                // position for a running player can be a second behind; the coin's
                // identity, value and terminal state stay host-authoritative
                // either way, so an old sample must not turn a real pickup into a
                // rejection.
                claimerPos = player.lastPos;
                claimerFloor = player.floor;
                poseAge = Time.unscaledTime - player.poseUpdatedAt;
                if (poseAge > CoinClaimPoseFreshSeconds
                    && IsFinite(at.x) && IsFinite(at.y)
                    && (at - livePos).sqrMagnitude <= CoinClaimMaxDistanceSq)
                {
                    claimerPos = at;
                    coinClaimStalePoseAccepts++;
                }
            }
            // #20261129-5 / Batch3 #2: Tighten magnet exemption: never exempt personal coins or meta,
            // require mover.enabled, same room, and within 9u of livePos or registeredPos.
            bool coinMagnetWithin = false;
            if (found && !coin.isMeta && coin.personalOwnerSlot < 0 && coin.pickup != null)
            {
                PickupMover mover = coin.cachedMover != null ? coin.cachedMover : coin.pickup.GetComponent<PickupMover>();
                if (mover != null && mover.enabled
                    && ((claimerPos - livePos).sqrMagnitude <= CoinMagnetMaxDistanceSq
                        || (claimerPos - registeredPos).sqrMagnitude <= CoinMagnetMaxDistanceSq))
                {
                    Dungeonator.RoomHandler coinRoom = CoinAttractRoomAt(livePos);
                    Dungeonator.RoomHandler claimerRoom = CoinAttractRoomAt(claimerPos);
                    if (coinRoom == null || claimerRoom == null || ReferenceEquals(coinRoom, claimerRoom))
                        coinMagnetWithin = true;
                }
            }
            bool withinRange = (claimerPos - livePos).sqrMagnitude <= CoinClaimMaxDistanceSq
                || (claimerPos - registeredPos).sqrMagnitude <= CoinClaimMaxDistanceSq
                || coinMagnetWithin;
            // Meta currency also collects natively when its player leaves the room.
            if (!valid || claimerFloor != coin.floor
                || (!coin.isMeta && !withinRange)
                || IsCoopDown(slot))
            {
                coinCollectRejects++;
                if (coin != null) coin.claimRejects++;
                // #2361: a remote replica can have moved rooms since the last
                // spawn refresh. Repair its position, never relax the range gate.
                bool repairPose = valid && !withinRange && claimerFloor == coin.floor
                    && !coin.isMeta && coin.personalOwnerSlot < 0 && !IsCoopDown(slot)
                    && coin.phase == CoinPhaseGrounded && coin.pickup != null;
                // The rejection is recorded too: a duplicate of the same claim
                // gets the same answer instead of a second look.
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId,
                    Outcome = terminal ? (terminalState == CoinTerminalState.Collected
                        ? CoinClaimOutcome.GoneCollected : CoinClaimOutcome.GoneExpired)
                        : gone ? CoinClaimOutcome.RejectedGone : CoinClaimOutcome.Rejected,
                    ResultRevision = terminal ? terminalRevision : 0u,
                    Amount = coin != null ? coin.amount : 0 }, connection.handle);
                if (repairPose)
                {
                    ReleaseHostCoinAttract(coin, Time.unscaledTime);
                    if (coinTerminals.IssueGroundedPose(coin.coinId, ref coin.revision))
                        SendWorldPacket(BuildCoinSpawn(coin), connection.handle);
                }
                // #239 R1/R2 diagnostics: `live` is the pose the check used, `reg` the
                // registered entry pose (the old source of the check), `poseAge` the age
                // of the authoritative player sample (- = no sample), and `attempts` how
                // many claims this coin has been refused already (- = the coin is not in
                // this host's live set, so there is no per-coin count to report).
                if (ShouldLogCoinClaim()) LogBoth("Coin claim rejected: coin=" + coinId + " claim=" + claimId + " slot=" + slot
                    + " gone=" + (gone ? 1 : 0)
                    + " distance=" + Vector2.Distance(claimerPos, livePos).ToString("F1")
                    + " live=" + livePos + " reg=" + registeredPos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2"))
                    + " attempts=" + (coin != null ? coin.claimRejects.ToString() : "-")
                    + " floor=" + claimerFloor + "/" + (coin != null ? coin.floor : 0)
                    // #239 A evidence: dHP = how close the host's copy was to the host player,
                    // dHC = how close it was to the position this claimant reported, shared = drift
                    // from the registered pose, mover = does this process's coin carry PickupMover.
                    + " dHP=" + (GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null
                        ? Vector2.Distance(livePos, GameManager.Instance.PrimaryPlayer.CenterPosition).ToString("F1") : "-")
                    + " dHC=" + Vector2.Distance(livePos, at).ToString("F1")
                    + " shared=" + Vector2.Distance(livePos, registeredPos).ToString("F1")
                    + " mover=" + (coin != null && coin.pickup != null
                        && coin.pickup.GetComponent<PickupMover>() != null ? 1 : 0));
                return;
            }
            // #239 plan v5 §2 AC2 / A-G2: record the distance the accepted claim actually
            // produced (same quantity the 4-unit check used; the check itself is untouched).
            RecordCoinClaimAccepted(coinId, claimId, claimerPos, livePos, poseAge,
                coin != null ? coin.claimRejects : -1);
            // #239 R1 evidence: a coin that used to be refused now lands, with the
            // distance that the live pose produced next to the registered pose it was
            // measured against before.
            if (coin.claimRejects > 0 && coinClaimLateAccepts < 8)
            {
                coinClaimLateAccepts++;
                LogBoth("Coin claim accepted after " + coin.claimRejects + " refusals: coin=" + coinId
                    + " claim=" + claimId + " distance=" + Vector2.Distance(claimerPos, livePos).ToString("F1")
                    + " live=" + livePos + " reg=" + registeredPos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2")));
            }
            if (coin.isMeta)
            {
                // 元货币为每人独立拾取：对兼容旧协议的 claim 只回复 Accepted、不进本局账本、
                // 也不全局终态移除，防止删除主机与其余客机的同类霸权币。
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = 0, CommitSeq = 0UL,
                    CumulativeEarned = 0L, SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal },
                    connection.handle);
                metaCoinClaimsServed++;
                LogBoth("Meta coin " + coinId + " claim acknowledged for slot=" + slot
                    + " claim=" + claimId + " without global removal.");
                return;
            }
            if (coin.personalOwnerSlot >= 0)
                GrantPersonalCoinReturn(coin, (byte)slot, claimId, connection.handle);
            else
                GrantTeamIncome(coin, (byte)slot, claimId, connection.handle);
        }

        private void HandleCoinResult(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinResultPacketSize) return;
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = BitConverter.ToUInt32(packet, 6);
            result.CoinId = BitConverter.ToUInt32(packet, 10);
            result.Outcome = packet[14];
            result.ResultRevision = BitConverter.ToUInt32(packet, 15);
            result.Amount = BitConverter.ToUInt16(packet, 19);
            result.CommitSeq = BitConverter.ToUInt64(packet, 21);
            result.CumulativeEarned = BitConverter.ToInt64(packet, 29);
            CoinClaimTransaction txn;
            if (!clientClaims.TryGetValue(result.ClaimId, out txn)) return;
            if (!txn.ApplyResult(result))
            {
                // The state machine decides what a refused answer means: a coin mismatch
                // is terminal (`Mismatched`, set inside `ApplyResult`), anything else is
                // simply not this transaction's answer and changes nothing.
                // P0-3: an answer that names a different coin than this transaction claims
                // must end here rather than retry forever (that is what kept one colliding
                // pair repeating 472 times).  Slot-prefixed claim ids make it unreachable
                // between well-behaved participants; this is the belt-and-braces end.
                if (txn.State != CoinClaimTransaction.Mismatched) return;
                clientClaims.Remove(result.ClaimId);
                ReleaseRejectedCoinClaim(txn);
                coinClaimMismatched++;
                if (ShouldLogCoinClaim()) LogBoth("Coin claim " + result.ClaimId + " answer mismatched (answer coin="
                    + result.CoinId + " txn coin=" + txn.CoinId + "): transaction terminated, not retried");
                return;
            }
            clientClaims.Remove(result.ClaimId);
            if (txn.State == CoinClaimTransaction.Rejected) ReleaseRejectedCoinClaim(txn);
            // #239 R2: a final "the coin is gone" answer ends this coin on this process
            // too - the transaction is already gone and the replica is retired instead
            // of being re-claimed on the next touch.
            if (txn.State == CoinClaimTransaction.Gone) ReleaseRejectedCoinClaim(txn);
            // Successful receipts wait for the authoritative commit/removal.
            // Rejection only re-arms another claim; it never credits a wallet.
            if (ShouldLogCoinClaim()) LogBoth("Coin claim " + result.ClaimId + " answered: coin=" + result.CoinId + " outcome="
                + CoinClaimOutcome.Name(result.Outcome) + " commit=" + result.CommitSeq
                + " attempts=" + txn.Attempts
                + " (" + txn.Describe() + ")");
        }

        private byte[] BuildCoinResult(CoinClaimResult result)
        {
            byte[] packet = new byte[CoinResultPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinResult;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = result.ClaimId }.Put32(packet, 6);
            new StatsBytes { U32 = result.CoinId }.Put32(packet, 10);
            packet[14] = result.Outcome;
            new StatsBytes { U32 = result.ResultRevision }.Put32(packet, 15);
            new StatsBytes { U16 = (ushort)Mathf.Clamp((int)result.Amount, 0, 10000) }.Put16(packet, 19);
            new StatsBytes { U64 = result.CommitSeq }.Put64(packet, 21);
            new StatsBytes { U64 = unchecked((ulong)result.CumulativeEarned) }.Put64(packet, 29);
            return StampCoinPacket(packet);
        }

        private byte[] BuildClaimAnswer(uint claimId, uint coinId, byte outcome, uint revision, int amount,
            ulong commitSeq)
        {
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = claimId;
            result.CoinId = coinId;
            result.Outcome = outcome;
            result.ResultRevision = revision;
            result.Amount = amount;
            result.CommitSeq = commitSeq;
            return BuildCoinResult(result);
        }

        // ---- the single income commit path (plan 6.2) ----

        // Host side: turn one real collection into one cumulative commit, apply
        // it locally through the same path the receivers use, and publish it with
        // per-receiver delivery state.
        private void GrantTeamIncome(WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant)
        {
            TryRolloverHostCoins();
            if (coin == null || coinTerminals.IsTerminal(coin.coinId))
            {
                // P2-6 (H5): a claim whose coin is gone or already terminal used to return
                // here without any answer, so the claimant's transaction retried forever and
                // the coin was permanently lost to that player (the answer record may not
                // have survived a host change).  Every claim now gets a terminal answer: the
                // claim is rejected, the latch clears, and the transaction ends instead of
                // starving.  The wallet is untouched - nothing is minted.
                if (claimId != 0u)
                {
                    coinClaimTerminalRejects++;
                    // #239 R2: the coin is already terminal, so this answer is final:
                    // the claimant retires its replica instead of re-claiming a coin no
                    // commit can ever pay.
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin != null ? coin.coinId : 0u,
                        Outcome = terminalState == CoinTerminalState.Collected ? CoinClaimOutcome.GoneCollected
                            : terminalState == CoinTerminalState.Expired ? CoinClaimOutcome.GoneExpired
                            : CoinClaimOutcome.RejectedGone,
                        ResultRevision = terminalRevision,
                        Amount = coin != null ? coin.amount : 0,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            if (!coinTerminals.CanMarkTerminal(coin.coinId))
            {
                coinTerminalCapacityHolds++;
                return;
            }
            CoinOrigin origin = new CoinOrigin(coin.sourceEventId, coin.ordinal);
            uint contentHash = CommitContentHash(IncomeBranch(), incomeLedger.CommitSeq + 1UL,
                incomeLedger.TotalCommitted + coin.amount, coin.coinId, coin.sourceEventId, coin.ordinal);
            IncomeCommit commit;
            if (!incomeLedger.TryCommit(coin.amount, coin.coinId, collectorSlot, origin, contentHash, out commit))
            {
                // The source key is already paid (another origin announced the
                // same event) or the dedup memory is full: never mint twice.
                coinCollectRejects++;
                if (ShouldLogCoinClaim()) LogBoth("Income commit refused: coin=" + coin.coinId + " origin=" + origin
                    + " dup=" + incomeLedger.DuplicateSourceEvents
                    + " conflicts=" + incomeLedger.SourceConflicts
                    + " holds=" + incomeLedger.HistoryHolds);
                IncomeCommit paid;
                bool known = incomeLedger.TryGetSourceCommit(origin, out paid);
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = known ? CoinClaimOutcome.Duplicate : CoinClaimOutcome.Rejected,
                        ResultRevision = coinTerminals.RevisionOf(coin.coinId), Amount = coin.amount,
                        CommitSeq = known ? paid.CommitSeq : 0UL,
                        CumulativeEarned = known ? paid.CumulativeEarned : 0L,
                        SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
                }
                if (known)
                {
                    FinishCoin(coin, collectorSlot, paid.CommitSeq);
                    HostAnnounceCoinRemoval(coin.coinId);
                }
                return;
            }
            FinishCoin(coin, collectorSlot, commit.CommitSeq);
            commit.TerminalRevision = coin.revision;
            byte[] packet = BuildCoinGrant(commit, coin.amount);
            if (claimId != 0u)
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = commit.CommitSeq, CumulativeEarned = commit.CumulativeEarned,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            ApplyIncomeCommit(commit, true);
            BroadcastRunPacket(packet);
            RegisterPendingIncomeCommit(commit, packet);
            LogBoth("Income commit " + commit.CommitSeq + ": +" + coin.amount
                + " (collector=slot" + collectorSlot + " claim=" + claimId
                + " cumulative=" + commit.CumulativeEarned + " origin=" + commit.Origin + ")");
        }

        // Personal wallet-spilled coins (Loot Bag / SpawnCurrencyManual): synchronized so
        // every peer sees them drop and can even help rescue them, but collected value returns
        // strictly to `coin.personalOwnerSlot` without entering `incomeLedger` or duplicating
        // across teammates.
        private void GrantPersonalCoinReturn(WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant)
        {
            TryRolloverHostCoins();
            if (coin == null || coinTerminals.IsTerminal(coin.coinId))
            {
                if (claimId != 0u)
                {
                    coinClaimTerminalRejects++;
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin != null ? coin.coinId : 0u,
                        Outcome = terminalState == CoinTerminalState.Collected ? CoinClaimOutcome.GoneCollected
                            : terminalState == CoinTerminalState.Expired ? CoinClaimOutcome.GoneExpired
                            : CoinClaimOutcome.RejectedGone,
                        ResultRevision = terminalRevision,
                        Amount = coin != null ? coin.amount : 0,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            if (!coinTerminals.CanMarkTerminal(coin.coinId))
            {
                coinTerminalCapacityHolds++;
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = CoinClaimOutcome.Rejected,
                        ResultRevision = coin.revision,
                        Amount = coin.amount,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            FinishCoin(coin, collectorSlot, 0UL);
            if (claimId != 0u)
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = 0UL, CumulativeEarned = 0L,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            HostAnnounceCoinRemoval(coin.coinId);
            int ownerSlot = coin.personalOwnerSlot;
            int amount = Mathf.Clamp(coin.amount, 0, 10000);
            if (ownerSlot == 0)
            {
                if (amount > 0)
                {
                    PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                        ? GameManager.Instance.PrimaryPlayer : null;
                    if (hostPlayer != null && hostPlayer.carriedConsumables != null)
                    {
                        hostPlayer.carriedConsumables.Currency += amount;
                        personalCoinsReturned++;
                        // The owner credit, not the flight target, owns the personal cue.
                        try
                        {
                            CurrencyPickup source = coin.pickup != null ? coin.pickup : CoinPickupFromWire(coin.pickupObjectId);
                            if (source != null)
                                TryPlayCoinAudio(CoinPickupEventName(source.PickupObjectId), hostPlayer.gameObject);
                        }
                        catch (Exception) { /* Presentation cannot change the credit. */ }
                    }
                    else
                    {
                        hostDeferredPersonalCurrency += amount;
                        personalCoinsReturned++;
                    }
                }
            }
            else if (ownerSlot > 0 && amount > 0)
            {
                Peer ownerPeer = FindPeerBySlot(ownerSlot);
                Guid ownerParticipant = ownerPeer != null ? ownerPeer.participantId : coin.announcedBy;
                if (ownerPeer != null || ownerParticipant != Guid.Empty)
                {
                    Guid branch = IncomeBranch();
                    byte[] pkt = PersonalCoinRules.BuildPacket(Magic, ProtocolRevision,
                        PersonalCoinRules.SubTypeCredit, (byte)ownerSlot, collectorSlot,
                        branch, coin.coinId, coin.revision, amount);
                    if (ownerPeer != null) SendRunPacket(pkt, ownerPeer.handle);
                    PendingPersonalCoinCredit pending = new PendingPersonalCoinCredit();
                    pending.branch = branch;
                    pending.coinId = coin.coinId;
                    pending.revision = coin.revision;
                    pending.ownerSlot = ownerSlot;
                    pending.collectorSlot = collectorSlot;
                    pending.ownerParticipantId = ownerParticipant;
                    pending.amount = amount;
                    pending.packet = pkt;
                    pending.nextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
                    pending.attempts = ownerPeer != null ? 1 : 0;
                    pendingPersonalCoinCredits[coin.coinId] = pending;
                    personalCoinsReturned++;
                }
            }
            LogBoth("Personal coin " + coin.coinId + " returned: +" + amount
                + " to slot" + ownerSlot + " (collected by slot" + collectorSlot + ")");
        }

        private void HandleCoinPersonalCredit(byte[] packet, Peer connection)
        {
            if (!sessionStarted) return;
            byte subType, ownerSlot, collectorSlot;
            Guid branch;
            uint coinId, revision;
            int amount;
            if (!PersonalCoinRules.TryRead(packet, ProtocolRevision, out subType,
                out ownerSlot, out collectorSlot, out branch, out coinId, out revision, out amount)) return;
            Guid localBranch = IncomeBranch();
            if (localBranch == Guid.Empty || !branch.Equals(localBranch)) return;
            if (subType == PersonalCoinRules.SubTypeCredit)
            {
                if (!IsClient || mySlot <= 0 || ownerSlot != mySlot) return;
                PlayerController localPlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (localPlayer == null || localPlayer.carriedConsumables == null) return;
                if (personalCoinCreditDedup.TryClaimCredit(branch, localBranch, mySlot, ownerSlot, coinId, amount))
                {
                    localPlayer.carriedConsumables.Currency += amount;
                    personalCoinsCreditsApplied++;
                    try { TryPlayCoinAudio(PersonalCoinPickupEventName(coinId, revision, ownerSlot, amount), localPlayer.gameObject); }
                    catch (Exception) { /* Still acknowledge the credited coin. */ }
                    LogBoth("Personal coin credit applied: coin=" + coinId + " +" + amount
                        + " (collected by slot" + collectorSlot + ")");
                }
                byte[] ack = PersonalCoinRules.BuildPacket(Magic, ProtocolRevision,
                    PersonalCoinRules.SubTypeAck, ownerSlot, collectorSlot,
                    localBranch, coinId, revision, amount);
                SendRunPacket(ack, manualPeer);
                return;
            }
            if (subType == PersonalCoinRules.SubTypeAck)
            {
                if (!hosting || connection == null || connection.assignedSlot != ownerSlot) return;
                PendingPersonalCoinCredit pending;
                if (pendingPersonalCoinCredits.TryGetValue(coinId, out pending)
                    && pending.revision == revision
                    && pending.branch.Equals(branch)
                    && (pending.ownerParticipantId == Guid.Empty
                        || pending.ownerParticipantId.Equals(connection.participantId)))
                {
                    pendingPersonalCoinCredits.Remove(coinId);
                }
            }
        }

        // #239 A-G2: accepted-claim distance statistics (ring of 32 + max/last/count).  Evidence
        // only: no branch reads these values, and the claim decision above stays the 4-unit check.
        private void RecordCoinClaimAccepted(uint coinId, uint claimId, Vector2 claimerPos, Vector2 livePos, float poseAge, int refusals)
        {
            float distance = Vector2.Distance(claimerPos, livePos);
            coinClaimAcceptCount++;
            coinClaimAcceptDistanceLast = distance;
            if (distance > coinClaimAcceptDistanceMax) coinClaimAcceptDistanceMax = distance;
            coinClaimAcceptDistances[coinClaimAcceptRing] = distance;
            coinClaimAcceptRing = (coinClaimAcceptRing + 1) % coinClaimAcceptDistances.Length;
            if (ShouldLogCoinClaim())
                LogBoth("Coin claim accepted: coin=" + coinId + " claim=" + claimId
                    + " distance=" + distance.ToString("F1")
                    + " live=" + livePos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2"))
                    + " attempts=" + (refusals >= 0 ? refusals.ToString() : "-"));
        }

        private void RecordAndSendClaimAnswer(CoinClaimResult result, PeerHandle claimant)
        {
            CoinClaimResult stored;
            bool duplicate;
            if (!coinClaims.RecordOrAnswer(result, out stored, out duplicate) && !duplicate)
                coinClaimRejects++;
            if (claimant.IsValid) SendWorldPacket(BuildCoinResult(duplicate ? stored : result), claimant);
        }

        // The claimed coin becomes a terminal state and stops existing as a live
        // object; a late spawn/adopt for it is refused by the terminal ledger.
        // The collect animation is registered here, while the display copy still
        // resolves: removing the record first would leave the native coin in the
        // world with no flight to take it away.
        private void FinishCoin(WorldCoin coin, byte collectorSlot, ulong commitSeq)
        {
            if (!coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Collected, commitSeq)) return;
            coin.revision = coinTerminals.RevisionOf(coin.coinId);
            coin.phase = CoinPhaseCollected;
            coin.collectorSlot = collectorSlot;
            StartCoinFlight(coin.coinId, collectorSlot);
            worldCoins.Remove(coin.coinId);
        }

        // Every process (host included) applies a commit through exactly this
        // function: the applicator decides, the native wallet and the journal are
        // the only side effects.
        private void ApplyIncomeCommit(IncomeCommit commit, bool hostSide)
        {
            if (commit.BranchId != IncomeBranch())
            {
                incomeStaleBranchRejects++;
                if (incomeStaleBranchRejects <= 3 || incomeStaleBranchRejects % 50 == 0)
                    LogBoth("Income commit " + commit.CommitSeq + " refused: branch "
                        + WireSessionKey.ShortId(commit.BranchId) + " != local "
                        + WireSessionKey.ShortId(IncomeBranch())
                        + " (wallet=" + WireSessionKey.ShortId(LocalWallet().BranchId) + ")");
                return;
            }
            WalletApplication wallet = LocalWallet();
            bool ready = IncomeApplicationReady();
            bool importTerminal = !hostSide && commit.CoinId != 0u
                && commit.TerminalRevision > coinTerminals.CutRevision;
            if (!hostSide && commit.CoinId != 0u && (commit.TerminalRevision == 0u
                || (importTerminal && !coinTerminals.CanInstallTerminal(commit.CoinId,
                    CoinTerminalState.Collected, commit.TerminalRevision))))
            {
                HoldCoinGrant();
                return;
            }
            IncomeApplyResult result = IncomeApplicator.Apply(wallet, commit, ready);
            switch (result.Outcome)
            {
                case IncomeOutcome.Rejected:
                    incomeProtocolErrors++;
                    return;
                case IncomeOutcome.StaleBranch:
                    incomeStaleBranchRejects++;
                    return;
                case IncomeOutcome.ProtocolError:
                    // Same commit number, different cumulative: this process and
                    // the host disagree about the commit, so it must not credit.
                    incomeProtocolErrors++;
                    RequestIncomeBaseline("protocol-error");
                    return;
                case IncomeOutcome.RecoverRequired:
                    incomeRecoverRequired++;
                    RequestIncomeBaseline("cumulative-regression");
                    return;
                case IncomeOutcome.PendingNotReady:
                    incomePendingNotReady++;
                    return;
                case IncomeOutcome.Covered:
                    incomeCoveredDuplicates++;
                    break;
                case IncomeOutcome.Applied:
                    incomeAppliedCommits++;
                    if (result.Delta != 0L)
                    {
                        PlayerController player = GameManager.Instance != null
                            ? GameManager.Instance.PrimaryPlayer : null;
                        if (player != null && player.carriedConsumables != null)
                            player.carriedConsumables.Currency += (int)Math.Min(result.Delta, int.MaxValue);
                        incomeAppliedDelta += result.Delta;
                    }
                    break;
            }
            if (importTerminal)
            {
                bool alreadyTerminal = coinTerminals.IsTerminal(commit.CoinId);
                if (!coinTerminals.InstallTerminal(commit.CoinId, CoinTerminalState.Collected, commit.TerminalRevision))
                { HoldCoinGrant(); return; }
                if (!alreadyTerminal) StartCoinFlight(commit.CoinId, commit.CollectorSlot);
            }
            if (result.NeedsPersist || wallet.Persist != PersistState.Clean) RequestIncomePersist();
            else if (IsClient) SendIncomeAck(commit.CommitSeq, AckDurable);
            // A grant that arrived before the baseline is held, not dropped: the
            // retransmission or the baseline install will finish it.
        }

        private void HoldCoinGrant()
        {
            coinTerminalCapacityHolds++;
            incomeBaselineInstalled = false;
            liveCoinsInstalled = false;
            if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-grant-incomplete");
            RequestIncomeBaseline("coin-grant-ledger");
        }

        private void HandleCoinGrant(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinGrantPacketSize) return;
            IncomeCommit commit = new IncomeCommit();
            commit.BranchId = EnvelopeCodec.ReadGuid(packet, 6);
            commit.CommitSeq = BitConverter.ToUInt64(packet, 22);
            commit.CumulativeEarned = BitConverter.ToInt64(packet, 30);
            commit.CoinId = BitConverter.ToUInt32(packet, 38);
            commit.ContentHash = BitConverter.ToUInt32(packet, 42);
            commit.CollectorSlot = packet[48];
            commit.SourceEventId = BitConverter.ToUInt64(packet, 49);
            commit.Ordinal = BitConverter.ToUInt32(packet, 57);
            commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);
            if (!commit.IsValid)
            {
                incomeProtocolErrors++;
                return;
            }
            ApplyIncomeCommit(commit, false);
            if (!incomeBaselineInstalled) RequestIncomeBaseline("grant-before-baseline");
        }

        private byte WalletAckState()
        {
            WalletApplication wallet = LocalWallet();
            if (wallet.Persist == PersistState.Dirty || wallet.Persist == PersistState.Persisting
                || wallet.Persist == PersistState.Failed)
                return AckInMemory;
            return AckDurable;
        }

        // ---- per-receiver delivery and acknowledgement (plan 6.3/6.4) ----

        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet)
        {
            PendingIncomeCommit pending = new PendingIncomeCommit();
            pending.commitSeq = commit.CommitSeq;
            pending.cumulativeEarned = commit.CumulativeEarned;
            pending.coinId = commit.CoinId;
            pending.packet = packet;
            pending.created = Time.unscaledTime;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer.assignedSlot <= 0 || peer.assignedSlot > 3) continue;
                if (peer.lastRx >= PeerTimeout) continue;
                PendingIncomeDelivery delivery = new PendingIncomeDelivery(
                    commit.CommitSeq, commit.CumulativeEarned, commit.CoinId, commit.CollectorSlot);
                delivery.Slot = (byte)peer.assignedSlot;
                delivery.Incarnation = peer.incarnationId;
                delivery.NextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
                pending.deliveries.Add(delivery);
            }
            pendingIncomeCommits[commit.CommitSeq] = pending;
        }

        private void HandleCoinGrantAck(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection, true)) return;
            if (!hosting || packet.Length != CoinGrantAckPacketSize) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            ulong durableCommit = BitConverter.ToUInt64(packet, 30);
            long durableEarned = BitConverter.ToInt64(packet, 38);
            uint walletRevision = BitConverter.ToUInt32(packet, 46);
            byte state = packet[50];
            // A baseline request (or a receiver that says its watermark is
            // inconsistent) is served first and deliberately before the branch
            // check: a client that has not installed a baseline yet does not know
            // this host's branch, which is exactly why it is asking.
            if (state == AckNeedBaseline || state == AckRecoverRequired)
            {
                if (connection != null)
                {
                    SendIncomeBaseline(connection, state == AckRecoverRequired ? "recover-required" : "need-baseline");
                    if (state == AckRecoverRequired) incomeRecoverRequired++;
                }
                return;
            }
            // The acknowledgement names its branch and its receiver: an ACK for
            // another branch, from an endpoint whose incarnation changed, or for
            // a commit this host never minted is refused (plan 6.4 rule 4).
            if (!branch.Equals(IncomeBranch()))
            {
                incomeAcksRejected++;
                return;
            }
            if (walletRevision == 0u)
            {
                // No wallet revision means no applied commit: this endpoint has
                // nothing to acknowledge.
                incomeAcksRejected++;
                return;
            }
            if (durableEarned < 0L || commitSeq > incomeLedger.CommitSeq)
            {
                // An acknowledgement for a commit this host never published, or
                // with a negative watermark, is refused (plan 6.4 rule 4).
                incomeAcksRejected++;
                return;
            }
            PendingIncomeCommit pending;
            if (!pendingIncomeCommits.TryGetValue(commitSeq, out pending)) return;
            for (int i = 0; i < pending.deliveries.Count; i++)
            {
                PendingIncomeDelivery delivery = pending.deliveries[i];
                if (connection == null || delivery.Slot != connection.assignedSlot) continue;
                if (!delivery.Incarnation.Equals(connection.incarnationId))
                {
                    incomeAcksRejected++;
                    return;
                }
                if (durableCommit >= delivery.CommitSeq)
                {
                    delivery.State = DeliveryState.Durable;
                    incomeAcksDurable++;
                }
                else
                {
                    // Applied in memory but not yet in the file: the delivery
                    // stays open and the host keeps retransmitting until the
                    // durable watermark covers it.
                    delivery.State = DeliveryState.InFlight;
                    incomeAcksSent++;
                }
                RetireFinishedDeliveries(commitSeq, pending);
                return;
            }
        }

        private void RetireFinishedDeliveries(ulong commitSeq, PendingIncomeCommit pending)
        {
            for (int i = 0; i < pending.deliveries.Count; i++)
                if (pending.deliveries[i].State == DeliveryState.Pending
                    || pending.deliveries[i].State == DeliveryState.InFlight)
                    return;
            pendingIncomeCommits.Remove(commitSeq);
            incomeDeliveriesRetired++;
        }

        private void SendIncomeAck(ulong commitSeq, byte state)
        {
            if (!IsClient || mySlot <= 0 || !sessionStarted) return;
            WalletApplication wallet = LocalWallet();
            byte[] packet = new byte[CoinGrantAckPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinGrantAck;
            packet[5] = ProtocolRevision;
            Array.Copy(IncomeBranch().ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = wallet.DurableAppliedCommit }.Put64(packet, 30);
            new StatsBytes { U64 = unchecked((ulong)wallet.DurableAppliedEarned) }.Put64(packet, 38);
            new StatsBytes { U32 = wallet.WalletRevision }.Put32(packet, 46);
            packet[50] = state;
            incomeAcksSent++;
            SendRunPacket(StampCoinPacket(packet), manualPeer);
        }

        // ---- wallet persistence: the durable watermark may never lead the file ----

        private void RequestIncomePersist()
        {
            WalletApplication wallet = LocalWallet();
            persistCommitSeq = wallet.InMemoryAppliedCommit;
            persistCumulative = wallet.InMemoryAppliedEarned;
            if (!incomePersistPending && !incomePersistInFlight)
                incomePersistAt = Math.Max(incomePersistAt, Time.unscaledTime + RecoveryPersistSeconds);
            incomePersistPending = true;
        }

        // Bounded, coalescing I/O: at most one write is outstanding and only the
        // newest watermark is written, because the watermark is cumulative and
        // therefore redoable (plan 6.3).  A failed write never advances the
        // durable watermark and never lets an ACK claim it.
        private void TickIncomePersist(float now)
        {
            CompleteIncomeRecoveryWrite(now);
            if (incomeRecoveryWrite != null || now < incomePersistAt
                || (!incomePersistPending && (failedIncomeJournalBytes == null
                    || failedIncomeJournalBranch != LocalWallet().BranchId))) return;
            if (incomePersistPending)
            {
                WalletApplication wallet = LocalWallet();
                writingIncomeWallet = wallet;
                writingIncomeBranch = wallet.BranchId;
                writingIncomeCommit = persistCommitSeq;
                writingIncomeCumulative = persistCumulative;
                incomeRecoveryWrite = WriteIncomeJournal(wallet, writingIncomeCommit, writingIncomeCumulative);
                wallet.MarkPersistStarted();
            }
            else
            {
                writingIncomeWallet = null;
                writingIncomeBranch = failedIncomeJournalBranch;
                writingIncomePayload = failedIncomeJournalBytes;
                incomeRecoveryWrite = recoveryFileWriter.Enqueue(failedIncomeJournalPath, RecoveryKindIncome, writingIncomePayload);
            }
            incomePersistPending = false;
            incomePersistInFlight = true;
            incomePersistAt = now + RecoveryPersistSeconds;
        }

        private void WaitForIncomeRecoveryWrite()
        {
            if (incomeRecoveryWrite == null) return;
            recoveryFileWriter.Wait(incomeRecoveryWrite);
            CompleteIncomeRecoveryWrite(Time.unscaledTime);
        }

        private void CompleteIncomeRecoveryWrite(float now)
        {
            if (incomeRecoveryWrite == null || !recoveryFileWriter.IsCompleted(incomeRecoveryWrite)) return;
            var write = incomeRecoveryWrite;
            var wallet = writingIncomeWallet;
            incomeRecoveryWrite = null;
            writingIncomeWallet = null;
            incomePersistInFlight = false;
            if (write.Error != null)
            {
                failedIncomeJournalBytes = writingIncomePayload;
                failedIncomeJournalPath = write.Path;
                failedIncomeJournalBranch = writingIncomeBranch;
                incomePersistFailures++;
                incomePersistAttempts++;
                incomePersistAt = now + IncomePersistRetrySeconds
                    * (incomePersistAttempts > IncomePersistMaxAttempts ? 4f : 1f);
            }
            else
            {
                if (write.Path == failedIncomeJournalPath)
                {
                    failedIncomeJournalBytes = null;
                    failedIncomeJournalPath = null;
                    failedIncomeJournalBranch = Guid.Empty;
                }
                incomePersistAttempts = 0;
            }
            writingIncomePayload = null;
            if (!ReferenceEquals(wallet, LocalWallet()) || wallet.BranchId != writingIncomeBranch)
            {
                if (write.Error != null) LogBoth("Retired income journal write failed: " + write.Error.Message);
                return;
            }
            if (write.Error != null)
            {
                wallet.MarkPersistFailed();
                if (incomePersistAttempts == 1 || incomePersistAttempts % 10 == 0)
                    LogBoth("Income journal write failed (" + incomePersistAttempts + "): " + write.Error.Message
                        + " - the durable watermark stays at " + wallet.DurableAppliedCommit
                        + "/" + wallet.DurableAppliedEarned);
                // A commit applied in memory but not yet in the file is still a
                // real credit; it just must not be acknowledged as durable.
                incomePersistPending = true;
                return;
            }
            wallet.MarkPersistCompleted(writingIncomeCommit, writingIncomeCumulative);
            incomePersistPending = wallet.InMemoryAppliedCommit != writingIncomeCommit
                || wallet.InMemoryAppliedEarned != writingIncomeCumulative;
            if (incomePersistPending)
            {
                wallet.Persist = PersistState.Dirty;
                wallet.DeltaSincePersist = wallet.InMemoryAppliedEarned - writingIncomeCumulative;
                persistCommitSeq = wallet.InMemoryAppliedCommit;
                persistCumulative = wallet.InMemoryAppliedEarned;
            }
            incomePersistWrites++;
            if (IsClient) SendIncomeAck(writingIncomeCommit, AckDurable);
        }

        private RecoveryFileWriter.Write WriteIncomeJournal(WalletApplication wallet, ulong commitSeq, long cumulative)
        {
            byte[] payload = new byte[16 + 8 + 8 + 4 + 4];
            Array.Copy(wallet.BranchId.ToByteArray(), 0, payload, 0, 16);
            new StatsBytes { U64 = commitSeq }.Put64(payload, 16);
            new StatsBytes { U64 = unchecked((ulong)cumulative) }.Put64(payload, 24);
            new StatsBytes { U32 = wallet.WalletRevision }.Put32(payload, 32);
            new StatsBytes { U32 = (uint)participantId.GetHashCode() }.Put32(payload, 36);
            writingIncomePayload = payload;
            return recoveryFileWriter.Enqueue(IncomeJournalPath(), RecoveryKindIncome, payload);
        }

        // The durable layer is reconciled, never raised: if this process's own
        // income journal is *behind* the wallet that was just restored from a
        // checkpoint, the file - not the in-memory value - is what a durable ACK
        // may claim (plan 6.3: an ACK never leads the file).  A journal from
        // another branch or ahead of the wallet is ignored.
        private void ReconcileIncomeJournal(WalletApplication preparedWallet = null)
        {
            WaitForIncomeRecoveryWrite();
            WalletApplication wallet = preparedWallet ?? LocalWallet();
            byte[] payload;
            try
            {
                payload = ReadRecoveryFile(IncomeJournalPath(), RecoveryKindIncome);
            }
            catch (Exception e)
            {
                LogBoth("Income journal unreadable: " + e.Message);
                return;
            }
            if (payload == null || payload.Length < 36) return;
            Guid branch = EnvelopeCodec.ReadGuid(payload, 0);
            ulong commitSeq = BitConverter.ToUInt64(payload, 16);
            long cumulative = BitConverter.ToInt64(payload, 24);
            if (!branch.Equals(wallet.BranchId) || cumulative < 0L)
            {
                LogBoth("Income journal belongs to another branch (file=" + WireSessionKey.ShortId(branch)
                    + " wallet=" + WireSessionKey.ShortId(wallet.BranchId) + "); ignored.");
                return;
            }
            if (commitSeq >= wallet.DurableAppliedCommit && cumulative >= wallet.DurableAppliedEarned)
                return;
            incomeJournalLagging++;
            wallet.AdoptDurableWatermark(commitSeq, cumulative);
            LogBoth("Income journal lags the restored wallet: durable watermark lowered to "
                + commitSeq + "/" + cumulative + " so no ACK can lead the file.");
        }

        // ---- income baseline (plan 6.5: income, live coins and the terminal cut
        // are installed by one Ready) ----

        private void RequestIncomeBaseline(string reason)
        {
            if (!IsClient || mySlot <= 0) return;
            float now = Time.unscaledTime;
            if (now < coinBaselineRequestAt) return;
            coinBaselineRequestAt = now + CoinBaselineRequestSeconds;
            SendIncomeAck(LocalWallet().InMemoryAppliedCommit, AckNeedBaseline);
            LogBoth("Income baseline requested (" + reason + ").");
        }

        private void HandleCoinBaseline(byte[] packet)
        {
            ulong generation;
            if (!IsClient || !UnpackCoinPacket(ref packet, out generation)) return;
            // Smallest legal baseline: header + branch/commit/cumulative/cut +
            // the two zero counts (46B), so an empty baseline is not mistaken
            // for a truncated one.
            if (!IsClient || packet.Length < 46) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            if (branch == Guid.Empty)
            {
                incomeStaleBranchRejects++;
                return;
            }
            if (generation < coinNamespace && LocalWallet().BranchId.Equals(branch)) return;
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            long cumulative = BitConverter.ToInt64(packet, 30);
            uint cutRevision = BitConverter.ToUInt32(packet, 38);
            int offset = 42;
            int terminalCount = BitConverter.ToUInt16(packet, offset);
            offset += 2;
            if (terminalCount < 0 || offset + terminalCount * CoinBaselineTerminalSize + 2 > packet.Length)
            {
                incomeProtocolErrors++;
                return;
            }
            int coinOffset = offset + terminalCount * CoinBaselineTerminalSize;
            int coinCount = BitConverter.ToUInt16(packet, coinOffset);
            coinOffset += 2;
            if (coinCount < 0 || coinOffset + coinCount * CoinBaselineCoinSize > packet.Length)
            {
                incomeProtocolErrors++;
                return;
            }
            if (!ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount))
            {
                incomeProtocolErrors++;
                RequestIncomeBaseline("conflicting-coin-baseline");
                return;
            }
            // The branch is the host's to name: the wire session, epoch and floor
            // were already checked by the envelope gate, and adopting this branch
            // is what makes every later grant and ACK address one namespace.
            installingCoinNamespace = generation;
            try
            {
                InstallIncomeBaseline(commitSeq, cumulative, cutRevision, packet, offset, terminalCount,
                    coinOffset, coinCount, branch);
            }
            finally { installingCoinNamespace = 0; }
        }

        private static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount)
        {
            if (coinCount == 0) return true;
            Dictionary<uint, int> firstRows = new Dictionary<uint, int>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                uint coinId = BitConverter.ToUInt32(packet, at);
                if (coinId == 0u) return false; // World entity ID; the pickup slot at +4 may be zero.
                int first;
                if (!firstRows.TryGetValue(coinId, out first))
                {
                    firstRows.Add(coinId, at);
                    continue;
                }
                // Counts/bounds were checked by the receiver. The final two
                // bytes are reserved; all other content must agree for one ID.
                for (int field = 4; field < CoinBaselineCoinSize - 2; field++)
                    if (packet[first + field] != packet[at + field]) return false;
            }
            return true;
        }

        private void InstallIncomeBaseline(ulong commitSeq, long cumulative, uint cutRevision,
            byte[] packet, int terminalOffset, int terminalCount, int coinOffset, int coinCount, Guid branch)
        {
            WalletApplication wallet = LocalWallet();
            bool crossBranch = !wallet.BranchId.Equals(branch)
                || (incomeBranchAuthority != Guid.Empty && !incomeBranchAuthority.Equals(branch));
            if (wallet.BranchId == branch)
            {
                // A delayed baseline is not a rollback authorization. Keep both
                // the native balance and its watermark monotonic in this branch.
                if (commitSeq < wallet.InMemoryAppliedCommit)
                {
                    SendIncomeAck(commitSeq, wallet.DurableAppliedCommit >= commitSeq ? AckDurable : AckInMemory);
                    return;
                }
                if ((commitSeq == wallet.InMemoryAppliedCommit && cumulative != wallet.InMemoryAppliedEarned)
                    || cumulative < wallet.InMemoryAppliedEarned)
                {
                    incomeRecoverRequired++;
                    SendIncomeAck(wallet.InMemoryAppliedCommit, AckRecoverRequired);
                    return;
                }
            }
            // Resolve the whole live set before adopting its wallet or retiring any current coin.
            CurrencyPickup[] templates = coinCount == 0 ? null : new CurrencyPickup[coinCount];
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                templates[i] = CoinPickupFromWire(BitConverter.ToUInt16(packet, at + 4));
                if (templates[i] == null)
                {
                    incomeProtocolErrors++;
                    RequestIncomeBaseline("unknown-coin-pickup");
                    return;
                }
            }
            CoinTerminalLedger prepared;
            if (!TryPrepareBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount,
                cutRevision, out prepared, crossBranch))
            {
                incomeBaselineInstalled = false;
                liveCoinsInstalled = false;
                if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-baseline-ledger");
                SendIncomeAck(wallet.InMemoryAppliedCommit, AckNeedBaseline);
                return;
            }
            // From here on this process speaks the host's income namespace, and
            // so does its wallet: a wallet that kept a locally derived branch
            // would refuse every commit the host mints under its own branch.
            incomeBranchAuthority = branch;
            // Invalidate the previous namespace before publishing the new income
            // and coin installs. A later Tick must not cancel this very baseline.
            BeginRecoveryBarrier("income-baseline", (ushort)(IsClient ? myFloor : hostFloorCounter));
            bool ready = IncomeApplicationReady(true);
            // Empty and restored baselines install live floor state too. Defer
            // before resetting the wallet, adopting its watermark or sending ACK.
            if (!ready)
            {
                incomePendingNotReady++;
                return;
            }
            bool branchChanged = !wallet.BranchId.Equals(branch);
            if (branchChanged)
            {
                if (incomeWalletRestored)
                {
                    // This wallet was restored from another branch's snapshot (a
                    // host continuation, or a reconnect across a rollback): the
                    // native wallet already contains that snapshot's income, so
                    // the baseline is adopted and never credited again.
                    wallet.Reset(participantId, branch);
                    wallet.AdoptPendingBaseline(commitSeq, cumulative, baselineIdFrom(branch, commitSeq, cumulative));
                    incomeBaselineId = wallet.PendingBaselineId;
                    incomeBaselineInstalled = true;
                    incomeBaselineRelabels++;
                    InstallBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount,
                        cutRevision, prepared, templates, crossBranch);
                    LogBoth("Income baseline adopted across branches: branch=" + WireSessionKey.ShortId(branch)
                        + " commit=" + commitSeq + " cumulative=" + cumulative + " (" + wallet.Describe() + ")");
                    RequestIncomePersist();
                    SendIncomeAck(commitSeq, AckInMemory);
                    return;
                }
                // A fresh participant that only ran a local placeholder wallet:
                // restart it under the host's branch.  Its watermark is zero, so
                // the baseline below is what credits the team cumulative.
                wallet.Reset(participantId, branch);
            }
            if (commitSeq != 0UL)
            {
                // A joining participant is authorized for the team income of the
                // run (the preserved C policy), and the install is the one place
                // that may credit a whole cumulative at once - through the same
                // applicator, so a wallet that already covers it credits nothing.
                uint contentHash = CommitContentHash(branch, commitSeq, cumulative, 0u, 0UL, 0u);
                IncomeCommit baseline = SyntheticCommit(branch, commitSeq, cumulative, 0u, contentHash);
                IncomeApplyResult result = IncomeApplicator.Apply(wallet, baseline, ready);
                if (result.Outcome == IncomeOutcome.PendingNotReady)
                {
                    incomePendingNotReady++;
                    return;
                }
                if (result.Outcome == IncomeOutcome.ProtocolError
                    || result.Outcome == IncomeOutcome.RecoverRequired)
                {
                    // The file and the host disagree: adopt the host's baseline
                    // explicitly (it is the authority) but keep the count.
                    incomeRecoverRequired++;
                }
                else if (result.Delta != 0L && ready)
                {
                    PlayerController player = GameManager.Instance != null
                        ? GameManager.Instance.PrimaryPlayer : null;
                    if (player != null && player.carriedConsumables != null)
                        player.carriedConsumables.Currency += (int)Math.Min(result.Delta, int.MaxValue);
                    incomeAppliedDelta += result.Delta;
                }
            }
            incomeBaselineId = baselineIdFrom(branch, commitSeq, cumulative);
            wallet.AdoptPendingBaseline(commitSeq, cumulative, incomeBaselineId);
            incomeBaselineInstalled = true;
            incomeBaselineInstalls++;
            InstallBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount, cutRevision, prepared, templates, crossBranch);
            LogBoth("Income baseline installed: branch=" + WireSessionKey.ShortId(branch)
                + " commit=" + commitSeq + " cumulative=" + cumulative
                + " cut=" + cutRevision + " terminals=" + terminalCount + " coins=" + coinCount
                + " (" + wallet.Describe() + ")");
            RequestIncomePersist();
            SendIncomeAck(commitSeq, AckInMemory);
        }

        private bool TryPrepareBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, out CoinTerminalLedger prepared,
            bool replaceCoinNamespace = false)
        {
            List<CoinTerminalLedger.Record> terminals = new List<CoinTerminalLedger.Record>();
            for (int i = 0; i < terminalCount; i++)
            {
                int at = terminalOffset + i * CoinBaselineTerminalSize;
                terminals.Add(new CoinTerminalLedger.Record {
                    CoinId = BitConverter.ToUInt32(packet, at),
                    Revision = BitConverter.ToUInt32(packet, at + 4), State = packet[at + 8]
                });
            }
            HashSet<uint> liveIds = new HashSet<uint>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                if (BitConverter.ToUInt16(packet, at + 32) == (ushort)(IsClient ? myFloor : hostFloorCounter))
                    liveIds.Add(BitConverter.ToUInt32(packet, at));
            }
            CoinTerminalLedger source = (replaceCoinNamespace || installingCoinNamespace > coinNamespace)
                ? new CoinTerminalLedger() : coinTerminals;
            return source.TryPrepareBaseline(terminals, liveIds, cutRevision,
                coinSnapshotApplying ? (uint?)coinSnapshotRevisionBoundary : null, out prepared);
        }

        // The terminal prefix, the live-coin set and the cut are part of the same
        // install as the watermark: past the cut the host guarantees an old
        // datagram cannot arrive, so the ledger may forget those records.
        private void InstallBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, CoinTerminalLedger prepared, CurrencyPickup[] templates,
            bool replaceCoinNamespace = false)
        {
            incomeBaselineInstalled = false;
            liveCoinsInstalled = false;
            try
            {
                coinTerminals.InstallPreparedBaseline(prepared);
                replacingCoinNamespace = replaceCoinNamespace || installingCoinNamespace > coinNamespace;
                if (replacingCoinNamespace)
                {
                    coinNamespace = installingCoinNamespace > 0 ? installingCoinNamespace : 1;
                    clientClaims.Clear();
                    foreach (AnnouncedCoin announced in announcedCoins.Values)
                    {
                        announced.adoptedCoinId = 0;
                        announced.adoptedRevision = 0;
                    }
                    foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);
                    coinFlights.Clear();
                }
                if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount, templates)) return;
                liveCoinsInstalled = true;
                incomeBaselineInstalled = true;
                incomeInstalledNamespace = recoveryReadiness.Current;
                int compacted = coinTerminals.CompactBehindCut(cutRevision);
                if (compacted > 0)
                    LogBoth("Coin terminal ledger compacted behind cut " + cutRevision
                        + " (dropped=" + compacted + ", " + coinTerminals.Describe() + ")");
                TryCompleteAllAdoptedCoins();
            }
            finally
            {
                replacingCoinNamespace = false;
                // A previously ready barrier is latched; incomplete replacement
                // must revoke it as well as clearing the per-domain flags.
                if (!liveCoinsInstalled && recoveryReadiness.GameplayAllowed)
                    recoveryReadiness.CancelInstall("live-coin-baseline-incomplete");
            }
        }

        private static Guid baselineIdFrom(Guid branch, ulong commitSeq, long cumulative)
        {
            byte[] bytes = new byte[16];
            Array.Copy(branch.ToByteArray(), 0, bytes, 0, 16);
            byte[] numbers = new byte[16];
            new StatsBytes { U64 = commitSeq }.Put64(numbers, 0);
            new StatsBytes { U64 = unchecked((ulong)cumulative) }.Put64(numbers, 8);
            for (int i = 0; i < 16; i++) bytes[i] ^= numbers[i];
            bytes[0] ^= 0x52; bytes[1] ^= 0x33; // "R3"
            return new Guid(bytes);
        }

        private bool ApplyLiveCoinBaseline(byte[] packet, int coinOffset, int coinCount, CurrencyPickup[] templates)
        {
            // Live coins are floor state: the install replaces this process's
            // grounded set for the baseline's floor and leaves the income
            // watermark untouched.
            List<uint> keep = new List<uint>();
            bool complete = true;
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                uint coinId = BitConverter.ToUInt32(packet, at);
                ushort floor = BitConverter.ToUInt16(packet, at + 32);
                if (floor != (ushort)(IsClient ? myFloor : hostFloorCounter)) continue;
                WorldCoin existing;
                worldCoins.TryGetValue(coinId, out existing);
                if (coinTerminals.IsTerminal(coinId))
                {
                    if (existing != null && existing.phase == CoinPhaseGrounded) DestroyCoinReplica(coinId);
                    continue;
                }
                keep.Add(coinId);
                uint revision = BitConverter.ToUInt32(packet, at + 16);
                // Baselines are sequenced against each other. For an equal
                // revision the snapshot follows the spawn, but a newer spawn
                // may already have arrived while this snapshot was in flight.
                bool keepPose = !replacingCoinNamespace && existing != null && existing.revision > revision;
                if (keepPose) revision = existing.revision;
                bool suppressMeta = MetaCoinRules.ShouldSuppressClientMetaReplica(localCollectedMetaCoins.Contains(coinId));
                // Native meta pickup removes the display, not its grounded row.
                // Keep its newer pose clock, but still validate and admit the row.
                if (suppressMeta && !replacingCoinNamespace && revision != 0u)
                    revision = Math.Max(revision, coinTerminals.RevisionOf(coinId));
                if (!coinTerminals.InstallGroundedPose(coinId, revision))
                {
                    coinTerminalCapacityHolds++;
                    complete = false;
                    RequestIncomeBaseline("live-coin-ledger");
                    continue;
                }
                if (suppressMeta)
                {
                    if (existing != null) DestroyCoinReplica(coinId);
                    continue;
                }
                if (existing != null)
                {
                    existing.revision = revision;
                    if (existing.phase == CoinPhaseGrounded && existing.pickup != null)
                    {
                        // #382: 基线也带主机当前落点，但重播只在入世后 20s 内进行。
                        // 基线装在窗口之后（后加入/恢复/命名空间轮换）时，客机手里
                        // 是一个还在入世点的旧副本，不跟位就永远错着。沿用与重播
                        // 同一套守卫，权威状态与终态不动。
                        if (!keepPose)
                            FollowCoinWirePose(existing, new Vector2(BitConverter.ToSingle(packet, at + 8),
                                BitConverter.ToSingle(packet, at + 12)));
                        continue;
                    }
                    if (existing.phase != CoinPhaseGrounded || existing.pickup != null) continue;
                    DestroyCoinReplica(coinId);
                }
                WorldCoin coin = new WorldCoin();
                coin.coinId = coinId;
                coin.pickupObjectId = BitConverter.ToUInt16(packet, at + 4);
                coin.amount = BitConverter.ToUInt16(packet, at + 6);
                coin.position = keepPose ? existing.position : new Vector2(BitConverter.ToSingle(packet, at + 8),
                    BitConverter.ToSingle(packet, at + 12));
                coin.revision = revision;
                coin.sourceEventId = BitConverter.ToUInt64(packet, at + 20);
                coin.ordinal = BitConverter.ToUInt32(packet, at + 28);
                coin.personalOwnerSlot = (coin.ordinal & 0x80000000u) != 0u
                    ? (int)((coin.ordinal >> 24) & 0x0Fu) : -1;
                if (coin.personalOwnerSlot >= 0)
                {
                    ushort remainCs = BitConverter.ToUInt16(packet, at + 34);
                    float fullLife = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                    coin.personalLifespan = fullLife;
                    if (remainCs > 0 && remainCs <= 60000)
                    {
                        float remaining = remainCs * 0.01f;
                        if (remaining > fullLife) fullLife = remaining;
                        coin.personalLifespan = fullLife;
                        coin.personalElapsed = Mathf.Max(0f, fullLife - remaining);
                    }
                    else
                    {
                        coin.personalElapsed = 0f;
                    }
                    coin.spawnedAt = Time.unscaledTime - coin.personalElapsed;
                    coin.personalExpiresAt = Time.unscaledTime + Mathf.Max(0f, coin.personalLifespan - coin.personalElapsed);
                }
                coin.floor = floor;
                coin.phase = CoinPhaseGrounded;
                worldCoins[coinId] = coin;
                CreateCoinReplica(coin, templates[i]);
                if (coin.pickup == null) { complete = false; continue; }
                liveBaselineCoins++;
            }
            List<uint> stale = null;
            foreach (KeyValuePair<uint, WorldCoin> pair in worldCoins)
            {
                if (pair.Value.phase != CoinPhaseGrounded) continue;
                if (keep.Contains(pair.Key)) continue;
                if (!replacingCoinNamespace && coinSnapshotApplying
                    && pair.Value.revision > coinSnapshotRevisionBoundary) continue;
                if (stale == null) stale = new List<uint>();
                stale.Add(pair.Key);
            }
            if (stale != null)
                for (int i = 0; i < stale.Count; i++) DestroyCoinReplica(stale[i]);
            liveBaselineInstalls++;
            return complete;
        }

        // Host side: build the install snapshot.  The live coins of the floor and
        // the bounded terminal prefix ride with the income watermark, because a
        // receiver that gets only one of them is not recovered.
        private byte[] BuildCoinBaseline(CoinTerminalLedger replacement = null, ulong generation = 0)
        {
            CoinTerminalLedger ledger = replacement ?? coinTerminals;
            // Keep the ledger's ordered snapshot; count and write without staging filtered lists.
            var records = ledger.SnapshotRecords();
            int terminalCount = 0;
            foreach (var record in records)
                if (record.Value.State != CoinTerminalState.Grounded) terminalCount++;
            int coinCount = 0;
            foreach (var pair in worldCoins)
                if (pair.Value.phase == CoinPhaseGrounded) coinCount++;

            // Include the StampCoinPacket namespace suffix in the sole output buffer.
            int size = 42 + 2 + terminalCount * CoinBaselineTerminalSize + 2
                + coinCount * CoinBaselineCoinSize + 8;
            byte[] packet = new byte[size];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinBaseline;
            packet[5] = ProtocolRevision;
            Array.Copy(IncomeBranch().ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = incomeLedger.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)incomeLedger.TotalCommitted) }.Put64(packet, 30);
            new StatsBytes { U32 = ledger.CutRevision }.Put32(packet, 38);
            int offset = 42;
            new StatsBytes { U16 = (ushort)terminalCount }.Put16(packet, offset);
            offset += 2;
            foreach (var record in records)
            {
                if (record.Value.State == CoinTerminalState.Grounded) continue;
                new StatsBytes { U32 = record.Key }.Put32(packet, offset);
                new StatsBytes { U32 = record.Value.Revision }.Put32(packet, offset + 4);
                packet[offset + 8] = record.Value.State;
                offset += CoinBaselineTerminalSize;
            }
            new StatsBytes { U16 = (ushort)coinCount }.Put16(packet, offset);
            offset += 2;
            foreach (var pair in worldCoins)
            {
                WorldCoin coin = pair.Value;
                if (coin.phase != CoinPhaseGrounded) continue;
                new StatsBytes { U32 = coin.coinId }.Put32(packet, offset);
                new StatsBytes { U16 = coin.pickupObjectId }.Put16(packet, offset + 4);
                new StatsBytes { U16 = (ushort)coin.amount }.Put16(packet, offset + 6);
                Vector2 pose = CoinWirePose(coin);
                new StatsBytes { Single = pose.x }.Put32(packet, offset + 8);
                new StatsBytes { Single = pose.y }.Put32(packet, offset + 12);
                uint revision = replacement == null ? coin.revision : ledger.RevisionOf(coin.coinId);
                new StatsBytes { U32 = revision }.Put32(packet, offset + 16);
                new StatsBytes { U64 = coin.sourceEventId }.Put64(packet, offset + 20);
                new StatsBytes { U32 = coin.ordinal }.Put32(packet, offset + 28);
                new StatsBytes { U16 = (ushort)coin.floor }.Put16(packet, offset + 32);
                ushort remainCs = 0;
                if (coin.personalOwnerSlot >= 0 && coin.personalLifespan > 0f)
                {
                    float remaining = Mathf.Max(0.01f, coin.personalLifespan - coin.personalElapsed);
                    int cs = Mathf.RoundToInt(remaining * 100f);
                    if (cs < 1) cs = 1;
                    if (cs > 60000) cs = 60000;
                    remainCs = (ushort)cs;
                }
                new StatsBytes { U16 = remainCs }.Put16(packet, offset + 34);
                offset += CoinBaselineCoinSize;
            }
            new StatsBytes { U64 = generation == 0 ? coinNamespace : generation }.Put64(packet, offset);
            return packet;
        }

        private void SendIncomeBaseline(Peer peer, string reason)
        {
            if (peer == null || peer.handle.IsValid == false || !hosting) return;
            incomeBaselineRequestsServed++;
            QueueCoinBaseline(peer);
        }

        // ---- client replicas, announcements, adopt (plan 6.4/6.5) ----

        private void HandleCoinSpawn(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinSpawnPacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            ushort pickupObjectId = BitConverter.ToUInt16(packet, 10);
            int amount = BitConverter.ToUInt16(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            uint revision = BitConverter.ToUInt32(packet, 22);
            ulong sourceEventId = BitConverter.ToUInt64(packet, 26);
            uint ordinal = BitConverter.ToUInt32(packet, 34);
            // Explicit baseline survivors can predate the cut; incremental
            // spawns cannot recreate coins whose terminal records were compacted.
            if (coinId == 0u || revision == 0u || revision <= coinTerminals.CutRevision
                || !IsFinite(position.x) || !IsFinite(position.y))
            {
                coinTerminalStaleRejects++;
                return;
            }
            if (coinTerminals.IsTerminal(coinId))
            {
                // A late spawn for a coin whose terminal state is already known
                // must not create a replica (plan 6.5: first terminal wins).
                coinTerminalStaleRejects++;
                return;
            }
            if (MetaCoinRules.ShouldSuppressClientMetaReplica(localCollectedMetaCoins.Contains(coinId)))
                return;
            WorldCoin known;
            if (worldCoins.TryGetValue(coinId, out known))
            {
                // 未拾取期间主机会重播 spawn。首次那包带的是入世位姿，之后每 0.6s 的
                // 重播带的是主机币弹开后的当前落点（`CoinWirePose`）。这里跟随最新位姿，
                // 否则客机永远停在入世点：实测 3 枚在主机散开 1.5-3.1 单位、客机三枚重叠，
                // 而 claim 用主机真实位置校验（半径 4），偏差再大就"看得见却捡不到"。
                if (known.phase != CoinPhaseGrounded || known.floor != myFloor
                    || known.pickupObjectId != pickupObjectId || known.amount != amount
                    || known.sourceEventId != sourceEventId || known.ordinal != ordinal
                    || revision <= known.revision || known.revision != coinTerminals.RevisionOf(coinId)
                    || !coinTerminals.InstallGroundedPose(coinId, revision))
                {
                    coinTerminalStaleRejects++;
                    return;
                }
                known.revision = revision;
                FollowCoinWirePose(known, position);
                return;
            }
            CurrencyPickup template = CoinPickupFromWire(pickupObjectId);
            if (template == null) return;
            WorldCoin coin = new WorldCoin();
            coin.coinId = coinId;
            coin.pickupObjectId = pickupObjectId;
            coin.amount = amount;
            coin.position = position;
            coin.floor = IsClient ? myFloor : hostFloorCounter;
            coin.phase = CoinPhaseGrounded;
            coin.revision = revision;
            coin.sourceEventId = sourceEventId;
            coin.ordinal = ordinal;
            coin.personalOwnerSlot = (ordinal & 0x80000000u) != 0u ? (int)((ordinal >> 24) & 0x0Fu) : -1;
            if (coin.personalOwnerSlot >= 0)
            {
                coin.spawnedAt = Time.unscaledTime;
                coin.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                coin.personalElapsed = 0f;
                coin.personalExpiresAt = coin.spawnedAt + coin.personalLifespan;
            }
            if (!coinTerminals.InstallGroundedPose(coinId, revision))
            {
                // Capacity: the terminal memory refuses the record, so this
                // replica must not exist either - the client asks for a baseline
                // instead (plan 6.5: capacity -> baseline, never random eviction).
                coinTerminalCapacityHolds++;
                RequestIncomeBaseline("terminal-capacity");
                return;
            }
            coin.revision = coinTerminals.RevisionOf(coinId);
            coin.phase = CoinPhaseGrounded;
            worldCoins[coinId] = coin;
            CreateCoinReplica(coin, template);
            TryCompleteAdoptedCoinsForId(coinId);
        }

        // 只移动"还没被拾取、也不在飞向收集者的动画里"的显示副本；币的权威状态、金额与
        // 终态完全不受影响，这里只修落点这项表现与可达性。
        private void FollowCoinWirePose(WorldCoin coin, Vector2 pose)
        {
            if (coin == null || coin.phase != CoinPhaseGrounded) return;
            if (!IsFinite(pose.x) || !IsFinite(pose.y)) return;
            // 记录的位姿始终跟最新权威位姿（死区内不改，避免抖动）。
            if ((coin.position - pose).sqrMagnitude > CoinWirePoseDeadZoneSq) coin.position = pose;
            if (ReferenceEquals(coin.pickup, null) || coin.pickup == null) return;
            for (int i = 0; i < coinFlights.Count; i++)
                if (coinFlights[i] != null && coinFlights[i].coin == coin) return;
            DebrisObject debris = coin.pickup.gameObject.GetComponent<DebrisObject>();
            if (debris != null && !debris.Static) return;   // 本地还在弹跳，等它落定再说
            // #382：死区按「副本现在显示在哪」判断，而不是按记录位姿。否则本地还在弹跳时到来的那一包
            // 已把记录位姿改成目标，落地后同一位姿的重播/基线会被死区挡掉，副本永远停在本地落点。
            Vector2 shown = coin.pickup.transform.position;
            if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;
            coin.pickup.transform.position = new Vector3(coin.position.x, coin.position.y, coin.pickup.transform.position.z);
            if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();
        }

        private void HandleCoinRemove(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinRemovePacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint revision = BitConverter.ToUInt32(packet, 11);
            byte terminalState = packet[10];
            if (terminalState != CoinTerminalState.Collected && terminalState != CoinTerminalState.Expired) return;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("remove-received coin=" + coinId + " terminal="
                    + (coinTerminals.IsTerminal(coinId) ? 1 : 0));
            if (coinId == 0u || revision == 0u || revision <= coinTerminals.CutRevision)
            {
                coinTerminalStaleRejects++;
                return;
            }
            byte state;
            uint groundedRevision;
            if (coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && revision <= groundedRevision)
            {
                coinTerminalStaleRejects++;
                return;
            }
            // Removal is not complete until its authoritative tombstone is
            // retained. Otherwise a late spawn could recreate the removed copy.
            if (!coinTerminals.InstallTerminal(coinId, terminalState, revision))
            {
                coinTerminalCapacityHolds++;
                incomeBaselineInstalled = false;
                liveCoinsInstalled = false;
                if (recoveryReadiness.GameplayAllowed)
                    recoveryReadiness.CancelInstall("coin-remove-incomplete");
                RequestIncomeBaseline("coin-remove-ledger");
                return;
            }
            DestroyCoinReplica(coinId);
        }

        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup template)
        {
            // 创建期重入护栏：`SpawnDebris` 内部会触发 `DebrisObject.Trigger`（观察钩子就在那里），
            // 而这时副本还没登记，会被当成一枚新的原生币再登记一次。整段创建期间压住观察入口。
            bool previousSpawning = spawningSharedPickup;
            GameObject go;
            spawningSharedPickup = true;
            try
            {
                go = SpawnManager.SpawnDebris(template.gameObject,
                    new Vector3(coin.position.x, coin.position.y, 0f), Quaternion.identity);
            }
            finally { spawningSharedPickup = previousSpawning; }
            CurrencyPickup replica = go != null ? go.GetComponent<CurrencyPickup>() : null;
            if (replica == null)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                coinSourceMisses++;
                return;
            }
            replica.currencyValue = coin.amount;
            coin.isMeta = replica.IsMetaCurrency;
            if (coin.isMeta) metaReplicasMade++;
            // 登记先于触发：`Trigger` 会走到 `DebrisTriggerPostfix` → `ObserveWorldCoin`，而那里的
            // 去重就是查 `coinIdByObject`。登记晚一步，这枚副本会被当成一枚新的原生币再登记一次
            // （实测：宣告采纳的币被提交两次、钱包 +2，多出来的 origin 就是那次原生登记）。
            coin.pickup = replica;
            coin.instanceId = replica.GetInstanceID();
            rejectedCoinObjects.Remove(coin.instanceId);
            coin.cachedMover = replica.GetComponent<PickupMover>();
            coin.cachedRenderer = replica.renderer;
            coin.cachedSprite = replica.sprite;
            replica.PreventPickup = false;
            if (coin.cachedRenderer != null) coin.cachedRenderer.enabled = true;
            if (coin.cachedSprite != null) coin.cachedSprite.color = Color.white;
            if (coin.personalOwnerSlot >= 0)
            {
                if (coin.cachedMover != null) coin.cachedMover.enabled = false;
                coin.personalMoverDisabled = true;
                if (coin.personalLifespan <= 0f)
                    coin.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
            }
            coinIdByObject[coin.instanceId] = coin.coinId;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("replica coin=" + coin.coinId + " pick=" + coin.pickupObjectId
                    + " inst=" + coin.instanceId + " pos=" + coin.position
                    + " announced=" + (coin.announced ? 1 : 0));
            DebrisObject debris = go.GetOrAddComponent<DebrisObject>();
            coin.cachedDebris = debris;
            debris.shouldUseSRBMotion = true;
            debris.angularVelocity = 0f;
            debris.Priority = EphemeralObject.EphemeralPriority.Critical;
            debris.canRotate = false;
            // 位置由权威端的生成位姿给定，所以不掷速度：原地落下，落点就是权威位置。
            debris.Trigger(Vector3.zero, 0.05f);
        }

        private void DestroyCoinReplica(uint coinId)
        {
            WorldCoin coin;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("destroy-replica coin=" + coinId + " known="
                    + (worldCoins.ContainsKey(coinId) ? 1 : 0));
            if (!worldCoins.TryGetValue(coinId, out coin)) return;
            worldCoins.Remove(coinId);
            if (!ReferenceEquals(coin.pickup, null))
                coinIdByObject.Remove(coin.pickup.GetInstanceID());
            if (coin.pickup != null)
            {
                UnityEngine.Object.Destroy(coin.pickup.gameObject);
            }
        }

        // Host side: a coin this client observed locally.  The host mints it for
        // its own value of that pickup (never the client's number), attributed to
        // a host-allocated source, deduplicated by (participant, incarnation,
        // token) so one client's retry cannot mint twice.
        private void RetireCoinAnnounceWindow(Guid participantId, Guid incarnationId)
        {
            AnnounceWindow window;
            if (!announceWindows.TryGetValue(participantId, out window)) return;
            if (incarnationId == Guid.Empty || window.Incarnation.Equals(incarnationId))
                announceWindows.Remove(participantId);
        }

        private void PruneInactiveAnnounceWindows()
        {
            if (announceWindows.Count < MaxPeers) return;
            announceBucketPruneScratch.Clear();
            foreach (KeyValuePair<Guid, AnnounceWindow> pair in announceWindows)
            {
                bool active = false;
                foreach (Peer p in peers.Values)
                {
                    if (p != null && p.participantId.Equals(pair.Key))
                    {
                        active = true;
                        break;
                    }
                }
                if (!active) announceBucketPruneScratch.Add(pair.Key);
            }
            for (int i = 0; i < announceBucketPruneScratch.Count; i++)
                announceWindows.Remove(announceBucketPruneScratch[i]);
        }

        private void CheckAnnounceWindowPressure(AnnounceWindow window, int slot)
        {
            int count = window.Active.Count;
            int threshold = 0;
            if (count >= 16384) threshold = 16384;
            else if (count >= 8192) threshold = 8192;
            else if (count >= 4096) threshold = 4096;
            else if (count >= 1024) threshold = 1024;
            if (threshold > window.LastPressureThreshold)
            {
                window.LastPressureThreshold = threshold;
                coinAnnouncePressureWarnings++;
                LogBoth("COIN-ANNOUNCE-WINDOW-PRESSURE slot=" + slot + " active=" + count
                    + " cut=" + window.ConfirmedCut + " max=" + MaxActiveAnnounceWindow);
            }
        }

        private void HandleCoinAnnounce(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection)) return;
            if (!hosting || packet.Length != CoinAnnouncePacketSize || connection == null) return;
            uint token = BitConverter.ToUInt32(packet, 6);
            ushort pickupObjectId = BitConverter.ToUInt16(packet, 10);
            ushort clientAmount = (ushort)Mathf.Clamp(BitConverter.ToUInt16(packet, 12), 0, 10000);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            ulong clientSource = BitConverter.ToUInt64(packet, 22);
            uint clientOrdinal = BitConverter.ToUInt32(packet, 30);
            uint minUnadoptedToken = BitConverter.ToUInt32(packet, 34);
            if (connection.assignedSlot <= 0) return;

            // Step 1: validity gate — never let an invalid packet corrupt ConfirmedCut.
            if (!IsValidCoinToken(token) || !IsValidCoinToken(minUnadoptedToken)
                || !(minUnadoptedToken == token || IsCoinTokenBefore(minUnadoptedToken, token)))
            {
                coinAnnounceInvalid++;
                return;
            }

            // Step 2: floor & incarnation switch (bucket keyed by Participant, capped at MaxPeers).
            AnnounceWindow window;
            if (!announceWindows.TryGetValue(connection.participantId, out window))
            {
                PruneInactiveAnnounceWindows();
                window = new AnnounceWindow();
                window.ResetFor(connection.incarnationId, hostFloorCounter);
                announceWindows[connection.participantId] = window;
            }
            else if (window.Floor != hostFloorCounter || !window.Incarnation.Equals(connection.incarnationId))
            {
                window.ResetFor(connection.incarnationId, hostFloorCounter);
            }

            // Step 3: advance sliding ConfirmedCut + amortized O(1) prune + out-of-order scratch fallback.
            if (!window.HasConfirmedCut || IsCoinTokenBefore(window.ConfirmedCut, minUnadoptedToken))
            {
                window.ConfirmedCut = minUnadoptedToken;
                window.HasConfirmedCut = true;
                while (window.InsertOrder.Count > 0 && IsCoinTokenBefore(window.InsertOrder.Peek(), window.ConfirmedCut))
                    window.Active.Remove(window.InsertOrder.Dequeue());
                if (window.Active.Count > 256)
                {
                    announcePruneScratch.Clear();
                    foreach (uint k in window.Active.Keys)
                        if (IsCoinTokenBefore(k, window.ConfirmedCut)) announcePruneScratch.Add(k);
                    for (int i = 0; i < announcePruneScratch.Count; i++)
                        window.Active.Remove(announcePruneScratch[i]);
                }
            }

            // Step 4: below-cut late/duplicate ghost packet interception — never re-mint, never reject.
            if (window.HasConfirmedCut && IsCoinTokenBefore(token, window.ConfirmedCut))
            {
                coinAnnounceBelowCut++;
                float now = Time.unscaledTime;
                if (now - coinAnnounceBelowCutLogAt >= 1.0f || coinAnnounceBelowCut <= 3)
                {
                    coinAnnounceBelowCutLogAt = now;
                    LogBoth("COIN-ANNOUNCE-BELOW-CUT slot=" + connection.assignedSlot + " token=" + token
                        + " cut=" + window.ConfirmedCut + " steam=" + connection.handle + " count=" + coinAnnounceBelowCut);
                }
                return;
            }

            // Step 5: active window dedup & conflict check.
            AnnounceReceipt existing;
            if (window.Active.TryGetValue(token, out existing))
            {
                if (existing.PickupObjectId == pickupObjectId && existing.ClientAmount == clientAmount
                    && existing.SourceEventId == clientSource && existing.Ordinal == clientOrdinal)
                {
                    coinAnnounceDuplicates++;
                    SendWorldPacket(BuildCoinAdopt(token, existing.CoinId, existing.Revision), connection.handle);
                }
                else
                {
                    coinAnnounceConflicts++;
                    LogBoth("Coin announce conflict: slot " + connection.assignedSlot + " token=" + token);
                }
                return;
            }

            // Step 6: in-flight anti-OOM cap.
            if (window.Active.Count >= MaxActiveAnnounceWindow)
            {
                coinAnnounceCapacityRejects++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                if (coinAnnounceCapacityRejects <= 3 || (coinAnnounceCapacityRejects % 64) == 0)
                    LogBoth("Coin announce deferred: active announce window full ("
                        + window.Active.Count + " keys, count=" + coinAnnounceCapacityRejects + ").");
                return;
            }

            // Step 7: normal admission.
            if (worldCoins.Count >= 1024)
            {
                coinSourceMisses++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            if (nextCoinId == 0u)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(window, connection.assignedSlot);
                coinSourceMisses++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle);
                return;
            }
            CurrencyPickup template = CoinPickupFromWire(pickupObjectId);
            if (template == null)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(window, connection.assignedSlot);
                coinAnnounceAssetMisses++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle);
                LogBoth("Coin announce rejected: unknown pickupId=" + pickupObjectId
                    + " from slot " + connection.assignedSlot);
                return;
            }
            bool isPersonal = !template.IsMetaCurrency && PersonalCoinRules.IsPersonalOrdinal(clientOrdinal);
            int hostAmount = isPersonal && clientAmount > 0
                ? Mathf.Clamp(clientAmount, 1, 10000)
                : Mathf.Clamp(template.currencyValue, 0, 10000);
            if (!isPersonal && hostAmount != clientAmount) coinAnnounceValueMismatches++;
            if (!template.IsMetaCurrency && !isPersonal)
            {
                uint foldedCoinId, foldedRevision;
                if (TryFoldClientTeamAnnounce(connection.assignedSlot, hostFloorCounter, pickupObjectId, hostAmount, position,
                    out foldedCoinId, out foldedRevision))
                {
                    AnnounceReceipt folded = new AnnounceReceipt {
                        CoinId = foldedCoinId, Revision = foldedRevision, SourceEventId = clientSource,
                        Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
                    };
                    window.Active[token] = folded;
                    window.InsertOrder.Enqueue(token);
                    CheckAnnounceWindowPressure(window, connection.assignedSlot);
                    coinAnnounceTeamFolds++;
                    SendWorldPacket(BuildCoinAdopt(token, foldedCoinId, foldedRevision), connection.handle);
                    return;
                }
            }
            TryAdvanceHostCoinCut();
            WorldCoin world = new WorldCoin();
            world.coinId = nextCoinId;
            world.pickupObjectId = pickupObjectId;
            world.amount = hostAmount;
            world.position = position;
            world.floor = hostFloorCounter;
            world.phase = CoinPhaseGrounded;
            world.isMeta = template.IsMetaCurrency;
            if (world.isMeta) metaCoinsRegistered++;
            world.announced = true;
            world.announcedBy = connection.participantId;
            world.announceToken = token;
            world.spawnedAt = Time.unscaledTime;
            if (isPersonal)
            {
                world.personalOwnerSlot = connection.assignedSlot;
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(connection.assignedSlot, token);
                world.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                personalCoinsRegistered++;
            }
            else
            {
                world.ordinal = token;
            }
            if (!coinTerminals.MarkGrounded(world.coinId, 0u))
            {
                coinTerminalCapacityHolds++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            nextCoinId++;
            world.sourceEventId = incomeLedger.NextSourceEvent();
            world.revision = coinTerminals.RevisionOf(world.coinId);
            world.phase = CoinPhaseGrounded;
            worldCoins[world.coinId] = world;
            AnnounceReceipt accepted = new AnnounceReceipt {
                CoinId = world.coinId, Revision = world.revision, SourceEventId = clientSource,
                Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
            };
            window.Active[token] = accepted;
            window.InsertOrder.Enqueue(token);
            CheckAnnounceWindowPressure(window, connection.assignedSlot);
            // The host holds no native pickup for an announced coin, and a ledger
            // record whose pickup is null is exactly what the expiry scan reads as
            // "the native world destroyed it" - without this the replica would
            // vanish from every client a few seconds later (run
            // 20260914-0155xx: "World coin 3 expired without income").
            CreateCoinReplica(world, template);
            if (world.personalOwnerSlot >= 0 && world.pickup != null)
            {
                PickupMover mover = world.pickup.GetComponent<PickupMover>();
                if (mover != null) mover.enabled = false;
            }
            BroadcastWorldPacket(BuildCoinSpawn(world));
            SendWorldPacket(BuildCoinAdopt(token, world.coinId, world.revision), connection.handle);
            LogBoth("Coin announce accepted: slot " + connection.assignedSlot + " token=" + token
                + " -> coin=" + world.coinId + " amount=" + world.amount + " (client said "
                + clientAmount + ")");
        }

        private void HandleCoinAdopt(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinAdoptPacketSize) return;
            uint token = BitConverter.ToUInt32(packet, 6);
            uint coinId = BitConverter.ToUInt32(packet, 10);
            uint revision = BitConverter.ToUInt32(packet, 14);
            AnnouncedCoin announced;
            if (!announcedCoins.TryGetValue(token, out announced)) return;
            if (coinId == 0u)
            {
                if (revision == 1u && announced.adoptedCoinId == 0u)
                {
                    // Recoverable capacity/rate-limit deferral: keep coin alive and held,
                    // do not add to rejectedCoinObjects or destroy, and back off retries.
                    float retryAt = Time.unscaledTime + CoinAnnounceRetrySeconds * 2.5f;
                    if (announced.nextAttemptAt < retryAt) announced.nextAttemptAt = retryAt;
                    return;
                }
                if (revision != 0u || announced.adoptedCoinId != 0u) return;
                announcedCoins.Remove(token);
                if (token == minUnadoptedCoinToken) RecomputeMinUnadoptedCoinToken();
                if (announced.pickup != null)
                {
                    int rejectedId = announced.pickup.GetInstanceID();
                    if (rejectedCoinObjects.Add(rejectedId))
                        rejectedCoinRefs.Add(new RejectedCoinRef { instanceId = rejectedId, pickup = announced.pickup });
                    if (announced.pickup.IsMetaCurrency)
                    {
                        announced.pickup.PreventPickup = false;
                        ResetCoinPickupLatch(announced.pickup);
                    }
                    else
                    {
                        announced.pickup.PreventPickup = true;
                        UnityEngine.Object.Destroy(announced.pickup.gameObject);
                    }
                    coinAnnounceRejects++;
                    LogBoth("Coin announce rejected by the host: token=" + token
                        + " pickupId=" + announced.pickupObjectId);
                }
                return;
            }
            if (revision == 0u || (announced.adoptedCoinId != 0u
                && (announced.adoptedCoinId != coinId || announced.adoptedRevision != revision))) return;
            bool wasUnadopted = announced.adoptedCoinId == 0u;
            announced.adoptedCoinId = coinId;
            announced.adoptedRevision = revision;
            announced.initialSendPending = false;
            if (wasUnadopted && token == minUnadoptedCoinToken)
                RecomputeMinUnadoptedCoinToken();
            TryWakeHeadOfLineAnnounce(token, Time.unscaledTime);
            if (!TryCompleteAdoptedCoin(token, announced))
                RequestIncomeBaseline("coin-adopt-pending");
        }

        private bool TryCompleteAdoptedCoin(uint token, AnnouncedCoin announced)
        {
            if (announced == null || announced.adoptedCoinId == 0u) return false;
            uint coinId = announced.adoptedCoinId;
            uint revision = announced.adoptedRevision;
            WorldCoin replica;
            worldCoins.TryGetValue(coinId, out replica);
            uint registeredId, groundedRevision;
            byte state;
            bool terminal = coinTerminals.IsTerminal(coinId)
                || localCollectedMetaCoins.Contains(coinId)
                || (revision <= coinTerminals.CutRevision && replica == null && liveCoinsInstalled && incomeBaselineInstalled);
            bool installed = replica != null && replica.floor == myFloor
                && replica.pickupObjectId == announced.pickupObjectId && replica.revision >= revision
                && replica.pickup != null && coinIdByObject.TryGetValue(replica.pickup.GetInstanceID(), out registeredId)
                && registeredId == coinId && coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && groundedRevision >= revision;
            if (!terminal && !installed) return false;
            announcedCoins.Remove(token);
            if (announced.pickup != null && (replica == null || !ReferenceEquals(replica.pickup, announced.pickup)))
                UnityEngine.Object.Destroy(announced.pickup.gameObject);
            else if (announced.pickup != null && installed && !terminal)
            {
                if (announced.personalOwnerSlot < 0 || announced.pickup.debris == null || announced.pickup.debris.Static)
                {
                    announced.pickup.PreventPickup = false;
                    ResetCoinPickupLatch(announced.pickup);
                }
            }
            return true;
        }

        private void TryCompleteAdoptedCoinsForId(uint coinId)
        {
            if (announcedCoins.Count == 0) return;
            coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in announcedCoins)
            {
                if (pair.Value.adoptedCoinId == coinId)
                    coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < coinAnnounceDeadKeys.Count; i++)
            {
                uint token = coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(token, announced);
            }
            coinAnnounceDeadKeys.Clear();
        }

        private void TryCompleteAllAdoptedCoins()
        {
            if (announcedCoins.Count == 0) return;
            coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u)
                    coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < coinAnnounceDeadKeys.Count; i++)
            {
                uint token = coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(token, announced);
            }
            coinAnnounceDeadKeys.Clear();
        }

        private void RecomputeMinUnadoptedCoinToken()
        {
            uint min = 0u;
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u) continue;
                uint t = pair.Key;
                if (min == 0u || IsCoinTokenBefore(t, min)) min = t;
            }
            minUnadoptedCoinToken = min;
        }

        private void TryWakeHeadOfLineAnnounce(uint adoptedToken, float now)
        {
            if (minUnadoptedCoinToken == 0u) return;
            if (!IsCoinTokenBefore(minUnadoptedCoinToken, adoptedToken)) return;
            if (now - coinAnnounceLastWakeAt < CoinAnnounceWakeThrottleSeconds) return;
            AnnouncedCoin head;
            if (!announcedCoins.TryGetValue(minUnadoptedCoinToken, out head) || head.adoptedCoinId != 0u)
            {
                RecomputeMinUnadoptedCoinToken();
                return;
            }
            if (head.nextAttemptAt > now)
            {
                head.nextAttemptAt = now;
                coinAnnounceLastWakeAt = now;
            }
        }

        private void PruneRejectedCoinObjects(float now)
        {
            if (rejectedCoinRefs.Count == 0) return;
            if (now - rejectedCoinPruneAt < RejectedCoinPruneSeconds) return;
            rejectedCoinPruneAt = now;
            for (int i = rejectedCoinRefs.Count - 1; i >= 0; i--)
            {
                RejectedCoinRef entry = rejectedCoinRefs[i];
                if (entry.pickup == null)
                {
                    rejectedCoinObjects.Remove(entry.instanceId);
                    rejectedCoinRefs.RemoveAt(i);
                }
            }
        }

        private void TickClientAnnounces(float now)
        {
            PruneRejectedCoinObjects(now);
            if (!IsClient) return;
            if (announcedCoins.Count == 0)
            {
                if (pendingAnnounceSendQueue.Count > 0) pendingAnnounceSendQueue.Clear();
                minUnadoptedCoinToken = 0u;
                return;
            }

            // Phase 1: Cleanup dead/inactive entries and complete adopted entries (zero heap alloc).
            coinAnnounceDeadKeys.Clear();
            coinAnnounceScratchKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in announcedCoins)
                coinAnnounceScratchKeys.Add(pair.Key);

            bool minAffected = false;
            for (int i = 0; i < coinAnnounceScratchKeys.Count; i++)
            {
                uint token = coinAnnounceScratchKeys[i];
                AnnouncedCoin announced;
                if (!announcedCoins.TryGetValue(token, out announced)) continue;

                // Substate 2: already adopted -> stop resending MsgCoinAnnounce, try local handoff.
                if (announced.adoptedCoinId != 0u)
                {
                    if (TryCompleteAdoptedCoin(token, announced)) continue;
                    // Criterion 1 (true destruction, irreversible): pickup == null || gameObject == null
                    if (announced.pickup == null || announced.pickup.gameObject == null)
                    {
                        bool hasReplica = worldCoins.ContainsKey(announced.adoptedCoinId);
                        bool terminal = coinTerminals.IsTerminal(announced.adoptedCoinId);
                        if (!hasReplica && !terminal)
                        {
                            coinAnnounceVanished++;
                            if (coinAnnounceVanished <= 8 || (coinAnnounceVanished % 64) == 0)
                                LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=" + announced.adoptedCoinId
                                    + " hasReplica=0 terminal=0 personal=" + announced.personalOwnerSlot
                                    + " inactive=0 count=" + coinAnnounceVanished);
                            RequestIncomeBaseline("coin-adopt-vanished");
                        }
                        coinAnnounceDeadKeys.Add(token);
                    }
                    // Criterion 2 does NOT apply to adoptedCoinId != 0u && pickup != null: stays in table.
                    continue;
                }

                // Unadopted entry (adoptedCoinId == 0u):
                // Criterion 1 (true destruction, irreversible):
                if (announced.pickup == null || announced.pickup.gameObject == null)
                {
                    if (announced.personalOwnerSlot >= 0)
                    {
                        coinAnnouncePersonalExpired++;
                    }
                    else
                    {
                        coinAnnounceVanished++;
                        if (coinAnnounceVanished <= 8 || (coinAnnounceVanished % 64) == 0)
                            LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                + " inactive=0 count=" + coinAnnounceVanished);
                    }
                    coinAnnounceDeadKeys.Add(token);
                    if (token == minUnadoptedCoinToken) minAffected = true;
                    continue;
                }

                // Criterion 2 (possibly transient): 原生常规币走 Destroy 不走池复用，此分支为防御性覆盖
                if (!announced.pickup.gameObject.activeInHierarchy)
                {
                    if (announced.inactiveSince <= 0f)
                        announced.inactiveSince = now;
                    else if (now - announced.inactiveSince >= CoinAnnounceInactiveGraceSeconds)
                    {
                        if (announced.personalOwnerSlot >= 0)
                        {
                            coinAnnouncePersonalExpired++;
                        }
                        else
                        {
                            coinAnnounceVanished++;
                            if (coinAnnounceVanished <= 8 || (coinAnnounceVanished % 64) == 0)
                                LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                    + " inactive=1 count=" + coinAnnounceVanished);
                        }
                        coinAnnounceDeadKeys.Add(token);
                        if (token == minUnadoptedCoinToken) minAffected = true;
                    }
                    continue;
                }
                else if (announced.inactiveSince > 0f)
                {
                    announced.inactiveSince = 0f;
                }
            }

            for (int i = 0; i < coinAnnounceDeadKeys.Count; i++)
                announcedCoins.Remove(coinAnnounceDeadKeys[i]);
            coinAnnounceDeadKeys.Clear();
            if (minAffected) RecomputeMinUnadoptedCoinToken();

            // Phase 2: Per-frame send budget.
            // Priority 1: Due retries (round-robin cursor, <= 16 per frame).
            int sentThisFrame = 0;
            int retriesSent = 0;
            int keyCount = coinAnnounceScratchKeys.Count;
            if (keyCount > 0)
            {
                int start = coinAnnounceRetryCursor % keyCount;
                for (int offset = 0; offset < keyCount && retriesSent < CoinAnnounceRetryBudgetPerFrame && sentThisFrame < CoinAnnounceTotalBudgetPerFrame; offset++)
                {
                    uint token = coinAnnounceScratchKeys[(start + offset) % keyCount];
                    AnnouncedCoin announced;
                    if (!announcedCoins.TryGetValue(token, out announced)) continue;
                    if (announced.adoptedCoinId != 0u || announced.initialSendPending) continue;
                    if (announced.pickup == null || announced.pickup.gameObject == null || !announced.pickup.gameObject.activeInHierarchy) continue;
                    if (now < announced.nextAttemptAt) continue;
                    if (announced.attempts >= CoinClaimAttemptBudget && !announced.starved)
                    {
                        announced.starved = true;
                        coinAnnounceStarved++;
                        LogBoth("Coin announce token " + announced.token
                            + " unanswered: the coin stays held (recovery required).");
                    }
                    announced.attempts++;
                    announced.nextAttemptAt = now + (announced.attempts > CoinClaimAttemptBudget
                        ? CoinClaimSlowRetrySeconds : CoinAnnounceRetrySeconds);
                    coinAnnounceRetries++;
                    SendWorldPacket(BuildCoinAnnounce(announced, announced.pickup), manualPeer);
                    retriesSent++;
                    sentThisFrame++;
                }
                coinAnnounceRetryCursor = (start + 1) % keyCount;
            }
            coinAnnounceScratchKeys.Clear();

            // Priority 2: New coins from pendingAnnounceSendQueue (<= 24 per frame, within total budget).
            int newSent = 0;
            while (pendingAnnounceSendQueue.Count > 0
                && newSent < CoinAnnounceNewBudgetPerFrame
                && sentThisFrame < CoinAnnounceTotalBudgetPerFrame)
            {
                uint token = pendingAnnounceSendQueue.Dequeue();
                AnnouncedCoin announced;
                if (!announcedCoins.TryGetValue(token, out announced)) continue;
                if (!announced.initialSendPending || announced.adoptedCoinId != 0u) continue;
                if (announced.pickup == null || announced.pickup.gameObject == null) continue;
                announced.initialSendPending = false;
                announced.nextAttemptAt = now + CoinAnnounceRetrySeconds;
                SendWorldPacket(BuildCoinAnnounce(announced, announced.pickup), manualPeer);
                newSent++;
                sentThisFrame++;
            }
        }

        private byte[] BuildCoinAnnounce(AnnouncedCoin announced, CurrencyPickup coin)
        {
            byte[] packet = new byte[CoinAnnouncePacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinAnnounce;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = announced.token }.Put32(packet, 6);
            new StatsBytes { U16 = announced.pickupObjectId }.Put16(packet, 10);
            new StatsBytes { U16 = (ushort)announced.amount }.Put16(packet, 12);
            Vector2 at = coin.transform.position;
            new StatsBytes { Single = at.x }.Put32(packet, 14);
            new StatsBytes { Single = at.y }.Put32(packet, 18);
            new StatsBytes { U64 = announced.sourceEventId }.Put64(packet, 22);
            new StatsBytes { U32 = announced.ordinal }.Put32(packet, 30);
            uint minUnadopted = minUnadoptedCoinToken;
            if (!IsValidCoinToken(minUnadopted))
            {
                RecomputeMinUnadoptedCoinToken();
                minUnadopted = minUnadoptedCoinToken;
            }
            if (!IsValidCoinToken(minUnadopted))
                minUnadopted = IsValidCoinToken(nextCoinAnnounceToken) ? nextCoinAnnounceToken : announced.token;
            if (minUnadopted != announced.token && !IsCoinTokenBefore(minUnadopted, announced.token))
                minUnadopted = announced.token;
            new StatsBytes { U32 = minUnadopted }.Put32(packet, 34);
            return StampCoinPacket(packet);
        }

        // ---- snapshot (light repair) ----

        private void HandleCoinLedger(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinLedgerPacketSize) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            long cumulative = BitConverter.ToInt64(packet, 30);
            uint contentHash = BitConverter.ToUInt32(packet, 38);
            uint coinId = BitConverter.ToUInt32(packet, 42);
            byte collectorSlot = packet[48];
            if (!branch.Equals(IncomeBranch()))
            {
                incomeStaleBranchRejects++;
                return;
            }
            if (coinId == 0u)
            {
                // A pure watermark snapshot: no coin rides with it, so it may only
                // advance the watermark through the same applicator.
                if (!incomeBaselineInstalled || commitSeq == 0UL) return;
                IncomeCommit snapshot = SyntheticCommit(branch, commitSeq, cumulative, 0u, contentHash);
                ApplyIncomeCommit(snapshot, false);
                return;
            }
            if (!incomeBaselineInstalled)
            {
                RequestIncomeBaseline("snapshot-before-baseline");
                return;
            }
            IncomeCommit commit = SyntheticCommit(branch, commitSeq, cumulative, coinId, contentHash);
            commit.CollectorSlot = collectorSlot;
            commit.SourceEventId = BitConverter.ToUInt64(packet, 49);
            commit.Ordinal = BitConverter.ToUInt32(packet, 57);
            commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);
            ApplyIncomeCommit(commit, false);
        }

        private byte[] BuildCoinLedger(IncomeCommit commit)
        {
            byte[] packet = new byte[CoinLedgerPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinLedger;
            packet[5] = ProtocolRevision;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commit.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)commit.CumulativeEarned) }.Put64(packet, 30);
            new StatsBytes { U32 = commit.ContentHash }.Put32(packet, 38);
            new StatsBytes { U32 = commit.CoinId }.Put32(packet, 42);
            new StatsBytes { U16 = (ushort)0 }.Put16(packet, 46);
            packet[48] = commit.CollectorSlot;
            new StatsBytes { U64 = commit.SourceEventId }.Put64(packet, 49);
            new StatsBytes { U32 = commit.Ordinal }.Put32(packet, 57);
            new StatsBytes { U32 = commit.TerminalRevision }.Put32(packet, 61);
            return StampCoinPacket(packet);
        }

        // ---- builders ----

        // 币"现在在哪"只能从本进程的显示副本读：入世坐标是 `LootEngine` 抛出瞬间的位姿，
        // 之后 `DebrisObject` 会把它弹开（原生 `SpawnCurrency` 每枚给不同初速）。
        // 未拾取期间主机每 0.6s 重播 spawn，重播必须带上当前落点，否则客机只能永远
        // 停在入世点：实测同一批 3 枚，主机落点散开 1.5-3.1 单位、客机三枚完全重叠。
        private Vector2 CoinWirePose(WorldCoin coin)
        {
            if (coin == null) return Vector2.zero;
            if (!ReferenceEquals(coin.pickup, null) && coin.pickup != null)
            {
                Vector2 live = coin.pickup.transform.position;
                if (IsFinite(live.x) && IsFinite(live.y)) return live;
            }
            return coin.position;
        }

        private byte[] BuildCoinSpawn(WorldCoin coin)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinSpawn;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coin.coinId }.Put32(packet, 6);
            new StatsBytes { U16 = coin.pickupObjectId }.Put16(packet, 10);
            new StatsBytes { U16 = (ushort)coin.amount }.Put16(packet, 12);
            Vector2 pose = CoinWirePose(coin);
            new StatsBytes { Single = pose.x }.Put32(packet, 14);
            new StatsBytes { Single = pose.y }.Put32(packet, 18);
            new StatsBytes { U32 = coin.revision }.Put32(packet, 22);
            new StatsBytes { U64 = coin.sourceEventId }.Put64(packet, 26);
            new StatsBytes { U32 = coin.ordinal }.Put32(packet, 34);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinClaim(uint coinId, uint claimId, Vector2 at)
        {
            byte[] packet = new byte[CoinClaimPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinClaim;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coinId }.Put32(packet, 6);
            new StatsBytes { U32 = claimId }.Put32(packet, 10);
            new StatsBytes { Single = at.x }.Put32(packet, 14);
            new StatsBytes { Single = at.y }.Put32(packet, 18);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinGrant(IncomeCommit commit, int amount)
        {
            byte[] packet = new byte[CoinGrantPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinGrant;
            packet[5] = ProtocolRevision;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commit.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)commit.CumulativeEarned) }.Put64(packet, 30);
            new StatsBytes { U32 = commit.CoinId }.Put32(packet, 38);
            new StatsBytes { U32 = commit.ContentHash }.Put32(packet, 42);
            // The amount is display/diagnostic only: the receiver credits
            // `cumulativeEarned - appliedEarned`, never this number.
            new StatsBytes { U16 = (ushort)Mathf.Clamp(amount, 0, 10000) }.Put16(packet, 46);
            packet[48] = commit.CollectorSlot;
            new StatsBytes { U64 = commit.SourceEventId }.Put64(packet, 49);
            new StatsBytes { U32 = commit.Ordinal }.Put32(packet, 57);
            new StatsBytes { U32 = commit.TerminalRevision }.Put32(packet, 61);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinAdopt(uint token, uint coinId, uint revision)
        {
            byte[] packet = new byte[CoinAdoptPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinAdopt;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = token }.Put32(packet, 6);
            new StatsBytes { U32 = coinId }.Put32(packet, 10);
            new StatsBytes { U32 = revision }.Put32(packet, 14);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinRemove(uint coinId, uint revision, byte terminalState)
        {
            byte[] packet = new byte[CoinRemovePacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinRemove;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coinId }.Put32(packet, 6);
            packet[10] = terminalState;
            new StatsBytes { U32 = revision }.Put32(packet, 11);
            return StampCoinPacket(packet);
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
                    // This catch-up is an aggregate wallet correction, not one identifiable pickup.
                    hostDeferredPersonalCurrency = 0;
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
                            if (flight.coin.personalOwnerSlot < 0)
                                TryPlayCoinAudio(CoinPickupEventName(display.PickupObjectId),
                                    GameManager.Instance.PrimaryPlayer.gameObject);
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

        private void RecordHostRecentTeamMint(WorldCoin world)
        {
            HostRecentTeamMint entry = new HostRecentTeamMint();
            entry.coinId = world.coinId;
            entry.revision = world.revision;
            entry.floor = world.floor;
            entry.pickupObjectId = world.pickupObjectId;
            entry.amount = world.amount;
            entry.position = world.position;
            entry.time = Time.unscaledTime;
            entry.foldedSlotMask = 0u;
            hostRecentTeamMints[hostRecentTeamMintCursor] = entry;
            hostRecentTeamMintCursor = (hostRecentTeamMintCursor + 1) % HostRecentTeamMintCapacity;
        }

        private bool TryFoldClientTeamAnnounce(int slot, int floor, ushort pickupObjectId, int amount, Vector2 position,
            out uint coinId, out uint revision)
        {
            coinId = 0u;
            revision = 0u;
            if (slot <= 0 || slot >= 32) return false;
            uint slotBit = 1u << slot;
            float now = Time.unscaledTime;
            for (int i = 0; i < HostRecentTeamMintCapacity; i++)
            {
                HostRecentTeamMint entry = hostRecentTeamMints[i];
                if (entry.coinId == 0u) continue;
                if (now - entry.time > HostTeamFoldWindowSeconds) continue;
                if (entry.floor != floor || entry.pickupObjectId != pickupObjectId || entry.amount != amount) continue;
                if ((entry.foldedSlotMask & slotBit) != 0u) continue;
                if ((entry.position - position).sqrMagnitude > HostTeamFoldDistSq) continue;
                hostRecentTeamMints[i].foldedSlotMask |= slotBit;
                coinId = entry.coinId;
                revision = entry.revision;
                return true;
            }
            return false;
        }

        private Peer FindPeerForPersonalCredit(PendingPersonalCoinCredit credit)
        {
            if (credit.ownerParticipantId != Guid.Empty)
            {
                foreach (Peer peer in peers.Values)
                {
                    if (peer != null && peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                        && peer.participantId.Equals(credit.ownerParticipantId))
                        return peer;
                }
            }
            return FindPeerBySlot(credit.ownerSlot);
        }

        private static string CoinPickupEventName(int pickupId)
        {
            // The replica carries a stock pickup id even if its sprite is renamed or unavailable.
            if (pickupId == 74) return "Play_OBJ_coin_large_01";
            return pickupId == 70 ? "Play_OBJ_coin_medium_01" : "Play_OBJ_coin_small_01";
        }

        private string PersonalCoinPickupEventName(uint coinId, uint revision, byte ownerSlot, int amount)
        {
            WorldCoin coin;
            if (worldCoins.TryGetValue(coinId, out coin) && coin.floor == myFloor && !coin.isMeta
                && coin.personalOwnerSlot == ownerSlot && coin.amount == amount && coin.revision < revision)
            {
                CurrencyPickup pickup = coin.pickup != null ? coin.pickup : CoinPickupFromWire(coin.pickupObjectId);
                if (pickup != null) return CoinPickupEventName(pickup.PickupObjectId);
            }

            // Remove may arrive first. A native wallet spill uses the stock denominations;
            // use the credit amount only when it identifies one unambiguous stock prefab.
            if (!PickupObjectDatabase.HasInstance) return null;
            CurrencyPickup gold = PickupObjectDatabase.GetById(74) as CurrencyPickup;
            CurrencyPickup silver = PickupObjectDatabase.GetById(70) as CurrencyPickup;
            CurrencyPickup bronze = PickupObjectDatabase.GetById(68) as CurrencyPickup;
            if (gold == null || silver == null || bronze == null || gold.IsMetaCurrency || silver.IsMetaCurrency
                || bronze.IsMetaCurrency || gold.PickupObjectId != 74 || silver.PickupObjectId != 70 || bronze.PickupObjectId != 68
                || bronze.currencyValue <= 0 || bronze.currencyValue >= silver.currencyValue
                || silver.currencyValue >= gold.currencyValue) return null;
            if (amount == gold.currencyValue) return CoinPickupEventName(74);
            if (amount == silver.currencyValue) return CoinPickupEventName(70);
            return amount == bronze.currencyValue ? CoinPickupEventName(68) : null;
        }

        private void TryPlayCoinAudio(string eventName, GameObject target)
        {
            if (eventName == null || target == null) return;
            float now = Time.unscaledTime;
            if (now - lastCoinSoundAt < CoinAudioThrottleSeconds) return;
            lastCoinSoundAt = now;
            try { AkSoundEngine.PostEvent(eventName, target); }
            catch (Exception) { }
        }

        private void StartCoinFlight(uint coinId, byte collectorSlot)
        {
            WorldCoin coin;
            if (!worldCoins.TryGetValue(coinId, out coin)) return;
            if (coin.pickup == null) return;
            byte targetSlot = collectorSlot;
            if (coin.personalOwnerSlot >= 0 && coin.personalOwnerSlot <= 255
                && coin.personalOwnerSlot != collectorSlot)
            {
                Vector2 coinPos = coin.pickup.transform.position;
                Vector2 ownerPos = CoinCollectorPosition((byte)coin.personalOwnerSlot, coinPos);
                if ((ownerPos - coinPos).sqrMagnitude < 144f)
                {
                    Dungeonator.RoomHandler coinRoom = CoinAttractRoomAt(coinPos);
                    Dungeonator.RoomHandler ownerRoom = CoinAttractRoomAt(ownerPos);
                    if (coinRoom == null || ownerRoom == null || ReferenceEquals(coinRoom, ownerRoom))
                        targetSlot = (byte)coin.personalOwnerSlot;
                }
            }
            CoinFlight flight = new CoinFlight();
            flight.coin = coin;
            flight.from = coin.pickup.transform.position;
            flight.start = Time.unscaledTime;
            flight.collectorSlot = targetSlot;
            coinFlights.Add(flight);
        }

        private Vector2 CoinCollectorPosition(byte collectorSlot, Vector2 fallback)
        {
            int slot = IsClient ? mySlot : 0;
            if (collectorSlot == slot)
            {
                PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (player != null) return player.transform.position;
                return fallback;
            }
            Peer ghost;
            if (remotePlayers.TryGetValue(collectorSlot, out ghost) && ghost.hasPos) return ghost.netPos;
            return fallback;
        }

        // ---- lifecycle ----

        private void RetireCoinView(WorldCoin coin)
        {
            if (coin == null) return;
            int instId = coin.instanceId;
            if (instId == 0 && !ReferenceEquals(coin.pickup, null))
                instId = coin.pickup.GetInstanceID();
            uint owner;
            if (instId != 0)
            {
                personalSpawnedCoinIds.Remove(instId);
                rejectedCoinObjects.Remove(instId);
                if (coinIdByObject.TryGetValue(instId, out owner) && owner == coin.coinId)
                {
                    coinIdByObject.Remove(instId);
                    if (coin.pickup != null)
                        UnityEngine.Object.Destroy(coin.pickup.gameObject);
                }
            }
            coin.pickup = null;
            coin.cachedMover = null;
            coin.cachedDebris = null;
            coin.cachedRenderer = null;
            coin.cachedSprite = null;
            coin.instanceId = 0;
        }

        private bool TryExpireWorldCoin(WorldCoin coin, bool announce)
        {
            bool complete = coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL)
                || coinTerminals.IsTerminal(coin.coinId);
            coin.phase = CoinPhaseExpired;
            RetireCoinView(coin);
            if (!complete)
            {
                // Keep bounded metadata in worldCoins until authority can resolve it.
                // A missing native object is not permission to reuse its spawn revision.
                if (pendingCoinExpirations.Add(coin.coinId))
                    LogBoth("World coin " + coin.coinId + " expiration pending terminal admission; baseline held.");
                coinBaselineDeliveries.Clear();
                return false;
            }
            pendingCoinExpirations.Remove(coin.coinId);
            worldCoins.Remove(coin.coinId);
            byte state;
            uint revision;
            if (announce && coin.floor == hostFloorCounter
                && coinTerminals.TryGet(coin.coinId, out state, out revision) && state == CoinTerminalState.Expired)
                HostAnnounceCoinRemoval(coin.coinId);
            return true;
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

        private void ResendGroundedCoinSpawns(float now)
        {
            if (!hosting || now - coinSpawnResendAt <= CoinSpawnResendSeconds) return;
            coinSpawnResendAt = now;
            coinSpawnResendIds.Clear();
            foreach (WorldCoin coin in worldCoins.Values)
            {
                if (coin.phase != CoinPhaseGrounded || coinTerminals.IsTerminal(coin.coinId)) continue;
                if (now - coin.spawnedAt > CoinSpawnResendWindowSeconds && now >= coin.poseRepairUntil) continue;
                if (!MetaCoinRules.ShouldAllowHostSpawnResend(
                    coin.isMeta, !ReferenceEquals(coin.pickup, null) && coin.pickup != null)) continue;
                coinSpawnResendIds.Add(coin.coinId);
            }
            int count = coinSpawnResendIds.Count;
            if (count == 0) return;
            coinSpawnResendIds.Sort();
            int cursor = coinSpawnResendIds.BinarySearch(coinSpawnResendAfter);
            cursor = cursor >= 0 ? cursor + 1 : ~cursor;
            int budget = Math.Min(count, CoinSpawnResendBudget);
            for (int index = 0; index < budget; index++)
            {
                uint id = coinSpawnResendIds[(cursor + index) % count];
                coinSpawnResendAfter = id;
                WorldCoin coin = worldCoins[id];
                if (!coinTerminals.IssueGroundedPose(id, ref coin.revision)) continue;
                BroadcastWorldPacket(BuildCoinSpawn(coin));
                coinSpawnResends++;
            }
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

        // Local install used at session start (all participants at zero) and by
        // the checkpoint continuation (the restored branch and commit).
        private void InstallLocalIncomeBaseline(ulong commitSeq, long cumulative)
        {
            WalletApplication wallet = LocalWallet();
            wallet.AdoptBaseline(commitSeq, cumulative, baselineIdFrom(wallet.BranchId, commitSeq, cumulative));
            incomeBaselineId = wallet.PendingBaselineId;
            incomeBranchAuthority = wallet.BranchId;
            incomeWalletRestored = false;
            incomeBaselineInstalled = true;
            // At a fresh start there are no live coins to install; the flag says
            // the (empty) live set is the one this baseline describes.
            liveCoinsInstalled = true;
        }

        // Host side: adopt a checkpoint continuation.  The restored state is a
        // *new* branch (a rollback must not be re-applied) that carries the
        // checkpoint's commit number and cumulative forward.
        private void AdoptIncomeContinuation(Guid branch, ulong commitSeq, long cumulative)
        {
            WaitForIncomeRecoveryWrite();
            incomePersistPending = false;
            incomePersistInFlight = false;
            incomePersistAttempts = 0;
            incomePersistAt = 0f;
            persistCommitSeq = 0;
            persistCumulative = 0;
            incomeLedger.Reset(branch);
            incomeLedger.CommitSeq = commitSeq;
            incomeLedger.TotalCommitted = cumulative;
            incomeWallets.Clear();
            coinClaims.Clear();
            pendingIncomeCommits.Clear();
            announceWindows.Clear();
            LocalWallet();
            InstallLocalIncomeBaseline(commitSeq, cumulative);
            incomeBaselineInstalls++;
        }

        // ---- recovery domains (plan 6.5) ----

        // The income and live-coin domains the recovery barrier waits for.  Each
        // one reports a real install for the *same* baseline id: the watermark
        // install credits nothing until the wallet is really there, and the live
        // coin install is part of the same snapshot, so a receiver that has only
        // one of them is still "catching up".
        private sealed class IncomeDomainProvider : IRecoveryDomainProvider
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly string domain;

            public IncomeDomainProvider(EtgMultiplayerPlugin plugin, string domain)
            {
                this.plugin = plugin;
                this.domain = domain;
            }

            public string Domain { get { return domain; } }

            public bool IsReady(RecoveryBaseline baseline)
            {
                return plugin.IncomeDomainReady(domain, baseline);
            }

            public void OnRecoveryCancelled(string reason)
            {
                plugin.OnIncomeRecoveryCancelled(domain, reason);
            }
        }

        private bool IncomeDomainReady(string domain, RecoveryBaseline baseline)
        {
            if (!RecoveryNamespaceMatches(baseline) || (domain != "income" && domain != "live-coins")) return false;
            if (hosting) return true;   // the host owns the authority it would install
            if (!incomeBaselineInstalled || !baseline.SameNamespace(incomeInstalledNamespace)
                || !LocalWallet().BranchId.Equals(baseline.BranchId)) return false;
            if (domain == "live-coins") return liveCoinsInstalled;
            return true;
        }

        private void OnIncomeRecoveryCancelled(string domain, string reason)
        {
            // A different session/branch/floor invalidated the install: the next
            // baseline must be installed again from the host, and nothing may be
            // credited in the meantime.
            if (hosting) return;
            incomeBaselineInstalled = false;
            liveCoinsInstalled = false;
            incomeInstalledNamespace = new RecoveryBaseline();
            incomeBaselineCancels++;
            LogBoth("Income domain '" + domain + "' install cancelled (" + reason + ").");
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
