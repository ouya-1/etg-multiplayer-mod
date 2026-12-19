#requires -Version 7
# Compile the whole live core and wire with the real Environment adapters, at their production namespace.
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Unit($path) {
    $src = [IO.File]::ReadAllText((Join-Path $root $path))
    $tree = [CSharpSyntaxTree]::ParseText($src,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
    $tree.GetRoot()
}
$core = Unit 'src/World/EtgMultiplayerNpcTutorial.cs'
$envType = (Unit 'src/World/EtgMultiplayerEnvironment.cs').Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
$wire = Unit 'src/Networking/EtgMultiplayerNpcTutorialWire.cs'
$ns = $core.Members[0]
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $ns.Members[0].Identifier.ValueText -cne 'TutorialKnightKillReplay' -or
    $ns.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'standalone tutorial replay owner' }
$names = 'NpcTutorialBinding NpcTutorialTailState npcTutorialTail TutorialRoomKey TutorialIsClient CaptureNpcTutorialKill HandleNpcTutorialKill TickNpcTutorial ClearNpcTutorial'
$projected = foreach ($n in $names.Split(' ')) {
    $m = @($envType.Members.Where({$_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n}))
    if ($m.Count -ne 1) { throw "Environment adapter: $n" }; $m[0].ToString()
}
$source = ($core.Usings.ToString() + [char]10 + $wire.Usings[1].ToString() + [char]10 + $ns.ToString() +
    [char]10 + $wire.Members[0].ToString()) + @'

namespace UnityEngine { internal static class Time { internal static float unscaledTime; } }
namespace HutongGames.PlayMaker { }
namespace Dungeonator {
    internal class RoomHandler { internal RoomHandler area { get {return this;} } internal IntVector2 basePosition; }
}
internal struct IntVector2 {
    internal int x, y; internal IntVector2(int x,int y) { this.x=x; this.y=y; }
}
internal class GameManager { internal static GameManager Instance=new GameManager(); internal bool InTutorial=true; }
internal class AIActor { internal RoomHandler ParentRoom; }
internal class HealthHaver { internal AIActor aiActor; internal int GetInstanceID(){return 47;} }
internal class TalkDoerLite {
    internal string name; internal RoomHandler ParentRoom; internal AIActor HostileObject; internal PlayMakerFSM[] machines;
    internal T[] GetComponents<T>() { return (T[])(object)machines; }
}
internal class PlayMakerFSM { internal string FsmName; internal TestFsm Fsm = new TestFsm(); }
internal class TestFsm {
    internal bool Started, Active; internal TestFsm ActiveState; internal string Name; internal int kills;
    internal void Event(string name) { if(name!="enemyKilled") throw new Exception(name); kills++; }
}
internal static class StaticReferenceManager { internal static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>(); }
namespace EtgMultiplayer {
    internal static class WireProtocol {internal const uint Magic=0x89abcdef;}
    public partial class EtgMultiplayerPlugin {
        bool sessionStarted = true, IsClient;
        const byte ProtocolRevision=255;
        static int NetworkRoomKey(IntVector2 p){return p.x*100+p.y;}
        byte[] sent; int sends; bool BroadcastWorldPacket(byte[] p){sent=p; sends++; return true;}
'@ + [char]10 + ($projected -join [char]10) + @'

        static int count;
        static void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); count++; }
        void Receive(uint seq){HandleNpcTutorialKill(NpcTutorialWire.Write(new NpcTutorialKill{Sequence=seq, RoomX=3, RoomY=2},255));}
        public static int Run() {
            var p=new EtgMultiplayerPlugin(); var s=p.npcTutorialTail; var room=new RoomHandler{basePosition=new IntVector2(3,2)};
            var actor=new AIActor{ParentRoom=room}; var h=new HealthHaver{aiActor=actor};
            var m=new PlayMakerFSM{FsmName="Tutorial Knight 003 pits"}; var wrong=new PlayMakerFSM{FsmName="Other"};
            var npc=new TalkDoerLite{name="NPC_Tutorial_Knight_007_boss(Clone)",ParentRoom=room,HostileObject=actor,machines=new[]{wrong,m}};
            StaticReferenceManager.AllNpcs.Add(npc);
            p.sessionStarted=false; p.CaptureNpcTutorialKill(h); Check(p.sends==0 && s.npcTutorialFinalized.Count==0,"offline capture");
            p.sessionStarted=true; p.IsClient=true; p.CaptureNpcTutorialKill(h); Check(p.sends==0 && s.npcTutorialFinalized.Count==0,"client capture");
            p.IsClient=false; p.CaptureNpcTutorialKill(h); p.CaptureNpcTutorialKill(h);
            Check(p.sends==1 && p.sent.Length==20 && p.sent[4]==0x6d && p.sent[7]==255 && s.npcTutorialSequence==1,"one host packet");
            NpcTutorialKill value; Check(NpcTutorialWire.TryRead(p.sent,255,out value) && value.RoomX==3 && value.RoomY==2 && value.Sequence==1,"wire data");
            p.Receive(8); Check(s.npcTutorialPending.Count==0,"host ignores inbound");
            p.IsClient=true; p.Receive(0); Check(s.npcTutorialPending.Count==0,"wire drops zero");
            p.Receive(uint.MaxValue-1); p.Receive(uint.MaxValue); p.Receive(1); p.Receive(uint.MaxValue); p.Receive(1);
            Check(s.npcTutorialPending.Count==1 && s.npcTutorialPending[302].Sequence==1,"pending before bind: wrap, stale, duplicate");
            m.Fsm.Started=m.Fsm.Active=true; m.Fsm.ActiveState=m.Fsm; m.Fsm.Name="Other";
            Time.unscaledTime=8; p.TickNpcTutorial();
            Check(ReferenceEquals(s.npcTutorialBindings[302].Machine,m) && m.Fsm.kills==0 && s.npcTutorialPending.Count==1,"bind matching FSM leaves pending outside Wait For Fight End");
            m.Fsm.Name="Wait For Fight End"; Time.unscaledTime=8.999f; p.TickNpcTutorial();
            Check(s.npcTutorialScanAt==9 && m.Fsm.kills==0 && s.npcTutorialPending.Count==1,"no early rescan");
            Time.unscaledTime=9; p.TickNpcTutorial();
            Check(s.npcTutorialBindings[302].AppliedSequence==1 && m.Fsm.kills==1 && s.npcTutorialPending.Count==0,"one-second retry applies before removing");
            p.Receive(1); p.Receive(uint.MaxValue); Check(m.Fsm.kills==1,"bound duplicate and stale");
            s.npcTutorialBindings[302].AppliedSequence=uint.MaxValue; p.Receive(1); Check(m.Fsm.kills==2 && s.npcTutorialBindings[302].AppliedSequence==1,"bound wraparound");
            p.Receive(2); Check(m.Fsm.kills==3 && s.npcTutorialBindings[302].AppliedSequence==2,"newer sequence");
            Check(s.GetType().FullName=="EtgMultiplayer.EtgMultiplayerPlugin+NpcTutorialTailState","census identity");
            var flags=System.Reflection.BindingFlags.DeclaredOnly|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            foreach(string n in new[]{"npcTutorialBindings","npcTutorialPending","npcTutorialFinalized"}) Check(s.GetType().GetField(n,flags)!=null,"declared collection "+n);
            p.ClearNpcTutorial(); Check(s.npcTutorialSequence==0 && s.npcTutorialScanAt==0 && s.npcTutorialPending.Count+s.npcTutorialBindings.Count+s.npcTutorialFinalized.Count==0,"session clear");
            return count;
        }
    }
}
'@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/warn:0'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"W11-03 PASS: $count checks; actual replay, wire and Environment adapters; C# 5 in-memory; 0x6D/20 B; native=false"
