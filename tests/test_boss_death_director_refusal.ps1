# M4 (#98/#102): the generic reflection entry in ReplayBossDeathShow must NOT enter a death
# controller whose OnBossDeath also runs the next-stage director. On a replica that director
# would mutate the LOCAL player (Megalich -> lich transition input override + BlockPitTiles).
# Helicopter is now a dedicated replay that never enters its OnBossDeath/HandleBigExplosionsCR.
#
# This is a source-shape gate: it proves the refusal exists, is wired BEFORE the reflection loop,
# and is ordered ahead of the whitelist additions that would otherwise arm it (M1). It is not a
# native run and does not claim any presentation passed.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBossDeath.cs'))
$checks = 0
function Check([bool]$ok, [string]$name) {
    if (-not $ok) { throw ('FAIL ' + $name) }
    $script:checks++
}
Check ($source.Contains('private static bool DeathDirectorUnsafeOnReplica(')) 'refusal predicate missing'
Check ($source.Contains('private void RefuseBossDeathDirector(')) 'refusal entry missing'
Check ($source.Contains('controllerName == "MegalichDeathController"')) 'Megalich not refused'
$entry = $source.IndexOf('private void ReplayBossDeathShow(EnemyState st)', [StringComparison]::Ordinal)
Check ($entry -ge 0) 'ReplayBossDeathShow missing'
$body = $source.Substring($entry)
$guardAt = $body.IndexOf('DeathDirectorUnsafeOnReplica(controller.GetType().Name)', [StringComparison]::Ordinal)
$reflectionAt = $body.IndexOf('controller.GetType().GetMethods(', [StringComparison]::Ordinal)
Check ($guardAt -ge 0) 'refusal not wired into ReplayBossDeathShow'
Check ($reflectionAt -ge 0) 'reflection loop not found'
Check ($guardAt -lt $reflectionAt) 'refusal happens AFTER the reflection entry'
$helicopter = $body.IndexOf('ReplayHelicopterDeathShow(actor, controller, token)', [StringComparison]::Ordinal)
Check ($helicopter -ge 0) 'Helicopter dedicated replay not wired'
Check ($helicopter -lt $reflectionAt) 'Helicopter dedicated replay happens AFTER the reflection entry'
$refusal = $source.Substring($source.IndexOf('private void RefuseBossDeathDirector(', [StringComparison]::Ordinal))
Check ($refusal.Contains('RetireBossBody(actor, token, RetiringVisualReason.MissingEntry)')) 'refusal does not reclaim the body'
Check ($refusal.Contains('bossDeathDirectorRefusals++')) 'refusal is not counted'
Check ($refusal.Contains('OnBossDeath-also-runs-the-next-stage-director')) 'refusal is not logged with its reason'
# A refusal that simply replaced the director with another authored coroutine would still read the
# replica's specRigidbody / private m_isDestroyed; that substitute must not reappear here.
Check (-not $source.Contains('ReplayDeathShowVisualOnly')) 'visual-only substitute reintroduced'
Check (-not $refusal.Contains('OnDeathExplosionsCR')) 'refusal still invokes the explosion coroutine'
Check (-not $refusal.Contains('HandleFlightPitfall')) 'refusal invokes the pitfall director'
# The whitelist gate and the refusal must be consistent: these two controllers are refused on a
# replica even when they are later admitted on the host. They must not be special-cased into the
# generic path again.
# The refusal is already proven to run before the reflection entry above; what remains to prove is
# that the reflection loop does not special-case either refused controller back into the generic
# path. Scope this check to the loop itself (not the whole file tail, which mentions the names in
# the M4 explanatory comments).
$loopEnd = $body.IndexOf('LogBoth("boss death show: no death entry on "', [StringComparison]::Ordinal)
Check ($loopEnd -gt $reflectionAt) 'reflection loop end not found'
$loop = $body.Substring($reflectionAt, $loopEnd - $reflectionAt)
Check (-not $loop.Contains('MegalichDeathController')) 'Megalich special-cased inside the reflection loop'
Check (-not $loop.Contains('ReplayHelicopterDeathShow')) 'Helicopter special-cased inside the reflection loop'
Check (-not $loop.Contains('ReplayMeduziDeathShow')) 'Meduzi branch inside the reflection loop'
Check (-not $loop.Contains('ReplayGunonDeathShow')) 'Gunon branch inside the reflection loop'
[pscustomobject]@{ status = 'PASS'; checks = $checks; nativeUnityExecution = $false
    coverage = 'Refusal exists, is wired before the reflection entry, reclaims the body, and does not reintroduce a director or a substitute coroutine' }
