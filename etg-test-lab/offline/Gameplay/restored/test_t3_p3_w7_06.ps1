#requires -Version 7.0
param([switch]$SmokeFixtureOnly)
$ErrorActionPreference='Stop'

# Project the new source back to the old owner purely for historical tests.
# Inputs are the LIVE source members, never a copy supplied by git. The only
# deletions are the two checked shell/contract blocks; all original members
# and the complete stream state still participate in the old comparison.
function Get-W706LegacyProjection([string]$Name,[string]$Source) {
    $s=$Source.Replace("`r`n","`n")
    if ($Name -ceq 'CannonbalrogSmokeHost') {
        $header='public partial class EtgMultiplayerPlugin : CannonbalrogSmokeTransport.IHost, CannonbalrogSmokeCaptureService.IHost'
        if (!$s.Contains($header)) { throw 'Missing receiver contract on host' }
        $s=$s.Replace($header,'public partial class EtgMultiplayerPlugin')
        $a=$s.IndexOf('        // CacheCensus enumerates')
        $b=$s.IndexOf('        private sealed class CannonbalrogSmokeHostState')
        if ($a -lt 0 -or $b -le $a) { throw 'Missing per-instance receiver or sender state' }
        $boundary=$s.Substring($a,$b-$a)
        if (($boundary -replace '\s','') -cne (@'
// CacheCensus enumerates this exact nested holder and its real dictionary.
        private sealed class CannonbalrogSmokeTransportState
        {
            internal readonly Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream> cannonbalrogSmokeStreams =
                new Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream>();
            internal readonly CannonbalrogSmokeTransport Receiver;
            internal CannonbalrogSmokeTransportState()
            {
                Receiver = new CannonbalrogSmokeTransport(cannonbalrogSmokeStreams);
            }
        }

        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState();
        private CannonbalrogSmokeTransport cannonbalrogSmokeTransport { get { return cannonbalrogSmokeTransportState.Receiver; } }

        bool CannonbalrogSmokeTransport.IHost.IsClient { get { return IsClient; } }
        bool CannonbalrogSmokeTransport.IHost.SessionStarted { get { return sessionStarted; } }
        int CannonbalrogSmokeTransport.IHost.MyFloor { get { return myFloor; } }
        bool CannonbalrogSmokeTransport.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool CannonbalrogSmokeTransport.IHost.IsEnemyTombstoned(ushort id) { return IsEnemyTombstoned(id); }
        AIActor CannonbalrogSmokeTransport.IHost.ResolveTemplate() { return ResolveEnemyResourcePrefab(CannonbalrogSmokeResources.Guid) as AIActor; }
        void CannonbalrogSmokeTransport.IHost.LogBoth(string message) { LogBoth(message); }

        bool CannonbalrogSmokeTransport.IHost.TryGetReplica(ushort id, out CannonbalrogSmokeTransport.Replica replica)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            replica = state == null ? new CannonbalrogSmokeTransport.Replica()
                : new CannonbalrogSmokeTransport.Replica(state.actor, state.floor, state.net);
            return found;
        }

        private void HandleCannonbalrogSmoke(byte[] data) { cannonbalrogSmokeTransport.HandleCannonbalrogSmoke(this, ProtocolRevision, data); }
        private void TickCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.TickCannonbalrogSmokeStreams(this); }
        private void ClearCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.ClearCannonbalrogSmokeStreams(); }

        private bool CanCaptureCannonbalrogSmoke()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private CannonbalrogSmokeCaptureService SmokeCaptureService { get { return cannonbalrogSmokeHostState.Capture; } }
        private void TickCannonbalrogSmokeCaptures() { SmokeCaptureService.TickCannonbalrogSmokeCaptures(this); }
        private void ClearCannonbalrogSmokeCaptures() { SmokeCaptureService.ClearCannonbalrogSmokeCaptures(this); }

        bool CannonbalrogSmokeCaptureService.IHost.CanCapture() { return CanCaptureCannonbalrogSmoke(); }
        bool CannonbalrogSmokeCaptureService.IHost.HasLiveBosses { get { return HasLiveBosses; } }
        int CannonbalrogSmokeCaptureService.IHost.Floor { get { return hostFloorCounter; } }
        bool CannonbalrogSmokeCaptureService.IHost.IsTombstoned(int id) { return IsEnemyTombstoned(id); }
        Coroutine CannonbalrogSmokeCaptureService.IHost.Start(System.Collections.IEnumerator routine) { return StartCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Stop(Coroutine routine) { StopCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Log(string message) { LogBoth(message); }
        private static CannonbalrogSmokeCaptureService.Owner SmokeCaptureOwner(EnemyState state)
        {
            return state == null ? new CannonbalrogSmokeCaptureService.Owner()
                : new CannonbalrogSmokeCaptureService.Owner(state.floor, state.actor);
        }
        bool CannonbalrogSmokeCaptureService.IHost.TryGetOwner(int id, out CannonbalrogSmokeCaptureService.Owner owner)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            owner = SmokeCaptureOwner(state);
            return found;
        }
        void CannonbalrogSmokeCaptureService.IHost.SampleOwners(CannonbalrogSmokeCaptureService service)
        {
            foreach (var pair in enemyStates) service.SampleOwner(this, pair.Key, SmokeCaptureOwner(pair.Value));
        }
'@ -replace '\s','')) { throw 'Smoke host binding changed' }
        $s=$s.Remove($a,$b-$a)
        $capHolder=@'
            // Keep the live map visible to the one-level CacheCensus holder walk.
            private readonly Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture> cannonbalrogSmokeCaptures =
                new Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture>();
            internal readonly CannonbalrogSmokeCaptureService Capture;
            internal CannonbalrogSmokeHostState()
            {
                Capture = new CannonbalrogSmokeCaptureService(cannonbalrogSmokeCaptures);
            }
'@.Replace("`r`n","`n") + "`n"
        if (!$s.Contains($capHolder)) { throw 'Missing capture holder on host' }
        $s=$s.Replace($capHolder,'')
        $s=$s.Replace('SmokeCaptureService.Count','cannonbalrogSmokeCaptures.Count')
        $s=$s.Replace('SmokeCaptureService.Values','cannonbalrogSmokeCaptures.Values')
    } elseif ($Name -ceq 'CannonbalrogSmokeTransport') {
        if ($s -match 'partial\s+class|EtgMultiplayerPlugin|Harmony') { throw 'Transport still depends on plugin/patch point' }
        $a=$s.IndexOf('        // The shell projects')
        $b=$s.IndexOf('        internal sealed class CannonbalrogSmokeStream')
        if ($a -lt 0 -or $b -le $a) { throw 'Missing detached transport contract' }
        $boundary=$s.Substring($a,$b-$a)
        if (($boundary -replace '(?m)//[^\n]*','' -replace '\s','') -cne (@'
internal struct Replica
        {
            internal readonly bool Valid;
            internal readonly AIActor Actor;
            internal readonly int Floor;
            internal readonly Vector3 Net;

            internal Replica(AIActor actor, int floor, Vector3 net)
            {
                Valid = true;
                Actor = actor;
                Floor = floor;
                Net = net;
            }
        }

        internal interface IHost
        {
            bool IsClient { get; }
            bool SessionStarted { get; }
            int MyFloor { get; }
            bool CanCreateEnemyDummies();
            bool TryGetReplica(ushort id, out Replica replica);
            bool IsEnemyTombstoned(ushort id);
            AIActor ResolveTemplate();
            void LogBoth(string message);
        }
'@ -replace '\s','')) { throw 'Smoke receiver contract changed' }
        $s=$s.Remove($a,$b-$a)
        $s=$s.Replace('internal sealed class CannonbalrogSmokeStream','private sealed class CannonbalrogSmokeStream')
        $s=$s.Replace(@'
        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState;
        internal CannonbalrogSmokeTransport(Dictionary<ushort, CannonbalrogSmokeStream> streams)
        {
            cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState(streams);
        }
'@,@'
        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState();
'@)
        $s=$s.Replace(@'
            public readonly Dictionary<ushort, CannonbalrogSmokeStream> cannonbalrogSmokeStreams;
            internal CannonbalrogSmokeTransportState(Dictionary<ushort, CannonbalrogSmokeStream> streams)
            {
                cannonbalrogSmokeStreams = streams;
            }
'@,@'
            public readonly Dictionary<ushort, CannonbalrogSmokeStream> cannonbalrogSmokeStreams =
                new Dictionary<ushort, CannonbalrogSmokeStream>();
'@)
        $s=$s.Replace('internal sealed class CannonbalrogSmokeTransport','public partial class EtgMultiplayerPlugin')
        $s=$s.Replace('internal void HandleCannonbalrogSmoke(IHost host, byte revision, byte[] data)','private void HandleCannonbalrogSmoke(byte[] data)')
        $s=$s.Replace('internal void TickCannonbalrogSmokeStreams(IHost host)','private void TickCannonbalrogSmokeStreams()')
        $s=$s.Replace('internal void ClearCannonbalrogSmokeStreams()','private void ClearCannonbalrogSmokeStreams()')
        $s=$s.Replace('private bool CannonbalrogSmokeStreamAlive(IHost host, ushort id','private bool CannonbalrogSmokeStreamAlive(ushort id')
        $s=$s.Replace('CannonbalrogSmokeStreamAlive(host, header.','CannonbalrogSmokeStreamAlive(header.')
        $s=$s.Replace('CannonbalrogSmokeStreamAlive(host, pair.','CannonbalrogSmokeStreamAlive(pair.')
        $s=$s.Replace('revision','ProtocolRevision')
        $s=$s.Replace('host.IsClient','IsClient')
        $s=$s.Replace('host.SessionStarted','sessionStarted')
        $s=$s.Replace('host.CanCreateEnemyDummies()','CanCreateEnemyDummies()')
        $s=$s.Replace('host.MyFloor','myFloor')
        $s=$s.Replace('host.IsEnemyTombstoned(id)','IsEnemyTombstoned(id)')
        $s=$s.Replace('host.LogBoth(','LogBoth(')
        $s=$s.Replace('host.ResolveTemplate()','ResolveEnemyResourcePrefab(CannonbalrogSmokeResources.Guid) as AIActor')
        $s=$s.Replace('host.TryGetReplica(','enemyStates.TryGetValue(')
        $s=$s.Replace('Replica state','EnemyState state')
        $s=$s.Replace('!state.Valid','state == null')
        $s=$s.Replace('state.Actor','state.actor')
        $s=$s.Replace('state.Floor','state.floor')
        $s=$s.Replace('state.Net','state.net')
    }
    return $s.Replace("`n",[Environment]::NewLine)
}
if ($MyInvocation.InvocationName -eq '.') { return }

$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$base='6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$files=[ordered]@{
    CannonbalrogSmokeTransport='src/Networking/EtgMultiplayerCannonbalrogSmokeTransport.cs'
    CannonbalrogSmokeHost='src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerCannonbalrogSmokeHost.cs'
}
function Tokens([string]$s) {
    $opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt)
    if($tree.GetRoot().ContainsDiagnostics){throw 'Not C#5'}
    return ($tree.GetRoot().DescendantTokens().Text -join '|')
}
function Assert-Source([string]$name,[string]$source,[string]$historical) {
    if ((Tokens (Get-W706LegacyProjection $name $source)) -cne (Tokens $historical)) { throw "Historical behavior changed: $name" }
}
# Share N2's exact live flow/port reconstruction without running the N2 suite.
. "$PSScriptRoot/../test_t3_p3_w11_06.ps1"
$n2Ast=[scriptblock]::Create([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../test_track_n2_state.ps1'))).Ast
$helper=@($n2Ast.EndBlock.Statements | Where-Object { $_ -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $_.Name -ceq 'Get-W1602N2Host' })
if($helper.Count -ne 1){ throw 'W16 smoke projection missing or ambiguous' }
. ([scriptblock]::Create($helper[0].Extent.Text))
$eyes=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerCannonbalrogEyes.cs'))
if (!$SmokeFixtureOnly) {
    foreach($name in $files.Keys){
        $s=[IO.File]::ReadAllText((Join-Path $root $files[$name]))
        if($name -ceq 'CannonbalrogSmokeHost'){$s=Get-W1602N2Host $s $eyes}
        $old=@(& git --no-optional-locks -C $root cat-file blob ("${base}:"+$files[$name]))
        if($LASTEXITCODE){throw "Missing fixed baseline $name"}
        $old=$old -join "`n"
        Assert-Source $name $s $old
        $changes=if($name -ceq 'CannonbalrogSmokeHost') {
            ,@('return found;', 'return true;'); ,@('this, ProtocolRevision, data','this, 0, data')
        } else {
            ,@('stream.Drawn == frame.Sequence','stream.Drawn != frame.Sequence')
            ,@('cannonbalrogSmokeReplay.Retire(id);','cannonbalrogSmokeReplay.Clear();')
            ,@('stream.Floor != host.MyFloor','stream.Floor == host.MyFloor')
        }
        foreach ($pair in $changes) {
            if (!$s.Contains($pair[0])) {throw "Missing $name negative anchor $($pair[0])"}
            $rejected=$false
            try { Assert-Source $name ($s.Replace($pair[0],$pair[1])) $old } catch { $rejected=$true }
            if (!$rejected){throw "Uncaught $name negative $($pair[0])"}
        }
    }
    'PASS W7-06: both files C#5; pinned receiver/sender method and state parity; 5 negative changes rejected.'
    return
}

# Deliberately separate from the full K2 runner: no temp tree, process scan,
# real engine references or children. Use its exact fixture and mutant records.
. "$PSScriptRoot/../test_track_n2_state.ps1"
$fixtureText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../test_cannonbalrog_smoke.ps1'))
$syntax=[scriptblock]::Create($fixtureText).Ast
function Import-SmokeNode($pattern){
    $hit=@($syntax.EndBlock.Statements|Where-Object { $_.Extent.Text -cmatch $pattern })
    if($hit.Count -ne 1){throw "Missing fixture statement $pattern"}
    . ([scriptblock]::Create($hit[0].Extent.Text))
}
$project=$root
foreach($pattern in '^function Resolve-EtgmSrc','^\$paths =','^\$caseIndices =','^\$clockMsCanon =','^\$clockMsText =','^\$mutants ='){ . Import-SmokeNode $pattern }
$native=W1106Type $eyes EtgMultiplayerPlugin
$mark=$eyes.IndexOf('// W16-02: native smoke ports and per-instance storage.')
if($mark -lt 0){throw 'Smoke port boundary'}
$bindings=@($native.Members|Where-Object {$_.SpanStart -gt $mark}|ForEach-Object {$_.ToFullString()})
$adapter='using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin '+$native.BaseList.ToString()+' { '+($bindings -join [Environment]::NewLine)+'} }'
$sources=@(foreach($i in $caseIndices){[IO.File]::ReadAllText((Join-Path $root $paths[$i])).Replace($clockMsCanon,$clockMsText)}; $adapter.Replace($clockMsCanon,$clockMsText))
function Run-SmokeCase([string[]]$case){
    $assembly=Import-N2Assembly (New-N2Compilation $case -Exe)
    $writer=[IO.StringWriter]::new()
    $previous=[Console]::Out
    try {
        [Console]::SetOut($writer)
        $rc=$assembly.EntryPoint.Invoke($null,$null)
    } finally { [Console]::SetOut($previous) }
    $log=$writer.ToString()
    $m=[regex]::Match($log,'(?m)^Cannonbalrog smoke: (\d+) checks, (\d+) failures\.\s*$')
    if(!$m.Success -or $log.Contains('UNEXPECTED')){throw "Incomplete fixture: $log"}
    return @{ Code=$rc; Checks=[int]$m.Groups[1].Value; Failures=[int]$m.Groups[2].Value; Log=$log }
}
$result=Run-SmokeCase $sources
if($result.Code -ne 0 -or $result.Failures -ne 0 -or $result.Checks -le 0){throw $result.Log}
Write-Host $result.Log.Trim()
$slot=[array]::IndexOf($caseIndices,19)
$set=@($mutants|Where-Object { $_[1] -eq 19 })
if($set.Count -ne 43){throw 'Receiver mutation inventory changed'}
foreach($m in $set){
    $case=[string[]]$sources.Clone()
    if([regex]::Matches($case[$slot],[regex]::Escape($m[2])).Count -ne 1){throw "Missing anchor $($m[0])"}
    $case[$slot]=$case[$slot].Replace($m[2],$m[3])
    $negative=Run-SmokeCase $case
    if($negative.Code -ne 1 -or $negative.Checks -ne $result.Checks -or $negative.Failures -le 0 -or !$negative.Log.Contains('FAIL '+$m[4])){throw "Uncaught receiver mutant $($m[0]): $($negative.Log)"}
}
"PASS W7-06 memory fixture: $($result.Checks) checks; all $($set.Count) receiver mutants failed at intended assertions. Full K2/engine API not run."
