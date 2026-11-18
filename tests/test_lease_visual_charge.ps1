param([string]$ProductSource, [string]$FrozenCommon, [string]$Output, [switch]$ExpectFailure, [switch]$MimicIntro)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $ProductSource) { $ProductSource = Join-Path $project 'src' }
if (-not $Output) { $Output = Join-Path $project ('local/lease-visual-charge-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if (Test-Path -LiteralPath $Output) { throw 'Fresh timestamp evidence only.' }
$inputs = Join-Path $Output 'inputs'
[void](New-Item -ItemType Directory -Path $inputs)
$products = 'EtgMultiplayerBeholsterCharge.cs','EtgMultiplayerBeholsterChargeWire.cs','EtgMultiplayerMeduziMuzzle.cs','EtgMultiplayerCannonbalrogEyes.cs'
if (Test-Path -LiteralPath (Join-Path $ProductSource 'EtgMultiplayerMimicIntro.cs')) { $products += 'EtgMultiplayerMimicIntro.cs' }
if (Test-Path -LiteralPath (Join-Path $ProductSource 'EtgMultiplayerReplaySpriteMesh.cs')) { $products += 'EtgMultiplayerReplaySpriteMesh.cs' }
$common = 'EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerBossChildrenWire.cs'
$fixtures = 'EnemyLaserRuntimeTests.cs','BeholsterChargeTests.cs','CannonbalrogEyeTests.cs','LeaseVisualChargeRegression.cs'
if ($MimicIntro) { $fixtures += 'MimicIntroPresentationTests.cs' }
$manifest = @()
foreach ($name in @($products) + @($common) + @($fixtures)) {
    $role = if ($name -in $products) { 'product' } elseif ($name -in $common) { 'common' } else { 'fixture' }
    $base = if ($role -eq 'product') { $ProductSource } elseif ($FrozenCommon) { Join-Path $FrozenCommon 'inputs' }
        elseif ($role -eq 'common') { Join-Path $project 'src' } else { $PSScriptRoot }
    $source = Join-Path $base $name
    $copy = Join-Path $inputs $name
    Copy-Item -LiteralPath $source -Destination $copy
    $manifest += [ordered]@{role=$role;name=$name;source=$source;snapshot=$copy}
}
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $Output (Split-Path -Leaf $PSCommandPath))
$shared = Get-Content -LiteralPath (Join-Path $inputs 'EnemyLaserRuntimeTests.cs') -Raw
$at = $shared.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal)
if ($at -le 0) { throw 'Shared deterministic engine fixture marker absent.' }
$engine = Join-Path $inputs 'EngineStubs.generated.cs'
$shared.Substring(0,$at) | Set-Content -LiteralPath $engine -Encoding utf8NoBOM
$protocol = Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerProtocol.cs') -Raw
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
if (-not $revision.Success) { throw 'Explicit protocol revision absent.' }
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $Output 'lease-visual-charge.exe'
$entryPoint = if ($MimicIntro) { 'MimicIntroPresentationEntry' } else { 'LeaseVisualChargeEntry' }
$compileArgs = @('-nologo','-utf8output','-codepage:65001','-langversion:5',('-main:' + $entryPoint),('-out:' + $exe),$engine)
$compileArgs += @($manifest | Where-Object { $_.name -ne 'EnemyLaserRuntimeTests.cs' } | ForEach-Object snapshot)
$compileOutput = @(& $compiler @compileArgs 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $Output 'compile.log') -Encoding utf8NoBOM
$testExit = $null; $checkCount = 0; $failureCount = 0; $complete = $false; $text = @()
if ($compileExit -eq 0) {
    $text = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $Output 'test.log') -Encoding utf8NoBOM
    $match = [regex]::Matches(($text -join "`n"), '(?m)^Lease visual charge: (\d+) checks, (\d+) failures\.$')
    $complete = $match.Count -eq 1
    if ($complete) { $checkCount=[int]$match[0].Groups[1].Value; $failureCount=[int]$match[0].Groups[2].Value }
}
$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Output 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{path=$Output;protocol=[int]$revision.Groups[1].Value;compiler=$compiler;compileArgs=$compileArgs;
    compileExit=$compileExit;testExit=$testExit;complete=$complete;checks=$checkCount;failures=$failureCount;expectFailure=[bool]$ExpectFailure;
    fixture='actual unchanged product capture/codec/replay/draw; deterministic Unity engine and transport boundary, no native execution';
    nativeUnityExecution=$false;deployed=$false;inputs=$manifest;command=$MyInvocation.Line}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Output 'result.json') -Encoding utf8NoBOM
$compileOutput | Write-Output; $text | Write-Output
Write-Output ('LEASE-CHARGE-EVIDENCE ' + $Output)
if ($compileExit -ne 0 -or -not $complete -or @($text | Where-Object { $_ -match 'UNEXPECTED|Unhandled Exception|CASE_ERROR' }).Count) { throw 'Fixture did not complete; not a proven failing regression.' }
if ($ExpectFailure) {
    if ($testExit -ne 1 -or $failureCount -le 0) { throw 'Expected original product failure was not reproduced.' }
} elseif ($testExit -ne 0 -or $failureCount -ne 0) { throw 'Lease visual charge regression failed.' }
