#requires -Version 7.0
# Shared input selectors for the session, loot and world fixtures. Only the caller's
# source tree participates; a historical git key is never an input to this index.
param([string]$T3SourceRoot)
. (Join-Path $PSScriptRoot '../../../../tools/test_input_index.ps1')
$t3Extractor = Join-Path $PSScriptRoot '../../../../tools/extract_product_members.ps1'
$t3Leaves = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in Get-EtgmSourceFile $T3SourceRoot) { $t3Leaves.Add($file.Name, $file.FullName) }
function Source-File([string]$Name) {
    if (!$t3Leaves.ContainsKey($Name)) { throw "Missing source: $Name" }
    (Get-TestInputPlainItem $t3Leaves[$Name]).FullName
}
function Get-T3Path([string]$Unit) {
    if ($Unit -eq 'PoseBufferSlot') { return Source-File 'PoseBufferSlot.cs' }
    Source-File "EtgMultiplayer$Unit.cs"
}

$t3Options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$t3Trees = @{}
function Source([string]$Unit) {
    if ($Unit -in 'ActiveEffects','Environment','Goop') {
        return & $t3Extractor -Source $T3SourceRoot -Domain $Unit
    }
    [IO.File]::ReadAllText((Get-T3Path $Unit))
}

# An empty owner selects namespace-level declarations. Mod has more than one
# plugin partial in the same file, so resolve across their direct members.
function Get-T3Owner([string]$Unit, [string]$Owner) {
    if (!$t3Trees.ContainsKey($Unit)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $Unit), $t3Options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$Unit $d" } }
        $t3Trees[$Unit] = $tree.GetRoot()
    }
    $spaces = $t3Trees[$Unit].Members
    if (!$Owner) { return $spaces }
    $spaces.Members | Where-Object { $_.Identifier.ValueText -ceq $Owner }
}

# Select complete syntax nodes, including attributes and grouped fields. An
# optional /arity distinguishes overloads (e.g. SubmitActiveProfile/7).
function Get-T3Node($Owners, [string]$Id) {
    $name, $arity = $Id.Split('/')
    $nodes = @(foreach ($type in $Owners) {
        foreach ($member in $type.Members) {
            if ($member.Identifier.ValueText -cne $name -and
                $member.Declaration.Variables.Identifier.ValueText -cnotcontains $name) { continue }
            if (!$arity -or $member.ParameterList.Parameters.Count -eq [int]$arity) { $member }
        }
    })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous $($Owners.Identifier.ValueText).$Id (matches=$($nodes.Count))" }
    $nodes[0]
}
function Get-T3Member([string]$Unit, [string]$Id, [string]$Owner='EtgMultiplayerPlugin') {
    Get-T3Node (Get-T3Owner $Unit $Owner) $Id
}
function Get-T3Members([string]$Unit, [string]$Ids, [string]$Owner='EtgMultiplayerPlugin') {
    $types = Get-T3Owner $Unit $Owner
    $members = foreach ($id in $Ids.Trim() -split '\s+') { (Get-T3Node $types $id).ToString() }
    ($members -join [Environment]::NewLine) + [Environment]::NewLine
}

# The few intentional partial-method projections use a named method and unique
# statement nodes, never comments, indentation or the next closing brace.
function Get-T3Statement($Method, [string]$Anchor) {
    if ($Anchor.StartsWith('if:')) {
        $condition = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseExpression($Anchor.Remove(0,3))
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($_.Condition,$condition)
        })
    } elseif ($Anchor.StartsWith('var:')) {
        $id = $Anchor.Remove(0,4)
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $id
        })
    } else {
        $statement = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement($Anchor)
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax] -and
                [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($_,$statement)
        })
    }
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous $($Method.Identifier.ValueText): $Anchor" }
    $nodes[0]
}
function Get-T3Span($First, $Last, [switch]$BeforeLast) {
    $end = if ($BeforeLast) { $Last.Span.Start } else { $Last.Span.End }
    $span = [Microsoft.CodeAnalysis.Text.TextSpan]::FromBounds($First.Span.Start, $end)
    $First.GetLocation().SourceTree.GetText([Threading.CancellationToken]::None).ToString($span)
}
function Get-T3Statements($Method, [string]$From, [string]$Through) {
    $first = Get-T3Statement $Method $From
    if (!$Through) { return $first.ToString() }
    $last = Get-T3Statement $Method $Through
    if ($first.Parent -ne $last.Parent) { throw "Unrelated statements: $From / $Through" }
    Get-T3Span $first $last
}
