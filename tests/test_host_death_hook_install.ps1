#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$OutputDirectory,
    [string]$BaselineRevision = '62e325bf'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$repo = Split-Path -Parent $PSScriptRoot
$core = Join-Path $GameDirectory 'BepInEx/core'
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}
function Read-Plugin([string]$file, [string]$revision) {
    if ($revision) {
        $text = (& git -C $repo show "${revision}:src/$file") -join "`n"
        if ($LASTEXITCODE) { throw "Missing baseline source: $file" }
    } else { $text = [IO.File]::ReadAllText((Join-Path $repo "src/$file")) }
    $ns = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members[0]
    return $ns.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Get-MemberSource($plugin, [string]$name) {
    $member = @($plugin.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($member.Count -ne 1) { throw "Missing or ambiguous product member: $name" }
    return $member[0]
}
# Project only the installation and session-activation statements in their original order.
# Omit unrelated Awake setup and persistence; BeginHostContinuation models an admitted checkpoint.
function Get-EntryProjection($plugin, [string]$name) {
    $method = Get-MemberSource $plugin $name
    $lines = foreach ($stmt in $method.Body.Statements) {
        $statements = if ($stmt -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] -and
            (($name -eq 'Awake' -and $stmt.Block.ToString().Contains('new Harmony(PluginGuid)')) -or
             ($name -eq 'BeginHostContinuation' -and $stmt.Block.ToString().Contains('ValidateHostCheckpointAssets(')))) {
            $stmt.Block.Statements
        } else { $stmt }
        foreach ($statement in $statements) {
            if ($statement.ToString() -match 'new Harmony\(PluginGuid\)|\b(InstallEnemySpawnPositionHooks|InstallDemonWallDeathCapture|EnsureHostDeathHooks)\(|\bsessionStarted\s*=\s*true\s*;') {
                $statement.ToString()
            }
        }
    }
    return "private void $name() {`n" + ($lines -join "`n") + "`n}"
}
$run = New-OfflineFixture $OutputDirectory 'etgm-host-death-hooks-'
try {
    foreach ($dll in '0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll') {
        Copy-Item -LiteralPath (Join-Path $core $dll) -Destination $run.Scratch
    }
    foreach ($variant in 'baseline','candidate') {
        $revision = if ($variant -eq 'baseline') { $BaselineRevision } else { '' }
        $mod = Read-Plugin 'EtgMultiplayerMod.cs' $revision
        $restore = Read-Plugin 'EtgMultiplayerHostContinuation.cs' $revision
        $body = @(
            'using System; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
            (Get-MemberSource $mod 'PluginGuid').ToString()
            (Get-EntryProjection $mod 'Awake')
            (Get-EntryProjection $mod 'StartSession')
            (Get-EntryProjection $restore 'BeginHostContinuation')
            if ($variant -eq 'candidate') {
                (Get-MemberSource $mod 'hostDeathHooksAttempted').ToString()
                (Get-MemberSource $mod 'EnsureHostDeathHooks').ToString()
            }
            (Get-MemberSource (Read-Plugin 'EtgMultiplayerEnemySpawnPosition.cs' $revision) 'InstallEnemySpawnPositionHooks').ToString()
            (Get-MemberSource (Read-Plugin 'EtgMultiplayerDemonWallDeathCapture.cs' $revision) 'InstallDemonWallDeathCapture').ToString()
            '} }'
        ) -join "`n"
        $source = Join-Path $run.Scratch "$variant.cs"
        [IO.File]::WriteAllText($source, $body)
        $exe = Join-Path $run.Scratch "$variant.exe"
        $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $compile = Invoke-OfflineFixtureProcess $run $csc @('-nologo','-noconfig','-langversion:5',
            "-out:$exe", "-r:$core/0Harmony.dll", '-r:System.Core.dll', $source,
            (Join-Path $PSScriptRoot 'HostDeathHookInstallTests.cs')) "$variant-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $cold = if ($variant -eq 'baseline') { '1' } else { '0' }
        foreach ($first in 'start','restore') {
            $test = Invoke-OfflineFixtureProcess $run $exe @($cold, $first) "$variant-$first"
            $test.Text
            if ($test.ExitCode) { throw "Host death hook installation failed: $variant $first" }
        }
    }
} finally { Remove-OfflineFixtureScratch $run }
