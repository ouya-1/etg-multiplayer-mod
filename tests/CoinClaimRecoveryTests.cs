using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a - b).sqrMagnitude); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Clamp(int x, int min, int max) { return Math.Max(min, Math.Min(max, x)); } }
    // #239 R1: the claim check reads the live transform, so the stub needs one.
    // Unity converts Vector3 to Vector2 implicitly; here the pose is already a Vector2.
    public class Transform { public Vector2 position; }
    public class CurrencyPickup
    {
        public bool PreventPickup;
        public Transform transform = new Transform();
        private bool m_hasBeenPickedUp;
        public void Touch() { m_hasBeenPickedUp = true; }
        public bool Latched { get { return m_hasBeenPickedUp; } }
    }
    public class PlayerController { public Vector2 CenterPosition; }
    public class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer;
    }
    public struct PeerHandle { public bool IsValid; }
    public class Peer
    {
        public int assignedSlot, floor;
        public bool hasPos;
        public Vector2 lastPos;
        public float poseUpdatedAt;
        public PeerHandle handle;
    }
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient, hosting, down;
        private int mySlot = 1, myFloor = 1;
        private uint nextCoinClaimId = 1;
        private uint nextCoinId = 1;
        private PeerHandle manualPeer = new PeerHandle { IsValid = true };
        private int coinClaimLogBurst;
        private float coinClaimLogNextAt;
        private long coinClaimMismatched, coinClaimDuplicatesAnswered, coinClaimsReceived,
            coinClaimStalePoseAccepts, coinCollectRejects, metaCoinClaimsServed, coinClaimTerminalRejects, coinClaimRejects,
            coinClaimStarved, coinClaimRetries, coinClaimGoneRejects, coinClaimLateAccepts;
        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private readonly Dictionary<uint, CoinClaimTransaction> clientClaims = new Dictionary<uint, CoinClaimTransaction>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private readonly CoinClaimRegistry coinClaims = new CoinClaimRegistry();
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private int finishes, removals, applies;
        private static readonly Guid branch = new Guid("ec8fb26a-c48d-4a0c-9fa0-e20e25b00994");
        private static readonly System.Reflection.FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private bool IsCoopDown(int slot) { return down; }
        private Guid IncomeBranch() { return branch; }
        private static uint CommitContentHash(Guid b, ulong seq, long total, uint coin, ulong source, uint ordinal) { return 1; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastRunPacket(byte[] packet) { sent.Add(packet); }
        private void LogBoth(string text) { logs.Add(text); }
        private byte[] BuildCoinGrant(IncomeCommit commit, int amount) { return new byte[1]; }
        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet) { }
        private void ApplyIncomeCommit(IncomeCommit commit, bool host) { applies++; }
        private void HostAnnounceCoinRemoval(uint id) { removals++; }
        private void StartCoinFlight(uint id, byte slot) { finishes++; }
        // #239 R2: the product retires the replica through this path; the fixture only
        // tracks the live map (the native GameObject is out of scope here).
        private void DestroyCoinReplica(uint coinId) { worldCoins.Remove(coinId); }
        private static int checks;
        private static void Check(bool pass, string name)
        {
            checks++;
            Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
            if (!pass) throw new Exception(name);
        }
        private static EtgMultiplayerPlugin New(bool client)
        {
            Time.unscaledTime = 100f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            p.incomeLedger.Reset(branch);
            return p;
        }
        private WorldCoin Coin(uint id)
        {
            WorldCoin coin = new WorldCoin { coinId = id, amount = 5, floor = 1, phase = CoinPhaseGrounded,
                revision = 1, sourceEventId = id, pickup = new CurrencyPickup(), position = new Vector2(1, 2) };
            coin.pickup.transform.position = coin.position;
            worldCoins.Add(id, coin);
            coinTerminals.MarkGrounded(id, 1);
            return coin;
        }
        private CoinClaimTransaction Start(WorldCoin coin)
        {
            coin.pickup.Touch();
            BeginLocalCoinClaim(coin, new PlayerController { CenterPosition = coin.position });
            foreach (CoinClaimTransaction txn in clientClaims.Values) if (txn.CoinId == coin.coinId) return txn;
            return null;
        }
        private void Answer(CoinClaimTransaction txn, byte outcome, uint coinId, ulong seq)
        {
            HandleCoinResult(BuildCoinResult(new CoinClaimResult { ClaimId = txn.ClaimId, CoinId = coinId,
                Outcome = outcome, ResultRevision = 1, CommitSeq = seq }));
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = New(true);
            WorldCoin coin = p.Coin(7);
            CoinClaimTransaction first = p.Start(coin);
            Check(coin.pickup.PreventPickup && !coin.pickup.Latched && p.sent.Count == 1, "touch held without native credit");
            p.Start(coin);
            Check(p.clientClaims.Count == 1 && p.sent.Count == 1, "reentrant touch cannot create a second claim");
            p.Answer(first, CoinClaimOutcome.Rejected, 7, 0);
            Check(!coin.pickup.PreventPickup && !coin.pickup.Latched && p.clientClaims.Count == 0, "rejection restores BOTH native latches");
            for (int i = 0; i < 1000; i++) p.Start(coin);
            Check(p.sent.Count == 1 && !coin.pickup.Latched, "cooldown has no sends and does not re-stick native latch");
            Time.unscaledTime += 1f;
            CoinClaimTransaction retry = p.Start(coin);
            Check(retry != null && retry.ClaimId != first.ClaimId && p.sent.Count == 2, "new touch after cooldown uses a fresh claim");
            p.Answer(first, CoinClaimOutcome.Rejected, 7, 0);
            Check(coin.pickup.PreventPickup && p.clientClaims.Count == 1, "late old receipt cannot release new claim");
            p.Answer(retry, CoinClaimOutcome.Accepted, 7, 4);
            Check(coin.pickup.PreventPickup && p.clientClaims.Count == 0 && p.applies == 0, "accept waits for commit/removal and never credits directly");

            foreach (byte outcome in new byte[] { CoinClaimOutcome.Rejected, CoinClaimOutcome.Expired,
                CoinClaimOutcome.Duplicate, CoinClaimOutcome.Accepted, 255 })
            {
                p = New(true); coin = p.Coin(8); first = p.Start(coin);
                p.Answer(first, outcome, 8, outcome == CoinClaimOutcome.Duplicate ? 9UL : 0UL);
                Check(coin.pickup.PreventPickup == (outcome != CoinClaimOutcome.Rejected), "only rejection re-arms native coin " + outcome);
                Check(p.clientClaims.Count == (outcome == 255 ? 1 : 0), "receipt disposition " + outcome);
                Check(p.applies == 0, "receipt is not income " + outcome);
            }
            p = New(true); coin = p.Coin(8); first = p.Start(coin);
            p.Answer(first, CoinClaimOutcome.Duplicate, 8, 0);
            Check(p.clientClaims.Count == 1 && first.State == CoinClaimTransaction.Open, "duplicate without committed source is not success");
            p.Answer(first, 255, 99, 0);
            Check(p.clientClaims.Count == 1 && first.State == CoinClaimTransaction.Open, "unknown outcome cannot terminate via mismatched coin");
            p.Answer(first, CoinClaimOutcome.Rejected, 99, 0);
            Check(p.clientClaims.Count == 0 && !coin.pickup.PreventPickup && !coin.pickup.Latched, "known mismatched answer re-arms original coin");

            for (int state = 0; state < 4; state++)
            {
                p = New(true); coin = p.Coin(9); first = p.Start(coin);
                if (state == 0) p.coinTerminals.MarkTerminal(9, CoinTerminalState.Collected, 1);
                if (state == 1) coin.phase = 2;
                if (state == 2) p.worldCoins.Remove(9);
                if (state == 3) p.clientClaims.Add(99, new CoinClaimTransaction { CoinId = 9 });
                p.Answer(first, CoinClaimOutcome.Rejected, 9, 0);
                Check(coin.pickup.PreventPickup, "rejection cannot revive terminal/moving/missing/otherwise held coin " + state);
            }
            p = New(true); coin = p.Coin(9); first = p.Start(coin); coin.pickup = null;
            p.Answer(first, CoinClaimOutcome.Rejected, 9, 0);
            Check(p.clientClaims.Count == 0, "destroyed replica still completes rejection");

            p = New(true); coin = p.Coin(10); first = p.Start(coin);
            PlayerController moving = new PlayerController { CenterPosition = new Vector2(4, 5) };
            GameManager.Instance.PrimaryPlayer = moving;
            Time.unscaledTime = first.NextRetryAt;
            p.TickClaimBlock(Time.unscaledTime);
            byte[] repeated = p.sent[p.sent.Count - 1];
            Check(p.sent.Count == 2 && BitConverter.ToUInt32(repeated, 10) == first.ClaimId
                && BitConverter.ToSingle(repeated, 14) == 4 && BitConverter.ToSingle(repeated, 18) == 5,
                "retry keeps identity but sends current PLAYER position, not coin position");
            p.TickClaimBlock(Time.unscaledTime);
            Check(p.sent.Count == 2, "retry respects next-at delay");
            GameManager.Instance.PrimaryPlayer = null;
            Time.unscaledTime = first.NextRetryAt;
            p.TickClaimBlock(Time.unscaledTime);
            Check(p.sent.Count == 2, "missing player cannot manufacture a claim position");
            GameManager.Instance.PrimaryPlayer = moving;
            first.Attempts = CoinClaimAttemptBudget;
            Time.unscaledTime = first.NextRetryAt;
            p.TickClaimBlock(Time.unscaledTime);
            Check(first.Starved && first.Latched && p.applies == 0
                && first.NextRetryAt == Time.unscaledTime + CoinClaimSlowRetrySeconds, "exhaustion switches to slow recovery without unholding or minting");

            p = New(false); coin = p.Coin(12);
            Peer peer = new Peer { assignedSlot = 1, floor = 1, hasPos = true, lastPos = coin.position,
                poseUpdatedAt = Time.unscaledTime, handle = new PeerHandle { IsValid = true } };
            p.remotePlayers.Add(1, peer);
            uint claim = CoinClaimIdNamespace.Compose(1, 1);
            p.HandleCoinClaim(p.BuildCoinClaim(12, CoinClaimIdNamespace.Compose(2, 1), coin.position), peer);
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, new Vector2(float.NaN, 0)), peer);
            p.HandleCoinClaim(p.BuildCoinClaim(12, 1u << 24, coin.position), peer);
            Check(p.sent.Count == 0 && p.applies == 0 && p.coinClaims.Count == 0, "invalid slot/counter/coordinates rejected before dedup or mint");
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.applies == 1 && p.finishes == 1 && p.incomeLedger.TotalCommitted == 5, "valid host claim commits once");
            for (int i = 0; i < 1000; i++) p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.applies == 1 && p.finishes == 1 && p.coinClaimDuplicatesAnswered == 1000, "repeat request returns receipt without repeated income");
            Check(p.logs.Count <= 9, "burst logs bounded while every duplicate still gets its answer");
            Time.unscaledTime += 5f;
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.logs.Count <= 10, "logging resumes at bounded interval");
            WorldCoin duplicate = p.Coin(13); duplicate.sourceEventId = 12;
            p.GrantTeamIncome(duplicate, 1, CoinClaimIdNamespace.Compose(1, 2), peer.handle);
            Check(p.applies == 1 && p.incomeLedger.TotalCommitted == 5 && p.finishes == 2 && p.removals == 1,
                "already-paid source retires duplicate entity without a second income commit");
            CoinClaimResult stored;
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 2), out stored)
                && stored.Outcome == CoinClaimOutcome.Duplicate && stored.CommitSeq != 0, "duplicate receipt names existing committed result");

            p = New(false); coin = p.Coin(14); p.down = true;
            p.HandleCoinClaim(p.BuildCoinClaim(14, claim, coin.position), peer);
            Check(p.applies == 0 && p.finishes == 0, "downed claimant not paid");
            p = New(false); coin = p.Coin(14); peer.floor = 2;
            p.remotePlayers.Add(1, peer);
            p.HandleCoinClaim(p.BuildCoinClaim(14, claim, coin.position), peer);
            Check(p.applies == 0, "different-floor claimant not paid");
            // #239 R1: the distance check must use the live transform, not the registration
            // pose.  A coin thrown out of a chest is metres away from where it was minted.
            p = New(false); coin = p.Coin(15);
            Peer livePeer = new Peer { assignedSlot = 1, floor = 1, hasPos = true, lastPos = coin.position,
                poseUpdatedAt = Time.unscaledTime, handle = new PeerHandle { IsValid = true } };
            coin.pickup.transform.position = new Vector2(coin.position.x + 40f, coin.position.y);
            p.HandleCoinClaim(p.BuildCoinClaim(15, CoinClaimIdNamespace.Compose(1, 5), coin.position), livePeer);
            Check(p.applies == 0, "registered pose no longer decides the claim distance (#239 R1)");
            coin.pickup.transform.position = coin.position;
            p.HandleCoinClaim(p.BuildCoinClaim(15, CoinClaimIdNamespace.Compose(1, 6), coin.position), livePeer);
            Check(p.applies == 1 && p.incomeLedger.TotalCommitted == 5,
                "live transform decides the claim distance (#239 R1)");

            // #239 R2: a final "gone" answer ends the claim and retires the local copy
            // instead of re-claiming a coin the host no longer has.
            p = New(true); coin = p.Coin(16); first = p.Start(coin);
            p.Answer(first, CoinClaimOutcome.RejectedGone, 16, 0);
            Check(p.clientClaims.Count == 0 && !p.worldCoins.ContainsKey(16) && p.coinTerminals.IsTerminal(16)
                && p.applies == 0, "gone answer retires the local replica without local income (#239 R2)");

            // #239 R2: the host must answer "gone" - not the retryable "rejected" - for an
            // id it minted and no longer has, and keep the retryable answer for an id it
            // never minted.
            p = New(false); coin = p.Coin(17); p.nextCoinId = 40;
            Peer gonePeer = new Peer { assignedSlot = 1, floor = 1, hasPos = true, lastPos = coin.position,
                poseUpdatedAt = Time.unscaledTime, handle = new PeerHandle { IsValid = true } };
            CoinClaimResult goneAnswer;
            p.HandleCoinClaim(p.BuildCoinClaim(27, CoinClaimIdNamespace.Compose(1, 7), coin.position), gonePeer);
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 7), out goneAnswer)
                && goneAnswer.Outcome == CoinClaimOutcome.RejectedGone,
                "retired coin id is answered gone (#239 R2)");
            p.HandleCoinClaim(p.BuildCoinClaim(41, CoinClaimIdNamespace.Compose(1, 8), coin.position), gonePeer);
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 8), out goneAnswer)
                && goneAnswer.Outcome == CoinClaimOutcome.Rejected,
                "never-minted coin id stays retryable (#239 R2)");

            // #239 R2: the per-coin budget stops the fast re-claim loop a retryable refusal
            // used to restart forever, without locking a real pickup out.
            p = New(true); coin = p.Coin(18);
            for (int i = 0; i <= CoinClaimAttemptBudget; i++)
            {
                CoinClaimTransaction attempt = p.Start(coin);
                if (attempt != null) p.Answer(attempt, CoinClaimOutcome.Rejected, 18, 0);
                Time.unscaledTime += CoinRejectedTouchRetrySeconds;
            }
            Check(coin.claimStarved, "per-coin claim budget is recorded (#239 R2)");
            int sendsBefore = p.sent.Count;
            Time.unscaledTime += 1f;
            Check(p.Start(coin) == null && p.sent.Count == sendsBefore,
                "starved coin stops fast re-claims (#239 R2)");
            Time.unscaledTime += CoinClaimSlowRetrySeconds;
            Check(p.Start(coin) != null, "starved coin still retries slowly so a real pickup lands");
            Console.WriteLine("COIN-RECOVERY checks=" + checks + " failures=0");
            return 0;
        }
    }
}
