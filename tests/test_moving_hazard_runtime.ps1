#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMovingHazards.cs'))
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$members = foreach ($name in @('MovingHazardId', 'EnsureMovingHazardCache', 'MovingPathHazardEntry', 'MovingSpinHazardEntry')) {
    $matches = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($matches.Count -ne 1) { throw "Expected one member: $name" }
    $matches[0].ToFullString()
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MovingHazardRuntimeTests.cs'))
Add-Type -TypeDefinition $fixture.Replace('// PRODUCT_MEMBERS', ($members -join "`n")) -CompilerOptions @('/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
