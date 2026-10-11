param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build\fullrun-gun-selection-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @('tests\RealPlayFullRun.cs','tests\RealPlayCombat.cs',
    'tests\FullRunGunSelectionTests.cs','tests\test_fullrun_gun_selection.ps1')) {
    Copy-Item -LiteralPath (Join-Path $project $path) -Destination $out
}
$full = Get-Content -LiteralPath (Join-Path $out 'RealPlayFullRun.cs') -Raw
$combat = Get-Content -LiteralPath (Join-Path $out 'RealPlayCombat.cs') -Raw
function Block([string]$name) {
    $m = [regex]::Match($full, "(?m)^    private (?:static )?\w+ $name\([^)]*\)\s*\{")
    if (-not $m.Success) { throw "Missing method $name" }
    $end = $full.IndexOf('{', $m.Index) + 1; $depth = 1
    while ($end -lt $full.Length -and $depth -gt 0) {
        if ($full[$end] -eq '{') { $depth++ }
        elseif ($full[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method $name" }
    $full.Substring($m.Index, $end - $m.Index)
}
$methods = (Block 'FullRunGunSelectionReady') + "`n" + (Block 'SelectFullRunTestGun') + "`n" +
    (Block 'SelectFullRunOwnedGun') + "`n" + (Block 'FullRunBarrelGunEligible')
if ($methods -match 'CurrentGun\s*=(?!=)|AddGunToInventory|ChangeGun\(|GainAmmo|ForceImmediateReload' -or
    $combat -notmatch 'yield return RunFullRunPedestals\(boss, floor\);\s*yield return SelectFullRunTestGun\(\);') {
    throw 'Gun selection must follow pedestal evidence and use only native input.'
}
$route = Block 'RunFullRunFireplace'
if ($route -notmatch 'SelectFullRunOwnedGun\(fullRunBarrelCombatGun\).*?') { throw 'Missing starter selection' }
foreach ($required in @('yield return Barrier("fullrun-fireplace-combat-gun");',
    'Check(FullRunBarrelGunEligible(fullRunBarrelCombatGun)', 'yield return SelectFullRunTestGun();')) {
    if (-not $route.Contains($required)) { throw "Barrel route gun gate missing: $required" }
}
if ($route.IndexOf('SelectFullRunOwnedGun(fullRunBarrelCombatGun)') -gt $route.IndexOf('foreach (RoomHandler next') -or
    $route.IndexOf('SelectFullRunTestGun()') -lt $route.IndexOf('finally {')) {
    throw 'Barrel combat must be bracketed by native gun selections'
}
$template = Get-Content -LiteralPath (Join-Path $out 'FullRunGunSelectionTests.cs') -Raw
$source = $template.Replace('/* METHODS */', $methods)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Run-Case([string]$name, [string]$code, [string]$expected = '') {
    $file = Join-Path $out "$name.cs"; $exe = Join-Path $out "$name.exe"
    $code | Set-Content -LiteralPath $file -Encoding utf8BOM
    $compile = & $compiler /nologo /utf8output /langversion:5 "/out:$exe" $file 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.txt") -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw "Compile failed $name : $compile" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" }); $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out "$name-output.txt") -Encoding utf8NoBOM
    if ($expected) {
        if ($exit -eq 0 -or -not ($output | Where-Object { $_ -eq "FAIL $expected" })) {
            throw "Mutation not detected $name : $output"
        }
    } elseif ($exit -ne 0) { throw "Baseline failed: $output" }
    [ordered]@{ name = $name; exitCode = $exit; output = $output }
}
$results = @((Run-Case 'baseline' $source))
if (-not $SkipMutations) {
    foreach ($m in @(
        @('release','finally { binding.value = 0f; }','finally { }','release clears binding'),
        @('ownership','player.inventory.AllGuns.Contains(gun)','true','admission guard 15'),
        @('lock','!player.inventory.GunLocked.Value','true','admission guard 14'),
        @('world','gm.Dungeon.data == data','true','admission guard 2'),
        @('bounded','attempt < budget','true','ignored input is bounded'),
        @('verify','fullRunGunVerified && player != null','player != null','unverified initial weapon rejected'),
        @('unique','matches == 1 && target.InfiniteAmmo','matches > 0 && target.InfiniteAmmo','ambiguous gun rejected'),
        @('starter-identity','!gun.StarterGunForAchievement','false','starter guard 0'),
        @('starter-volley','volley.projectiles.Count != 1','volley.projectiles.Count == 0','effective extra module rejected'),
        @('starter-runtime-wrapper','ProjectileVolleyData volley = gun.Volley;',
            'ProjectileVolleyData volley = gun.Volley; if (volley != null) return false;',
            'native single-module modified volley admitted'),
        @('starter-tiers','volley.ModulesAreTiers','false','effective tiered module rejected'),
        @('starter-final','gun.DefaultModule.usesOptionalFinalProjectile','false','starter guard 7'),
        @('starter-type','projectile.GetType() == typeof(Projectile)','true','starter guard 12'),
        @('gun-bounce','gun.GetComponent<BounceProjModifier>() != null','false','starter guard 13'),
        @('gun-homing','gun.GetComponent<HomingModifier>() != null','false','starter guard 14'),
        @('shot-bounce','projectile.GetComponent<BounceProjModifier>() == null','true','starter guard 15'),
        @('shot-homing','projectile.GetComponent<HomingModifier>() == null','true','starter guard 16'),
        @('shot-explosion','projectile.GetComponent<ExplosiveModifier>() == null','true','starter guard 17')
    )) {
        if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
        $results += Run-Case $m[0] ($source.Replace($m[1], $m[2])) $m[3]
    }
}
Get-ChildItem -LiteralPath $out -File | ForEach-Object {
    [ordered]@{ name = $_.Name; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash; bytes = $_.Length }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8NoBOM
[ordered]@{ passed = $true; nativeUnityExecution = $false; cases = $results; evidence = $out } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
