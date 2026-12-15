#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Cecil,
    [Parameter(Mandatory)][string]$FrameworkRefs,
    [Parameter(Mandatory)][string]$Mod,
    [Parameter(Mandatory)][string]$Native,
    [string]$Rules = 'all',
    [string]$Out = '',
    [string]$Baseline = '',
    [string]$SaveBaseline = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
function Checked([string]$Path, [string]$Root) {
    $item = Get-Item -LiteralPath $Path -Force
    for ($cursor = $item; $null -ne $cursor;) {
        if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $Path" }
        if ($cursor.FullName -ieq $Root) { return $item.FullName }
        if (!$cursor.FullName.StartsWith($Root + '\', [StringComparison]::OrdinalIgnoreCase)) { break }
        $cursor = if ($cursor -is [IO.DirectoryInfo]) { $cursor.Parent } else { $cursor.Directory }
    }
    throw "Outside approved scope: $Path"
}
function Leaf([string]$Path, [string]$Root) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    $parent = Checked (Split-Path -Parent $full) $Root
    $name = Split-Path -Leaf $full
    if ($name.Contains(':')) { throw 'Alternate streams not allowed' }
    if (Test-Path -LiteralPath $full) { return Checked $full $Root }
    return Join-Path $parent $name
}
$Compiler = Checked $Compiler $repo
$Cecil = Checked $Cecil $repo
$Mod = Leaf $Mod $repo
$Native = Checked $Native $repo
$null = Leaf (Join-Path $Native 'Assembly-CSharp.dll') $repo
$source = @(Checked (Join-Path $PSScriptRoot 'Program.cs') $repo; Checked (Join-Path $PSScriptRoot 'HarmonyIndex.cs') $repo)
foreach ($name in 'AuditModels','QuarantineEntryRule','NonIdempotentApiRule','LoopAudioPairRule','AnimatorHealthRule','HotPathBoxingRule') {
    $source += Checked (Join-Path $PSScriptRoot "Rules/$name.cs") $repo
}
$refs = foreach ($name in 'mscorlib.dll','System.dll','System.Core.dll') {
    '/r:' + (Checked (Join-Path $FrameworkRefs $name) $repo)
}
$argv = @('scan','--mod',$Mod,'--native',$Native,'--rules',$Rules)
if ($Out) { $argv += @('--out',(Leaf $Out $PSScriptRoot)) }
if ($Baseline) { $argv += @('--baseline',(Leaf $Baseline $repo)) }
if ($SaveBaseline) { $argv += @('--save-baseline',(Leaf $SaveBaseline $PSScriptRoot)) }
$scratch = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('.run-' + [guid]::NewGuid().ToString('N')))).FullName
$oldTmp = $env:TMP; $oldTemp = $env:TEMP
try {
    $env:TMP = $env:TEMP = $scratch
    $exe = Join-Path $scratch 'EtgAudit.exe'
    [IO.File]::Copy($Cecil,(Join-Path $scratch 'Mono.Cecil.dll'))
    & $Compiler /nologo /noconfig /nostdlib+ /optimize+ /langversion:5 /target:exe "/out:$exe" "/r:$Cecil" @refs @source
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compile failed ($LASTEXITCODE)" }
    & $exe @argv
    exit $LASTEXITCODE
} finally {
    $env:TMP = $oldTmp; $env:TEMP = $oldTemp
    $null = Checked $scratch $PSScriptRoot
    foreach ($name in 'EtgAudit.exe','Mono.Cecil.dll') {
        $file = Join-Path $scratch $name
        if (Test-Path -LiteralPath $file) { [IO.File]::Delete((Checked $file $scratch)) }
    }
    [IO.Directory]::Delete($scratch)
}
