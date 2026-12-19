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
# New-PacketDomainIndex starts read-only Git children with --no-lazy-fetch.
# Also deny all transports for that historical lookup, then restore caller state.
$cfg = [int]$env:GIT_CONFIG_COUNT
$offline = @{GIT_CONFIG_COUNT=[string]($cfg+1); "GIT_CONFIG_KEY_$cfg"='protocol.allow'; "GIT_CONFIG_VALUE_$cfg"='never'}
$saved = @{}
try {
    foreach ($name in $offline.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name,$offline[$name])
    }
    $historical = New-PacketDomainIndex -Baseline '1158ae39'
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name,$saved[$name]) }
}
foreach ($caseIndex in $index, $historical) {
    $actual = @(Get-PacketOuterCases $caseIndex (Get-PacketDomainValidator $caseIndex B02))
    if ($actual.Count -ne 47 -or (Compare-Object $expected.Opcode $actual.Opcode)) {
        throw 'Missing, extra or duplicate player opcode in a real validator'
    }
}
$r7 = & (Join-Path $PSScriptRoot 'test_r7_blanks_sync.ps1') -ProjectPacketGates -IncludeEnvironmentAck
if ($r7.Layout -cne 'six-domain' -or !$r7.Guard -or !$r7.Members) { throw 'R7 projection contract changed' }
$names = @('MsgBlankUsed','MsgBlankAck','MsgEnvironmentAck')
foreach ($route in $r7.Whole, $r7.Range) {
    $labels = @([regex]::Matches($route, '\bcase\s+(\w+)\s*:') | ForEach-Object { $_.Groups[1].Value })
    if ($labels.Count -ne 3 -or (Compare-Object $names $labels -CaseSensitive)) { throw 'R7 Whole/Range label mismatch' }
}
if (($r7.Members -creplace '\s+','') -cnotmatch
    'caseMsgEnvironmentAck:valid=length==40&&revision==WireProtocol\.Revision&&count<=EnvironmentAckBusy;returntrue;') {
    throw 'R7 projection lost the EnvironmentAck length/revision/status contract'
}
Write-Host 'W6-12 PASS: namespace-level internal static; current + old B02 47/47 each; R7 Whole/Range 3/3 each including EnvironmentAck (projection only).'
