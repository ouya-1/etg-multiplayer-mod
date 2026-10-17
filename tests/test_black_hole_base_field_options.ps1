#requires -Version 7.0
# #47 offline: only the wrapper's own rules and the evidence serializer round-trip. No game, no
# native acceptance, no offline gunId binding.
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
foreach($name in @('test_black_hole_base_field_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_black_hole_base_field_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Fields','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/black-hole-base-field.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 47 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'black-hole-base-field') 'independent instance admission identity'
Check ($record.native_status -ceq 'wired_not_run' -and $record.native_entry.status -ceq 'wired_not_run' -and $record.close_eligible -eq $false) 'honest wired-not-run status and not close eligible'
Check ($null -eq $record.native_entry.gunId -and $null -eq $record.config_identity) 'no offline gunId or prefab identity is bound in the record'
Check ($record.test_id -ceq 'black-hole-base-field' -and $record.projectile_id -ceq 'AREA-PLAYER-BLACK-HOLE') 'the ticket test id and entry id are the record identity'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_black_hole_base_field_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Seconds 15}catch{$refused=$_.Exception.Message -ceq 'Native runner exited 1; inspect original runner.log.'}
Check (-not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'the wrapper refuses before creating output when the product is not a retained product'
# The runner must admit the new instance id only through its own gate and freeze its source.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'black-hole-base-field'")) 'the runner admits the black-hole-base-field instance id'
Check ($runner.Contains('RealPlayBlackHoleInstance.cs')) 'the runner freezes the black hole instance source in the probe compile'
# The arena must admit exactly this id as a named instance, so the entry cannot borrow another venue.
$arena=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw
Check ($arena.Contains('public const string BlackHoleInstanceId = "black-hole-base-field";')) 'the fixture arena declares the black hole instance id'
Check ($arena.Contains('string.Equals(instanceId, BlackHoleInstanceId, StringComparison.Ordinal)')) 'the fixture arena admits the black hole instance id'
# The probe must install the observer, observe per frame and dispatch the entry.
$probe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs') -Raw
Check ($probe.Contains('InstallBlackHoleDiagnostics(observation);')) 'the probe installs the black hole observer'
Check ($probe.Contains('ObserveBlackHoleFrame();')) 'the probe observes the black hole per frame'
Check ($probe.Contains('else if (BlackHoleMode) yield return BlackHoleBaseFieldChecks();')) 'the probe dispatches the black hole entry'
# The drive must be a real frame-spanning input machine, never a one-frame pulse.
$blackHole=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBlackHoleInstance.cs') -Raw
$press='blackHolePlayer.forceFireDown = blackHolePulseStage == 1;'
$hold='blackHolePlayer.forceFire = blackHolePulseStage == 2;'
$release='blackHolePlayer.forceFireUp = blackHolePulseStage == 3;'
Check ($blackHole.Contains($press) -and $blackHole.Contains($hold) -and $blackHole.Contains($release)) `
    'the drive writes press/hold/release as separate per-frame stages'
Check ($blackHole.Contains('blackHolePulseFrames >= BlackHoleChargeHoldFrames()')) 'the release waits on the module''s own charge data'
Check ($blackHole.Contains('blackHoleEquipped.IsCharging')) 'the drive reads the engine''s own charging authority'
# The hole must be discovered from the running database, never bound offline.
$component='GetComponent<BlackHoleDoer>()'
Check ($blackHole.Contains('PickupObjectDatabase.Instance.Objects') -and $blackHole.Contains('DiscoverBlackHoleConfig') -and $blackHole.Contains($component)) `
    'the gun and prefab are discovered from the live database by real component'
$code=@($blackHole -split "`n" | Where-Object { -not $_.TrimStart().StartsWith('//') }) -join "`n"
Check (-not $code.Contains('2019954161538826389') -and -not $code.Contains('cdce4335ee9c4f27992ee462a3e446b3') -and -not $code.Contains('"169"')) 'no offline PathID, encounter GUID or pickup id is bound in executable code'
# Every observed behaviour must have a check that can go red when it is absent.
foreach($counter in @('blackHoleCreated','blackHoleCoreObserved','blackHolePullObserved','blackHoleSwallowObserved',
    'blackHoleDamageObserved','blackHoleDistortionObserved','blackHoleRetireObserved','blackHoleLoadCompleteObserved',
    'blackHolePulseCharging','blackHoleChargeArtifacts','blackHoleRowsDropped')){
    Check ($blackHole.Contains($counter)) "the entry publishes and checks $counter"
}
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
$source=Join-Path $Out 'BlackHoleEvidenceCheck.cs'
$exe=Join-Path $Out 'BlackHoleEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayBlackHoleInstance.cs'))
$plainStart=$module.IndexOf('    private static fsData BlackHolePlainJson(')
$plainEnd=$module.IndexOf('    private void WriteBlackHoleEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class BlackHoleEvidenceCheck {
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
        var field=new Dictionary<string,object>{{"ordinal",0},{"worldId",47u},{"coreStarted",true},
            {"radius",15f},{"passRegistered",1},
            {"samplePoints",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"x",1f},{"y",2f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",47},{"instanceId","black-hole-base-field"},{"validated",true},
            {"passDeregistered",1},{"notCovered",new List<string>{"assets"}},{"config",null},
            {"fields",new List<Dictionary<string,object>>{field}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(BlackHolePlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("fields"))return 1;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=47
            || !parsed.AsDictionary["fields"].IsList
            || !parsed.AsDictionary["fields"].AsList[0].AsDictionary["samplePoints"].IsList
            || parsed.AsDictionary["fields"].AsList[0].AsDictionary["samplePoints"].AsList[0].AsDictionary["x"].AsDouble!=1.0
            || parsed.AsDictionary["fields"].AsList[0].AsDictionary["radius"].AsDouble!=15.0
            || parsed.AsDictionary["config"].IsNull==false)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue, a real radius, a nested sample array and a JSON null");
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
