param(
    [string]$SourceDirectory = '',
    [string]$Compiler = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (!$Compiler) { $Compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe' }
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
if (![IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be an absolute fresh TEMP path.' }
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (!$Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists; choose a fresh directory.' }

# 用词法遮罩只计源码花括号，返回完整原文；不重写待测方法，不用行号、哈希或 manifest。
# 缺少新 clear 是唯一可选项：不补空方法，C# 测试通过 Reflection 报真实缺方法/残留断言。
function Get-SourceBlock([string]$Text, [string]$Signature, [switch]$Optional) {
    $matches = [regex]::Matches($Text, '(?m)^' + [regex]::Escape($Signature) + '\r?$')
    if ($matches.Count -eq 0 -and $Optional) { return '' }
    if ($matches.Count -ne 1) { throw "Source signature must occur once: $Signature" }
    $mask = [regex]::Replace($Text,
        '(?s)//[^\r\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''',
        [Text.RegularExpressions.MatchEvaluator]{ param($match) return (' ' * $match.Length) })
    $start = $matches[0].Index
    $open = $mask.IndexOf('{', $start)
    if ($open -lt 0) { throw "Missing source body: $Signature" }
    $depth = 0
    for ($i = $open; $i -lt $mask.Length; $i++) {
        if ($mask[$i] -eq '{') { $depth++ }
        elseif ($mask[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) }
        }
    }
    throw "Unclosed source body: $Signature"
}

function Get-Constants([string]$Text, [string[]]$Names) {
    $lines = foreach ($name in $Names) {
        $matches = [regex]::Matches($Text,
            '(?m)^        (?:private|public) const \w+ ' + [regex]::Escape($name) + ' = [^\r\n]+\r?$')
        if ($matches.Count -ne 1) { throw "Source constant must occur once: $name" }
        $matches[0].Value
    }
    return $lines -join "`r`n"
}

$subParts = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemySubParts.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemySubPartsWire.cs'))
$protocol = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
$clear = Get-SourceBlock $subParts '        private void ClearEnemySubPartsState()' -Optional
$members = @(
    (Get-Constants $subParts @('EnemySubPartsPendingSeconds', 'EnemySubPartsPendingMax', 'ToadieScepterPendingMax')),
    (Get-SourceBlock $subParts '        private sealed class SubPartView'),
    (Get-SourceBlock $subParts '        private sealed class PendingSubPart'),
    (Get-SourceBlock $subParts '        private sealed class ToadieScepterView')
)
# 六表、batch、scratch、计时器和计数器保持真实声明，避免测试另造状态模型。
$fieldStart = [regex]::Matches($subParts, '(?m)^        private readonly Dictionary<int, SubPartView> enemySubPartViews = [^\r\n]+\r?$')
$fieldEnd = [regex]::Matches($subParts, '(?m)^        private long enemySubPartsLogLines;\r?$')
if ($fieldStart.Count -ne 1 -or $fieldEnd.Count -ne 1 -or $fieldEnd[0].Index -le $fieldStart[0].Index) {
    throw 'Actual subpart field span was not found uniquely.'
}
$members += $subParts.Substring($fieldStart[0].Index,
    $fieldEnd[0].Index + $fieldEnd[0].Length - $fieldStart[0].Index)
$members += @(
    (Get-SourceBlock $subParts '        private void AcceptToadieScepterRecord(EnemySubPartsWire.Record record)'),
    (Get-SourceBlock $subParts '        private void HandleEnemySubParts(byte[] data)'),
    (Get-SourceBlock $mod '        private static bool IsEnemySampleNewer(uint incoming, uint previous)'),
    $clear
)
$wireMembers = @(
    (Get-Constants $wire @('Message', 'HeaderSize', 'RecordSize', 'MaxRecords',
        'FlagClipPresent', 'FlagSpritePresent', 'FlagPlaying', 'FlagVisible', 'KnownFlags',
        'PartVfx', 'PartShadow', 'PartToadieScepter', 'ReservedOffset', 'CountOffset', 'RevisionOffset',
        'IdOffset', 'PartOffset', 'FlagsOffset', 'ClipKeyOffset', 'FrameOffset', 'SpriteIdOffset',
        'PosXOffset', 'PosYOffset', 'AngleOffset', 'ScaleXOffset', 'ScaleYOffset', 'SeqOffset', 'ClipFpsOffset')),
    (Get-SourceBlock $wire '        public sealed class Record'),
    (Get-SourceBlock $wire '        public static byte[] Build(byte revision, IList<Record> records, int start, int count)'),
    (Get-SourceBlock $wire '        public static bool ReadRecord(byte[] data, int index, Record target)'),
    (Get-SourceBlock $wire '        public static bool Validate(byte[] data, byte revision)')
)
$protocolConstants = Get-Constants $protocol @('Revision', 'EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')
$clearEnemies = Get-SourceBlock $mod '        private void ClearEnemies()'
$utf8 = [Text.UTF8Encoding]::new($false)
$null = New-Item -ItemType Directory -Path $Out
$productPath = Join-Path $Out 'EnemySubPartsProductSlice.cs'
$wirePath = Join-Path $Out 'EnemySubPartsWireSlice.cs'
$entryPath = Join-Path $Out 'ClearEnemies.source.txt'
$testPath = Join-Path $Out 'EnemySubPartsStateTests.cs'
[IO.File]::WriteAllText($productPath,
    "using System; using System.Collections.Generic; using UnityEngine;`r`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`r`n" +
    ($members -join "`r`n") + "`r`n} }", $utf8)
[IO.File]::WriteAllText($wirePath,
    "using System; using System.Collections.Generic;`r`nnamespace EtgMultiplayer { public static class WireProtocol {`r`n" +
    $protocolConstants + "`r`n} public static class EnemySubPartsWire {`r`n" +
    ($wireMembers -join "`r`n") + "`r`n} }", $utf8)
[IO.File]::WriteAllText($entryPath, $clearEnemies, $utf8)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EnemySubPartsStateTests.cs') -Destination $testPath
$exe = Join-Path $Out 'EnemySubPartsStateTests.exe'
$result = [ordered]@{
    status = 'INCOMPLETE'; source = $SourceDirectory; output = $Out
    clearMethodPresent = ![string]::IsNullOrEmpty($clear); compileExit = $null; testExit = $null
    nativeExecution = $false; windowUsed = $false
    boundary = '真实完整 Accept/Handle/Clear、序号比较、状态声明、wire Build/Read/Validate 与常量原文切片。Unity/actor/动画组件/时间及 IsClient 为桩；未执行原生动画、DeathDrop、网络或游戏。ClearEnemies 仅源码关联检查，不是实机。编译或执行异常不算修前红控。'
    checks = 0; failures = @()
}
$framework = Split-Path -Parent $Compiler
$compileArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
    '/main:EnemySubPartsStateTests', "/reference:$(Join-Path $framework 'System.dll')", "/out:$exe",
    $productPath, $wirePath, (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'), $testPath)
$compile = @(& $Compiler @compileArguments 2>&1)
$result.compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, $utf8)
if ($result.compileExit -ne 0) {
    $result.status = 'COMPILE_ERROR_NOT_RED'
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    Write-Output "SUBPART_STATE COMPILE_ERROR_NOT_RED output=$Out"
    exit 2
}
$output = @(& $exe $entryPath 2>&1)
$result.testExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $Out 'tests.log'), [string[]]$output, $utf8)
$result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
$result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
$exitCode = 2
if ($result.testExit -eq 0 -and $result.failures.Count -eq 0 -and $result.checks -gt 0) {
    $result.status = 'PASS_BOUNDARY_NOT_NATIVE'
    $exitCode = 0
}
elseif ($result.testExit -eq 1 -and $result.failures.Count -gt 0) {
    $result.status = 'FAILED_BOUNDARY_ASSERTIONS'
    $exitCode = 1
}
else { $result.status = 'EXECUTION_ERROR_NOT_RED' }
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
$output | ForEach-Object { Write-Output $_ }
Write-Output ("SUBPART_STATE status={0} checks={1} failures={2} output={3}" -f
    $result.status, $result.checks, $result.failures.Count, $Out)
# 只写本次新目录，无删除或部署。切片与 EXE 暂留供执行者核验/红控，清理归执行者。
exit $exitCode
