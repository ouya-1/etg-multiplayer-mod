#requires -Version 7.0
# No compiler outputs, network, installed game, or saves.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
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
# R7 predates B05 moving its switch behind PacketWorld.TryValidate. Run that
# same consumer, adapting only its two historical metadata-owner lookups.
$r7 = & {
    $lookup = Get-Command Get-TestMember -CommandType Function
    function Resolve-R7Member($Index,$TypeName,$Kind,$Name,$Id,$ParameterTypes,$RefKinds,$GenericArity) {
        if ($TypeName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin+PacketWorld' -and $Kind -ceq 'Method' -and $Name -ceq 'TryValidate') {
            $stub = & $lookup @PSBoundParameters
            if (($stub.Node.DescendantTokens().Text -join '') -cne
                'internalstaticboolTryValidate(byte[]data,intoffset,intlength,byteopcode,PacketEntryentry,outboolvalid){returnWorldPacketShapePolicy.TryValidate(data,offset,length,opcode,entry,outvalid);}') {
                throw 'Unexpected B05 validator forward'
            }
            $PSBoundParameters.TypeName = 'EtgMultiplayer.WorldPacketShapePolicy'
            $leaf = & $lookup @PSBoundParameters
            $ns = $leaf.Node.Parent.Parent
            $alias = @($ns.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Port' })
            if ($leaf.Node.Parent.Modifiers.ToString() -cne 'internal static' -or $alias.Count -ne 1 -or
                $alias[0].Name.ToString() -cne 'EtgMultiplayerPlugin.WorldPacketAccess') { throw 'Unexpected B05 policy or port' }
            return $leaf
        }
        if ($TypeName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin+CombatPacketAccess' -and $Kind -ceq 'Field' -and
            $Name -cin 'MsgEnvironmentAck','EnvironmentAckBusy') {
            $PSBoundParameters.TypeName = 'EtgMultiplayer.EtgMultiplayerPlugin+WorldPacketAccess'
        }
        & $lookup @PSBoundParameters
    }
    # The child dot-sources its helper; a local alias routes calls without editing it.
    Set-Alias -Name Get-TestMember -Value Resolve-R7Member -Scope Local
    & (Join-Path $PSScriptRoot '../../offline/Networking/test_r7_blanks_sync.ps1') -ProjectPacketGates -IncludeEnvironmentAck
}
if ($r7.Layout -cne 'six-domain' -or !$r7.Guard -or !$r7.Members -or
    ([regex]::Matches($r7.Whole, '\bcase\s+')).Count -ne 3 -or
    ([regex]::Matches($r7.Range, '\bcase\s+')).Count -ne 3) { throw 'R7 projection contract changed' }
Write-Host 'W6-12 PASS: namespace-level internal static; current + old layouts 47/47 each; R7 Whole/Range 3/3 each (projection only).'
