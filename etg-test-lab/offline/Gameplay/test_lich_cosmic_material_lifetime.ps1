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
$errors = @()
foreach ($reactivate in $false, $true) {
    $client = [EtgMultiplayer.EtgMultiplayerPlugin]::new()
    $plugin.GetField('IsClient', $instance).SetValue($client, $true)
    $actor = $plugin.GetMethod('Actor', $static).Invoke($null, @($false))
    $enemy = [Activator]::CreateInstance($plugin.GetNestedType('EnemyState', [Reflection.BindingFlags]::NonPublic))
    $enemy.actor = $actor
    $plugin.GetField('enemyStates', $instance).GetValue($client).Add(5, $enemy)
    $renderer = $actor.sprite.renderer
    $first = $renderer.sharedMaterial
    # A base shader can have neither clamp keyword set.
    $first.DisableKeyword('BRIGHTNESS_CLAMP_ON')
    $active = $packet.Invoke($null, @(5, [uint32]1, $true, 'stars', [byte]1))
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
