param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$ExpectRegression,
    [switch]$CompileOnly
)

. (Join-Path $PSScriptRoot 'CompanionFixture.ps1')
$members = @('IsCompanionOrbital', 'ReadLocalCompanionState', 'ApplyCompanionRecord',
    'ApplyCompanionHoverRecord', 'DriveCompanionProxy', 'DriveCompanionHoverProxy',
    'AdvanceCompanionFrame', 'CompanionFrameDrift', 'ApplyCompanionFrame', 'ReadAscii')
$constants = @('CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
    'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionOrbitQuantum')
Invoke-CompanionFixture -OutputDirectory $OutputDirectory -SourceDirectory $SourceDirectory -SourceRevision $BaselineRevision `
    -Methods $members -Classes @('LocalCompanion', 'CompanionProxy') -Constants $constants `
    -Fields @('companionLuteVfxField', 'companionOrbitalLuteVfxField') `
    -Fixtures @((Join-Path $PSScriptRoot 'CompanionSourceFlipTests.cs')) -Entry 'EtgMultiplayer.EtgMultiplayerPlugin' `
    -Summary 'COMPANION_SOURCE_FLIP_STATIC_CLR' -Issue 446 -CompileOnly:$CompileOnly -ExpectRegression:$ExpectRegression
