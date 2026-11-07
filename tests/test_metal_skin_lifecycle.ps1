#requires -Version 7.0
# #646：编译真实身体呈现/清理方法与窄桩；不启动游戏，不做 shader 像素验收。
param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project 'build/metal-skin-lifecycle' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Force -Path $OutputDirectory
$presentation = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPlayerPresentation.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
$session = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerSession.cs'))
function Product-Method([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw ('Missing product method: ' + $Signature) }
    $open = $Text.IndexOf('{', $start)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        elseif ($Text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) }
        }
    }
    throw ('Unclosed product method: ' + $Signature)
}
$shaderConstant = [regex]::Match($mod, 'private const string MetalSkinShaderName = "[^"]+";')
if (-not $shaderConstant.Success) { throw 'Missing product shader constant' }
$members = @($shaderConstant.Value)
foreach ($name in @('metalSkinOriginalShader', 'metalSkinLast')) {
    $field = [regex]::Match($presentation, '(?m)^\s*private readonly Dictionary<[^\r\n]+> ' + $name + ' = [^\r\n]+;')
    if (-not $field.Success) { throw ('Missing product cache field: ' + $name) }
    $members += $field.Value.Trim()
}
$members += @(
    Product-Method $presentation 'private void ApplyPresentation('
    Product-Method $presentation 'private void ApplyRemoteMetalSkin('
    Product-Method $presentation 'private void ReleasePresentation('
    Product-Method $mod 'private void ClearGhosts('
    Product-Method $mod 'private int PeerSlotForKey('
    Product-Method $session 'private void RemoveRemotePlayer('
)
$generated = Join-Path $OutputDirectory 'MetalSkinLifecycleProduct.cs'
[IO.File]::WriteAllText($generated,
    "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($members -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $OutputDirectory 'MetalSkinLifecycleTests.exe'
$arguments = @('-nologo', '-noconfig', '-langversion:5', '-utf8output', '-codepage:65001',
    '-r:System.dll', '-r:System.Core.dll', "-out:$exe", $generated,
    (Join-Path $PSScriptRoot 'MetalSkinLifecycleTests.cs'))
$compile = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $OutputDirectory 'compile.log') -Encoding utf8
$testExit = $null
$run = @()
if ($compileExit -eq 0) {
    $run = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $run | Set-Content -LiteralPath (Join-Path $OutputDirectory 'run.log') -Encoding utf8
} else { $compile | Write-Output }
[ordered]@{
    source = $SourceDirectory
    compileCommand = @($csc) + $arguments
    compileExit = $compileExit
    testExit = $testExit
    failures = @($run | Where-Object { $_ -match '^FAIL ' })
    nativeUnityExecution = $false
    scope = 'real presentation and lifecycle methods with explicit Unity/other-channel stubs; no pixel validation'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
$run | Write-Output
if ($compileExit -ne 0) { throw 'METAL-SKIN-LIFECYCLE COMPILE FAILED' }
if ($testExit -ne 0) { throw ('METAL-SKIN-LIFECYCLE MODEL FAILED: ' + $OutputDirectory) }
Write-Output ('METAL-SKIN-LIFECYCLE PASS output=' + $OutputDirectory)
