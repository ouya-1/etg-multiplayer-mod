#requires -Version 7.0
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$policy = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerBirthGroupPolicy.cs'))
$src = Join-Path $root 'src'
# Rebind the same receiver loops to their standalone production owner.
# Normalize only the fixture's existing native prepare/commit and lease-send seams.
$live = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileBirthRuntime.cs'))
$hostSource = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyProjectileSpeed.cs'))
if ($live -cnotmatch 'internal static class ProjectileBirthGroupFlow\b' -or
    $hostSource -cnotmatch 'ProjectileBirthGroupFlow\.CommitBirthGroupBatch\(this, key, now, releaseUnprepared, ref frameCommitted\)' -or
    $hostSource -cnotmatch 'internal bool CreatePrepared\(NetworkProjectile state\) \{ return owner\.CreateRemoteProjectileCore\(state, true\); \}') {
    throw 'Birth receive service or native boundary changed'
}
$a = $live.IndexOf('internal static void TickBirthGroups(BirthHost host)',[StringComparison]::Ordinal)
$b = $live.IndexOf('private static bool CommitPreparedGroupMember(BirthHost host, NetworkProjectile state, float now)',[StringComparison]::Ordinal)
if ($a -lt 0 -or $b -le $a) { throw 'Expected birth receiver operation span' }
$tick = $live.Substring($a,$b-$a)
$tick = $tick.Replace('EtgMultiplayerProjectilesState projectilesState = host.State;', '').Replace('projectilesState.', '').
    Replace('BirthHost.NowMs()', 'Time.unscaledTime * 1000.0').Replace('BirthHost.Now', 'Time.unscaledTime').
    Replace('host.CommitWithLeaseDeferral(', 'CommitBirthGroupBatch(').Replace('host.CreatePrepared(state)', 'CreateRemoteProjectileCore(state, true)').
    Replace('host.ReturnState(', 'ReturnClientNetworkProjectile(').Replace('AbandonPreparedProjectile(host, ', 'AbandonPreparedProjectile(').
    Replace('CommitPreparedGroupMember(host, ', 'CommitPreparedGroupMember(').
    Replace('CommitBirthGroupMembers(host, ', 'CommitBirthGroupMembers(').Replace('PrepareBirthGroupMembers(host, ', 'PrepareBirthGroupMembers(').
    Replace('PrepareRemoteProjectile(host, ', 'PrepareRemoteProjectile(').
    Replace('BirthGroupTraceRecord(projectilesState, ', 'BirthGroupTraceRecord(').
    Replace('ReleaseBirthGroupMember(projectilesState, ', 'ReleaseBirthGroupMember(').
    Replace('EtgMultiplayerProjectilesState projectilesState, ', '').
    Replace('(BirthHost host, ', '(').Replace('(BirthHost host)', '()').
    Replace('private static ', 'private ').Replace('internal static ', 'private ')
$ledgerSource=[IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileCaptureLedgerCore.cs'))
$ledgerParts = foreach($name in @('birthGroupLastCreateDeferred','birthGroupPrepareFailures','CreationDeferred','BeginPrepare','DeferCreation','RecordPrepareFailure')){
    $hit=@([regex]::Matches($ledgerSource,'(?m)^        (?:private|internal)\s+[^\r\n]*?\b'+$name+'\b[^\r\n]*').Value |
        Where-Object {$_ -cmatch ('^\s*(private|internal)\s+\w+\s+(?:[\w,\s]+,\s+)?'+$name+'\b')})
    if($hit.Count -ne 1){throw "Expected one real capture ledger member: $name"}
    $hit[0]
}
$tick += "private sealed class ProjectileCaptureLedgerCore { $($ledgerParts -join [Environment]::NewLine) }"
$replica = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileReplicaLifecycle.cs'))
$miss = [regex]::Matches($replica, 'else port\.missingEnemyIds\.Add\(state\.owner\);\s*(if \(staged\) port\.ReleaseBirthGroupMember\(state, true\);)\s*return false;')
if ($miss.Count -ne 1) { throw 'Missing template does not release the staged member at the expected branch' }
$missStatement=$miss[0].Groups[1].Value.Replace('port.', '')

# Compile the actual ledger, Tick, prepare/release and commit loops. Stub only engine boundaries.
$fixture = @'
namespace EtgMultiplayer
{
    public sealed class BirthAccounting2311
    {
        private static class Time { public static float unscaledTime; }
        private sealed class NetworkProjectile
        {
            internal uint id, birthGroupKey;
            internal object projectile;
        }
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly HashSet<uint> hidden = new HashSet<uint>();
        private readonly HashSet<uint> visible = new HashSet<uint>();
        private readonly List<uint> scratchEvictedMemberIds = new List<uint>();
        private readonly List<uint> scratchEvictedPreparedIds = new List<uint>();
        private readonly List<uint> scratchEvictedRemainingIds = new List<uint>();
        private readonly List<uint> scratchBirthGroupKeys = new List<uint>();
        private readonly List<uint> scratchBirthGroupMemberIds = new List<uint>();
        private int birthGroupOrphanPreparedNullStates, birthGroupOrphanPreparedMissingProjectiles;
        private int birthGroupPrepareSpreadFrames, birthGroupPrepareFailures;
        private readonly ProjectileCaptureLedgerCore captureLedger=new ProjectileCaptureLedgerCore();
        private uint birthGroupCommitBatchKey;
        private int birthGroupCommitBatchMembers;
        private double birthGroupCommitBatchLastMs,birthGroupCommitBatchMaxMs;
        private int quota = 1000;
        private uint missing = 0;
        private int attempts;
        private static int checks;
        private static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
        private void ReturnClientNetworkProjectile(NetworkProjectile s) { s.birthGroupKey = 0u; }
        private void BirthGroupTraceRecord(byte stage, uint id, uint key, int a, int b, int c) { }
        private bool CreateRemoteProjectileCore(NetworkProjectile state, bool staged)
        {
            attempts++;
            if (state.id == missing)
            {
                __MISS__
                return false;
            }
            if (quota == 0) { captureLedger.DeferCreation(); return false; }
            quota--;
            Check(staged && state.birthGroupKey != 0u, "re-prepared detached member");
            state.projectile = new object();
            preparedProjectiles.Add(state.id, state);
            Check(hidden.Add(state.id), "duplicate hide");
            return true;
        }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy)
        {
            Check(preparedProjectiles.Remove(state.id) && hidden.Remove(state.id), "abandon");
            ReturnClientNetworkProjectile(state);
        }
        private bool CommitPreparedGroupMember(NetworkProjectile state, float now)
        {
            Check(visible.Add(state.id), "duplicate commit");
            birthGroupLedger.NoteCommitted(state.birthGroupKey, state.id, now);
            AbandonPreparedProjectile(state, false);
            return true;
        }

__TICK__

        private void Add(uint key, uint id)
        {
            Check(birthGroupLedger.NoteMember(key, id, 0f) == BirthGroupLedger.MemberAction.Claim, "claim");
            pendingProjectiles.Add(id, new NetworkProjectile { id = id, birthGroupKey = key });
        }
        private void Group(uint key, uint start, int count)
        {
            Check(birthGroupLedger.NoteSeal(key, count, 0f) == BirthGroupLedger.SealAction.Accepted, "seal");
            for (int i = 0; i < count; i++) Add(key, start + (uint)i);
        }
        private void Frame(float now, int expected)
        {
            Time.unscaledTime = now;
            int before = visible.Count;
            TickBirthGroups();
            int delta = visible.Count - before;
            Check(delta == expected, "frame commits: " + delta + ", expected " + expected);
        }
        private void Clean(int live, int ordinary)
        {
            Check(visible.Count == live && preparedProjectiles.Count == 0 && hidden.Count == 0, "stranded hidden");
            Check(birthGroupLedger.OpenGroupCount == 0 && birthGroupLedger.HeldInPendingCount == 0, "ledger not closed");
            Check(pendingProjectiles.Count == ordinary, "wrong pending count");
            foreach (NetworkProjectile s in pendingProjectiles.Values) Check(s.birthGroupKey == 0u, "closed key");
        }
        private void Interrupted(bool tombstone)
        {
            Group(1u, 1u, 129);
            quota = 128;
            Frame(0f, 0);
            Check(hidden.Count == 128 && birthGroupLedger.HeldInPendingCount == 1, "setup 128+1");
            birthGroupLedger.NotePrepared(1u, 2u, 0f);
            for (int i = 0; i < 2; i++)
            {
                if (tombstone) birthGroupLedger.NoteCommitTombstoned(1u, 1u, 0f);
                else birthGroupLedger.NotePrepareFailed(1u, 1u, 0f);
            }
            AbandonPreparedProjectile(preparedProjectiles[1u], false);
            Check(birthGroupLedger.CommitTombstoned + birthGroupLedger.PrepareFailed == 1, "duplicate failure");
            Check(birthGroupLedger.GroupPreparedOutstanding(1u) == 127 && birthGroupLedger.HeldInPendingCount == 1, "stages");
            Check(birthGroupLedger.DecideGroup(1u, 0.01f) == BirthGroupLedger.GroupDecision.ContinuePrepare, "early close");
            quota = 1;
            Frame(0.016f, 128);
            for (uint id = 2; id <= 129; id++) Check(visible.Contains(id), "lost live member " + id);
            Clean(128, 0);
        }
        private void Template()
        {
            birthGroupLedger.NoteSeal(1u, 2, 0f);
            Add(1u, 1u);
            missing = 1u;
            Frame(0f, 0);
            Check(pendingProjectiles[1u].birthGroupKey == 0u && !birthGroupLedger.IsPending(1u, 1u), "release");
            missing = 0u;
            Frame(0.01f, 0);
            Check(attempts == 1 && hidden.Count == 0, "recovery re-prepared");
            birthGroupLedger.NotePrepared(1u, 1u, 0.01f);
            birthGroupLedger.NoteReleased(1u, 1u, 0.01f);
            Check(birthGroupLedger.GroupPreparedCount(1u) == 0, "released member revived");
            Add(1u, 2u);
            Frame(0.02f, 1);
            Check(visible.Contains(2u) && attempts == 2, "recovery control");
            Check(birthGroupLedger.TemplateDeferred == 1 && birthGroupLedger.ReleasedAfterDeadline == 0, "B29 template");
            Clean(1, 1);
        }
        private void Deadline()
        {
            birthGroupLedger.NoteSeal(1u, 3, 0f);
            Add(1u, 1u);
            Add(1u, 2u);
            quota = 1;
            Frame(0f, 0);
            Frame(0.3f, 1);
            Check(birthGroupLedger.MissingMembers == 1 && birthGroupLedger.TemplateDeferred == 0
                && birthGroupLedger.ReleasedAfterDeadline == 1, "B29 deadline");
            Clean(1, 1);
        }
        private void FinishFallback()
        {
            Group(1u, 1u, 1);
            birthGroupLedger.NoteReleased(1u, 1u, 0f);
            Frame(0f, 0);
            Clean(0, 1);
        }
        private void ForeignKey()
        {
            birthGroupLedger.NoteSeal(1u, 2, 0f);
            Add(1u, 1u);
            pendingProjectiles[1u].birthGroupKey = 2u;
            Frame(0f, 0);
            Frame(0.3f, 0);
            Check(attempts == 0 && pendingProjectiles[1u].birthGroupKey == 2u, "foreign key modified");
            Check(hidden.Count == 0 && birthGroupLedger.HeldInPendingCount == 0, "foreign key ledger");
        }
        private static void Duplicates()
        {
            BirthGroupLedger ledger = new BirthGroupLedger();
            ledger.NoteSeal(1u, 3, 0f);
            for (uint id = 1u; id <= 3u; id++) ledger.NoteMember(1u, id, 0f);
            ledger.NotePrepared(1u, 1u, 0f);
            ledger.NoteCommitted(1u, 1u, 0f);
            ledger.NoteCommitted(1u, 1u, 0.01f);
            ledger.NotePrepareFailed(1u, 1u, 0.01f);
            ledger.NoteReleased(1u, 2u, 0.01f);
            ledger.NoteReleased(1u, 2u, 0.01f);
            Check(ledger.CommittedMembers == 1 && ledger.SplitFrames == 0 && ledger.PrepareFailed == 0, "commit replay");
            Check(ledger.HeldInPendingCount == 1 && ledger.GroupPreparedOutstanding(1u) == 0, "duplicate held");
            Check(ledger.DecideGroup(1u, 0.02f) == BirthGroupLedger.GroupDecision.ContinuePrepare, "duplicate close");
        }
        private void Mixed(int evicted)
        {
            Time.unscaledTime = 0f;
            Group(1u, 1u, evicted);
            Check(PrepareBirthGroupMembers(1u, 0f) == evicted, "eviction setup");
            Group(2u, 301u, 60);
            Group(3u, 401u, 60);
            for (uint k = 4u; k <= BirthGroupPolicy.MaxGroups + 1u; k++) birthGroupLedger.NoteSeal(k, 1, 0f);
            Check(birthGroupLedger.OverflowEvictedGroups == 1, "no eviction");
            int whole = evicted == 60 ? 120 : 140;
            Frame(0.3f, whole);
            int rest = evicted + 120 - whole;
            Check(hidden.Count == rest, "deferred groups stay hidden intact");
            Frame(0.32f, rest);
            Check(birthGroupLedger.SplitMembers == 0 && birthGroupLedger.SplitFrames == 0, "no partial visibility across frames");
            Clean(evicted + 120, 0);
        }
        public static void Run()
        {
            new BirthAccounting2311().Interrupted(true);
            new BirthAccounting2311().Interrupted(false);
            new BirthAccounting2311().Template();
            new BirthAccounting2311().Deadline();
            new BirthAccounting2311().FinishFallback();
            new BirthAccounting2311().ForeignKey();
            Duplicates();
            new BirthAccounting2311().Mixed(60);
            new BirthAccounting2311().Mixed(140);
            foreach (int size in new int[] {128,129,512})
            {
                BirthAccounting2311 control = new BirthAccounting2311();
                control.Group(1u, 1u, size);
                control.Group(2u, 1001u, 1);
                control.Frame(0f, size);
                control.Frame(0.016f, 1);
                control.Clean(size+1, 0);
                Check(control.birthGroupLedger.SplitFrames == 0 && control.birthGroupLedger.SplitMembers == 0, "ready group remains atomic");
            }
            Check(!BirthGroupPolicy.CanCommitWholeGroup(0,513) && !BirthGroupPolicy.CanCommitWholeGroup(1,129)
                && BirthGroupPolicy.CanCommitWholeGroup(1,127) && !BirthGroupPolicy.CanCommitWholeGroup(1,128), "empty vs nonempty frame limit");
            Console.WriteLine("G6 checks={0}",checks);
        }
    }
}
'@
$fixture = $fixture.Replace('__TICK__', $tick).Replace('__MISS__', $missStatement)
$code = $policy + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169' -ErrorAction Stop
[EtgMultiplayer.BirthAccounting2311]::Run()
Write-Output 'PASS #2311 G6: terminal accounting, template recovery, deadline release, shared commit budget'
