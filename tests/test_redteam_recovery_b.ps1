#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (!$output.StartsWith((Join-Path $repo 'build') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $output)) { throw 'Use a fresh directory inside this worktree build root.' }
$null = New-Item -ItemType Directory -Path $output
$projection = Join-Path $output 'ProductMembers.cs'
& (Join-Path $repo 'tools/extract_product_members.ps1') -Source (Join-Path $repo 'src') -Out $projection -Members @{
    'EtgMultiplayerHostContinuation.cs' = @('FindAbsentHostSeat','ReleaseAbsentHostSeat')
    'EtgMultiplayerWorld.cs' = @('TryGetClientWorldSender')
    'EtgMultiplayerTerminalCoordination.cs' = @('hostVictoryReceived','clientEndingStartDeadline','clientVictoryPageOpening',
        'clientEndingReplayAborted','hostVictoryOutcomePackets','terminalSettlementPhase','ClientEndingReplayRequired',
        'ClientEndingReplayReady','ReceiveHostVictoryOutcome','TryCompleteClientVictory','TickTerminalCoordination','ResetTerminalCoordination')
    'EtgMultiplayerActiveEffects.cs' = @('ClearLocalActiveItemBinding','ClearActiveItemSlotReceipts','ActiveItemHealKey',
        'MarkActiveItemHealApplied','activeItemHealAppliedKeys','activeItemAckPackets','activeItemAckOrder','activeItemUseOrdinal','activeItemLocalBoundSlot',
        'lastActiveItemRequestPacket','lastActiveItemRequestByProfile','DamageCreditDiagnostic','damageCreditDiagnostic',
        'ActiveItemDamageCreditLast','RecordDamageCredit')
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dll = Join-Path $output 'RedteamRecoveryBTests.dll'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 -optimize+ -target:library "-out:$dll" $projection `
    (Join-Path $PSScriptRoot 'RedteamRecoveryBTests.cs')
if ($LASTEXITCODE) { throw 'Recovery Batch B product projection failed to compile.' }
$method = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunRedteamRecoveryB')
$method.Invoke($null, $null)
