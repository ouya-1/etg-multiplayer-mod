function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$run = Join-Path ([IO.Path]::GetTempPath()) ('enemy-shard-fx-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEnemyShardFx.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in @('BuildEnemyShardBurstPacket', 'ReadEnemyShardBurstRecord', 'ValidateEnemyShardBurst',
    'QuantizeShardForce', 'QuantizeShardSpawn')) {
    $m = [regex]::Matches($body, '(?ms)^        private static [^\r\n]*\b' + $name + '\(.*?^        \}')
    if ($m.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
foreach ($name in @('MsgEnemyShardBurst', 'EnemyShardBurstHeaderSize', 'EnemyShardBurstRecordSize',
    'EnemyShardBurstPerDeathMax', 'EnemyShardBurstChunkMax', 'EnemyShardBurstPendingMax',
    'EnemyShardBurstForceUnits', 'EnemyShardBurstSpawnUnits')) {
    $m = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
    if ($m.Count -ne 1) { throw "Constant extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
$m = [regex]::Matches($body, '(?ms)^        private const int EnemyShardBurstMaxRecords\b.*?;')
if ($m.Count -ne 1) { throw 'MaxRecords extraction mismatch' }
$pieces.Add($m[0].Value)
$m = [regex]::Matches($body, '(?ms)^        private sealed class EnemyShardBurstRecord\b.*?^        \}')
if ($m.Count -ne 1) { throw 'Record class extraction mismatch' }
$pieces.Add($m[0].Value)
$pieces.Add('} }')
$baseline = $pieces -join "`r`n"
$extracted = Join-Path $run 'EnemyShardFxWireMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot '../../../support/restored-companions/EnemyShardFxWireTests.cs'
Copy-Item $source,$fixture,$PSCommandPath -Destination $run
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'EnemyShardFxWireTests.exe'
$writer = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $writer
if ($LASTEXITCODE -ne 0) { throw "Wire compilation failed: $run" }
$output = & $exe
$code = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($code -ne 0) { throw "Wire regression failed: $run" }
$mutations = @(
    @{ Name='opcode-wrong'; Old='private const byte MsgEnemyShardBurst = 0x1B;'; New='private const byte MsgEnemyShardBurst = 0x1C;'; Failure='opcode must be 0x1B' },
    @{ Name='magic-not-checked'; Old='if (BitConverter.ToUInt32(data, start) != WireProtocol.Magic) return false;'; New='if (false) return false;'; Failure='wrong magic is refused' },
    @{ Name='header-reserved-not-checked'; Old='if (data[start + 5] != 0) return false;'; New='if (false) return false;'; Failure='non-zero header reserved byte is refused' },
    @{ Name='revision-not-checked'; Old='if (data[start + 7] != revision) return false;'; New='if (false) return false;'; Failure='wrong revision is refused' },
    @{ Name='record-reserved-not-checked'; Old='if (BitConverter.ToUInt16(data, start + off + 26) != 0u) return false;'; New='if (false) return false;'; Failure='non-zero record reserved word is refused' },
    @{ Name='force-quantisation-not-clamped'; Old='value * EnemyShardBurstForceUnits'; New='value * (EnemyShardBurstForceUnits + 1f)'; Failure='force quantisation x100' },
    @{ Name='max-records-derivation-wrong'; Old='(WireProtocol.MaxInnerPayload - EnemyShardBurstHeaderSize) / EnemyShardBurstRecordSize'; New='(WireProtocol.MaxInnerPayload - EnemyShardBurstHeaderSize) / (EnemyShardBurstRecordSize - 1)'; Failure='MaxRecords=(1164-8)/28=41' },
    @{ Name='record-offset-wrong'; Old='record.forceY = BitConverter.ToInt16(data, off + 6);'; New='record.forceY = BitConverter.ToInt16(data, off + 7);'; Failure='round-trip forceY' }
)
foreach ($mutation in $mutations) {
    if ([regex]::Matches($baseline, [regex]::Escape($mutation.Old)).Count -ne 1) { throw "Mutation not unique: $($mutation.Name)" }
    $mutated = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutated, $baseline.Replace($mutation.Old, $mutation.New))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutated $fixture $writer *> (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $mutantOutput = & $mutantExe
    $mutantCode = $LASTEXITCODE
    $mutantOutput | Set-Content (Join-Path $run ($mutation.Name + '-result.log')) -Encoding utf8
    if ($mutantCode -eq 0 -or ($mutantOutput -join "`n") -notmatch [regex]::Escape('FAIL ' + $mutation.Failure)) {
        throw "Expected wire mutation not detected: $($mutation.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Write-Output "ENEMY-SHARD-FX-WIRE-EVIDENCE $run"
# 每个变异体的正常结局就是非零退出（它必须让断言失败）。最后一个变异跑完后 $LASTEXITCODE
# 仍停在那次「预期失败」上，脚本会把自己判成红。这里显式收尾，只有上面任何 throw 才是真失败。
exit 0
