#requires -Version 7.0
# #642 源绑定回归：0xDA 可踢物 Interact 音效的**来源判定**。
#
# 这个测试不抄产品逻辑。它从 -SourceDirectory 读真实产品源，切出下面六段原样编译：
#   KickableBinding                 (src/EtgMultiplayerKickable.cs)
#   KickableSnapshot + 快照字段      (src/EtgMultiplayerKickable.cs)
#   requestedKickable/…Slot 字段     (src/EtgMultiplayerKickable.cs)
#   KickableInteractPrefix           (src/EtgMultiplayerKickable.cs)
#   CaptureKickable                  (src/EtgMultiplayerKickable.cs，滚动快照那条路)
#   整个 EtgMultiplayerKickableKickAudio partial 类体 (src/EtgMultiplayerKickableKickAudio.cs)
# 再编译真实的 src/EtgMultiplayerKickableWire.cs 与 src/EtgMultiplayerKickableKickAudioWire.cs。
# 切不出来就直接抛错，不会静默退化成本地抄写。
# tests/KickableKickAudioOriginTests.cs 只放 Unity/Wwise/Peer 桩与断言。
#
# 基线（host-local 不入捕获）必须编译通过、跑出红：
#   failures 含 'host-local Interact is captured for observers'
#   （并含 'both host-local and remote-requested Interacts share one capture call'）
# 而不是编译错误。
param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project 'build/kickable-kick-audio-origin' }
$out = Join-Path $OutputDirectory ('kickable-kick-audio-origin-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out -Force

function Read-Source([string]$name) {
    $path = Join-Path $SourceDirectory $name
    if (-not (Test-Path -LiteralPath $path)) { throw ('MISSING_PRODUCT_SOURCE: ' + $path) }
    return [IO.File]::ReadAllText($path)
}

# 从 $anchor 所在行开始做花括号配对，返回整块（含缩进）。$BodyOnly 只返回花括号内部。
function Get-Block([string]$text, [string]$anchor, [switch]$BodyOnly) {
    $index = $text.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw ('MISSING_PRODUCT_MEMBER: ' + $anchor) }
    $lineStart = $text.LastIndexOf("`n", $index)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $open = $text.IndexOf('{', $index)
    if ($open -lt 0) { throw ('MISSING_BODY: ' + $anchor) }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq [char]'{') { $depth++ }
        elseif ($text[$i] -eq [char]'}') {
            $depth--
            if ($depth -eq 0) {
                if ($BodyOnly) { return $text.Substring($open + 1, $i - $open - 1) }
                return $text.Substring($lineStart, $i - $lineStart + 1)
            }
        }
    }
    throw ('UNBALANCED_PRODUCT_MEMBER: ' + $anchor)
}

$kickableSource = Read-Source 'EtgMultiplayerKickable.cs'
$audioSource = Read-Source 'EtgMultiplayerKickableKickAudio.cs'
$protocolSource = Read-Source 'EtgMultiplayerProtocol.cs'

$bindingBlock = Get-Block $kickableSource 'private sealed class KickableBinding'
$snapshotBlock = Get-Block $kickableSource 'private sealed class KickableSnapshot'
$prefixBlock = Get-Block $kickableSource 'public static bool KickableInteractPrefix(KickableObject __instance, PlayerController __0)'
$captureBlock = Get-Block $kickableSource 'private void CaptureKickable(KickableBinding binding, bool force)'

# 快照类与它依赖的字段（kickableBindings … kickableSequence）原样取，否则 CaptureKickable 编不过。
$fieldsStart = $kickableSource.IndexOf('private const int KickableCapacity = 256;', [StringComparison]::Ordinal)
if ($fieldsStart -lt 0) { throw 'MISSING_PRODUCT_MEMBER: KickableCapacity' }
$fieldsLineStart = $kickableSource.LastIndexOf("`n", $fieldsStart)
if ($fieldsLineStart -lt 0) { $fieldsLineStart = 0 } else { $fieldsLineStart++ }
$fieldsEndAnchor = 'private uint kickableSequence;'
$fieldsEnd = $kickableSource.IndexOf($fieldsEndAnchor, $fieldsStart, [StringComparison]::Ordinal)
if ($fieldsEnd -lt 0) { throw 'MISSING_PRODUCT_MEMBER: kickableSequence' }
$fieldsBlock = $kickableSource.Substring($fieldsLineStart, $fieldsEnd + $fieldsEndAnchor.Length - $fieldsLineStart)
$snapshotBlock = $snapshotBlock + "`r`n`r`n" + $fieldsBlock

$stateStart = $kickableSource.IndexOf('private KickableObject requestedKickable;', [StringComparison]::Ordinal)
if ($stateStart -lt 0) { throw 'MISSING_PRODUCT_MEMBER: requestedKickable' }
$stateLineStart = $kickableSource.LastIndexOf("`n", $stateStart)
if ($stateLineStart -lt 0) { $stateLineStart = 0 } else { $stateLineStart++ }
$stateEndAnchor = 'private int requestedKickSlot;'
$stateEnd = $kickableSource.IndexOf($stateEndAnchor, $stateStart, [StringComparison]::Ordinal)
if ($stateEnd -lt 0) { throw 'MISSING_PRODUCT_MEMBER: requestedKickSlot' }
$stateBlock = $kickableSource.Substring($stateLineStart, $stateEnd + $stateEndAnchor.Length - $stateLineStart)

$audioBlock = Get-Block $audioSource 'public partial class EtgMultiplayerPlugin' -BodyOnly

$revisionMatch = [regex]::Match($protocolSource, 'public const byte Revision = (\d+);')
$envelopeMatch = [regex]::Match($protocolSource, 'public const int EnvelopeSize = (\d+);')
$budgetMatch = [regex]::Match($protocolSource, 'public const int DatagramBudget = (\d+);')
if (-not $revisionMatch.Success -or -not $envelopeMatch.Success -or -not $budgetMatch.Success) {
    throw 'PROTOCOL_CONSTANTS_NOT_FOUND'
}
$maxInner = [int]$budgetMatch.Groups[1].Value - [int]$envelopeMatch.Groups[1].Value
$magicStub = Join-Path $out 'MagicStub.cs'
('namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; ' +
    'public const int MaxInnerPayload = ' + $maxInner + '; } }') |
    Set-Content -LiteralPath $magicStub -Encoding utf8

function Set-Placeholder([string]$text, [string]$token, [string]$block) {
    $needle = '// @@' + $token + '@@'
    $index = $text.IndexOf($needle, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw ('MISSING_PLACEHOLDER: ' + $token) }
    $lineStart = $text.LastIndexOf("`n", $index)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    return $text.Substring(0, $lineStart) + $block.TrimEnd() + $text.Substring($index + $needle.Length)
}

$fixturePath = Join-Path $PSScriptRoot 'KickableKickAudioOriginTests.cs'
if (-not (Test-Path -LiteralPath $fixturePath)) { throw ('Missing test source: ' + $fixturePath) }
$fixture = [IO.File]::ReadAllText($fixturePath)
$fixture = $fixture.Replace('/*REVISION*/99', $revisionMatch.Groups[1].Value)
$fixture = Set-Placeholder $fixture 'BINDING' $bindingBlock
$fixture = Set-Placeholder $fixture 'SNAPSHOT' $snapshotBlock
$fixture = Set-Placeholder $fixture 'STATE' $stateBlock
$fixture = Set-Placeholder $fixture 'PREFIX' $prefixBlock
$fixture = Set-Placeholder $fixture 'CAPTURE' $captureBlock
$fixture = Set-Placeholder $fixture 'AUDIO' $audioBlock
$fixtureOut = Join-Path $out 'KickableKickAudioOriginTests.cs'
[IO.File]::WriteAllText($fixtureOut, $fixture)

$failures = New-Object 'System.Collections.Generic.List[string]'
function Assert-True([bool]$condition, [string]$label) {
    if (-not $condition) { $failures.Add($label) }
}

# 切片必须来自真实源，且 host-local 不再被来源门挡掉。
Assert-True ($prefixBlock.Contains('plugin.requestedKickable == __instance ? plugin.requestedKickSlot : 0')) `
    'both host-local and remote-requested Interacts share one capture call'
Assert-True (-not $prefixBlock.Contains('if (plugin.requestedKickable == __instance)')) `
    'host-local kicks are not gated out of the capture'
Assert-True ($audioBlock.Contains('private void CaptureKickableKickAudio(KickableBinding binding, int requesterSlot)')) `
    'capture takes the real requester slot'
Assert-True ($audioBlock.Contains('if (!hosting || IsClient || !sessionStarted) return;')) 'capture is host-only'
Assert-True ($audioBlock.Contains('if (!IsClient) return;')) 'the host never consumes its own network audio'
Assert-True (-not $audioBlock.Contains('FlippableCover')) 'replay never touches the FlippableCover source'

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
# -noconfig 下 csc 不自动引 System.dll，必须显式引用（与现有离线套件同一习惯）。
$system = Join-Path (Split-Path -Parent $csc) 'System.dll'
if (-not (Test-Path -LiteralPath $system)) { throw ('Missing System.dll reference: ' + $system) }
$exe = Join-Path $out 'KickableKickAudioOriginTests.exe'
$sources = @($fixtureOut, (Join-Path $SourceDirectory 'EtgMultiplayerKickableKickAudioWire.cs'),
    (Join-Path $SourceDirectory 'EtgMultiplayerKickableWire.cs'),
    (Join-Path $SourceDirectory 'EtgMultiplayerOwnedAudioEmitter.cs'), (Join-Path $out 'MagicStub.cs'))
$compile = & $csc /nologo /noconfig /utf8output /codepage:65001 /langversion:5 "/out:$exe" "/reference:$system" $sources 2>&1
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output }
$runExit = $null
$run = @()
if ($compileExit -eq 0) {
    $run = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $runExit = $LASTEXITCODE
    $run | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
    if ($runExit -ne 0) {
        # 基线的期望红灯长这样：'host-local Interact is captured for observers'。
        $first = if ($run.Count -gt 0) { ([string]$run[0]) -replace '^FAIL\s+', '' } else { 'test executable exited non-zero' }
        Assert-True $false $first
    }
}
$passed = ($compileExit -eq 0) -and ($runExit -eq 0) -and ($failures.Count -eq 0)
[ordered]@{
    passed = $passed
    compileExit = $compileExit
    testExit = $runExit
    failures = @($failures)
    source = $SourceDirectory
    generated = $fixtureOut
    nativeUnityExecution = $false
    scope = 'source-bound model regression for #642 origin capture; no product build, no game launch'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$run | Write-Output
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('KICKABLE-KICK-AUDIO-ORIGIN FAILED: ' + $out)
}
Write-Output ('KICKABLE-KICK-AUDIO-ORIGIN PASS source=' + $SourceDirectory + ' output=' + $out)
