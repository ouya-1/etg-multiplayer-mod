#requires -Version 7
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'))
$ErrorActionPreference = 'Stop'
$death = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerDeathFx.cs')
$mod = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs')
$boss = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerBossDeath.cs')
$fixture = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'EnemyDeathAnimationTimingTests.cs')
if ($mod -notmatch '(?m)^\s+if \(IsDisplacerImage\(state, a\)\) death\.flags \|= EnemyDeathProfiles\.FlagDisplacerImage;') {
    throw 'Host death descriptor no longer carries the Displacer image role.'
}
function Get-ProductMethod($source, $signature) {
    $pattern = '(?ms)^        private ' + [regex]::Escape($signature) + '\(.*?^        \}'
    $match = [regex]::Match($source, $pattern)
    if (!$match.Success) { throw "Missing product method $signature" }
    $match.Value
}
$members = @(
    $death.Substring($death.IndexOf('private const float DeathFxLifetime'),
        $death.IndexOf('private void ReplayEnemyDeathVisuals') - $death.IndexOf('private const float DeathFxLifetime'))
    Get-ProductMethod $death 'void ReplayEnemyDeathVisuals'
    Get-ProductMethod $death 'static bool IsDisplacerImage'
    Get-ProductMethod $death 'void PresentDeathParticles'
    Get-ProductMethod $death 'IEnumerator PlayDeathAnimationThenCorpse'
    Get-ProductMethod $boss 'IEnumerator ReplayRatBurrowDeathShowRoutine'
    Get-ProductMethod $boss 'static Vector2 RatBurrowTarget'
    Get-ProductMethod $boss 'bool PlayRetiringBossClip'
    Get-ProductMethod $boss 'void RetireBossBody'
    [regex]::Matches($boss, '(?m)^        private (?:const float (?:RatBurrowWarmupSeconds|BossShowDeadlineSeconds) = [^;]+|long ratBurrowShows);').Value
)
Add-Type -TypeDefinition ($fixture + "`npublic partial class DeathTimingFixture {`n" + ($members -join "`n") + "`n}") -CompilerOptions '/nowarn:0169,0649,0414'
if ([DeathTimingFixture]::Run() -ne 0) { exit 1 }
