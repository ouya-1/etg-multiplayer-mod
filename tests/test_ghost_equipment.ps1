param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temporaryRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $output.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$core = Join-Path $GameDirectory 'BepInEx/core'
$native = Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'
$result = [ordered]@{ issue = 1216; nativeExecution = $false; window = 'NOT_USED';
    source = $(if ($BaselineRevision) { $BaselineRevision } else { 'CURRENT_WORKTREE' });
    boundary = 'Actual product hooks and companion send/apply/draw; real Harmony on stand-ins; native CheckStatus/PlayerUsingCorrectGuns and companion lute tail extracted unchanged; game assembly read with Cecil; Unity and attack effects simulated.' }
$generated = @('GhostEquipmentProduct.cs', 'GhostEquipmentNativeSlices.cs', 'CompanionFixture.cs',
    'CompanionsWire.cs', 'GhostEquipmentHooks.cs', 'GhostEquipmentTests.exe')

function Read-Product([string]$Name) {
    if ($BaselineRevision) {
        $text = & git -C $project show ($BaselineRevision + ':src/' + $Name) 2>$null
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline source $Name" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project ('src/' + $Name)))
}
function Extract-Member([string]$Text, [string]$Name) {
    $found = [regex]::Matches($Text, '(?ms)^        private [^\r\n]*\b' + $Name + '\([^)]*\).*?^        \}')
    if ($found.Count -ne 1) { throw "Expected one product member: $Name" }
    return $found[0].Value
}
function Write-Generated([string]$Name, [string]$Text) {
    [IO.File]::WriteAllText((Join-Path $output $Name), $Text, [Text.UTF8Encoding]::new($false))
}

try {
    $companion = Read-Product 'EtgMultiplayerCompanions.cs'
    $lifecycle = Read-Product 'EtgMultiplayerLifecycle.cs'
    $exploration = Read-Product 'EtgMultiplayerGhostExploration.cs'
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('IsCompanionOrbital', 'ReadLocalCompanionState', 'SendCompanionChannel', 'SendCompanionState',
        'ApplyCompanionRecord', 'DriveCompanionProxy', 'DriveCompanionFollower', 'DriveCompanionOrbital',
        'AdvanceCompanionFrame', 'CompanionFrameDrift', 'ApplyCompanionFrame', 'ReadAscii',
        'DestroyCompanionProxy', 'SetCompanionProxyVisible')) {
        $pieces.Add((Extract-Member $companion $name))
    }
    foreach ($name in @('LocalCompanion', 'CompanionProxy')) {
        $found = [regex]::Matches($companion, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($found.Count -ne 1) { throw "Expected one companion type: $name" }
        $pieces.Add($found[0].Value)
    }
    foreach ($name in @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
        'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionPhaseBlend', 'CompanionOrbitQuantum',
        'CompanionStateInterval', 'CompanionDefinitionResendSeconds')) {
        $found = [regex]::Matches($companion, '(?m)^        private const [^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($found.Count -ne 1) { throw "Expected one companion constant: $name" }
        $pieces.Add($found[0].Value)
    }
    foreach ($name in @('companionPublishable', 'companionLuteVfxField')) {
        $found = [regex]::Matches($companion, '(?ms)^        private [^;]*\b' + $name + '\s*=.*?;')
        if ($found.Count -ne 1) { throw "Expected one companion field: $name" }
        $pieces.Add($found[0].Value)
    }
    $orbitalField = [regex]::Matches($companion, '(?ms)^        private static readonly FieldInfo companionOrbitalLuteVfxField\s*=.*?;')
    if ($orbitalField.Count -gt 1) { throw 'Orbital lute field extraction mismatch' }
    if ($orbitalField.Count -eq 1) { $pieces.Add($orbitalField[0].Value) }
    $protocol = Read-Product 'EtgMultiplayerProtocol.cs'
    $revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
    $pieces.Add('private const byte ProtocolRevision = ' + $revision + ';')
    $pieces.Add((Extract-Member $exploration 'IsNetworkGhost'))
    $down = Extract-Member $lifecycle 'ApplyCoopDowningNative'
    $start = $down.IndexOf('if (player.CurrentGun != null)')
    $end = $down.IndexOf('player.ToggleGunRenderers', $start)
    if ($start -lt 0 -or $end -lt $start -or $down.IndexOf('player.IsGhost = true') -lt $end) {
        throw 'Cannot locate pre-ghost attack-stop slice'
    }
    $pieces.Add('private void StopGhostEquipmentSlice(PlayerController player, Action validate) {' + $down.Substring($start, $end - $start) + '}')
    $wired = (Extract-Member $lifecycle 'InstallLifecycleHooks').Contains('InstallGhostEquipmentHooks(harmony);')
    $pieces.Add('private const bool GhostEquipmentLifecycleWired = ' + $wired.ToString().ToLowerInvariant() + ';')
    $pieces.Add('} }')
    Write-Generated 'GhostEquipmentProduct.cs' ($pieces -join "`n")
    $companionsWire = Read-Product 'EtgMultiplayerCompanionsWire.cs'
    Write-Generated 'CompanionsWire.cs' $companionsWire
    if ($companionsWire.Contains('PacketSlice')) {
        Write-Generated 'EtgMultiplayerPacketSlice.cs' (Read-Product 'EtgMultiplayerPacketSlice.cs')
        $generated += 'EtgMultiplayerPacketSlice.cs'
    }
    Write-Generated 'ProjectileWire.cs' (Read-Product 'EtgMultiplayerProjectileWire.cs')
    $hooks = if ($BaselineRevision) {
        & git -C $project cat-file -e ($BaselineRevision + ':src/EtgMultiplayerGhostEquipment.cs') 2>$null
        if ($LASTEXITCODE -eq 0) { Read-Product 'EtgMultiplayerGhostEquipment.cs' } else { '' }
    } else { Read-Product 'EtgMultiplayerGhostEquipment.cs' }
    Write-Generated 'GhostEquipmentHooks.cs' $hooks

    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'))
    $fixture = $fixture.Replace('public static implicit operator bool(Object value) { return value != null; }', '')
    $fixture = $fixture.Replace('public class Object', 'public partial class Object').Replace(
        'public class PlayerController', 'public partial class PlayerController').Replace(
        'public class AIActor', 'public partial class AIActor').Replace(
        'public class CompanionController : UnityEngine.Object', 'public partial class CompanionController : GhostCompanionBase')
    Write-Generated 'CompanionFixture.cs' $fixture
    $dual = [IO.File]::ReadAllText((Join-Path $DecompiledDirectory 'DualWieldSynergyProcessor.cs'))
    $nativePieces = [Collections.Generic.List[string]]::new()
    $nativePieces.Add('using System.Runtime.CompilerServices; using UnityEngine; public partial class DualWieldSynergyProcessor {')
    foreach ($name in @('CheckStatus', 'PlayerUsingCorrectGuns')) {
        $found = [regex]::Matches($dual, '(?ms)^\tprivate [^\r\n]*\b' + $name + '\([^)]*\).*?^\t\}')
        if ($found.Count -ne 1) { throw "Expected native method: $name" }
        $nativePieces.Add('[MethodImpl(MethodImplOptions.NoInlining)]' + $found[0].Value)
    }
    $nativePieces.Add('} public partial class CompanionController { [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { nativeUpdates++;')
    $nativeCompanion = [IO.File]::ReadAllText((Join-Path $DecompiledDirectory 'CompanionController.cs'))
    $tail = [regex]::Match($nativeCompanion, '(?ms)^\t\tif \(!m_owner \|\| !m_owner.CurrentGun \|\| !base.aiActor\).*?^\t\}')
    if (-not $tail.Success) { throw 'Native companion lute tail missing' }
    $nativePieces.Add($tail.Value)
    $nativePieces.Add('}')
    Write-Generated 'GhostEquipmentNativeSlices.cs' ($nativePieces -join "`n")

    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'GhostEquipmentTests.exe'
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    $sources = @($generated | Where-Object { $_ -like '*.cs' } | ForEach-Object { Join-Path $output $_ })
    $sources += Join-Path $PSScriptRoot 'GhostEquipmentTests.cs'
    $compile = @(& $compiler /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /optimize- /target:exe /r:System.Core.dll /main:GhostEquipmentEntry "/out:$executable" @references @sources 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Fixture compilation failed: $output" }
    $testOutput = @(& $executable $core $native 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
    $summary = [regex]::Match(($testOutput -join "`n"), 'GHOST_EQUIPMENT checks=(\d+) failures=(\d+)')
    if (-not $summary.Success) { throw 'Missing fixture result' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    $result.failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    if ($ExpectRegression) {
        foreach ($expected in @('active ghost skips native null getter path', 'secondary attack stops',
            'ghost retires stale native lute object and flag', 'actual receiver removes buff while retaining companion body')) {
            if ($result.failedCases -notcontains ('FAIL ' + $expected)) { throw "Baseline did not expose: $expected" }
        }
        $result.status = 'EXPECTED_BASELINE_FAILURES'
    } else {
        if ($result.testExit -ne 0 -or $result.failures -ne 0) { throw 'Ghost equipment fixture failed' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
} finally {
    $result.cleanup = @()
    $directory = Get-Item -LiteralPath $output -Force
    while ($null -ne $directory) {
        if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup ancestor is a reparse point' }
        $directory = $directory.Parent
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
    })
    if ($consumers.Count -ne 0) { throw 'Generated executable still active; retaining output' }
    foreach ($name in $generated) {
        $path = [IO.Path]::GetFullPath((Join-Path $output $name))
        if (-not $path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes output' }
        if (Test-Path -LiteralPath $path) {
            $entry = Get-Item -LiteralPath $path -Force
            if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-Acl -LiteralPath $path).Owner -ne $owner) {
                throw "Generated file ownership/reparse changed: $path"
            }
            Remove-Item -LiteralPath $path -Force
            $result.cleanup += $name
        }
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
