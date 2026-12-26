#requires -Version 7
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ui=Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
$s=[IO.File]::ReadAllText((Join-Path $ui 'EtgMultiplayerStats.cs'))
$h=[IO.File]::ReadAllText((Join-Path $ui 'EtgMultiplayerMinimapDockDrop.cs'))
$wire=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerStatsWire.cs'))
if($s -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $s -notmatch 'internal static class PlayerStatsReplication'){throw 'Stats exit contract'}
$i=$h.IndexOf('        private readonly PlayerStatsTable statsTable')
# Bound the projection to the last actual player-stats adapter, not unrelated HUD methods that follow.
$tail='return PlayerStatsReplication.StatsValuesForTest(new StatsPort(this), slot); }'
$end=$h.IndexOf($tail,$i,[StringComparison]::Ordinal)
if($end -lt 0){throw 'Production player-stats adapter boundary missing'}
$j=$end+$tail.Length
if($i -lt 0 -or $j -le $i){throw 'Production host not found'}
$stub=@'
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
    public enum SendResult { Sent, BufferConsumed, WouldBlock }
    public class StatModifier { public float amount; }
    public class PlayerStats {
        public enum StatType { MovementSpeed }
        public float nativeValue=3f;
        public float GetStatValue(StatType index) { return nativeValue; }
    }
    public class PlayerController {
        public PlayerStats stats=new PlayerStats(); public StatModifier turbo;
    }
    public class GameManager {
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    public partial class EtgMultiplayerPlugin {
        private const int MaxPeers=3; private const uint Magic=0x4D475445; private const byte ProtocolRevision=255;
        private class Peer {}
        private readonly Peer manualPeer=new Peer();
        private static readonly System.Reflection.FieldInfo EnemyProjectileTurboModifier=typeof(PlayerController).GetField("turbo");
        private bool IsClient,hosting,sessionStarted=true,verboseLogs,perfReportAlways;
        private byte mySlot=1; private int myFloor=1,hostFloorCounter=1;
        private bool LocalVitalsReady(){return true;}
        private Peer FindPeerBySlot(int slot){return manualPeer;}
        private SendResult outcome; private int attempts,broadcasts; private byte[] report, snapshot;
        private SendResult TrySendWorldPacketToPeer(byte[] p,Peer peer){report=p;attempts++;return outcome;}
        private void BroadcastWorldPacket(byte[] p){snapshot=p;broadcasts++;}
        private int MeterDiagnosticState(out long faults,out int seats){faults=0;seats=0;return 0;}
        private void LogBoth(string line){} private string DescribeMeterAuthority(){return "";}
        private static int checks;
        private static void C(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        private static void CheckDepartedSeat(){
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { hosting = true };
            client.TickPlayerStats(0f);
            host.AcceptPlayerStats(1, client.report);
            int charge = PlayerStatsWire.ChargeAmountPosition;
            var values = new float[PlayerStatsWire.StatIndexCount];
            values[charge] = 2f;
            host.AcceptPlayerStats(2, client.StatsReportForTest(2, values));
            host.TickPlayerStats(0f);
            byte[] beforeLeave = host.snapshot;
            client.HandlePlayerStatsSnapshot(beforeLeave);
            C(client.statsTable.ValueFor(2, charge, 1f) == 2f, "remote charge rate received");

            host.statsTable.Remove(2);
            host.TickPlayerStats(.2f);
            byte[] afterLeave = host.snapshot;
            client.HandlePlayerStatsSnapshot(afterLeave);
            C(!client.statsTable.Has(2) && client.statsTable.ValueFor(2, charge, 1f) == 1f,
                "departed seat still supplies old charge rate");
            C(client.statsTable.Has(0) && client.statsTable.Has(1), "present seats retained");
            client.HandlePlayerStatsSnapshot(beforeLeave);
            C(!client.statsTable.Has(2), "stale snapshot restored departed seat");

            values[charge] = .5f;
            host.AcceptPlayerStats(2, client.StatsReportForTest(2, values));
            host.statsTable.Remove(1);
            host.TickPlayerStats(.2f);
            client.HandlePlayerStatsSnapshot(host.snapshot);
            client.HandlePlayerStatsSnapshot(afterLeave);
            C(client.statsTable.ValueFor(2, charge, 1f) == .5f, "reused seat gets new charge rate");
            C(client.statsTable.ValueFor(1, charge, 1f) == 3f, "missing self row preserves local authority");
            client.TickPlayerStats(.25f);
            C(client.attempts == 2, "missing self row requests fresh baseline");
        }
        public static int Run(){
            var c=new EtgMultiplayerPlugin();c.IsClient=true;c.ResetPlayerStatsSession();c.NoteLocalStatDirty();
            c.outcome=SendResult.WouldBlock;c.TickPlayerStats(0f);
            C(c.attempts==1&&!c.statsLocalState.statsBaselineSent&&c.statsLocalState.statsDirty&&!c.statsTable.Has(1),"would block");
            c.TickPlayerStats(.125f);C(c.attempts==1,"client early");
            c.outcome=SendResult.BufferConsumed;c.TickPlayerStats(.125f);
            C(c.attempts==2&&c.statsLocalState.statsBaselineSent&&!c.statsLocalState.statsDirty,"client at 0.25s");
            C(c.statsTable.ValuesFor(1)[0]==3f,"client capture");
            var h=new EtgMultiplayerPlugin();h.hosting=true;h.ResetPlayerStatsSession();
            h.AcceptPlayerStats(2,c.report);
            C(h.statsTable.Has(2)&&!h.statsTable.Has(1)&&h.statsLocalState.statsSlotMismatch==1,"seat authority");
            C(h.statsReportOwners[2]==h.manualPeer,"connection owner");
            h.TickPlayerStats(0f);C(h.broadcasts==1,"initial snapshot");
            h.TickPlayerStats(.1f);C(h.broadcasts==1,"host early");
            h.TickPlayerStats(.1f);C(h.broadcasts==2,"host periodic at .2s");
            var row=new float[PlayerStatsWire.StatIndexCount];for(int i=0;i<row.Length;i++)row[i]=9f;
            var seats=new int[]{1,2};var rows=new float[][]{row,row};
            var eq=PlayerStatsWire.BuildSnapshot(Magic,8,ProtocolRevision,seats,rows,2);
            c.HandlePlayerStatsSnapshot(eq);C(c.statsLocalState.statsSelfDrift==1&&c.statsTable.ValuesFor(1)[0]==3f&&c.statsTable.ValuesFor(2)[0]==9f,"self not overwritten");
            c.HandlePlayerStatsSnapshot(eq);C(c.statsLocalState.statsSelfDrift==2&&c.statsLocalState.statsSnapshotsApplied==1,"equal revision drift");
            c.HandlePlayerStatsSnapshot(PlayerStatsWire.BuildSnapshot(Magic,7,ProtocolRevision,seats,rows,2));
            C(c.statsLocalState.statsSelfDrift==2&&c.statsLocalState.statsSnapshotRevision==8,"old revision");
            C(GameManager.Instance.PrimaryPlayer.stats.nativeValue==3f,"native unchanged");
            C(c.statsLocalState.statsDirty&&!c.statsLocalState.statsBaselineSent,"repair pending");
            C(!Object.ReferenceEquals(h.statsLocalState,c.statsLocalState)&&h.statsLocalState.statsSelfDrift==0,"instance isolation");
            C(c.StatsReportForTest(1,row).Length==PlayerStatsWire.PacketSize&&h.StatsSnapshotForTest().Length==h.snapshot.Length&&c.StatsAuthorityForTest().Length>0&&c.StatsValuesForTest(2).StartsWith("41100000"),"public probe contract");
            CheckDepartedSeat();
            return checks;
        }
'@
$body="using System;using System.Collections.Generic;using System.Globalization;using System.Text;using System.Runtime.InteropServices;using UnityEngine;`n"+$wire.Substring($wire.IndexOf('namespace EtgMultiplayer'))+"`n"+$s.Substring($s.IndexOf('namespace EtgMultiplayer'))+"`n"+$stub+"`n"+$h.Substring($i,$j-$i)+"`n} }"
$null=Add-Type -TypeDefinition $body -CompilerOptions @('/langversion:5','/nowarn:0649,0414')
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "W15-11: $n real stats replication checks passed"
# Mutate only the in-memory production projection, require a specific behavioral failure.
$mut=@(
  @('StatsMinSendInterval = 0.25f','StatsMinSendInterval = 0.5f','client at 0.25s'),
  @('StatsSnapshotInterval = 0.2f','StatsSnapshotInterval = 0.4f','host periodic at .2s'),
  @('revision - port.statsLocalState.statsSnapshotRevision)) < 0','revision - port.statsLocalState.statsSnapshotRevision)) <= 0','equal revision drift'),
  @('if (own == null) port.statsTable.Apply(mine, row);','port.statsTable.Apply(mine, row);','self not overwritten')
)
for($m=0;$m -lt $mut.Length;$m++){
    $a,$b,$expected=$mut[$m]
    if(([regex]::Matches($body,[regex]::Escape($a))).Count -ne 1){throw "Unbound mutation $m"}
    $ns="StatsNegative$m"
    $bad=$body.Replace($a,$b).Replace('namespace EtgMultiplayer',"namespace $ns").Replace('UnityEngine',"UnityEngine$ns")
    $types=Add-Type -TypeDefinition $bad -PassThru -CompilerOptions @('/langversion:5','/nowarn:0649,0414')
    $c=$types | Where-Object FullName -ceq "$ns.EtgMultiplayerPlugin"
    $why=$null
    try{$null=$c::Run()}catch{$why=$_.Exception.GetBaseException().Message}
    if($why -cne $expected){throw "Mutation $m expected '$expected', got '$why'"}
}
Write-Output 'W15-11: 4/4 behavioral negative controls detected'
