param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [ValidateSet('all','cold','contents','claimed','presentation','variants','terminal','rat')][string]$Case = 'all',
    [ValidateSet('none','all','cold-db','empty-frozen','ground-replay','ever-acquired-lost','rat-lost','rat-flags-lost','resume-lost','variant-reroll','terminal-lost')][string]$Mutation = 'none',
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 without profile is required.' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$gameRoot = (Resolve-Path -LiteralPath $GameDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\','/')
$output = Join-Path $tempRoot ('etgm-winchester-chest-run-' + [guid]::NewGuid().ToString('N'))
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $output
if (Test-Path -LiteralPath $output) { throw 'Fresh output directory required.' }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($types.Count -ne 1) { throw "Class not unique: $ClassName" }
    foreach ($name in $Names) {
        $found = @($types[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($found.Count -ne 1) { throw "Member not unique: $ClassName.$name" }
        $found[0].ToString()
    }
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation anchor not unique: $Before" }
    return $Text.Replace($Before, $After)
}
$scratch = [Collections.Generic.List[string]]::new()
$ownedProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status='NOT_RUN'; sourceDirectory=$sourceRoot; sourceRevision='WORKTREE'; sourceHead=(& git -C $sourceRoot rev-parse HEAD)
    testDirectory=$PSScriptRoot; outputDirectory=$output; compileOnly=[bool]$CompileOnly; case=$Case; mutation=$Mutation
    runs=@(); cleanup='NOT_RUN'; nativeUnity=$false; window='NOT_USED'
    boundaries=@(
        'Complete current WinchesterChestRecovery partial; real Capture/Write/Read/Restore and pickup capture/codec/apply methods.'
        'Actual shared personal chest spawn/spew/Rat replacement methods, source lookup and Harmony transpilers; native Rat HandleGrabby, Gun.Pickup and Chest.PresentItem bodies are extracted unchanged.'
        'Unity object destruction/clone/component registry, loot selection/spawn, chest initialization and SpewContentsOntoGround, animation lookup, collision occupancy and inventory clone are explicit executable models.'
        'Chest Initialize/BecomeRainbowChest test real Harmony rewrites on modeled call sites, not native chest initialization. Sprite IDs/collision data are observations, not Unity pixels or physics.'
        'Rat yields are advanced to completion; PresentItem and ResumeNpcWinchesterGame use synchronous-first-yield/nested iterator scheduling. Real-time waits, navigation, VFX geometry and Unity frames are not tested.'
        'The real ResumeNpcWinchesterGame receives Finished inputs; its FSM installation is an explicit boundary and Waiting/Reward branches throw if reached. Payment/target/shot tests and full journal/legacy schemas belong to separate runners.'
        'Gun.Pickup runs its actual native body; AddGunToInventory models inventory cloning, and Unity Destroy models dead-object null semantics. Native inventory internals are not exercised.'
        'Partially spewed prefix is synthetic codec input; native SpewContentsOntoGround runs synchronously and atomically. That case is not evidence of a reachable mid-spew native checkpoint.'
        'No installed game, Unity, Steam, network, personal save, deployment or release is executed. Mutations apply only to fresh generated test copies.'
    )
}
function Write-Scratch([string]$Name,[string]$Text) {
    $path=Join-Path $output $Name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path,$Text,[Text.UTF8Encoding]::new($false))
    return $path
}
$failure=$null
Write-Output "WINCHESTER_CHEST_OUTPUT=$output"
$null=New-Item -ItemType Directory -Path $output
$owner=(Get-Acl -LiteralPath $output).Owner
try {
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $coreDirectory=Join-Path $gameRoot 'BepInEx/core'
    foreach ($dependency in @('0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll')) {
        $path=Join-Path $output $dependency; $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $coreDirectory $dependency) -Destination $path
    }
    foreach ($file in @('NpcWinchesterChestFixture.cs','NpcWinchesterChestTests.cs')) {
        $null=Write-Scratch $file ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $file)))
    }
    $chestText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerNpcWinchesterChestRecovery.cs'))
    $personalText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerNpcPersonalRewards.cs'))
    $pickupText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerPickupState.cs'))
    $jailText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerNpcJailKey.cs'))
    $gameText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerNpcWinchesterRecovery.cs'))
    $shotText=[IO.File]::ReadAllText((Join-Path $sourceRoot 'src/EtgMultiplayerNpcWinchesterShotsRecovery.cs'))
    $personalNames=@('npcPersonalSpawnPlayer','npcPersonalSpawnOwner','NpcPersonalNativeRoom',
        'NpcPersonalRewardSiteTranspiler','NpcPersonalCloneTranspiler','NpcPersonalRewardSpawned',
        'NpcPersonalServicePlayer','NpcDodgerSpawnChest','NpcPersonalChestSpewLoot','NpcPersonalRatSpawnItem',
        'NpcPersonalSource','IsNpcPersonalReward','NpcPersonalChestTemplate')
    $pickupNames=@('MaxPickupStateBytes','PickupStateMinimum','PassivePickedThisRun','ActivePickedThisRun',
        'PickupState','EquipmentKind','CapturePickupState','CapturePickupStateCore','EncodePickupState',
        'DecodePickupState','ReconstructMergedVolley','ApplyPickupState')
    $imports='using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Text; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using HarmonyLib; using Dungeonator; using HutongGames.PlayMaker.Actions; using Object = UnityEngine.Object;'
    $native=@($imports,'namespace HutongGames.PlayMaker.Actions { public partial class ThievingRatGrabby {')
    $native+=Members ([IO.File]::ReadAllText((Join-Path $nativeRoot 'HutongGames.PlayMaker.Actions/ThievingRatGrabby.cs'))) 'ThievingRatGrabby' @(
        'TargetObject','notePrefab','m_lastPosition','m_talkDoer','m_grabby','HandleGrabby')
    $native+='}} public partial class Gun {'
    $native+=Members ([IO.File]::ReadAllText((Join-Path $nativeRoot 'Gun.cs'))) 'Gun' @('Pickup')
    $native+='} public partial class Chest {'
    $native+=Members ([IO.File]::ReadAllText((Join-Path $nativeRoot 'Chest.cs'))) 'Chest' @('PresentItem')
    $native+='}'
    $null=Write-Scratch 'NativeSelected.cs' ($native -join "`n")
    $report.productInputs=@('src/EtgMultiplayerNpcWinchesterChestRecovery.cs','src/EtgMultiplayerNpcPersonalRewards.cs','src/EtgMultiplayerPickupState.cs','src/EtgMultiplayerNpcJailKey.cs','src/EtgMultiplayerNpcWinchesterRecovery.cs (NpcWinchesterPhase/ResumeNpcWinchesterGame)')
    $variants=@('none')
    if ($Mutation -eq 'all') { $variants+=@('cold-db','empty-frozen','ground-replay','ever-acquired-lost','rat-lost','rat-flags-lost','resume-lost','variant-reroll','terminal-lost') }
    elseif ($Mutation -ne 'none') { $variants+=@($Mutation) }
    foreach ($variant in $variants) {
        $changedChest=$chestText; $changedPersonal=$personalText; $selectedCase=$Case; $expected=''
        switch ($variant) {
            'cold-db' {
                $changedChest=Replace-Once $changedChest 'saved.contentIds.Add(id);' 'PickupObjectDatabase.GetById(id); saved.contentIds.Add(id);'
                $selectedCase='cold'; $expected='cold-decode-no-db'
            }
            'empty-frozen' {
                $changedChest=Replace-Once $changedChest '|| runtime.contentIds.Count == 0' ''
                $selectedCase='contents'; $expected='empty-content-can-roll'
            }
            'ground-replay' {
                $changedChest=Replace-Once $changedChest 'live.resumePresentation = saved.presenting;' 'live.resumePresentation = saved.open;'
                $selectedCase='claimed'; $expected='claimed-original-not-restored'
            }
            'ever-acquired-lost' {
                $changedChest=Replace-Once $changedChest 'if (pickup == null) continue;' 'if (pickup == null || pickup is Gun && ((Gun)pickup).HasEverBeenAcquiredByPlayer) continue;'
                $selectedCase='claimed'; $expected='ever-acquired-ground-retained'
            }
            'rat-lost' {
                $changedPersonal=Replace-Once $changedPersonal 'tracked.pickup = spawned.GetComponentInChildren<PickupObject>();' 'tracked.pickup = action.TargetObject;'
                $selectedCase='rat'; $expected='rat-replacement-captured'
            }
            'rat-flags-lost' {
                $changedChest=Replace-Once $changedChest 'item.pickup.IgnoredByRat = item.ignoredByRat;' 'item.pickup.IgnoredByRat = false;'
                $selectedCase='rat'; $expected='rat-flags-restored'
            }
            'resume-lost' {
                $changedChest=Replace-Once $changedChest 'live.resumePresentation = saved.presenting;' 'live.resumePresentation = false;'
                $selectedCase='presentation'; $expected='presentation-eventual-single-loot'
            }
            'variant-reroll' {
                $changedChest=Replace-Once $changedChest '? 1f : UnityEngine.Random.value;' '? UnityEngine.Random.value : UnityEngine.Random.value;'
                $selectedCase='variants'; $expected='variant-no-random-reroll'
            }
            'terminal-lost' {
                $changedChest=Replace-Once $changedChest 'chest.sprite.SetSprite(clip.frames[clip.frames.Length - 1].spriteId);' ''
                $selectedCase='terminal'; $expected='terminal-final-sprite'
            }
        }
        $null=Write-Scratch "$variant-ChestProduct.cs" $changedChest
        $shared=@($imports,'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
        $shared+=Members $changedPersonal 'EtgMultiplayerPlugin' $personalNames
        $shared+=Members $pickupText 'EtgMultiplayerPlugin' $pickupNames
        $shared+=Members $jailText 'EtgMultiplayerPlugin' @('NpcJailKeyId')
        $shared+=Members $gameText 'EtgMultiplayerPlugin' @('NpcWinchesterPhase','ResumeNpcWinchesterGame')
        $shared+=Members $shotText 'EtgMultiplayerPlugin' @('ResumeNpcWinchesterShots')
        $shotTree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shotText)
        $shotClass=@($shotTree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NpcWinchesterShot'
        })
        if ($shotClass.Count -ne 1) { throw 'NpcWinchesterShot type is not unique.' }
        $shared+=$shotClass[0].ToString()
        $shared+='}}'
        $null=Write-Scratch "$variant-SharedProduct.cs" ($shared -join "`n")
        $exe=Join-Path $output "$variant-ChestTests.exe"; $scratch.Add($exe)
        $sources=@("$variant-ChestProduct.cs","$variant-SharedProduct.cs",'NativeSelected.cs','NpcWinchesterChestFixture.cs','NpcWinchesterChestTests.cs')
        $arguments=@('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize-',
            '/r:System.dll','/r:System.Core.dll',('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),('/out:"{0}"' -f $exe)) +
            @($sources | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
        $compile=Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $output "$variant-compile.log") -RedirectStandardError (Join-Path $output "$variant-compile.err.log")
        $ownedProcesses.Add($compile); $compile.WaitForExit()
        $compileLog=Get-Content -LiteralPath (Join-Path $output "$variant-compile.log") -Raw
        $run=[ordered]@{ mutation=$variant; case=$selectedCase; compileExit=$compile.ExitCode; testExit=$null
            compilerErrors=[regex]::Matches($compileLog,'\berror CS\d+').Count
            compilerWarnings=[regex]::Matches($compileLog,'\bwarning CS\d+').Count; status='COMPILE_FAILED'; expectedFailure=$expected }
        $report.runs+=,$run
        if ($compile.ExitCode -ne 0) { Write-Output $compileLog; throw "Fixture compile failed ($variant)." }
        if ($CompileOnly) { $run.status='COMPILED'; continue }
        $test=Start-Process -FilePath $exe -ArgumentList $selectedCase -WorkingDirectory $output -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $output "$variant-run.log") -RedirectStandardError (Join-Path $output "$variant-run.err.log")
        $ownedProcesses.Add($test); $test.WaitForExit(); $run.testExit=$test.ExitCode
        $log=Get-Content -LiteralPath (Join-Path $output "$variant-run.log") -Raw
        Write-Output $log
        $summary=[regex]::Match($log,'(?m)^WINCHESTER-CHEST cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
        if (!$summary.Success) { $run.status='ERROR'; throw "Missing summary ($variant)." }
        $run.cases=[int]$summary.Groups[1].Value; $run.checks=[int]$summary.Groups[2].Value
        $run.failures=[int]$summary.Groups[3].Value; $run.errors=[int]$summary.Groups[4].Value
        $run.status=if ($run.errors -ne 0 -or $test.ExitCode -notin @(0,1)) { 'ERROR' }
            elseif ($variant -eq 'none') { if ($test.ExitCode -eq 0 -and $run.failures -eq 0) { 'PASS' } else { 'FAIL' } }
            elseif ($report.runs[0].status -eq 'PASS' -and $test.ExitCode -eq 1 -and
                $log -match "(?m)^FAIL [^\r\n]*: $expected(?:\r?$| )") { 'NEGATIVE_CONTROL_DETECTED' }
            else { 'NEGATIVE_CONTROL_INVALID' }
    }
    $report.status=if (@($report.runs | Where-Object { $_.status -notin @('PASS','COMPILED','NEGATIVE_CONTROL_DETECTED') }).Count) { 'FAIL' }
        elseif ($CompileOnly) { 'COMPILED' } else { 'PASS' }
} catch {
    $failure=$_; $report.status='ERROR'; $report.runnerError=$_.Exception.Message
} finally {
    try {
        foreach ($process in $ownedProcesses) { if (!$process.HasExited) { throw 'Owned process still running.' } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers=@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'Output has live consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside owned output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch ownership/type changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $report.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup='BLOCKED'; $report.cleanupError=$_.Exception.Message; if ($null -eq $failure) { $failure=$_ } }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "WINCHESTER_CHEST_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -notin @('PASS','COMPILED')) { exit 1 }
