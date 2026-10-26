$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-children-retirement-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$lifetime = Join-Path $project 'src\EtgMultiplayerBossPresentationLifetime.cs'
$lifetimeTest = Join-Path $PSScriptRoot 'BossPresentationLifetimeTests.cs'
$exe = Join-Path $run 'BossPresentationLifetimeTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $lifetime $lifetimeTest
if ($LASTEXITCODE -ne 0) { throw 'Lifetime compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'lifetime.log')
if ($LASTEXITCODE -ne 0) { throw 'Lifetime regression failed' }
$source = Join-Path $project 'src\EtgMultiplayerBossChildren.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using EtgMultiplayer; using UnityEngine; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('HasStreamedBossDeath', 'TryRetainStreamedBossTerminal', 'RetainBossChildrenForDeath', 'TryGetBossChildrenActor',
    'HandleBossChildren', 'PruneBossChildren', 'DropBossChildren', 'ClearBossChildren')) {
    $matches = [regex]::Matches($body, '(?ms)^        private [^{;]+\b' + $name + '\([^;{]*\)\s*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$world = Join-Path $project 'src\EtgMultiplayerWorld.cs'
$worldBody = [IO.File]::ReadAllText($world)
$builder = [regex]::Matches($worldBody, '(?ms)^        private byte\[\] BuildEnemyRemovalPacket\([^;{]*\)\s*\{.*?^        \}')
if ($builder.Count -ne 1) { throw 'Removal builder extraction mismatch' }
$pieces.Add($builder[0].Value)
$pieces.Add('}')
$admission = Join-Path $project 'src\EtgMultiplayerCompanionAdmission.cs'
$flag = [regex]::Matches([IO.File]::ReadAllText($admission), 'public const byte DeathFlagsSilentRetire\s*=\s*0x04;')
if ($flag.Count -ne 1) { throw 'Silent retirement flag extraction mismatch' }
$pieces.Add('internal static class CompanionAdmission { ' + $flag[0].Value + ' }')
$extracted = Join-Path $run 'BossChildrenRetirementMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'BossChildrenRetirementTests.cs'
$dependencies = @('src\EtgMultiplayerBossChildrenWire.cs', 'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs', 'src\EtgMultiplayerRetiring.cs',
    'src\EtgMultiplayerTombstoneLedger.cs') | ForEach-Object { Join-Path $project $_ }
$exe = Join-Path $run 'BossChildrenRetirementTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $lifetime @dependencies
if ($LASTEXITCODE -ne 0) { throw 'Retirement compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'retirement.log')
if ($LASTEXITCODE -ne 0) { throw 'Retirement regression failed' }
$mutations = @(
    @{ Name = 'silent-as-boss-death'; Before = 'removal[8 + 3 * i + 2] = CompanionAdmission.DeathFlagsSilentRetire;';
        After = 'removal[8 + 3 * i + 2] = DeathFlagsBoss;';
        Expected = 'FAIL silent retirement overrides both boss death flags without affecting neighbours' },
    @{ Name = 'ungated-terminal'; Before = '(flags & DeathFlagsStreamedBoss) == 0 || ';
        After = ''; Expected = 'FAIL ordinary removal cannot retain death show' },
    @{ Name = 'omit-streamed-terminal'; Before = 'removal[8 + 3 * i + 2] |= DeathFlagsStreamedBoss;';
        After = ';'; Expected = 'FAIL host retention marks terminal' },
    @{ Name = 'collision-on'; Before = 'body.CollideWithOthers = false;';
        After = ''; Expected = 'FAIL all gameplay collision off' },
    @{ Name = 'late-frame-resurrection'; Before = 'if (IsEnemyTombstoned(id) && !retiring) return;';
        After = ''; Expected = 'FAIL late state cannot recreate retired display' },
    @{ Name = 'skip-material-dispose'; Before = 'if (part.material != null) UnityEngine.Object.Destroy(part.material);';
        After = ''; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'skip-phantom-dispose'; Before = 'if (part.phantomMaterial != null) UnityEngine.Object.Destroy(part.phantomMaterial);';
        After = ''; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'ownership-by-current-role'; Before = 'if (retirement.lifetime.IsReplica)';
        After = 'if (IsClient)'; Expected = 'FAIL reset reclaims actor sprite and owned material even after role change' },
    @{ Name = 'orphan-capacity-unbounded'; Before = 'if (bossChildrenFrames.Count >= 32) return;';
        After = ''; Expected = 'FAIL orphan countdown frames respect admission capacity' },
    @{ Name = 'orphan-no-expiry'; Before = 'Time.unscaledTime - entry.Value.receivedAt > 10f';
        After = 'false'; Expected = 'FAIL orphan countdown frames expire and free capacity' },
    @{ Name = 'stale-actor-view'; Before = ' || actor != entry.Value.actor';
        After = ''; Expected = 'FAIL actor replacement discards old countdown frame and view' }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($extracted)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture $lifetime @dependencies
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = @(& $mutantExe 2>&1)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $oldPreference
    $text = $output -join "`n"
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
@($source, $world, $fixture, $lifetime, $lifetimeTest, $PSCommandPath, $extracted, $admission) + $dependencies |
    ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output "BOSS-CHILDREN-RETIREMENT-EVIDENCE $run"
