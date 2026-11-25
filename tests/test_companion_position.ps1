param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$SourceRevision = '',
    [switch]$CompileOnly
)

. (Join-Path $PSScriptRoot 'CompanionFixture.ps1')
$members = @('IsCompanionOrbital', 'ReadLocalCompanionState', 'ReadLocalCompanionHoverState',
    'PrepareCompanionDefinition', 'TryCompanionOrbitalVariantBytes', 'SendCompanionState', 'SendCompanionEnds',
    'HandleCompanionState', 'HandleCompanionEnds', 'TryAcceptCompanionPacket', 'CompanionCursorCurrent',
    'ApplyCompanionRecord', 'ApplyCompanionHoverRecord', 'ReadCompanionProxySettings', 'TickCompanionProxies',
    'DriveCompanionProxy', 'DriveCompanionHoverProxy', 'AdvanceCompanionFrame', 'CompanionFrameDrift',
    'ApplyCompanionFrame', 'ReadAscii', 'DestroyCompanionProxy', 'SetCompanionProxyVisible')
$constants = @('MsgCompanionState', 'MsgCompanionEnds', 'CompanionKindActor', 'CompanionKindOrbital',
    'CompanionKindOrbitalUpgrade', 'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionOrbitQuantum',
    'CompanionDefinitionResendSeconds', 'CompanionIdentityGraceSeconds', 'CompanionProxyGraceSeconds')
Invoke-CompanionFixture -OutputDirectory $OutputDirectory -SourceDirectory $SourceDirectory -SourceRevision $SourceRevision `
    -Methods $members -Classes @('LocalCompanion', 'CompanionProxy', 'CompanionCursor') -Constants $constants `
    -Fields @('companionPublishable', 'companionCursors', 'companionLuteVfxField', 'companionOrbitalLuteVfxField') `
    -Fixtures @((Join-Path $PSScriptRoot 'CompanionPositionTests.cs')) -Entry 'CompanionPositionEntry' `
    -Summary 'COMPANION_POSITION' -Issue 1677 -CompileOnly:$CompileOnly -SharedBoundaries `
    -Scope 'Actual source sample/definition/send/shape/Handle/Apply/playout/Drive/Ends/settings/lease methods. TickCount is a scripted CLR clock in the product namespace; Unity/Brave clocks, objects, resource lookup, prefab construction and packet delivery are boundaries. No product motion reimplementation, Unity, native Update, network or pixels.'
