$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\enemy-explosion-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('src\EtgMultiplayerEnemyExplosionWire.cs','src\EtgMultiplayerScopedNativeIterator.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs','tests\EnemyExplosionTests.cs') | ForEach-Object { Join-Path $project $_ }
$files | Get-FileHash | ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
$files | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $run }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'EnemyExplosionTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" @files
if ($LASTEXITCODE -ne 0) { throw "Explosion tests compile failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Explosion regression failed: $run" }
# Source contract: never dispatch client gameplay, never infer an explosion from death type.
$visual = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerEnemyExplosionVisuals.cs'))
$captureSource = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerNativeExplosionCapture.cs'))
if ($visual -match 'Exploder\.Explode|StartFiringLaser|\.OnTrigger\(') { throw 'Client gameplay invocation present' }
if (!$captureSource.Contains('finalizer: new HarmonyMethod') -or !$captureSource.Contains('ScopeNativeExplosion(__result, scope)')) {
    throw 'Coroutine observation context wiring missing'
}
Write-Output "ENEMY-EXPLOSION-EVIDENCE $run (offline only; native resources/live acceptance still required)"
