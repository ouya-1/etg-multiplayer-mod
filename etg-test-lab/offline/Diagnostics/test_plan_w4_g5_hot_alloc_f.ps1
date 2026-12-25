#requires -Version 7.0
$ErrorActionPreference='Stop'
$sourceDir = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
function Slice($file,$begin,$end) {
    $source=Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$file.cs")
    $i=$source.IndexOf($begin,[StringComparison]::Ordinal)
    if($i -lt 0){throw $begin}
    $j=$source.IndexOf($end,$i,[StringComparison]::Ordinal)
    if($j -lt 0){throw $end}
    $source.Substring($i,$j-$i)
}
$zone=Slice ChallengeConsumers 'private sealed class ZoneScratch' 'public static void RoomChallengeZoneStartPostfix'
$rooms=Slice ChallengeRooms 'private static readonly PlayerController[] EmptyRoomSubscribers' 'private void SetLocalRoomChallenge'
$segments=Slice Companions 'if (baby.Segments != null)' '            if (proxy.kind == CompanionKindActor)'
$code=@"
using System;
using System.Collections.Generic;
public class HotF {
    struct Vector2 {
        public float x,y;
        public Vector2 XY(){return this;}
        public static float Distance(Vector2 a,Vector2 b){return Math.Abs(a.x-b.x);}
    }
    class PlayerController {}
    class Transform { public Vector2 position; }
    class Model {
        public Transform transform=new Transform();
        public Transform[] babySegments;
        public float[] babySegmentDistances;
        public List<Transform> Segments=new List<Transform>();
    }
    class ChallengeRoomGroup {
        public Vector2[] ZonePositions=new Vector2[0];
        public bool[] ZoneOccupied=new bool[0];
        public ZoneScratch PendingZone;
        public PlayerController[] LastSubscribers=EmptyRoomSubscribers;
    }
    $zone
    $rooms
    static void Copy(Model proxy,Model baby,Model go) {
        if (baby!=null) {
            $segments
    }
    static void Check(bool ok){if(!ok)throw new Exception("parity or reuse");}
    ChallengeRoomGroup g=new ChallengeRoomGroup();
    Model m=new Model();
    PlayerController one=new PlayerController(),two=new PlayerController();
    List<PlayerController> local=new List<PlayerController>();
    PlayerController[] snapshot;
    void Tick(bool baseline,int tick) {
        ZoneScratch z=baseline?null:TakeZoneScratch(g);
        List<Vector2> p=baseline?new List<Vector2>():z.Positions;
        List<bool> o=baseline?new List<bool>():z.Occupied;
        for(int i=0;i<4;i++){
            p.Add(new Vector2{x=tick,y=i});
            o.Add((tick+i)%2==0);
        }
        if(baseline){
            g.ZonePositions=p.ToArray(); g.ZoneOccupied=o.ToArray();
            m.babySegments=m.Segments.ToArray();
            m.babySegmentDistances=new float[m.Segments.Count];
            float prev=0;
            for(int i=0;i<m.Segments.Count;i++){
                if(m.Segments[i]==null)continue;
                float cur=m.Segments[i].position.x;
                float d=Math.Abs(prev-cur);
                m.babySegmentDistances[i]=d>0.05f?d:0.35f;
                prev=cur;
            }
        } else {PublishZoneSample(g,z);Copy(m,m,m);}
        List<PlayerController> l=baseline?new List<PlayerController>():local;
        l.Add(one);l.Add(two);
        snapshot=baseline?l.ToArray():RoomSubscriberSnapshot(g,l);
        l.Clear();
    }
    long Measure(bool baseline){
        Tick(baseline,1);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)Tick(baseline,i);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public void Run(){
        ZoneScratch outer=TakeZoneScratch(g);
        outer.Positions.Add(new Vector2{x=8});outer.Occupied.Add(true);
        ZoneScratch inner=TakeZoneScratch(g);
        Check(inner!=outer);PublishZoneSample(g,inner);
        PublishZoneSample(g,outer);
        Check(g.ZonePositions.Length==1&&g.ZonePositions[0].x==8&&g.ZoneOccupied[0]);
        PublishZoneSample(g,TakeZoneScratch(g));
        Check(g.ZonePositions.Length==0&&g.ZoneOccupied.Length==0);
        local.Add(one);var old=RoomSubscriberSnapshot(g,local);
        local[0]=two;var changed=RoomSubscriberSnapshot(g,local);
        Check(old[0]==one&&changed[0]==two&&changed==RoomSubscriberSnapshot(g,local));
        local.Clear();Check(RoomSubscriberSnapshot(g,local).Length==0);
        var seg=new Transform{position=new Vector2{x=3}};
        m.Segments.Add(seg);Copy(m,m,m);
        var first=m.babySegments;var distances=m.babySegmentDistances;
        m.Segments[0]=null;Copy(m,m,m);
        Check(first==m.babySegments&&first[0]==null&&distances==m.babySegmentDistances&&distances[0]==0);
        m.Segments.Clear();Copy(m,m,m);
        Check(m.babySegments.Length==0&&m.babySegmentDistances.Length==0);
        m.Segments.Add(seg);m.Segments.Add(null);m.Segments.Add(seg);
        Tick(true,42);
        var positions=g.ZonePositions;var flags=g.ZoneOccupied;
        var expected=m.babySegments;var ds=m.babySegmentDistances;var players=snapshot;
        Tick(false,42);
        Check(positions==g.ZonePositions&&flags==g.ZoneOccupied&&expected==m.babySegments&&ds==m.babySegmentDistances);
        Check(players[0]==snapshot[0]&&players[1]==snapshot[1]);
        for(int i=0;i<4;i++)Check(positions[i].x==42&&positions[i].y==i&&flags[i]==(i%2==0));
        Check(ds[0]==3&&ds[1]==0&&ds[2]==0.35f&&expected[0]==seg&&expected[1]==null&&expected[2]==seg);
        Tick(false,43);
        Check(positions==g.ZonePositions && flags==g.ZoneOccupied);
        for(int index=0;index<4;index++)
            Check(g.ZonePositions[index].x==43 && g.ZonePositions[index].y==index && g.ZoneOccupied[index]==(index%2!=0));
        PublishZoneSample(g,TakeZoneScratch(g));
        Check(g.ZonePositions.Length==0 && g.ZoneOccupied.Length==0);
        long before=Measure(true),after=Measure(false);
        Check(before>after&&after==0);
        Console.WriteLine("PASS 10000 modeled ticks (zone + activation + settings), bytes before={0} after={1}",before,after);
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[HotF]::new().Run()
