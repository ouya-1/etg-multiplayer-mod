#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$SourceRevision = '',
    [switch]$WithoutConsumers,
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) ('build/reward-passive-consumers-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_WORKTREE' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = Join-Path $game 'multiplayer_mod/decompiled'
$core = Join-Path $game 'BepInEx/core'
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Read-Product([string]$file) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $file)) }
    $text = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$file")
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
    return $text -join "`n"
}
function Parse-Source([string]$text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot() }
function Member($root, [string]$name) {
    $found = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -gt 0)
    })
    if ($found.Count -ne 1) { throw "MEMBER_NOT_UNIQUE $name" }
    return $found[0]
}
$world = Parse-Source (Read-Product 'EtgMultiplayerWorldLoot.cs')
$clover = Parse-Source (Read-Product 'EtgMultiplayerClover.cs')
$mod = Parse-Source (Read-Product 'EtgMultiplayerMod.cs')
$session = Parse-Source (Read-Product 'EtgMultiplayerSession.cs')
$identity = Parse-Source (Read-Product 'EtgMultiplayerIdentity.cs')
$product = 'using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
foreach ($name in @('WorldRewardPassiveFlag', 'WorldRewardPassiveTranspiler')) { $product += (Member $world $name).ToFullString() }
foreach ($name in @('HandleCloverReport', 'MsgCloverReport', 'CloverHoldingFlag', 'ChestFriendshipHoldingFlag', 'BankBagHoldingFlag')) { $product += (Member $clover $name).ToFullString() }
$product += (Member $mod 'Magic').ToFullString() + (Member $session 'PeerTimeout').ToFullString() + (Member $identity 'ProtocolRevision').ToFullString()
$peer = @($mod.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Peer' })
if ($peer.Count -ne 1) { throw 'PEER_NOT_UNIQUE' }
$product += 'private sealed class Peer {'
$peerFields = @('assignedSlot', 'lastRx', 'recoveryRequired', 'transportRecoveryPending', 'hasClover', 'hasChestFriendship', 'hasBankBag', 'cloverSequence')
$product += (($peerFields | ForEach-Object { (Member $peer[0] $_).ToFullString() } | Select-Object -Unique) -join "`n")
$product += '}}}'
$protocol = Parse-Source (Read-Product 'EtgMultiplayerProtocol.cs')
$product += 'namespace EtgMultiplayer { public static class WireProtocol {' + (Member $protocol 'Revision').ToFullString() + '}}'
$roomSource = [IO.File]::ReadAllText((Join-Path $decompiled 'Dungeonator/RoomHandler.cs'))
$room = Member (Parse-Source $roomSource) 'HandleRoomClearReward'
$typeBlock = @($room.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'flag2' -and $_.Statement.ToString().Contains('float num4 =')
})
if ($typeBlock.Count -ne 1) { throw 'ROOM_TYPE_SLICE_NOT_UNIQUE' }
$roomPrefix = $roomSource.Substring($room.SpanStart, $typeBlock[0].Span.End - $room.SpanStart)
$actorSource = [IO.File]::ReadAllText((Join-Path $decompiled 'AIActor.cs'))
$pinata = Member (Parse-Source $actorSource) 'HandleLootPinata'
$simpleDrops = @($pinata.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'AdditionalSimpleItemDrops.Count > 0'
})
if ($simpleDrops.Count -ne 1) { throw 'PINATA_CURRENCY_SLICE_NOT_UNIQUE' }
$pinataPrefix = $actorSource.Substring($pinata.SpanStart, $simpleDrops[0].SpanStart - $pinata.SpanStart)
$pinataPrefix = $pinataPrefix.Replace('isMetaCurrency: true, value', 'true, value')
$noInline = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
$native = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; '
$native += 'namespace Dungeonator { public partial class RoomHandler {' + $noInline + $roomPrefix + 'RewardSelected = true; RewardIsSingle = flag2; }}}}'
$native += 'public partial class AIActor {' + $noInline + $pinataPrefix + '}}'
$passive = Parse-Source ([IO.File]::ReadAllText((Join-Path $decompiled 'PassiveItem.cs')))
$native += 'public partial class PassiveItem {' + (Member $passive 'IsFlagSetAtAll').ToFullString() + (Member $passive 'IsFlagSetForCharacter').ToFullString() + '}'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$report = [ordered]@{status='INCOMPLETE'; source=$sourceRoot; sourceRevision=$SourceRevision; withoutConsumers=$WithoutConsumers.IsPresent;
    checks=$null; failures=$null; errors=$null; failedChecks=@(); negativeControlDetected=$false; failure=$null;
    boundary='Actual product consumer and report receiver; Harmony on native source slices; Cecil on game IL. Controlled peers; no network admission, Unity or full native methods.';
    output=$output; cleanup='NOT_RUN'}
$generated = @('product.cs', 'native.cs', 'consumer.exe') + $dependencies
Write-Output "REWARD_PASSIVE_CONSUMERS_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$outputOwner = (Get-Acl -LiteralPath $output).Owner
try {
    $productPath = Join-Path $output 'product.cs'
    $nativePath = Join-Path $output 'native.cs'
    $executablePath = Join-Path $output 'consumer.exe'
    $harmonyPath = Join-Path $output '0Harmony.dll'
    $cecilPath = Join-Path $output 'Mono.Cecil.dll'
    [IO.File]::WriteAllText($productPath, $product)
    [IO.File]::WriteAllText($nativePath, $native)
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('-nologo', '-utf8output', '-langversion:5', '-optimize-', ('-out:' + $executablePath),
        ('-r:' + $harmonyPath), ('-r:' + $cecilPath),
        $productPath, $nativePath, (Join-Path $PSScriptRoot 'RewardPassiveConsumerTests.cs'))
    $report.compiler = $compiler
    $report.compilerArguments = $arguments
    $compile = & $compiler @arguments 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "CONSUMER_COMPILE_FAILED $compile" }
    $variant = if ($WithoutConsumers) { 'without-consumers' } else { 'current' }
    $log = & $executablePath (Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll') $variant 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $output 'behavior.log') -Encoding utf8
    Write-Host $log
    $summary = [regex]::Match($log, '(?m)^REWARD-PASSIVE-CONSUMERS checks=(\d+) failures=(\d+) errors=(\d+) completed=1\r?$')
    if (-not $summary.Success -or $log -match '(?m)^ERROR ') { throw 'CONSUMER_EXCEPTION_OR_INCOMPLETE' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.errors = [int]$summary.Groups[3].Value
    $report.failedChecks = @($log -split '\r?\n' | Where-Object { $_ -match '^FAIL ' })
    if ($report.errors -ne 0 -or $report.failures -ne $report.failedChecks.Count -or $exitCode -notin @(0, 1) -or
        (($exitCode -eq 0) -ne ($report.failures -eq 0))) { throw 'CONSUMER_RESULT_INCONSISTENT' }
    if ($WithoutConsumers) {
        $required = @('FAIL room remote ring preserves native half minimum', 'FAIL boss remote bag doubles ordinary coins once', 'FAIL nonboss remote bag doubles ordinary coins once')
        $report.negativeControlDetected = @($required | Where-Object { $_ -notin $report.failedChecks }).Count -eq 0
        if (-not $report.negativeControlDetected) { throw 'CONSUMER_NEGATIVE_CONTROL_NOT_BEHAVIORAL' }
        $report.status = 'FAILED'
    } elseif ($exitCode -eq 0) { $report.status = 'PASS' } else { throw 'CONSUMER_CURRENT_FAILED' }
} catch { $report.status = 'FAILED'; $report.failure = $_.Exception.Message; throw }
finally {
    try {
        if ((Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $output
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($name in $generated) {
            $path = [IO.Path]::GetFullPath((Join-Path $output $name))
            if ([IO.Path]::GetDirectoryName($path) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally { $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
}
if ($report.status -ne 'PASS') { exit 1 }
