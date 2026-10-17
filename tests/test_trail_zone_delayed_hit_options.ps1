#requires -Version 7.0
# #48 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline gunId or prefab binding.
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
foreach($name in @('test_trail_zone_delayed_hit_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_trail_zone_delayed_hit_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Throws','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/trail-zone-delayed-hit.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 48 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'trail-zone-delayed-hit') 'independent instance admission identity'
Check ($record.projectile_id -ceq 'AREA-SPECIAL-TRAIL-DELAY' -and $record.native_entry.issue_id -eq 48) 'ticket entry id and issue are the ticket owner'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($record.close_eligible -eq $false -and $record.native_status -ceq 'wired_not_run') 'not close eligible and not natively run'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId -and
    $null -eq $record.config_identity.prefab) 'no offline gunId or prefab is bound in the record'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_trail_zone_delayed_hit_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Throws 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping trail-zone loads.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-shot Performance refused before output or product access'
# The runner must admit the new instance only through its own gates.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'trail-zone-delayed-hit'")) 'the runner admits the trail-zone-delayed-hit instance id'
Check ($runner.Contains('RealPlayTrailZoneInstance.cs')) 'the runner freezes the trail zone instance source'
# The entry source must really observe the original components and must not fabricate the load.
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayTrailZoneInstance.cs'))
foreach($name in @('ProjectileTrailDamageZone','ProjectileSpawnedTrailModifier','SpawnManager.SpawnVFX','GetOverlappingRigidbodies','ApplyDamage','ApplyEffect','SpawnManager.Despawn')){
    Check ($module.Contains($name)) "the entry source observes the original $name"
}
Check ($module.Contains('forceFireDown') -and $module.Contains('forceFireUp') -and $module.Contains('forceFire')) 'the entry drives the player''s own native input path'
Check (-not $module.Contains('Gun.Attack(')) 'the entry never calls the weapon''s own fire methods directly'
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
$source=Join-Path $Out 'TrailZoneEvidenceCheck.cs'
$exe=Join-Path $Out 'TrailZoneEvidenceCheck.exe'
$plainStart=$module.IndexOf('    private static fsData TrailZonePlainJson(')
$plainEnd=$module.IndexOf('    private void WriteTrailZoneEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class TrailZoneEvidenceCheck {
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
        var zone=new Dictionary<string,object>{{"ordinal",0},{"worldId",48u},{"overlaps",1},
            {"delayTime",0.4f},{"queryAt",1.5f},
            {"overlapBodies",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"name","x"}}}}};
        var evidence=new Dictionary<string,object>{{"issue",48},{"instanceId","trail-zone-delayed-hit"},{"validated",true},
            {"zones",new List<Dictionary<string,object>>{zone}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(TrailZonePlainJson(data));
        Console.WriteLine(json);
        // The unwrapping is what this harness exists to prove, and it is asserted on the TEXT that was
        // really produced: `fsJsonParser` keeps every scalarboxed value as an Object, so reading
        // IsInt64 through the parser would fail even for a correct unwrap. A `$content`/`$type`
        // wrapper left anywhere in the output is exactly the failure this check goes red on.
        if(json.Contains("$content")||json.Contains("$type"))return 3;
        if(!json.Contains("\"issue\": 48")||!json.Contains("trail-zone-delayed-hit"))return 1;
        if(!json.Contains("\"overlaps\": 1")||!json.Contains("\"delayTime\": 0.4"))return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer emitted plain scalars for issue, zone overlap and delay");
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
