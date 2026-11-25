#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$BaselineCommit = 'ae57c42d',
    [string]$ParserDirectory = $PSHOME
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output ancestor is a reparse point.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$createdOwner = (Get-Acl -LiteralPath $Out).Owner
$generated = [Collections.Generic.List[string]]::new()
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $relative = 'src/EtgMultiplayerWeapons.cs'
    $candidate = [IO.File]::ReadAllText((Join-Path $project $relative))
    $baselineLines = & git -C $project show "${BaselineCommit}:$relative" 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Baseline source unavailable.' }
    $sources = @{ candidate = $candidate; baseline = ($baselineLines -join "`n") }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $fixture = Join-Path $PSScriptRoot 'ReloadCasingClockTests.cs'
    foreach ($mode in @('candidate', 'baseline')) {
        $text = $sources[$mode]
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $pieces = [Collections.Generic.List[string]]::new()
        $pieces.Add('using System; using System.Collections; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
        foreach ($name in @('RemoteReloadRoutineCurrent', 'StartRemoteReloadCasings', 'RemoteReloadCasingRoutine')) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one product method: $name" }
            $pieces.Add($text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        $pieces.Add('} }')
        $productPath = Join-Path $Out "$mode-product.cs"
        $executable = Join-Path $Out "$mode.exe"
        $generated.Add($productPath)
        $generated.Add($executable)
        [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
        $compileOutput = & $compiler /nologo /noconfig /utf8output /codepage:65001 /langversion:5 `
            /main:ReloadCasingClockEntry "/out:$executable" `
            "/reference:$(Join-Path $framework 'System.dll')" `
            "/reference:$(Join-Path $framework 'System.Core.dll')" $productPath $fixture 2>&1
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $Out "$mode-compile.log"), [string[]]$compileOutput)
        if ($compileExit -ne 0) { throw "$mode compilation failed; see compile log." }
        $runOutput = & $executable 2>&1
        $runExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $Out "$mode-run.log"), [string[]]$runOutput)
        $runOutput | Write-Output
        if ($mode -eq 'candidate') {
            if ($runExit -ne 0) { throw 'Candidate regression failed.' }
        } else {
            $runText = $runOutput -join "`n"
            if ($runExit -ne 1 -or
                $runText -notmatch '(?m)^FAIL hitch-does-not-cross-game-delay-primary\r?$' -or
                $runText -notmatch '(?m)^FAIL hitch-does-not-cross-game-delay-secondary\r?$') {
                throw 'Baseline did not fail both named hitch controls.'
            }
        }
    }
    Write-Output 'PASS candidate and baseline controls. Unity clock, prefab FPS, mounts and spawning are stand-ins; no native execution.'
} finally {
    $current = Get-Item -LiteralPath $Out
    if ($current.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output became a reparse point; retained.' }
    if ((Get-Acl -LiteralPath $Out).Owner -cne $createdOwner) { throw 'Output owner changed; retained.' }
    foreach ($path in $generated) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Generated path escaped output.' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
}
