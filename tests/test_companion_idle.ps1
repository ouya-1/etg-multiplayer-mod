#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-companion-idle-'
try {
    $slice = Join-Path $run.Scratch 'CompanionIdle.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $slice -Members @{
        'EtgMultiplayerMod.cs' = @('Magic')
        'EtgMultiplayerCompanions.cs' = @('LocalCompanion','CompanionCursor','companionCursors',
            'MsgCompanionState','MsgCompanionEnds','CompanionKindHover','CompanionStateInterval',
            'CompanionDefinitionResendSeconds','CompanionProxyGraceSeconds','CompanionIdentityGraceSeconds',
            'companionLocalLive','companionPublishable','companionRemovedKeys','companionSequence',
            'companionStateTimer','companionEmptyFollowup','companionNextDefinitionAt','companionStatesSent','companionHoverProxyAwaitingAnchor',
            'companionProxies','companionProxiesLive','companionScratchSlots','companionScratchKeys',
            'CompanionStationaryIntervalSeconds','companionLastSentAt','companionSnapshotCount',
            'companionSnapshotOwner','companionSnapshotFloor','companionSnapshotBinding','companionSnapshot',
            'CreateCompanionSnapshot','CanSkipCompanionState','RememberCompanionState',
            'SendCompanionChannel','SendCompanionState','SendCompanionEnds','TryAcceptCompanionPacket',
            'HandleCompanionState','HandleCompanionEnds','CompanionCursorCurrent','TickCompanionProxies')
    }
    $sources = @($slice, (Join-Path $PSScriptRoot 'CompanionIdleTests.cs'))
    foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire','MeterWire') {
        $sources += Join-Path $source "EtgMultiplayer$name.cs"
    }
    $exe = Join-Path $run.Scratch 'CompanionIdleTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/codepage:65001','/utf8output',
        '/optimize+','/nowarn:0649,0414,0169',"/out:$exe") + $sources) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode) { throw 'Companion idle regression failed.' }
} finally {
    Remove-OfflineFixtureScratch $run
}
