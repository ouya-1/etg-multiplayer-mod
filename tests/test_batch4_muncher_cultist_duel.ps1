function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$passed = 0
$failed = 0

function Assert-True([string]$name, [bool]$cond) {
    if ($cond) {
        $script:passed++
    } else {
        Write-Host "FAIL: $name" -ForegroundColor Red
        $script:failed++
    }
}

$paySrc   = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerNpcGunPayment.cs')
$actSrc   = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerNpcGunActions.cs')
$ctrSrc   = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerNpcContributions.cs')
$origSrc  = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerNpcRewardOrigin.cs')
$persSrc  = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerNpcPersonalRewards.cs')
$duelSrc  = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerCoopPastDuel.cs')
$shadSrc  = Get-Content -Raw (Resolve-EtgmSrc $root 'EtgMultiplayerShadowPlayer.cs')

# --- 1. Gun Muncher independence (Witch Cauldron remains shared) ---
Assert-True 'NpcGunPayment: GunberMuncherController not hooked for shared payment' `
    ($paySrc -notmatch 'Patch\(\s*AccessTools\.Method\(typeof\(GunberMuncherController\)')
Assert-True 'NpcGunPayment: WitchCauldronController payment hook preserved' `
    ($paySrc -match 'typeof\(WitchCauldronController\)' -and $paySrc -match 'TossPlayerEquippedGun')

Assert-True 'NpcGunActions: MunchCurrentGun not gated by cross-player admission' `
    ($actSrc -notmatch 'DeclaredMethod\(typeof\(MunchCurrentGun\)')
Assert-True 'NpcGunActions: WitchCauldronController TossCurrentGunInPot preserved' `
    ($actSrc -match 'DeclaredMethod\(typeof\(TossCurrentGunInPot\),\s*"OnEnter"')

Assert-True 'NpcContributions: GunberMuncherController DoReward not hooked for shared contributions' `
    ($ctrSrc -notmatch 'typeof\(GunberMuncherController\).*DoReward')
Assert-True 'NpcContributions: WitchCauldronController DelayedItemSpawn preserved' `
    ($ctrSrc -match 'typeof\(WitchCauldronController\)' -and $ctrSrc -match 'DelayedItemSpawn')

Assert-True 'NpcRewardOrigin: GunberMuncherController DoReward not tagged with shared npcRewardOrigins' `
    ($origSrc -notmatch 'typeof\(GunberMuncherController\).*DoReward')
Assert-True 'NpcRewardOrigin: WitchCauldronController DelayedItemSpawn origin preserved' `
    ($origSrc -match 'typeof\(WitchCauldronController\)' -and $origSrc -match 'DelayedItemSpawn')

# --- 2. Gun Muncher personal reward hook (pickable + drop-and-share) ---
Assert-True 'NpcPersonalRewards: InstallNpcMuncherPersonalRewardHook installed' `
    ($persSrc -match 'InstallNpcMuncherPersonalRewardHook\(harmony,\s*hooks\)')
Assert-True 'NpcPersonalRewards: patches GunberMuncherController <DoReward> MoveNext' `
    ($persSrc -match 'typeof\(GunberMuncherController\)\.GetNestedTypes' -and $persSrc -match '<DoReward>')
Assert-True 'NpcPersonalRewards: scopes npcPersonalSpawnPlayer via NpcPersonalServicePlayer' `
    ($persSrc -match 'NpcMuncherPersonalRewardPrefix' -and $persSrc -match 'NpcPersonalServicePlayer\(player\)')
Assert-True 'NpcPersonalRewards: restores npcPersonalSpawnPlayer and owner in finalizer' `
    ($persSrc -match 'NpcMuncherPersonalRewardFinalizer' -and $persSrc -match 'npcPersonalSpawnPlayer\s*=\s*__state\.Player' -and $persSrc -match 'npcPersonalSpawnOwner\s*=\s*__state\.Owner')
Assert-True 'NpcPersonalRewards: picked-up gun clears NpcPersonalSource so F-drop shares' `
    ($persSrc -match 'HasBeenPickedUp')

# --- 3. Cultist Past duel victim-authoritative projectile hit detection ---
Assert-True 'CoopPastDuel: Client uses ScanIncomingDuelTeammateShots(true)' `
    ($duelSrc -match 'ScanIncomingDuelTeammateShots\(true\)')
Assert-True 'CoopPastDuel: Host uses ScanIncomingDuelTeammateShots(false)' `
    ($duelSrc -match 'ScanIncomingDuelTeammateShots\(false\)')
Assert-True 'CoopPastDuel: ScanLocalDuelProjectilesAndReport no longer called in fight loops' `
    ($duelSrc -notmatch 'ScanLocalDuelProjectilesAndReport\(\s*(true|false)\s*\)')
Assert-True 'CoopPastDuel: checks local PrimaryPlayer dodge-roll and IsVulnerable' `
    ($duelSrc -match '!localPlayer\.IsDodgeRolling\s*&&\s*localPlayer\.healthHaver\.IsVulnerable')
Assert-True 'CoopPastDuel: skips own shots (ownerSlot == localSlot)' `
    ($duelSrc -match 'if\s*\(ownerSlot\s*==\s*localSlot\)\s*continue')
Assert-True 'CoopPastDuel: reports hit with Attacker = ownerSlot and Target = localSlot' `
    ($duelSrc -match 'Attacker\s*=\s*ownerSlot' -and $duelSrc -match 'Target\s*=\s*localSlot')
Assert-True 'CoopPastDuel: uplink validates victim self-report for AttackProjectile' `
    ($duelSrc -match 'pkt\.AttackKind\s*==\s*CoopPastDuelWire\.AttackProjectile' -and $duelSrc -match 'pkt\.Target\s*==\s*senderSlot\s*&&\s*pkt\.Attacker\s*!=\s*senderSlot')
Assert-True 'CoopPastDuel: uplink still requires attacker == senderSlot for non-projectile attacks' `
    ($duelSrc -match ':\s*\(pkt\.Attacker\s*==\s*senderSlot\)')
Assert-True 'ShadowPlayer: ShadowPlayerGunsEnabled disabled during active Cultist Past duel' `
    ($shadSrc -match 'cfgShadowPlayerGuns\.Value\s*&&\s*!coopPastDuelActive')
Assert-True 'CoopPastDuel: non-piercing attacker projectiles retired on authoritative hit' `
    ($duelSrc -match 'RetireLocalDuelProjectileOnHit\(hit\.ShotId\)' -and $duelSrc -match 'RetireLocalDuelProjectileOnHit\(pkt\.ShotId\)')
Assert-True 'CoopPastDuel: blank clears localPlayerShots and latches duelBlankTerminatedShots' `
    ($duelSrc -match 'foreach \(KeyValuePair<Projectile, PlayerShot> pair in localPlayerShots\)' -and $duelSrc -match 'duelBlankTerminatedShots\.Add\(pair\.Key\)')
Assert-True 'CoopPastDuel: prunes stale duelRemoteShotStates entries' `
    ($duelSrc -match 'duelRemoteShotStates\.Count\s*>\s*teammateShots\.Count')

if ($failed -gt 0) {
    Write-Host "BATCH4_TESTS_FAILED passed=$passed failed=$failed" -ForegroundColor Red
    exit 1
}
Write-Host "BATCH4_TESTS_OK passed=$passed"
