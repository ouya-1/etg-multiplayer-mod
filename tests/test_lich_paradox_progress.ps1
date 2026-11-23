#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$HarmonyDirectory,
    [string]$Source = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$Out,
    [ValidateSet('none', 'omit-restart-marker')][string]$NegativeControl = 'none'
)

. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$Source = (Resolve-Path -LiteralPath $Source).Path
$testRoot = Join-Path (Split-Path -Parent $Source) 'tests'
$HarmonyDirectory = (Resolve-Path -LiteralPath $HarmonyDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
$selection = [ordered]@{
    EtgMultiplayerRestart = @('MsgRestartFoyer', 'enteringFoyerRestart', 'pendingFoyerRestart', 'foyerRestartSequence',
        'appliedFoyerRestartSequence', 'foyerRestartPacket', 'foyerRestartRemaining', 'foyerRestartRetryAt',
        'RestartToFoyer', 'HandleRestartFoyerPacket')
    EtgMultiplayerMod = @('PacketSize', 'BuildPacket', 'WritePacketHeader')
}
$members = foreach ($file in $selection.Keys) {
    $path = Join-Path $Source ($file + '.cs')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $owner = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($owner.Count -ne 1) { throw "EtgMultiplayerPlugin declaration missing or ambiguous: $path" }
    foreach ($name in $selection[$file]) {
        $member = @($owner[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { $_.Identifier.ValueText -ceq $name }
            elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $name -cin @($_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
            }
        })
        if ($member.Count -ne 1) { throw "Product member missing or ambiguous: $file.$name" }
        $text = $member[0].ToString()
        if ($NegativeControl -eq 'omit-restart-marker' -and $name -eq 'RestartToFoyer') {
            $marker = @($member[0].DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                $_.Condition.ToString() -ceq 'NormalLichParadoxReached' -and
                $_.Statement.ToString() -ceq 'Array.Copy(BitConverter.GetBytes(sessionEpoch), 0, packet, 8, 4);'
            })
            if ($marker.Count -ne 1) { throw 'Return marker mutation target missing or ambiguous.' }
            $text = $text.Remove(($marker[0].SpanStart - $member[0].SpanStart), $marker[0].Span.Length)
        }
        $text
    }
}
$run = New-OfflineFixture $Out 'etgm-1372-offline-'
try {
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $name) -Destination $run.Scratch
    }
    $restartMembers = Join-Path $run.Scratch 'LichParadoxRestartMembers.cs'
    [IO.File]::WriteAllText($restartMembers, @"
using System;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
$($members -join "`n")
} }
"@)
    $executable = Join-Path $run.Scratch 'LichParadoxProgressTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:LichParadoxProgressTests', "/out:$executable", "/reference:$(Join-Path $run.Scratch '0Harmony.dll')",
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        (Join-Path $Source 'EtgMultiplayerBossFlagProgress.cs'), (Join-Path $Source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'), (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $Source 'EtgMultiplayerProjectileWire.cs'), $restartMembers,
        (Join-Path $testRoot 'BossFlagProgressTests.cs'), (Join-Path $testRoot 'LichParadoxProgressTests.cs'))
    $compile = Invoke-OfflineFixtureProcess -Run $run -File $compiler -Arguments $arguments -Name 'compile'
    if ($compile.ExitCode -ne 0) { throw "Fixture compilation failed; see $($run.Output)\compile.log." }
    $test = Invoke-OfflineFixtureProcess -Run $run -File $executable -Arguments @() -Name 'test'
    Write-Output $test.Text
    if ($NegativeControl -eq 'omit-restart-marker') {
        $failedChecks = @([regex]::Matches($test.Text, '(?m)^FAIL ([^\r\n]+)') | ForEach-Object { $_.Groups[1].Value })
        $expected = @('lich-return-encodes-current-epoch', 'eligible-Dropped-return', 'eligible-ReturnFirst-return',
            'ineligible-ReturnFirst-late-e9-acks-without-recheck')
        if ($test.ExitCode -ne 1 -or -not $failedChecks -or (Compare-Object $expected $failedChecks)) {
            throw "Marker omission did not fail only the expected checks; see $($run.Output)\test.log."
        }
        Write-Output 'PASS_NEGATIVE_CONTROL: omit-restart-marker broke fallback with E9 absent or late.'
    } elseif ($test.ExitCode -ne 0) { throw "Fixture failed; see $($run.Output)\test.log." }
} finally {
    Remove-OfflineFixtureScratch $run
}
if ($NegativeControl -eq 'none') {
    Write-Output 'PASS_OFFLINE_NOT_NATIVE: real Harmony on a CLR iterator and source-extracted Return; no game assembly or older test entry point executed.'
}
