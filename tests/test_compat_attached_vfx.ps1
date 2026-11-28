#requires -Version 7.0
# PR15: Offline CLR test + static wiring verification for external item attached VFX relay.
# Supports -BaselineRef <git-ref> to verify expected failure on old baseline (e.g. f74ec9da).
param(
    [string]$BaselineRef = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'

$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { $OutputDirectory } else {
    Join-Path $env:TEMP ('etgm-compat-attached-vfx-' + [guid]::NewGuid().ToString('N'))
}
New-Item -ItemType Directory -Force -Path $run | Out-Null
Write-Output ("OUTPUT_DIRECTORY=" + $run)

function Read-SourceFile([string]$relPath) {
    if ($BaselineRef) {
        $text = (& git -C $project show ("$BaselineRef`:$relPath") 2>$null) -join "`n"
        if ($LASTEXITCODE -ne 0) { return $null }
        return $text
    }
    $full = Join-Path $project $relPath
    if (-not (Test-Path -LiteralPath $full)) { return $null }
    return [IO.File]::ReadAllText($full)
}

$coreText = Read-SourceFile 'src/EtgMultiplayerCompatAttachedVfx.cs'
$bridgeText = Read-SourceFile 'src/EtgMultiplayerCompatAttachedVfxBridge.cs'
$protocolText = Read-SourceFile 'src/EtgMultiplayerProtocol.cs'
$policyText = Read-SourceFile 'src/EtgMultiplayerTransportPolicy.cs'
$worldText = Read-SourceFile 'src/EtgMultiplayerWorld.cs'
$modText = Read-SourceFile 'src/EtgMultiplayerMod.cs'

$wiringFailures = New-Object System.Collections.Generic.List[string]
if ($null -eq $coreText) { $wiringFailures.Add('MISSING:src/EtgMultiplayerCompatAttachedVfx.cs') }
if ($null -eq $bridgeText) { $wiringFailures.Add('MISSING:src/EtgMultiplayerCompatAttachedVfxBridge.cs') }
if ($null -eq $protocolText -or -not $protocolText.Contains('public const int CompatibilityRevision = 384;')) {
    $wiringFailures.Add('PROTOCOL:CompatibilityRevision_changed')
}
if ($null -eq $policyText -or -not $policyText.Contains('Row(0x3B, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "CompatAttachedVfxWire.Message")')) {
    $wiringFailures.Add('POLICY:missing_0x3B_row')
}
if ($null -ne $policyText -and ($policyText.Contains('Row(0x38,') -or $policyText.Contains('Row(0x39,') -or $policyText.Contains('Row(0x3A,'))) {
    $wiringFailures.Add('POLICY:forbidden_0x38_0x3A_used')
}
if ($null -eq $worldText -or -not $worldText.Contains('|| type == CompatAttachedVfxWire.Message') -or -not $worldText.Contains('HandleCompatAttachedVfxUplink(packet, connection)')) {
    $wiringFailures.Add('WORLD:missing_attached_vfx_wiring')
}
if ($null -eq $modText -or -not $modText.Contains('InstallCompatAttachedVfxHooks(h)') `
    -or -not $modText.Contains('TickCompatAttachedVfx()') `
    -or -not $modText.Contains('ClearCompatAttachedVfx()') `
    -or -not $modText.Contains('HandleCompatAttachedVfx(data)') `
    -or -not $modText.Contains('CompatAttachedVfxWire.Validate(data, ProtocolRevision)')) {
    $wiringFailures.Add('MOD:missing_attached_vfx_wiring')
}
if ($null -ne $bridgeText -and [regex]::IsMatch($bridgeText, 'CompatAttachedVfxPostfix\s*\([^)]*__state')) {
    $wiringFailures.Add('BRIDGE:forbidden___state_on_PlayEffectOnActor')
}
if ($null -eq $bridgeText -or -not $bridgeText.Contains('BindDefaultAttachedVfxVisualAssetFallback()') `
    -or -not $bridgeText.Contains('TryGetVisualAssetKey(') `
    -or -not $bridgeText.Contains('TryResolveVisualAsset<GameObject>(') `
    -or -not $bridgeText.Contains('TryResolveVisualAssetDigest<GameObject>(')) {
    $wiringFailures.Add('BRIDGE:missing_pr12_visual_asset_fallback')
}

if ($wiringFailures.Count -gt 0) {
    Write-Output ('WIRING_FAILURES=' + ($wiringFailures -join ';'))
    exit 2
}
Write-Output 'WIRING_CHECKS=PASS'

$budget = [regex]::Match($protocolText, 'public const int DatagramBudget = (\d+);')
$envelope = [regex]::Match($protocolText, 'public const int EnvelopeSize = (\d+);')
if (-not $budget.Success -or -not $envelope.Success) { throw 'PROTOCOL_CONSTANTS_NOT_FOUND' }
$maxInner = [int]$budget.Groups[1].Value - [int]$envelope.Groups[1].Value

$stubFile = Join-Path $run 'MagicStub.cs'
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath $stubFile -Encoding utf8

$coreFile = Join-Path $run 'EtgMultiplayerCompatAttachedVfx.cs'
[IO.File]::WriteAllText($coreFile, $coreText, [Text.UTF8Encoding]::new($false))

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'CompatAttachedVfxTests.exe'
$sources = @($coreFile, (Join-Path $PSScriptRoot 'CompatAttachedVfxTests.cs'), $stubFile)
& $csc /nologo /noconfig /langversion:5 /codepage:65001 /target:exe `
    ("/reference:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) `
    ("/out:" + $exe) $sources
if ($LASTEXITCODE -ne 0) {
    Write-Output 'COMPILE_FAILED=CompatAttachedVfxTests'
    exit 3
}

& $exe
exit $LASTEXITCODE
