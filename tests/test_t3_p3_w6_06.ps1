#requires -Version 7.0
# Keep both physical Harmony names in their original file. Registration locations are distinct.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$shop = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerShopStealable.cs'))
$active = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs'))
$trap = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerMasteryTrapAndReplayHooks.cs'))
function Require-One([string]$source, [string]$literal) {
    if ([regex]::Matches(($source -replace '\s+', ''), [regex]::Escape(($literal -replace '\s+', ''))).Count -ne 1) {
        throw "Missing or duplicate contract: $literal"
    }
}
Require-One $active 'harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, "HostShopStealableSyncPostfix"));'
Require-One $trap 'harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, "TryReplayShopStealableTrapPrefix"));'
Require-One $shop 'public partial class EtgMultiplayerPlugin { private static void HostShopStealableSyncPostfix(BaseShopController __instance) { PublishShopStealableUpdate(Instance, __instance); } private static bool TryReplayShopStealableTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result) { return ReplayShopStealableTrap(__instance, packet, ref __result); } }'
Require-One $shop 'internal sealed class ShopStealableCore'
Require-One $active 'private readonly ShopStealableCore shopStealable = new ShopStealableCore(ShopStealableTrapId);'
$leaf = [regex]::Match($shop,'(?ms)^    internal sealed class ShopStealableCore\b.*?^    \}').Value
if (!$leaf -or $leaf -match '\b(?:static|EtgMultiplayerPlugin|EnvironmentState|Harmony|byte\[\]|Instance)\b') { throw 'Core has runtime, global state or plugin dependencies.' }
Require-One $leaf 'private readonly Dictionary<int, bool> hostShopStealableState = new Dictionary<int, bool>();'
Require-One $leaf 'private int hostShopStealableFloor = int.MinValue;'
if ($active -match '\bhostShopStealable(State|Floor)\b') { throw 'State escaped the namespace core.' }
& (Join-Path $PSScriptRoot 'test_stage4_3_shop_stealable.ps1')
Write-Output 'PASS W6-06: both original Harmony forwarders and registrations, per-instance owner, C#5 host/replay fixture.'
