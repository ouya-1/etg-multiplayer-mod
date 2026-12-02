param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceRevision = '',
    [string]$SourceDirectory = '',
    [string]$NativeDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'CompanionFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-orbital-lute-'
$result = [ordered]@{
    issue = 1637; status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    runs = $run.Runs; native = $false; window = 'NOT_USED'
    boundary = 'Actual product sample/send/parse/apply/settings/draw/retire methods; original native UnitCenter getter, movement callback and vector helpers. Unity objects, collider regeneration endpoint, packet delivery and destruction scheduling are CLR boundaries. No Unity/GPU, real network, pixels or original native Update execution.'
}
$failure = $null
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerCompanions.cs', 'EtgMultiplayerCompanionsWire.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerPlayout.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerProjectileWire.cs')) {
        $sources[$file] = if ($SourceRevision) {
            $lines = @(& git -C (Split-Path -Parent $sourceRoot) show ($SourceRevision + ':src/' + $file))
            if ($LASTEXITCODE -ne 0) { throw "Cannot read source revision: $file" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $sourceRoot $file)) }
    }
    $source = $sources['EtgMultiplayerCompanions.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $members = @('IsCompanionOrbital', 'ReadLocalCompanionState', 'SendCompanionChannel', 'SendCompanionState',
        'ApplyCompanionRecord', 'ReadCompanionProxySettings', 'DriveCompanionProxy',
        'AdvanceCompanionFrame', 'CompanionFrameDrift', 'ApplyCompanionFrame',
        'ReadAscii', 'DestroyCompanionProxy', 'SetCompanionProxyVisible')
    foreach ($name in $members) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('LocalCompanion', 'CompanionProxy')) {
        $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
        'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionPhaseBlend', 'CompanionOrbitQuantum',
        'CompanionStateInterval', 'CompanionDefinitionResendSeconds')) {
        $matches = [regex]::Matches($source, '(?m)^        private const [^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($matches.Count -ne 1) { throw "Constant extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('companionPublishable', 'companionLuteVfxField', 'companionOrbitalLuteVfxField')) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^;]*\b' + $name + '\s*=.*?;')
        if ($matches.Count -eq 0 -and $SourceRevision -and $name -eq 'companionOrbitalLuteVfxField') { continue }
        if ($matches.Count -ne 1) { throw "Field extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $revision = [regex]::Match($sources['EtgMultiplayerProtocol.cs'], 'public const byte Revision = (\d+);')
    if (-not $revision.Success) { throw 'Protocol revision extraction mismatch' }
    $pieces.Add('private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';')
    $pieces.Add('private readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(new PassiveItem {PickupObjectId=260}, new PassiveItem {PickupObjectId=263});')
    $pieces.Add('} }')
    $product = Join-Path $run.Scratch 'Product.cs'
    [IO.File]::WriteAllText($product, ($pieces -join "`n"))
    $wire = Join-Path $run.Scratch 'Wire.cs'
    [IO.File]::WriteAllText($wire, $sources['EtgMultiplayerCompanionsWire.cs'])
    $projectileWire = Join-Path $run.Scratch 'ProjectileWire.cs'
    [IO.File]::WriteAllText($projectileWire, $sources['EtgMultiplayerProjectileWire.cs'])
    $playout = Join-Path $run.Scratch 'Playout.cs'
    [IO.File]::WriteAllText($playout, $sources['EtgMultiplayerPlayout.cs'])
    $history = Join-Path $run.Scratch 'SampleHistory.cs'
    [IO.File]::WriteAllText($history, $sources['EtgMultiplayerSampleHistory.cs'])
    $legacy = @(& git -C $project show '4a8721c0:src/EtgMultiplayerCompanionsWire.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read original wire' }
    $legacyWire = Join-Path $run.Scratch 'LegacyWire.cs'
    [IO.File]::WriteAllText($legacyWire, (($legacy -join "`n").Replace('CompanionsWire', 'LegacyCompanionsWire').Replace(
        'CompanionMotion', 'LegacyCompanionMotion').Replace('CompanionsForTest', 'LegacyCompanionsForTest')))
    $nativeParts = [Collections.Generic.List[string]]::new()
    foreach ($part in @(
        @{ file = 'PlayerOrbital.cs'; pattern = '(?ms)^\tprivate void UpdateVFXOnMovement\([^)]*\)\r?\n\t\{.*?^\t\}'; container = 'public partial class NativeOrbital {' },
        @{ file = 'SpeculativeRigidbody.cs'; pattern = '(?ms)^\tpublic Vector2 UnitCenter\r?\n\t\{.*?^\t\}'; container = 'public partial class NativeRigidbodyGeometry {' }
    )) {
        $text = [IO.File]::ReadAllText((Join-Path $NativeDirectory $part.file))
        $matches = [regex]::Matches($text, $part.pattern)
        if ($matches.Count -ne 1) { throw "Native member extraction mismatch: $($part.file)" }
        $nativeParts.Add($part.container + $matches[0].Value + '}')
    }
    $vectors = [Collections.Generic.List[string]]::new()
    foreach ($part in @(
        @{ file = 'Vector2Extensions.cs'; pattern = '(?ms)^\tpublic static Vector3 ToVector3ZisY\([^)]*\)\r?\n\t\{.*?^\t\}' },
        @{ file = 'dfVectorExtensions.cs'; pattern = '(?ms)^\tpublic static Vector3 Quantize\(this Vector3 vector, float discreteValue\)\r?\n\t\{.*?^\t\}' }
    )) {
        $text = [IO.File]::ReadAllText((Join-Path $NativeDirectory $part.file))
        $matches = [regex]::Matches($text, $part.pattern)
        if ($matches.Count -ne 1) { throw "Native vector extraction mismatch: $($part.file)" }
        $vectors.Add($matches[0].Value)
    }
    $nativeParts.Add('public static class CompanionVectorExtensions {' + ($vectors -join "`n") + '}')
    $native = Join-Path $run.Scratch 'NativeMethods.cs'
    [IO.File]::WriteAllText($native, 'using UnityEngine;' + ($nativeParts -join "`n"))
    $boundaries = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'))
    $extensionPattern = '(?ms)^public static class CompanionVectorExtensions\r?\n\{.*?^\}'
    if ([regex]::Matches($boundaries, $extensionPattern).Count -ne 1) { throw 'Vector boundary replacement mismatch' }
    $boundaries = [regex]::Replace($boundaries, $extensionPattern, '')
    $fixture = Join-Path $run.Scratch 'Boundaries.cs'
    [IO.File]::WriteAllText($fixture, $boundaries)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $executable = Join-Path $run.Scratch 'OrbitalLute.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '/define:INSTALLED_PICKUP_FIXTURE;VITALS_STOCK',
        '-langversion:5', '-main:CompanionOrbitalLuteEntry', ('-out:' + $executable),
        ('-r:' + (Join-Path $framework 'System.dll')), ('-r:' + (Join-Path $framework 'System.Core.dll')),
        $product, $wire, $projectileWire, $playout, $history, $legacyWire, $native, $fixture,
        (Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs'), (Join-Path $PSScriptRoot 'CompanionOrbitalLuteTests.cs')) + @(Get-CompanionStockMapInputs $SourceDirectory)) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Orbital lute regression compilation failed' }
    $result.status = 'compiled'
    if (-not $CompileOnly) {
        $result.status = 'failed'
        $test = Invoke-OfflineFixtureProcess $run $executable @() 'test'
        Write-Output $test.Text
        if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'COMPANION_ORBITAL_LUTE checks=\d+ failures=0') {
            throw 'Orbital lute behavior regression failed'
        }
        $result.status = 'passed'
    }
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
