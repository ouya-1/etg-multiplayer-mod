#requires -Version 7.0
# Keep both physical Harmony names in their original file. Registration locations are distinct.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../../src'
$shopPath = [IO.Path]::GetFullPath((Join-Path $src 'World/EtgMultiplayerShopStealable.cs'))
$shop = [IO.File]::ReadAllText($shopPath)
# W17-19 placed the currency flow and its income provider in this physical partial.
# Exclude only those unrelated members; the hook bodies, class shell and core stay verbatim.
. (Join-Path $PSScriptRoot '../../../../tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles $shopPath
$partial = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin').Node
$shopSlice = $shop
foreach ($member in ($partial.Members | Sort-Object { $_.FullSpan.Start } -Descending)) {
    $declaration = $member.ToString()
    if ($declaration -notmatch 'ShopStealable' -and
        ($declaration -cmatch '\bCurrencyBaselineFlow\.' -or $member.Identifier.ValueText -ceq 'IncomeDomainProvider')) {
        $shopSlice = $shopSlice.Remove($member.FullSpan.Start, $member.FullSpan.Length)
    }
}
$active = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs'))
$trap = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerMasteryTrapAndReplayHooks.cs'))
function Require-One([string]$source, [string]$literal) {
    if ([regex]::Matches(($source -replace '\s+', ''), [regex]::Escape(($literal -replace '\s+', ''))).Count -ne 1) {
        throw "Missing or duplicate contract: $literal"
    }
}
Require-One $active 'harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, "HostShopStealableSyncPostfix"));'
Require-One $trap 'harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayShopStealableTrapPrefix"));'
Require-One $shopSlice 'public partial class EtgMultiplayerPlugin { private static void HostShopStealableSyncPostfix(BaseShopController __instance) { PublishShopStealableUpdate(Instance, __instance); } private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result) { return ReplayShopStealableTrap(__instance, packet, ref __result); } }'
Require-One $shop 'internal sealed class ShopStealableCore'
Require-One $active 'private readonly ShopStealableCore shopStealable = new ShopStealableCore(ShopStealableTrapId);'
$leaf = [regex]::Match($shop,'(?ms)^    internal sealed class ShopStealableCore\b.*?^    \}').Value
if (!$leaf -or $leaf -match '\b(?:static|EtgMultiplayerPlugin|EnvironmentState|Harmony|byte\[\]|Instance)\b') { throw 'Core has runtime, global state or plugin dependencies.' }
Require-One $leaf 'private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();'
Require-One $leaf 'private int hostShopStealableFloor = int.MinValue;'
if ($active -match '\bhostShopStealable(State|Floor)\b') { throw 'State escaped the namespace core.' }
# Run the unchanged Stage 4.3 fixture, with all its adapter checks and C# cases.
# Only its raw read of this one co-located source gets the Roslyn slice above.
& {
    function Get-Content([switch]$Raw, [string]$LiteralPath) {
        if ($Raw -and [IO.Path]::GetFullPath($LiteralPath) -eq $shopPath) { return $shopSlice }
        Microsoft.PowerShell.Management\Get-Content @PSBoundParameters
    }
    & (Join-Path $PSScriptRoot '../../World/test_stage4_3_shop_stealable.ps1')
}
Write-Output 'PASS W6-06: both original Harmony forwarders and registrations, per-instance owner, C#5 host/replay fixture.'
