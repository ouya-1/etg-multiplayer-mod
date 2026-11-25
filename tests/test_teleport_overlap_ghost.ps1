#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerTeleportOverlapRules.cs'
$ghostPath = Join-Path $srcDir 'EtgMultiplayerTeleportOverlapGhost.cs'
$kickablePath = Join-Path $srcDir 'EtgMultiplayerKickable.cs'
$envPath = Join-Path $srcDir 'EtgMultiplayerEnvironment.cs'
$minecartPath = Join-Path $srcDir 'EtgMultiplayerMineCart.cs'
$hazardPath = Join-Path $srcDir 'EtgMultiplayerMovingHazards.cs'
$fixturePath = Join-Path $PSScriptRoot 'TeleportOverlapGhostTests.cs'

foreach ($name in @('Kickable', 'Environment', 'MineCart', 'MovingHazards')) {
    $filePath = switch ($name) {
        'Kickable' { $kickablePath }
        'Environment' { $envPath }
        'MineCart' { $minecartPath }
        'MovingHazards' { $hazardPath }
    }
    $text = [IO.File]::ReadAllText($filePath)
    if ($text -notmatch 'OnTeleportedObstacleReinitialized\(') {
        throw "MISSING_OVERLAP_HOOK_$name"
    }
}
$ghostText = [IO.File]::ReadAllText($ghostPath)
if ($ghostText -notmatch 'obstacle\.RegisterGhostCollisionException\(playerBody\)' -or
    $ghostText -notmatch 'playerBody\.RegisterGhostCollisionException\(obstacle\)') {
    throw 'MISSING_MUTUAL_GHOST_REGISTRATION'
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-overlap-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'TeleportOverlapGhostTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $ghostPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'OVERLAP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'OVERLAP_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
