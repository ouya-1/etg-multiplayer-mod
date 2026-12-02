#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$run = New-OfflineFixture $OutputDirectory 'etgm-b2-steam-auth-'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

function Read-Product([string]$name, [string]$label) {
    $path = 'src/EtgMultiplayer' + $name + '.cs'
    if ($label -eq 'candidate') { return [IO.File]::ReadAllText((Join-Path $project $path)) }
    $lines = & git -C $project show ('1c40238f:' + $path)
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    return $lines -join "`n"
}

function Get-Methods([string]$source, [string[]]$names) {
    foreach ($name in $names) {
        $regex = '(?ms)^        private [^\r\n]*\b' + $name + '\([^{};]*?\)\s*\{.*?^        \}'
        $matches = [regex]::Matches($source, $regex)
        if ($matches.Count -ne 1) { throw "Expected one source method: $name" }
        $matches[0].Value
    }
}

try {
    foreach ($label in @('baseline', 'candidate')) {
        $directory = Read-Product SteamDirectory $label
        $bridge = Read-Product SteamBridge $label
        $mod = Read-Product Mod $label
        $directory = $directory -replace '(?m)^        private static bool IsActualSteamMember(?=\()', '        private static bool StaticDirectoryMember'
        $fields = [regex]::Matches($directory, '(?m)^        private [^\r\n;]*?\b(?:steamMembership\w+|SteamMembershipRefreshSeconds|steamParticipantBindings)\b[^\r\n;]*;') |
            ForEach-Object Value
        $directoryNames = @('IsActualSteamMember','IsExpectedSteamMember','IsSteamControlPeer','SteamPacketAuthorized')
        $bridgeNames = @('OwnSteamId','SteamIsHostSide','SteamIdText','OnSteamLobbyChatUpdate','RefreshSteamRoster')
        $modNames = @('SteamInboundStillAuthorized','IsSteamPeerHandle')
        $rangeValidation = @()
        if ($label -eq 'candidate') {
            $directoryNames += @('RefreshSteamMembership','ExpectedSteamLobbyMember')
            $bridgeNames += @('OwnSteamIdValue','SteamPeerPacketAuthorized')
            $modNames += 'AuthorizeReceivedDatagram'
            $fields += [regex]::Matches($bridge, '(?m)^        private static [^\r\n;]*\bcachedOwnSteamId\w*[^\r\n;]*;') | ForEach-Object Value
            $session = Read-Product Session $label
            $pump = Get-Methods $mod 'PumpReceive'
            if ($session -match '(?:AuthorizeReceivedDatagram|Steam\w*Authoriz\w*)\(' -or
                [regex]::Matches($pump, 'if \(!AuthorizeReceivedDatagram\(received\)\) continue;').Count -ne 2) {
                throw 'Receive authorization is not confined to the pump ingress/drain'
            }
            $validation = Read-Product PacketValidation $label
            $completeRange = Get-Methods $validation 'IsCompletePacket'
            $completeRange = $completeRange.Insert($completeRange.IndexOf('{') + 1, ' fixtureCompletePacketCalls++; ')
            $rangeValidation = @($completeRange) + @(Get-Methods $validation @('TryValidatePacketRange','CopyPacket'))
            $shapeRange = Get-Methods $validation 'TryValidatePacketShape'
            $simpleRange = Get-Methods (Read-Product SimplePacketRange $label) 'TryValidateSimplePacketRange'
            if (($shapeRange + $simpleRange) -match 'case Msg(?:Hello|LobbyKick)\s*:') {
                throw 'Control packet validation no longer uses the legacy exact shape'
            }
            $scratch = [regex]::Match($validation, '(?ms)^        private static class CompletePacketScratch\s*\{.*?^        \}')
            if ($scratch.Success) { $rangeValidation += $scratch.Value }
        }
        $methods = @(Get-Methods $directory $directoryNames) + @(Get-Methods $bridge $bridgeNames) +
            @(Get-Methods $mod $modNames) + $rangeValidation
        $visibility = [regex]::Match($directory, 'public enum SteamRoomVisibility \{[^}]+\}').Value
        $origin = [regex]::Match((Read-Product HybridTransport $label), 'public enum PeerTransportOrigin\s*\{[^}]+\}').Value
        if (!$visibility -or !$origin) { throw 'Missing room visibility or peer origin declaration' }
        $shape = Get-Methods $mod 'IsCompletePacket'
        $header = [regex]::Match($shape, 'if \(data == null[^\r\n]+return false;').Value
        $control = @('MsgHello','MsgLobbyKick' | ForEach-Object {
            $section = [regex]::Match($shape, '(?ms)^                case ' + $_ + ':.*?(?=^                case )').Value
            if (!$section) { throw "Missing actual packet validation: $_" }
            $section
        })
        $hello = [regex]::Match((Read-Product Identity $label), 'private const byte MsgHello = [^;]+;').Value
        $kick = [regex]::Match((Read-Product FoyerLobby $label), 'private const byte MsgLobbyKick = [^;]+;').Value
        $magic = [regex]::Match($mod, 'private const uint Magic = [^;]+;').Value
        $helloSize = [regex]::Match((Read-Product ProjectileDescriptor $label), 'public const int HelloSize = [^;]+;').Value
        if (!$header -or !$hello -or !$kick -or !$magic -or !$helloSize) { throw 'Missing control packet shape declarations' }
        $controlShape = "private static bool IsCompletePacket(byte[] data) { $header switch (data[4]) { " +
            ($control -join "`n") + ' default: return false; } }'
        $path = Join-Path $run.Scratch "$label-methods.cs"
        $members = (@($fields) + $methods) -join "`n"
        [IO.File]::WriteAllText($path, "using System; using System.Collections.Generic; using System.Globalization; using System.Text; using Steamworks; using UnityEngine; namespace EtgMultiplayer { $visibility $origin internal static class ContentManifest { $helloSize } public partial class EtgMultiplayerPlugin {`n$members`n$hello $kick $magic private const byte ProtocolRevision = WireProtocol.Revision;`n$controlShape`n} }")
        $sources = @($path, (Join-Path $PSScriptRoot 'SteamLobbyAuthorizationCacheTests.cs'))
        foreach ($name in @('Transport','Protocol','ReliableStream','SteamLobby','SteamParticipantBindings','SteamRejoinRules','LobbyRules')) {
            $text = Read-Product $name $label
            if ($name -eq 'SteamLobby') {
                $anchor = [regex]::new('public void SetLobbyMembers\(IEnumerable<string> members\)\s*\{')
                if ($anchor.Matches($text).Count -ne 1) { throw 'Expected one SetLobbyMembers counter boundary' }
                $text = $anchor.Replace($text, "public static int FixtureSetCalls;`n        " + '$0' + "`n            FixtureSetCalls++;")
            }
            $path = Join-Path $run.Scratch "$label-$name.cs"
            [IO.File]::WriteAllText($path, $text)
            $sources += $path
        }
        $exe = Join-Path $run.Scratch "$label.exe"
        $arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-optimize+',"-out:$exe") + $sources
        if ($label -eq 'baseline') { $arguments += '-define:BASELINE' }
        $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments "$label-compile"
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @($label) $label
        Write-Output $test.Text
        if ($test.ExitCode -ne 0) { throw "Steam authorization assertion failed: $label" }
    }
    'PASS SDK-boundary counters (offline), no Steam process or native IPC invoked.'
} finally {
    Remove-OfflineFixtureScratch $run
}
