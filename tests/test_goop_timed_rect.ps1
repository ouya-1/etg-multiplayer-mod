param([switch]$ExpectCurrentFailure, [string]$SourceDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('goop-timed-rect-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$goopSource = Join-Path $source 'EtgMultiplayerGoop.cs'
$wire = Join-Path $source 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopTimedRectTests.cs'
$members = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'GoopTimedRectTests.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "COMPILER_BINDING: not found: $csc" }

function Get-MemberText([string]$text, [string]$signature)
{
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "MEMBER_MISSING: $signature" }
    $open = $text.IndexOf('{', $start)
    if ($open -lt 0) { throw "MEMBER_BODY_MISSING: $signature" }
    $depth = 0
    for ($index = $open; $index -lt $text.Length; $index++)
    {
        if ($text[$index] -eq '{') { $depth++ }
        elseif ($text[$index] -eq '}')
        {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $index - $start + 1) }
        }
    }
    throw "MEMBER_BODY_UNCLOSED: $signature"
}

$text = [IO.File]::ReadAllText($goopSource)
$membersText = @(
    'private static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin)',
    'private static bool GoopCellCaptureGate(EtgMultiplayerPlugin plugin)',
    'public static void GoopPrimitivePrefix()',
    'public static void GoopPrimitiveExit()',
    'public static void GoopTimedRectIteratorPostfix(DeadlyDeadlyGoopManager __instance,',
    'public static void GoopAddPointsPrefix(DeadlyDeadlyGoopManager __instance)',
    'public static void GoopAddPointsPostfix()',
    'public static void GoopAddPositionPrefix()',
    'public static void GoopAddPositionPostfix(DeadlyDeadlyGoopManager __instance,'
) | ForEach-Object { Get-MemberText $text $_ }
$fieldStart = $text.IndexOf('private int goopPrimitiveDepth,', [StringComparison]::Ordinal)
$scopeStart = $text.IndexOf('private static DeadlyDeadlyGoopManager goopTimedRectScope;', [StringComparison]::Ordinal)
if ($fieldStart -lt 0 -or $scopeStart -lt $fieldStart) { throw 'MEMBER_MISSING: timed-rect scope fields' }
$fieldsText = ($text.Substring($fieldStart, $scopeStart - $fieldStart) -replace '//[^\r\n]*', '').Trim() +
    "`n" + 'private static DeadlyDeadlyGoopManager goopTimedRectScope;'
[IO.File]::WriteAllText($members,
    "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing UnityEngine;`n" +
    "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $fieldsText + "`n" + ($membersText -join "`n") + "`n} }`n",
    [Text.UTF8Encoding]::new($false))

$arguments = @(
    '/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe", "-r:$framework\System.dll", "-r:$framework\System.Core.dll",
    $wire, (Join-Path $source 'EtgMultiplayerScopedNativeIterator.cs'), $members, $fixture
)
if ($text.Contains('goopCellAddFrame')) {
    $arguments += Join-Path $PSScriptRoot 'fixtures/GoopLegacyCellCaptureFields.cs'
}
$compile = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output; throw "COMPILATION_FAILED: exit=$compileExit" }

$env:ETGM_GOOP_SOURCE = $goopSource
try {
    $lines = @(& $exe 2>&1)
    $runExit = $LASTEXITCODE
}
catch {
    $runExit = -1
    $lines = @($_.Exception.ToString())
}
$lines | ForEach-Object { [Console]::WriteLine($_) }
$lines | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$status = if (($runExit -eq 0) -ne [bool]$ExpectCurrentFailure) { 'PASS' } else { 'FAIL' }
[ordered]@{
    status = $status
    nativeUnityExecution = $false
    productMembersExtracted = $true
    extractor = 'test-local brace scan (no identity artifact)'
    expectCurrentFailure = [bool]$ExpectCurrentFailure
    compileExit = 0
    runExit = $runExit
    failures = @($lines | Where-Object { $_ -match '^FAIL ' }).Count
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_TIMED_RECT_RESULT $out status=$status exit=$runExit"
if ($status -ne 'PASS') { exit 1 }
exit 0
