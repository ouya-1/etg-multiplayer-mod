#requires -Version 7.0
$ErrorActionPreference = 'Stop'

$project = Split-Path -Parent $PSScriptRoot
$sourcePath = Join-Path $project 'src/EtgMultiplayerGunChildPresentation.cs'
$fixturePath = Join-Path $PSScriptRoot 'GunChildNegativeCacheTests.cs'

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$source = [IO.File]::ReadAllText($sourcePath)
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$methodNames = @('TickRemoteGunChildPresentation', 'RemoteGunChildKindFor',
    'RetireRemoteGunChildPresentation', 'RetireRemoteGunChildRecord')
$methods = [Collections.Generic.List[string]]::new()
foreach ($methodName in $methodNames) {
    $matches = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $methodName -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($matches.Count -ne 1) { throw "Expected one product method: $methodName" }
    $methods.Add($matches[0].ToFullString())
}

$fixture = [IO.File]::ReadAllText($fixturePath)
$marker = '// PRODUCT_METHODS'
if (-not $fixture.Contains($marker)) { throw 'Product-method marker is missing.' }
$typeDefinition = $fixture.Replace($marker, $methods -join "`n")
Add-Type -TypeDefinition $typeDefinition -Language CSharp -CompilerOptions @('/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
