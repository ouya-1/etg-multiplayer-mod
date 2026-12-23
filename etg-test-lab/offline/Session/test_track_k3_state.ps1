#requires -Version 7
# Project present-day state and wire routes, not the former arrangement of partials.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$owners = 'KeyOptions','Menu','FoyerLobby','PersonalPause','LayoutBarrier','GenerationTrace','CompatChestReconnect','HuntProgress','GenerationAuthority'
$parts=@()
$checks=@()
$rowNames = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.KeyConflictDisplayState.RowNames').Source
$parts += "internal static class KeyConflictDisplayState { $rowNames }"
foreach ($name in $owners) {
    $type = $name+'TailState'
    $owner = $type.Substring(0,1).ToLowerInvariant()+$type.Substring(1)
    $parts += (Get-TestMember -Index $index -Id "T:$plugin.$type").Source
    $parts += (Get-TestMember -Index $index -Id "F:$plugin.$owner").Source
    $checks += "Check(a.$owner != null && b.$owner != null && !Object.ReferenceEquals(a.$owner,b.$owner));"
}
# The live HUD owns its own cache; exercise the real initializer without drawing.
$clock = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.HudClock.ClockTailState').Source
$clockHolder = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.HudClock.clockTailState').Source
$parts += "internal sealed class HudClock { $clock $clockHolder" + @"
    internal void CheckPair(HudClock other) {
        Check(clockTailState.systemClockMillis == -1);
        Check(!Object.ReferenceEquals(clockTailState,other.clockTailState) &&
            !Object.ReferenceEquals(clockTailState.systemClockBuffer,other.clockTailState.systemClockBuffer));
    }
}
"@
$clockBinding = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.NetworkPresentationUi.hudClock').Source
$parts += "internal sealed class NetworkPresentationUi { $clockBinding }"
$parts += (Get-TestMember -Index $index -Id "F:$plugin.networkPresentationUi").Source.Replace('EtgMultiplayer.NetworkPresentationUi','NetworkPresentationUi')
$checks += 'Check(a.networkPresentationUi != null && b.networkPresentationUi != null && !Object.ReferenceEquals(a.networkPresentationUi,b.networkPresentationUi) && !Object.ReferenceEquals(a.networkPresentationUi.hudClock,b.networkPresentationUi.hudClock));'
$badge = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.VersionBadge'
$badgeFields = @($badge.Node.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    'static' -notin $_.Modifiers.Text -and 'const' -notin $_.Modifiers.Text
} | ForEach-Object ToString)
$parts += "internal sealed class VersionBadge { $($badgeFields -join [char]10) }"
$parts += (Get-TestMember -Index $index -Id "F:$plugin.versionBadgeTailState").Source
$checks += 'Check(a.versionBadgeTailState != null && b.versionBadgeTailState != null && !Object.ReferenceEquals(a.versionBadgeTailState,b.versionBadgeTailState));'
foreach ($type in 'NativeGenerationStep','NativeGenerationRecord','HuntProgressNative','HuntProgressRecipient','LayoutBarrierNative32') {
    $parts += (Get-TestMember -Index $index -Id "T:$plugin.$type").Source
}
foreach ($method in 'ClearNativeGenerationTrace','RefreshHuntProgressRun','ClearCompatChestReconnectState',
    'BuildGenAuthorityPacket','WriteLayoutHashToFloorReady','ResetLayoutForHostFloor') {
    $parts += (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $method).Source
}
$parts += (Get-TestMember -Index $index -Id "F:$plugin.MsgHuntProgress").Source
# Project the actual in-loop encoder, without Steam/Unity or transport side effects.
$publish = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name 'PublishHuntProgress').Source
$a = $publish.IndexOf('byte[] packet = new byte[kind',[StringComparison]::Ordinal)
$b = if ($a -ge 0) { $publish.IndexOf('recipients.Add(',$a,[StringComparison]::Ordinal) } else { -1 }
if ($a -lt 0 -or $b -lt 0) { throw 'Missing live Hunt wire encoder' }
$parts += 'byte[] Hunt(byte kind,uint eventId,Peer peer,string enemyGuid) {' + $publish.Substring($a,$b-$a) + 'return packet; }'
# Compile the real chest records, Clear policy and its six production adapter members.
# No snapshot send, scene lookup or chest UI enters this narrow lifecycle fixture.
$chestType = 'EtgMultiplayer.ChestReconnectSnapshotFlow'
$port = (Get-TestMember -Index $index -Id "T:$chestType.IPort").Node
$clear = Get-TestMember -Index $index -TypeName $chestType -Kind Method -Name Clear
$chestHost = (Get-TestMember -Index $index -Id "T:$plugin.CompatChestReconnectTailState").Node.Parent
$chestFlow = @(
    'internal static class ChestReconnectSnapshotFlow {'
    (Get-TestMember -Index $index -Id "T:$chestType.HostChestReconnectRecord").Source
    (Get-TestMember -Index $index -Id "T:$chestType.ClientChestReconnectState").Source
    'internal interface IPort {'
    foreach ($name in 'Hosts','InstanceIds','Clients','Bursts','ClientRetry','HostRetry') {
        $contract = @($port.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        $implementation = @($chestHost.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq "$chestType.IPort"
        })
        if ($contract.Count -ne 1 -or $implementation.Count -ne 1) { throw "Missing chest clear port member $name" }
        $contract[0].ToString()
        $parts += $implementation[0].ToString()
    }
    '}'
    $clear.Source
    '}'
) -join [char]10
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
namespace EtgMultiplayer {
internal class Chest {}
internal struct PeerHandle {}
// CHEST FLOW
// GENERATION WIRE
public class EtgMultiplayerPlugin : ChestReconnectSnapshotFlow.IPort {
    const int MaxPeers = 3;
    class KeyboardBindingMenuOption {} class Material {} class PauseMenuController {}
    class PlayerController {} class Texture2D {} class dfButton {} class dfLabel {}
    class FoyerCharacterSelectFlag {} class GUIStyle {} class ConfigEntry<T> {}
    struct WireSessionKey {
        readonly int id; readonly uint epoch;
        public WireSessionKey(int id, uint epoch) { this.id=id; this.epoch=epoch; }
    }
    int wireSessionId = 1, NativeGenerationFloor = 1, localLayoutFloor = 3;
    uint sessionEpoch = 2, localLayoutHash = 7;
    bool sessionStarted = true;
    class Peer { public int layoutFloor, layoutJudgedFloor; public uint layoutHash, originBinding; }
    // Stub the protocol inputs, not the production encoders.
    const uint Magic = 0x12345678;
    const byte ProtocolRevision = 255;
    int hostGenAuthorityFloor = 5;
    uint hostGenAuthorityEpoch = 9;
    byte[] hostGenAuthorityDigest = new byte[32], hostGenAuthorityBytes = new byte[1101];
    uint LocalLayoutHash() { return localLayoutHash; }
    Dictionary<int,Peer> peers = new Dictionary<int,Peer>();
    class AsyncOperation { public bool isDone, allowSceneActivation; public float progress; }
    static class Time { public static float realtimeSinceStartup = 1; }
    System.IO.TextWriter fileLog = null;
    static void Check(bool ok) { if (!ok) throw new Exception("K3 state assertion"); }
    // MEMBERS
    public static void RunK3() {
        EtgMultiplayerPlugin a = new EtgMultiplayerPlugin(), b = new EtgMultiplayerPlugin();
        // OWNERS
        Check(a.menuTailState.reopenNetworkMenuAt == -1f && a.menuTailState.addressClipboardFrame == -1);
        Check(a.keyOptionsTailState.rows.Length == KeyConflictDisplayState.RowNames.Length &&
            !Object.ReferenceEquals(a.keyOptionsTailState.rows,b.keyOptionsTailState.rows));
        Check(a.personalPauseTailState.personalPauseClosedFrame == -1);
        a.networkPresentationUi.hudClock.CheckPair(b.networkPresentationUi.hudClock);
        FoyerLobbyTailState ui = a.foyerLobbyTailState;
        Check(ui.lobbyNameRequestTimes.Length == MaxPeers+1 && ui.lobbyChallengeChoices.Length == 3);
        ui.lobbyChallengeChoices[2] = new dfButton(); ui.lobbyNameRequestTimes[MaxPeers] = 12;
        Check(b.foyerLobbyTailState.lobbyChallengeChoices[2] == null && b.foyerLobbyTailState.lobbyNameRequestTimes[MaxPeers] == 0);
        byte[] ready = new byte[20];
        a.WriteLayoutHashToFloorReady(ready);
        Check(BitConverter.ToUInt32(ready,16) == 7);
        Peer peer = new Peer { originBinding = 44 };
        byte[] hunt = a.Hunt(0,12,peer,new string('A',32));
        Check(hunt.Length == 48 && hunt[4] == 0xE5 && hunt[47] == 65 &&
            BitConverter.ToUInt32(hunt,8) == 12 && BitConverter.ToUInt32(hunt,12) == 44);
        Check(a.Hunt(1,13,peer,"").Length == 16);
        a.hostGenAuthorityBytes[1100] = 77;
        byte[] tail = a.BuildGenAuthorityPacket(1100);
        Check(tail.Length == 57 && tail[56] == 77 && BitConverter.ToInt32(tail,20) == 1100);
        GenerationAuthorityWire.Header generation;
        Check(GenerationAuthorityWire.TryReadHeaderRange(tail,0,tail.Length,out generation) &&
            generation.Floor == 5 && generation.Epoch == 9 && generation.Total == 1101 && generation.Offset == 1100);
        LayoutBarrierTailState layout = a.layoutBarrierTailState;
        Check(layout.layoutMismatchFloor == -1 && layout.layoutRestartAt == -1f);
        layout.layoutMismatchFloor = 2; layout.layoutRestartAt = 1;
        a.ResetLayoutForHostFloor(); a.ResetLayoutForHostFloor();
        Check(layout.layoutMismatchFloor == -1 && layout.layoutRestartAt == -1f && a.localLayoutFloor == -1 && a.localLayoutHash == 0);
        CompatChestReconnectTailState c = a.compatChestReconnectTailState;
        c.hostChestReconnectRecords[1] = new ChestReconnectSnapshotFlow.HostChestReconnectRecord();
        c.hostChestReconnectIdByInstance[new Chest()] = 1;
        c.clientChestReconnectStates[1] = new ChestReconnectSnapshotFlow.ClientChestReconnectState();
        c.compatChestReconnectHostBurstRemaining[new PeerHandle()] = 5;
        c.compatChestReconnectClientRetryTimer = c.compatChestReconnectHostBurstTimer = 1;
        Check(b.compatChestReconnectTailState.hostChestReconnectRecords.Count == 0);
        a.ClearCompatChestReconnectState(); a.ClearCompatChestReconnectState();
        Check(c.hostChestReconnectRecords.Count == 0 && c.hostChestReconnectIdByInstance.Count == 0 &&
            c.clientChestReconnectStates.Count == 0 && c.compatChestReconnectHostBurstRemaining.Count == 0 &&
            c.compatChestReconnectClientRetryTimer == 0 && c.compatChestReconnectHostBurstTimer == 0);
        HuntProgressTailState h = a.huntProgressTailState;
        a.RefreshHuntProgressRun();
        for (int i = 0; i < 2; ++i) {
            h.huntProgressEvent = 7; h.appliedHuntProgress.Add(7); h.pendingHuntProgress.Add(7,null);
            a.RefreshHuntProgressRun();
            Check(h.huntProgressEvent == 7 && h.appliedHuntProgress.Contains(7) && h.pendingHuntProgress.ContainsKey(7));
            if (i == 0) a.sessionEpoch++; else a.wireSessionId++;
            a.RefreshHuntProgressRun();
            Check(h.huntProgressEvent == 0 && h.appliedHuntProgress.Count == 0 && h.pendingHuntProgress.Count == 0);
        }
        a.ClearNativeGenerationTrace();
        GenerationTraceTailState t = a.generationTraceTailState;
        IEnumerator inner = new int[] {1}.GetEnumerator();
        NativeGenerationStep step = new NativeGenerationStep(a,inner,inner,"k3");
        t.nativeGenerationSteps.Add(step.record);
        Check(step.Active && step.MoveNext() && t.nativeGenerationTraceLines == 1);
        step.Observe("error",new Exception(),true);
        Check(t.nativeGenerationTraceErrors == 1 && b.generationTraceTailState.nativeGenerationTraceErrors == 0);
        b.ClearNativeGenerationTrace(); Check(step.Active);
        a.ClearNativeGenerationTrace();
        Check(!step.Active && t.nativeGenerationSteps.Count == 0 && t.nativeGenerationTraceErrors == 0 && t.nativeGenerationTraceLines == 0);
    }
}
}
'@
$generationWire = @(
    'internal static class WireProtocol {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Magic').Source
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source
    '}'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.GenerationAuthorityWire').Source
) -join [char]10
$fixture = $fixture.Replace('// MEMBERS',($parts -join [char]10)).Replace('// OWNERS',($checks -join [char]10)).Replace('// CHEST FLOW',$chestFlow).
    Replace('// GENERATION WIRE',$generationWire)
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunK3()
Write-Host "K3 PASS owners=$($checks.Count); C#5 isolation, resets, iterator and wire anchors"
