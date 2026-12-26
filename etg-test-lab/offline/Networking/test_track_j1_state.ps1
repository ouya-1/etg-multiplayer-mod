#requires -Version 7.0
# Offline: named plugin field ABI, default state and independent per-instance storage.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
[string[]]$counters = ('steamCallbacks steamCreateResults steamEnterResults steamInvites steamSessionRequests steamSessionFailures steamStaleResults steamMetadataPublished steamMetadataFailed steamLeaves steamPacketsAccepted steamPacketsRefusedOversize steamHostSessions steamClientBridgesPending steamUnexpectedPeers' -split ' ')
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
public static class SteamCounterAbi {
    public static void Require(Compilation c, string owner, string[] names) {
        var type = c.GetTypeByMetadataName(owner);
        if (type == null) throw new Exception("Missing plugin type");
        foreach (string name in names) {
            var matches = type.GetMembers(name);
            var f = matches.Length == 1 ? matches[0] as IFieldSymbol : null;
            if (f == null || f.IsImplicitlyDeclared || f.DeclaredAccessibility != Accessibility.Public ||
                !SymbolEqualityComparer.Default.Equals(f.ContainingType,type) ||
                f.IsConst || f.IsStatic || f.IsReadOnly || f.Type.SpecialType != SpecialType.System_Int64)
                throw new Exception("Not a public writable instance Int64 field: " + name);
        }
    }
}
'@
[SteamCounterAbi]::Require($index.Compilation,$owner,$counters)
$projection = @()
$abiDeclarations = @(foreach ($n in $counters) {
    (Get-TestMember -Index $index -TypeName $owner -Kind Field -Name $n).Source
}) | Select-Object -Unique
$projection += $abiDeclarations
# Mutate actual selected declarations in memory; keep every other ABI name unchanged.
$renamed = ($abiDeclarations -join [Environment]::NewLine) -creplace '\bsteamUnexpectedPeers\b','unrelatedCounter'
$original = $abiDeclarations -join [Environment]::NewLine
$bad = [ordered]@{
    'omitted' = $renamed
    'getter-only' = $renamed + ' public long steamUnexpectedPeers { get { return unrelatedCounter; } }'
    'duplicate' = $original + ' public long steamUnexpectedPeers;'
    'read-only' = $renamed + ' public readonly long steamUnexpectedPeers;'
    'static' = $renamed + ' public static long steamUnexpectedPeers;'
    'wrong-width' = $renamed + ' public int steamUnexpectedPeers;'
}
foreach ($case in $bad.GetEnumerator()) {
    $text = 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { '+$case.Value+' } }'
    $mutation = New-TestInputIndex -VirtualSource @(@{Path='abi-negative.cs';Text=$text})
    try { [SteamCounterAbi]::Require($mutation.Compilation,$owner,$counters); throw "Missed ABI control: $($case.Key)" }
    catch { if ($_.Exception.GetBaseException().Message -cne 'Not a public writable instance Int64 field: steamUnexpectedPeers') { throw } }
}
$checks = @()
foreach ($key in 'steamBridgeState','authoredAudioTransportState','dragunIntroTransportState') {
    $field = Get-TestMember -Index $index -TypeName $owner -Kind Field -Name $key
    $holder = Get-TestMember -Index $index -TypeName $owner -Kind NestedType -Name $field.Node.Declaration.Type.ToString()
    $projection += $holder.Source,$field.Source
    $checks += "if (ReferenceEquals(a.$key,b.$key)) throw new Exception(""$key shared"");"
    foreach ($m in $holder.Node.Members) {
        foreach ($v in $m.Declaration.Variables) {
            if ($v.Initializer -and $v.Initializer.Value.Kind() -eq 'ObjectCreationExpression') {
                $name = $v.Identifier.ValueText
                $checks += "if (a.$key.$name == null || ReferenceEquals(a.$key.$name,b.$key.$name)) throw new Exception(""$name shared"");"
            }
        }
    }
}
$code = @"
#pragma warning disable 0649
using System;
using System.Collections.Generic;
using System.Reflection;
namespace EtgMultiplayer {
internal sealed class AuthoredAudioTransport {}
internal sealed class Site7AudioTrace {}
public partial class EtgMultiplayerPlugin {
    private const int AuthoredAudioPeerLimit = 3;
    internal class SteamRosterMember {}
    internal class Callback<T> {}
    internal class GameLobbyJoinRequested_t {}
    internal class LobbyChatUpdate_t {}
    internal class P2PSessionRequest_t {}
    internal class P2PSessionConnectFail_t {}
    internal class SteamMembershipRecovery<T> {}
    internal class SteamMembershipRecoveryPortAdapter {}
    internal class SteamLobbyCalls<T> { internal class Slot {} }
    internal class LobbyEnter_t {}
    internal class SteamRelayWarmup {}
    internal class SteamP2PTransport {}
    internal struct PeerHandle {}
    internal class AuthoredAudioPeerDelivery {}
    internal struct AuthoredAudioEmitterKey {}
    internal class AuthoredAudioUplinkEndpoint {}
    internal struct AuthoredAudioRelayKey {}
    $($projection -join [Environment]::NewLine)
    public static void Check(string[] names) {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance;
        const long marker = 4294967297L;
        for (int i=0; i<names.Length; i++) {
            var f = typeof(EtgMultiplayerPlugin).GetField(names[i],flags);
            if (f == null || f.DeclaringType != typeof(EtgMultiplayerPlugin) || f.IsInitOnly || f.IsLiteral ||
                f.FieldType != typeof(long) || (long)f.GetValue(a) != 0 || (long)f.GetValue(b) != 0)
                throw new Exception("Field ABI/default: "+names[i]);
            f.SetValue(a,marker+i);
        }
        for (int i=0; i<names.Length; i++) {
            var f = typeof(EtgMultiplayerPlugin).GetField(names[i],flags);
            if ((long)f.GetValue(b) != 0) throw new Exception("Shared storage: "+names[i]);
            f.SetValue(b,-marker-i);
            if ((long)f.GetValue(a) != marker+i || (long)f.GetValue(b) != -marker-i)
                throw new Exception("Instance isolation: "+names[i]);
        }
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
}}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::Check($counters)
Write-Output "PASS J1: $($counters.Length) named writable Int64 fields; defaults and per-instance isolation; $($bad.Count) ABI negatives"
