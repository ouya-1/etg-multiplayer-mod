#requires -Version 7.0
[CmdletBinding()]
param([string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$members = [Collections.Generic.List[string]]::new()
$selections = [ordered]@{
    'EtgMultiplayerPlayerChainLightningDamage.cs' = @('ApplyPlayerChainLightningDamage')
    'EtgMultiplayerPlayerInstantEffectDamage.cs' = @('ApplyPlayerInstantEffectDamage')
    'EtgMultiplayerCombat.cs' = @('BeforeEnemyDamage', 'DamageObservation')
}
foreach ($sourceName in $selections.Keys) {
    if ($SourceRevision) {
        $sourceLines = & git -C $project show "${SourceRevision}:src/$sourceName"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read revision source: $sourceName" }
        $source = $sourceLines -join "`n"
    }
    else { $source = [IO.File]::ReadAllText((Join-Path $project "src/$sourceName")) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {
        throw "Source syntax errors: $sourceName"
    }
    $root = $tree.GetRoot()
    foreach ($memberName in $selections[$sourceName]) {
        $matches = @($root.DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
            $_.Identifier.ValueText -ceq $memberName -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($matches.Count -ne 1) { throw "Expected one product member: $memberName" }
        $members.Add($matches[0].ToFullString())
    }
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Review6PlayerEffectAttributionTests.cs'))
$definition = $fixture.Replace('__PRODUCT_MEMBERS__', $members -join "`n")
Add-Type -TypeDefinition $definition -Language CSharp -CompilerOptions @('/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
