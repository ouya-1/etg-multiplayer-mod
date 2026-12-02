using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x=x; this.y=y; } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int EnvironmentIndexCapacity=2048, EnvironmentReplayMaxAttempts=8, EnvironmentReplayGiveUpLogCap=8;
        private const int EnvironmentTableFlipMaxAttempts=8, EnvironmentStatesPerTick=8, TableFlipPacketSize=32;
        private const float EnvironmentReplayRetrySeconds=.25f, EnvironmentTerminalReplayRetrySeconds=5f, EnvironmentReplayAttemptWindowSeconds=2f;
        private const byte EnvironmentMinor=1, EnvironmentMajor=2, EnvironmentChest=5, EnvironmentTableSpawn=4, EnvironmentTrap=6;
        private const byte EnvironmentAlive=0, EnvironmentBroken=1, EnvironmentSpawned=2, EnvironmentOpened=3, EnvironmentTriggered=5;
        private const byte EnvironmentChestCarried=10, EnvironmentTruthChestUnsealed=11, EnvironmentChestFuseLit=12, EnvironmentChestFuseKilled=13;
        private const uint Magic=0x1999;
        private const byte MsgTableFlip=0x7C, ProtocolRevision=255;
        private uint sessionEpoch=1;
        private int myFloor=1;
        private readonly Dictionary<int,byte[]> pendingEnvironmentReplays=new Dictionary<int,byte[]>();
        private readonly Dictionary<int,float> pendingEnvironmentReplayAt=new Dictionary<int,float>(), pendingEnvironmentReplayDeferredAt=new Dictionary<int,float>(), pendingEnvironmentReplayFirstAt=new Dictionary<int,float>();
        private readonly Dictionary<int,int> pendingEnvironmentReplayAttempts=new Dictionary<int,int>(), pendingEnvironmentReplayFloor=new Dictionary<int,int>();
        private readonly Dictionary<int,uint> pendingEnvironmentReplayEpoch=new Dictionary<int,uint>();
        private int environmentReplaysDeferred, environmentReplaysPendingMax, environmentReplaysStale, environmentReplaysGaveUp, environmentReplaysGiveUpLogged;
        private readonly Stopwatch profileClock=Stopwatch.StartNew();
        private readonly HashSet<int> ready=new HashSet<int>();
        private int lookupCalls;
        private bool ClientRecoveryEnvironmentHeld() { return false; }
        private bool TryReplayBossRewardChestBirth(int id) { return true; }
        private bool TrySpawnFoldingTable(EnvironmentState state) { return true; }
        private bool TryReplayChestOpen(int id, Vector2 pos) { lookupCalls++; return ready.Contains(id); }
        private bool TryReplayMajorHitPoints(int id, Vector2 pos, float hp) { lookupCalls++; return ready.Contains(id); }
        private bool TryReplayEnvironmentState(byte[] packet) { lookupCalls++; return ready.Contains(BitConverter.ToInt32(packet,8)); }
        private static bool IsColumnTerminalStatus(byte kind, byte status) { return (kind==12 || kind>=1 && kind<=3) && status==EnvironmentBroken; }
        private static float ProfileSeconds(long value) { return 0f; }
        private void PerfDeferredWork(double elapsed, string stage) { }
        private void LogBoth(string message) { }
        private readonly Dictionary<int,byte[]> pendingTableFlips=new Dictionary<int,byte[]>();
        private readonly Dictionary<int,int> pendingTableFlipAttempts=new Dictionary<int,int>();
        private readonly Dictionary<int,float> pendingTableFlipFirstAt=new Dictionary<int,float>(), pendingTableFlipRetryAt=new Dictionary<int,float>();
        private readonly List<KeyValuePair<int,byte[]>> pendingTableFlipScratch=new List<KeyValuePair<int,byte[]>>();
        private int pendingTableFlipCursor, tableFlipsGaveUp, environmentTableFlipsGiveUpLogged;
        private readonly List<int> visited=new List<int>();
        private void HandleTableFlip(byte[] packet)
        {
            int id=BitConverter.ToInt32(packet,8); visited.Add(id);
            if(ready.Contains(id)) { pendingTableFlips.Remove(id); EnvironmentTableFlipEpisodeClear(id); }
        }
        private sealed class Chest { public bool IsBroken, IsOpen; }
        private sealed class EnvironmentState
        {
            public int id;
            public byte kind=EnvironmentMinor, lastStatus=EnvironmentBroken, switchDirection;
            public uint revision=1, convergenceRevision;
            public float lastPublished=-99f, convergenceUntil, fuseKillRepublishUntil, replayOnSnapshotAt;
            public bool destroyed=true, terminalTrigger;
            public object bossRewardChest;
            public Chest fuseChest;
        }
        private readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        private readonly List<EnvironmentState> environmentBroadcastScratch=new List<EnvironmentState>();
        private readonly Dictionary<int,Vector2> tableFlipPositions=new Dictionary<int,Vector2>();
        private readonly List<KeyValuePair<int,Vector2>> environmentFlipBroadcastScratch=new List<KeyValuePair<int,Vector2>>();
        private readonly Dictionary<int,float> tableFlipSentAt=new Dictionary<int,float>(), environmentFlipConvergenceUntil=new Dictionary<int,float>();
        private readonly Dictionary<int,uint> tableRevisions=new Dictionary<int,uint>(), environmentFlipConvergenceRevision=new Dictionary<int,uint>();
        private readonly Dictionary<int,byte> tableDirections=new Dictionary<int,byte>(), tablePushAuthors=new Dictionary<int,byte>();
        private int environmentBroadcastCursor, environmentFlipBroadcastCursor;
        private readonly HashSet<int> received=new HashSet<int>();
        private bool receive=true;
        private int capturedKickableId;
        private bool HasCapturedKickableBreak(int id) { return id == capturedKickableId; }
        private int sends, peak;
        private void PublishEnvironmentState(EnvironmentState state, byte status, byte direction)
        { sends++; state.lastPublished=Time.unscaledTime; if(receive) received.Add(state.id); }
        private void WriteTableFlipOrigin(byte[] packet, int id) { }
        private void BroadcastWorldPacket(byte[] packet) { sends++; }
        private static int checks;
        private static void Check(bool ok,string message) { checks++; if(!ok){ Console.Error.WriteLine("FAIL " + message); Environment.Exit(1); } }
        private static byte[] Packet(int id,byte kind,byte status)
        { byte[] value=new byte[40]; BitConverter.GetBytes(id).CopyTo(value,8); value[24]=status; value[25]=kind; return value; }
        public static void Main()
        {
            Time.unscaledTime=0;
            var plugin=new EtgMultiplayerPlugin();
            plugin.DeferEnvironmentReplay(1,Packet(1,EnvironmentMajor,EnvironmentAlive));
            for(int frame=0;frame<600;frame++){Time.unscaledTime=frame/60f;plugin.DrainEnvironmentReplays(4);}
            Check(plugin.pendingEnvironmentReplays.Count==0 && plugin.environmentReplaysGaveUp==1,"ordinary replay eventually abandons");
            Check(plugin.pendingEnvironmentReplayDeferredAt.Count==0,"abandoned replay removes attribution");
            Time.unscaledTime=0;plugin=new EtgMultiplayerPlugin();
            plugin.DeferEnvironmentReplay(1,Packet(1,EnvironmentMajor,EnvironmentBroken));
            for(int frame=0;frame<600;frame++){Time.unscaledTime=frame/60f;plugin.DrainEnvironmentReplays(4);}
            Check(plugin.pendingEnvironmentReplays.Count==1 && plugin.lookupCalls<=10,"late terminal remains bounded slow retry");
            plugin.ready.Add(1);Time.unscaledTime=20;plugin.DrainEnvironmentReplays(4);
            Check(plugin.pendingEnvironmentReplays.Count==0 && plugin.pendingEnvironmentReplayDeferredAt.Count==0,"late terminal applies and clears attribution");
            plugin.DeferEnvironmentReplay(2,Packet(2,EnvironmentMajor,EnvironmentBroken));plugin.myFloor++;Time.unscaledTime=21;plugin.DrainEnvironmentReplays(4);
            Check(plugin.environmentReplaysStale==1 && plugin.pendingEnvironmentReplayDeferredAt.Count==0,"floor stale clears attribution");
            Time.unscaledTime=0;plugin=new EtgMultiplayerPlugin();
            for(int id=1;id<=24;id++){plugin.pendingTableFlips[id]=Packet(id,1,1);plugin.EnvironmentTableFlipEpisodeStart(id);if(id>8)plugin.ready.Add(id);}
            for(int tick=0;tick<6;tick++){Time.unscaledTime=tick*.75f;plugin.DrainPendingTableFlips(4);}
            Check(plugin.pendingTableFlips.Count==8,"first eight misses cannot starve later tables");
            for(int tick=6;tick<30;tick++){Time.unscaledTime=tick*.75f;plugin.DrainPendingTableFlips(4);}
            Check(plugin.pendingTableFlips.Count==0 && plugin.tableFlipsGaveUp==8,"table retry cap reachable at actual cadence");
            plugin=new EtgMultiplayerPlugin();Time.unscaledTime=0;
            for(int id=1;id<=400;id++)plugin.environmentStates.Add(id,new EnvironmentState{id=id});
            plugin.receive=false;
            for(int frame=0;frame<1800;frame++)
            {
                Time.unscaledTime=frame/60f; if(frame==120)plugin.receive=true;
                int before=plugin.sends; plugin.TickEnvironmentConvergence();
                plugin.peak=Math.Max(plugin.peak,plugin.sends-before);
            }
            Check(plugin.peak<=8,"400 terminal states never burst past frame allowance");
            Check(plugin.received.Count==400,"drop initial two seconds then converge all");
            Check(plugin.sends<16000/3,"steady terminal send volume reduced");
            plugin.received.Clear();
            for(int frame=1800;frame<2160;frame++){Time.unscaledTime=frame/60f;plugin.TickEnvironmentConvergence();}
            Check(plugin.received.Count==400,"late receiver obtains unchanged states");
            plugin.capturedKickableId=400;
            plugin.received.Clear();
            plugin.environmentStates[1].revision++;plugin.environmentStates[1].lastPublished=-99;
            int beforeChange=plugin.sends;
            for(int frame=2160;frame<2227;frame++){Time.unscaledTime=frame/60f;plugin.TickEnvironmentConvergence();}
            Check(plugin.sends>beforeChange,"changed revision resumes convergence");
            Check(!plugin.received.Contains(400),"captured kickable break stays on dedicated channel");
            Console.WriteLine("ENVIRONMENT_SEND_2105 objects=400 duration=37.1s sends={0} peakPerFrame={1}",plugin.sends,plugin.peak);
            Console.WriteLine("ENVIRONMENT_WORK_2105 checks={0} failures=0 native=false",checks);
        }
    }
}
