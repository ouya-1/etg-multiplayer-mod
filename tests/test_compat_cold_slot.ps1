#requires -Version 7.0
# Run in a fresh pwsh -NoProfile. All file/journal data and the compiled fixture stay in memory.
param([string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$file = 'src/EtgMultiplayerReconnect.cs'
if ($SourceRevision) {
    $lines = & git -C $project show "${SourceRevision}:$file"
    if ($LASTEXITCODE) { throw "Cannot read ${SourceRevision}:$file" }
    $source = $lines -join "`n"
} else { $source = [IO.File]::ReadAllText((Join-Path $project $file)) }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
$plugin = $tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
}
$methods = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$names = @('RecoverySlotPath', 'SetRecoveryError', 'RefreshRecoverySaveSlot')
if ('TryLoadBufferedClientJournal' -cin $methods.Identifier.ValueText) { $names += 'TryLoadBufferedClientJournal' }
$members = foreach ($name in $names) {
    $method = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($method.Count -ne 1) { throw "Expected a single product method: $name" }
    $method[0].ToFullString()
}
# Execute the actual menu tick through its runtime-disabled return. Nothing in the in-run restore pipeline is needed.
$tick = $methods | Where-Object { $_.Identifier.ValueText -ceq 'TickClientRecovery' }
$statements = @($tick.Body.Statements)
$stop = @($statements | Where-Object { $_.ToString() -ceq 'if (!recoveryRuntimeEnabled) return;' })
if ($stop.Count -ne 1) { throw 'Menu tick boundary not unique.' }
$members += 'private void TickClientRecovery(float dt) {' + (($statements | Where-Object {
    $_.SpanStart -le $stop[0].SpanStart
} | ForEach-Object { $_.ToFullString() }) -join "`n") + '}'
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompatColdSlotTests.cs'))
$product = "partial class CompatColdSlotTests {`n" + ($members -join "`n") + "`n}"
Add-Type -TypeDefinition ($fixture + "`n" + $product) -IgnoreWarnings -WarningAction SilentlyContinue
Write-Output "COLD_SLOT source=$SourceRevision native=false io=in-memory tick=menu-prefix"
$failures = [CompatColdSlotTests]::Run()
if ($failures) { exit 1 }
