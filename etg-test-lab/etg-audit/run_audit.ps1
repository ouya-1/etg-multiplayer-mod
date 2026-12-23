#requires -Version 7.0
param(
    [string]$ModDll = '',
    [string]$NativeDir = '',
    [string]$Rules = 'all',
    [string]$OutJson = '',
    [string]$Baseline = '',
    [string]$SaveBaseline = ''
)
$ErrorActionPreference = 'Stop'
$auditDir = $PSScriptRoot
$labRoot  = Split-Path -Parent $auditDir
$modRoot  = Split-Path -Parent $labRoot
$gameRoot = Split-Path -Parent $modRoot
$csc      = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not $ModDll)    { $ModDll    = Join-Path $modRoot  'build\EtgMultiplayerMod.dll' }
if (-not $NativeDir) { $NativeDir = Join-Path $gameRoot 'EtG_Data\Managed' }
$cecilSrc = Join-Path $gameRoot 'BepInEx\core\Mono.Cecil.dll'
$binDir   = Join-Path $auditDir 'bin'
$defaultOutput = !$OutJson
if ($defaultOutput) { $OutJson = Join-Path $binDir 'audit.json' }
$sources = @(
    'Program.cs','HarmonyIndex.cs',
    'Rules\AuditModels.cs','Rules\QuarantineEntryRule.cs','Rules\NonIdempotentApiRule.cs',
    'Rules\LoopAudioPairRule.cs','Rules\AnimatorHealthRule.cs','Rules\HotPathBoxingRule.cs'
) | ForEach-Object { Join-Path $auditDir $_ }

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
# Resolve relative arguments at the caller's PowerShell location, not the process CWD.
function AuditFile([string]$Path, [string]$Root) {
    $provider = $drive = $null
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path,[ref]$provider,[ref]$drive)
    if ($provider.Name -ne 'FileSystem') { throw 'Expected a filesystem path' }
    $full = [IO.Path]::GetFullPath($full)
    $prefix = $Root + '\'
    if (!$full.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) { throw "Outside approved scope: $Path" }
    $parts = $full.Substring($prefix.Length).Split('\')
    $current = $Root
    for ($i = 0; $i -lt $parts.Length; $i++) {
        $part = $parts[$i]
        if (!$part -or $part -match '[:*?"<>|\x00-\x1f]|[ .]$|^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)') {
            throw 'Invalid audit path component'
        }
        $current = [IO.Path]::Combine($current,$part)
        $leaf = $i -eq $parts.Length - 1
        try { $flags = [IO.File]::GetAttributes($current) }
        catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] {
            if ($leaf -or $current -ieq $binDir) { continue }
            throw
        }
        if ($flags -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $current" }
        if ($leaf -eq [bool]($flags -band [IO.FileAttributes]::Directory)) { throw "Invalid audit path: $current" }
    }
    return $current
}
try {
    $null = Checked $auditDir $modRoot
    if ($Baseline) { $Baseline = AuditFile $Baseline $modRoot }
    if ($SaveBaseline) { $SaveBaseline = AuditFile $SaveBaseline $auditDir }
    $OutJson = AuditFile $OutJson $auditDir
    if ($defaultOutput -and (Test-Path -LiteralPath $OutJson)) {
        $OutJson = AuditFile (Join-Path $binDir ('audit-' + [guid]::NewGuid().ToString('N') + '.json')) $auditDir
    }
    if ((Split-Path -Parent $OutJson) -ieq $binDir -or
        ($SaveBaseline -and (Split-Path -Parent $SaveBaseline) -ieq $binDir)) {
        if (!(Test-Path -LiteralPath $binDir)) { $null = New-Item -ItemType Directory -Path $binDir }
        $null = Checked $binDir $auditDir
    }
    Write-Verbose "Audit output: $OutJson"
} catch {
    Write-Error -ErrorAction Continue -Message $_.Exception.Message
    exit 3
}
$argv = @('scan','--mod',$ModDll,'--native',$NativeDir,'--rules',$Rules,'--out',$OutJson)
if ($Baseline) { $argv += @('--baseline',$Baseline) }
if ($SaveBaseline) { $argv += @('--save-baseline',$SaveBaseline) }
$scratch = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('.run-' + [guid]::NewGuid().ToString('N')))).FullName
$oldTmp = $env:TMP; $oldTemp = $env:TEMP
try {
    $env:TMP = $env:TEMP = $scratch
    $exePath = Join-Path $scratch 'EtgAudit.exe'
    $cecilDst = Join-Path $scratch 'Mono.Cecil.dll'
    [IO.File]::Copy($cecilSrc,$cecilDst)
    & $csc /nologo /utf8output /langversion:5 /target:exe "/out:$exePath" "/r:$cecilDst" @sources
    if ($LASTEXITCODE -ne 0) { throw "etg-audit compile failed: $LASTEXITCODE" }
    & $exePath @argv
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
