#requires -Version 7.0
# Offline C# 5 language check using PS7's in-memory compiler; never loads the game/mod as code.
param(
    [string]$NativeDir = '',
    [string]$ModDll = '',
    [string]$Cecil = ''
)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $base)
if (!$ModDll) { $ModDll = Join-Path $repo 'build/EtgMultiplayerMod.dll' }
if (!$Cecil) { $Cecil = Join-Path $base 'bin/Mono.Cecil.dll' }
function Checked([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    for ($cursor = $item; $null -ne $cursor;) {
        if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $Path" }
        if ($cursor.FullName -ieq $repo) { return $item.FullName }
        if (!$cursor.FullName.StartsWith($repo + '\',[StringComparison]::OrdinalIgnoreCase)) { break }
        $cursor = if ($cursor -is [IO.DirectoryInfo]) { $cursor.Parent } else { $cursor.Directory }
    }
    throw "Outside repository: $Path"
}
$ModDll = Checked $ModDll
$cecil = Checked $Cecil
# Only this read-only input may be outside the repository.
if (!$NativeDir) { $NativeDir = Join-Path $repo '..\EtG_Data\Managed' }
if (!(Test-Path -LiteralPath $NativeDir -PathType Container)) { throw "Missing native directory: $NativeDir" }
$NativeDir = (Get-Item -LiteralPath $NativeDir).FullName
if (!(Test-Path -LiteralPath (Join-Path $NativeDir 'Assembly-CSharp.dll') -PathType Leaf)) {
    throw "Missing Assembly-CSharp.dll in $NativeDir"
}
$src = 'Program.cs','HarmonyIndex.cs','Rules\AuditModels.cs','Rules\QuarantineEntryRule.cs','Rules\NonIdempotentApiRule.cs',
    'Rules\LoopAudioPairRule.cs','Rules\AnimatorHealthRule.cs','Rules\HotPathBoxingRule.cs' |
    ForEach-Object { Checked (Join-Path $base $_) }
$null = [System.Reflection.Assembly]::LoadFrom($cecil)
$refs = @($cecil,'System.Linq','System.Collections','System.Security.Cryptography','System.Console',
    'System.Text.RegularExpressions','System.Runtime','System.Diagnostics.Process','System.Diagnostics.Debug',
    'System.IO','System.IO.FileSystem','mscorlib','System.Text.Encoding.Extensions','netstandard','System.Runtime.Extensions')
$types = Add-Type -Path $src -ReferencedAssemblies $refs -CompilerOptions '/langversion:5' -PassThru
$method = ($types | Where-Object Name -eq 'Program').GetMethod('Main',[System.Reflection.BindingFlags]'Static,NonPublic')
function Scan([string]$Dll, [string[]]$Options) {
    $writer = [IO.StringWriter]::new()
    $prev = [Console]::Out
    try {
        [Console]::SetOut($writer)
        $argv = [string[]](@('scan','--mod',$Dll,'--native',$NativeDir) + $Options)
        $rc = $method.Invoke($null,(,$argv))
    } finally { [Console]::SetOut($prev) }
    $report = $writer.ToString() | ConvertFrom-Json
    if ($report.exitCode -ne $rc) { throw 'Exit code mismatch' }
    return $report
}
$work = (New-Item -ItemType Directory -Path (Join-Path $base ('.test-' + [guid]::NewGuid().ToString('N')))).FullName
$baseline = Join-Path $work 'baseline.json'
$changed = Join-Path $work 'changed.json'
$reportPath = Join-Path $work 'report.json'
try {
    $first = Scan $ModDll @('--save-baseline',$baseline)
    if ($first.exitCode -eq 3 -or $first.ruleVersion -ne 2 -or $first.modSha256 -cne (Get-FileHash $ModDll).Hash.ToLowerInvariant()) { throw 'Save or hash failed' }
    "save=$($first.exitCode) counts=$($first.counts | ConvertTo-Json -Compress)"
    $same = Scan $ModDll @('--baseline',$baseline)
    if ($same.exitCode -ne 0 -or $same.diff.samples.Count) { throw 'Unexpected baseline delta' }
    foreach ($key in 'newFail','newError','newLead','newUnknown','regressedVerified','added','removed') {
        if ($same.diff.$key -ne 0) { throw "Nonzero delta: $key" }
    }
    "same=0 diff=$($same.diff | ConvertTo-Json -Compress)"
    $copy = Get-Content -LiteralPath $baseline -Raw | ConvertFrom-Json
    [array]::Reverse($copy.findings)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes('fixture|VERIFIED|Absent|not present')
        $id = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').Substring(0,16).ToLowerInvariant()
    } finally { $sha.Dispose() }
    $copy.findings += [pscustomobject]@{findingId=$id;rule='fixture';status='VERIFIED';method='Absent';offset=0;message='not present'}
    $copy.counts.VERIFIED++
    $copy | ConvertTo-Json -Depth 12 -Compress | Set-Content -LiteralPath $changed -Encoding utf8NoBOM
    $lost = Scan $ModDll @('--baseline',$changed)
    if ($lost.exitCode -ne 1 -or $lost.diff.regressedVerified -ne 1 -or $lost.diff.removed -ne 1 -or $lost.diff.added -ne 0) { throw 'Missing VERIFIED not detected' }
    'missingVerified=1 regressedVerified=1'
    $copy.findings[-1].findingId = $(if ($id[0] -eq '0') { '1' } else { '0' }) + $id.Substring(1)
    $copy | ConvertTo-Json -Depth 12 -Compress | Set-Content -LiteralPath $changed -Encoding utf8NoBOM
    $tampered = Scan $ModDll @('--baseline',$changed)
    if ($tampered.exitCode -ne 3 -or $tampered.counts.ERROR -ne 1) { throw 'Inconsistent findingId accepted' }
    'tamperedId=3 ERROR=1'
    $copy.findings[-1].findingId = $id
    $copy.exitCode = '0'
    $copy | ConvertTo-Json -Depth 12 -Compress | Set-Content -LiteralPath $changed -Encoding utf8NoBOM
    if ((Scan $ModDll @('--baseline',$changed)).exitCode -ne 3) { throw 'Non-integer exit code accepted' }
    $copy.exitCode = 0
    $copy.counts.ERROR = 1
    $copy | ConvertTo-Json -Depth 12 -Compress | Set-Content -LiteralPath $changed -Encoding utf8NoBOM
    if ((Scan $ModDll @('--baseline',$changed)).exitCode -ne 3) { throw 'ERROR count accepted' }
    'badExit=3 errorCount=3'
    $hash = (Get-FileHash -LiteralPath $baseline).Hash
    $conflict = Scan $ModDll @('--out',$reportPath,'--save-baseline',$baseline)
    $disk = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    if ($conflict.exitCode -ne 3 -or $disk.exitCode -ne 3 -or $disk.counts.ERROR -ne 1 -or
        (Get-FileHash -LiteralPath $baseline).Hash -ne $hash) { throw 'Save conflict corrupted report or baseline' }
    'saveConflict=3 report=3 baselineUnchanged=true'
    $missing = Scan (Join-Path $work 'absent.dll') @('--baseline',$baseline)
    if ($missing.exitCode -ne 3 -or $missing.counts.ERROR -ne 1 -or $missing.counts.UNKNOWN -ne 0) { throw 'Missing DLL not detected' }
    'missingDll=3 ERROR=1'
    '{"findings":[' | Set-Content -LiteralPath $changed -Encoding utf8NoBOM
    $bad = Scan $ModDll @('--baseline',$changed)
    if ($bad.exitCode -ne 3 -or $bad.counts.ERROR -ne 1) { throw 'Malformed baseline accepted' }
    'badJson=3 PASS'
} finally {
    $null = Checked $work
    foreach ($file in $baseline,$changed,$reportPath) {
        if (Test-Path -LiteralPath $file) { [IO.File]::Delete((Checked $file)) }
    }
    [IO.Directory]::Delete($work)
}
