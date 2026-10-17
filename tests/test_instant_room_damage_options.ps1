#requires -Version 7.0
# #45 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline prefab or gunId binding.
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
foreach($name in @('test_instant_room_damage_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_instant_room_damage_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Shots','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/instant-room-damage.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 45 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'instant-room-damage' -and
    $record.native_entry.entry_id -ceq 'ATK-PLAYER-INSTANT-ROOM') 'independent instance admission identity'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run' -and
    $record.native_status -ceq 'wired_not_run' -and $record.close_eligible -eq $false) 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId -and
    $record.producer.binding -ceq 'living-object-component' -and $record.producer.component -ceq 'InstantlyDamageAllProjectile') 'no offline identity is bound; the producer is a living component'
Check ($record.test_id -ceq 'instant-room-damage' -and $record.projectile_id -ceq 'ATK-PLAYER-INSTANT-ROOM') 'unique test id and entry id'
Check ($record.target_set_contract.rule -match '100' -and $record.target_set_contract.measured.Length -gt 0 -and
    $record.target_set_contract.not_claimed -match 'NOT claimed') 'the target-set contract is stated and its limit is declared'
Check ($record.input_shape.stages.Count -eq 3 -and $record.input_shape.stages -contains 'press (forceFireDown)' -and
    $record.input_shape.stages -contains 'hold (forceFire)' -and $record.input_shape.stages -contains 'release (forceFireUp)') 'the declared input shape keeps press/hold/release as separate whole-frame stages'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_instant_room_damage_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Shots 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping instant room-damage shots.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-shot Performance refused before output or product access'
# The runner must refuse an unadmitted instance and admit the new one only through its gate.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'instant-room-damage'")) 'the runner admits the instant-room-damage instance id'
Check ($runner.Contains('RealPlayInstantRoomInstance.cs')) 'the runner freezes the instant room-damage instance source'
Check ($runner.Contains('RealPlayInstantRoomInstance') -and ($runner -split 'RealPlayInstantRoomInstance').Count -ge 3) 'the runner freezes the source in both the source list and the compiler list'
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
$source=Join-Path $Out 'InstantRoomEvidenceCheck.cs'
$exe=Join-Path $Out 'InstantRoomEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayInstantRoomInstance.cs'))
$plainStart=$module.IndexOf('    private static fsData InstantRoomPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteInstantRoomEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class InstantRoomEvidenceCheck {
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
        var shot=new Dictionary<string,object>{{"ordinal",0},{"worldId",45u},{"processed",true},
            {"receivedCount",3},{"expectedSet","a;b;c"},{"receivedSet","a;b;c"},
            {"received",new List<Dictionary<string,object>>{
                new Dictionary<string,object>{{"actor","a"},{"distance",1.5f}},
                new Dictionary<string,object>{{"actor","b"},{"distance",2.5f}},
                new Dictionary<string,object>{{"actor","c"},{"distance",3.5f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",45},{"instanceId","instant-room-damage"},{"validated",true},
            {"queryRadius",100f},{"shots",new List<Dictionary<string,object>>{shot}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(InstantRoomPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("shots"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=45
            || !parsed.AsDictionary["shots"].IsList
            || !parsed.AsDictionary["shots"].AsList[0].AsDictionary["received"].IsList
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["received"].AsList.Count!=3
            || parsed.AsDictionary["shots"].AsList[0].AsDictionary["received"].AsList[2].AsDictionary["distance"].AsDouble!=3.5)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue and the nested multi-actor list");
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
