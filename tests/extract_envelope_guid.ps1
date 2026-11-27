# Narrow CLR fixtures compile the participant reader but not the full envelope protocol.
param([Parameter(Mandatory)][string]$ProtocolSource)
if (-not ('Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree' -as [type])) {
    Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
    Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
}
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($ProtocolSource).GetRoot()
$type = $root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EnvelopeCodec' }
$method = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReadGuid' })
if ($method.Count -ne 1) { throw 'Expected one EnvelopeCodec.ReadGuid in the selected protocol source' }
'internal static class EnvelopeCodec {' + $method[0].ToString() + '}'
