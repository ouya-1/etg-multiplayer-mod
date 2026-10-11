param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Out,
    [ValidateSet('RemovalRetry', 'Expiry', 'FlightNull')][string]$Block = 'RemovalRetry')
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Out) { throw 'Extraction target exists.' }
$path = Join-Path $Source 'EtgMultiplayerCurrency.cs'
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
$method = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TickCurrency'
})
if ($method.Count -ne 1) { throw 'Expected one TickCurrency method.' }
$condition = if ($Block -eq 'Expiry') { 'hosting && now - coinExpiryScanAt > CoinExpiryScanSeconds' }
    else { 'hosting && coinRemoveResends.Count > 0' }
$wrapper = if ($Block -eq 'Expiry') { 'ExecuteExpiryScan' } else { 'ExecuteRemovalRetryBlock' }
$nodes = @($method[0].Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq $condition
})
if ($nodes.Count -ne 1) { throw "Expected one top-level host $Block block." }
$node = $nodes[0]
$prefix = "using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void $wrapper(float now) {`n"
$suffix = "`n} } }"
$start = $node.FullSpan.Start
$length = $node.FullSpan.Length
if ($Block -eq 'FlightNull') {
    $loops = @($method[0].Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
        $_.Declaration.ToString() -ceq 'int i = coinFlights.Count - 1' -and
        $_.Condition.ToString() -ceq 'i >= 0' -and $_.Incrementors.Count -eq 1 -and
        $_.Incrementors[0].ToString() -ceq 'i--'
    })
    if ($loops.Count -ne 1) { throw 'Expected one collection flight loop.' }
    $statements = $loops[0].Statement.Statements
    if ($statements[0].ToString() -cne 'CoinFlight flight = coinFlights[i];' -or
        $statements[1].Condition.ToString() -cne 'flight.coin.pickup == null') {
        throw 'Expected flight declaration followed by native-null branch.'
    }
    $start = $statements[0].FullSpan.Start
    $motion = @($statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Type.ToString() -ceq 'float' -and
        $_.Declaration.Variables.Count -eq 1 -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 't'
    })
    if ($motion.Count -ne 1) { throw 'Expected one flight motion boundary.' }
    $length = $motion[0].FullSpan.Start - $start
    $prefix = "using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void ExecuteFlightNull() { for (int i = coinFlights.Count - 1; i >= 0; i--) {`n"
    $suffix = "`n} } } }"
}
$body = [IO.File]::ReadAllText($path).Substring($start, $length)
[IO.File]::WriteAllText($Out, $prefix + $body + $suffix, [Text.UTF8Encoding]::new($false))
[ordered]@{
    note = "Exact TickCurrency $Block statements; only enclosing test method/loop is synthetic."
    source = @{ path = $path; sha256 = (Get-FileHash -LiteralPath $path).Hash }
    start = $start; length = $length
    prefix = $prefix; suffix = $suffix
    extractor = @{ path = $PSCommandPath; sha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash }
    output = @{ path = $Out; sha256 = (Get-FileHash -LiteralPath $Out).Hash }
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$Out.identity.json" -Encoding utf8
