using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // The registered targets stay on their original type and in their original file.
    public partial class EtgMultiplayerPlugin
    {
        private static void HostShopStealableSyncPostfix(BaseShopController __instance)
        {
            PublishShopStealableUpdate(Instance, __instance);
        }

        private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result)
        {
            return ReplayShopStealableTrap(__instance, packet, ref __result);
        }

        private void HandleCoinBaseline(byte[] packet)
        {
            CurrencyBaselineFlow.HandleCoinBaseline(new CurrencyBaselinePort(this), packet);
        }

        private static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount)
        {
            return CurrencyBaselineFlow.ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount, CoinBaselineCoinSize);
        }

        private void InstallIncomeBaseline(ulong commitSeq, long cumulative, uint cutRevision,
            byte[] packet, int terminalOffset, int terminalCount, int coinOffset, int coinCount, Guid branch)
        {
            CurrencyBaselineFlow.InstallIncomeBaseline(new CurrencyBaselinePort(this), commitSeq, cumulative, cutRevision, packet, terminalOffset, terminalCount, coinOffset, coinCount, branch);
        }

        private bool TryPrepareBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, out CoinTerminalLedger prepared,
            bool replaceCoinNamespace = false)
        {
            return CurrencyBaselineFlow.TryPrepareBaselineCoinState(new CurrencyBaselinePort(this), packet, terminalOffset, terminalCount, coinOffset, coinCount, cutRevision, out prepared, replaceCoinNamespace);
        }

        private void InstallBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, CoinTerminalLedger prepared, CurrencyPickup[] templates,
            bool replaceCoinNamespace = false)
        {
            CurrencyBaselineFlow.InstallBaselineCoinState(new CurrencyBaselinePort(this), packet, terminalOffset, terminalCount, coinOffset, coinCount, cutRevision, prepared, templates, replaceCoinNamespace);
        }

        private static Guid baselineIdFrom(Guid branch, ulong commitSeq, long cumulative)
        {
            return CurrencyBaselineFlow.baselineIdFrom(branch, commitSeq, cumulative);
        }

        private void RequestIncomeBaseline(string reason)
        {
            CurrencyBaselineFlow.RequestIncomeBaseline(new CurrencyBaselinePort(this), reason);
        }

        private bool ApplyLiveCoinBaseline(byte[] packet, int coinOffset, int coinCount, CurrencyPickup[] templates)
        {
            return CurrencyBaselineFlow.ApplyLiveCoinBaseline(new CurrencyBaselinePort(this), packet, coinOffset, coinCount, templates);
        }

        private byte[] BuildCoinBaseline(CoinTerminalLedger replacement = null, ulong generation = 0)
        {
            return CurrencyBaselineFlow.BuildCoinBaseline(new CurrencyBaselinePort(this), replacement, generation);
        }

        private void SendIncomeBaseline(Peer peer, string reason)
        {
            CurrencyBaselineFlow.SendIncomeBaseline(new CurrencyBaselinePort(this), peer, reason);
        }

        private void InstallLocalIncomeBaseline(ulong commitSeq, long cumulative)
        {
            CurrencyBaselineFlow.InstallLocalIncomeBaseline(new CurrencyBaselinePort(this), commitSeq, cumulative);
        }

        private void AdoptIncomeContinuation(Guid branch, ulong commitSeq, long cumulative)
        {
            CurrencyBaselineFlow.AdoptIncomeContinuation(new CurrencyBaselinePort(this), branch, commitSeq, cumulative);
        }

        private bool IncomeDomainReady(string domain, RecoveryBaseline baseline)
        {
            return CurrencyBaselineFlow.IncomeDomainReady(new CurrencyBaselinePort(this), domain, baseline);
        }

        private void OnIncomeRecoveryCancelled(string domain, string reason)
        {
            CurrencyBaselineFlow.OnIncomeRecoveryCancelled(new CurrencyBaselinePort(this), domain, reason);
        }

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

        private struct CurrencyBaselinePort : CurrencyBaselineFlow.IPort
        {
            private readonly EtgMultiplayerPlugin p;
            internal CurrencyBaselinePort(EtgMultiplayerPlugin plugin) { p = plugin; }

            public bool Client { get { return p.IsClient; } }
            public int Slot { get { return p.mySlot; } }
            public ushort Floor { get { return (ushort)(p.IsClient ? p.myFloor : p.hostFloorCounter); } }
            public Guid Participant { get { return p.participantId; } }
            public Guid Authority { get { return p.currencyState.incomeBranchAuthority; } }
            public bool Restored { get { return p.currencyState.incomeWalletRestored; } }
            public CoinNamespaceInstallCore Namespace { get { return p.coinNamespaceInstall; } }
            public CoinIncomeProgressCore Progress { get { return p.currencyState.coinIncomeProgress; } }
            public IncomeBaselinePersistenceCore Persistence { get { return p.currencyState.incomeBaselinePersistence; } }
            public CoinTerminalLedger Ledger { get { return p.currencyState.coinTerminals; } }
            public uint? Frontier { get { return p.coinSnapshotApplying ? (uint?)p.coinSnapshotRevisionBoundary : null; } }
            public int CoinSize { get { return CoinBaselineCoinSize; } }
            public int TerminalSize { get { return CoinBaselineTerminalSize; } }
            public byte AckDurableCode { get { return AckDurable; } }
            public byte AckInMemoryCode { get { return AckInMemory; } }
            public byte AckRecoverRequiredCode { get { return AckRecoverRequired; } }
            public byte AckNeedBaselineCode { get { return AckNeedBaseline; } }
            public WalletApplication Wallet() { return p.LocalWallet(); }
            public bool Unpack(ref byte[] packet, out ulong generation) { return UnpackCoinPacket(ref packet, out generation); }
            public void Ack(ulong seq, byte code) { p.SendIncomeAck(seq, code); }
            public void Log(string message) { p.LogBoth(message); }
            public void Request(string reason) { p.RequestIncomeBaseline(reason); }
            public CurrencyPickup Template(ushort id) { return p.CoinPickupFromWire(id); }
            public void RejectLedger() { p.currencyState.InvalidatePair(); if (p.recoveryReadiness.GameplayAllowed) p.recoveryReadiness.CancelInstall("coin-baseline-ledger"); }
            public void BeginBarrier() { p.BeginRecoveryBarrier("income-baseline", Floor); }
            public bool Ready() { return p.IncomeApplicationReady(true); }
            public void InstallIncome() { p.currencyState.InstallIncome(); }
            public void Relabel() { p.currencyState.incomeBaselineRelabels++; }
            public void CountInstall() { p.currencyState.incomeBaselineInstalls++; }
            public void Persist() { p.RequestIncomePersist(); }
            public void PublishCoins(byte[] packet, int termAt, int terms, int coinAt, int coins, uint cut, CoinTerminalLedger ledger, CurrencyPickup[] templates, bool replace) { p.InstallBaselineCoinState(packet, termAt, terms, coinAt, coins, cut, ledger, templates, replace); }
            public IncomeCommit Commit(Guid branch, ulong seq, long total) { return SyntheticCommit(branch, seq, total, 0u, CommitContentHash(branch, seq, total, 0u, 0UL, 0u)); }
            public void Credit(long delta) { PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (player != null && player.carriedConsumables != null)
                    player.carriedConsumables.Currency += (int)Math.Min(delta, int.MaxValue); }
            public void ClearClaimsAndFlights() { p.currencyState.clientClaims.Clear();
                foreach (AnnouncedCoin announced in p.currencyState.announcedCoins.Values)
                {
                    announced.adoptedCoinId = 0;
                    announced.adoptedRevision = 0;
                }
                foreach (CoinFlight flight in p.currencyState.coinFlights) p.RetireCoinView(flight.coin);
                p.currencyState.coinFlights.Clear(); }
            public void InvalidatePair() { p.currencyState.InvalidatePair(); }
            public void PublishPair() { p.currencyState.PublishPair(); p.currencyState.incomeInstalledNamespace = p.recoveryReadiness.Current; }
            public bool ApplyRows(byte[] packet, int at, int count, CurrencyPickup[] templates) { return p.ApplyLiveCoinBaseline(packet, at, count, templates); }
            public void CompleteAdoptions() { p.TryCompleteAllAdoptedCoins(); }
            public void CancelIncomplete() { if (!p.currencyState.liveCoinsInstalled && p.recoveryReadiness.GameplayAllowed) p.recoveryReadiness.CancelInstall("live-coin-baseline-incomplete"); }
            public float Now { get { return Time.unscaledTime; } }
            public float RequestInterval { get { return CoinBaselineRequestSeconds; } }
            public bool Hosting { get { return p.hosting; } }
            public byte Grounded { get { return CoinPhaseGrounded; } }
            public uint MagicValue { get { return Magic; } }
            public byte BaselineTag { get { return MsgCoinBaseline; } }
            public byte Version { get { return ProtocolRevision; } }
            public ulong CommitSequence { get { return p.currencyState.incomeLedger.CommitSeq; } }
            public long TotalCommitted { get { return p.currencyState.incomeLedger.TotalCommitted; } }
            public Guid Branch { get { return p.IncomeBranch(); } }
            public Dictionary<uint, WorldCoin> Coins { get { return p.currencyState.worldCoins; } }
            public bool SuppressMeta(uint id) { return MetaCoinRules.ShouldSuppressClientMetaReplica(p.currencyState.localCollectedMetaCoins.Contains(id)); }
            public void DestroyReplica(uint id) { p.DestroyCoinReplica(id); }
            public void Follow(WorldCoin coin, Vector2 position) { p.FollowCoinWirePose(coin, position); }
            public void CreateReplica(WorldCoin coin, CurrencyPickup pickup) { p.CreateCoinReplica(coin, pickup); }
            public Vector2 WirePose(WorldCoin coin) { return p.CoinWirePose(coin); }
            public void CountLiveCoin() { p.currencyState.liveBaselineCoins++; }
            public void CountLiveInstall() { p.currencyState.liveBaselineInstalls++; }
            public void Queue(Peer peer) { p.currencyState.incomeBaselineRequestsServed++; p.QueueCoinBaseline(peer); }
            public void InstallLocal() { p.currencyState.InstallLocal(); }
            public void WaitRecoveryWrite() { p.WaitForIncomeRecoveryWrite(); }
            public void ResetLedger(Guid branch, ulong seq, long total) { p.currencyState.incomeLedger.Reset(branch); p.currencyState.incomeLedger.CommitSeq = seq; p.currencyState.incomeLedger.TotalCommitted = total; }
            public void ClearContinuationCaches() { p.currencyState.incomeWallets.Clear(); p.currencyState.coinClaims.Clear(); p.currencyState.pendingIncomeCommits.Clear(); p.currencyState.announceWindows.Clear(); }
            public bool Matches(RecoveryBaseline baseline) { return p.RecoveryNamespaceMatches(baseline); }
            public bool IncomeInstalled { get { return p.currencyState.incomeBaselineInstalled; } }
            public bool LiveInstalled { get { return p.currencyState.liveCoinsInstalled; } }
            public RecoveryBaseline InstalledNamespace { get { return p.currencyState.incomeInstalledNamespace; } }
            public void ClearInstalledNamespace() { p.currencyState.incomeInstalledNamespace = new RecoveryBaseline(); p.currencyState.incomeBaselineCancels++; }
            public void WriteU16(byte[] target, int offset, ushort value) { new StatsBytes { U16 = value }.Put16(target, offset); }
            public void WriteU32(byte[] target, int offset, uint value) { new StatsBytes { U32 = value }.Put32(target, offset); }
            public void WriteU64(byte[] target, int offset, ulong value) { new StatsBytes { U64 = value }.Put64(target, offset); }
            public void WriteSingle(byte[] target, int offset, float value) { new StatsBytes { Single = value }.Put32(target, offset); }
        }
    }

    internal sealed class ShopStealableCore
    {
        private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();
        private int hostShopStealableFloor = int.MinValue;
        private readonly Func<BaseShopController, int> trapId;

        internal ShopStealableCore(Func<BaseShopController, int> trapId)
        {
            this.trapId = trapId;
        }

        internal void EnterFloor(int floor)
        {
            if (hostShopStealableFloor == floor) return;
            hostShopStealableFloor = floor;
            hostShopStealableState.Clear();
        }

        internal bool TryRecordChange(int id, bool stealable)
        {
            bool previous;
            if (!hostShopStealableState.TryGetValue(id, out previous)) previous = false;
            if (previous == stealable) return false;
            hostShopStealableState[id] = stealable;
            return true;
        }

        internal BaseShopController FindShopByTrapIdOrPosition(List<BaseShopController> shops, int id, Vector2 position)
        {
            if (shops == null) return null;
            BaseShopController nearest = null;
            float best = 4f;
            bool finitePos = !float.IsNaN(position.x) && !float.IsInfinity(position.x)
                && !float.IsNaN(position.y) && !float.IsInfinity(position.y);
            for (int i = 0; i < shops.Count; i++)
            {
                BaseShopController candidate = shops[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (trapId(candidate) == id) return candidate;
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            return nearest;
        }
    }
}
