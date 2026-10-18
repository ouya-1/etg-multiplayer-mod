#requires -Version 7.0
# #49 offline: only the wrapper's own rules, the driver's own shape and the evidence serializer
# round-trip. No game, no native acceptance, no offline prefab/entry identity binding.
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
foreach($name in @('test_leadmaiden_wall_reaim_native.ps1','run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq 'test_leadmaiden_wall_reaim_native.ps1'){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/leadmaiden-wall-reaim.json') -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 49 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'leadmaiden-wall-reaim') 'independent instance admission identity'
Check ($record.native_status -ceq 'wired_not_run' -and $record.native_entry.status -ceq 'wired_not_run' -and $record.close_eligible -eq $false) 'honest wired-not-run status and not close eligible'
Check ($record.test_id -ceq 'leadmaiden-wall-reaim' -and $record.projectile_id -ceq 'PRJ-ENEMY-LEADMAIDEN-SPIKE') 'the ticket test id and entry id are the record identity'
Check ($record.native_entry.source_sha256 -ceq 'BC91FAD7EDC41F09E611BD2B2083E908FF4D4108A19B300A33AF1A38757FDB2A') 'the record carries the real decompiled source hash'
Check ($null -eq $record.config_identity -and $null -eq $record.native_entry.entryName -and $null -eq $record.native_entry.prefab) 'no offline entry name, prefab or config identity is bound in the record'
$refused=$false
try{& (Join-Path $PSScriptRoot 'test_leadmaiden_wall_reaim_native.ps1') -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Seconds 15}catch{$refused=$_.Exception.Message -ceq 'Native runner exited 1; inspect original runner.log.'}
Check (-not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'the wrapper refuses before creating output when the product is not a retained product'
# The runner must admit the new instance id through every one of its own gates and freeze its source.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'leadmaiden-wall-reaim'")) 'the runner admits the leadmaiden-wall-reaim instance id'
Check ($runner.Contains('RealPlayLeadMaidenInstance.cs')) 'the runner freezes the leadmaiden instance source in the probe compile'
Check ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlayLeadMaidenInstance.cs')).Hash.Length -eq 64) 'the leadmaiden driver source is a real file on disk'
# The arena must admit exactly this id as a named instance, so the entry cannot borrow another venue.
$arena=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw
Check ($arena.Contains('public const string LeadMaidenInstanceId = "leadmaiden-wall-reaim";')) 'the fixture arena declares the leadmaiden instance id'
Check ($arena.Contains('new Admission(LeadMaidenInstanceId, Default),')) 'the fixture arena admits the leadmaiden instance id on the default layout'
# The probe must install the observer, observe per frame and dispatch the entry.
$probe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs') -Raw
Check ($probe.Contains('InstallLeadMaidenDiagnostics(observation);')) 'the probe installs the leadmaiden observer'
Check ($probe.Contains('if (LeadMaidenMode) ObserveLeadMaidenFrame();')) 'the probe observes the leadmaiden per frame'
Check ($probe.Contains('else if (LeadMaidenMode) yield return LeadMaidenChecks();')) 'the probe dispatches the leadmaiden entry'
# The driver must run the ORIGINAL script and must never construct its bullet or call Fire itself.
$driver=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayLeadMaidenInstance.cs') -Raw
Check ($driver.Contains('new BulletScriptSelector { scriptTypeName = typeof(LeadMaidenSustain1).AssemblyQualifiedName }')) `
    'the drive instantiates the original LeadMaidenSustain1 selector'
Check (-not ($driver -split "`n" | Where-Object { -not $_.TrimStart().StartsWith('//') } | Where-Object { $_ -match 'new\s+LeadMaidenSustain1\.SpikeBullet' }).Count) `
    'the driver never constructs a SpikeBullet itself'
Check (-not ($driver -split "`n" | Where-Object { -not $_.TrimStart().StartsWith('//') } | Where-Object { $_ -match '\.Fire\s*\(' }).Count) `
    'the driver never calls Fire itself'
# The bank must be discovered from the live database, never bound offline.
Check ($driver.Contains('EnemyDatabase.Instance.Entries') -and $driver.Contains('DiscoverLeadMaidenBank') -and
    $driver.Contains('entry.GetPrefab<AIActor>()')) 'the actor and its bank are discovered from the live database'
# Executable code only: a historical note about the wrong stem may still be written in a comment.
$code=@($driver -split "`n" | Where-Object { -not $_.TrimStart().StartsWith('//') }) -join "`n"
# The entry stem is the ENEMY's own name, which is NOT the script class name. The first native run
# (build/native49a) failed as FAIL_HARNESS on the script-class stem 'LeadMaidenSustain' with 257 live
# EnemyDatabase entries scanned and zero matches; the enemy prefab is LeadMaiden
# (Assets/Data/Enemies/LeadMaiden.prefab, guid cd4a4b7f612a4ba9a720b9f97c52f38c). The stem must still be
# a single named constant, the discovery must still run off the live database, and the exact-name
# preference must still be what picks the entry -- never a hand-written GUID.
Check ($code.Contains('LeadMaidenEntryStem') -and $code.Contains('LeadMaidenEnemyStem = "LeadMaiden"') -and
    -not $code.Contains('typeof(LeadMaidenSustain1).Name')) `
    'the entry stem is the enemy entry name, not the script class stem'
Check ($code.Contains('String.Equals(entry.name, leadMaidenEntryStem, StringComparison.OrdinalIgnoreCase)')) `
    'the discovered entry is preferred by an exact name match, not by a prefix guess'
Check (-not $code.Contains('"da797878d215453abba824ff902e21b4"') -and -not $code.Contains('GetOrLoadByGuid')) `
    'no offline GUID is bound in executable code'
# Every behaviour this ticket names must have its own counter or field the wrapper can read.
foreach($counter in @('LeadMaidenHitNormalField','LeadMaidenFireTickField','leadMaidenPathComplete',
    'leadMaidenNotWallStopped','leadMaidenMotionBudgetSkipped','leadMaidenRemoteIdCapDroppedIds','leadMaidenUncoveredGroups',
    'LeadMaidenTurnTicks','LeadMaidenReaimTicks','LeadMaidenRelaunchMinimumSpeed','LeadMaidenRelaunchMaximumSpeed',
    'LeadMaidenPostRelaunchWait','LeadMaidenTargetJitter','LeadMaidenDelta','LeadMaidenWavePhaseStep')){
    Check ($driver.Contains($counter)) "the entry publishes and checks $counter"
}
# The wall stop must be read where the original really runs it, not inferred from a later absence of motion.
Check ($driver.Contains('typeof(LeadMaidenSustain1.SpikeBullet), "OnCollision"')) `
    'the driver observes the original''s own OnCollision'
Check ($driver.Contains('AccessTools.Field(typeof(LeadMaidenSustain1.SpikeBullet), "m_hitNormal")') -and
    $driver.Contains('AccessTools.Field(typeof(LeadMaidenSustain1.SpikeBullet), "m_fireTick")')) `
    'the driver reads the original''s own private m_hitNormal and m_fireTick off the live bullet'
# The per-tick series is a Motion-axis measurement, so the Performance axis must produce none of it.
Check ($driver.Contains('if (!p.leadMaidenMotion || !record.sampled) return;') -and
    $driver.Contains('if (leadMaidenMotion)')) 'the per-tick series is gated on the Motion axis'
# The worktree's parent is not the game install, so the real managed assemblies are located by walking up
# from the project until a sibling EtG_Data/Managed is found on the main checkout.
$game=Split-Path $project -Parent
$managed=Join-Path $game 'EtG_Data/Managed'
if(-not(Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))){
    $probeRoot=[IO.DirectoryInfo]::new($project)
    while($null -ne $probeRoot -and -not(Test-Path -LiteralPath (Join-Path $probeRoot.FullName 'EtG_Data/Managed/Assembly-CSharp.dll'))){$probeRoot=$probeRoot.Parent}
    if($null -eq $probeRoot){throw 'Could not locate the real game managed assemblies for the offline evidence harness.'}
    $managed=Join-Path $probeRoot.FullName 'EtG_Data/Managed'
}
# The serializer this driver really calls is the shared ChancebulonPlainJson, so that is the one the
# offline harness has to compile and exercise -- a private copy in this file would test nothing.
$source=Join-Path $Out 'LeadMaidenEvidenceCheck.cs'
$exe=Join-Path $Out 'LeadMaidenEvidenceCheck.exe'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayChancebulonInstance.cs'))
$plainStart=$module.IndexOf('    private static fsData ChancebulonPlainJson(')
$plainEnd=$module.IndexOf('    private void WriteChancebulonMouthEvidence()', $plainStart)
if($plainStart -lt 0 -or $plainEnd -lt $plainStart){throw 'Plain evidence serializer method not found.'}
$plainMethod=$module.Substring($plainStart,$plainEnd-$plainStart)
Check ($driver.Contains('ChancebulonPlainJson(data)')) 'the leadmaiden driver serializes through the shared plain-JSON method under test'
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using FullSerializer;
internal static class LeadMaidenEvidenceCheck {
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
        var bullet=new Dictionary<string,object>{{"wave",2},{"ordinal",11},{"worldId",49u},
            {"wallStopped",true},{"hitNormal",90f},{"relaunchSpeed",7.5f},
            {"motionRows",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"tick",31},{"direction",271f}}}}};
        var evidence=new Dictionary<string,object>{{"issue",49},{"instanceId","leadmaiden-wall-reaim"},{"validated",true},
            {"pathComplete",3},{"notWallStopped",1},{"uncoveredItems",new List<string>{"x"}},{"prefab",null},
            {"rounds",new List<Dictionary<string,object>>{new Dictionary<string,object>{{"round",0},{"bullets",new List<Dictionary<string,object>>{bullet}}}}}};
        fsData data; fsResult result=new fsSerializer().TrySerialize(evidence,out data);
        if(result.Failed)throw new Exception(result.FormattedMessages);
        string json=fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data));
        Console.WriteLine(json);
        fsData parsed=fsJsonParser.Parse(json);
        if(!parsed.IsDictionary||!parsed.AsDictionary.ContainsKey("issue")||!parsed.AsDictionary.ContainsKey("rounds"))return 1;
        var round=parsed.AsDictionary["rounds"].AsList[0].AsDictionary;
        var row=round["bullets"].AsList[0].AsDictionary;
        if(!parsed.AsDictionary["issue"].IsInt64 || parsed.AsDictionary["issue"].AsInt64!=49
            || parsed.AsDictionary["rounds"].AsList[0].AsDictionary["round"].AsInt64!=0
            || !row["wallStopped"].IsBool || row["wallStopped"].AsBool!=true
            || row["relaunchSpeed"].AsDouble!=7.5
            || row["hitNormal"].AsDouble!=90.0
            || !row["motionRows"].IsList
            || row["motionRows"].AsList[0].AsDictionary["direction"].AsDouble!=271.0
            || parsed.AsDictionary["prefab"].IsNull==false)return 2;
        Console.WriteLine("PASS actual extracted plain-JSON serializer preserves scalar issue, a real float, a nested rounds/bullets/motionRows array and a JSON null");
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
