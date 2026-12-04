param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(Mandatory)][string]$GameDirectory,
    [ValidateSet('all','capture','restore','pending','bonfire','retired')][string]$Case = 'all',
    [ValidateSet('none','player-index','pending-capture','latest-overwrite','pickup-persist')][string]$Mutation = 'none',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-gunsoul-personal-world-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\','/')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\','/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or [IO.Path]::GetFileName($output) -notlike 'etgm-gunsoul-personal-world-*') {
    throw 'Fresh dedicated TEMP child required.'
}
if (Test-Path -LiteralPath $output) { throw 'Output already exists; preserve prior evidence.' }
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
foreach ($parserName in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $parserName) }
function Read-Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Class not unique: $ClassName" }
    foreach ($memberName in $Names) {
        $members = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)
        })
        if ($members.Count -ne 1) { throw "Member not unique: $ClassName.$memberName" }
        $members[0].ToString()
    }
}
function Mutate-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation not unique: $Mutation" }
    return $Text.Replace($Before, $After)
}
function Build-Product([string]$Root, [string]$SelectedMutation) {
    $parts = [Collections.Generic.List[string]]::new()
    $parts.Add('using System; using System.Collections.Generic; using System.IO; using System.Text; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $selections = [ordered]@{
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulPilePickedUp','GunSoulBonfiredRooms','nextGunSoulPileRecoveryId','gunSoulRecoveryPickupActive',
            'pendingGunSoulRecoveryWorld','GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery','PendingGunSoulRecoveryWorld',
            'CaptureGunSoulRecovery','CurrentGunSoulRecoveryWorld','QueueGunSoulRecoveryWorld','TickGunSoulRecoveryWorld',
            'GunSoulRecoveryBonfirePrefix','GunSoulRecoveryBonfireFinished','PlayerHasDarkSoulsExtraLife',
            'HasLiveGunSoulRecoveryPile','GunSoulRecoveryPileSeen','GunSoulRecoveryPileRemoved')
        'EtgMultiplayerGunSoulPile.cs' = @('droppingGunSoulIntoPile','GunSoulRecoveryPickupPrefix','GunSoulRecoveryPickupPostfix',
            'GunSoulRecoveryPickupFinished','GunSoulPileTranspiler','DropGunSoulIntoPile')
        'EtgMultiplayerGunSoulReset.cs' = @('GunSoulBonfirePostfix','gunSoulCompletedSequence')
        'EtgMultiplayerRecoveryState.cs' = @('RecoveryEquipment','CaptureRecoveryEquipment','CreateRecoveryItem','RequireRecovery')
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes','PickupStateMinimum','PassivePickedThisRun','ActivePickedThisRun','applyingPickupState',
            'PickupState','EquipmentKind','CapturePickupState','CapturePickupStateCore','PickupStateEncodedSize',
            'TryMetronomeLayout','TryMetronomeGun','EncodePickupState','EncodePickupStateCore','ApplyPickupState','ReconstructMergedVolley')
        'EtgMultiplayerPickups.cs' = @('DetachPickupInteraction','EquipmentPickupPrefix','FilterEquipmentPickup','UnregisterPickup')
        'EtgMultiplayerSharing.cs' = @('IsOpenedSecretRoom')
        'EtgMultiplayerCombat.cs' = @('IsFinite')
        'EtgMultiplayerMod.cs' = @('Magic')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    }
    foreach ($fileName in $selections.Keys) {
        $text = [IO.File]::ReadAllText((Join-Path $Root ('src/' + $fileName)))
        $selected = (Read-Members $text 'EtgMultiplayerPlugin' $selections[$fileName]) -join "`n"
        if ($fileName -eq 'EtgMultiplayerGunSoulRecovery.cs') {
            switch ($SelectedMutation) {
                'player-index' { $selected = Mutate-Once $selected 'pile.TargetPlayerID = player.PlayerIDX;' 'pile.TargetPlayerID = mySlot;' }
                'pending-capture' { $selected = Mutate-Once $selected 'if (!livePiles.Contains(contents.id)) saved.piles.Add(contents);' 'if (false) saved.piles.Add(contents);' }
                'latest-overwrite' { $selected = Mutate-Once $selected 'if (localBonfireSequence != pending.bonfireSequence) pending.lastBonfire = null;' 'if (false) pending.lastBonfire = null;' }
            }
        }
        if ($fileName -eq 'EtgMultiplayerGunSoulPile.cs' -and $SelectedMutation -eq 'pickup-persist') {
            $selected = Mutate-Once $selected 'Instance.PersistClientRecovery();' ''
        }
        $parts.Add($selected)
    }
    $parts.Add('}')
    $worldText = [IO.File]::ReadAllText((Join-Path $Root 'src/EtgMultiplayerGunSoulRecovery.cs'))
    foreach ($typeName in @('GunSoulRecoveryPile','GunSoulRecoveryBonfire')) {
        $worldTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($worldText)
        $types = @($worldTree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $typeName
        })
        if ($types.Count -ne 1) { throw "Type not unique: $typeName" }
        $parts.Add($types[0].ToString())
    }
    $parts.Add('internal static class GunSoulResetWire {')
    $parts.Add((Read-Members ([IO.File]::ReadAllText((Join-Path $Root 'src/EtgMultiplayerGunSoulResetWire.cs'))) 'GunSoulResetWire' @('BonfireMessage')))
    $parts.Add('} public static class WireProtocol {')
    $parts.Add((Read-Members ([IO.File]::ReadAllText((Join-Path $Root 'src/EtgMultiplayerProtocol.cs'))) 'WireProtocol' @('Revision')))
    $parts.Add('}}')
    return $parts -join "`n"
}
function Build-Native([string]$Root) {
    $parts = [Collections.Generic.List[string]]::new()
    $parts.Add('using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object;')
    $selections = [ordered]@{
        'PileOfDarkSoulsPickup' = @('activeItems','passiveItems','guns','additionalItems','TargetPlayerID','containedCurrency',
            'm_pickedUp','IsPileOfDarkSoulsPickup','ToggleItems','Pickup','Interact')
        'PlayerController' = @('DropPileOfSouls','DropPassiveItem','AcquirePassiveItem')
        'ExtraLifeItem' = @('LastActivatedBonfire','s_bonfiredRooms','ClearPerLevelData','Pickup','Drop','Update')
        'PassiveItem' = @('Pickup','Drop','DisableEffect')
        'PickupObject' = @('OnSharedPickup','MidGameSerialize','MidGameDeserialize')
        'HealthHaver' = @('CursedMaximum','AdjustedMaxHealth','GetMaxHealth','GetCurrentHealth','ForceSetCurrentHealth')
    }
    foreach ($className in $selections.Keys) {
        $parts.Add('public ' + $(if ($className -eq 'PickupObject') { 'abstract ' } else { '' }) + 'partial class ' + $className + ' {')
        foreach ($member in (Read-Members ([IO.File]::ReadAllText((Join-Path $Root ($className + '.cs')))) $className $selections[$className])) {
            $isMethod = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($member) -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
            if ($isMethod) { $parts.Add('[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]') }
            $parts.Add($member)
        }
        $parts.Add('}')
    }
    return $parts -join "`n"
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$core = Join-Path $game 'BepInEx/core'
$dependencyNames = @('0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll')
$expectedCases = @{ all=6; capture=1; restore=1; pending=1; bonfire=2; retired=1 }[$Case]
$mutationTarget = @{
    'player-index' = 'restore: restored pile uses native index, not network slot'
    'pending-capture' = 'pending: missing room retains pending pile in the next capture'
    'latest-overwrite' = 'bonfire-latest: older pending fire cannot overwrite newer latest'
    'pickup-persist' = 'restore: pickup persists only after transfer and omits consumed pile before Destroy flush'
}[$Mutation]
foreach ($inputPath in @($compiler,(Join-Path $PSScriptRoot 'GunSoulPersonalWorldTests.cs')) + @($dependencyNames | ForEach-Object { Join-Path $core $_ })) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "Missing input: $inputPath" }
}
$report = [ordered]@{
    status='NOT_RUN'; sourceDirectory=$source; sourceRevision=(& git -C $source rev-parse HEAD); case=$Case; mutation=$Mutation
    compileExit=$null; testExit=$null; cases=0; checks=0; failures=0; errors=0; compilerErrors=0; compilerWarnings=0
    nativeUnity=$false; realHarmony=$true; cleanup='NOT_RUN'; window='NOT_USED'; expectedCases=$expectedCases; mutationTarget=$mutationTarget
    boundaries=@(
        'Actual product Capture/Current/Queue/Tick, bonfire and pile hooks, equipment capture/create/state codecs, pickup filter and UnregisterPickup execute.'
        'Actual decompiled DropPileOfSouls/DropPassiveItem/AcquirePassiveItem, pile Interact/Pickup/ToggleItems, ExtraLifeItem Pickup/Drop/Update, PassiveItem Pickup/Drop and health cap/current-health accessors execute with real Harmony.'
        'Unity object storage, scene lookup, Instantiate asset factories, deferred Destroy, room geometry/registries, physics registration and rendering/UI/audio endpoints are modeled. No installed game or Unity runtime executes.'
        'Fixture asset 489 is an ExtraLifeItem with DARK_SOULS and a bonfire factory. Actual game prefab contents, shader/material transition, scheduler/Start and PlayerStats recalculation are not verified.'
        'Persist endpoint calls the real GunSoul capture only; full inventory/wallet journal, disk, income network and recovery handshake are outside this suite. NPC reward routes are absent; unexpected public claims throw.'
        'The retired case expects the same private 489 instance to return. A current product failure remains FAIL; no known-bug exemption or forced green result.'
    )
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$failure = $null
Write-Output "GUNSOUL_PERSONAL_WORLD_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    foreach ($dependency in $dependencyNames) {
        $path = Join-Path $output $dependency; $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    $generated = [ordered]@{
        'ProductMembers.cs' = (Build-Product $source $Mutation)
        'NativeMembers.cs' = (Build-Native $decompiled)
        'GunSoulPersonalWorldTests.cs' = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GunSoulPersonalWorldTests.cs'))
    }
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    $generated.Add('RecoveryScenes.cs', (Read-RecoveryScenesFixture $source -NeedsSceneType))
    foreach ($dependency in 'EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatCatalogHello.cs') {
        $generated.Add($dependency, [IO.File]::ReadAllText((Join-Path $source ("src/$dependency"))))
    }
    foreach ($name in $generated.Keys) {
        $path = Join-Path $output $name; $scratch.Add($path)
        [IO.File]::WriteAllText($path, $generated[$name], [Text.UTF8Encoding]::new($false))
    }
    $exe = Join-Path $output 'GunSoulPersonalWorldTests.exe'; $scratch.Add($exe)
    $arguments = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize-',
        '/r:System.dll','/r:System.Core.dll',('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),('/out:"{0}"' -f $exe)) +
        @($generated.Keys | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile); $compile.WaitForExit(); $report.compileExit = $compile.ExitCode
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log'))
    $report.compilerErrors = [regex]::Matches($compileLog, '\berror CS\d+').Count
    $report.compilerWarnings = [regex]::Matches($compileLog, '\bwarning CS\d+').Count
    if ($compile.ExitCode -ne 0) { $report.status='COMPILE_FAILED'; Write-Output $compileLog; throw 'Compilation failed; no behavior evidence.' }
    $test = Start-Process -FilePath $exe -ArgumentList $Case -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test); $test.WaitForExit(); $report.testExit = $test.ExitCode
    $runLog = [IO.File]::ReadAllText((Join-Path $output 'run.log')); Write-Output $runLog
    $summaryLines = [regex]::Matches($runLog, '(?m)^GUNSOUL-PERSONAL\b[^\r\n]*\r?$')
    if ($summaryLines.Count -ne 1) { throw 'Exactly one behavior summary required.' }
    $summary = [regex]::Match($summaryLines[0].Value, '^GUNSOUL-PERSONAL cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'Malformed behavior summary.' }
    $report.cases=[int]$summary.Groups[1].Value; $report.checks=[int]$summary.Groups[2].Value
    $report.failures=[int]$summary.Groups[3].Value; $report.errors=[int]$summary.Groups[4].Value
    if ($report.cases -ne $expectedCases -or $report.checks -lt 1) { throw "Incomplete case execution: expected $expectedCases cases and at least one check." }
    if ($report.errors -ne 0 -or $test.ExitCode -notin @(0,1)) { throw 'Execution errors are not behavior evidence.' }
    $businessFailures = [regex]::Matches($runLog, '(?m)^FAIL [^:\r\n]+: [^\r\n]+\r?$')
    if ($businessFailures.Count -ne $report.failures) { throw 'Failure count must match named business FAIL lines.' }
    if ($Mutation -ne 'none' -and -not ($businessFailures | Where-Object { $_.Value.TrimEnd("`r") -ceq ('FAIL ' + $mutationTarget) })) {
        throw "Mutation did not hit its named business assertion: $mutationTarget"
    }
    if (($report.failures -eq 0) -ne ($test.ExitCode -eq 0)) { throw 'Exit code disagrees with behavior failures.' }
    $report.status = if ($report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status='ERROR' }
    $report.runnerError = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" } }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has live consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch ownership/type changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup='BLOCKED'; $report.cleanupError=$_.Exception.Message
        if ($null -eq $failure) { $failure=$_ }
    }
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "GUNSOUL_PERSONAL_WORLD_RESULT=$output/result.json status=$($report.status)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -eq 'ERROR') { exit 2 }
if ($report.status -ne 'PASS') { exit 1 }
