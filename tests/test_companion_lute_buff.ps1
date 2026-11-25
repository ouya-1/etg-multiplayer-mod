param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$ExpectRegression,
    [switch]$CompileOnly
)

. (Join-Path $PSScriptRoot 'CompanionFixture.ps1')
$members = @('IsCompanionOrbital', 'ReadLocalCompanionState', 'SendCompanionChannel', 'SendCompanionState',
    'ApplyCompanionRecord', 'DriveCompanionProxy', 'AdvanceCompanionFrame', 'CompanionFrameDrift',
    'ApplyCompanionFrame', 'ReadAscii', 'DestroyCompanionProxy', 'SetCompanionProxyVisible')
$constants = @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
    'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionOrbitQuantum',
    'CompanionStateInterval', 'CompanionDefinitionResendSeconds')
Invoke-CompanionFixture -OutputDirectory $OutputDirectory -SourceDirectory $SourceDirectory -SourceRevision $BaselineRevision `
    -Methods $members -Classes @('LocalCompanion', 'CompanionProxy') -Constants $constants `
    -Fields @('companionPublishable', 'companionLuteVfxField', 'companionOrbitalLuteVfxField') `
    -Fixtures @((Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs')) -Entry 'EtgMultiplayer.EtgMultiplayerPlugin' `
    -Summary 'COMPANION_LUTE_BUFF_STATIC_CLR' -Issue 448 -CompileOnly:$CompileOnly -ExpectRegression:$ExpectRegression
