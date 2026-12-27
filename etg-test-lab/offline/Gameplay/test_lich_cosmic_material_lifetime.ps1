#requires -Version 7
# Reuse the compiled replay, packet codec and Unity doubles from the wire regression.
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../Networking/test_t3_p3_w11_07.ps1"

$plugin = [EtgMultiplayer.EtgMultiplayerPlugin]
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$static = [Reflection.BindingFlags]'Static,NonPublic'
$packet = $plugin.GetMethod('Packet', $static)
$receive = $plugin.GetMethod('HandleLichCosmic', $instance)
$retire = $plugin.GetMethod('RestoreLichCosmic', $instance)
function New-LichClient {
    $client = [EtgMultiplayer.EtgMultiplayerPlugin]::new()
    $plugin.GetField('IsClient', $instance).SetValue($client, $true)
    $actor = $plugin.GetMethod('Actor', $static).Invoke($null, @($false))
    $enemy = [Activator]::CreateInstance($plugin.GetNestedType('EnemyState', [Reflection.BindingFlags]::NonPublic))
    $enemy.actor = $actor
    $plugin.GetField('enemyStates', $instance).GetValue($client).Add(5, $enemy)
    return $client, $actor
}

$active = $packet.Invoke($null, @(5, [uint32]1, $true, 'stars', [byte]1))
$errors = @()
foreach ($reactivate in $false, $true) {
    $client, $actor = New-LichClient
    $renderer = $actor.sprite.renderer
    $first = $renderer.sharedMaterial
    # A base shader can have neither clamp keyword set.
    $first.DisableKeyword('BRIGHTNESS_CLAMP_ON')
    $inactive = $packet.Invoke($null, @(5, [uint32]2, $false, '', [byte]0))
    $receive.Invoke($client, (,$active))
    $clone = $renderer.sharedMaterial
    $receive.Invoke($client, (,$inactive))
    if ($clone.source -ne $first -or $clone.destroys -ne 1 -or $renderer.sharedMaterial -ne $first) {
        throw 'initial material cycle failed'
    }
    if ($first.IsKeywordEnabled('BRIGHTNESS_CLAMP_ON') -or $first.IsKeywordEnabled('BRIGHTNESS_CLAMP_OFF') -or
        !$first.IsKeywordEnabled('UNRELATED')) {
        $errors += 'deactivation changed the unclamped source keywords'
    }

    # While cosmic replay is inactive, the game installs a different appearance.
    $current = [UnityEngine.Material]::new()
    $current.EnableKeyword('BRIGHTNESS_CLAMP_ON')
    $current.EnableKeyword('BRIGHTNESS_CLAMP_OFF')
    $current.EnableKeyword('UNRELATED')
    $renderer.material = $renderer.sharedMaterial = $current
    $actor.sprite.usesOverrideMaterial = $true
    $shader = [UnityEngine.Shader]::new()
    $actor.OverrideBlackPhantomShader = $shader
    if ($reactivate) {
        $again = $packet.Invoke($null, @(5, [uint32]3, $true, 'stars', [byte]0))
        $receive.Invoke($client, (,$again))
        $nextClone = $renderer.sharedMaterial
        if ($nextClone.source -ne $current) { $errors += 'reactivation cloned the stale material' }
    }
    $retire.Invoke($client, @(5))
    if ($reactivate -and $nextClone.destroys -ne 1) { $errors += 'second clone was not destroyed once' }
    if (!$current.IsKeywordEnabled('BRIGHTNESS_CLAMP_ON') -or !$current.IsKeywordEnabled('BRIGHTNESS_CLAMP_OFF') -or
        !$current.IsKeywordEnabled('UNRELATED')) {
        $errors += "retirement changed source keywords (reactivate=$reactivate)"
    }
    if ($renderer.sharedMaterial -ne $current -or $renderer.material -ne $current -or
        !$actor.sprite.usesOverrideMaterial -or $actor.OverrideBlackPhantomShader -ne $shader -or
        $first.destroys -or $current.destroys) {
        $errors += "retirement overwrote current bindings (reactivate=$reactivate)"
    }
}
if ($errors.Count) { throw ($errors -join ', ') }
'LICH-COSMIC-LIFETIME PASS: deactivation and retirement preserve material ownership and independent clamp keywords'

$retry = $plugin.GetMethod('ApplyPendingLichCosmics', $instance)
$refresh = $packet.Invoke($null, @(5, [uint32]2, $true, 'later', [byte]0))
foreach ($tickFirst in $true, $false) {
    foreach ($previouslyApplied in $false, $true) {
        [UnityEngine.Time]::unscaledTime = 10
        $client, $actor = New-LichClient
        $state = $plugin.GetField('lichCosmicsState', $instance).GetValue($client)
        $renderer = $actor.sprite.renderer
        $original = $renderer.sharedMaterial
        if ($previouslyApplied) { $receive.Invoke($client, (,$active)) }
        $prior = $renderer.sharedMaterial
        $receive.Invoke($client, (,$refresh))
        [UnityEngine.Time]::unscaledTime = 24.5
        $receive.Invoke($client, (,$refresh))
        if ($state.pendingLichCosmics[5].pendingUntil -ne 25 -or $renderer.sharedMaterial -ne $prior) {
            throw 'early refresh moved the deadline or replaced the material'
        }

        [UnityEngine.Time]::unscaledTime = 25
        $texture = [UnityEngine.Texture]::new()
        $texture.name = 'later'
        $actor.intro.CosmicTex = $texture
        if ($tickFirst) { $retry.Invoke($client, $null) }
        $receive.Invoke($client, (,$refresh))
        if (!$tickFirst) { $retry.Invoke($client, $null) }
        $material = $renderer.sharedMaterial
        if ($material.GetTexture('_EeveeTex') -ne $texture -or $state.pendingLichCosmics.Count -ne 0 -or
            $state.lichCosmicReceived -ne 2 -or $state.lichCosmicApplied -ne (1 + [int]$previouslyApplied) -or
            ($previouslyApplied -and $material -ne $prior)) {
            $errors += "expiry refresh: tickFirst=$tickFirst previous=$previouslyApplied received=$($state.lichCosmicReceived) applied=$($state.lichCosmicApplied)"
            continue
        }
        $retire.Invoke($client, @(5))
        if ($renderer.sharedMaterial -ne $original -or $material.destroys -ne 1) { throw 'retry leaked its clone' }
    }
}
if ($errors.Count) { throw ($errors -join ', ') }
'LICH-COSMIC-RETRY PASS: equal refresh before/after expiry sweep, first application and owned material update'
