param([string]$OutputDirectory = '', [string]$SourceDirectory = '', [string]$GameDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$protocolSource = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
$revisionMatch = [regex]::Match($protocolSource, '(?m)^\s*public const byte Revision\s*=\s*(\d+)\s*;')
if (!$revisionMatch.Success) { throw 'Protocol Revision declaration not found' }
$protocolRevision = [byte]$revisionMatch.Groups[1].Value
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) }
    else { Join-Path $tempRoot ('etgm565-dust-clr-' + [Guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot -or (Test-Path -LiteralPath $root)) {
    throw 'Output must be a fresh direct TEMP child'
}
$scratch = Join-Path $root 'compile'
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
$protocolInput = Join-Path $scratch 'protocol.cs'
[IO.File]::WriteAllText($protocolInput,
    "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = $protocolRevision; } }",
    [Text.UTF8Encoding]::new($false))
foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
    Copy-Item -LiteralPath (Join-Path $game ('BepInEx/core/' + $name)) -Destination $scratch
}
$product = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPlayerDust.cs'))
$status = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyStatus.cs'))
$owned = [regex]::Match($status, '(?ms)^    internal sealed class OwnedPresentationMaterial\b.*?^    \}').Value
$scoped = [regex]::Match($status, '(?ms)^    internal sealed class ScopedPresentationTint\b.*?^    \}').Value
if ($product.Contains('OwnedPresentationMaterial.') -and !$owned) { throw 'Missing real material ownership' }
if ($product.Contains('ScopedPresentationTint.') -and !$scoped) { throw 'Missing real property-block ownership' }
$define = @()
if ($scoped -and $product.Contains('ScopedPresentationTint.')) { $define += '-define:SCOPED_PRESENTATION_TINT' }
if ($owned -or $scoped) { $product += "`nnamespace EtgMultiplayer { using System.Reflection; $owned $scoped }" }
$waterAnchor = if ($owned) { 'color = material.GetColor("_OverrideColor");' } else { 'color = sprite.renderer.material.GetColor("_OverrideColor");' }
$variants = @(
    @{ name = 'none'; anchor = ''; replacement = ''; expected = '' },
    @{ name = 'drop-capture'; anchor = '!plugin.LocalVitalsReady()'; replacement = 'plugin.LocalVitalsReady()'; expected = '^FAIL capture-' },
    @{ name = 'drop-water-color'; anchor = $waterAnchor; replacement = ''; expected = '^FAIL capture-water-' },
    @{ name = 'drop-flip'; anchor = 'sprite.FlipX = (value.Flags & PlayerDustWire.FlipX) != 0;'; replacement = ''; expected = '^FAIL replay-roll-' },
    @{ name = 'drop-pool'; anchor = '(value.Flags & PlayerDustWire.IgnorePools) != 0);'; replacement = 'false);'; expected = '^FAIL replay-original-resource-pool-' },
    @{ name = 'echo-owner'; anchor = 'if (value.Slot != mySlot) ReplayPlayerDust(value);'; replacement = 'ReplayPlayerDust(value);'; expected = '^FAIL downlink-owner-' }
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
$runs = @(); $fatal = $null
try {
    foreach ($variant in $variants) {
        $text = $product
        if ($variant.anchor) {
            if ([regex]::Matches($text, [regex]::Escape($variant.anchor)).Count -ne 1) { throw 'Mutation anchor not unique' }
            $text = $text.Replace($variant.anchor, $variant.replacement)
        }
        $input = Join-Path $scratch 'product.cs'
        [IO.File]::WriteAllText($input, $text, [Text.UTF8Encoding]::new($false))
        $exe = Join-Path $scratch ($variant.name + '.exe')
        $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- @define `
            "-out:$exe" "-r:$scratch\0Harmony.dll" "-r:$scratch\Mono.Cecil.dll" `
            "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $input $protocolInput `
            (Join-Path $SourceDirectory 'EtgMultiplayerPlayerDustWire.cs') (Join-Path $PSScriptRoot 'PlayerDustTests.cs') `
            (Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs') `
            2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.compile.log')), [string[]]$compile)
        $output = @(); $runExit = $null
        if ($compileExit -eq 0) {
            $output = @(& $exe (Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll') $SourceDirectory 2>&1 | ForEach-Object { "$_" })
            $runExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $root ($variant.name + '.run.log')), [string[]]$output)
        }
        $summary = [regex]::Match(($output -join "`n"), '(?m)^SUMMARY checks=(\d+) failures=(\d+) unexpected=(\d+)')
        $killed = $variant.anchor -and $compileExit -eq 0 -and $runExit -eq 1 -and $summary.Success `
            -and [int]$summary.Groups[2].Value -gt 0 -and $summary.Groups[3].Value -eq '0' `
            -and @($output | Where-Object { $_ -match $variant.expected }).Count -gt 0
        $runs += [ordered]@{ name = $variant.name; compileExit = $compileExit; runtimeExit = $runExit;
            checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 };
            failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null };
            unexpected = if ($summary.Success) { [int]$summary.Groups[3].Value } else { $null }; killed = [bool]$killed }
    }
}
catch { $fatal = $_.Exception.Message }
$passed = !$fatal -and $runs.Count -eq 6 -and $runs[0].runtimeExit -eq 0 -and $runs[0].checks -gt 0 `
    -and $runs[0].failures -eq 0 -and $runs[0].unexpected -eq 0 `
    -and @($runs | Select-Object -Skip 1 | Where-Object { !$_.killed }).Count -eq 0
$result = [ordered]@{ issue = 565; status = if ($passed) { 'PASS' } else { 'FAIL' }; fatalError = $fatal;
    sourceDirectory = $SourceDirectory; protocolRevision = $protocolRevision; variants = $runs; cleanup = 'Pending owner cleanup'; nativeUnityExecution = $false;
    limits = 'Actual two product sources and real Harmony installer on hand-written native fakes; original game IL read with Cecil. No Unity, actual pool/animation/particle lifecycle, transport, or full build.' }
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output ($result | ConvertTo-Json -Depth 6 -Compress)
Write-Output ('RESULT ' + (Join-Path $root 'result.json'))
if (!$passed) { exit 1 }
