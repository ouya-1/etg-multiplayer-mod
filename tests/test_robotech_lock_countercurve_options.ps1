#requires -Version 7.0
# #41 offline: only this entry's own admission rules, the option surface and the evidence
# serializer round-trip. No game, no native acceptance, no offline gunId/prefab binding.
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
foreach($name in @('test_robotech_lock_countercurve_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_robotech_lock_countercurve_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Missiles','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/robotech-lock-countercurve.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 41 -and $record.test_id -ceq 'robotech-lock-countercurve' -and
    $record.native_entry.admitted -and $record.native_entry.instance -ceq 'robotech-lock-countercurve' -and
    $record.projectile_id -ceq 'PRJ-PLAYER-ROBOTECH') 'independent instance admission identity'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run' -and
    $record.native_status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId -and
    $null -eq $record.config_identity.prefabGuid) 'no offline gunId or prefab GUID is bound in the record'
Check (@($record.native_acceptance).Count -ge 6 -and @($record.performance_acceptance).Count -ge 2 -and
    @($record.closure_requires) -contains 'native' -and @($record.closure_requires) -contains 'performance') `
    'the record carries this ticket own native and performance acceptance conditions'
Check ($record.close_eligible -eq $false) 'the record does not claim closure eligibility'
# The banned offline bindings must be named and refused, not merely absent.
Check ((@($record.config_identity.rejected_offline_bindings) -join '|') -match 'mechRocket' -and
    (@($record.config_identity.rejected_offline_bindings) -join '|') -match 'initialisers') `
    'the record explicitly refuses the decompiled defaults and the BulletBank key as bindings'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_robotech_lock_countercurve_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Missiles 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original missiles in the air at once.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-missile Performance refused before output or product access'
$instanceRefused=$false
try{& (Join-Path $PSScriptRoot 'test_boomerang_return_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'sibling-must-not-exist') -Measurement Motion -Throws 6}catch{$instanceRefused=$_.Exception.Message}
Check (-not(Test-Path -LiteralPath (Join-Path $Out 'sibling-must-not-exist'))) 'the sibling entry still refuses before output'
# The runner must admit the new id only through its gates and must freeze/compile the new source.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'robotech-lock-countercurve'")) 'the runner admits the robotech-lock-countercurve instance id'
Check ($runner.Contains('RealPlayRobotechInstance.cs')) 'the runner freezes the robotech instance source'
Check ($runner.Contains('RealPlayBoomerangInstance.cs') -and $runner.Contains('RealPlayRobotechInstance.cs')) 'the frozen source list still carries the sibling entries'
Check ((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw).Contains('"robotech-lock-countercurve"')) `
    'the deterministic fixture arena admits this entry as a named instance'
# The worktree's parent is not the game install, so the real managed assemblies are located by
# walking up from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game=Split-Path $project -Parent
$managed=Join-Path $game 'EtG_Data/Managed'
if(-not(Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))){
    $probe=[IO.DirectoryInfo]::new($project)
    while($null -ne $probe -and -not(Test-Path -LiteralPath (Join-Path $probe.FullName 'EtG_Data/Managed/Assembly-CSharp.dll'))){$probe=$probe.Parent}
    if($null -eq $probe){throw 'Could not locate the real game managed assemblies for the offline evidence harness.'}
    $managed=Join-Path $probe.FullName 'EtG_Data/Managed'
}
$source=Join-Path $Out 'RobotechEvidenceCheck.cs'
$exe=Join-Path $Out 'RobotechEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayRobotechInstance.cs'))
$plainStart=$module.IndexOf('    private static fsData RobotechPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteRobotechEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class RobotechEvidenceCheck {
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
        var shot=new Dictionary<string,object>{{"ordinal",0},{"shotId",41u},{"sawTargetLocked",true},
            {"sawCurveActive",true},{"curveBendMeasured",true},
            {"stateRows",new List<string>{"mode=TargetLocked curve=Active"}},
            {"samples",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"x",1f},{"y",2f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",41},{"instanceId","robotech-lock-countercurve"},{"validated",true},
            {"counterCurveBendObserved",true},{"shots",new List<Dictionary<string,object>>{shot}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(RobotechPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("shots"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=41
            || !parsed.AsDictionary["counterCurveBendObserved"].IsBool
            || !parsed.AsDictionary["counterCurveBendObserved"].AsBool
            || !parsed.AsDictionary["shots"].IsList
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["stateRows"].IsList
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["stateRows"].AsList[0].AsString!="mode=TargetLocked curve=Active"
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["samples"].IsList
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["samples"].AsList[0].AsDictionary["x"].AsDouble!=1.0)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue and nested state/sample arrays");
        return 0;
    }
}
'@
$code=$code.Replace('__PLAIN_METHOD__',$plainMethod)
[IO.File]::WriteAllText($source,$code)
$beforeBytes=0
try{
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -noconfig -codepage:65001 -langversion:5 -target:exe "-out:$exe" "-r:$managed\Assembly-CSharp.dll" "-r:$managed\Assembly-CSharp-firstpass.dll" "-r:$managed\UnityEngine.dll" "-r:$managed\UnityEngine.CoreModule.dll" "-r:$managed\UnityEngine.PhysicsModule.dll" "-r:$managed\UnityEngine.Physics2DModule.dll" "-r:$managed\UnityEngine.JSONSerializeModule.dll" $source 2>&1|Tee-Object -FilePath (Join-Path $Out 'compile-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness compiles'
    & $exe $managed 2>&1|Tee-Object -FilePath (Join-Path $Out 'serialization-raw.txt')
    Check ($LASTEXITCODE -eq 0) 'actual FullSerializer evidence harness exits zero'
}finally{
    $generated=@($source,$exe)|Where-Object {Test-Path -LiteralPath $_ -PathType Leaf}
    $beforeBytes=[long](($generated|Get-Item|Measure-Object Length -Sum).Sum)
    foreach($path in $generated){if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse generated options output'};Remove-Item -LiteralPath $path -Force}
    @{beforeBytes=$beforeBytes;afterBytes=0;scope='unused generated evidence harness C# and EXE';gameLaunched=$false}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $Out 'cleanup.json') -Encoding utf8
}
$result=@{kind='offline-options-and-serialization-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false;generatedCleanupBeforeBytes=$beforeBytes;generatedCleanupAfterBytes=0}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
