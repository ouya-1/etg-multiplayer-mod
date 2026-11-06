$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\helicopter-death-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fixture = Join-Path $PSScriptRoot 'HelicopterDeathTests.cs'
$arguments = @(
    '/nologo', '/codepage:65001', '/langversion:5',
    ('/out:' + (Join-Path $run 'HelicopterDeathTests.exe')),
    (Join-Path $project 'src\EtgMultiplayerHelicopterDeath.cs'),
    (Join-Path $project 'src\EtgMultiplayerHelicopterDeathWire.cs'),
    (Join-Path $project 'src\EtgMultiplayerLightingEnumerator.cs'),
    (Join-Path $project 'src\EtgMultiplayerScopedNativeIterator.cs'),
    (Join-Path $project 'src\EtgMultiplayerRetiring.cs'),
    $fixture
)
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw "Helicopter death fixture compilation failed: $run" }
& (Join-Path $run 'HelicopterDeathTests.exe') | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Helicopter death regression failed: $run" }
$source = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerHelicopterDeath.cs'))
$death = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerBossDeath.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs'))
$checks = 0
function Check([bool]$ok, [string]$name) {
    if (-not $ok) { throw ('FAIL ' + $name) }
    $script:checks++
}
Check ($source.Contains('typeof(HelicopterDeathController), "HandleLittleExplosionsCR"')) 'little explosion coroutine not captured'
Check ($source.Contains('typeof(HelicopterDeathController), "HandleBigExplosionsCR"')) 'big explosion coroutine not captured'
Check ($source.Contains('typeof(HelicopterDeathController), "SinkCR"')) 'sink coroutine not captured'
Check ($source.Contains('new ScopedNativeIterator<HelicopterDeathCapture>')) 'per-MoveNext scope missing'
Check ($source.Contains('role == 2 && completed')) 'terminal not tied to the big explosion coroutine'
Check ($source.Contains('HelicopterDeathEffectPostfix')) 'native VFX spawn not captured'
Check (-not $source.Contains('HelicopterDeployPostfix')) 'F7 must not duplicate the death-drop debris channel'
Check ($source.Contains('HelicopterDeathWire.Shadow') -and $source.Contains('actor.ShadowObject.transform.localPosition')) 'native shadow sink not captured'
Check ($source.Contains('HelicopterDeathWire.EndFrame') -and $source.Contains('new HelicopterDeathWire.Record[0]')) 'terminal frame not explicit'
Check ($source.Contains('private void ReplayHelicopterDeathShow(AIActor actor, Component controller, int token)')) 'dedicated replay entry missing'
Check ($death.Contains('if (controller.GetType().Name == "HelicopterDeathController")')) 'dedicated replay branch missing'
Check ($death.Contains('ReplayHelicopterDeathShow(actor, controller, token)')) 'dedicated replay not wired'
Check (-not $death.Contains('controllerName == "HelicopterDeathController"')) 'helicopter still refused'
Check ($source.Contains('RetireBossBody(lease.Actor, lease.Token, RetiringVisualReason.ClipDone)')) 'terminal does not release retiring visual'
Check ($mod.Contains('ApplyHelicopterDeath(data)')) 'wire message not dispatched'
Check ($mod.Contains('InstallHelicopterDeathCapture(h)')) 'capture hooks not installed'
Check ($mod.Contains('return HelicopterDeathWire.Valid(data, ProtocolRevision)')) 'wire shape not validated'
Check ($world.Contains('|| type == HelicopterDeathWire.Message')) 'world envelope gate missing'
Check ($policy.Contains('Row(0xF7, ChannelId.Event, DeliveryKind.ReliableNoNagle')) 'transport policy missing'
Write-Output "HELICOPTER-DEATH-EVIDENCE $run checks=$checks (offline only; native execution still required)"
