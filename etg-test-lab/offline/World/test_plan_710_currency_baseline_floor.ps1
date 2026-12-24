#requires -Version 7
# #710: standalone, in-memory offline fixture. Reuse the cross-session Unity
# doubles and product member manifest; no game assemblies, transport or output files.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
function Product([string]$name) {
    Read-Product "EtgMultiplayer$name"
}
. (Join-Path $PSScriptRoot "../Session/test_cross_session_coin_reset.ps1") -IndexOnly
# The shared index has already rebound the Unity fixture's seeds and reads to this revision's owners.
$fixture = $coinFixture
# Replace only the queue stub; use the actual host queue, cursor and packet builder.
$fixture = $fixture.Replace('private void QueueCoinBaseline(Peer target) { }',
    'private byte[] WrapRunPacket(byte[] packet) { return packet; }')
$units = @('CoinBaselineWire','CoinBaselineTransfer','Income','RecoveryReadiness','Protocol',
    'ReliableStream','MetaCoinRules','PersonalCoinRules','Transport','PacketSlice','DifficultyRules','DifficultyWire') | ForEach-Object { Product $_ }
# IndexOnly excludes the transfer pump. Use its current owner and production port.
$owner = @(Coin-Members EtgMultiplayerNpcCoopFixes)
$transfer = foreach ($name in 'CoinBaselineDelivery','coinBaselineSnapshots','coinBaselineDeliveries','coinBaselineReceiver',
    'coinSnapshotApplying','coinSnapshotRevisionBoundary','CoinBaselinePort','TryAdvanceHostCoinCut','QueueCoinBaseline',
    'TickCoinBaselineTransfers','TickCoinBaselineRecovery','HandleCoinBaselineChunk','MatchesCoinBaselineSnapshot',
    'BeginOrKeepCoinBaselineSnapshot','ApplyPendingCoinSnapshot','ResetCoinBaselineTransfers') {
    $found = @($owner.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($found.Count -ne 1) { throw "Expected one production coin transfer member $name; found $($found.Count)" }
    $found[0].ToString()
}
$fixture = $fixture.Replace('private sealed class Peer {', 'internal sealed class Peer { internal uint originBinding = 10;').
    Replace('return hosting && slot == peer.assignedSlot ? peer : null;', 'return hosting && slot == peer.assignedSlot ? peer : hosting && slot >= 2 && slot <= 3 ? seats[slot] : null;').
    Replace('if (state == AckNeedBaseline) needBaselineRequests++;', 'if (state == AckNeedBaseline) needBaselineRequests++; CurrencyClaims.SendIncomeAck(new CurrencyClaimPort(this), sequence, state);').
    Replace('private SendResult TrySendTo(byte[] packet, PeerHandle destination) { sent.Add(packet); return SendResult.Sent; }', @'
private SendResult TrySendTo(byte[] packet, PeerHandle destination) {
    if (!destination.IsValid) return SendResult.Failed;
    if (hosting && routes != null) {
        if (destination.id == blocked) return SendResult.WouldBlock;
        routes[destination.id].Add(packet);
    }
    sent.Add(packet);
    return SendResult.Sent;
}
'@)
$units += Read-Product CoinWire
$units += $projectionUnits
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($transfer -join [char]10) + '}}'
function FloorMembers([string]$File, [string]$Type, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $File)).GetRoot()
    $nodes = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Type })
    if ($nodes.Count -ne 1) { throw "Expected one $Type in $File" }
    foreach ($name in $Names) {
        $selected = @($nodes[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($selected.Count -ne 1) { throw "Expected one $Type.$name in $File" }
        $selected[0].ToString()
    }
}
# No parallel ledgers: the older fixture's unqualified reads forward to the
# same actual state that the transport and the baseline port will mutate.
$currencyField = (FloorMembers Currency EtgMultiplayerPlugin @('currencyState'))
$fixture = $fixture.Replace('private EtgMultiplayerPlugin currencyState { get { return this; } }', $currencyField).
    Replace('private readonly IncomeLedger incomeLedger = new IncomeLedger();','private IncomeLedger incomeLedger { get { return currencyState.incomeLedger; } }').
    Replace('private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();','private CoinTerminalLedger coinTerminals { get { return currencyState.coinTerminals; } }').
    Replace('public sealed class PlayerController', 'public sealed class HealthHaver { public bool PreventAllDamage; } public sealed class PlayerController').
    Replace('public Consumables carriedConsumables = new Consumables();','public Consumables carriedConsumables = new Consumables(); public HealthHaver healthHaver = new HealthHaver();')
$baselinePort = FloorMembers ShopStealable EtgMultiplayerPlugin @('CurrencyBaselinePort')
$recoveryFields = FloorMembers RecoveryCompletion EtgMultiplayerPlugin @('clientRecoveryGate','clientRecoveryRequired','pendingClientJournal','clientRecoveryHandshake','coopRecoveryInteraction')
$persistInterval = FloorMembers RecoveryState EtgMultiplayerPlugin @('ClientRecoveryPersistInterval','RecoveryPersistSeconds')
# Project the real state and its record types, not the unrelated file-writer
# handle. The fixture's existing persistence seam stays detached from disk.
$stateSource = Product CurrencyState
$stateRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($stateSource).GetRoot()
$stateType = @($stateRoot.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerCurrencyState' })
if ($stateType.Count -ne 1) { throw 'Expected one real currency state owner' }
$fileWrite = @($stateType[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'incomeRecoveryWrite' })
if ($fileWrite.Count -ne 1 -or $fileWrite[0].Declaration.Type.ToString() -cne 'RecoveryFileWriter.Write') { throw 'Unexpected income file-write handle' }
$units += $stateSource.Remove($fileWrite[0].SpanStart,$fileWrite[0].Span.Length)
$records = FloorMembers Currency EtgMultiplayerPlugin @('MetaClaimResend','HostRecentTeamMint','PendingPersonalCoinCredit')
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($records -join [char]10) + '}}'
$fixture = $fixture.Replace('private static void LogBoth(string message) { }','private void LogBoth(string message) { }')
$units += Product CurrencyBaseline
$units += Product IncomeBaselineGateCore
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($baselinePort) + $recoveryFields + $persistInterval -join [char]10) + '}}'
# The durability helper here is only the existing packet identity/serialization
# math, never its file writer, ACK completion or enqueue path.
$commitMath = FloorMembers CurrencyDurability IncomeJournalDurability @('CommitContentHash','SyntheticCommit')
$units += 'namespace EtgMultiplayer { internal static class IncomeJournalDurability {' + ($commitMath -join [char]10) + '}}'
$words = FloorMembers RecoveryCompletion EtgMultiplayerPlugin @('PutIncomeWord32','PutIncomeWord64')
$wireConstants = FloorMembers Currency EtgMultiplayerPlugin @('CoinPhaseExpired','CoinGrantAckPacketSize','MsgCoinGrantAck')
$claims = @(FloorMembers CurrencyClaims CurrencyClaimCoordinator @('ApplyIncomeCommit','HoldCoinGrant','HandleCoinGrant','WalletAckState','SendIncomeAck','HandleCoinGrantAck','RetireFinishedDeliveries'))
$view = @(FloorMembers CurrencyWorldView WorldCoinPresentation @('HandleCoinSpawn','FollowCoinWirePose','CreateCoinReplica','DestroyCoinReplica',
    'StartCoinFlight','RetireCoinView'))
# Narrow each real struct to the members directly referenced by the selected
# flow, preserving its constructor and the production receiver.
function FloorPort([string]$File,[string]$Type,[string[]]$Bodies) {
    $text = $Bodies -join [char]10
    $methods = @([regex]::Matches($text,'\b(?:port|Port)\.(?<member>\w+)') | ForEach-Object {$_.Groups['member'].Value} | Sort-Object -CaseSensitive -Unique)
    "internal struct $Type {" + ((FloorMembers $File $Type (@('owner',$Type) + $methods)) -join [char]10) + '}'
}
function FloorFlow([string]$File,[string]$Type,[string]$Declaration,[string[]]$Bodies) {
    # Lexical aliases are per unit, not part of the common imports.
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $File)).GetRoot()
    $typeNode = @($root.Members.Members | Where-Object {$_.Identifier.ValueText -ceq $Type})
    if ($typeNode.Count -ne 1) { throw "Expected one namespace-level $Type" }
    $unitAliases = @($root.Usings | Where-Object Alias | ForEach-Object ToString)
    $localAliases = @($typeNode[0].Parent.Usings | Where-Object Alias | ForEach-Object ToString)
    ($unitAliases -join [char]10) + [char]10 + 'namespace EtgMultiplayer {' + ($localAliases -join [char]10) + [char]10 + $Declaration + ' {' + ($Bodies -join [char]10) + '}}'
}
$units += FloorFlow CurrencyClaims CurrencyClaimCoordinator 'internal sealed class CurrencyClaimCoordinator' $claims
$units += FloorFlow CurrencyWorldView WorldCoinPresentation 'internal static class WorldCoinPresentation' $view
$claimPort = FloorPort CoinAttract CurrencyClaimPort $claims
$viewPort = FloorPort PickupState WorldCoinViewPort $view
$claimState = 'private sealed class CoinAttractLocalState {' + (FloorMembers CoinAttract CoinAttractLocalState @('Claims')) + '}'
$claimOwner = FloorMembers CoinAttract EtgMultiplayerPlugin @('coinAttractLocalState','CurrencyClaims')
$claimOwner += FloorMembers CoinAttract EtgMultiplayerPlugin @('HandleCoinGrantAck')
$claimOwner += FloorMembers ShopStealable EtgMultiplayerPlugin @('SendIncomeBaseline')
$handshake = FloorMembers RecoveryState EtgMultiplayerPlugin @('ForwardPendingRecoveryHandshake')
$handshake += FloorMembers Reconnect EtgMultiplayerPlugin @('ProcessPendingRecoveryHandshake','ClientRecoveryHandshakeMatches','pendingRecoveryHandshakePeer','RecoveryHandshakeNonceOffset')
# The real receive/forwarding chain is present, but this floor-only fixture
# never stages a handshake. Reaching native handshake work is an error.
$fixture = $fixture.Replace('private sealed class ClientRecoveryHandshake { }','private sealed class ClientRecoveryHandshake { public Guid nonce; }').
    Replace('private Dungeonator.RoomHandler CoinAttractRoomAt(Vector2 point)','private static Dungeonator.RoomHandler CoinAttractRoomAt(Vector2 point)')
$seams = @"
private bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake pending) { throw new InvalidOperationException("unexpected native handshake in #710"); }
private void CompleteClientRecoveryHandshake(byte[] data, PeerHandle from) { throw new InvalidOperationException("unexpected native handshake completion in #710"); }
private void RepublishLocalDoctorPresentation() { throw new InvalidOperationException("unexpected native doctor republish in #710"); }
private static Guid ReadParticipantId(byte[] data, int offset) { return EnvelopeCodec.ReadGuid(data, offset); }
private void SendRunPacket(byte[] packet, PeerHandle target) { TrySendTo(packet, target); }
"@
$extra = @($words) + $wireConstants + @($claimPort,$viewPort,$claimState) + $claimOwner + $handshake + @($seams)
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($extra -join [char]10) + '}}'
$units += $fixture
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + (@($guard) + @($gate) + $extracted -join [Environment]::NewLine) + '}}'
$units += @'
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Peer[] seats = new Peer[4];
        private List<byte[]>[] routes;
        private int blocked;

        private static void CheckComplementaryLoss(int percent)
        {
            Time.unscaledTime = 0;
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            MakeGrantPacket(host, 1, 5, 1);
            for (uint id = 2; id <= 500; id++) host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);
            var clients = new EtgMultiplayerPlugin[4];
            var games = new GameManager[4];
            host.routes = new List<byte[]>[4];
            byte[] initial = null;
            for (int slot = 1; slot <= 3; slot++)
            {
                host.routes[slot] = new List<byte[]>();
                host.seats[slot] = slot == 1 ? host.peer : new Peer { assignedSlot = slot, handle = new PeerHandle { id = slot } };
                var client = clients[slot] = CreateClient();
                games[slot] = GameManager.Instance;
                client.sessionAuthority.AssignSlot((byte)slot);
                client.runBranchId = branch;
                client.wireAdmission.BeginHost(host.wireSessionId);
                client.TickCoinBaselineRecovery(0);
                byte[] ack = client.sent[client.sent.Count - 1];
                if (slot == 1) initial = ack;
                host.HandleCoinGrantAck(ack, host.seats[slot]);
            }
            int rounds = percent == 20 ? 10 : 4, lost = 0, firstInstall = -1;
            var sequences = new HashSet<ulong>();
            for (int round = 0; round < rounds; round++)
            {
                if (round > 0)
                {
                    GameManager.Instance = games[1];
                    var impaired = clients[1];
                    int before = impaired.sent.Count;
                    impaired.TickCoinBaselineRecovery(Time.unscaledTime);
                    if (!impaired.currencyState.incomeBaselineInstalled && impaired.sent.Count == before)
                        throw new Exception("incomplete seat did not request repair");
                    host.HandleCoinGrantAck(impaired.sent.Count > before ? impaired.sent[impaired.sent.Count - 1] : initial, host.peer);
                }
                for (int tick = 0; tick < 6; tick++)
                {
                    host.blocked = tick == 0 ? 1 : 0;
                    host.TickCoinBaselineTransfers(Time.unscaledTime);
                    Time.unscaledTime += 0.125f;
                }
                for (int slot = 1; slot <= 3; slot++)
                {
                    GameManager.Instance = games[slot];
                    var client = clients[slot];
                    var parts = host.routes[slot];
                    if (parts.Count != (round == 0 || slot == 1 ? 5 : 0)) throw new Exception("unexpected seat pacing");
                    for (int index = parts.Count - 1; index >= 0; index--)
                    {
                        byte[] part = parts[index];
                        if (slot == 1)
                        {
                            sequences.Add(BitConverter.ToUInt64(part, 8));
                            if ((index == (round % 2 == 0 ? 1 : 3) && (percent != 15 || round < 3))
                                || (percent == 30 && round % 2 == 0 && index == 2)) { lost++; continue; }
                        }
                        client.HandleCoinBaselineChunk(part);
                        client.HandleCoinBaselineChunk(part);
                    }
                    parts.Clear();
                    if (slot == 1 && firstInstall < 0 && client.currencyState.incomeBaselineInstalled) firstInstall = round;
                    if (round == 0 && slot != 1) Check(client.currencyState.incomeBaselineInstalled, "healthy seat " + slot);
                }
                Time.unscaledTime += 2.01f;
            }
            Console.WriteLine("loss={0}% missing={1}/{2} sequences={3} first-install-round={4}", percent, lost, rounds*5, sequences.Count, firstInstall+1);
            Check(lost*100 == percent*rounds*5 && firstInstall == 1 && sequences.Count == 1, "same cut complementary loss " + percent);
            for (int slot = 1; slot <= 3; slot++)
                Check(clients[slot].currencyState.incomeBaselineInstalls == 1 && clients[slot].coinTerminals.Count == 500
                    && clients[slot].LocalWallet().InMemoryAppliedEarned == 5 && games[slot].PrimaryPlayer.carriedConsumables.Currency == 5,
                    "exactly one install at seat " + slot);
        }

        private static void CheckFailedInstallRetry()
        {
            Time.unscaledTime = 0;
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireAdmission.BeginHost(host.wireSessionId);
            MakeGrantPacket(host, 1, 5, 1);
            for (uint id = 2; id <= 150; id++) host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);
            host.coinTerminals.MarkGrounded(151, 0);
            host.currencyState.worldCoins[151] = new WorldCoin { coinId = 151, pickupObjectId = 68, amount = 1, floor = 1,
                revision = host.coinTerminals.RevisionOf(151), phase = CoinPhaseGrounded, sourceEventId = 151, ordinal = 1 };
            var template = PickupObjectDatabase.source;
            PickupObjectDatabase.source = null;
            byte[][] failed = host.SendSnapshot();
            foreach (byte[] part in failed) client.HandleCoinBaselineChunk(part);
            Check(!client.currencyState.incomeBaselineInstalled && !client.coinBaselineSnapshots.HasPending
                && client.LocalWallet().InMemoryAppliedEarned == 0 && client.currencyState.worldCoins.Count == 0, "missing template leaves wallet uninstalled");
            PickupObjectDatabase.source = template;
            foreach (byte[] part in failed) client.HandleCoinBaselineChunk(part);
            Check(!client.currencyState.incomeBaselineInstalled && client.currencyState.incomeBaselineInstalls == 0,
                "duplicates do not bypass repair cadence");
            Time.unscaledTime = 3;
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            host.sent.Clear();
            host.HandleCoinGrantAck(client.sent[client.sent.Count - 1], host.peer);
            for (int tick = 0; tick <= failed.Length; tick++) host.TickCoinBaselineTransfers(3f + tick);
            Check(host.sent.Count == failed.Length && BitConverter.ToUInt64(host.sent[0], 8) == BitConverter.ToUInt64(failed[0], 8),
                "repair uses original sequence");
            foreach (byte[] part in host.sent) client.HandleCoinBaselineChunk(part);
            Check(client.currencyState.incomeBaselineInstalled && client.currencyState.liveCoinsInstalled
                && client.currencyState.worldCoins.ContainsKey(151) && client.LocalWallet().InMemoryAppliedEarned == 5,
                "failed install can retry same cut");
            foreach (byte[] part in host.sent) client.HandleCoinBaselineChunk(part);
            Check(!client.coinBaselineSnapshots.HasPending && client.currencyState.incomeBaselineInstalls == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 5, "installed replay is inert");
        }

        private static void CheckCutChanges()
        {
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireAdmission.BeginHost(host.wireSessionId);
            MakeGrantPacket(host, 1, 5, 1);
            for (uint id = 2; id <= 500; id++) host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);
            byte[][] old = host.SendSnapshot();
            foreach (bool poll in new[] { true, false })
            {
                var rebound = CreateClient();
                rebound.runBranchId = branch;
                rebound.wireAdmission.BeginHost(host.wireSessionId);
                for (int part = 1; part < old.Length; part++) rebound.HandleCoinBaselineChunk(old[part]);
                rebound.localOriginBinding++;
                if (poll) rebound.TickCoinBaselineRecovery(Time.unscaledTime);
                rebound.HandleCoinBaselineChunk(old[0]);
                Check(!rebound.currencyState.incomeBaselineInstalled && rebound.LocalWallet().InMemoryAppliedCommit == 0,
                    "no fragments retained across binding change, poll=" + poll);
            }
            for (int part = 1; part < old.Length; part++) client.HandleCoinBaselineChunk(old[part]);
            MakeGrantPacket(host, 501, 7, 501);
            byte[][] current = host.SendSnapshot();
            client.HandleCoinBaselineChunk(current[0]);
            client.HandleCoinBaselineChunk(old[0]);
            Check(!client.currencyState.incomeBaselineInstalled, "no mixing across commits");
            for (int part = 1; part < current.Length; part++) client.HandleCoinBaselineChunk(current[part]);
            Check(client.LocalWallet().InMemoryAppliedEarned == 12 && client.coinTerminals.Count == 501, "complete changed cut");
            ulong previous = BitConverter.ToUInt64(current[0], 8);
            foreach (string change in new[] { "terminal", "namespace", "branch", "binding", "incarnation", "epoch", "wire", "floor" })
            {
                switch (change)
                {
                    case "terminal": host.coinTerminals.MarkTerminal(502, CoinTerminalState.Expired, 0); break;
                    case "namespace": host.coinNamespace++; break;
                    case "branch": host.runBranchId = Guid.NewGuid(); host.incomeLedger.Reset(host.runBranchId); break;
                    case "binding": host.peer.originBinding++; break;
                    case "incarnation": host.peer.incarnationId = Guid.NewGuid(); break;
                    case "epoch": host.sessionAuthority.InstallEpoch(host.sessionEpoch + 1); break;
                    case "wire": host.wireAdmission.BeginHost(Guid.NewGuid()); break;
                    case "floor": host.sessionAuthority.PublishHostFloor(2); break;
                }
                ulong next = BitConverter.ToUInt64(host.SendSnapshot()[0], 8);
                Check(next > previous, "fresh snapshot after " + change);
                previous = next;
            }
        }

        private byte[][] SendSnapshot()
        {
            sent.Clear();
            QueueCoinBaseline(peer);
            for (int i = 0; i < 80 && coinBaselineDeliveries.Count > 0; i++)
                TickCoinBaselineTransfers(i);
            if (sent.Count == 0 || coinBaselineDeliveries.Count > 0) throw new Exception("host queue stalled");
            return sent.ToArray();
        }

        private static void CheckPacedSnapshot(uint terminals, int chunks)
        {
            Time.unscaledTime = 0f;
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireAdmission.BeginHost(host.wireSessionId);
            byte[] preGrant = MakeGrantPacket(host, 1, 5, 1);
            for (uint id = 2; id <= terminals; id++)
                host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);

            // One tick each way: the initial request leaves at t=0, the first
            // chunk at t=0.1. Route any refresh back to the real host queue too.
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            int served = 0;
            byte[] inFlight = null;
            for (int tick = 1; tick <= chunks + 51; tick++)
            {
                Time.unscaledTime += 0.1f;
                if (client.needBaselineRequests > served)
                {
                    host.QueueCoinBaseline(host.peer);
                    served++;
                }
                int beforeSend = host.sent.Count;
                host.TickCoinBaselineTransfers(Time.unscaledTime);
                if (inFlight != null) client.HandleCoinBaselineChunk(inFlight);
                inFlight = host.sent.Count > beforeSend ? host.sent[beforeSend] : null;
                if (tick == chunks) client.HandleCoinGrant(preGrant);
                client.TickCoinBaselineRecovery(Time.unscaledTime);
                if (tick == chunks + 1)
                {
                    Check(client.needBaselineRequests == 1, "paced-no-premature-refresh-" + chunks);
                    Check(client.currencyState.incomeBaselineInstalled && client.currencyState.liveCoinsInstalled
                        && client.currencyState.incomeBaselineInstalls == 1 && client.coinTerminals.Count == terminals
                        && client.LocalWallet().InMemoryAppliedEarned == 5,
                        "paced-first-attempt-installs-" + chunks);
                }
            }
            Check(client.needBaselineRequests == 1 && served == 1 && host.sent.Count == chunks
                && host.coinBaselineDeliveries.Count == 0 && inFlight == null
                && client.currencyState.incomeBaselineInstalls == 1 && client.currencyState.incomeBaselineInstalled,
                "paced-no-refresh-five-seconds-after-install-" + chunks);
        }

        public static void Floor710()
        {
            GameManager original = GameManager.Instance;
            foreach (int percent in new[] { 15, 20, 30 }) CheckComplementaryLoss(percent);
            CheckFailedInstallRetry();
            CheckCutChanges();
            GameManager.Instance = original;
            CheckPacedSnapshot(2400, 22);
            CheckPacedSnapshot(2640, 24);
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireAdmission.BeginHost(host.wireSessionId);
            Time.unscaledTime = 0f;
            MakeGrantPacket(host, 1, 5, 1);
            byte[][] old = host.SendSnapshot();
            client.HandleCoinBaselineChunk(old[0]);
            client.TickRecoveryBarrier();
            Check(client.currencyState.incomeBaselineInstalled && client.currencyState.liveCoinsInstalled
                && client.LocalWallet().InMemoryAppliedCommit == 1 && client.LocalWallet().InMemoryAppliedEarned == 5,
                "normal-install");
            for (uint id = 2; id <= 240; id++)
                host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);
            byte[][] split = host.SendSnapshot();
            Check(split.Length >= 3, "multi-chunk");
            client.HandleCoinBaselineChunk(split[0]); // abandon an in-flight old floor
            host.sessionAuthority.PublishHostFloor(2);
            client.sessionAuthority.PublishClientFloor(2);
            client.TickRecoveryBarrier();
            client.sessionFloorFollow.OpenDescriptorWindow();
            MakeGrantPacket(host, 241, 3, 241);
            byte[][] loading = host.SendSnapshot();
            foreach (byte[] b in loading) client.HandleCoinBaselineChunk(b);
            client.HandleCoinBaselineChunk(split[1]);
            Check(client.LocalWallet().InMemoryAppliedCommit == 1 && !client.currencyState.incomeBaselineInstalled,
                "no-credit-during-load");
            client.sessionFloorFollow.CloseFollowWindow();
            client.sessionFloorFollow.RecordFollowedFloor(2);
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            client.TickRecoveryBarrier();
            Check(client.currencyState.incomeBaselineInstalled && client.LocalWallet().InMemoryAppliedCommit == 2
                && client.coinNamespace == 1, "install-on-native-ready-floor-independent-of-namespace");

            host.coinNamespace = 2;
            MakeGrantPacket(host, 242, 7, 242);
            byte[][] dropped = host.SendSnapshot();
            int before = client.needBaselineRequests;
            client.HandleCoinBaselineChunk(dropped[0]);
            for (int t = 1; t <= 3; t++)
            {
                Time.unscaledTime = t;
                client.HandleCoinBaselineChunk(dropped[0]);
                client.TickCoinBaselineRecovery(t);
            }
            Check(client.needBaselineRequests == before + 1 && client.LocalWallet().InMemoryAppliedCommit == 2,
                "lost-tail-while-installed-duplicate-cannot-starve-or-spam-retry");
            // A late second chunk at t=3 buys two seconds. Replaying older
            // indices must neither shorten that wait nor postpone the next retry.
            client.HandleCoinBaselineChunk(dropped[1]);
            Time.unscaledTime = 4.9f;
            client.HandleCoinBaselineChunk(dropped[0]);
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            Check(client.needBaselineRequests == before + 1, "new-chunk-restarts-stall-window");
            Time.unscaledTime = 5f;
            client.HandleCoinBaselineChunk(dropped[1]);
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            Check(client.needBaselineRequests == before + 2, "reordered-duplicates-do-not-restart-stall-window");
            byte[][] retry = host.SendSnapshot();
            for (int i = retry.Length - 1; i >= 0; i--) client.HandleCoinBaselineChunk(retry[i]);
            client.HandleCoinBaselineChunk(dropped[1]);
            Check(client.coinNamespace == 2 && client.currencyState.incomeBaselineInstalled
                && client.LocalWallet().InMemoryAppliedCommit == 3, "reverse-retry-completes-once");
            byte[] grant = MakeGrantPacket(host, 243, 4, 243);
            client.HandleCoinGrant(grant);
            client.HandleCoinGrant(grant);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4 && client.LocalWallet().InMemoryAppliedEarned == 19
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 19,
                "post-floor-grant-credited-once");
            MakeGrantPacket(host, 244, 2, 244);
            host.coinNamespace = 1;
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4 && client.coinNamespace == 2,
                "stale-same-branch-namespace-refused");
            host.coinNamespace = 2;
            client.sessionFloorFollow.OpenDescriptorWindow();
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            host.sessionAuthority.PublishHostFloor(3);
            client.sessionAuthority.PublishClientFloor(3);
            client.sessionFloorFollow.CloseFollowWindow();
            client.TickCoinBaselineRecovery(5f);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4, "deferred-old-floor-discarded");
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            Check(client.LocalWallet().InMemoryAppliedCommit == 5 && client.LocalWallet().InMemoryAppliedEarned == 21
                && client.currencyState.incomeBaselineInstalled, "current-floor-recovers");
            if (failures != 0) throw new Exception("FAIL #710: " + failures);
            Console.WriteLine("PASS #710 currency baseline floor: " + checks + " checks");
        }
    }
}
'@
# Keep lexical aliases in their original units and compile exclusively to memory.
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join [char]10), '(?m)^using [\w.]+;') | ForEach-Object Value | Where-Object { $_ -cne 'using BepInEx;' } | Sort-Object -Unique
$imports = ($usings -join [char]10) + [char]10
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols([string[]]@($defines -replace '^#define ', ''))
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $units) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($imports + ($unit -replace '(?m)^using [\w.]+;', ''), $options)
})
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
})
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CoinFloor710', $trees, $refs,
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
$image = [IO.MemoryStream]::new()
try {
    $result = $program.Emit($image)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 24) -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($image.ToArray())
} finally { $image.Dispose() }
$assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Floor710()
