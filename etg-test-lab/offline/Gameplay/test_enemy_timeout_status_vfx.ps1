#requires -Version 7.0
# Enemy timeout retirement must use the same status-VFX cleanup as an explicit remove.
$ErrorActionPreference = 'Stop'

foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

$sourcePath = Join-Path $PSScriptRoot '../../../src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$source = Get-Content -LiteralPath $sourcePath -Raw
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw "lifecycle syntax: $($errors -join [Environment]::NewLine)" }

$methods = @($tree.GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$ghost = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'TickEnemyGhosts' })
$remove = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'HandleEnemyRemove' })
if ($ghost.Count -ne 1 -or $remove.Count -ne 1) { throw 'enemy lifecycle methods are missing or duplicated' }

$cleanup = @($ghost[0].Body.DescendantNodes() |
    Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
        $_.ToString() -match 'gone\.Count'
    })
if ($cleanup.Count -ne 1) { throw "expected one stale-enemy cleanup loop, found $($cleanup.Count)" }

$cleanupText = $cleanup[0].ToFullString()
$statusCleanup = 'DropEnemyStatusVfx(gone[i]);'
$stateRemoval = 'RemoveEnemyState(gone[i]);'
$statusIndex = $cleanupText.IndexOf($statusCleanup, [StringComparison]::Ordinal)
$stateIndex = $cleanupText.IndexOf($stateRemoval, [StringComparison]::Ordinal)
if ($statusIndex -lt 0) {
    throw 'RED: stale enemy timeout cleanup does not remove enemy status VFX'
}
if ($stateIndex -lt 0 -or $statusIndex -gt $stateIndex) {
    throw 'status VFX cleanup must run before stale enemy state removal'
}

$explicitRemove = $remove[0].Body.ToFullString()
if (!$explicitRemove.Contains('DropEnemyStatusVfx(id);')) {
    throw 'explicit enemy removal no longer uses status VFX cleanup'
}

'ENEMY-TIMEOUT-STATUS-VFX PASS: timeout retirement clears status VFX before state removal; explicit removal remains covered'
