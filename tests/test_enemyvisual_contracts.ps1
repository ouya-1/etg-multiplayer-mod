param([string]$OutputDirectory = '')

# Offline gate for the enemy replica's snapshot visual contract (round 17, item 4):
# tests/EnemyVisualRuntimeTests.cs pinned this contract in-process, but that suite was
# deprecated in round 12 (tests/runtime-smoke-status.md) and nothing has executed those
# assertions since.  This gate runs the same contract without Unity, the game or a deploy:
#
#   * it reads the WIRE layout (flag bits, reserved mask, record size, offsets) straight out
#     of the shipped EtgMultiplayerMod.cs, so the cases below are tied to the product's
#     own encoder/decoder instead of to a copy of them (a product that moves the bits reds
#     here with a named reading instead of silently reshaping what a teammate sees);
#   * it asserts the two apply sites that make the visual and the hitbox independent, and
#     that no source site ever enables native AI/animation on a replica;
#   * it compiles tests/EnemyVisualContractCases.cs with csc -langversion:5 and runs it;
#   * it re-runs the same cases with the two visual bits swapped and requires them to FAIL,
#     which is the red-capability proof for everything above (a gate that cannot red is not
#     a gate).
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework validation.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\probe-enemyvisual-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

$modSource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerMod.cs'
$caseSource = Join-Path $PSScriptRoot 'EnemyVisualContractCases.cs'
$inputs = @($caseSource, $modSource, $PSCommandPath)
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
Copy-Item -LiteralPath $caseSource -Destination $out
Copy-Item -LiteralPath $modSource -Destination $out

$red = New-Object System.Collections.Generic.List[string]
$modLines = Get-Content -LiteralPath $modSource

# `$Matches` is function-scoped, so the captures come back in the returned record instead of
# being read out of the caller (reading it there is a null-array error, not a named failure).
function Find-Line([string]$pattern, [string]$label) {
    for ($i = 0; $i -lt $modLines.Count; $i++) {
        if ($modLines[$i] -match $pattern) {
            return @{ line = ($i + 1); text = $modLines[$i].Trim(); g = @($Matches[1], $Matches[2], $Matches[3]) }
        }
    }
    $red.Add(('ENEMYVISUAL-SOURCE-MISSING ' + $label + ' (pattern: ' + $pattern + ')'))
    return $null
}

# --- the wire layout, read out of the product's own encoder/decoder ---------------------------
# 第 20 轮：编码器多了两个**负向隐藏位**（bits 3-4），且 OR 链跨行 ⇒ 正则**去掉收尾锚点**（旧写法
# 锚死 `))`，多行 OR 一落地就直接 throw），只捕获前三位；后两位与掩码另开两条 Find-Line 取（见下）。
$encode = Find-Line 'pkt\[off \+ 6\] = \(byte\)\(\(flip \? (\d+) : 0\) \| \(hittable \? (\d+) : 0\) \| \(visible \? (\d+) : 0\)' 'encoder flag composition'
$encodeWeapon = Find-Line '\(gunDrawn \? 0 : EnemySnapFlagGunHidden\) \| \(handDrawn \? 0 : EnemySnapFlagHandHidden\)' 'encoder weapon hide bits'
$gunHiddenDecl = Find-Line 'private const byte EnemySnapFlagGunHidden = (\d+);' 'gun-hidden flag value'
$handHiddenDecl = Find-Line 'private const byte EnemySnapFlagHandHidden = (\d+);' 'hand-hidden flag value'
$goneDecl = Find-Line 'private const byte EnemySnapFlagGone = (\d+);' 'gone flag value'
$inactiveDecl = Find-Line 'private const byte EnemySnapFlagInactive = (\d+);' 'inactive flag value'
$engagedDecl = Find-Line 'private const byte EnemySnapFlagEngaged = (\d+);' 'engaged flag value'
# 第 20 轮：解码器改成**具名常量**（`(flags & EnemySnapFlagFlip) != 0`）⇒ 正则两种写法都认，
# 取不到字面量就回落去读声明（下面按名字解析五个值）；旧的字面量 `~7` 守卫已不存在，改用具名守卫。
$decodeFlip = Find-Line 's\.flip = \(flags & (?:EnemySnapFlagFlip|(\d+))\) != 0;' 'decoder flip bit'
$decodeHit = Find-Line 's\.hittable = \(flags & (?:EnemySnapFlagHittable|(\d+))\) != 0;' 'decoder hittable bit'
$decodeVis = Find-Line 's\.visible = \(flags & (?:EnemySnapFlagVisible|(\d+))\) != 0;' 'decoder visible bit'
$flipDecl = Find-Line 'private const byte EnemySnapFlagFlip = (\d+);' 'flip flag value'
$hitDecl = Find-Line 'private const byte EnemySnapFlagHittable = (\d+);' 'hittable flag value'
$visDecl = Find-Line 'private const byte EnemySnapFlagVisible = (\d+);' 'visible flag value'
$recordSize = Find-Line 'private const int EnemySnapshotRecordSize = (\d+);' 'snapshot record size'
$seqCopy = Find-Line 'GetBytes\(state\.sampleSeq\), 0, pkt, off \+ (\d+), 4\)' 'sequence field offset'
$applyHit = Find-Line 'body\.CollideWithOthers = st\.hittable;' 'hitbox apply site'
$applyVis = Find-Line 'sprite\.renderer\.enabled = state\.visible;' 'renderer apply site'

$flipBit = -1; $hitBit = -1; $visBit = -1; $mask = -1; $size = -1; $flagOff = -1; $seqOff = -1
$gunHiddenBit = -1; $handHiddenBit = -1
if ($encode) {
    $flagOff = 6
    $flipBit = [int]$encode.g[0]; $hitBit = [int]$encode.g[1]; $visBit = [int]$encode.g[2]
}
# 声明是权威值：解码器给的是名字时，值从这里来（两处都读不到才算缺）。
if ($flipDecl) { $flipBit = [int]$flipDecl.g[0] }
if ($hitDecl) { $hitBit = [int]$hitDecl.g[0] }
if ($visDecl) { $visBit = [int]$visDecl.g[0] }
if ($decodeFlip -and $decodeFlip.g[0]) { $flipBit = [int]$decodeFlip.g[0] }
if ($decodeHit -and $decodeHit.g[0]) { $hitBit = [int]$decodeHit.g[0] }
if ($decodeVis -and $decodeVis.g[0]) { $visBit = [int]$decodeVis.g[0] }
if ($gunHiddenDecl) { $gunHiddenBit = [int]$gunHiddenDecl.g[0] }
if ($handHiddenDecl) { $handHiddenBit = [int]$handHiddenDecl.g[0] }
$mask = $flipBit -bor $hitBit -bor $visBit -bor $gunHiddenBit -bor $handHiddenBit -bor
    [int]$goneDecl.g[0] -bor [int]$inactiveDecl.g[0] -bor [int]$engagedDecl.g[0]
if ($recordSize) { $size = [int]$recordSize.g[0] }
if ($seqCopy) { $seqOff = [int]$seqCopy.g[0] }

$layout = @($flipBit, $hitBit, $visBit, $mask, $size, $flagOff, $seqOff, $gunHiddenBit, $handHiddenBit)
Write-Output ('ENEMYVISUAL-LAYOUT flip=' + $flipBit + ' hittable=' + $hitBit + ' visible=' + $visBit + ' reservedMask=' + $mask + ' recordSize=' + $size + ' flagsOffset=' + $flagOff + ' seqOffset=' + $seqOff + ' gunHidden=' + $gunHiddenBit + ' handHidden=' + $handHiddenBit)
if ($encode) { Write-Output ('ENEMYVISUAL-ENCODE EtgMultiplayerMod.cs:' + $encode.line + ' ' + $encode.text) }
if ($encodeWeapon) { Write-Output ('ENEMYVISUAL-ENCODE-WEAPON EtgMultiplayerMod.cs:' + $encodeWeapon.line + ' ' + $encodeWeapon.text) }
if ($applyHit) { Write-Output ('ENEMYVISUAL-APPLY-HITBOX EtgMultiplayerMod.cs:' + $applyHit.line + ' ' + $applyHit.text) }
if ($applyVis) { Write-Output ('ENEMYVISUAL-APPLY-RENDERER EtgMultiplayerMod.cs:' + $applyVis.line + ' ' + $applyVis.text) }

# --- replicas never enable native AI or animation playback -----------------------------------
$aiHits = New-Object System.Collections.Generic.List[string]
foreach ($source in (Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Recurse -Filter '*.cs')) {
    $n = 0
    foreach ($row in (Get-Content -LiteralPath $source.FullName)) {
        $n++
        if ($row -match 'behaviorSpeculator\.enabled\s*=\s*true' -or $row -match 'spriteAnimator\.enabled\s*=\s*true') {
            $aiHits.Add($source.Name + ':' + $n)
        }
    }
}
Write-Output ('ENEMYVISUAL-NO-AI-ENABLE hits=' + $aiHits.Count + ' (replica rendering must not restart native AI/animation)')
if ($aiHits.Count -gt 0) {
    foreach ($hit in $aiHits) { $red.Add('ENEMYVISUAL-AI-ENABLED ' + $hit + ' enables native AI or animation on a replica') }
}

# --- the offline cases ------------------------------------------------------------------------
$dll = Join-Path $out 'EnemyVisualContracts.dll'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$frozen = Join-Path $out 'EnemyVisualContractCases.cs'
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:library "-out:$dll" $frozen 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "enemy-visual contract compile failed: $out`n$compileLog" }
Add-Type -Path $dll

$failures = [int][EnemyVisualContractCases]::Run($out, [int[]]$layout)
Write-Output ('ENEMYVISUAL-CASES failures=' + $failures + ' layout=' + ($layout -join ','))

# Red-capability: the same cases with the two visual bits swapped must fail.  Without this a
# green run proves nothing about the gate - it only proves the gate ran.
# 位 3-4 是**非交换**的负向位：把两位对调，用例必须红（这就是"换位即兼容性破坏"的证据）。
$swapped = @($flipBit, $visBit, $hitBit, $mask, $size, $flagOff, $seqOff, $handHiddenBit, $gunHiddenBit)
$mutantDir = Join-Path $out 'mutant'
$null = New-Item -ItemType Directory -Path $mutantDir
$mutantFailures = [int][EnemyVisualContractCases]::Run($mutantDir, [int[]]$swapped)
Write-Output ('ENEMYVISUAL-MUTANT failures=' + $mutantFailures + ' layout=' + ($swapped -join ','))
if ($mutantFailures -le 0) { $red.Add('ENEMYVISUAL-RED-CAPABILITY-MISSING the swapped-bit control did not fail, so the cases cannot red') }

Write-Output ('ENEMYVISUAL failures=' + ($failures + $red.Count) + ' artifacts=' + $out)
foreach ($line in $red) { Write-Output $line }
if (($failures + $red.Count) -gt 0) { exit 1 }
exit 0
