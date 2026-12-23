#requires -Version 7.0
[CmdletBinding()]
param([string]$SourceRevision)
$ErrorActionPreference = 'Stop'
$project = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Source([string]$File) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $project "src/$File")) }
    $lines = & git -C $project show "${SourceRevision}:src/$File"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read revision source: $File" }
    return $lines -join "`n"
}
function Member([string]$Text, [string]$Class, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Source syntax error: $Name" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -cne $Class) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one member: $Class.$Name" }
    return $nodes[0].ToFullString()
}
$bridge = Source 'EtgMultiplayerSteamBridge.cs'
$members = [Collections.Generic.List[string]]::new()
foreach ($name in @('HandleSteamLobbyEnter', 'OpenSteamTransport', 'StartSteamClientConnect',
    'FailSteamConnectAttempt', 'TickSteamConnectTimeout', 'TickSteamReconnect',
    'LeaveSteamLobby', 'CloseSteamTransportSessions', 'SteamIsHostSide', 'SteamHasLobby',
    'SteamSocketsVirtualPort', 'SteamSocketsConnectTimeoutSeconds')) {
    $members.Add((Member $bridge 'EtgMultiplayerPlugin' $name))
}
if ($bridge.Contains('private void LeaveLegacyPublicRoom()')) { $members.Add((Member $bridge 'EtgMultiplayerPlugin' 'LeaveLegacyPublicRoom')) }
$members.Add((Member (Source 'EtgMultiplayerSteamTransport.cs') 'EtgMultiplayerPlugin' 'SteamP2PTransport'))
$compat = Member (Source 'EtgMultiplayerProtocol.cs') 'WireProtocol' 'CompatibilityRevision'
$budget = Member (Source 'EtgMultiplayerProtocol.cs') 'WireProtocol' 'DatagramBudget'
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'r9-session-steam-failure.cs'))
$declarations = foreach ($file in @('EtgMultiplayerTransport.cs', 'EtgMultiplayerSteamLobby.cs', 'EtgMultiplayerSteamConnectFlow.cs', 'EtgMultiplayerSteamRejoinRules.cs')) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $file)).GetRoot()
    $root.Members | ForEach-Object ToFullString
}
$declarations += [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../support/SteamConnectionRoomPolicyStub.cs'))
$definition = "using System; using System.Collections.Generic; using System.Globalization; using System.Text; using System.Net;`n" +
    ($declarations -join "`n") + "`n" + $fixture.Replace('__PRODUCT_MEMBERS__', $members -join "`n").Replace('__COMPATIBILITY__', ($compat + $budget))
Add-Type -TypeDefinition $definition -Language CSharp -CompilerOptions @('/nowarn:0649,0414')
Write-Host 'Boundary: actual lobby-enter/open/failure/timeout/reconnect/leave/close methods, complete SteamLobbySession/SteamConnectFlow and Legacy adapter. Steam SDK, no-ICE routing policy, Sockets adapter, authority/membership inputs, runtime selector, game binding and recovery-service endpoints are stubs. No Steam/game/native bridge or disk output.'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunSteamFailure()
