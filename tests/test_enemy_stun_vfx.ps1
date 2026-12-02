param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceDirectory = '',
    [string]$BaselineRevision = '',
    [ValidateSet('', 'omit-removal-ring-drop', 'timer-instead-of-object', 'omit-client-stun-prefix')][string]$Mutation = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$sourceProject = Split-Path -Parent $SourceDirectory
$sourceHead = if ($BaselineRevision) { $BaselineRevision } else { (& git -C $sourceProject rev-parse HEAD) }
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be absolute and under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
function Assert-OutputPath {
    $ancestor = $output
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $ancestor"
        }
        $parent = [IO.Path]::GetDirectoryName($ancestor)
        if ($parent -eq $ancestor) { break }
        $ancestor = $parent
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$status = Join-Path $output 'EnemyStatusProduct.cs'
$protocol = Join-Path $output 'ProtocolProduct.cs'
$reliable = Join-Path $output 'ReliableStreamProduct.cs'
$wire = Join-Path $output 'ProjectileWireProduct.cs'
$extracted = Join-Path $output 'EnemyStatusIntegration.cs'
$executable = Join-Path $output 'EnemyStunVfxTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$cleanup = 'NOT_RUN'
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerEnemyStatus.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerMod.cs')) {
        $sources[$file] = if ($BaselineRevision) {
            $text = & git -C $sourceProject show ($BaselineRevision + ':src/' + $file)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $file)) }
    }
    $source = $sources['EtgMultiplayerMod.cs']
    if ($Mutation) {
        if ($BaselineRevision) { throw 'Mutation requires current candidate source' }
        $target = if ($Mutation -eq 'omit-removal-ring-drop') { 'EtgMultiplayerMod.cs' } else { 'EtgMultiplayerEnemyStatus.cs' }
        $pattern = switch ($Mutation) {
            'omit-removal-ring-drop' { '(?m)^                DropEnemyStatusVfx\(id\);\r?\n' }
            'timer-instead-of-object' { '(?:\(tk2dSpriteAnimator\)ExtantStunVfxField\.GetValue\(actor\.behaviorSpeculator\)|actor\.behaviorSpeculator\.m_extantStunVFX) != null' }
            'omit-client-stun-prefix' { '\|\| plugin.EnemyIdForActor\(__instance.aiActor\) < 0' }
        }
        $replacement = switch ($Mutation) {
            'omit-removal-ring-drop' { '' }
            'timer-instead-of-object' { 'actor.behaviorSpeculator.IsStunned' }
            'omit-client-stun-prefix' { '|| true' }
        }
        if ([regex]::Matches($sources[$target], $pattern).Count -ne 1) { throw "Mutation target mismatch: $Mutation" }
        $sources[$target] = [regex]::Replace($sources[$target], $pattern, $replacement)
        $source = $sources['EtgMultiplayerMod.cs']
    }
    $lookup = [regex]::Matches($source, '(?ms)^        private int EnemyIdForActor\([^)]*\).*?^        \}')
    $client = [regex]::Matches($source, '(?ms)^        private bool IsClient\s*\{.*?^        \}')
    $admission = [regex]::Matches($source, '(?ms)^                case MsgEnemyStatus:\s*return .*?;')
    $version = [regex]::Matches($source, '(?m)^        public const string PluginVersion = [^;]+;')
    if ($lookup.Count -ne 1 -or $client.Count -ne 1 -or $admission.Count -ne 1 -or $version.Count -ne 1) {
        throw 'Mod integration extraction mismatch'
    }
    $pieces = @('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {',
        $lookup[0].Value, $client[0].Value, $version[0].Value,
        'private const byte ProtocolRevision = WireProtocol.Revision;',
        'private static bool AdmitStatusPacket(byte[] data) {',
        'if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic) return false;',
        'switch (data[4]) {', $admission[0].Value, 'default: return false; } }', '} }')
    $terminalPieces = [Collections.Generic.List[string]]::new()
    $terminalPieces.Add('namespace EtgMultiplayer { using System; using UnityEngine; public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('HandleEnemyRemove', 'EnemyGuidFromSpawnPacket', 'SilentRetireCompanionReplica')) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Terminal method extraction mismatch: $name" }
        $terminalPieces.Add($matches[0].Value)
    }
    $terminalPieces.Add('} }')
    $pieces += $terminalPieces
    [IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($status, $sources['EtgMultiplayerEnemyStatus.cs'], [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($protocol, $sources['EtgMultiplayerProtocol.cs'], [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($reliable, $sources['EtgMultiplayerReliableStream.cs'], [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($wire, $sources['EtgMultiplayerProjectileWire.cs'], [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = Join-Path $PSScriptRoot 'EnemyStunVfxTests.cs'
    $sliceSource = @()
    if ($sources['EtgMultiplayerEnemyStatus.cs'].Contains('ValidEnemyStatusPacketSlice(')) {
        $dependency = 'EtgMultiplayerPacketSlice.cs'
        $body = if ($BaselineRevision) {
            $text = & git -C $sourceProject show ($BaselineRevision + ':src/' + $dependency)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $dependency" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $dependency)) }
        $sliceSource += Join-Path $output $dependency
        [IO.File]::WriteAllText($sliceSource[0], $body, [Text.UTF8Encoding]::new($false))
    }
    $propertyBlock = Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs'
    $compilerOutput = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$executable" $status $protocol $reliable $wire $extracted $fixture $propertyBlock @sliceSource 2>&1)
    $compileExit = $LASTEXITCODE
    $compilerOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
} finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in (@($executable, $status, $protocol, $reliable, $wire, $extracted) + $sliceSource)) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ne $output) { throw 'Cleanup escapes owned output' }
            if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
        }
        $cleanup = 'REMOVED_TEST_EXECUTABLE_AND_PRODUCT_SOURCE_COPIES'
    }
    catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $summary = [regex]::Match(($testOutput -join "`n"), 'ENEMY_STUN_VFX_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 456
        sourceHead = $sourceHead
        sourceDirectory = $SourceDirectory
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'FULL_STATUS_PROTOCOL_AND_RELIABLE_STREAM_WITH_MOD_REMOVAL_SILENT_RETIRE_LOOKUP_CLIENT_PROPERTY_AND_STATUS_ADMISSION_BRANCH'
        excludedScope = 'STUN_HIT_AUTHORITY_AND_KIND3_ACTIONS; FREEZE_HITS; NATIVE_STUN_GAMEPLAY; PIXEL_DEPTH_AND_OUTLINE_RENDERING; WOLF_EFFECTS_EMPTY_AND_RESOURCE_LOOKUP_THROWS'
        modeledBoundaries = @('UNITY_OBJECTS_AND_SPRITES', 'GAMEACTOR_EFFECT_PLACEMENT', 'SPECULATOR_STUN', 'SPAWN_POOL', 'HARMONY_PREFIX_DISPATCH', 'TRANSPORT_SEND', 'DEATH_REPLAY_AND_CORPSE_GRACE_AND_OTHER_TERMINAL_EFFECTS')
        native = $false
        window = 'NOT_USED'
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        expectedRegression = [bool]$ExpectRegression
        mutation = $Mutation
        cleanup = $cleanup
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('ENEMY_STUN_VFX_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Enemy stun VFX static CLR regression failed' }
