#Requires -Version 7.0
# R10 离线自证：wrapper 必须把夹具声明的有运行时效果的键真的送进 runner（不是「代码里看得见」）。
# 正控 = 真实 wrapper 的 -EmitArgvOnly 输出与 fixture.json 一致；负控 = 删键/改值/删 save dir 必须红。
param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$id = 'boss-presentation-bulletking-room'
$fixtureDir = Join-Path $RepoRoot ("tests/fixtures/" + $id)
$wrapper = Join-Path $fixtureDir 'run.ps1'
$config = Get-Content -LiteralPath (Join-Path $fixtureDir 'fixture.json') -Raw | ConvertFrom-Json
$product = Join-Path $RepoRoot 'build/EtgMultiplayerMod.dll'
$buildRoot = Join-Path $RepoRoot 'build'
$pwshExe = (Get-Process -Id $PID).Path
$checks = [Collections.Generic.List[object]]::new()
function Check([string]$Name,[bool]$Ok,[string]$Detail = '') { $checks.Add([pscustomobject]@{name=$Name;ok=$Ok;detail=$Detail}) }

function Get-ArgvFaults($json, $cfg, $outDir, $hostDir, $clientDir) {
    $faults = [Collections.Generic.List[string]]::new()
    if ($null -eq $json) { return @('argv:no-json') }
    $keys = @($json.PSObject.Properties.Name)
    if ($keys -notcontains 'Seed') { $faults.Add('argv:seed-missing') }
    elseif ([int]$json.Seed -ne [int]$cfg.seed) { $faults.Add('argv:seed-mismatch') }
    if ([bool]$cfg.pinBossRoom) {
        if ($keys -notcontains 'BossPresentationFixturePinBossRoom') { $faults.Add('argv:pin-missing') }
        elseif (-not [bool]$json.BossPresentationFixturePinBossRoom) { $faults.Add('argv:pin-not-set') }
    }
    if ($keys -notcontains 'HostSaveDirectory') { $faults.Add('argv:host-save-missing') }
    elseif ([string]$json.HostSaveDirectory -ne $hostDir) { $faults.Add('argv:host-save-mismatch') }
    if ($keys -notcontains 'ClientSaveDirectory') { $faults.Add('argv:client-save-missing') }
    elseif ([string]$json.ClientSaveDirectory -ne $clientDir) { $faults.Add('argv:client-save-mismatch') }
    if ($keys -notcontains 'OutputDirectory') { $faults.Add('argv:out-missing') }
    elseif ([string]$json.OutputDirectory -ne $outDir) { $faults.Add('argv:out-mismatch') }
    return @($faults)
}

function Invoke-Emit([string]$WrapperPath, [string]$OutDir, [string[]]$Extra = @()) {
    $argv = @('-NoProfile','-File', $WrapperPath, '-ProductPath', $product, '-Out', $OutDir, '-EmitArgvOnly') + $Extra
    $stdout = & $pwshExe @argv 2>&1 | Out-String
    $code = $LASTEXITCODE
    $json = $null
    $jsonLine = @(($stdout -split '[\r\n]+') | Where-Object { $_.TrimStart().StartsWith('{') }) | Select-Object -First 1
    if ($jsonLine) { try { $json = $jsonLine | ConvertFrom-Json } catch { $json = $null } }
    return [pscustomobject]@{ exitCode = $code; stdout = $stdout; json = $json }
}

# ---- 正控：真实 wrapper + 与 fixture 一致的参数 ----
$preflightBefore = @(Get-ChildItem -LiteralPath $buildRoot -Directory -ErrorAction SilentlyContinue | Where-Object Name -like 'compile-preflight-*').Count
$hostDir = Join-Path $buildRoot 'argv-host-save'
$clientDir = Join-Path $buildRoot 'argv-client-save'
$outDir = Join-Path $buildRoot ('argv-emit-' + [Guid]::NewGuid().ToString('N'))
$pos = Invoke-Emit $wrapper $outDir @('-HostSaveDirectory', $hostDir, '-ClientSaveDirectory', $clientDir)
$preflightAfter = @(Get-ChildItem -LiteralPath $buildRoot -Directory -ErrorAction SilentlyContinue | Where-Object Name -like 'compile-preflight-*').Count
Check 'positive: emit exits 0' ($pos.exitCode -eq 0) ('exit=' + $pos.exitCode)
Check 'positive: emit marker present' ($pos.stdout -match 'EMIT_ARGV_ONLY') ''
Check 'positive: argv parses' ($null -ne $pos.json) ''
$faults = Get-ArgvFaults $pos.json $config $outDir $hostDir $clientDir
Check 'positive: no argv faults' ($faults.Count -eq 0) ($faults -join ',')
Check 'positive: seed forwarded equals fixture' ($null -ne $pos.json -and [int]$pos.json.Seed -eq [int]$config.seed) ''
Check 'positive: pin forwarded equals fixture' ($null -ne $pos.json -and [bool]$pos.json.BossPresentationFixturePinBossRoom -eq [bool]$config.pinBossRoom) ''
Check 'positive: save dirs forwarded' ($null -ne $pos.json -and $pos.json.HostSaveDirectory -eq $hostDir -and $pos.json.ClientSaveDirectory -eq $clientDir) ''
Check 'positive: output dir not created' (-not (Test-Path -LiteralPath $outDir)) ''
Check 'positive: no preflight created' ($preflightAfter -eq $preflightBefore) ('before=' + $preflightBefore + ' after=' + $preflightAfter)

# ---- 负控：改值必须红（wrapper 自身拒绝） ----
$negSeed = Invoke-Emit $wrapper (Join-Path $buildRoot ('argv-emit-neg-' + [Guid]::NewGuid().ToString('N'))) @('-Seed','4')
Check 'negative: seed divergence refused' ($negSeed.exitCode -ne 0 -and $negSeed.stdout -match 'INVALID\(fixture:seed-baseline-diverged\)') ('exit=' + $negSeed.exitCode)
$negPin = Invoke-Emit $wrapper (Join-Path $buildRoot ('argv-emit-negp-' + [Guid]::NewGuid().ToString('N'))) @('-PinBossRoom','false')
Check 'negative: pin override refused' ($negPin.exitCode -ne 0 -and $negPin.stdout -match 'INVALID\(fixture:pin-not-honoured\)') ('exit=' + $negPin.exitCode)
$negPinEmpty = Invoke-Emit $wrapper (Join-Path $buildRoot ('argv-emit-npe-' + [Guid]::NewGuid().ToString('N'))) @('-PinBossRoom','')
Check 'negative: empty pin argument refused' ($negPinEmpty.exitCode -ne 0 -and $negPinEmpty.stdout -match 'INVALID\(fixture:pin-argument-empty\)') ('exit=' + $negPinEmpty.exitCode)

# ---- 负控：把 wrapper 复制成「少一个键」的变体，判据必须报缺键 ----
function New-Mutant([string]$Name, [string]$DropPattern) {
    $root = Join-Path $buildRoot ('argv-mutants/' + $Name)
    $dir = Join-Path $root ('tests/fixtures/' + $id)
    $null = New-Item -ItemType Directory -Path $dir -Force
    $null = New-Item -ItemType Directory -Path (Join-Path $root 'build') -Force
    $text = Get-Content -LiteralPath $wrapper -Raw
    $mutated = $text -replace $DropPattern, ''
    if ($mutated -eq $text) { throw ('MUTANT_PATTERN_NOT_FOUND ' + $Name) }
    Set-Content -LiteralPath (Join-Path $dir 'run.ps1') -Value $mutated -Encoding UTF8
    Copy-Item -LiteralPath (Join-Path $fixtureDir 'fixture.json') -Destination $dir
    Get-ChildItem -LiteralPath $fixtureDir -Filter 'RealPlayBossPresentation*.cs' | Copy-Item -Destination $dir
    return [pscustomobject]@{ wrapper = (Join-Path $dir 'run.ps1'); build = (Join-Path $root 'build') }
}
$dropSeed = New-Mutant 'drop-seed' ([regex]::Escape('$arguments.Seed = $effectiveSeed'))
$outSeed = Join-Path $dropSeed.build 'out'
$mutSeed = Invoke-Emit $dropSeed.wrapper $outSeed @('-HostSaveDirectory', $hostDir, '-ClientSaveDirectory', $clientDir)
$mutSeedFaults = Get-ArgvFaults $mutSeed.json $config $outSeed $hostDir $clientDir
Check 'negative: dropped Seed is caught' ($mutSeedFaults -contains 'argv:seed-missing') ($mutSeedFaults -join ',')
$dropClient = New-Mutant 'drop-client-save' ([regex]::Escape('if ($ClientSaveDirectory) { $arguments.ClientSaveDirectory = [IO.Path]::GetFullPath($ClientSaveDirectory) }'))
$outClient = Join-Path $dropClient.build 'out'
$mutClient = Invoke-Emit $dropClient.wrapper $outClient @('-HostSaveDirectory', $hostDir, '-ClientSaveDirectory', $clientDir)
$mutClientFaults = Get-ArgvFaults $mutClient.json $config $outClient $hostDir $clientDir
Check 'negative: dropped ClientSaveDirectory is caught' ($mutClientFaults -contains 'argv:client-save-missing') ($mutClientFaults -join ',')
# 反向自证：正控的判据不是「永远绿」——把正控 json 的 Seed 改掉，同一判据必须报错
$tampered = $pos.json | ConvertTo-Json | ConvertFrom-Json
$tampered.Seed = 4
$tamperedFaults = Get-ArgvFaults $tampered $config $outDir $hostDir $clientDir
Check 'positive-control gate is not vacuous' ($tamperedFaults -contains 'argv:seed-mismatch') ($tamperedFaults -join ',')

$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
if ($fail.Count) { throw ('wrapper argv checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS bulletking wrapper argv checks=' + $checks.Count)
