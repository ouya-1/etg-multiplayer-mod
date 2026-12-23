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
. (Join-Path $project 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles $source
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = @(
    foreach ($name in 'BuildEnemyShardBurstPacket','ReadEnemyShardBurstRecord','QuantizeShardForce','QuantizeShardSpawn') {
        (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Source
    }
    foreach ($name in 'MsgEnemyShardBurst','EnemyShardBurstHeaderSize','EnemyShardBurstRecordSize','EnemyShardBurstMaxRecords',
        'EnemyShardBurstPerDeathMax','EnemyShardBurstChunkMax','EnemyShardBurstPendingMax','EnemyShardBurstForceUnits','EnemyShardBurstSpawnUnits') {
        (Get-TestMember -Index $index -TypeName $owner -Kind Field -Name $name).Source
    }
    (Get-TestMember -Index $index -TypeName $owner -Kind NestedType -Name EnemyShardBurstRecord).Source
)
$baseline = "using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" +
    [Environment]::NewLine + ($members -join [Environment]::NewLine) + [Environment]::NewLine + '} }'
$extracted = Join-Path $run 'EnemyShardFxWireMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot '../../../support/restored-companions/EnemyShardFxWireTests.cs'
$wire = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerEnemyShardFxWire.cs'
$protocol = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs'
$stream = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerReliableStream.cs'
$wireText = [IO.File]::ReadAllText($wire)
Copy-Item $source,$wire,$protocol,$stream,$fixture,$PSCommandPath -Destination $run
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'EnemyShardFxWireTests.exe'
$writer = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $writer $wire $protocol $stream
if ($LASTEXITCODE -ne 0) { throw "Wire compilation failed: $run" }
$output = & $exe
$code = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($code -ne 0) { throw "Wire regression failed: $run" }
$mutations = @(
    @{ Target='Wire'; Name='opcode-wrong'; Old='internal const byte Message = 0x1B;'; New='internal const byte Message = 0x1C;'; Failure='opcode must be 0x1B' },
    @{ Target='Wire'; Name='magic-not-checked'; Old='if (BitConverter.ToUInt32(data, offset) != WireProtocol.Magic) return false;'; New='if (false) return false;'; Failure='wrong magic is refused' },
    @{ Target='Wire'; Name='header-reserved-not-checked'; Old='if (data[offset + 5] != 0) return false;'; New='if (false) return false;'; Failure='non-zero header reserved byte is refused' },
    @{ Target='Wire'; Name='revision-not-checked'; Old='if (data[offset + 7] != revision) return false;'; New='if (false) return false;'; Failure='wrong revision is refused' },
    @{ Target='Wire'; Name='record-reserved-not-checked'; Old='if (BitConverter.ToUInt16(data, offset + off + 26) != 0u) return false;'; New='if (false) return false;'; Failure='non-zero record reserved word is refused' },
    @{ Target='Host'; Name='force-quantisation-not-clamped'; Old='value * EnemyShardBurstForceUnits'; New='value * (EnemyShardBurstForceUnits + 1f)'; Failure='force quantisation x100' },
    @{ Target='Wire'; Name='max-records-derivation-wrong'; Old='(WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize'; New='(WireProtocol.MaxInnerPayload - HeaderSize) / (RecordSize - 1)'; Failure='MaxRecords=(1164-8)/28=41' },
    @{ Target='Host'; Name='record-offset-wrong'; Old='record.forceY = BitConverter.ToInt16(data, off + 6);'; New='record.forceY = BitConverter.ToInt16(data, off + 7);'; Failure='round-trip forceY' }
)
# Match C# tokens, not indentation, comments, or line endings. Every control must
# still compile, run, and trip the designated behavioral assertion.
foreach ($mutation in $mutations) {
    $basis = if ($mutation.Target -eq 'Wire') { $wireText } else { $baseline }
    $tokens = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($basis).GetRoot().DescendantTokens())
    $needle = @([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($mutation.Old) | Where-Object Text)
    $sites = @(for ($i = 0; $i -le $tokens.Count - $needle.Count; $i++) {
        if ($tokens[$i].Text -cne $needle[0].Text) { continue }
        for ($j = 1; $j -lt $needle.Count -and $tokens[$i+$j].Text -ceq $needle[$j].Text; $j++) {}
        if ($j -eq $needle.Count) { $i }
    })
    if ($sites.Count -ne 1) { throw "Expected one mutation site: $($mutation.Name); found $($sites.Count)" }
    $from = $tokens[$sites[0]].Span.Start
    $to = $tokens[($sites[0]+$needle.Count-1)].Span.End
    $mutated = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutated, $basis.Remove($from,$to-$from).Insert($from,$mutation.New))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    $units = if ($mutation.Target -eq 'Wire') { $extracted,$mutated } else { $mutated,$wire }
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" @units $fixture $writer $protocol $stream *> (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $mutantOutput = & $mutantExe
    $mutantCode = $LASTEXITCODE
    $mutantOutput | Set-Content (Join-Path $run ($mutation.Name + '-result.log')) -Encoding utf8
    if ($mutantCode -ne 1 -or $mutantOutput -cnotcontains ('FAIL ' + $mutation.Failure)) {
        throw "Expected wire mutation not detected: $($mutation.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Write-Output "ENEMY-SHARD-FX-WIRE-EVIDENCE $run"
# 每个变异体的正常结局就是非零退出（它必须让断言失败）。最后一个变异跑完后 $LASTEXITCODE
# 仍停在那次「预期失败」上，脚本会把自己判成红。这里显式收尾，只有上面任何 throw 才是真失败。
exit 0
