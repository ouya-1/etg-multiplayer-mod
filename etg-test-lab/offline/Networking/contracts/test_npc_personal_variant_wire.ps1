#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$net = Join-Path $root 'src/Networking'
$wire = @('NpcPersonalVariantWire.cs','EtgMultiplayerPacketSlice.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs') |
    ForEach-Object { (Get-TestInputPlainItem (Join-Path $net $_)).FullName }

# Keep the original two predicates, their constants and the original finite test as the oracle.
$before = New-PacketDomainIndex -Baseline '1b9800995'
$hostFile = Join-Path $root 'src/World/EtgMultiplayerNpcPersonalRewards.cs'
$now = New-TestInputIndex -SourceFiles @($hostFile,$wire[1])
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Method($idx,[string]$name) {
    (Get-TestMember -Index $idx -TypeName $owner -Kind Method -Name $name).Source
}
$adapter = @(
    'namespace EtgMultiplayer { internal static class BeforeVariant {'
    foreach ($name in 'NpcPersonalVariantKind','NpcPersonalVariantHeader','EnvironmentPacketSize','EnvironmentDamaged') {
        (Get-TestMember -Index $before -Id "F:$owner.$name").Source
    }
    (Get-TestMember -Index $before -Id 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision').Source
    foreach ($name in 'IsFinite','IsNpcPersonalVariantPacketSlice','ValidNpcPersonalVariantPacketSlice') { Method $before $name }
    'internal static bool Recognizes(PacketSlice p) { return IsNpcPersonalVariantPacketSlice(p); }'
    'internal static bool IsValid(PacketSlice p) { return ValidNpcPersonalVariantPacketSlice(p); }'
    '} internal static class CurrentByteAdapters {'
    foreach ($name in 'IsNpcPersonalVariantPacket','ValidNpcPersonalVariantPacket') { Method $now $name }
    'internal static bool Recognizes(byte[] p) { return IsNpcPersonalVariantPacket(p); }'
    'internal static bool IsValid(byte[] p) { return ValidNpcPersonalVariantPacket(p); }'
    '} }'
) -join [Environment]::NewLine

$csc = (Get-TestInputPlainItem (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe')).FullName
$t = Join-Path (Get-TestInputPlainItem $env:TEMP).FullName ('npc-variant-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $t
$dll = Join-Path $t 'Wire.dll'; $exe = Join-Path $t 'Variant.exe'; $src = Join-Path $t 'Adapters.cs'
try {
    # This first build has no fixture, host adapter, plugin type, Unity assembly or wire stub.
    & $csc /nologo /noconfig /langversion:5 /optimize+ /r:System.dll /target:library "/out:$dll" @wire
    if ($LASTEXITCODE) { throw "Standalone wire build failed: $LASTEXITCODE" }
    'PASS standalone unmodified NPC wire + real PacketSlice, WireProtocol and ReliableStream; C# 5, BCL only'
    [IO.File]::WriteAllText($src,$adapter,[Text.UTF8Encoding]::new($true))
    & $csc /nologo /noconfig /langversion:5 /optimize+ /r:System.dll /target:exe "/out:$exe" @wire $src (Join-Path $PSScriptRoot 'NpcPersonalVariantWireTests.cs')
    if ($LASTEXITCODE) { throw "Parity build failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "NPC variant parity failed: $LASTEXITCODE" }
} finally {
    foreach ($path in $src,$exe,$dll) { if (Test-Path -LiteralPath $path) { (Get-TestInputPlainItem $path).Delete() } }
    (Get-TestInputPlainItem $t).Delete()
}
