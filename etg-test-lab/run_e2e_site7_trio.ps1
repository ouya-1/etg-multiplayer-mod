[CmdletBinding()]
param([ValidateSet('normal','grace','timeout_rebind','source_gen','fairness','all')][string]$Case='normal',
 [ValidateSet('headless','desktop')][string]$Mode='headless',[string]$CandidateDll,[string]$OutDir,
 [ValidateRange(30,900)][int]$TimeoutSec=150,[string]$GameRoot=(Join-Path "${env:ProgramFiles(x86)}" 'Steam\steamapps\common\Enter the Gungeon'),
 [switch]$BuildOnly)
$ErrorActionPreference='Stop'
$labRoot=$PSScriptRoot
$modRoot=Split-Path $labRoot -Parent
$gameRoot=[IO.Path]::GetFullPath($GameRoot)
$managed=Join-Path $gameRoot 'EtG_Data\Managed'
$bepCore=Join-Path $gameRoot 'BepInEx\core'
$csc='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!$CandidateDll) {$CandidateDll=Join-Path $gameRoot 'multiplayer_mod\build\EtgMultiplayerMod.dll'}
$CandidateDll=[IO.Path]::GetFullPath($CandidateDll)
function Assert-LocalPath([string]$Path) {
    if ($Path -notmatch '^[a-z]:\\' -or $Path.Substring(2).Contains(':') -or $Path -match '(?i)\\(\.codex|userdata|remote|steamcloud)(\\|$)') {
        throw "Forbidden lab path: $Path"
    }
    for ($p = $Path; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -Force -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point not permitted: $p"
        }
    }
}

Assert-LocalPath $CandidateDll
Assert-LocalPath $gameRoot
$tempBase=[IO.Path]::GetFullPath($env:TEMP)
Assert-LocalPath $tempBase
if($tempBase -match '\\(Steam|steamapps)(\\|$)'){throw 'TEMP must be isolated'}
if($Case -eq 'all' -and !$BuildOnly) {
    $sum=0
    foreach($c in 'normal','grace','timeout_rebind','source_gen','fairness'){
        $a=@('-NoProfile','-File',$PSCommandPath,'-Case',$c,'-Mode',$Mode,'-GameRoot',$gameRoot,'-CandidateDll',$CandidateDll,'-TimeoutSec',$TimeoutSec)
        if($OutDir){$a+=@('-OutDir',($OutDir+'-'+$c))}
        & pwsh @a
        $code=$LASTEXITCODE; if($code -gt $sum){$sum=$code}
    };exit $sum
}
$runId=[guid]::NewGuid().ToString('N')
$tempRun=Join-Path $tempBase "etg-test-lab-$runId"
$runnerError=$null;$lock=$null;$owners=@{};$proxies=@{};$rts=@{};$saved=@{}
try {
if(!$BuildOnly){
    $lockPath=Join-Path $tempBase 'etg-test-lab.lock'; Assert-LocalPath $lockPath
    $lock=[IO.FileStream]::new($lockPath,'OpenOrCreate','ReadWrite','None',4096,'DeleteOnClose')
    if([Diagnostics.Process]::GetProcessesByName('EtG').Length){throw 'EtG already running; no processes started'}
    if(!$OutDir){$OutDir=Join-Path $labRoot "runs\trio_$runId"}
    $OutDir=[IO.Path]::GetFullPath($OutDir); Assert-LocalPath $OutDir
    if((Split-Path $OutDir -Parent) -ne (Join-Path $labRoot 'runs') -or (Test-Path -LiteralPath $OutDir)){throw 'Require fresh child of etg-test-lab\runs'}
    $null=New-Item -ItemType Directory -Path $OutDir
}
$null=New-Item -ItemType Directory -Path $tempRun
$binDir=Join-Path $tempRun 'bin';$null=New-Item -ItemType Directory -Path $binDir
$snapshot=Join-Path $binDir 'EtgMultiplayerMod.dll'
Copy-Item -LiteralPath $CandidateDll -Destination $snapshot
$sha=(Get-FileHash $snapshot).Hash
function Compile-ModPlugin([string[]]$CsPaths, [string]$OutDll, [bool]$RefMod) {
    $argsList = @(
        '/warnaserror+','/nologo','/noconfig','/nostdlib+','/utf8output','/langversion:5','/debug-','/target:library',
        "/out:$OutDll",
        "/r:$managed\mscorlib.dll","/r:$managed\System.dll","/r:$managed\System.Core.dll",
        "/r:$managed\UnityEngine.dll","/r:$managed\UnityEngine.CoreModule.dll",
        "/r:$managed\UnityEngine.ScreenCaptureModule.dll","/r:$managed\UnityEngine.ImageConversionModule.dll",
        "/r:$managed\Assembly-CSharp.dll","/r:$managed\Assembly-CSharp-firstpass.dll",
        "/r:$bepCore\BepInEx.dll","/r:$bepCore\0Harmony.dll"
    )
    if ($RefMod) { $argsList += "/r:$snapshot" }
    $argsList += $CsPaths
    & $csc @argsList
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $($CsPaths -join ', ')" }
}

$bgDll      = Join-Path $binDir 'ProbeBackgroundDesktop.dll'
$patcherDll = Join-Path $binDir 'ProbeSaveIsolationPatcher.dll'
$driverDll  = Join-Path $binDir 'DriverPlugin.dll'
$probeDll   = Join-Path $binDir 'RuntimeDiffProbe.dll'

& $csc /nologo /utf8output /langversion:5 /target:library "/out:$bgDll" (Join-Path $modRoot 'etg-test-lab\probes\ProbeBackgroundDesktop.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeBackgroundDesktop failed' }

& $csc /nologo /noconfig /nostdlib+ /utf8output /langversion:5 /debug- /target:library `
    "/out:$patcherDll" `
    "/r:$managed\mscorlib.dll" "/r:$managed\System.dll" "/r:$managed\System.Core.dll" `
    "/r:$bepCore\Mono.Cecil.dll" `
    (Join-Path $modRoot 'etg-test-lab\probes\ProbeSaveIsolationPatcher.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeSaveIsolationPatcher failed' }

$driverSources = @(Get-ChildItem -LiteralPath (Join-Path $labRoot 'runner') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$probeSources = foreach ($source in 'CheeseGoopProbe.cs','ChestVolleyProbe.cs','PerfOutlineProbe.cs','GunNoSpriteWitness.cs','RuntimeDiffProbe.cs') {
    Join-Path $labRoot "probes\$source"
}
Compile-ModPlugin $driverSources $driverDll $true
Compile-ModPlugin $probeSources $probeDll $false


Add-Type -Path @((Join-Path $labRoot 'support\R1FaultEngine.cs'),(Join-Path $modRoot 'tools\R1UdpFaultProxy.cs'))
function New-TrioFaultPlan([string]$instance,[string]$scenario) {
 $p=[R1FaultPlan]::new();$p.scope='datagram';$p.protocol=0
 $p.outageRole=switch($instance){'A'{'B'} 'B'{'C'} default{throw "Invalid proxy target: $instance"}}
 if($scenario -eq 'fairness' -and $instance -eq 'B'){$p.latencyMs=200}
 $p.Validate();return $p
}
function Start-TrioFaultIfReady([string]$scenario,[bool]$played,[bool]$loading,$links) {
 if(!$played){return $false}
 switch($scenario){
  'timeout_rebind' {$links.B.Arm('timeout_rebind',$true);$links.B.Outage(11000)}
  'source_gen' {$links.A.Arm('source_gen',$true);$links.A.Outage(1500)}
  'fairness' {$links.B.Arm('fairness',$true)}
  'grace' {if(!$loading){return $false};$links.B.Arm('grace',$true);$links.B.Outage(9500)}
  default {return $false}
 }
 # Reaching here means both required calls returned without an exception.
 return $true
}
if($BuildOnly){
 $mock=[pscustomobject]@{armed=0;ms=0}
 $mock|Add-Member ScriptMethod Arm {param($stage,$on) $this.armed++}
 $mock|Add-Member ScriptMethod Outage {param($ms) $this.ms=$ms}
 $m=@{B=$mock}
 if((Start-TrioFaultIfReady 'grace' $true $false $m) -or $mock.armed -or $mock.ms){throw 'Premature grace latch'}
 if(!(Start-TrioFaultIfReady 'grace' $true $true $m) -or $mock.armed -ne 1 -or $mock.ms -ne 9500){throw 'Missed grace outage'}
 foreach($ex in @(@('A','B','C',1500),@('B','C','B',9500),@('B','C','B',11000))){
  $p=New-TrioFaultPlan $ex[0] 'normal'
  if($p.outageRole -ne $ex[1]){throw 'Trio proxy target mapping'}
  $s=[R1FaultScheduler]::new($p,42);$s.Arm('trio-outage-test',$true,0);$s.Outage($ex[3],0)
  $s.Accept([byte[]](1),$ex[1],'c2h',1);$s.Accept([byte[]](2),$ex[2],'c2h',1)
  $s.Accept([byte[]](3),$ex[1],'h2c',$ex[3])
  if($s.Drops -ne 1 -or $s.PendingCount -ne 2){throw 'Trio scheduler outage isolation/recovery failed'}
 }
 if((New-TrioFaultPlan 'B' 'fairness').latencyMs -ne 200 -or (New-TrioFaultPlan 'A' 'fairness').latencyMs -ne 0){throw 'Fairness latency target'}
 Write-Output 'TRIO_PROXY_MAP_OK A->B B->C; 1500/9500/11000ms drop/other-pass/recovery; no sockets'
 Write-Output "BUILD_OK driver/probe warning-as-error; candidate=$sha";return}
Add-Type -Path $bgDll
function New-RoleRuntime([string]$RoleName) {
    $rt   = Join-Path $tempRun $RoleName
    $bep  = Join-Path $rt 'BepInEx'
    $save = Join-Path $rt 'save'
    $null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config", $save, "$rt\save-legacy" -Force
    Copy-Item "$bepCore" "$bep\core" -Recurse -Force
    Copy-Item -LiteralPath $snapshot -Destination "$bep\plugins\EtgMultiplayerMod.dll" -Force
    Copy-Item $driverDll "$bep\plugins\DriverPlugin.dll" -Force
    Copy-Item $probeDll "$bep\plugins\RuntimeDiffProbe.dll" -Force
    Copy-Item $patcherDll "$bep\patchers\ProbeSaveIsolationPatcher.dll" -Force
    [IO.File]::WriteAllText((Join-Path $rt 'generation-probe-owned.txt'), $tempRun)
    return @{
        Rt = $rt; Bep = $bep; Save = $save;
        Events = (Join-Path $rt 'events.ndjson');
        State  = (Join-Path $rt 'driver-state.json');
        UnityLog = (Join-Path $rt 'unity.log');
        BepLog = (Join-Path $bep 'LogOutput.log')
    }
}


[IO.File]::WriteAllText((Join-Path $tempRun 'lab-owned.txt'),$tempRun)
$names=@('Host','A','B')
$ids=@{}; $link=@{}
$modeFlags=if($Mode -eq 'headless'){'-batchmode -nographics'}else{'-windowed -screen-width 640 -screen-height 480 -screen-fullscreen 0'}
foreach($k in 'ETG_LAB_ROLE','ETG_LAB_SCENARIO','ETG_LAB_RUN_ID','ETG_LAB_SEED','ETG_LAB_TIMEOUT_SEC','ETG_LAB_TRIO_INSTANCE','ETG_LAB_TRIO_GEN','ETG_LAB_TRIO_CASE','ETG_LAB_OUT_DIR','ETG_LAB_EVENTS_FILE','ETG_LAB_DRIVER_STATE_FILE','ETG_LAB_SYNC_DIAG','ETGM_AUDIO_TRACE','ETG_LAB_SWEEP_IDS'){$saved[$k]=[Environment]::GetEnvironmentVariable($k)}
$env:ETG_LAB_SWEEP_IDS='92,38';$env:ETG_LAB_SYNC_DIAG='1';$env:ETGM_AUDIO_TRACE='1';$env:ETG_LAB_SCENARIO='site7_trio';$env:ETG_LAB_RUN_ID=$runId;$env:ETG_LAB_TRIO_CASE=$Case
$env:ETG_LAB_TIMEOUT_SEC="$TimeoutSec";$env:ETG_LAB_SEED='892748981'
function Start-TrioInstance([string]$n,[int]$gen) {
 $label=if($gen -eq 1){"$n-1"}else{"${n}_gen$gen"}
 $i=[array]::IndexOf($names,$n);$ids[$label]=[guid]::NewGuid().ToString('N');$port=28101+$i
 $rt=New-RoleRuntime $label;$rts[$label]=$rt
 $env:ETG_LAB_ROLE=if($i){'client'}else{'host'};$env:ETG_LAB_TRIO_INSTANCE=$n;$env:ETG_LAB_TRIO_GEN="$gen"
 $env:ETG_LAB_OUT_DIR=$rt.Rt;$env:ETG_LAB_EVENTS_FILE=$rt.Events;$env:ETG_LAB_DRIVER_STATE_FILE=$rt.State
 $connection='-etgm-autohost'
 if($i){
  $plan=New-TrioFaultPlan $n $Case;$pn=$plan.outageRole
  $proxy=[R1UdpFaultProxy]::new($pn,0,0,28101,$port,$plan,438270,(Join-Path $OutDir ('links-'+$label)),$false)
  $proxies[$n]=$proxy;$link[$label]=$proxy.ListenPort;$connection="-etgm-connect 127.0.0.1:$($proxy.ListenPort)"
 }
 $argsLine="$modeFlags --doorstop-enable true --doorstop-target `"$($rt.Bep)\core\BepInEx.Preloader.dll`" -etgm-probe-save-dir `"$($rt.Save)`" -etgm-listen $port $connection -etgm-client-id $($ids[$label]) -logFile `"$($rt.UnityLog)`""
 if(!$i -and [Diagnostics.Process]::GetProcessesByName('EtG').Length){throw 'Another EtG started during setup'}
 $owners[$label]=[ProbeBackgroundDesktop]::Start((Join-Path $gameRoot 'EtG.exe'),$argsLine,$gameRoot)
 if(!$i){
  $end=[DateTime]::UtcNow.AddSeconds(75)
  do {Start-Sleep -Milliseconds 200
   if($owners['Host-1'].Process.HasExited -or [DateTime]::UtcNow -gt $end){throw 'Host readiness timeout'}
  }until((Test-Path $rt.State) -and (Get-Content $rt.State -Raw|ConvertFrom-Json).stage -eq 'host_ready' -and (Test-Path $rt.BepLog) -and (Get-Content $rt.BepLog -Raw).Contains('link=Listening'))
 }
}
foreach($n in $names){Start-TrioInstance $n 1}
$restart=$null;$second=$false
$deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSec+20)
$muted=$false
do {
 if([DateTime]::UtcNow -gt $deadline){throw 'Trio timeout'}
 if(!$muted){
  $muted=Start-TrioFaultIfReady $Case (Test-Path (Join-Path $tempRun 'B-played')) (Test-Path (Join-Path $tempRun 'Host-B-loading')) $proxies
 }
 if($Case -eq 'timeout_rebind' -and (Test-Path (Join-Path $tempRun 'Host-B-retired'))){$restart='B'}
 if($Case -eq 'source_gen' -and (Test-Path (Join-Path $tempRun 'A-second-fired'))){$restart='A'}
 if($restart -and !$second){
   $old=$owners[($restart+'-1')]
   [IO.File]::WriteAllText((Join-Path $tempRun ($restart+'-please-seal')),'seal')
   if($old.Process.HasExited){
     if(!(Test-Path (Join-Path $tempRun ($restart+'-gen1-sealed')))){throw 'Missing original generation seal'}
     $proxies[$restart].Dispose();$proxies.Remove($restart)
     Start-TrioInstance $restart 2;$second=$true
   }
 }
 if($Case -eq 'fairness' -and (Test-Path (Join-Path $tempRun 'A-pressure-end'))){$proxies.B.Quiesce()}
 Start-Sleep -Milliseconds 100
}while(@($owners.Values|Where-Object {!$_.Process.HasExited}).Count)
foreach($o in $owners.Values){if($o.Process.ExitCode){throw "Role exit=$($o.Process.ExitCode)"}}
} catch {
 $runnerError=$_.Exception.Message
 throw
} finally {
 foreach($o in $owners.Values){$o.Dispose()}
 foreach($proxy in $proxies.Values){$proxy.Dispose()}
 try {
 if($rts.Count){
  foreach($n in $rts.Keys){$rt=$rts[$n];foreach($k in 'Events','State','BepLog','UnityLog'){if(Test-Path $rt[$k]){Copy-Item $rt[$k] (Join-Path $OutDir "$n.$k")}};if(Test-Path ($rt.Events+'.site7_summary.ndjson')){Copy-Item ($rt.Events+'.site7_summary.ndjson') (Join-Path $OutDir "$n.site7_summary.ndjson")}}
  @{run=$runId;case=$Case;candidateSHA256=$sha;ids=$ids;links=$link;runnerError=$runnerError}|ConvertTo-Json|Set-Content (Join-Path $OutDir 'trio.json')
 }
 } finally {
 foreach($k in $saved.Keys){[Environment]::SetEnvironmentVariable($k,$saved[$k])}
 if(Test-Path $tempRun){Assert-LocalPath $tempRun;Remove-Item -LiteralPath $tempRun -Recurse -Force}
 if($lock){$lock.Dispose()}
 }
}
& python -B (Join-Path $labRoot 'sweep\analyze_site7_trio.py') $OutDir
exit $LASTEXITCODE
