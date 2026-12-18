#requires -Version 7.0
param([string]$OutputDirectory, [string]$SourceRevision, [switch]$ExpectLegacyAllocations)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot '../steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-hot-wire-'
$result = [ordered]@{ status = 'incomplete'; sourceRevision = $SourceRevision; native = $false; runs = $run.Runs }

function Read-Product([string]$Name) {
    if (!$SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project (@{'EtgMultiplayerWeapons.cs'='src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs'; 'EtgMultiplayerWeaponDescriptorWire.cs'='src/Networking/EtgMultiplayerWeaponDescriptorWire.cs'; 'EtgMultiplayerCompanions.cs'='src/Gameplay/Combat/EtgMultiplayerCompanions.cs'; 'EtgMultiplayerVitals.cs'='src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs'; 'EtgMultiplayerMod.cs'='src/Runtime/EtgMultiplayerMod.cs'; 'EtgMultiplayerProtocol.cs'='src/Networking/EtgMultiplayerProtocol.cs'}[$Name]))) }
    $lines = & git -C $project show "${SourceRevision}:src/$Name"
    if ($LASTEXITCODE) { throw "Cannot read product source: $Name" }
    return $lines -join "`n"
}

function Read-Part([string]$Text, [string]$Pattern) {
    $hits = [regex]::Matches($Text, $Pattern)
    if ($hits.Count -ne 1) { throw "Expected one product slice: $Pattern" }
    return $hits[0].Value
}

try {
    $weapons = Read-Product 'EtgMultiplayerWeapons.cs'
    if (!$SourceRevision) { $weapons += [Environment]::NewLine + (Read-Product 'EtgMultiplayerWeaponDescriptorWire.cs') }
    $companions = Read-Product 'EtgMultiplayerCompanions.cs'
    $vitals = Read-Product 'EtgMultiplayerVitals.cs'
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../HotWireWriterTests.cs'))
    # A pooled writer still owes the same packet-only cost on a cache miss.
    # Drain one returned page per call to measure that path, then require the
    # regular writer to send all measured samples at 0 B once the pool is warm.
    if ($companions.Contains('LocalCompanion.RentStatePage(')) {
        $old = 'Allocation("companion-state-header", fixture.SendCompanionState, packetOnly, legacy);'
        if (!$fixture.Contains($old)) { throw 'Companion allocation probe not found' }
        $fixture = $fixture.Replace($old, @'
long sentBefore = fixture.companionStatesSent;
            Allocation("companion-state-header", () => {
                LocalCompanion.RentStatePage(CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize);
                fixture.SendCompanionState();
            }, packetOnly, legacy);
            Check(fixture.companionStatesSent - sentBefore == Iterations + 256, "every cold state sent");
            sentBefore = fixture.companionStatesSent;
            Allocation("companion-state-pooled", fixture.SendCompanionState, 0, legacy);
            Check(fixture.companionStatesSent - sentBefore == Iterations + 256, "every pooled state sent");
'@)
    }
    $members = @(
        Read-Part (Read-Product 'EtgMultiplayerMod.cs') '(?m)^        private const uint Magic[^;]+;'
        Read-Part (Read-Product 'EtgMultiplayerMod.cs') '(?m)^        private const int PacketSize[^;]+;'
        foreach ($name in 'WeaponFooterOffset','WeaponPhaseOffset','WeaponSecondaryOffset','WeaponSecondaryBlockSize',
            'OverrideColorOffset','FlatColorOffset','HandOffsetScale') {
            Read-Part $weapons "(?m)^        private const \w+ $name\b[^;]+;"
        }
        foreach ($name in 'MsgCompanionState','MsgCompanionEnds','CompanionKindHover','CompanionDefinitionResendSeconds') {
            Read-Part $companions "(?m)^        private const \w+ $name\b[^;]+;"
        }
        if ($companions.Contains('CanSkipCompanionState(')) {
            Read-Part $companions '(?ms)^        private const float CompanionStationaryIntervalSeconds\b.*?(?=^        private void SendCompanionState\()'
        }
        foreach ($name in 'WriteQuantised','WriteVitalsCore','SendCompanionState','SendCompanionEnds') {
            $text = switch -Wildcard ($name) { 'WriteQuantised' { $weapons }; 'WriteVitals*' { $vitals }; default { $companions } }
            Read-Part $text "(?ms)^        private (?:static )?void $name\([^)]*\).*?^        \}"
        }
        Read-Part $vitals '(?ms)^        private sealed class PlayerVitals\b.*?^        \}'
        Read-Part $companions '(?ms)^        private sealed class LocalCompanion\b.*?^        \}'
        Read-Part (Read-Product 'EtgMultiplayerProtocol.cs') '(?m)^        public const byte Revision[^;]+;'
    )
    $footer = Read-Part $weapons '(?ms)^            ProjectileWire.WriteUInt16\(pkt, WeaponFooterOffset \+ 1, gunId\);.*?(?=^            // A descriptor rides)'
    $generated = Join-Path $run.Scratch 'ProductFixture.cs'
    [IO.File]::WriteAllText($generated, $fixture.Replace('__PRODUCT_MEMBERS__', ($members -join "`n")).Replace('__WEAPON_FOOTER__', $footer))
    $sources = @($generated)
    foreach ($name in 'EtgMultiplayerProjectileWire.cs','EtgMultiplayerRoomFootprintWire.cs',
        'EtgMultiplayerCompanionsWire.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerPacketSlice.cs') {
        $path = Join-Path $run.Scratch $name
        [IO.File]::WriteAllText($path, (Read-Product $name))
        $sources += $path
    }
    $exe = Join-Path $run.Scratch 'HotWireWriterTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/codepage:65001','/utf8output',
        '/optimize+','/nowarn:0649,0414,0169',"/out:$exe") + $sources) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $arguments = if ($ExpectLegacyAllocations) { @('legacy') } else { @() }
    $test = Invoke-OfflineFixtureProcess $run $exe $arguments 'test'
    Write-Output $test.Text
    if ($test.ExitCode -or $test.Text -notmatch 'HOT_WIRE_WRITERS checks=\d+ failures=0') { throw 'Hot wire writers regression.' }
    $result.status = 'passed-offline'
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'removed-scratch' }
    catch { $result.cleanup = "retained: $($_.Exception.Message)" }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
