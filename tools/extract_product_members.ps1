param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][hashtable]$Members,
    [string[]]$Usings = @()
)
$ErrorActionPreference = 'Stop'
$roslyn = Join-Path $PSScriptRoot 'sync_audit\bin\Debug\net8.0'
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $roslyn "$name.dll")
}
if (Test-Path -LiteralPath $Out) { throw "Extraction target exists: $Out" }
$declarations = [Collections.Generic.List[string]]::new()
$seenNodes = [Collections.Generic.HashSet[string]]::new()
$identity = @()
foreach ($file in ($Members.Keys | Sort-Object)) {
    $path = Join-Path $Source $file
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $root = $tree.GetRoot()
    foreach ($name in $Members[$file]) {
        $optional = $name.StartsWith('?')
        $name = $name.TrimStart('?')
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name)) -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($optional -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -eq 0) { throw "Expected one product member: $file $name; found 0" }
        foreach ($node in $nodes) {
        $nodeKey = "$($node.FullSpan.Start):$($node.FullSpan.Length)"
        if (-not $seenNodes.Add($nodeKey)) { continue }
        $declarations.Add($node.ToFullString())
        $identity += [ordered]@{
            source = $path; sha256 = (Get-FileHash -LiteralPath $path).Hash
            member = $name; start = $node.FullSpan.Start; length = $node.FullSpan.Length
            firstLine = $tree.GetLineSpan($node.Span).StartLinePosition.Line + 1
        }
        }
    }
}
foreach ($namespace in $Usings) {
    if ($namespace -notmatch '^[A-Za-z_][A-Za-z0-9_.]*$') { throw "Invalid namespace: $namespace" }
}
$imports = ($Usings | ForEach-Object { "using $_;`n" }) -join ''
$generated = $imports + "using System;`nusing System.Collections.Generic;`nusing System.Text;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($declarations -join "`n") + "`n} }`n"
[IO.File]::WriteAllText($Out, $generated, [Text.UTF8Encoding]::new($false))
[ordered]@{
    note = 'Unmodified Roslyn member spans from current product source; native object boundaries supplied by fixture.'
    members = $identity
    output = @{ path = $Out; sha256 = (Get-FileHash -LiteralPath $Out).Hash }
    extractor = @{ path = $PSCommandPath; sha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash }
    parser = @(Get-ChildItem -LiteralPath $roslyn -Filter 'Microsoft.CodeAnalysis*.dll' |
        ForEach-Object { @{ path = $_.FullName; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash } })
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$Out.identity.json" -Encoding utf8
