#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$policy = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerBirthGroupPolicy.cs'))
$targets = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerPlayerProjectileTargets.cs'))
$router = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerProjectileSnapshotRoute.cs'))
$birthRuntime = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerProjectileBirthRuntime.cs'))
$capture = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerProjectileCaptureLedgerCore.cs'))
$clock = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerEnemyProjectileSpeed.cs'))
$reset = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerGunSoulResetOwnershipCore.cs'))
$world = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerWorld.cs'))

function Get-Fragment([string]$source, [string]$pattern) {
    $hits = [regex]::Matches($source, $pattern)
    if ($hits.Count -ne 1) { throw "Expected one match: $pattern (found $($hits.Count))" }
    return $hits[0].Value
}

# Exercise the real forwarding method, skip branch and clock arguments without Unity.
$forward = Get-Fragment $targets '(?ms)^        private bool BroadcastProjectilePacket\(byte\[\] packet\).*?^        \}\r?$'
$broadcast = Get-Fragment $world '(?ms)^        private bool BroadcastWorldPacket\(byte\[\] packet\).*?^        \}\r?$'
$buffer = Get-Fragment $reset '(?ms)^        internal void BufferWorldPacket\(byte\[\] packet\).*?^        \}\r?$'
if (!$broadcast.Contains('gunSoulResetOwnership.BufferWorldPacket(packet);') -or
    !$buffer.Contains('gunSoulReset.worldPackets.Add((byte[])packet.Clone());')) { throw '#19 missing world queue copy' }
if (!$targets.Contains('ProjectileSnapshotRouter.Receive(this, projectilesState, packet, ProjectileSourceOffset, CorpseProjectileKind);') -or
    !$targets.Contains('float ProjectileSnapshotRouter.IRuntime.ArrivalTime() { return SampleArrivalTime(); }')) {
    throw '#31 snapshot route or arrival port mismatch'
}
$snapshot = Get-Fragment $router '(?ms)^        internal static void Receive\(IRuntime runtime,.*?^        \}\r?$'
$skipPre = Get-Fragment $snapshot '(?ms)^                bool tombstoned = projectilesState\.removedProjectileIds\.Contains\(id\);\r?\n                if \(tombstoned\).*?^                \}\r?$'
$skipPost = Get-Fragment $snapshot '(?ms)^                if \(tombstoned\)\r?\n                \{\r?\n                    projectilesState\.birthGroupLedger\.NoteTombstonedMember\([^;]+\);\r?\n                    continue;\r?\n                \}\r?$'
$skip = $skipPre + "`n" + $skipPost
$member = Get-Fragment $snapshot '(?ms)BirthGroupLedger\.MemberAction groupAction = explicitBirth[^;]+;'
$seal = Get-Fragment $birthRuntime 'BirthGroupLedger\.SealAction action = projectilesState\.birthGroupLedger\.NoteSeal\([^;]+\);'
foreach ($call in @('float arrivedAt = runtime.ArrivalTime();', 'state.lastPacket = arrivedAt;',
    'projectilesState.projectileSourceOffset.Observe(sourceMillis, arrivedAt, sequence)',
    'projectilesState.projectileSourceOffset.Classify(sourceMillis, arrivedAt)',
    'mappedTime = projectilesState.projectileSourceOffset.Map(sourceMillis);',
    'projectilesState.birthGroupLedger.NoteMember(sourceMillis, id, Time.unscaledTime, explicitBirth)',
    'projectilesState.birthGroupLedger.NoteTombstonedMember(sourceMillis, id, Time.unscaledTime, explicitBirth);')) {
    if (!$snapshot.Contains($call)) { throw "#31 snapshot clock mismatch: $call" }
}
if (!$seal.Contains('NoteSeal(groupKey, total, BirthHost.Now)')) { throw '#31 seal clock' }

# Use the exact counter and clock members; flatten only the fixture's state receiver.
$captureField = Get-Fragment $capture '(?m)^\s*private long [^;\r\n]*\bprojectileTombstoneSkips\b[^;\r\n]*;'
# Project only the selected storage from the real grouped declaration.
$captureMembers = $captureField.Replace('projectileSnapshotShapeRejected, ', '').Replace(', projectileLateCreateAttempted', ''),
    (Get-Fragment $capture '(?m)^\s*internal long TombstoneSkips \{[^\r\n]+\}'),
    (Get-Fragment $capture '(?m)^\s*internal void RecordTombstoneSkip\(\) \{[^\r\n]+\}') -join [Environment]::NewLine
$now = (Get-Fragment $clock '(?m)^\s*internal static float Now \{ get \{ return UnityEngine\.Time\.unscaledTime; \} \}').Replace('UnityEngine.Time', 'Time')

$fixture = @'
namespace EtgMultiplayer
{
    using M = EtgMultiplayer.BirthGroupLedger.MemberAction;
    using S = EtgMultiplayer.BirthGroupLedger.SealAction;
    using D = EtgMultiplayer.BirthGroupLedger.GroupDecision;

    public sealed class BirthEdges2311
    {
        private static class Time { internal static float unscaledTime; }
        private sealed class Reset
        {
            internal bool worldStarted = true;
            internal Frame frame = new Frame();
        }
        private sealed class Frame { internal int phase; }
        private Reset gunSoulReset = new Reset();
        private bool IsClient;
        private byte[] worldInput;
        private int worldCalls;
        private bool BroadcastWorldPacket(byte[] packet)
        {
            worldCalls++;
            worldInput = packet;
            return !IsClient;
        }
__FORWARD__

        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private sealed class CaptureLedger { __CAPTURE__ }
        private static class BirthHost { __NOW__ }
        private readonly CaptureLedger captureLedger = new CaptureLedger();
        private BirthEdges2311 projectilesState { get { return this; } }
        private int delivered;
        private M lastAction;
        private void Receive(uint sourceMillis, uint id, float arrivedAt)
        {
            bool explicitBirth = true;
            for (int i = 0; i < 1; i++)
            {
__SKIP__
                __MEMBER__
                lastAction = groupAction;
                delivered++;
            }
        }
        private S Seal(uint groupKey, int total)
        {
            __SEAL__
            return action;
        }
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }
        private void Forward()
        {
            byte[] packet = new byte[16];
            packet[4] = BirthGroupPolicy.MessageTypeProjectile;
            gunSoulReset.frame.phase = 2;
            Check(BroadcastProjectilePacket(packet) && Object.ReferenceEquals(packet, worldInput), "#19 duplicate reset copy");
            gunSoulReset.frame.phase = 3;
            Check(BroadcastProjectilePacket(packet) && Object.ReferenceEquals(packet, worldInput), "#19 normal path");
            IsClient = true;
            Check(!BroadcastProjectilePacket(packet) && worldCalls == 3, "#19 forwarding result");
        }
        private void LastChunk()
        {
            BirthGroupLedger g = birthGroupLedger;
            Time.unscaledTime = 10f;
            Check(Seal(100, 2) == S.Accepted, "seal first");
            Receive(100, 1, 800f);
            Check(lastAction == M.Claim && g.HeldInPendingCount == 1, "live first chunk");
            g.NotePrepared(100, 1, 10f);
            Check(g.DecideGroup(100, 10.01f) == D.WaitMissing, "genuinely missing chunk");
            removedProjectileIds.Add(2);
            Receive(100, 2, 801f);
            Receive(100, 2, 802f);
            List<uint> ids = new List<uint>();
            g.CopyGroupMemberIds(100, ids);
            Check(captureLedger.TombstoneSkips == 2 && delivered == 1, "#22 skip duplicate 0x31");
            Check(ids.Count == 2 && ids[1] == 2 && g.GroupReceivedCount(100) == 2, "#22 received once");
            Check(g.HeldInPendingCount == 0 && !g.IsPending(100, 2), "#22 no pending");
            Check(g.DecideGroup(100, 10.02f) == D.CommitSameFrame, "#22 must not wait for deadline");
            g.NoteCommitted(100, 1, 10.02f);
            g.NoteGroupFinished(100);
            Check(g.MissingMembers == 0 && g.UnpreparedAtDeadline == 0 && g.CommittedMembers == 1, "#22 settled");
        }
        private static void Prime(BirthGroupLedger g)
        {
            Check(g.NoteMember(10, 90, 0f) == M.Passthrough, "legacy member");
            Check(g.NoteSeal(10, 1, 0f) == S.LateIgnored && g.SealSupported, "seal support");
        }
        private void TombstoneFirst()
        {
            BirthGroupLedger g = birthGroupLedger;
            g.NoteTombstonedMember(12, 1, 0f);
            Check(g.OpenGroupCount == 0, "unsupported");
            Prime(g);
            g.SetEnabled(false);
            g.NoteTombstonedMember(12, 1, 0f);
            g.SetEnabled(true);
            g.NoteTombstonedMember(0, 1, 0f);
            g.NoteTombstonedMember(9, 1, 0f);
            Check(g.GroupsOpened == 0, "disabled, zero or stale");
            Time.unscaledTime = 4f;
            removedProjectileIds.Add(1);
            Receive(12, 1, 900f);
            Receive(12, 1, 901f);
            Receive(13, 1, 902f);
            Check(g.GroupsOpened == 1 && g.CandidateGroupsOpened == 1 && g.GroupReceivedCount(12) == 1
                && g.HeldInPendingCount == 0 && g.NoteMember(12, 1, 4f) == M.Late, "#22 failed candidate");
            Check(g.DecideGroup(12, 4.1f) == D.WaitSeal, "tombstone waits for seal");
            Time.unscaledTime = 4.2f;
            Check(Seal(12, 2) == S.Accepted && g.DecideGroup(12, 4.26f) == D.CommitPartial, "#31 first tombstone clock");
            g.NoteGroupFinished(12);
            Check(g.MissingMembers == 1 && g.UnpreparedAtDeadline == 0, "missing control");
            for (uint k = 20; k <= 20 + BirthGroupPolicy.MaxGroups; k++) g.NoteTombstonedMember(k, k, 5f);
            Check(g.OpenGroupCount == BirthGroupPolicy.MaxGroups && g.OverflowEvictedGroups == 1
                && g.HeldInPendingCount == 0 && g.GroupReceivedCount(20) == 0, "#22 capacity");
        }
        private static void ReReceive()
        {
            BirthGroupLedger g = new BirthGroupLedger();
            g.NoteSeal(20, 2, 0f);
            g.NoteSeal(30, 1, 0f);
            Check(g.NoteMember(20, 1, 0f) == M.Claim && g.NoteMember(20, 1, 0f) == M.Claim, "#28 pending retry");
            Check(g.NoteMember(30, 1, 0f) == M.Late && g.HeldInPendingCount == 1, "#28 foreign pending");
            g.NotePrepared(20, 1, 0f);
            Check(g.NoteMember(20, 1, 0f) == M.Late, "#28 prepared");
            g.NoteCommitted(20, 1, 0f);
            // The live object disappears locally while its group is still open.
            Check(g.NoteMember(20, 1, 0f) == M.Late && g.NoteMember(30, 1, 0f) == M.Late, "#28 destroyed replay");
            Check(g.GroupReceivedCount(20) == 1 && g.GroupReceivedCount(30) == 0 && g.HeldInPendingCount == 0, "#28 no stolen slot");
            Check(g.NoteMember(30, 2, 0f) == M.Claim && g.HeldInPendingCount == 1, "#28 fresh id");
            g.NoteReleased(30, 2, 0f);
            Check(g.NoteMember(30, 2, 0f) == M.Late && g.HeldInPendingCount == 0, "#28 released replay");
        }
        private static void OutOfOrder()
        {
            BirthGroupLedger g = new BirthGroupLedger();
            Check(g.NoteSeal(10, 0, 0f) == S.RejectedTotal && g.NoteSeal(10, 513, 0f) == S.RejectedTotal, "B3 totals");
            Prime(g);
            Check(g.NoteMember(100, 1, 0f) == M.Candidate && g.NoteMember(100, 2, 0f) == M.Claim, "A open");
            Check(g.NoteMember(200, 3, 0f) == M.Candidate && g.NoteSeal(200, 1, 0.01f) == S.Accepted, "B sealed first");
            Check(g.NoteSeal(100, 1, 0.02f) == S.RejectedInconsistent, "#29 short seal");
            Check(g.NoteSeal(100, 2, 0.03f) == S.Accepted && g.LastSealKey == 200, "#29 accept A without rollback");
            Check(g.NoteSeal(100, 2, 0.04f) == S.DuplicateIgnored && g.DuplicateSeals == 1, "B3 duplicate");
            Check(g.NoteSeal(150, 1, 0.05f) == S.RejectedStale && g.SealsRejected == 4, "B3 unopened stale");
            Check(g.GroupReceivedComplete(100) && g.OpenGroupCount == 2 && g.SealsAccepted == 2, "#29 sealed totals");
            g.NotePrepared(200, 3, 0.05f);
            Check(g.DecideGroup(200, 0.05f) == D.WaitOlder, "B20 hold");
            g.NotePrepared(100, 1, 0.06f);
            g.NotePrepared(100, 2, 0.06f);
            Check(g.DecideGroup(100, 0.06f) == D.CommitSameFrame, "A complete");
            g.NoteCommitted(100, 1, 0.06f);
            g.NoteCommitted(100, 2, 0.06f);
            g.NoteGroupFinished(100);
            Check(g.DecideGroup(200, 0.06f) == D.CommitSameFrame && g.ReorderedGroups == 0, "B20 normal release");
        }
        private static void BoundedWait()
        {
            BirthGroupLedger g = new BirthGroupLedger();
            g.NoteSeal(100, 2, 0f);
            g.NoteMember(100, 1, 0f);
            g.NotePrepared(100, 1, 0f);
            g.NoteSeal(200, 1, 0.01f);
            g.NoteMember(200, 2, 0.01f);
            g.NotePrepared(200, 2, 0.01f);
            Check(g.DecideGroup(200, 0.05f) == D.WaitOlder && g.DecideGroup(200, 0.3f) == D.CommitSameFrame, "B20 bounded wait");
            g.NoteCommitted(200, 2, 0.3f);
            g.NoteGroupFinished(200);
            Check(g.ReorderedGroups == 1 && g.DecideGroup(100, 0.3f) == D.CommitPartial, "B20 partial");
            g.NoteCommitted(100, 1, 0.3f);
            g.NoteGroupFinished(100);
            Check(g.MissingMembers == 1, "B20 missing");
        }
        private void Expiry()
        {
            BirthGroupLedger g = birthGroupLedger;
            Prime(g);
            Time.unscaledTime = 20f;
            Receive(20, 1, 700f);
            Check(lastAction == M.Candidate && g.DecideGroup(20, 20.1f) == D.WaitSeal, "#31 initial wait");
            Check(g.DecideGroup(20, 20.26f) == D.CommitUnsealed, "#31 use unscaled opening time");
            g.NoteReleased(20, 1, 20.26f);
            g.NoteGroupFinished(20);
            Check(g.NoteMember(20, 2, 20.3f) == M.Late && g.LateGroupMembers == 1, "#30 late new id");
            g.NoteTombstonedMember(20, 3, 20.3f);
            Check(g.NoteSeal(20, 3, 20.3f) == S.DuplicateIgnored && g.OpenGroupCount == 0
                && g.HeldInPendingCount == 0 && g.UnsealedGroups == 1 && g.GroupsOpened == 1, "#30 no resurrection");
            Check(g.NoteMember(21, 4, 20.3f) == M.Candidate, "#30 fresh candidate");
        }
        public static void Run()
        {
            new BirthEdges2311().Forward();
            new BirthEdges2311().LastChunk();
            new BirthEdges2311().TombstoneFirst();
            ReReceive();
            OutOfOrder();
            BoundedWait();
            new BirthEdges2311().Expiry();
            TombstoneCaps();
        }
        private static void TombstoneCaps()
        {
            BirthGroupLedger g = new BirthGroupLedger();
            Prime(g);
            List<uint> ids = new List<uint>();
            // Sealed group with Total=1 already full must reject extra tombstoned ID.
            Check(g.NoteSeal(30, 1, 0.01f) == S.Accepted, "cap seal");
            Check(g.NoteMember(30, 1001, 0.01f) == M.Claim, "cap first member");
            g.NoteTombstonedMember(30, 1002, 0.02f);
            g.CopyGroupMemberIds(30, ids);
            Check(g.GroupReceivedCount(30) == 1 && ids.Count == 1 && !ids.Contains(1002),
                "sealed full group rejects extra tombstone");
            Check(g.NoteMember(32, 1002, 0.025f) == M.Candidate, "rejected tombstone id remains untracked");

            // Unsealed group at MaxGroupMembers (512) must reject 513th tombstoned ID.
            for (uint i = 0; i < 512; i++) g.NoteTombstonedMember(31, 2000 + i, 0.03f);
            g.NoteTombstonedMember(31, 2999, 0.04f);
            ids.Clear();
            g.CopyGroupMemberIds(31, ids);
            Check(g.GroupReceivedCount(31) == 512 && ids.Count == 512 && !ids.Contains(2999),
                "unsealed group caps tombstones at 512");
            Check(g.NoteMember(33, 2999, 0.045f) == M.Candidate, "cap-rejected tombstone id remains untracked");
        }
    }
}
'@
$fixture = $fixture.Replace('__FORWARD__', $forward).Replace('__SKIP__', $skip).Replace('__MEMBER__', $member).Replace('__SEAL__', $seal).Replace('__CAPTURE__', $captureMembers).Replace('__NOW__', $now)
$code = $policy + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414' -ErrorAction Stop
[EtgMultiplayer.BirthEdges2311]::Run()
Write-Output 'PASS #2311 W2 G5: #19 #22 #28 #29 #30 #31 B3 B20'
