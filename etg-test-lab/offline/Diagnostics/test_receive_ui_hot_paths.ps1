#requires -Version 7.0
param([ValidatePattern('^[a-fA-F0-9]{7,40}$')][string]$Baseline, [switch]$TraceSteps)
$ErrorActionPreference = 'Stop'
if ($env:DOTNET_TieredCompilation -ne '0') {
    $previous = $env:DOTNET_TieredCompilation
    try {
        $env:DOTNET_TieredCompilation = '0'
        $options = @()
        if ($Baseline) { $options += '-Baseline', $Baseline }
        if ($TraceSteps) { $options += '-TraceSteps' }
        & "$PSHOME/pwsh" -NoProfile -NonInteractive -File $PSCommandPath @options
        if ($LASTEXITCODE) { throw "Receive/UI probe failed ($LASTEXITCODE)" }
    } finally { $env:DOTNET_TieredCompilation = $previous }
    return
}
$repo = [IO.Path]::GetFullPath("$PSScriptRoot/../../..")
. "$repo/tools/test_input_index.ps1"
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
if ($Baseline) {
    $revision = git --no-lazy-fetch -C $repo rev-parse --verify "$Baseline^{commit}"
    if ($LASTEXITCODE) { throw "Unknown local baseline $Baseline" }
    $parse = $parse.WithPreprocessorSymbols([string[]]@('BASELINE'))
}
function Source([string]$path) {
    if (!$Baseline) { return [IO.File]::ReadAllText((Get-TestInputPlainItem "$repo/src/$path").FullName) }
    $lines = git --no-lazy-fetch -C $repo show --no-textconv --no-ext-diff "${revision}:src/$path"
    if ($LASTEXITCODE) { throw "Missing $path at $revision" }
    $lines -join "`n"
}
function ProductType([string]$path, [string]$name = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $path), $parse)
    $types = @($tree.GetRoot().Members[0].Members.Where({ $_.Identifier.ValueText -ceq $name }))
    if ($types.Count -ne 1) { throw "Missing/ambiguous $path $name" }
    $types[0]
}
function Members($type, [string[]]$names) {
    foreach ($name in $names) {
        $found = @($type.Members.Where({ $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name }))
        if ($found.Count -ne 1) { throw "Missing/ambiguous $($type.Identifier).$name" }
        $found[0].ToString()
    }
}
$items = 'Gameplay/ItemsAndOther'
$hooks = ProductType 'Gameplay/Combat/EtgMultiplayerMasteryStatusAndCollisionHooks.cs'
$drop = ProductType "$items/UI/EtgMultiplayerMinimapDockDrop.cs"
$plugin = ProductType 'Runtime/EtgMultiplayerMod.cs'
$log = ProductType 'Runtime/EtgMultiplayerModLoggingShutdown.cs' ShutdownLogFlow
$panel = $plugin.Members.Where({ $_.Identifier.ValueText -ceq 'OnGUI' })[0].DescendantNodes().Where({
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $_.ToString().Contains('GUI.Window(WindowId') -and
    $_.Statements[0].ToString().StartsWith('Rect win =')
})
if ($panel.Count -ne 1) { throw 'Missing panel window call' }
$dropText = $drop.Members.Where({ $_.Identifier.ValueText -ceq 'DrawDropInfoPanel' })[0].Body.Statements.Where({
    [string]$_.Condition -in 'needsScroll && scrollCueHeight > 0f','showCycleHint' -or $_.ToString().StartsWith('string hideHint =')
})
$projection = @(
    'using System; using System.Collections.Generic; using System.Text; using UnityEngine; namespace EtgMultiplayer {'
    'internal sealed class ShutdownLogFlow {'
    Members $log State,ShouldReport,ShouldLog
    '}'
    'static class PlayerNamePresentation {'
    Members (ProductType "$items/UI/EtgMultiplayerNames.cs" PlayerNamePresentation) SlotLabels
    '}'
    'static class DropInfoText {'
    Members (ProductType "$items/UI/EtgMultiplayerDropInfoText.cs" DropInfoText) HideHint
    '}'
    foreach ($wire in 'CrestOfferingWire','NpcOxSourceWire') {
        "static class $wire {"
        Members (ProductType "Networking/EtgMultiplayer$wire.cs" $wire) Message
        '}'
    }
    'static class NpcTradeWire {'
    Members (ProductType 'Networking/NpcTradeWire.cs' NpcTradeWire) Request
    '} public partial class EtgMultiplayerPlugin {'
    Members $plugin PluginVersion,MaxPeers,WindowId
    Members (ProductType 'Session/EtgMultiplayerLifecycle.cs') CoopSlotConnected
    Members (ProductType 'World/EtgMultiplayerNpcCoopFixes.cs') MsgNpcTradeRequest,MsgNpcTradeReply
    Members $hooks ScopedTeamSynergy,RemoteHasLoadoutSynergy
    Members $drop DropInfoRow,DropInfoHeaderTag,DropInfoSelectionText,DrawDropInfoIcon,dropInfoState
    Members (ProductType "$items/UI/EtgMultiplayerMinimapDockTooltip.cs") DrawMinimapDockTooltipIcon
    Members (ProductType "$items/UI/EtgMultiplayerDropInfoToggle.cs" DropInfoToggleBinding) DropInfoHideHintText
    'void DropHints(bool needsScroll, bool showCycleHint) {'
    'const float scrollCueHeight = 10, pad = 4, scrollCueTop = 50, fullWidth = 160, bodyTotal = 150, viewportHeight = 80, footerStart = 100, unit = 1, scale = 1, hintHeight = 15; Rect panel = new Rect();'
    $dropText | ForEach-Object { $_.ToString() }
    '} private sealed class DropInfoPanelState {'
    $panelState = $drop.Members.Where({ $_.Identifier.ValueText -ceq 'DropInfoPanelState' })[0]
    Members $panelState dropInfoScroll,dropInfoIconMissing
    if (!$Baseline) { Members $panelState tagTitle,tagCount,hideKey,english }
    '}'
    if (!$Baseline) {
        Members $plugin panelWindow,panelTitle
        Members $hooks SynergyEquipment,synergyEquipment,CountEquipped
    }
    'void Panel(Rect win) {'
    $panel[0].Statements | Select-Object -Skip 1 | ForEach-Object { $_.ToString() }
    '}'
    Members (ProductType 'Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs') SettlementViewRow
    Members (ProductType 'Gameplay/Combat/EtgMultiplayerProjectileReflectionNative.cs') NativeReflectionQuarantine,nativeReflectionQuarantines,FindNativeReflectionQuarantine
    Members (ProductType 'Diagnostics/EtgMultiplayerProfiler.cs') Bump
    Members (ProductType 'Diagnostics/EtgMultiplayerPerfSwitches.cs') TickLog,ModLoggingShutdownTailState,modLoggingShutdownTail,StatusLogSample,LogStatusSample
    Members (ProductType 'Session/EtgMultiplayerReconnect.cs') recoveryReceiveQueue,QueueRecoveryReceive,TickRecoveryReceive
    '}}'
) -join "`n"
$sdk = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../Networking/SteamLegacyDeliveryTests.cs"), $parse)
$transport = Source 'Networking/EtgMultiplayerTransport.cs'
if ($TraceSteps) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($transport,$parse).GetRoot()
    $pool = $root.Members[0].Members.Where({ $_.Identifier.ValueText -ceq 'ReceivedPacketPool' })[0]
    $lookup = $pool.Members.Where({ $_.Identifier.ValueText -ceq 'BucketIndex' })[0]
    $transport = $transport.Insert($lookup.Body.OpenBraceToken.Span.End,'EtgMultiplayerPlugin.bucketLookups++;')
}
$sources = @(
    $transport
    foreach ($unit in 'SteamLobby','Protocol','ReliableStream','SteamTransport') { Source "Networking/EtgMultiplayer$unit.cs" }
    Source 'Session/EtgMultiplayerRecoveryReceive.cs'
    Source "$items/Loot/EtgMultiplayerPersonalLootDedupRules.cs"
    Source "$items/Coop/EtgMultiplayerTeamSettlement.cs"
    'using System; using System.Collections.Generic; ' + $sdk.GetRoot().Members.Where({ $_.Name.ToString() -ceq 'Steamworks' })[0].ToString()
    $projection
    [IO.File]::ReadAllText("$PSScriptRoot/ReceiveHotPaths.cs")
    [IO.File]::ReadAllText("$PSScriptRoot/TeamUiHotPaths.cs")
)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($sources | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($_, $parse)
})
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReceiveUi', $trees, $refs, $options)
$stream = [IO.MemoryStream]::new()
$result = $compiler.Emit($stream)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error | Select-Object -First 24) -join "`n") }
$type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
$stream.Dispose()
"source=$(if ($Baseline) {$revision} else {'working-tree'}); pid=$PID; CLR=$([Environment]::Version); C#5 Release; DOTNET_TieredCompilation=0; traceSteps=$TraceSteps"
$type::Run()
