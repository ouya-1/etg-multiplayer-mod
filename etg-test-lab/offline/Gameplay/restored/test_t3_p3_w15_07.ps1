#requires -Version 7.0
# Compare real capture entries and the end-of-frame iterator, without loading Unity.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$base = 'bab2465414daf27c99142ac1583d73d9fa8e1a92'
$dir = 'src/Gameplay/ItemsAndOther/Enemies/'
$loopPath = $dir + 'EtgMultiplayerMineFlayerTrailCapture.cs'
$adapterPath = $dir + 'EtgMultiplayerHelicopterSnow.cs'
function Source([string]$p) { [IO.File]::ReadAllText((Join-Path $root $p)) }
function Frozen([string]$p) {
    $lines = git --no-optional-locks -C $root show ($base + ':' + $p)
    if ($LASTEXITCODE) { throw "Missing frozen input $base $p" }
    $lines -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $opts)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function Member($parent, [string]$name) {
    $hits = @($parent.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($hits.Count -ne 1) { throw "Expected one $name on $($parent.Identifier): $($hits.Count)" }
    $hits[0]
}
function Syntax($node) { $node.DescendantTokens().Text -join '|' }

$old = Member ((Parse (Frozen $loopPath)).Members[0]) 'EtgMultiplayerPlugin'
$oldFile = Parse (Frozen $adapterPath)
$newFile = Parse (Source $adapterPath)
$oldOwner = Member $oldFile.Members[0] 'EtgMultiplayerPlugin'
$newOwner = Member $newFile.Members[0] 'EtgMultiplayerPlugin'
if (($oldFile.Usings.ToFullString() -creplace '\r','') -cne ($newFile.Usings.ToFullString() -creplace '\r','')) {
    throw 'Helicopter Harmony lexical using context changed'
}
for ($i = 0; $i -lt $oldOwner.Members.Count; $i++) {
    if ((Syntax $oldOwner.Members[$i]) -cne (Syntax $newOwner.Members[$i])) { throw "Changed helicopter member $i" }
}
$added = @($newOwner.Members | Select-Object -Skip $oldOwner.Members.Count)
$direct = @($added | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
if (($direct.Declaration.Variables.Identifier.ValueText -join ' ') -cne 'mineFlayerTrailCaptureTailState mineFlayerTrailCaptures') {
    throw 'Capture map copied or direct plugin storage changed'
}
foreach ($n in 'MineFlayerTrailCaptureTailState','MineFlayerTrailOwner','mineFlayerTrailCaptures','mineFlayerTrailCaptureTailState',
    'CanCaptureMineFlayerTrails','MineFlayerTrailCaptureFailed') {
    if ((Syntax (Member $old $n)) -cne (Syntax (Member $newOwner $n))) { throw "Census / owner binding drift: $n" }
}
$current = Source $loopPath
$unit = Parse $current
$ns = $unit.Members[0]
$core = Member $ns 'MineFlayerTrailCaptureLoop'
if ($unit.Members.Count -ne 1 -or $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $core.Modifiers.ToString() -cne 'internal static' -or $current -cmatch '\bpartial\s+class\b') {
    throw 'Capture.cs must contain only the standalone loop'
}
$projPlugin = Member ((Parse (Source 'src/Gameplay/Combat/EtgMultiplayerProjectiles.cs')).Members[0]) 'EtgMultiplayerPlugin'
$net = @($projPlugin.Members | Where-Object {
    $_.Identifier.ValueText -ceq 'NetworkProjectile' -and $_.Members.Declaration.Variables.Identifier.ValueText -ccontains 'projectile' })
if ($net.Count -ne 1) { throw 'NetworkProjectile declaration missing' }
$netFields = @('id','owner','projectile','kind','module','variant','template' | ForEach-Object { (Member $net[0] $_).ToString() })
$interval = (Member $projPlugin 'ProjectileSnapshotInterval').ToString()
$psType = Member ((Parse (Source 'src/Gameplay/Combat/EtgMultiplayerProjectilesState.cs')).Members[0]) 'EtgMultiplayerProjectilesState'
$maps = @('hostProjectiles','hostProjectileIds' | ForEach-Object { (Member $psType $_).ToString() })

$engine = @'
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public sealed class WaitForEndOfFrame { }
    public sealed class Coroutine { public IEnumerator iterator; }
}
namespace EtgMultiplayer
{
    internal sealed class GameObject { public bool activeInHierarchy = true; }
    internal sealed class Body { public bool enabled = true; }
    internal sealed class Projectile
    {
        public GameObject gameObject = new GameObject();
        public Body specRigidbody = new Body();
        public int binds, samples; public bool failBind, failSample;
    }
    internal sealed class Health { public bool IsDead; }
    internal sealed class AIBulletBank
    {
        public sealed class Entry { public string Name = "bounce"; }
        public List<Entry> Bullets = new List<Entry> { new Entry() };
    }
    internal sealed class AIActor
    {
        public string EnemyGuid = MineFlayerTrailResources.Guid;
        public object CompanionOwner; public bool IsGone;
        public Health healthHaver = new Health(); public AIBulletBank bulletBank = new AIBulletBank();
        public bool failResource; public int builds;
    }
    internal sealed class MineFlayerTrailResources
    {
        public const string Guid = "fixture-mine-flayer";
        public MineFlayerTrailResources(AIActor actor)
        { actor.builds++; if (actor.failResource) throw new InvalidOperationException("fixture resource"); }
    }
    internal sealed class MineFlayerTrailSampler
    {
        public sealed class Snapshot { public int Count; }
        private readonly Projectile projectile;
        public readonly Snapshot Current = new Snapshot();
        public MineFlayerTrailSampler(MineFlayerTrailResources resources, Projectile projectile)
        {
            if (resources == null) throw new ArgumentNullException("resources");
            this.projectile = projectile; projectile.binds++;
            if (projectile.failBind) throw new InvalidOperationException("fixture bind");
        }
        public void Sample()
        {
            projectile.samples++;
            if (projectile.failSample) throw new InvalidOperationException("fixture sample");
            Current.Count++;
        }
    }
    internal sealed class EqualToken
    {
        public override bool Equals(object obj) { return obj is EqualToken; }
        public override int GetHashCode() { return 1; }
    }
}
'@

$exercise = @'
        private sealed class EnemyState { public int floor; public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly EtgMultiplayerProjectilesState projectilesState = new EtgMultiplayerProjectilesState();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private int hostFloorCounter = 7;
        private bool IsClient, hosting = true, sessionStarted = true, canCreate = true, HasLiveBosses = true;
        private bool CanCreateEnemyDummies() { return canCreate; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }

        private readonly System.Text.StringBuilder trace = new System.Text.StringBuilder();
        private int checks, starts, stops, live, terminals, logs;
        private bool throwLog;
        private object stoppedGeneration;
        private string lastError;
        private void Check(bool ok, string label)
        { if (!ok) throw new Exception("capture fixture: " + label); ++checks; }
        private void LogBoth(string msg)
        {
            Check(msg.StartsWith("Mine Flayer trail observation failed: "), "error label");
            lastError = msg; logs++;
            if (throwLog) throw new Exception("logger offline");
        }
        private Coroutine StartCoroutine(IEnumerator routine)
        {
            Check(routine.MoveNext() && routine.Current is WaitForEndOfFrame, "starts suspended at EOF");
            starts++; return new Coroutine { iterator = routine };
        }
        private void StopCoroutine(Coroutine routine)
        {
            // Model a late resume/dispose instead of running finally synchronously.
            Check(routine != null && mineFlayerTrailCaptureTailState.mineFlayerTrailRoutine == null,
                "clear detaches the native routine before stop");
            stoppedGeneration = mineFlayerTrailCaptureTailState.mineFlayerTrailGeneration; stops++;
        }
        private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture c)
        {
            Check(object.ReferenceEquals(mineFlayerTrailCaptures[c.id], c), "publisher receives original map record");
            Check(c.sequence != 0 && c.sampledAt.Equals(Time.unscaledTime), "publication stamp/sequence");
            if (c.ended)
            {
                Check(c.frame == null && c.sampler == null && c.state == null && c.projectile == null && c.actor == null,
                    "terminal drops borrowed native references before publish");
                terminals++;
            }
            else
            {
                Check(c.actor != null && c.state != null && c.projectile == c.state.projectile &&
                    object.ReferenceEquals(c.frame, c.sampler.Current), "sampled native references");
                live++;
            }
            trace.Append(c.id).Append(':').Append(c.owner).Append(':').Append(c.template).Append(':')
                .Append(c.floor).Append(':').Append(c.sequence).Append(':').Append(c.ended ? -1 : c.frame.Count)
                .Append('@').Append(c.sampledAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
        }
        private NetworkProjectile Add(uint id, int owner)
        {
            if (!enemyStates.ContainsKey(owner))
                enemyStates.Add(owner, new EnemyState { floor = hostFloorCounter, actor = new AIActor() });
            var s = new NetworkProjectile { id = id, owner = owner, projectile = new Projectile() };
            projectilesState.hostProjectiles.Add(id, s);
            projectilesState.hostProjectileIds.Add(s.projectile, id);
            return s;
        }
        private Coroutine Routine { get { return mineFlayerTrailCaptureTailState.mineFlayerTrailRoutine; } }
        private bool Frame(float now)
        {
            Time.unscaledTime = now;
            var iter = Routine.iterator;
            object before = iter.Current;
            bool running = iter.MoveNext();
            if (running) Check(object.ReferenceEquals(iter.Current, before), "one EOF yield object per observer");
            return running;
        }
        private void Cadence()
        {
            var s = Add(3, 4);
            HasLiveBosses = false; TickMineFlayerTrailCaptures(); HasLiveBosses = true;
            IsClient = true; TickMineFlayerTrailCaptures(); IsClient = false;
            hosting = false; TickMineFlayerTrailCaptures(); hosting = true;
            sessionStarted = false; TickMineFlayerTrailCaptures(); sessionStarted = true;
            canCreate = false; TickMineFlayerTrailCaptures(); canCreate = true;
            Check(starts == 0 && Routine == null, "entry gate");
            TickMineFlayerTrailCaptures(); TickMineFlayerTrailCaptures();
            Check(starts == 1 && mineFlayerTrailCaptures.Count == 0 && live == 0, "single lazy observer");
            Check(Frame(float.NaN) && Frame(float.NegativeInfinity) && Frame(float.PositiveInfinity) && Frame(-1) &&
                live == 0 && mineFlayerTrailCaptureTailState.mineFlayerTrailOwners.Count == 0, "reject invalid/early time");
            Check(Frame(0) && live == 1 && mineFlayerTrailCaptures[3].sequence == 1, "initial sample");
            var c = mineFlayerTrailCaptures[3]; var sampler = c.sampler;
            Check(Frame(ProjectileSnapshotInterval - .001f) && live == 1, "interval below boundary");
            Check(Frame(ProjectileSnapshotInterval) && live == 2 && c.sequence == 2 && c.sampler == sampler &&
                s.projectile.binds == 1, "sample at inclusive boundary, retain sampler");
            c.sequence = uint.MaxValue;
            HasLiveBosses = false; enemyStates.Remove(4);
            Check(Frame(.2f) && c.sequence == 1 && !c.ended, "missing owner does not invalidate an existing capture; wrap");
            projectilesState.hostProjectiles.Remove(3);
            Check(!Frame(.3f) && Routine == null && mineFlayerTrailCaptures.Count == 0 &&
                terminals == 1 && c.ended && c.sequence == 2, "last projectile removal then idle exit");
            RemoveMineFlayerTrailCapture(3); Check(terminals == 1, "unknown removal is silent");
        }
        private void Generation(bool dispose)
        {
            Add(20, 8); var tail = mineFlayerTrailCaptureTailState;
            var first = new EqualToken(); tail.mineFlayerTrailGeneration = first;
            TickMineFlayerTrailCaptures(); var suspended = Routine.iterator;
            Check(Frame(0), "stale probe admitted"); var old = mineFlayerTrailCaptures[20];
            tail.mineFlayerTrailRemoved.Add(99); tail.mineFlayerTrailErrors = 12;
            ClearMineFlayerTrailCaptures();
            Check(stops == 1 && !object.ReferenceEquals(stoppedGeneration, first) &&
                object.ReferenceEquals(stoppedGeneration, tail.mineFlayerTrailGeneration) && Routine == null,
                "revoke identity before native stop");
            Check(live == 1 && terminals == 0 && old.ended && old.sequence == 2 && old.frame == null &&
                old.state == null && old.actor == null && old.projectile == null && old.sampler == null &&
                mineFlayerTrailCaptures.Count == 0 && tail.mineFlayerTrailOwners.Count == 0 &&
                tail.mineFlayerTrailRemoved.Count == 0 && tail.mineFlayerTrailErrors == 0, "clear is silent and complete");
            tail.mineFlayerTrailGeneration = new EqualToken();
            Check(first.Equals(tail.mineFlayerTrailGeneration) && !object.ReferenceEquals(first, tail.mineFlayerTrailGeneration),
                "adversarial generation equality");
            TickMineFlayerTrailCaptures(); var replacement = Routine;
            Time.unscaledTime = 1;
            if (dispose) ((IDisposable)suspended).Dispose();
            else Check(!suspended.MoveNext(), "stale observer exits after its EOF yield");
            Check(object.ReferenceEquals(replacement, Routine) && mineFlayerTrailCaptures.Count == 0 &&
                live == 1 && terminals == 0, "stale EOF/finally does not sample or clear the replacement");
            Check(Frame(1) && mineFlayerTrailCaptures[20] != old && mineFlayerTrailCaptures[20].sequence == 1,
                "replacement observer samples independently");
            ClearMineFlayerTrailCaptures(); object token = tail.mineFlayerTrailGeneration;
            ClearMineFlayerTrailCaptures();
            Check(!object.ReferenceEquals(token, tail.mineFlayerTrailGeneration) && stops == 2 && terminals == 0,
                "repeated clear rotates identity without stop or terminal");
        }
        private void Invalidate(int k)
        {
            var s = Add(21, 9); var es = enemyStates[9]; var p = s.projectile;
            TickMineFlayerTrailCaptures(); Frame(0); var c = mineFlayerTrailCaptures[21];
            c.sequence = uint.MaxValue;
            switch (k)
            {
                case 0: projectilesState.hostProjectiles[21] = new NetworkProjectile { id=21, owner=9, projectile=p }; break;
                case 1: s.projectile = new Projectile(); projectilesState.hostProjectileIds[s.projectile] = 21; break;
                case 2: s.owner++; break;
                case 3: s.template++; break;
                case 4: es.actor = new AIActor(); break;
                case 5: enemyStates[9] = null; break;
                case 6: es.floor++; break;
                case 7: hostFloorCounter++; break;
                case 8: projectilesState.hostProjectileIds[p] = 22; break;
                case 9: p.gameObject.activeInHierarchy = false; break;
                case 10: p.specRigidbody = null; break;
                case 11: p.specRigidbody.enabled = false; break;
                case 12: s.id++; break;
                case 13: s.kind++; break;
                case 14: s.module++; break;
                case 15: s.variant++; break;
                case 16: s.projectile = null; break;
                case 17: projectilesState.hostProjectiles[21] = null; break;
            }
            Check(Frame(.1f) && c.ended && c.sequence == 1 && live == 1 && terminals == 1 &&
                mineFlayerTrailCaptures[21] == c, "invalidate and retain id " + k);
            Check(Frame(.2f) && terminals == 1 && live == 1 && c.sequence == 1, "invalid id cannot resurrect " + k);
            RemoveMineFlayerTrailCapture(21); RemoveMineFlayerTrailCapture(21);
            Check(terminals == 1 && mineFlayerTrailCaptures.Count == 0, "remove ended id " + k);
        }
        private void Exclude(int k)
        {
            uint id = k == 0 ? 0u : 6u;
            NetworkProjectile s = Add(id, 5); var owner = enemyStates[5]; var a = owner.actor; var p = s.projectile;
            switch (k)
            {
                case 0: break;
                case 1: projectilesState.hostProjectiles[id] = null; break;
                case 2: s.id++; break;
                case 3: s.kind++; break;
                case 4: s.module++; break;
                case 5: s.variant++; break;
                case 6: s.projectile = null; break;
                case 7: p.gameObject.activeInHierarchy = false; break;
                case 8: p.specRigidbody = null; break;
                case 9: p.specRigidbody.enabled = false; break;
                case 10: projectilesState.hostProjectileIds.Remove(p); break;
                case 11: projectilesState.hostProjectileIds[p] = id + 1; break;
                case 12: s.owner = -1; break;
                case 13: s.owner = ushort.MaxValue + 1; break;
                case 14: enemyStates.Remove(5); break;
                case 15: enemyStates[5] = null; break;
                case 16: owner.floor++; break;
                case 17: tombstones.Add(5); break;
                case 18: owner.actor = null; break;
                case 19: a.EnemyGuid += "x"; break;
                case 20: a.CompanionOwner = new object(); break;
                case 21: a.IsGone = true; break;
                case 22: a.healthHaver.IsDead = true; break;
                case 23: a.bulletBank = null; break;
                case 24: a.bulletBank.Bullets = null; break;
                case 25: s.template = 1; break;
                case 26: a.bulletBank.Bullets[0] = null; break;
                case 27: a.bulletBank.Bullets[0].Name = "Bounce"; break;
            }
            TickMineFlayerTrailCaptures();
            Check(Frame(0) && mineFlayerTrailCaptures.Count == 0 && mineFlayerTrailCaptureTailState.mineFlayerTrailOwners.Count == 0 &&
                live == 0 && terminals == 0 && logs == 0, "reject non-candidate " + k);
        }
        private void HostLoss()
        {
            var s = Add(1, ushort.MaxValue); Add(2, 0);
            enemyStates[0].actor.healthHaver = null;
            s.template = 1; enemyStates[s.owner].actor.bulletBank.Bullets.Add(new AIBulletBank.Entry());
            TickMineFlayerTrailCaptures(); Frame(0);
            Check(live == 2 && mineFlayerTrailCaptures[1].template == 1, "inclusive owner/template admission");
            RemoveMineFlayerTrailCapture(1); projectilesState.hostProjectiles.Remove(1);
            Check(terminals == 1 && mineFlayerTrailCaptures.Count == 1, "remove active id publishes once");
            canCreate = false;
            Check(!Frame(float.NaN) && Routine == null && terminals == 2 && mineFlayerTrailCaptures[2].ended &&
                mineFlayerTrailCaptures.Count == 1, "host gate precedes clock gate and ends remaining captures");
            ClearMineFlayerTrailCaptures();
            Check(terminals == 2 && stops == 0, "no repeat publish or native stop after observer exits");
        }
        private void Limits(bool owners)
        {
            int limit = owners ? 32 : 256;
            for (uint id = 1; id <= limit + 1; id++) Add(id, owners ? (int)id : 1);
            TickMineFlayerTrailCaptures(); Frame(0); var tail = mineFlayerTrailCaptureTailState;
            Check(live == limit && tail.mineFlayerTrailOwners.Count == (owners ? 32 : 1) &&
                mineFlayerTrailCaptures.Count == (owners ? 33 : 256) && terminals == (owners ? 1 : 0) &&
                logs == 1 && lastError.Contains(owners ? "trail owner capacity" : "trail capture capacity"), "capacity " + limit);
            uint accepted = 0, refused = 0;
            foreach (var item in projectilesState.hostProjectiles) {
                MineFlayerTrailCapture c;
                if (!mineFlayerTrailCaptures.TryGetValue(item.Key, out c) || c.ended) refused = item.Key;
                else accepted = item.Key;
            }
            Check(accepted != 0 && refused != 0, "both sides of cap reached");
            var prior = mineFlayerTrailCaptures[accepted];
            if (owners)
            {
                var a = new AIActor(); enemyStates[prior.owner].actor = a; Add(100, prior.owner);
                Frame(.1f);
                Check(prior.ended && mineFlayerTrailCaptures[100].actor == a && a.builds == 1 &&
                    tail.mineFlayerTrailOwners.Count == 32 && tail.mineFlayerTrailOwners[prior.owner].actor == a &&
                    tail.mineFlayerTrailErrors == 1 && terminals == 2, "existing owner slot replaceable at cap");
            }
            else
            {
                prior.projectile.specRigidbody.enabled = false; Frame(.1f);
                Check(prior.ended && mineFlayerTrailCaptures.Count == 256 && !mineFlayerTrailCaptures.ContainsKey(refused) &&
                    tail.mineFlayerTrailErrors == 2, "ended captures still count towards cap until removed");
                RemoveMineFlayerTrailCapture(accepted); projectilesState.hostProjectiles.Remove(accepted); Frame(.2f);
                Check(mineFlayerTrailCaptures.Count == 256 && mineFlayerTrailCaptures.ContainsKey(refused) &&
                    enemyStates[1].actor.builds == 1 && terminals == 1, "reuse a freed capture slot and cached owner");
            }
        }
        private void Errors()
        {
            Add(1, 3); Add(2, 3); enemyStates[3].actor.failResource = true;
            Add(3, 4).projectile.failBind = true; Add(4, 4).projectile.failSample = true;
            TickMineFlayerTrailCaptures(); Frame(0);
            Check(terminals == 4 && live == 0 && logs == 4 && enemyStates[3].actor.builds == 1 &&
                mineFlayerTrailCaptureTailState.mineFlayerTrailOwners[3].resources == null,
                "resource failure caches owner before build; bind and sample exceptions end once");
            throwLog = true;
            for (uint id = 10; id < 20; ++id) Add(id, 4).projectile.failSample = true;
            Frame(.1f); Frame(.2f);
            Check(terminals == 14 && live == 0 && logs == 8 && mineFlayerTrailCaptureTailState.mineFlayerTrailErrors == 14 &&
                enemyStates[4].actor.builds == 1, "eight logs only; log exception contained; ended never retry");
        }
        private void Layout()
        {
            var other = new PLUGIN();
            Check(typeof(MineFlayerTrailCapture).IsNestedPrivate && typeof(MineFlayerTrailCaptureTailState).IsNestedPrivate &&
                typeof(MineFlayerTrailCaptureTailState).FullName == GetType().FullName + "+MineFlayerTrailCaptureTailState",
                "diagnostic nested type identity");
            Check(!object.ReferenceEquals(mineFlayerTrailCaptures, other.mineFlayerTrailCaptures) &&
                !object.ReferenceEquals(mineFlayerTrailCaptureTailState.mineFlayerTrailOwners, other.mineFlayerTrailCaptureTailState.mineFlayerTrailOwners) &&
                !object.ReferenceEquals(mineFlayerTrailCaptureTailState.mineFlayerTrailRemoved, other.mineFlayerTrailCaptureTailState.mineFlayerTrailRemoved) &&
                !object.ReferenceEquals(mineFlayerTrailCaptureTailState.mineFlayerTrailGeneration, other.mineFlayerTrailCaptureTailState.mineFlayerTrailGeneration),
                "no shared state or capture map");
        }
        public int Checks, Cases;
        public string Run()
        {
            for (int i = 0; i < 54; i++)
            {
                Time.unscaledTime = 0;
                var p = new PLUGIN();
                if (i == 0) p.Layout();
                else if (i == 1) p.Cadence();
                else if (i == 2 || i == 3) p.Generation(i == 3);
                else if (i == 4) p.HostLoss();
                else if (i == 5 || i == 6) p.Limits(i == 5);
                else if (i == 7) p.Errors();
                else if (i < 26) p.Invalidate(i - 8);
                else p.Exclude(i - 26);
                trace.Append('|').Append(p.trace.ToString()).Append('/').Append(p.live).Append('/').Append(p.terminals)
                    .Append('/').Append(p.logs).Append('/').Append(p.stops).Append('/').Append(p.starts);
                Checks += p.checks; Cases++;
            }
            return trace.ToString();
        }
'@
$before = $old.ToString().Replace('partial class EtgMultiplayerPlugin','partial class BeforePlugin')
$source = @"
$current
$engine
namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerProjectilesState { $($maps -join [Environment]::NewLine) }
    $before
    public partial class BeforePlugin
    {
        $interval
        $($exercise.Replace('PLUGIN', 'BeforePlugin'))
    }
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class NetworkProjectile { $($netFields -join [Environment]::NewLine) }
        $(($added | ForEach-Object ToString) -join [Environment]::NewLine)
        $interval
        $($exercise.Replace('PLUGIN', 'EtgMultiplayerPlugin'))
    }
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$a = [EtgMultiplayer.BeforePlugin]::new()
$b = [EtgMultiplayer.EtgMultiplayerPlugin]::new()
$oldTrace = $a.Run()
$newTrace = $b.Run()
if ($a.Cases -ne 54 -or $b.Cases -ne 54 -or $a.Checks -ne $b.Checks -or $oldTrace -cne $newTrace) {
    throw 'Baseline/candidate mismatch in emitted capture frames, terminals, clocks or operation counts'
}
"W15-07 PASS: $($b.Cases) scenarios and $($b.Checks) checks per implementation, identical traces. C#5 in memory; Unity/native sampling simulated."
