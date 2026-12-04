#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$run = New-OfflineFixture $OutputDirectory 'etgm-ox-pending-timeout-'
try {
    $path = Join-Path $PSScriptRoot '../src/EtgMultiplayerNpcOxSources.cs'
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Parse error in ${path}: $($errors[0])" }
    $members = foreach ($name in 'NpcOxPendingDropTimeoutSeconds', 'PendingNpcOxDrop', 'NpcOxOwner',
        'NpcOxDeathPostfix', 'ResolvePendingNpcOxDrops', 'AcceptNpcOxReport', 'NpcOxTileset') {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Expected one product member: $name; found $($nodes.Count)." }
        $nodes[0].ToFullString()
    }
    $product = "using System; using System.Collections.Generic; using Dungeonator; using UnityEngine;`n" +
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }"
    $mutations = @(
        foreach ($part in 'Arm', 'Balloon') {
            @{
                Name = "No${part}Timeout"
                Before = "Time.unscaledTime >= owner.Pending${part}Drop.ExpiresAt"
                After = 'false'
                Expected = "FAIL $part room-null drop retires at timeout"
            }
        }
        @{
            Name = 'ImmediateExpiry'
            Before = 'ExpiresAt = Time.unscaledTime + NpcOxPendingDropTimeoutSeconds'
            After = 'ExpiresAt = Time.unscaledTime'
            Expected = 'FAIL death sets both deadlines from the current unscaled time'
        }
        @{
            Name = 'NoTerminalState'
            Before = '.State = NpcOxSourceWire.SourceGone;'
            After = '.State = 1;'
            Expected = 'FAIL expired drops reach the SourceGone terminal state'
        }
        @{
            Name = 'NoAbandonWarning'
            Before = 'Instance.LogBoth("NPC-OX-DROP-ABANDONED:'
            After = 'IgnoreWarning("NPC-OX-DROP-ABANDONED:'
            Expected = 'FAIL each abandoned drop logs its warning'
        }
        @{
            Name = 'DiscardValidRoom'
            Before = '.Room == null && Time.unscaledTime'
            After = '.Pending && Time.unscaledTime'
            Expected = 'FAIL valid-room pending drops survive room-null deadline'
        }
    )
    $source = Join-Path $run.Scratch 'NpcOxPendingMembers.cs'
    $exe = Join-Path $run.Scratch 'NpcOxPendingTimeout.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($control in @(@{ Name = 'None' }) + $mutations) {
        $variant = $product
        if ($control.Name -ne 'None') {
            if (-not $variant.Contains($control.Before)) { throw "Mutation target missing: $($control.Name)" }
            $variant = $variant.Replace($control.Before, $control.After)
        }
        [IO.File]::WriteAllText($source, $variant)
        $compile = Invoke-OfflineFixtureProcess $run $compiler @(
            '/nologo', '/langversion:5', '/nowarn:0169,0414,0649', "/out:$exe", $source,
            (Join-Path $PSScriptRoot 'NpcOxPendingTimeoutTests.cs'),
            (Join-Path $PSScriptRoot '../src/EtgMultiplayerGroundDropPosition.cs'),
            (Join-Path $PSScriptRoot '../src/EtgMultiplayerNpcOxSourceWire.cs')
        ) ('compile_' + $control.Name)
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @() ('test_' + $control.Name)
        if ($control.Name -eq 'None') {
            if ($test.ExitCode -ne 0) { throw "Positive control failed:`n$($test.Text)" }
            $test.Text
        } else {
            if ($test.ExitCode -ne 1 -or -not $test.Text.Contains($control.Expected)) {
                throw "Mutation control was not rejected ($($control.Name)):`n$($test.Text)"
            }
            Write-Output "PASS rejected $($control.Name)"
        }
    }
} finally { Remove-OfflineFixtureScratch $run }
