#requires -Version 7
# Compile and exercise the real helper, the private owner adapter and both native hook paths.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Source([string]$relative) {
    $file = Get-Item -LiteralPath (Join-Path $root $relative) -Force
    for ($q = $file; $q; $q = if ($q.PSIsContainer) { $q.Parent } else { $q.Directory }) {
        if ($q.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked: $relative" }
    }
    [IO.File]::ReadAllText($file.FullName,[Text.UTF8Encoding]::new($false,$true))
}
$m = Source 'src/Gameplay/Combat/EtgMultiplayerMimicIntro.cs'
$b = Source 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs'
$v = Source 'src/Presentation/EtgMultiplayerEnemyVfx.cs'
$c = Source 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerCannonbalrogEyes.cs'
if (!$m.Contains('internal static class MimicIntro') -or $m -match 'EtgMultiplayerPlugin|EnemyState|ChargeOwner|Harmony') { throw 'Helper type or ownership' }
if (!$b.Contains('private sealed class ChargeOwner') -or !$b.Contains('private void RegisterChargeCandidate(int id, EnemyState state)')) { throw 'Private adapter contract' }
if (!$v.Contains('if (name == "intro_shoot" && MimicIntro.HasMimicIntro(actor)) return true;')) { throw 'Generic VFX double-play exclusion' }
if (!$c.Contains('new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CannonbalrogEyePostfix")') -or !$c.Contains('plugin.ObserveMimicIntro(id, actor)')) { throw 'Physical hook or entry' }
# This mode has its own runtime checks and does not report the independent R19C limits gate as passed.
& (Join-Path $PSScriptRoot 'test_r19_c_compatpersistentvi.ps1') -MimicOnly
