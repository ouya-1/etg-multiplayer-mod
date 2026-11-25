param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-network-text-'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    baselineRevision = '594ff144'
    nativeUnityExecution = $false; windowUsed = $false
    boundary = 'Actual NetworkAddressTextbox, AddressClipboardShortcut and ClipboardText.Clean. dfTextbox text/selection/word/cursor behavior, input, clipboard, font and GUI are endpoint models checked against decompiled APIs. Shift+Insert is a synthetic OnKeyDown case, not evidence of a reachable physical shortcut. No Unity keyboard, clipboard OS access, glyph, Steam, or grapheme-cluster acceptance.'
}
$failure = $null
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $source = if ($SourceRevision) {
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/EtgMultiplayerMenu.cs")
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read product revision.' }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerMenu.cs')) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' }).Count) {
        throw 'Product source syntax error.'
    }
    $nodes = @($tree.GetRoot().DescendantNodes())
    $textbox = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'NetworkAddressTextbox'
    })
    $clipboard = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'AddressClipboardShortcut'
    })
    $fields = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -in @('addressClipboardFrame', 'addressClipboardKind') }).Count
    })
    if ($textbox.Count -ne 1 -or $clipboard.Count -ne 1 -or $fields.Count -ne 2) {
        throw 'Textbox or clipboard members not unique.'
    }
    $product = 'using System; using UnityEngine; namespace EtgMultiplayer {' + $textbox[0].ToFullString() +
        ' public partial class EtgMultiplayerPlugin {' + (($fields | ForEach-Object ToFullString) -join "`n") +
        $clipboard[0].ToFullString() + '} }'
    $baselineLines = @(& git -C (Split-Path -Parent $sourceRoot) show '594ff144:src/EtgMultiplayerMenu.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read fixed baseline.' }
    $baselineTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($baselineLines -join "`n"))
    $baselineNodes = @($baselineTree.GetRoot().DescendantNodes())
    $baselineMethod = @($baselineNodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyEditKey'
    })
    $baselineFields = @($baselineNodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -in @('editFrame', 'editKey') }).Count
    })
    if ($baselineMethod.Count -ne 1 -or $baselineFields.Count -ne 2) { throw 'Baseline editing members not unique.' }
    $product += ' namespace EtgMultiplayer { public class BaselineNetworkTextEditing : dfTextbox {' +
        (($baselineFields | ForEach-Object ToFullString) -join "`n") + $baselineMethod[0].ToFullString() + '} }'
    $lobbySource = if ($SourceRevision) {
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/EtgMultiplayerSteamLobby.cs")
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read clipboard cleaner revision.' }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerSteamLobby.cs')) }
    $lobbyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($lobbySource)
    $cleaner = @($lobbyTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ClipboardText'
    })
    if ($cleaner.Count -ne 1) { throw 'Clipboard cleaner not unique.' }
    $product += ' namespace EtgMultiplayer {' + $cleaner[0].ToFullString() + '} '
    $slice = Join-Path $run.Scratch 'NetworkTextEditingProduct.cs'
    [IO.File]::WriteAllText($slice, $product)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'NetworkTextEditingTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-utf8output', '-codepage:65001',
        '-langversion:5', '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice,
        (Join-Path $PSScriptRoot 'NetworkTextEditingStubs.cs'), (Join-Path $PSScriptRoot 'NetworkTextEditingTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Network text regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.Text -match 'NETWORK_TEXT_EDITING checks=(\d+) failures=(\d+)') {
        $result.checks = [int]$Matches[1]
        $result.failures = [int]$Matches[2]
    }
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'NETWORK_TEXT_EDITING checks=\d+ failures=0') {
        throw 'Network text regression failed.'
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
