#Requires -Version 7.0
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) {
    if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory }
    else { Join-Path $project $OutputDirectory }
} else {
    Join-Path $project ('build/cooppast-duel-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($run)
if (Test-Path -LiteralPath $run) { throw 'OutputDirectory must be fresh.' }
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$stub = Join-Path $run 'WireProtocolStub.cs'
@'
namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; } }
'@ | Set-Content -LiteralPath $stub -Encoding utf8NoBOM
function Get-Balanced([string]$Text, [int]$Open) {
    $depth = 0
    for ($at = $Open; $at -lt $Text.Length; $at++) {
        if ($Text[$at] -eq '{') { $depth++ }
        elseif ($Text[$at] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($Open, $at - $Open + 1) }
        }
    }
    throw ('Unbalanced member body at ' + $Open)
}
function Get-ProductMember([string]$Text, [string]$Name) {
    $matches = @([regex]::Matches($Text, '(?m)^        (?:private|internal|public) (?:static )?[^\r\n;{]+?\b' +
        [regex]::Escape($Name) + '\s*\('))
    if ($matches.Count -ne 1) { throw ('Product member count: ' + $Name + ' = ' + $matches.Count) }
    $match = $matches[0]
    $open = $Text.IndexOf('{', $match.Index)
    if ($open -lt 0) { throw ('Missing body: ' + $Name) }
    return $Text.Substring($match.Index, $open - $match.Index) + (Get-Balanced $Text $open)
}
$productPath = Join-Path $project 'src/EtgMultiplayerCoopPastDuel.cs'
$product = [IO.File]::ReadAllText($productPath)
$productMembers = [Collections.Generic.List[string]]::new()
$fieldStart = $product.IndexOf('        private const string CoopPastDuelInput', [StringComparison]::Ordinal)
$methodStart = $product.IndexOf('        private void InstallCoopPastDuelHooks', [StringComparison]::Ordinal)
if ($fieldStart -lt 0 -or $methodStart -le $fieldStart) { throw 'CoopPast field block missing.' }
$productMembers.Add($product.Substring($fieldStart, $methodStart - $fieldStart).TrimEnd())
foreach ($name in @(
    'CoopPastDuelSuppressNative', 'CoopPastDuelSceneActive', 'TickCoopPastDuel',
    'TickCoopPastDuelClient', 'TickCoopPastDuelHost', 'CoopPastDuelBegin', 'CoopPastDuelChoosePair',
    'CoopPastDuelBeginNextMatch', 'CoopPastDuelResolveWinner', 'CoopPastDuelWinnerOnDisconnect',
    'CoopPastDuelFinalizeWinner', 'CoopPastDuelEnterOutro', 'CoopPastDuelCompleteFinal',
    'CoopPastDuelRefreshAliveMask', 'CoopPastDuelAliveCount', 'CoopPastDuelAliveWinner',
    'CoopPastDuelConnectedMask', 'CoopPastDuelBroadcastState', 'CoopPastDuelBroadcast',
    'HandleCoopPastDuel', 'CoopPastDuelApplyAuthorizedHit', 'CoopPastDuelApplyDamage',
    'CoopPastDuelClaimsDeath', 'CoopPastDuelSlotDead', 'CoopPastDuelScanHostHits',
    'CoopPastDuelScanShot', 'CoopPastDuelShotPosition', 'CoopPastDuelShotDamage',
    'CoopPastDuelTargetBox', 'CoopPastDuelApplyLocalRole', 'CoopPastDuelPresentIntro',
    'CoopPastDuelPresentOutro', 'CoopPastDuelPairCenter', 'CoopPastDuelRequestSettlement',
    'CoopPastDuelUnlockPastConversation',
    'ClearCoopPastDuel')) {
    $productMembers.Add((Get-ProductMember $product $name))
}
$lifecycleProduct = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerLifecycle.cs'))
$productMembers.Add((Get-ProductMember $lifecycleProduct 'RequestVictorySettlement'))
$runtimeGenerated = Join-Path $run 'CoopPastDuelProductMembers.cs'
$runtimeText = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
static partial void OnCoopPastDuelPlayerRestored(object playerBody);
'@ + "`n" + ($productMembers -join "`n") + "`n} }`n"
[IO.File]::WriteAllText($runtimeGenerated, $runtimeText, [Text.UTF8Encoding]::new($false))
$runtimeSources = @(
    (Join-Path $project 'src/EtgMultiplayerCoopPastDuelWire.cs'),
    (Join-Path $project 'src/EtgMultiplayerCoopPastDuelRules.cs'),
    $runtimeGenerated,
    (Join-Path $PSScriptRoot 'CoopPastDuelRuntimeTests.cs'))
$wireSources = @(
    (Join-Path $project 'src/EtgMultiplayerCoopPastDuelWire.cs'),
    (Join-Path $PSScriptRoot 'CoopPastDuelWireTests.cs'),
    $stub)
$stateSources = @(
    (Join-Path $project 'src/EtgMultiplayerCoopPastDuelRules.cs'),
    (Join-Path $PSScriptRoot 'CoopPastDuelStateTests.cs'))
foreach ($case in @(
    @{ Name = 'CoopPastDuelWireTests'; Sources = $wireSources },
    @{ Name = 'CoopPastDuelStateTests'; Sources = $stateSources },
    @{ Name = 'CoopPastDuelRuntimeTests'; Sources = $runtimeSources })) {
    $exe = Join-Path $run ($case.Name + '.exe')
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$framework\mscorlib.dll" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
        @($case.Sources)
    if ($LASTEXITCODE -ne 0) { throw ('COMPILE_FAILED(' + $case.Name + ')') }
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $run ($case.Name + '.log'))
    if ($LASTEXITCODE -ne 0) { throw ('TEST_FAILED(' + $case.Name + ')') }
}
Write-Output ('COOPPAST_DUEL_EVIDENCE ' + $run)
exit 0
