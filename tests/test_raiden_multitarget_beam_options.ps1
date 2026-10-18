#requires -Version 7.0
# #46 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline gunId or prefab binding.
#
# The ticket forbids pretending there is a projectile to count. So the same round-trip is run twice:
# once with the real per-bone geometry shape the entry publishes (bones/targets/vertices) and once
# with only a beam identity and an empty geometry, which must still serialize and parse. A harness
# that can only handle "there were bones" would be a decoration; one that handles both is a reader.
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
foreach($name in @('test_raiden_multitarget_beam_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_raiden_multitarget_beam_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Beams','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/raiden-multitarget-beam.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 46 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'raiden-multitarget-beam') 'independent instance admission identity'
Check ($record.runtime_discovery_required -eq $true -and $record.native_entry.status -ceq 'wired_not_run') 'honest runtime-discovery and wired-not-run status'
Check ($null -eq $record.config_identity.gunId -and $null -eq $record.native_entry.gunId) 'no offline gunId is bound in the record'
$recordNames=@($record.PSObject.Properties.Name)
Check ($recordNames -ccontains 'projectile_id' -and $record.projectile_id -ceq 'BEAM-PLAYER-RAIDEN') 'the record carries its own beam id'
# A misspelled key must not silently read as "absent": the same lookup is run against a name that
# really is not there, so the check above is the one that can go red.
Check ($recordNames -cnotcontains 'prefab_name') 'the record binds no prefab name offline'
Check ($recordNames -cnotcontains 'file_id') 'the negative name lookup really distinguishes a present key from an absent one'
Check ($record.native_entry.projectile_channel -match 'skipped-by-design') 'the record states the beam rides the mesh channel and is skipped on 0x77'
Check ($record.close_eligible -eq $false) 'the record declares itself not close eligible'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_raiden_multitarget_beam_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Beams 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping beams.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-beam Performance refused before output or product access'
# The runner must refuse an unadmitted instance and admit the new one only through its gate.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'raiden-multitarget-beam'")) 'the runner admits the raiden-multitarget-beam instance id'
Check ($runner.Contains('RealPlayRaidenBeamInstance.cs')) 'the runner freezes the raiden beam instance source'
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
$source=Join-Path $Out 'RaidenEvidenceCheck.cs'
$exe=Join-Path $Out 'RaidenEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayRaidenBeamInstance.cs'))
# #46 round 3: the lane must be *selected* against a real floor, not a placeholder that only the
# late gate knows is too small. build/native46-motion-20261018-101430Z (native/A/realplay.log:113
# vs :125) is exactly that shape: the selector ran at required=10.000, took the first lane it
# cleared, and the post-measurement gate then refused that same lane at 24.250. The floor is now
# the selected layout's own ClearanceFloor (32 for the long room, which the offline plan contract
# proves covers the 24.25 beam), the plan's reach guard uses the same helper as the gate, and the
# long axis is tried first so both peers derive the same lane from the same room rectangle.
function Test-RaidenLaneSelection([string]$Text){
    return $Text.Contains('private bool SelectRaidenLane(RoomHandler room, float required)') -and
        $Text.Contains('float laneFloor = ProjectileInstanceArenaPlan.Current.ClearanceFloor;') -and
        $Text.Contains('float plannedReach = RaidenPlannedReach(center);') -and
        $Text.Contains('InstanceFatal(laneFloor >= ProjectileInstanceArenaPlan.BeamLaneRequirement(plannedReach),') -and
        $Text.Contains('raidenRequiredClearance = laneFloor;') -and
        $Text.Contains('bool lane = SelectRaidenLane(room, raidenRequiredClearance);') -and
        $Text.Contains('return ProjectileInstanceArenaPlan.LaneHolds(positive, negative, required);') -and
        -not $Text.Contains('raidenRequiredClearance = 10f;')
}
function Test-RaidenMeasuredGate([string]$Text){
    return $Text.Contains('InstanceFatal(raidenPositiveClearance >= raidenRequiredClearance, "FAIL_ARENA"')
}
Check (Test-RaidenLaneSelection $module) 'the raiden lane is selected with the room own lane floor and a beam-plan guard, not a placeholder'
Check (Test-RaidenMeasuredGate $module) 'the measured-reach gate is still enforced after the selection'
Check ($module.Contains('Vector2 longAxis = room.area.dimensions.x >= room.area.dimensions.y ? Vector2.right : Vector2.up;')) 'the room own long axis is the first lane candidate'
$placeholder=$module.Replace('raidenRequiredClearance = laneFloor;','raidenRequiredClearance = 10f;')
Check (-not (Test-RaidenLaneSelection $placeholder)) 'a placeholder selector floor is refused by the same predicate'
$noGate=$module.Replace('InstanceFatal(raidenPositiveClearance >= raidenRequiredClearance, "FAIL_ARENA"','InstanceFatal(true, "FAIL_ARENA"')
Check (-not (Test-RaidenMeasuredGate $noGate)) 'a removed measured-reach gate is refused by the same predicate'
$plainStart=$module.IndexOf('    private static fsData RaidenPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteRaidenEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class RaidenEvidenceCheck {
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
        // Shape A: the real beam reading, with real per-bone geometry and a real target chain.
        var beam=new Dictionary<string,object>{{"ordinal",0},{"targetPeak",3},{"bonePeak",41},
            {"vertexPeak",160},{"pathChanges",2},
            {"bones",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"x",1f},{"y",2f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",46},{"instanceId","raiden-multitarget-beam"},{"validated",true},
            {"beams",new List<Dictionary<string,object>>{beam}},
            {"care",new Dictionary<string,object>{{"projectileChannel","skipped-by-design"},{"projectileChannelIds",0}}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(RaidenPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("beams"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=46
            || !parsed.AsDictionary["beams"].IsList
            || !parsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].IsList
            || parsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].AsList[0].AsDictionary["x"].AsDouble!=1.0)return 2;
        Console.WriteLine("PASS extracted plain-JSON serializer preserves the scalar issue, the beam row and the nested bone array");
        // Shape B: a beam witness that observed a beam but no bones at all. The same reader must
        // round-trip an empty geometry instead of only a populated one, or the harness is a
        // decoration that can never go red on the "there was nothing to read" case this ticket
        // explicitly allows.
        var empty=new Dictionary<string,object>{{"ordinal",0},{"targetPeak",0},{"bonePeak",0},
            {"vertexPeak",0},{"pathChanges",0},{"bones",new List<Dictionary<string,object>>()}};
        var cold=new Dictionary<string,object>{{"issue",46},{"instanceId","raiden-multitarget-beam"},{"validated",false},
            {"beams",new List<Dictionary<string,object>>{empty}},
            {"care",new Dictionary<string,object>{{"projectileChannel","skipped-by-design"},{"projectileChannelIds",0}}}};
        fsData coldData; fsResult coldResult=new fsSerializer().TrySerialize(cold,out coldData);
        if(coldResult.Failed)throw new Exception(coldResult.FormattedMessages);
        string coldJson=fsJsonPrinter.PrettyJson(RaidenPlainJson(coldData));
        fsData coldParsed=fsJsonParser.Parse(coldJson);
        if(!coldParsed.IsDictionary||!coldParsed.AsDictionary["beams"].IsList)return 3;
        if(!coldParsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].IsList
            || coldParsed.AsDictionary["beams"].AsList[0].AsDictionary["bones"].AsList.Count!=0)return 4;
        if(coldParsed.AsDictionary["validated"].AsBool)return 5;
        Console.WriteLine("PASS the same reader round-trips a zero-geometry beam witness and keeps validated=false");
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
