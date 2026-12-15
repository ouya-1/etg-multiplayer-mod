#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Cecil,
    [Parameter(Mandatory)][string]$FrameworkRefs,
    [Parameter(Mandatory)][string]$Mod,
    [Parameter(Mandatory)][string]$Native,
    [string]$Rules = 'all',
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
function Checked([string]$Path, [string]$Root) {
    $item = Get-Item -LiteralPath $Path -Force
    for ($cursor = $item; $null -ne $cursor;) {
        if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $Path" }
        if ($cursor.FullName -ieq $Root) { return $item.FullName }
        if (!$cursor.FullName.StartsWith($Root + '\', [StringComparison]::OrdinalIgnoreCase)) { break }
        $cursor = if ($cursor.PSIsContainer) { $cursor.Parent } else { $cursor.Directory }
    }
    throw "Outside approved scope: $Path"
}
$Compiler = Checked $Compiler $repo
$Cecil = Checked $Cecil $repo
$Mod = Checked $Mod $repo
$Native = Checked $Native $repo
$null = Checked (Join-Path $Native 'Assembly-CSharp.dll') $repo
$source = @(Checked (Join-Path $PSScriptRoot 'Program.cs') $repo; Checked (Join-Path $PSScriptRoot 'HarmonyIndex.cs') $repo)
foreach ($name in 'AuditModels','QuarantineEntryRule','NonIdempotentApiRule','LoopAudioPairRule','AnimatorHealthRule','HotPathBoxingRule') {
    $source += Checked (Join-Path $PSScriptRoot "Rules/$name.cs") $repo
}
$refs = foreach ($name in 'mscorlib.dll','System.dll','System.Core.dll') {
    '/r:' + (Checked (Join-Path $FrameworkRefs $name) $repo)
}
$argv = @('scan','--mod',$Mod,'--native',$Native,'--rules',$Rules)
if ($Out) {
    $parent = Checked (Split-Path -Parent ([IO.Path]::GetFullPath($Out))) $PSScriptRoot
    $target = Join-Path $parent (Split-Path -Leaf $Out)
    if (Test-Path -LiteralPath $target) { throw 'Audit output already exists' }
    $argv += @('--out',$target)
}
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
}
