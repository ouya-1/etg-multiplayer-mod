$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\meduzi-egress-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayFullRun.cs', 'MeduziEgressTests.cs', 'test_meduzi_egress.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
$source = Join-Path $inputs 'RealPlayFullRun.cs'
$body = [IO.File]::ReadAllText($source)

# Extract the REAL egress-entry predicate and its blocker decomposition. The predicate and the
# blocker must both exist and each name their conditions, or this harness has drifted from source.
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.IO; using Dungeonator;')
$pieces.Add('public sealed partial class RealPlayProbe {')
foreach ($name in @('FullRunBossExitConnectionReady', 'FullRunBossExitConnectionBlocker')) {
    $matches = [regex]::Matches($body, '(?ms)^    (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$ready = [regex]::Match($body, '(?ms)^    private static bool FullRunBossExitConnectionReady\([^)]*\).*?^    \}').Value
foreach ($required in @('!boss.IsSealed', 'enemiesInBoss == 0', 'boss.connectedRooms.Contains(target)')) {
    if (-not $ready.Contains($required)) { throw "Egress entry contract missing: $required" }
}
$blocker = [regex]::Match($body, '(?ms)^    private static string FullRunBossExitConnectionBlocker\([^)]*\).*?^    \}').Value
foreach ($required in @('boss-room-still-sealed', 'combat-enemies-remain', 'no-native-connection')) {
    if (-not $blocker.Contains($required)) { throw "Egress blocker contract missing: $required" }
}
# The live route must consume the predicate AND surface the blocker without weakening the gate.
$route = [regex]::Match($body, '(?ms)^    private IEnumerator WalkFullRunBossExitRoute\([^)]*\).*?^    \}').Value
foreach ($required in @('List<AIActor> egressEnemies = CombatEnemies(boss);',
    'FullRunBossExitConnectionBlocker(boss, route[0], egressEnemies.Count)',
    'FullRunBossExitConnectionReady(boss, route[0], egressEnemies.Count)',
    'blocker=', 'sourceBase=', 'targetBase=', 'sourceIndex=', 'targetIndex=', 'dataId=',
    'Math.Min(32, egressEnemies.Count)', 'actor.GetInstanceID()', 'actor.EnemyGuid',
    'actor.IsGone', 'actor.ParentRoom == boss', 'FULLRUN boss exit follows the cleared room')) {
    if (-not $route.Contains($required)) { throw "Live egress route contract missing: $required" }
}
if ($route -match '\.WarpToPoint\(|\.UnsealRoom\(|\.DoUnseal\(|\.position\s*=|\.SealRoom\(|\.SetActive\(') {
    throw 'Egress entry must observe native state, not manipulate it'
}

$extracted = Join-Path $run 'MeduziEgressMethods.cs'
$pieces.Add('}')
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $inputs 'MeduziEgressTests.cs'

function Test-Variant([string]$Name, [string]$Text) {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    $compile = @(& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $cs $fixture 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $run "$Name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $Name ($run)" }
    $log = @(& $exe 2>&1); $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    return [pscustomobject]@{exit=$exit; log=$log -join "`n"}
}

$baseline = Test-Variant 'baseline' ([IO.File]::ReadAllText($extracted))
if ($baseline.exit -ne 0) { throw $baseline.log }
Write-Host $baseline.log
$checkCount = @($baseline.log -split "`n" | Where-Object { $_ -match '^PASS ' }).Count
if ($checkCount -lt 12) { throw "Baseline coverage too small: $checkCount" }

# Mutants: each removes exactly one required sub-condition (or the decomposition itself). The old
# source must reproduce the failure; a mutant that silently passes is an unguarded sub-condition.
$mutations = @(
    @('drop-seal-gate', '!boss.IsSealed && enemiesInBoss == 0', 'enemiesInBoss == 0', 'egress entry rejects a sealed boss room'),
    @('drop-enemy-gate', '!boss.IsSealed && enemiesInBoss == 0', '!boss.IsSealed && true', 'egress entry rejects a boss room with a living combat enemy'),
    @('drop-native-connection', '&& boss.connectedRooms.Contains(target)', '', 'egress entry requires a native adjacent connection'),
    @('seal-blocker-mislabeled', 'if (boss.IsSealed) return "boss-room-still-sealed";', 'if (boss.IsSealed) return "no-native-connection";', 'sealed boss room names the seal blocker'),
    @('enemy-blocker-dropped', 'if (enemiesInBoss != 0) return "combat-enemies-remain";', 'if (false) return "combat-enemies-remain";', 'surviving enemy names the combat blocker'),
    @('connection-blocker-dropped', 'if (boss.connectedRooms == null || !boss.connectedRooms.Contains(target)) return "no-native-connection";', 'if (boss.connectedRooms == null) return "no-native-connection";', 'cleared native connection names the connection blocker')
)
foreach ($m in $mutations) {
    if (-not $ready.Contains($m[1]) -and -not $blocker.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    $text = [IO.File]::ReadAllText($extracted)
    if ($ready.Contains($m[1])) { $text = $text.Replace($ready, $ready.Replace($m[1], $m[2])) }
    else { $text = $text.Replace($blocker, $blocker.Replace($m[1], $m[2])) }
    $r = Test-Variant $m[0] $text
    if ($r.exit -eq 0 -or -not $r.log.Contains("FAIL $($m[3])")) { throw "Mutation not rejected: $($m[0]) ($run)" }
    Write-Host "MUTATION-CAUGHT $($m[0])"
}
@((Get-ChildItem -LiteralPath $inputs -File).FullName) + @($extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
@{passed=$true; checks=$checkCount; mutationCount=$mutations.Count; nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host "MEDUZI-EGRESS PASS $run (offline; no network evidence)"
