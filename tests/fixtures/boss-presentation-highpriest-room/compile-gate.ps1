#Requires -Version 7.0
# Offline csc compile gate for the #89 High Priest named Boss fixture observer.
# Compiles the observer + a harness-API stub against the real Managed references (the same
# reference set tests/run_real_play_probe.ps1 uses) AND runs the observer offline self-proof
# (self-check.py: one real value per PREREG field from synthetic rows + negative controls).
# A stub observer fails here, not inside a native window. No game launch, no native execution.
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path,
    [string]$FixtureDir = $PSScriptRoot,
    [string]$ObserverName = '',
    [switch]$Json,
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$fixture = (Resolve-Path -LiteralPath $FixtureDir).Path
$game = $null
$probe = $root
for ($i = 0; $i -lt 10 -and $probe; $i++) {
    if (Test-Path -LiteralPath (Join-Path $probe 'EtG_Data')) { $game = $probe; break }
    $probe = Split-Path -Parent $probe
}
if (-not $game) { throw 'Cannot locate the game root (EtG_Data) above this repository.' }
$managed = Join-Path (Join-Path $game 'EtG_Data') 'Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ($Out) { $work = [IO.Path]::GetFullPath($Out) } else { $work = Join-Path $root ('build/lane-89-a1/offline-gates/compile-gate-' + $stamp) }
if (Test-Path -LiteralPath $work) { throw 'Compile gate work directory must be fresh.' }
$null = New-Item -ItemType Directory -Path $work
if (-not $ObserverName) { $ObserverName = 'RealPlayBossPresentationHighPriest.cs' }
$observer = Join-Path $fixture $ObserverName
$stub = Join-Path $fixture 'compile-gate-harness-api.cs.txt'
if (-not (Test-Path -LiteralPath $observer)) { throw ('Observer not found: ' + $observer) }
if (-not (Test-Path -LiteralPath $stub)) { throw ('Harness API stub not found: ' + $stub) }
Copy-Item -LiteralPath $observer -Destination (Join-Path $work 'RealPlayNamedBossFixture.cs')
Copy-Item -LiteralPath $stub -Destination (Join-Path $work 'HarnessApiStub.cs')
$dll = Join-Path $work 'fixture-observer-gate.dll'
$refNames = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
    'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.AnimationModule.dll',
    'UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll','UnityEngine.ParticleSystemModule.dll',
    'UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll')
$missing = @($refNames | Where-Object { -not (Test-Path -LiteralPath (Join-Path $managed $_)) })
$refs = @($refNames | ForEach-Object { '-r:' + (Join-Path $managed $_) })
$bepInExCore = Join-Path (Join-Path $game 'BepInEx') 'core'
$refs += @(('-r:' + (Join-Path $bepInExCore 'BepInEx.dll')), ('-r:' + (Join-Path $bepInExCore '0Harmony.dll')))
# Same compiler and language level the real runner uses for the named fixture: C# 5, explicit stdlib.
$cscArgs = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:library',('-out:' + $dll)) + $refs + @((Join-Path $work 'HarnessApiStub.cs'), (Join-Path $work 'RealPlayNamedBossFixture.cs'))
$output = ''
if ($missing.Count -eq 0 -and (Test-Path -LiteralPath $csc)) {
    $output = (& $csc @cscArgs 2>&1 | Out-String)
    $exit = $LASTEXITCODE
} else {
    $exit = 127
    $output = 'csc or references missing: ' + (($missing + @($csc)) -join ',')
}
$errorPattern = '(?m)^.*error CS' + '\d+' + '.*$'
$errorLines = @([regex]::Matches($output, $errorPattern) | ForEach-Object { $_.Value.Trim() })
$compileOk = ($exit -eq 0 -and $errorLines.Count -eq 0)

# Observer offline self-proof: every PREREG field must come from synthetic input with a real value,
# and corrupted input must fail loudly. Missing phase -> "unobserved(phase-absent)" (never 0).
$selfCheckPath = Join-Path $fixture 'self-check.py'
$selfCheck = [ordered]@{ status = 'FAIL'; checked = 0; failed = @('self-check-missing'); exitCode = 127; command = '' }
if (Test-Path -LiteralPath $selfCheckPath) {
    $selfCheckText = (& python $selfCheckPath '--self-test' '--json' 2>&1 | Out-String)
    $selfCheckExit = $LASTEXITCODE
    $selfCheck = [ordered]@{
        status = 'FAIL'; checked = 0; failed = @('self-check-output-unparsable'); exitCode = $selfCheckExit
        command = ('python ' + $selfCheckPath + ' --self-test --json')
    }
    try {
        $parsed = $selfCheckText | ConvertFrom-Json
        $selfCheck.status = [string]$parsed.status
        $selfCheck.checked = [int]$parsed.checked
        $selfCheck.failed = @($parsed.failed)
    } catch {
        $selfCheck.failed = @('self-check-output-unparsable', $selfCheckText.Trim())
    }
}

# #89：分析器自证（self-check.py）只证明「能从行推出字段」，不证明「观察器真的把字段写出来」。
# 后者由 field-check.ps1 用反射驱动编出的 DLL 里的纯 C# HighPriestFields 来证明：
# 完整输入必须出真实数值、缺相位必须落 phase-absent、从未隐藏过不得报 recloak 恢复。
$fieldCheck = [ordered]@{ status = 'FAIL'; checked = 0; failed = @('field-check-missing'); exitCode = 127; command = '' }
$fieldCheckPath = Join-Path $fixture 'field-check.ps1'
if ($compileOk -and (Test-Path -LiteralPath $fieldCheckPath)) {
    $fieldText = (& pwsh -NoProfile -File $fieldCheckPath -Dll $dll -Quiet 2>&1 | Out-String)
    $fieldExit = $LASTEXITCODE
    $fieldCheck.exitCode = $fieldExit
    $fieldCheck.command = ('pwsh -NoProfile -File ' + $fieldCheckPath + ' -Dll ' + $dll + ' -Quiet')
    if ($fieldText -match 'OBSERVATION-GATE-CHECKS checked=(\d+) failed=\[([^\]]*)\] status=(\w+)') {
        $fieldCheck.checked = [int]$Matches[1]
        $fieldCheck.status = $Matches[3]
        $fieldCheck.failed = if ([string]::IsNullOrWhiteSpace($Matches[2])) { @() } else { @($Matches[2] -split ',') }
    } else {
        $fieldCheck.failed = @('field-check-output-unparsable', $fieldText.Trim())
    }
}

$status = 'FAIL'
if ($compileOk -and $selfCheck.status -eq 'PASS' -and $fieldCheck.status -eq 'PASS') { $status = 'PASS' }
$dllBytes = 0
$dllSha = $null
if (Test-Path -LiteralPath $dll) {
    $dllBytes = (Get-Item -LiteralPath $dll).Length
    $dllSha = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
}
$result = [ordered]@{
    schema = 1
    gate = 'driver-compile+self-check'
    status = $status
    csc = $csc
    exitCode = $exit
    errorCS = $errorLines.Count
    errors = $errorLines
    workDirectory = $work
    dll = $dll
    dllBytes = $dllBytes
    dllSha256 = $dllSha
    builtAt = (Get-Date -Format 'o')
    referenceCount = $refs.Count
    selfCheck = $selfCheck
    fieldCheck = $fieldCheck
    nativeExecution = $false
    command = ($csc + ' ' + ($cscArgs -join ' '))
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $work 'compile-gate.json') -Encoding utf8NoBOM
if (-not $Json) { [pscustomobject]$result | ConvertTo-Json -Depth 5 }
if ($status -ne 'PASS') { Write-Output $output; exit 1 }
exit 0
