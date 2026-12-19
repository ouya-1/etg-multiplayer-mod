#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
function ReadUnit([string]$leaf) {
    $paths=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $leaf | Where-Object Name -CEQ $leaf)
    if($paths.Count -ne 1 -or ($paths[0].Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Expected unique plain source: $leaf"}
    [IO.File]::ReadAllText($paths[0].FullName)
}
function Member([string]$leaf,[string]$owner,[string]$name) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadUnit $leaf)).GetRoot()
    $nodes=@($tree.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq $owner -and
        ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if($nodes.Count -ne 1){throw "Expected one actual $owner.$name in $leaf"}
    $nodes[0].ToString()
}
$parts=foreach($name in 'TickPeerMaintenance','PeerTimeout','FloorLoadPeerTimeout','EffectivePeerTimeout','RemovePeerAndRetire','rosterRevision','rosterAnnouncements'){
    Member 'EtgMultiplayerSession.cs' EtgMultiplayerPlugin $name
}
$parts+=Member 'EtgMultiplayerModNetworkHeartbeat.cs' EtgMultiplayerPlugin 'HeartbeatIdentityAnnouncementCore'
$parts+=Member 'EtgMultiplayerModNetworkHeartbeat.cs' EtgMultiplayerPlugin 'heartbeatIdentity'
$parts+=Member 'EtgMultiplayerMod.cs' EtgMultiplayerPlugin 'MsgPlayerState'
$fixture=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'r9-session-maintenance.cs'))
$wire=(ReadUnit 'EtgMultiplayerTransport.cs')
$peer=@(([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wire).GetRoot().Members | ForEach-Object Members) | Where-Object {$_.Identifier.ValueText -ceq 'PeerHandle'})
if($peer.Count -ne 1){throw 'Expected single real PeerHandle struct'}
# Re-seed only the historical fixture. Admission now owns seat/revision;
# maintenance resends a verified seat and must not assign one by itself.
$fixture=$fixture.Replace('public bool hasIdentity;', 'public bool hasIdentity,contentVerified; public int loadedFloor; public Guid incarnationId;')
$fixture=$fixture.Replace('peerAnnounceTimer = 10000f','').Replace('peerAnnounceTimer = 20f','').Replace('lastSentIdentity = 2 }',' }').Replace('private byte lastSentIdentity = 255;', '')
$fixture=$fixture.Replace('            Peer peer = livePeer', '            plugin.DelayAnnouncement(10000f);'+[Environment]::NewLine+'            Peer peer = livePeer')
$fixture=$fixture.Replace('            Peer first = plugin.Add', '            plugin.DelayAnnouncement(20f);'+[Environment]::NewLine+'            Peer first = plugin.Add')
$fixture=$fixture.Replace('            Peer clamped = plugin.Add', '            plugin.DelayAnnouncement(20f);'+[Environment]::NewLine+'            Peer clamped = plugin.Add')
$fixture=$fixture.Replace('            Peer assigned = plugin.Add(1, 0, 0f);',@'
            Peer unadmitted = plugin.Add(2, 0, 0f);
            Peer assigned = plugin.Add(1, 3, 0f);
            assigned.contentVerified = true;
            plugin.rosterAnnouncements.AdvanceMembershipRevision();
            bool changed; plugin.heartbeatIdentity.TryBeginAnnouncement(MsgPlayerState,2,out changed);
'@)
$fixture=$fixture.Replace('assigned.assignedSlot == 3 && plugin.rosterRevision == beforeRevision + 1u, "assignment-and-revision-still-advance"',
'assigned.assignedSlot == 3 && unadmitted.assignedSlot == 0 && plugin.rosterRevision == beforeRevision, "maintenance only repeats admitted seat and does not advance revision"')
$fixture=$fixture.Replace('"slot:1,roster,identity:0,identity:0,session"', '"slot:1,roster,identity:0,identity:0,session"')
# Native/game boundaries are observations only; no driver is loaded.
$parts+=@'
        bool leavingSession, sessionStarted, pendingStartSeen, hostFloorLoading;
        int hostFloorCounter;
        float followLoadTimer=-1f;
        object clientLoadingFloor;
        private sealed class GameManager { internal static bool HasInstance {get{return false;}} internal static GameManager Instance; internal bool IsLoadingLevel; }
        bool TickRemoteLeave(){return false;}
        void FlushRelayedPlayerPoseBatches(){}
        void RetireCoinAnnounceWindow(Guid id,Guid incarnation){}
        void DelayAnnouncement(float seconds){
            if(!rosterAnnouncements.TryBeginAnnouncement(0f,true))throw new Exception("seed announcement");
            // Fixture clock only: seed an unexpired budget on the real owner.
            typeof(RosterAnnouncementLedgerCore).GetField("peerAnnounceTimer",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(rosterAnnouncements,seconds);
        }
'@
$fixture=$fixture.Replace('__PRODUCT_MEMBERS__',($parts -join [Environment]::NewLine))
$definition="using System; using System.Net; namespace EtgMultiplayer { $($peer[0].ToString()) } namespace Dungeonator { internal static class Dungeon { internal static bool IsGenerating; } }" +
  [Environment]::NewLine + (ReadUnit 'EtgMultiplayerRosterAnnouncementLedgerCore.cs') + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $definition -Language CSharp -CompilerOptions @('/langversion:5','/nowarn:0649,0414,0169')
[EtgMultiplayer.EtgMultiplayerPlugin]::RunMaintenance()
