#requires -Version 7.0
# No compiler outputs, network, installed game, or saves.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')
$index = New-PacketDomainIndex
$domain = Get-PacketDomainValidator $index B02
$type = $domain.Node.Parent
if ($type.Identifier.ValueText -cne 'PacketPlayer' -or $type.Modifiers.ToString() -cne 'internal static' -or
    $type.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $type.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $type.Parent.Members.Count -ne 1) {
    throw 'Expected a standalone PacketPlayer with no partial plugin in the target file'
}
# Old map consumers use the suffix after "+" to find source leaves. Keep that API
# independent of whether the supplied source index predates this extraction.
$expected = @(Get-PacketDomainMap -Domain B02)
if ($expected.Count -ne 47 -or @($expected | Where-Object TypeName -cne 'EtgMultiplayer.EtgMultiplayerPlugin+PacketPlayer').Count) {
    throw 'Legacy B02 map contract changed'
}
foreach ($caseIndex in $index, (New-PacketDomainIndex -Baseline '1158ae39')) {
    $actual = @(Get-PacketOuterCases $caseIndex (Get-PacketDomainValidator $caseIndex B02))
    if ($actual.Count -ne 47 -or (Compare-Object $expected.Opcode $actual.Opcode)) {
        throw 'Missing, extra or duplicate player opcode in a real validator'
    }
}
# Run the actual old-wave consumer in its read-only projection mode.
$r7 = & (Join-Path $PSScriptRoot 'test_r7_blanks_sync.ps1') -ProjectPacketGates -IncludeEnvironmentAck
if ($r7.Layout -cne 'six-domain' -or !$r7.Guard -or !$r7.Members -or
    ([regex]::Matches($r7.Whole, '\bcase\s+')).Count -ne 3 -or
    ([regex]::Matches($r7.Range, '\bcase\s+')).Count -ne 3) { throw 'R7 projection contract changed' }
Write-Host 'W6-12 PASS: namespace-level internal static; current + old layouts 47/47 each; R7 Whole/Range 3/3 each (projection only).'
