param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceRevision = '',
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$CompileOnly
)

. (Join-Path $PSScriptRoot 'CompanionFixture.ps1')
$members = @('TickCompanions', 'TickCompanionProxies', 'IsCompanionOrbital', 'ReadLocalCompanionState',
    'SendCompanionChannel', 'SendCompanionState', 'ApplyCompanionRecord', 'DriveCompanionProxy',
    'AdvanceCompanionFrame', 'CompanionFrameDrift', 'ApplyCompanionFrame', 'ReadAscii',
    'DestroyCompanionProxy', 'SetCompanionProxyVisible')
$constants = @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
    'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionOrbitQuantum', 'CompanionStateInterval',
    'CompanionDefinitionResendSeconds', 'CompanionIdentityGraceSeconds', 'CompanionProxyGraceSeconds')
Invoke-CompanionFixture -OutputDirectory $OutputDirectory -SourceDirectory $SourceDirectory -SourceRevision $SourceRevision `
    -Methods $members -Classes @('LocalCompanion', 'CompanionProxy') -Constants $constants `
    -Fields @('companionPublishable', 'companionLuteVfxField', 'companionOrbitalLuteVfxField') `
    -Fixtures @((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'), (Join-Path $PSScriptRoot 'audit4-enemy-companion-clock.cs')) `
    -Entry 'Audit4EnemyCompanionClockTests' -Summary 'AUDIT4_ENEMY_COMPANION_CLOCK' -Issue 1677 -CompileOnly:$CompileOnly
