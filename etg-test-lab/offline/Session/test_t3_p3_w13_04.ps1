#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$env:GIT_OPTIONAL_LOCKS = '0'
$repo = (Join-Path $PSScriptRoot '../../..')
$baseline = 'e6b48d758413'
$runPath = 'src/Session/EtgMultiplayerDifficultyRun.cs'
$hostPath = 'src/Session/EtgMultiplayerHostCheckpointState.cs'
foreach ($assembly in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
}
$language = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $repo $path)) }
function Original([string]$path) {
    $lines = @(git -C $repo -c core.fsmonitor=false --no-pager show ($baseline + ':' + $path))
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline $baseline : $path" }
    $lines -join [char]10
}
function Parse([string]$text) {
    $tree = [CSharpSyntaxTree]::ParseText($text,$language)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot().Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' }
}
function One($nodes,[string]$name) {
    $found = @($nodes | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one $name; got $($found.Count)" }
    $found[0]
}
function Unit([string]$text) { $text.Substring($text.IndexOf('namespace EtgMultiplayer')) }

$before = Original $runPath
$after = Source $runPath
$oldNs = Parse $before
$newNs = Parse $after
$wire = One $newNs.Members 'DifficultyContinuationWire'
$service = One $newNs.Members 'RunFloorDifficultySelection'
if ($newNs.Name.ToString() -cne 'EtgMultiplayer' -or $service.Modifiers.ToString() -cne 'internal static' -or
    @($newNs.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Count) { throw 'Incorrect domain boundary' }
if ($wire.ToString() -cne (One $oldNs.Members 'DifficultyContinuationWire').ToString()) { throw 'Public DIF1 codec changed' }
$checkpoint = One (Parse (Source 'src/Session/EtgMultiplayerDifficultyScaling.cs')).Members 'EtgMultiplayerPlugin'
$checkpointCore = One (Parse (Source $hostPath)).Members 'HostCheckpointCodecAndState'
$coreParts = foreach ($name in 'RunFloorDifficulty','LockRun','ClearPendingFloor','RestoreContinuation','ResetRun','TrySelectFloor','FreezeFloor','ApplyAuthoritativeFloor') {
    (One $checkpointCore.Members $name).ToString()
}
$coreState = @($checkpointCore.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'runFloorDifficulty' })
if ($coreState.Count -ne 1 -or $coreState[0].Modifiers.ToString() -cne 'private readonly') { throw 'Unexpected run difficulty state owner' }
$coreParts += $coreState[0].ToString()
$ports = 'checkpointCodecAndState','runFloorDifficulty','lockedRunDifficultyRules','activeFloorDifficultyRules','hasLockedFloorDifficulty',
    'hasPendingFloorDifficulty','pendingFloorDiffEpoch','pendingFloorDiffGen','GetLockedRunDifficultyRules',
    'GetActiveFloorDifficultyRules','GetActiveFloorPlayerCount','CountAuthoritativeFloorParticipants',
    'LockRunDifficultyOnSessionStart','LockOrGetFloorDifficulty','ClearPendingFloorDifficulty',
    'ApplyAuthoritativeFloorDifficulty','ApplyContinuationRunDifficulty','ResetRunDifficultyState'
$adapter = @(foreach ($name in $ports) {
    $hits = @(foreach ($m in $checkpoint.Members) {
        if ($m -is [FieldDeclarationSyntax]) {
            if ($name -cin @($m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })) { $m }
        } elseif ($m.Identifier.ValueText -ceq $name) { $m }
    })
    $want = if ($name -ceq 'LockRunDifficultyOnSessionStart') { 2 } else { 1 }
    if ($hits.Count -ne $want) { throw "Missing adapter: $name" }
    if ($name -ceq 'checkpointCodecAndState') {
        if ($hits[0] -isnot [FieldDeclarationSyntax] -or $hits[0].Modifiers.ToString() -cne 'private readonly') { throw "Missing per-plugin checkpoint owner" }
    } elseif (@($hits | Where-Object { $_ -is [FieldDeclarationSyntax] }).Count) {
        throw "Unexpected direct state: $name"
    }
    $hits | ForEach-Object ToString
}) -join [char]10

# Compile the real start/abort/legacy selections, not file loads or game startup.
$bridge = One (Parse (Source 'src/Session/EtgMultiplayerModSessionFloorBridge.cs')).Members 'EtgMultiplayerPlugin'
$start = @((One $bridge.Members 'StartSession').Body.Statements | ForEach-Object ToString)
$lo = [Array]::IndexOf($start,'RunDifficultyRules startingRules = lockedRunDifficultyRules;')
$hi = [Array]::IndexOf($start,'LockOrGetFloorDifficulty(sessionEpoch, 1u);')
if ($lo -lt 0 -or $hi -le $lo) { throw 'Missing session start production slice' }
$continuation = One (Parse (Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs')).Members 'EtgMultiplayerPlugin'
$abort = @((One $continuation.Members 'TickHostCheckpoints').DescendantNodes() | Where-Object {
    $_ -is [IfStatementSyntax] -and $_.Condition.ToString().Contains('pendingFloorDiffEpoch')
})
$decoder = One $checkpointCore.Members 'DecodeHostCheckpointBody'
$legacy = @($decoder.DescendantNodes() | Where-Object {
    $_ -is [IfStatementSyntax] -and $_.Condition.ToString() -ceq 'legacy'
})
$version = @($decoder.Body.Statements | Where-Object {
    $_ -is [LocalDeclarationStatementSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'legacy'
})
if ($abort.Count -ne 1 -or $legacy.Count -ne 1 -or $version.Count -ne 1) { throw 'Missing checkpoint production branch' }
$lobby = One (Parse (Source 'src/Session/EtgMultiplayerLobbyRules.cs')).Members 'FoyerLobbyRules'
$count = (One $lobby.Members 'Count').ToString()
$common = @(
    'using System; using System.Globalization; using System.IO; using System.Text;'
    (Unit (Source 'src/Session/EtgMultiplayerDifficultyRules.cs'))
    (Unit (Source 'src/Networking/EtgMultiplayerDifficultyWire.cs'))
    (Unit (Source 'etg-test-lab/offline/Networking/DifficultyRunTests.cs'))
    "namespace EtgMultiplayer { public static class FoyerLobbyRules { $count } }"
) -join [char]10

$fixture = @'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        internal sealed class Floor { public uint epoch; public int generation; }
        private sealed class Barrier { public Floor floor; }
        private sealed class Native { public bool rainbow,turbo; }
        private sealed class HostCheckpoint {
            public Native native = new Native();
            public RunDifficultyRules DifficultyRules;
            public bool DifficultyMigratedFromLegacy;
        }
        private sealed class Lobby {
            public int calls;
            public Action<RunDifficultyRules> observe;
            public void ResumeRun(RunDifficultyRules rules) { ++calls; if (observe!=null) observe(rules); }
        }
        readonly Lobby lobbyReadiness = new Lobby();
        Floor currentFloorDescriptor = new Floor();
        Barrier hostCheckpointBarrier;
        const uint sessionEpoch=7;
        bool gunslingerRelayStarting;
        RunDifficultyRules gunslingerRelayRules, lobbyDifficulty;
        byte seats=1; int reads;
        byte LobbySeatReservationMask() { ++reads; return seats; }
        void ResetFloorDescriptors() { ResetRunDifficultyState(); }
        void StartSlice(bool nativeRestart) { byte startingMembers=0; /*START*/ }
        void TickAfterBarrier(Barrier startingBarrier) { /*ABORT*/ }
        static HostCheckpoint ReadDifficulty(ushort version,int count,bool rainbow,bool turbo,byte[] bytes) {
            var checkpoint=new HostCheckpoint();
            checkpoint.native.rainbow=rainbow; checkpoint.native.turbo=turbo;
            using (var reader=new BinaryReader(new MemoryStream(bytes,false))) { /*VERSION*/ /*LEGACY*/ }
            return checkpoint;
        }
        bool WasLegacy { get { return /*WAS_LEGACY*/; } }
        RunDifficultyRules PendingSnapshot { get { return /*PENDING*/; } }
        void Apply(uint epoch,uint generation,RunDifficultyRules rules) {
            currentFloorDescriptor.epoch=epoch; currentFloorDescriptor.generation=unchecked((int)generation);
            ApplyAuthoritativeFloorDifficulty(rules);
        }
        static Barrier At(uint epoch,uint generation) {
            return new Barrier { floor=new Floor { epoch=epoch,generation=unchecked((int)generation) } };
        }
        static int checks;
        static void Check(bool ok,string label) { if (!ok) throw new InvalidOperationException(label); ++checks; }
        void Pair(RunDifficultyRules run,RunDifficultyRules floor,string label) {
            Check(GetLockedRunDifficultyRules().Equals(run) && GetActiveFloorDifficultyRules().Equals(floor),label);
        }
        static RunDifficultyRules WithCount(RunDifficultyRules rules,int count) {
            rules.ActiveFloorPlayerCount=(byte)count; return rules;
        }
        void FloorIs(uint epoch,uint gen,RunDifficultyRules expected,int probes,string label) {
            Check(LockOrGetFloorDifficulty(epoch,gen).Equals(expected) && reads==probes,label);
        }

        void FloorCases() {
            RunDifficultyRules zero=default(RunDifficultyRules), hard=RunDifficultyRules.CreateHard(), hell=RunDifficultyRules.CreateHell();
            Pair(zero,zero,"fresh rules");
            Check(!hasPendingFloorDifficulty && !hasLockedFloorDifficulty && GetActiveFloorPlayerCount()==1 && reads==0,"cold read");
            int[] sizes={int.MinValue,0,1,2,3,4,9,int.MaxValue}, clamped={1,1,1,2,3,4,4,4};
            for (int i=0;i<sizes.Length;++i) {
                LockRunDifficultyOnSessionStart(sizes[i],hard);
                Pair(WithCount(hard,clamped[i]),WithCount(hard,clamped[i]),"start clamps both");
                Check(!WasLegacy && !hasLockedFloorDifficulty && !hasPendingFloorDifficulty,"start flags");
            }
            RunDifficultyRules first=WithCount(hard,4);
            seats=1; FloorIs(0,0,first,0,"first destination frozen");
            FloorIs(uint.MaxValue,9,first,0,"replace first pending without a roster");
            FloorIs(uint.MaxValue,9,first,0,"first checkpoint retry");
            Check(hasPendingFloorDifficulty && pendingFloorDiffEpoch==uint.MaxValue && pendingFloorDiffGen==9,"first pending key");
            var authority=WithCount(hell,2); Apply(uint.MaxValue,9,authority);
            Pair(authority,authority,"first authority locks run and active");
            Check(hasLockedFloorDifficulty && !hasPendingFloorDifficulty && pendingFloorDiffEpoch==0 && pendingFloorDiffGen==0,"apply clears pending");
            FloorIs(uint.MaxValue,9,authority,0,"locked checkpoint read");
            seats=7; FloorIs(uint.MaxValue,10,WithCount(authority,3),1,"new generation samples current seats");
            seats=1; FloorIs(uint.MaxValue,10,WithCount(authority,3),1,"duplicate pending keeps prior count");
            FloorIs(uint.MaxValue,9,authority,1,"active lookup leaves pending untouched");
            Check(hasPendingFloorDifficulty && pendingFloorDiffGen==10,"pending survives active lookup");
            FloorIs(0,10,WithCount(authority,1),2,"same generation new epoch resamples");
            seats=15; FloorIs(0,11,WithCount(authority,4),3,"same epoch new generation resamples");
            TickAfterBarrier(At(uint.MaxValue,11)); TickAfterBarrier(At(0,10)); TickAfterBarrier(null);
            hostCheckpointBarrier=At(0,11); TickAfterBarrier(At(0,11)); hostCheckpointBarrier=null;
            Check(hasPendingFloorDifficulty && pendingFloorDiffEpoch==0 && pendingFloorDiffGen==11,"unrelated checkpoints retain pending");
            TickAfterBarrier(At(0,11));
            Check(!hasPendingFloorDifficulty && pendingFloorDiffEpoch==0 && pendingFloorDiffGen==0 && PendingSnapshot.Equals(zero),"aborted matching barrier clears pending only");
            Pair(authority,authority,"abort does not clear active rules");
            seats=3; FloorIs(0,11,WithCount(authority,2),4,"retry after abort samples again");
            var later=WithCount(hard,1); later.ChallengeMode=2; Apply(0,11,later);
            Pair(authority,later,"later floor does not replace run");
            var duplicate=WithCount(later,3); Apply(0,11,duplicate);
            Pair(authority,duplicate,"duplicate authority refreshes only floor");
            FloorIs(0,11,duplicate,4,"repeat applied checkpoint skips roster");
            RunDifficultyRules copy=GetActiveFloorDifficultyRules(); copy.ActiveFloorPlayerCount=1;
            Check(GetActiveFloorPlayerCount()==3 && copy.ActiveFloorPlayerCount==1,"snapshot returned by value");
            StartSlice(false);
            Pair(authority,authority,"ordinary start restores run without rereading lobby");
            FloorIs(sessionEpoch,1u,authority,4,"ordinary start staged without roster");
            lobbyDifficulty=hard; gunslingerRelayRules=hell; seats=5; StartSlice(true);
            Pair(WithCount(hard,2),WithCount(hard,2),"native restart reserves lobby seats");
            gunslingerRelayStarting=true; seats=15; StartSlice(true);
            Pair(WithCount(hell,4),WithCount(hell,4),"native relay restart uses relay rules");
            Check(reads==6,"only native restarts read the reservation mask");
        }

        void RestoreCases() {
            RunDifficultyRules zero=default(RunDifficultyRules);
            RunDifficultyRules saved=WithCount(RunDifficultyRules.CreateHell(),4);
            byte[] bytes;
            using(var stream=new MemoryStream()) {
                using(var writer=new BinaryWriter(stream)) { DifficultyContinuationWire.WriteDif1Block(writer,saved); }
                bytes=stream.ToArray();
            }
            Check(bytes.Length==36 && bytes[9]==4,"DIF1 frozen count offset");
            Check(ReadDifficulty(19,1,false,false,new byte[35])==null,"current format rejects truncation");
            for (ushort version=16;version<=19;++version) {
                bool old=version!=19;
                var cp=ReadDifficulty(version,3,true,true,old?new byte[0]:bytes);
                RunDifficultyRules expected=saved;
                if (old) { expected=WithCount(RunDifficultyRules.CreateNormal(),3); expected.SetFlag(RunDifficultyRules.FlagRainbow,true); expected.SetFlag(RunDifficultyRules.FlagTurbo,true); }
                Check(cp!=null && cp.DifficultyMigratedFromLegacy==old && cp.DifficultyRules.Equals(expected),"real legacy/current branch");
                int before=reads, resumes=lobbyReadiness.calls;
                lobbyReadiness.observe=delegate(RunDifficultyRules r) {
                    Check(r.Equals(expected) && WasLegacy==old && !hasPendingFloorDifficulty && !hasLockedFloorDifficulty &&
                        GetLockedRunDifficultyRules().Equals(r) && GetActiveFloorDifficultyRules().Equals(r),"resume callback sees restored state");
                };
                ApplyContinuationRunDifficulty(cp.DifficultyRules,cp.DifficultyMigratedFromLegacy);
                Check(lobbyReadiness.calls==resumes+1,"exactly one resume callback");
                seats=1; FloorIs(77,8,expected,before,"restored late destination inherits saved count");
                seats=15; FloorIs(77,8,expected,before,"duplicate after restore stays frozen");
                Apply(77,8,expected); seats=1; FloorIs(77,9,WithCount(expected,1),before+1,"next restored generation reads live seats");
            }
            lobbyReadiness.observe=null;
            var other=new EtgMultiplayerPlugin(); other.LockRunDifficultyOnSessionStart(2,saved);
            var independent=WithCount(saved,2); other.FloorIs(77,9,independent,0,"separate instance");
            ResetRunDifficultyState(); ResetRunDifficultyState();
            Pair(zero,zero,"reset restores both defaults");
            Check(!WasLegacy && !hasLockedFloorDifficulty && !hasPendingFloorDifficulty && pendingFloorDiffEpoch==0 &&
                pendingFloorDiffGen==0 && PendingSnapshot.Equals(zero) && GetActiveFloorPlayerCount()==1,"reset clears keys, snapshots and flags");
            FloorIs(77,9,zero,reads,"old key after reset is a fresh destination");
            other.Pair(independent,independent,"reset does not affect another instance");
        }

        // Compare observable state after every operation, including key collisions across epochs.
        string Trace() {
            var output=new StringBuilder(); uint seed=314159u;
            for (int i=0;i<256;++i) {
                seed=unchecked(seed*1664525u+1013904223u);
                uint e=(seed>>14)&3u, g=(seed>>17)&3u; seats=(byte)(1u|((seed>>22)&15u));
                RunDifficultyRules value=((seed&1u)==0u)?RunDifficultyRules.CreateHard():RunDifficultyRules.CreateHell();
                value.ActiveFloorPlayerCount=(byte)(1+((seed>>4)&3)); RunDifficultyRules got=default(RunDifficultyRules);
                switch ((seed>>25)%9) {
                    case 0: ResetRunDifficultyState(); break;
                    case 1: LockRunDifficultyOnSessionStart((int)((seed>>9)%7)-1,value); break;
                    case 2: ApplyContinuationRunDifficulty(value,(seed&32u)!=0u); break;
                    case 3: Apply(e,g,value); break;
                    case 4: TickAfterBarrier(At(e,g)); break;
                    default: got=LockOrGetFloorDifficulty(e,g); break;
                }
                output.Append(got.ToConfigString()).Append('/').Append(GetLockedRunDifficultyRules().ToConfigString())
                    .Append('/').Append(GetActiveFloorDifficultyRules().ToConfigString()).Append('/').Append(PendingSnapshot.ToConfigString())
                    .Append('/').Append(hasLockedFloorDifficulty).Append('/').Append(hasPendingFloorDifficulty)
                    .Append('/').Append(pendingFloorDiffEpoch).Append('/').Append(pendingFloorDiffGen).Append('/')
                    .Append(WasLegacy).Append('/').Append(reads).Append('/').Append(lobbyReadiness.calls).AppendLine();
            }
            return output.ToString();
        }
        public static string[] VerifyW13() {
            checks=0; new EtgMultiplayerPlugin().FloorCases(); new EtgMultiplayerPlugin().RestoreCases();
            return new string[] {checks.ToString(),new EtgMultiplayerPlugin().Trace()};
        }
        public static int Verify2367() { return DifficultyRunTests.Main(); }
    }
}
'@
$fixture = $fixture.Replace('/*START*/',($start[$lo..$hi] -join [char]10)).Replace('/*ABORT*/',$abort[0].ToString()).
    Replace('/*VERSION*/',$version[0].ToString()).Replace('/*LEGACY*/',$legacy[0].ToString())
function Exercise([string]$label,[string]$production,[bool]$original,[bool]$codec) {
    $legacyExpr = if ($original) { 'legacyContinuationDifficultyMigrated' } else { 'runFloorDifficulty.LegacyContinuationMigrated' }
    $pendingExpr = if ($original) { 'pendingFloorDifficultyRules' } else { 'runFloorDifficulty.PendingFloor' }
    $code = $common + [char]10 + $production + [char]10 + $fixture.Replace('/*WAS_LEGACY*/',$legacyExpr).Replace('/*PENDING*/',$pendingExpr)
    $code = $code -creplace '\bEtgMultiplayer\b',('EtgW1304'+$label)
    $types = @(Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -PassThru)
    $harness = @($types | Where-Object Name -ceq 'EtgMultiplayerPlugin')
    if ($harness.Count -ne 1) { throw 'Missing C#5 harness' }
    $result = $harness[0]::VerifyW13()
    if ($codec -and $harness[0]::Verify2367() -ne 0) { throw '#2367 codec fixture failed' }
    $result
}
$current = $after + [char]10 + "namespace EtgMultiplayer {
    using FloorDescriptor = EtgMultiplayerPlugin.Floor;
    internal sealed class HostCheckpointCodecAndState { $($coreParts -join [char]10) }
    public partial class EtgMultiplayerPlugin { $adapter }
}"
$a = @(Exercise Before $before $true $false)
$b = @(Exercise After $current $false $true)
if ($a.Count -ne 2 -or $b.Count -ne 2 -or $a[0] -cne $b[0] -or $a[1] -cne $b[1]) { throw 'Baseline/current selection traces differ' }
# Corrupt only the in-memory candidate. Each mutation must hit its own behavioral assertion.
$mutations = @(
    @('if (state.HasLockedFloor) return false;','if (!state.HasLockedFloor) return false;','first destination frozen'),
    @('state.HasPendingFloor && state.PendingEpoch == epoch && state.PendingGeneration == generation',
      'state.HasPendingFloor && state.PendingGeneration == generation','same generation new epoch resamples'),
    @('state.HasPendingFloor && state.PendingEpoch == epoch && state.PendingGeneration == generation',
      'state.HasPendingFloor && state.PendingEpoch == epoch','same epoch new generation resamples'),
    @('LegacyContinuationMigrated = migratedFromLegacy;','LegacyContinuationMigrated = false;','resume callback sees restored state')
)
for ($i=0;$i -lt $mutations.Count;++$i) {
    $m=$mutations[$i]
    if ([regex]::Matches($current,[regex]::Escape($m[0])).Count -ne 1) { throw "Missing mutation target: $($m[0])" }
    try { $null=Exercise ('M'+$i) $current.Replace($m[0],$m[1]) $false $false }
    catch { if ($_.Exception.GetBaseException().Message -ceq $m[2]) { continue }; throw }
    throw "Survived mutation: $($m[0])"
}
"PASS T3-P3-W13-04 baseline=$baseline C#5 checks=$($b[0]) per version; differentialSteps=256; rejectedMutations=$($mutations.Count); DIF1/#2367 in memory"
