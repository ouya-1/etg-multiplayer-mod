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
$projectiles = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Projectiles
$first = $projectiles.IndexOf('        private void TickBirthGroups()', [StringComparison]::Ordinal)
$last = $projectiles.IndexOf('        private bool CommitPreparedGroupMember(', [StringComparison]::Ordinal)
if ($first -lt 0 -or $last -le $first) { throw 'Birth group tick methods not found' }
$tick = $projectiles.Substring($first, $last - $first)
$miss = [regex]::Match($projectiles, 'else missingEnemyIds\.Add\(state\.owner\);\s*(if \(staged\) ReleaseBirthGroupMember\(state, true\);)\s*return false;')
if (!$miss.Success) { throw 'Missing template does not release the staged member' }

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
        private bool birthGroupLastCreateDeferred;
        private int quota = 1000;
        private uint missing = 0;
        private int attempts;
        private static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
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
            if (quota == 0) { birthGroupLastCreateDeferred = true; return false; }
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
            Check(delta <= 128 && delta == expected, "frame commits: " + delta + ", expected " + expected);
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
            Frame(0.3f, 128);
            int rest = evicted + 120 - 128;
            Check(hidden.Count == rest, "lost overflow");
            Frame(0.32f, Math.Min(rest, 128));
            if (rest > 128) Frame(0.34f, rest - 128);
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
            BirthAccounting2311 control = new BirthAccounting2311();
            control.Group(1u, 1u, 129);
            control.Frame(0f, 128);
            control.Frame(0.016f, 1);
            control.Clean(129, 0);
            Check(control.birthGroupLedger.SplitFrames == 1 && control.birthGroupLedger.SplitMembers == 1, "split");
        }
    }
}
'@
$fixture = $fixture.Replace('__TICK__', $tick).Replace('__MISS__', $miss.Groups[1].Value)
$code = $policy + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414' -ErrorAction Stop
[EtgMultiplayer.BirthAccounting2311]::Run()
Write-Output 'PASS #2311 G6: terminal accounting, template recovery, deadline release, shared commit budget'
