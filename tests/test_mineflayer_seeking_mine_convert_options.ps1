#requires -Version 7.0
# #59 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline prefab identity binding.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$Out=[IO.Path]::GetFullPath($Out)
if(-not $Out.StartsWith(([IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'),[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)){throw 'Options output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
$null=New-Item -ItemType Directory -Path $Out
$checks=[Collections.Generic.List[object]]::new()
function Check([bool]$Ok,[string]$Name){$checks.Add(@{name=$Name;passed=$Ok});if(-not $Ok){throw "FAIL $Name"};"PASS $Name"}
$instance='mineflayer-seeking-mine-convert'
foreach($name in @('test_mineflayer_seeking_mine_convert_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_mineflayer_seeking_mine_convert_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot ("projectile-instances/$instance.json")) -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 59 -and $record.native_entry.admitted -eq $true -and
    $record.native_entry.instance -ceq $instance) 'independent instance admission identity'
Check ($record.test_id -ceq $instance -and $record.projectile_id -ceq 'PRJ-BOSS-MINEFLAYER-SEEKING-MINE') 'the ticket test id and entry id are the record identity'
Check ($record.native_status -ceq 'wired_not_run' -and $record.native_entry.status -ceq 'wired_not_run' -and
    $record.performance_status -ceq 'not_run' -and $record.close_eligible -eq $false) 'honest wired-not-run status and not close eligible'
Check ($record.closure_requires -join ',' -ceq 'native,performance') 'closure requires both the native and the performance axis'
Check ($record.runtime_discovery_required -eq $true) 'the record declares runtime discovery'
Check ($record.native_entry.source_sha256 -ceq '19EF4BDA1B731A4972DF5CE6D78EC4AFC8182BE260DF7237F0F7FBFB276E4770') 'the record carries the frozen decompiled source hash'
Check ([int]$record.native_entry.source_line -eq 60) 'the record names the original Top member line'
# Nothing offline may be bound: no actor GUID is written as a prefab identity and no AssemblyQualifiedName
# is reverse-derived. The spawn guid is allowed to appear because it is a literal in the original's own
# source -- but only as the identifier of what the database really returned, which the record says.
Check ($record.runtime_discovery_note -like '*EnemyDatabase.GetOrLoadByGuid*') 'the record states the spawned enemy is published from the live database, not from the string'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_mineflayer_seeking_mine_convert_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original root executions.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'
# The runner must admit the new instance id through every one of its own gates and freeze its source.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
$occurrences=([regex]::Matches($runner,[regex]::Escape("'$instance'"))).Count
Check ($occurrences -ge 3) "the runner admits the instance id in every whitelist ($occurrences occurrences)"
Check ($runner.Contains('RealPlayMineFlayerInstance.cs')) 'the runner freezes the mine flayer instance source in the probe compile'
# The arena must admit exactly this id as a named instance on the Default layout, so the entry cannot
# borrow another venue or silently switch geometry.
$arena=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw
Check ($arena.Contains("public const string MineFlayerInstanceId = `"$instance`";")) 'the fixture arena declares the mine flayer instance id'
Check ($arena.Contains('new Admission(MineFlayerInstanceId, Default)')) 'the fixture arena admits the mine flayer instance on the Default layout'
# The probe must install the observer, observe per frame and dispatch the entry.
$probe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs') -Raw
Check ($probe.Contains('InstallMineFlayerDiagnostics(observation);')) 'the probe installs the mine flayer observer'
Check ($probe.Contains('if (MineFlayerMode) ObserveMineFlayerFrame();')) 'the probe observes the mine flayer per frame'
Check ($probe.Contains('else if (MineFlayerMode) yield return MineFlayerChecks();')) 'the probe dispatches the mine flayer entry'
# The drive must be a real original execution, never a hand-built bullet: the driver must not construct
# the original's nested mine class or call Fire itself.
$source=Join-Path $PSScriptRoot 'RealPlayMineFlayerInstance.cs'
$module=[IO.File]::ReadAllText($source)
$code=@($module -split "`n" | Where-Object { -not $_.TrimStart().StartsWith('//') }) -join "`n"
Check (-not ($code -match 'new\s+MineBullet\s*\(')) 'the driver never constructs the original''s own mine bullet'
Check (-not ($code -match '\.Fire\s*\(')) 'the driver never calls Fire itself'
Check ($module.Contains('EnemyDatabase.Instance.Entries') -and $module.Contains('MineFlayerHasBankKey')) 'the bank comes from the live database'
Check ($module.Contains('EnemyDatabase.GetOrLoadByGuid(MineFlayerEnemyGuid)')) 'the spawned enemy is resolved through the live database by the original''s own literal'
Check ($module.Contains('typeof(MineFlayerMineSeeking1)')) 'the driver drives the original script class'
# Every observed behaviour must have a counter or a check that can go red when it is absent.
foreach($token in @('mineFlayerGoopEvents','mineFlayerDestroyEvents','mineFlayerKillEvents','mineFlayerRootMineFires',
    'mineFlayerRootArcFires','worstArcResidual','expectedDelay','movementDelay','goopDeregistered',
    'spawnedEnemyGuid','arcCovered','MineFlayerValidateSampleVerdict','MineFlayerHarnessFailure','FAIL_HARNESS')){
    Check ($module.Contains($token)) "the entry publishes or checks $token"
}
# The per-tick block must be gated on the Motion axis, because only that axis produces it.
$motionGate=$module.IndexOf("if (!p.mineFlayerMotion) return;")
Check ($motionGate -ge 0) 'the per-tick sampling block is gated on the Motion axis in the tick observer'
$arcCoveredWrite=$module.IndexOf('mine.arcCovered = true;')
Check ($arcCoveredWrite -gt $motionGate) 'arcCovered is only set inside the Motion-gated block'
$wrapper=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test_mineflayer_seeking_mine_convert_native.ps1') -Raw
Check ($wrapper.Contains("if(`$Measurement -ceq 'Motion')")) 'the wrapper asserts the per-tick model only on the Motion axis'
# The two health branches must be independently selectable and separately required.
Check ($module.Contains('private const string MineFlayerBranchHigh = "high";') -and
    $module.Contains('private const string MineFlayerBranchLow = "low";')) 'the two health branches are named constants'
Check ($module.Contains('sample.healthFraction = mineFlayerActor.healthHaver.GetCurrentHealthPercentage();')) 'the branch identity is read from the original''s own health fraction'
Check ($module.Contains('sample.healthBranchMatched')) 'the branch identity is asserted per sample'
Check ($module.Contains('MineFlayerSampleUncovered')) 'a per-sample uncovered condition is a distinct state from a failed check'
Check ($wrapper.Contains('$_.branch -ceq ''high''') -and $wrapper.Contains('$_.branch -ceq ''low''')) 'the wrapper requires both branches'' own verdicts'
# The worktree's parent is not the game install, so the real managed assemblies are located by walking
# up from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game=Split-Path $project -Parent
$managed=Join-Path $game 'EtG_Data/Managed'
if(-not(Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))){
    $probeRoot=[IO.DirectoryInfo]::new($project)
    while($null -ne $probeRoot -and -not(Test-Path -LiteralPath (Join-Path $probeRoot.FullName 'EtG_Data/Managed/Assembly-CSharp.dll'))){$probeRoot=$probeRoot.Parent}
    if($null -eq $probeRoot){throw 'Could not locate the real game managed assemblies for the offline evidence harness.'}
    $managed=Join-Path $probeRoot.FullName 'EtG_Data/Managed'
}
$harness=Join-Path $Out 'MineFlayerEvidenceCheck.cs'
$exe=Join-Path $Out 'MineFlayerEvidenceCheck.exe'
# The driver reuses the SHARED plain-JSON serializer rather than defining a second one, so the
# offline round-trip check extracts that shared method and runs the real thing over this ticket's
# own evidence shape: scalar issue, the nested sample/mine/motionRows arrays and a JSON null.
Check (-not $module.Contains('private static fsData MineFlayerPlainJson(')) 'the driver does not define a second plain-JSON serializer'
$shared=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayChancebulonInstance.cs'))
$plainStart=$shared.IndexOf('    private static fsData ChancebulonPlainJson(')
$plainEnd=$shared.IndexOf('    private void WriteChancebulonMouthEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'The shared plain evidence serializer method was not found.'}
$plainMethod=$shared.Substring($plainStart,$plainEnd-$plainStart)
$code2=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class MineFlayerEvidenceCheck {
__PLAIN_METHOD__
    static string managed;
    static int Main(string[] args) {
        managed=args[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path=Path.Combine(managed,new AssemblyName(request.Name).Name+".dll");
            return File.Exists(path)?Assembly.LoadFrom(path):null;
        };
        return Run();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run() {
        var mine=new Dictionary<string,object>{{"ordinal",0},{"worldId",59u},{"landed",true},{"goalRadius",14f},
            {"endedByScript",true},{"arcSamples",60},{"motionRows",new List<Dictionary<string,object>>{
                new Dictionary<string,object>{{"tick",1},{"x",1f},{"y",2f}}}}};
        var sample=new Dictionary<string,object>{{"branch","high"},{"expectedMineCount",9},{"passed",true},
            {"mines",new List<Dictionary<string,object>>{mine}}};
        var evidence=new Dictionary<string,object>{{"issue",59},{"instanceId","mineflayer-seeking-mine-convert"},
            {"validated",true},{"spawnedEnemyGuid","566ecca5f3b04945ac6ce1f26dedbf4f"},
            {"spawnedEnemyName",null},{"samples",new List<Dictionary<string,object>>{sample}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("samples"))return 1;
        var root=parsed.AsDictionary;
        var samples=root["samples"];
        if(!root["issue"].IsInt64 || root["issue"].AsInt64!=59
            || root["spawnedEnemyGuid"].AsString!="566ecca5f3b04945ac6ce1f26dedbf4f"
            || !samples.IsList || samples.AsList.Count!=1
            || samples.AsList[0].AsDictionary["branch"].AsString!="high"
            || samples.AsList[0].AsDictionary["expectedMineCount"].AsInt64!=9L
            || !samples.AsList[0].AsDictionary["mines"].IsList
            || samples.AsList[0].AsDictionary["mines"].AsList[0].AsDictionary["worldId"].AsInt64!=59L
            || samples.AsList[0].AsDictionary["mines"].AsList[0].AsDictionary["goalRadius"].AsDouble!=14.0
            || !samples.AsList[0].AsDictionary["mines"].AsList[0].AsDictionary["motionRows"].IsList
            || samples.AsList[0].AsDictionary["mines"].AsList[0].AsDictionary["motionRows"].AsList[0].AsDictionary["x"].AsDouble!=1.0
            || root["spawnedEnemyName"].IsNull==false)return 2;
        Console.WriteLine("PASS the shared plain-JSON serializer preserves the scalar issue, the nested sample/mine/motionRows arrays and a JSON null enemy name");
        return 0;
    }
}
'@
$code2=$code2.Replace('__PLAIN_METHOD__',$plainMethod)
[IO.File]::WriteAllText($harness,$code2)
$beforeBytes=0
try{
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -codepage:65001 -langversion:5 -target:exe "-out:$exe" "-r:$managed\Assembly-CSharp.dll" "-r:$managed\Assembly-CSharp-firstpass.dll" "-r:$managed\UnityEngine.dll" "-r:$managed\UnityEngine.CoreModule.dll" "-r:$managed\UnityEngine.PhysicsModule.dll" "-r:$managed\UnityEngine.Physics2DModule.dll" "-r:$managed\UnityEngine.JSONSerializeModule.dll" $harness 2>&1|Tee-Object -FilePath (Join-Path $Out 'compile-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness compiles'
    & $exe $managed 2>&1|Tee-Object -FilePath (Join-Path $Out 'serialization-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness exits zero'
}finally{
    $generated=@($harness,$exe)|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}
    $beforeBytes=[long](($generated|Get-Item|Measure-Object Length -Sum).Sum)
    foreach($path in $generated){if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse generated options output'};Remove-Item -LiteralPath $path -Force}
    @{beforeBytes=$beforeBytes;afterBytes=0;scope='unused generated evidence harness C# and EXE';gameLaunched=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $Out 'cleanup.json') -Encoding utf8
}
$result=@{kind='offline-options-and-serialization-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false;generatedCleanupBeforeBytes=$beforeBytes;generatedCleanupAfterBytes=0}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
