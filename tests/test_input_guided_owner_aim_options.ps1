#requires -Version 7.0
# #40 (parent #23) offline: only the wrapper's own rules, the independent admission identity and
# the evidence serializer round-trip. No game, no native acceptance, no offline gunId binding.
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
foreach($name in @('test_input_guided_owner_aim_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_input_guided_owner_aim_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Throws','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/input-guided-owner-aim.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 40 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'input-guided-owner-aim') 'independent instance admission identity'
Check ($record.native_entry.test_id -ceq 'input-guided-owner-aim' -and $record.projectile_id -ceq 'PRJ-PLAYER-INPUT-GUIDED') 'the ticket test id and entry id are carried'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId) 'no offline gunId is bound in the record'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_input_guided_owner_aim_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Throws 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping input-guided throws across more than one shooter.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-throw Performance refused before output or product access'
# The runner must refuse an unadmitted instance and admit the new one only through its gate.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'input-guided-owner-aim'")) 'the runner admits the input-guided-owner-aim instance id'
Check ($runner.Contains('RealPlayInputGuidedInstance.cs')) 'the runner freezes the input-guided instance source'
# The arena plan must admit the new id and keep refusing a foreign one.
$arena=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'))
Check ($arena.Contains('public const string InputGuidedInstanceId = "input-guided-owner-aim";')) 'the arena plan names its own input-guided instance id'
Check ($arena.Contains('string.Equals(instanceId, InputGuidedInstanceId, StringComparison.Ordinal)')) 'the arena plan admits the input-guided instance in MatchesInstance'
# The probe must dispatch the new entry from the one instance mode branch.
$probe=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
Check ($probe.Contains('else if (InputGuidedMode) yield return InputGuidedOwnerAimChecks();')) 'the probe dispatches the input-guided driver'
Check ($probe.Contains('InstallInputGuidedDiagnostics(observation);') -and $probe.Contains('ObserveInputGuidedFrame();')) 'the probe installs and observes the input-guided entry'
# Two separate measurement paths: the trajectory rows are only written in Motion.
$entry=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayInputGuidedInstance.cs'))
Check ($entry.Contains('if (inputGuidedMotion && shot.endedAt == 0)')) 'the per-bullet trajectory series is gated on Motion'
Check ($entry.Contains('"Performance wrote per-bullet trajectory rows"')) 'the Performance path refuses per-bullet trajectory rows'
Check ($entry.Contains('inputGuidedShooters > 1')) 'the pressure path requires more than one shooter'
# The worktree's parent is not the game install, so the real managed assemblies are located by
# walking up from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game=Split-Path $project -Parent
$managed=Join-Path $game 'EtG_Data/Managed'
if(-not(Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))){
    $probeDir=[IO.DirectoryInfo]::new($project)
    while($null -ne $probeDir -and -not(Test-Path -LiteralPath (Join-Path $probeDir.FullName 'EtG_Data/Managed/Assembly-CSharp.dll'))){$probeDir=$probeDir.Parent}
    if($null -eq $probeDir){throw 'Could not locate the real game managed assemblies for the offline evidence harness.'}
    $managed=Join-Path $probeDir.FullName 'EtG_Data/Managed'
}
$source=Join-Path $Out 'InputGuidedEvidenceCheck.cs'
$exe=Join-Path $Out 'InputGuidedEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayInputGuidedInstance.cs'))
$plainStart=$module.IndexOf('    private static fsData InputGuidedPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteInputGuidedEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class InputGuidedEvidenceCheck {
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
        var shot=new Dictionary<string,object>{{"ordinal",0},{"worldId",40u},{"turned",true},
            {"samples",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"x",1f},{"y",2f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",40},{"instanceId","input-guided-owner-aim"},{"validated",true},
            {"shots",new List<Dictionary<string,object>>{shot}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(InputGuidedPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("shots"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=40
            || !parsed.AsDictionary["shots"].IsList
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["samples"].IsList
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["samples"].AsList[0].AsDictionary["x"].AsDouble!=1.0)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue and nested sample array");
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
