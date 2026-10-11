param([switch]$Original, [switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$sourcePath = Join-Path $root 'src/EtgMultiplayerEnvironment.cs'
$source = [IO.File]::ReadAllText($sourcePath)
$harnessPath = Join-Path $PSScriptRoot 'ReplicaMinorCollisionTests.cs'
$harness = [IO.File]::ReadAllText($harnessPath)
$out = Join-Path $root ('build/replica-minor-collision-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
function Method([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature)
    if ($start -lt 0) { throw "Missing method: $signature" }
    $open = $text.IndexOf('{', $start)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $text.Length) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw 'Unbalanced method' }
    $text.Substring($start, $end - $start)
}
$break = Method $source 'public static bool MinorBreakPrefix(MinorBreakable __instance)'
$signature = 'public static bool MinorProjectileCollisionPrefix(MinorBreakable __instance, SpeculativeRigidbody otherRigidbody)'
$collision = if ($Original) { "$signature { return true; }" } else { Method $source $signature }
if (!$Original) {
    if ($source -notmatch '(?s)AccessTools.Method\(typeof\(MinorBreakable\), "OnPreCollision".{0,500}MinorProjectileCollisionPrefix') {
        throw 'Minor contact hook not installed'
    }
    if ($collision -match 'SendEnvironmentRequest|\.Owner|damage\s*=|collidesWithPlayer\s*=|\.Break\(|\.Remove\(|Log') {
        throw 'Contact authority guard must not mutate damage, attribution, registration or native break state'
    }
}
$inputs = @($sourcePath, $harnessPath, $PSCommandPath)
$hashes = @{}
foreach ($path in $inputs) { $hashes[$path] = (Get-FileHash -LiteralPath $path).Hash }
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'input-hashes.json') -Encoding utf8
function RunCase([string]$name, [string]$method, [bool]$shouldPass) {
    $cs = Join-Path $out ($name + '.cs')
    $exe = Join-Path $out ($name + '.exe')
    [IO.File]::WriteAllText($cs, $harness.Replace('// SOURCE_METHODS', "$break`n$method"))
    $compiler = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $cs 2>&1
    $compiler | Set-Content -LiteralPath (Join-Path $out ($name + '-compile.log')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name" }
    $lines = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out ($name + '.log')) -Encoding utf8
    if ($shouldPass -and $exit -ne 0) { throw "$name failed: $lines" }
    if (!$shouldPass -and ($exit -ne 1 -or !($lines -match '^FAIL:'))) { throw "Mutation survived: $name" }
    $lines
}
$baseline = RunCase 'baseline' $collision (!$Original)
$count = 0
if (!$Original -and !$SkipMutations) {
    $mutations = @(
        @('replica-admission', '!plugin.remoteProjectileIds.ContainsKey(projectile)', 'false'),
        @('client-guard', '!plugin.IsClient || ', ''),
        @('session-guard', '!plugin.sessionStarted || ', ''),
        @('instance-guard', 'plugin == null || ', ''),
        @('skip-collision', 'PhysicsEngine.SkipCollision = true;', ''),
        @('run-native-break', 'return false;', 'return true;')
    )
    foreach ($mutation in $mutations) {
        if (!$collision.Contains($mutation[1])) { throw "Missing mutation anchor: $($mutation[0])" }
        $null = RunCase $mutation[0] $collision.Replace($mutation[1], $mutation[2]) $false
        $count++
    }
}
foreach ($path in $inputs) {
    if ((Get-FileHash -LiteralPath $path).Hash -ne $hashes[$path]) { throw "Input changed: $path" }
}
$checkMatch = [regex]::Match(($baseline -join "`n"), 'PASS checks=(\d+)')
[ordered]@{
    passed = !$Original
    originalRejected = [bool]$Original
    checks = if ($checkMatch.Success) { [int]$checkMatch.Groups[1].Value } else { 0 }
    mutations = $count
    nativeUnityExecution = $false
    scope = 'Extracted product collision guard and break request method; native contact dispatch and networking are substituted.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$baseline
"Evidence: $out"
