#requires -Version 7
# Roslyn C# 5: exercise the actual holder declarations with stand-ins only for external types.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($s){
 $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts).GetRoot()
 if($r.ContainsDiagnostics){$r.GetDiagnostics()|%{[Console]::WriteLine($_)};throw "parse"}
 $r.Members[0].Members|?{$_.Identifier.Text -ceq "EtgMultiplayerPlugin"}
}
function Flds($c){$c.Members|?{($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) -and $_.Modifiers.ToString() -notmatch 'const|static'}}

$units = 'SteamBridge','AuthoredAudioTransport','DragunIntroTransport'
$expected = @(
    'steamNextStatusAt steamColdStartLobby steamColdStartQueued steamRosterCount steamRosterMembers steamNoticeShownFor steamJoinRequested steamChatUpdate steamSessionRequest steamSessionFail pendingSteamMenuAction steamProbeRequestFlag steamProbeRequestChecked steamAvailabilityRetryAt steamRelayWarmup steamStartupChecked steamProbeStage steamProbeTimer steamProbeStep steamProbeDone steamProbeLobby steamProbeLines steamProbeTransport steamSocketsDetail steamSocketsProbeSummary steamLastFlowAt steamCallbackGaps steamWorstCallbackGapSeconds steamSocketsFaulted steamClientEnterAt steamHostReadyLogged'
    'authoredAudioNextStream authoredAudioNextLease authoredAudioLeasePruneAt authoredAudioDeliveryScopeSet authoredAudioDeliveryClient authoredAudioDeliveryFloor authoredAudioDeliveryHost authoredAudioUplinkRoundRobin authoredAudioUplinkScopeSet authoredAudioUplinkWire authoredAudioUplinkEpoch authoredAudioUplinkFloor authoredAudioUplinkSlot authoredAudioUplinkHost authoredAudioUplinkLifecycle authoredAudioExpiredPeers authoredAudioDestinations authoredAudioPackets authoredAudioSendPeers authoredAudioExpiredOwners authoredAudioExpiredEmitters authoredAudioEndpoints authoredAudioRetiredRelays'
    'dragunIntroUnboundRemoveScratch dragunIntroStreamsDropped dragunIntroApplyOk dragunIntroApplyActorMissing dragunIntroApplyWrongActor dragunIntroApplyResourceMissing dragunIntroApplyRoomMiss dragunIntroApplySameSeq dragunIntroApplyThrew dragunIntroScreenAmbient dragunIntroScreenFade dragunIntroApplyLogAt dragunIntroLoggedFaultKinds dragunIntroLoggedFaults'
)
$publicCounters = 'steamCallbacks steamCreateResults steamEnterResults steamInvites steamSessionRequests steamSessionFailures steamStaleResults steamMetadataPublished steamMetadataFailed steamLeaves steamPacketsAccepted steamPacketsRefusedOversize steamHostSessions steamClientBridgesPending steamUnexpectedPeers'
$projection = @()
$checks = @()
$owners = @{}
for ($i=0; $i -lt $units.Count; $i++) {
    $unit = $units[$i]
    $path = Join-Path $root "src/Networking/EtgMultiplayer$unit.cs"
    $plugin = Parse ([IO.File]::ReadAllText($path))
    $type = $unit+'State'
    $key = $type.Substring(0,1).ToLowerInvariant()+$type.Substring(1)
    $state = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq $type })
    if ($state.Count -ne 1 -or $state[0].Modifiers.ToString() -cne 'private sealed') { throw "$unit holder" }
    $state = $state[0]
    $fields = @(Flds $plugin)
    $ref = @($fields | Where-Object { $_.Declaration.Type.ToString() -ceq $type })
    if ($ref.Count -ne 1 -or $ref[0].ToString() -cne "private readonly $type $key = new $type();") { throw "$unit instance" }
    $outer = @($fields.Declaration.Variables.Identifier.Text)
    if ($outer.Count -ne @(51,18,2)[$i]) { throw "$unit direct count $($outer.Count)" }
    $inside = @(Flds $state)
    $names = @($inside.Declaration.Variables.Identifier.Text)
    if (($names -join ' ') -cne $expected[$i] -or $inside.Count -ne $state.Members.Count) { throw "$unit fields/order" }
    if ($i -eq 0) {
        $pub = @($fields | Where-Object { $_.Modifiers.ToString() -ceq 'public' -and $_.Declaration.Type.ToString() -ceq 'long' })
        if (($pub.Declaration.Variables.Identifier.Text -join ' ') -cne $publicCounters) { throw 'Steam public counter ABI' }
    }
    $projection += $state.ToString(),$ref[0].ToString()
    $checks += "if (ReferenceEquals(a.$key,b.$key)) throw new Exception(""$unit"");"
    foreach ($name in $names) {
        if ($name -cin $outer) { throw "duplicate $name" }
        $owners[$name] = $path
    }
    foreach ($v in $inside.Declaration.Variables) {
        if ($v.Initializer) {
            $n = $v.Identifier.Text
            $value = $v.Initializer.Value.ToString()
            if ($value.StartsWith('new ')) {
                $checks += "if (a.$key.$n == null || ReferenceEquals(a.$key.$n,b.$key.$n)) throw new Exception(""$n"");"
            }
        }
    }
    foreach ($node in $plugin.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $node.Identifier.Text -cin $names) {
            if ($node.Parent.Expression.ToString() -cnotmatch "(^|\.)$key$") { throw "unscoped $node" }
        }
    }
    Write-Output "$unit direct=$($outer.Count) moved=$($names.Count)"
}
$pattern = [regex]::new('\b(?:'+($owners.Keys -join '|')+')\b')
foreach ($dir in 'src','etg-test-lab','tools') {
    foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $root $dir) -Recurse -File)) {
        if ($file.FullName -eq $PSCommandPath -or $file.Extension -notin '.cs','.ps1','.py','.psm1','.cpp','.json','.txt') { continue }
        foreach ($m in $pattern.Matches([IO.File]::ReadAllText($file.FullName))) {
            if ($owners[$m.Value] -ne $file.FullName) { throw "Foreign reference: $m in $file" }
        }
    }
}
$code = @"
#pragma warning disable 0649
using System;
using System.Collections.Generic;
public sealed class J1Projection {
    private const int AuthoredAudioPeerLimit = 3;
    class SteamRosterMember {}
    class Callback<T> {}
    class GameLobbyJoinRequested_t {}
    class LobbyChatUpdate_t {}
    class P2PSessionRequest_t {}
    class P2PSessionConnectFail_t {}
    class SteamRelayWarmup {}
    class SteamP2PTransport {}
    struct PeerHandle {}
    class AuthoredAudioPeerDelivery {}
    struct AuthoredAudioEmitterKey {}
    class AuthoredAudioUplinkEndpoint {}
    struct AuthoredAudioRelayKey {}
    $($projection -join [Environment]::NewLine)
    public static void Check() {
        J1Projection a = new J1Projection(), b = new J1Projection();
        $($checks -join [Environment]::NewLine)
        if (a.steamBridgeState.steamClientEnterAt != -1f || a.steamBridgeState.steamLastFlowAt != -1d ||
            a.steamBridgeState.steamProbeStage != "idle" || a.steamBridgeState.steamColdStartLobby != "" ||
            a.steamBridgeState.steamNoticeShownFor != "" || a.steamBridgeState.pendingSteamMenuAction != "" ||
            a.steamBridgeState.steamProbeLobby != "" || a.steamBridgeState.steamSocketsDetail != "" ||
            a.steamBridgeState.steamSocketsProbeSummary != "") throw new Exception("Steam defaults");
        a.steamBridgeState.steamProbeLines.Add("test");
        a.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(a);
        a.dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Add(1);
        if (b.steamBridgeState.steamProbeLines.Count != 0 ||
            b.authoredAudioTransportState.authoredAudioUplinkLifecycle.Count != 0 ||
            b.dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Count != 0) throw new Exception("shared");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[J1Projection]::Check()
Write-Output 'PASS J1: 137 -> 72, net -65; V8-C5 72 -> 71; holder order, exclusive ownership, public counters and instance isolation'

