param(
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceRevision = '',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-npc-gunsling-recovery-run-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct child of TEMP.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists; prior results must be preserved.' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Read-Product([string]$File) {
    if ($SourceRevision) {
        $text = & git -C $project show ($SourceRevision + ':src/' + $File)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read selected revision: $File" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project ('src/' + $File)))
}
function Read-Unique([string]$Text, [string]$Pattern, [string]$Label) {
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Source member not unique: $Label" }
    return $found[0].Value
}
function Read-NativeMethod([string]$File, [string]$Name) {
    $text = [IO.File]::ReadAllText((Join-Path $decompiled $File))
    return Read-Unique $text ('(?ms)^\t(?:public|private) [^\r\n]*\b' + $Name + '\([^)]*\).*?^\t\}') ($File + ':' + $Name)
}
Assert-NoReparse $output
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'NpcGunslingRecoveryTests.cs'
foreach ($path in @($compiler, $fixture)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$productPath = Join-Path $output 'ProductMembers.cs'
$nativePath = Join-Path $output 'NativeMembers.cs'
$fixturePath = Join-Path $output 'NpcGunslingRecoveryTests.cs'
$executable = Join-Path $output 'NpcGunslingRecoveryTests.exe'
$scratch = @($productPath, $nativePath, $fixturePath, $executable)
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceDirectory = $project
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    decompiledRoot = $decompiled
    outputDirectory = $output
    compileExit = $null
    testExit = $null
    cases = $null
    checks = $null
    failures = $null
    errors = $null
    failedCases = @()
    cleanup = 'NOT_RUN'
    nativeUnity = $false
    window = 'NOT_USED'
    boundaries = @(
        'Real product pickup capture/codec/apply and full recovery capture/codec/mount/apply methods are extracted without body edits.'
        'Native SpawnGunslingGun.OnEnter, LootEngine.TryGiveGunToPlayer, Gun/PickupObject serialization, Gun.CopyStateFrom, Succeed/Fail/GetRidOfSuppliedGun and Inventory.DestroyGun execute as extracted.'
        'Inventory AddGunToInventory is a prefab-clone/same-ID reuse stand-in; it does not restore saved markers. Real product MountRecoveryGun and ApplyPickupState perform restoration.'
        'FSM action lookup, selected prefab, Unity lifetime, stats, UI, encounter handling and Manservant notification are stand-ins. Random selection, payment and combat completion are outside the fixture.'
        'The checker retains its original prefab context and stale GunToUse. Fresh-player tests do not claim new-process FSM reconstruction.'
        'Same-ID ordinary and supplied guns belong to different native players; no impossible duplicate same-ID inventory is fabricated.'
        'The arbitrary-ID case tests semantic independence, not actual loot-table membership. Native serializer interfaces are empty; no asset or Unity run is claimed.'
        'SourceRevision supports the same fixture against the pre-fix baseline. Assertion failures, exceptions, compile failures and extraction errors are separate.'
    )
}
$failure = $null
Write-Output "NPC_GUNSLING_RECOVERY_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerRecoveryState.cs', 'EtgMultiplayerPickupState.cs',
        'EtgMultiplayerCombat.cs', 'EtgMultiplayerNpcOxRecovery.cs')) {
        $sources[$file] = Read-Product $file
    }
    $methods = [ordered]@{
        'EtgMultiplayerRecoveryState.cs' = @('CaptureRecoveryEquipment', 'CaptureRecoveryInventory',
            'CaptureRecoveryChallengeMode', 'RequireRecovery', 'ValidateRecoveryInventory',
            'WriteRecoveryEquipment', 'ReadRecoveryEquipment', 'EncodeRecoveryInventory',
            'DecodeRecoveryInventory', 'ValidateRecoveryAssets', 'CreateRecoveryItem', 'RecoveryItemMounted',
            'MountRecoveryItem', 'MountRecoveryGun', 'DeserializeRecoveryItem', 'ApplyRecoveryInventory')
        'EtgMultiplayerPickupState.cs' = @('EquipmentKind', 'CapturePickupStateCore', 'EncodePickupState',
            'DecodePickupState', 'ReconstructMergedVolley', 'ApplyPickupState')
        'EtgMultiplayerCombat.cs' = @('IsFinite')
        'EtgMultiplayerNpcOxRecovery.cs' = @('NpcOxItemFlag', 'CaptureNpcOxItems')
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $methods.Keys) {
        foreach ($name in $methods[$file]) {
            $pieces.Add((Read-Unique $sources[$file] ('(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}') ($file + ':' + $name)))
        }
    }
    foreach ($entry in @(
        @('EtgMultiplayerRecoveryState.cs', 'RecoveryEquipment'),
        @('EtgMultiplayerRecoveryState.cs', 'RecoveryInventory'),
        @('EtgMultiplayerPickupState.cs', 'PickupState')
    )) {
        $pieces.Add((Read-Unique $sources[$entry[0]] ('(?ms)^        private sealed class ' + $entry[1] + '\b.*?^        \}') $entry[1]))
    }
    $fields = [ordered]@{
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes', 'RecoverySelectedItem', 'applyingRecovery',
            'recoveryInventoryQuarantine', 'recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth')
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes', 'PickupStateMinimum',
            'PassivePickedThisRun', 'ActivePickedThisRun', 'applyingPickupState')
        'EtgMultiplayerNpcOxRecovery.cs' = @('NpcOxArmHeld')
    }
    foreach ($file in $fields.Keys) {
        foreach ($name in $fields[$file]) {
            $pieces.Add((Read-Unique $sources[$file] ('(?m)^        private [^;\r\n]*\b' + $name + '\b[^;]*;') ($file + ':' + $name)))
        }
    }
    $pieces.Add('} }')
    $report.productMethods = $methods
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;')
    $native.Add(([IO.File]::ReadAllText((Join-Path $decompiled 'IGunInheritable.cs')) -replace '(?m)^using System.Collections.Generic;\s*', ''))
    $native.Add([IO.File]::ReadAllText((Join-Path $decompiled 'GunslingChallengeType.cs')))
    $native.Add('public partial class PickupObject {')
    $pickup = [IO.File]::ReadAllText((Join-Path $decompiled 'PickupObject.cs'))
    foreach ($name in @('CanBeDropped', 'CanBeSold')) {
        $native.Add((Read-Unique $pickup ('(?m)^\tpublic bool ' + $name + '[^;]*;') $name))
    }
    foreach ($name in @('MidGameSerialize', 'MidGameDeserialize')) { $native.Add((Read-NativeMethod 'PickupObject.cs' $name)) }
    $native.Add('} public partial class Gun {')
    $gun = [IO.File]::ReadAllText((Join-Path $decompiled 'Gun.cs'))
    $native.Add((Read-Unique $gun '(?m)^\tpublic bool IsMinusOneGun \{ get; set; \}' 'IsMinusOneGun'))
    foreach ($name in @('MidGameSerialize', 'MidGameDeserialize', 'CopyStateFrom')) { $native.Add((Read-NativeMethod 'Gun.cs' $name)) }
    $native.Add('} public partial class Inventory {')
    $native.Add((Read-NativeMethod 'GunInventory.cs' 'DestroyGun'))
    $native.Add('} public static partial class LootEngine {')
    $native.Add((Read-NativeMethod 'LootEngine.cs' 'TryGiveGunToPlayer'))
    $native.Add('} namespace HutongGames.PlayMaker.Actions { public partial class SpawnGunslingGun {')
    $native.Add((Read-NativeMethod 'HutongGames.PlayMaker.Actions/SpawnGunslingGun.cs' 'OnEnter'))
    $native.Add('} public partial class CheckGunslingChallengeComplete {')
    foreach ($name in @('Succeed', 'Fail', 'GetRidOfSuppliedGun')) {
        $native.Add((Read-NativeMethod 'HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs' $name))
    }
    $native.Add('} }')
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($nativePath, ($native -join "`n"), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination $fixturePath
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/out:"{0}"' -f $executable)) +
        @(@($productPath, $nativePath, $fixturePath) | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $report.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $report.status = 'COMPILE_FAILED'
        Get-Content -LiteralPath (Join-Path $output 'compile.log') | Write-Output
        throw "Fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-GUNSLING-RECOVERY cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'Missing behavioral summary; see run logs.' }
    $report.cases = [int]$summary.Groups[1].Value
    $report.checks = [int]$summary.Groups[2].Value
    $report.failures = [int]$summary.Groups[3].Value
    $report.errors = [int]$summary.Groups[4].Value
    $report.failedCases = @($log -split '\r?\n' | Where-Object { $_ -like 'FAIL *' -or $_ -like 'ERROR *' })
    $report.status = if ($report.errors -ne 0 -or $test.ExitCode -notin @(0, 1)) { 'ERROR' }
        elseif ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ne $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has a live consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside owned output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is a directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_GUNSLING_RECOVERY_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -eq 'ERROR') { exit 2 }
if ($report.status -ne 'PASS') { exit 1 }
