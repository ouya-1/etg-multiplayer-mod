#requires -Version 7.0
# W14-04: exercise the real coordinator, host adapters, lifecycle opener and wire codec.
# -Baseline runs the identical cases on the pre-extraction terminal partial. No disk output.
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$coop = 'src/Gameplay/ItemsAndOther/Coop'
$terminal = "$coop/EtgMultiplayerTerminalCoordination.cs"
$restart = "$coop/EtgMultiplayerResultRestart.cs"
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Source($relative) { [IO.File]::ReadAllText((Join-Path $root $relative)) }
function Tree($text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function Only($nodes,$label) {
    $all = @($nodes)
    if ($all.Count -ne 1) { throw "Expected one $label, found $($all.Count)" }
    $all[0]
}
$domain = Read-Source $terminal
$hostMembers = ''
if ($Baseline) {
    $pin = 'af12e68697c68fd1a7972e2fa01c7e9df9ecf9db'
    $lines = git --no-pager --no-optional-locks --no-lazy-fetch -C $root show --no-textconv --no-ext-diff "$($pin):$terminal"
    if ($LASTEXITCODE) { throw "Cannot read terminal baseline $pin" }
    $domain = $lines -join [Environment]::NewLine
} else {
    $top = Only ((Tree $domain).Members.Members) 'terminal domain type'
    if ($top.Identifier.ValueText -cne 'TerminalVictoryCoordinator' -or $top.Modifiers.ToString() -cne 'internal sealed') {
        throw 'Terminal coordination must be a standalone sealed instance owner'
    }
    $plugin = Only ((Tree (Read-Source $restart)).Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }) 'restart host'
    $field = Only ($plugin.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'terminalReplaySettlement' }) 'per-plugin owner'
    if ($field.Modifiers.ToString() -cne 'private readonly' -or $field.Declaration.Type.ToString() -cne 'TerminalVictoryCoordinator' -or
        $field.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new TerminalVictoryCoordinator()') { throw 'Detached/shared terminal state' }
    # Existing menu Harmony hooks are not invoked by this fixture. Preserve all appended adapter bodies verbatim.
    $menu = 'InstallResultRestartHooks','PrepareMenuQuickRestart','ResultQuickRestartPrefix','ResultRestartLabelPostfix',
            'PauseRestartLabelPostfix','MenuQuickRestartOptions','MenuRestartOptionsTranspiler'
    $hostMembers = ($plugin.Members | Where-Object { $_.Identifier.ValueText -cnotin $menu } | ForEach-Object ToString) -join [Environment]::NewLine
}
$life = Tree (Read-Source 'src/Session/EtgMultiplayerLifecycle.cs')
$open = Only ($life.DescendantNodes() | Where-Object { $_.Kind() -eq 'MethodDeclaration' -and $_.Identifier.ValueText -ceq 'OpenClientPastVictoryPage' }) 'real page opener'
$protocol = Tree (Read-Source 'src/Networking/EtgMultiplayerProtocol.cs')
$wireType = Only ($protocol.DescendantNodes() | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'WireProtocol' }) 'wire constants'
$constants = foreach ($id in 'Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','Magic') {
    (Only ($wireType.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Variables.Identifier.ValueText -ccontains $id }) $id).ToString()
}
$product = (Read-Source 'src/Networking/EtgMultiplayerPastSceneWire.cs') + [Environment]::NewLine + $domain +
    [Environment]::NewLine + 'namespace EtgMultiplayer { static class WireProtocol {' + ($constants -join [Environment]::NewLine) +
    '} public partial class EtgMultiplayerPlugin {' + $hostMembers + [Environment]::NewLine + $open.ToString() + '} }'
$fixture = @'
namespace UnityEngine {
    public static class Time {
        internal static float now;
        internal static int reads;
        internal static bool forbidden;
        public static float unscaledTime { get { if (forbidden) throw new Exception("eager clock read"); reads++; return now; } }
    }
}
namespace EtgMultiplayer {
    using UnityEngine;
    class PlayerController {
        internal string name; internal List<string> log;
        public void ClearInputOverride(string key) { log.Add(name + ":" + key); }
    }
    class CameraController {
        internal bool ManualControl;
        internal List<string> log;
        public void SetManualControl(bool manual, bool immediate) { if (manual || immediate) throw new Exception("camera args"); ManualControl=false; log.Add("camera:off"); }
        public void StartTrackingPlayer() { log.Add("camera:track"); }
    }
    class GameManager {
        internal static GameManager current;
        internal static int hasReads, instanceReads;
        public static bool HasInstance { get { hasReads++; return current!=null; } }
        public static GameManager Instance { get { instanceReads++; return current; } }
        public PlayerController[] AllPlayers;
        public CameraController MainCameraController;
    }
    class BossNativePresentationDriver {
        public enum Exit { Running, Completed, Aborted }
        public Exit Result;
    }
    public partial class EtgMultiplayerPlugin {
        class Replay {
            public bool Finished, NativeVictoryReached;
            public BossNativePresentationDriver Driver = new BossNativePresentationDriver();
        }
        class Slot {
            public Replay Current; public Action releasing; public int releases;
            public void ReleaseCurrent() { if(releasing!=null) releasing(); ++releases; Current=null; }
        }
        class Floor { public string scene; }
        class Display {
            public bool HasPacket; public int resets; public Action reset;
            public void ResetClientTerminal() { if(reset!=null) reset(); resets++; HasPacket=false; }
        }
        readonly Slot guideEndingLease = new Slot(), convictEndingLease = new Slot();
        bool rejectReplayRead, rejectConvictRead, rejectFloorRead;
        Replay guideEndingReplay { get { if(rejectReplayRead) throw new Exception("eager guide read"); return guideEndingLease.Current; } }
        Replay convictEndingReplay { get { if(rejectReplayRead || rejectConvictRead) throw new Exception("eager convict read"); return convictEndingLease.Current; } }
        Floor floor;
        Floor currentFloorDescriptor { get { if(rejectFloorRead) throw new Exception("eager floor read"); return floor; } }
        long guideEndingCompleted, convictEndingCompleted;
        readonly Display settlementDisplay = new Display();
        readonly Dictionary<uint,byte[][]> pastSceneControls = new Dictionary<uint,byte[][]>();
        bool IsClient = true, victorySettlementRequested, settlementFinalized, accept;
        int pages, applies, publishes;
        Action afterPast, page;
        readonly List<string> log = new List<string>();
        static int checks;
        static void Check(bool ok,string label) { if(!ok) throw new Exception(label); ++checks; }
        byte[][] PublishPastScene(PastSceneWire.Frame frame,bool control) {
            Check(control,"Outcome is a control");
            frame.Sequence=(uint)++publishes;
            pastSceneControls[frame.Id]=PastSceneWire.Encode(frame,WireProtocol.Revision);
            return new byte[0][]; // Deliberately distinct. The authoritative resend slot is pastSceneControls[4].
        }
        void ClearBossDeathView() { log.Add(clientEndingReplayAborted ? "boss!" : "boss"); }
        void ClearPastScene() { log.Add(clientEndingReplayAborted ? "past!" : "past"); if(afterPast!=null) afterPast(); }
        void LogBoth(string value) { Check(value=="Client Past ending did not start within 5s of authority; opening the victory page.","timeout diagnostic"); log.Add("timeout"); }
        void RequestVictorySettlement(byte reason,bool nativeVictoryPage) {
            Check(reason==2 && !nativeVictoryPage,"custom victory request");
            pages++; log.Add("page"); if(page!=null) page(); if(accept) victorySettlementRequested=true;
        }
        void ApplyReceivedSettlement() { ++applies; settlementFinalized=true; log.Add("apply"); }
        static Replay Make(int bits) {
            return new Replay { Finished=(bits&1)!=0, NativeVictoryReached=(bits&2)!=0,
                Driver=new BossNativePresentationDriver { Result=(bits&4)!=0 ? BossNativePresentationDriver.Exit.Completed : BossNativePresentationDriver.Exit.Running } };
        }
        static void HostPublication() {
            var a=new EtgMultiplayerPlugin {IsClient=false}; var b=new EtgMultiplayerPlugin {IsClient=false};
            Check(a.hostVictoryOutcomePackets==null && !a.clientVictoryPageOpening,"defaults");
            a.PublishHostVictoryOutcome(); var first=a.hostVictoryOutcomePackets;
            Check(object.ReferenceEquals(first,a.pastSceneControls[4]) && first.Length==1,"original packet array");
            Check(PastSceneWire.ValidPacket(first[0],WireProtocol.Revision),"real packet");
            var outcome=new PastSceneWire.Assembler().Accept(first[0]);
            Check(outcome.Kind==PastSceneWire.Outcome && outcome.Id==4 && outcome.Values.Length==6,"Outcome id=4");
            for(int i=0;i<6;i++) Check(outcome.Values[i]==(i==1||i==2?1f:0f),"Outcome value "+i);
            a.pastSceneControls[4]=null; a.PublishHostVictoryOutcome();
            Check(a.publishes==1 && object.ReferenceEquals(first,a.hostVictoryOutcomePackets),"duplicate cannot publish or replace");
            Check(b.hostVictoryOutcomePackets==null,"separate cache");
            b.PublishHostVictoryOutcome(); b.terminalReplaySettlement.AbortReplay(); b.terminalReplaySettlement.AcceptLifecyclePhase(2);
            var other=b.hostVictoryOutcomePackets;
            Check(!object.ReferenceEquals(other,first) && !a.clientEndingReplayAborted && a.terminalSettlementPhase==0,"two plugin states");
            a.terminalReplaySettlement.AcceptLifecyclePhase(1); a.terminalReplaySettlement.AbortReplay(); a.ResetTerminalCoordination();
            Check(!a.clientEndingReplayAborted && a.terminalSettlementPhase==0 && a.hostVictoryOutcomePackets==null && a.settlementDisplay.resets==0,"host reset");
            Check(b.clientEndingReplayAborted && b.terminalSettlementPhase==2 && object.ReferenceEquals(other,b.hostVictoryOutcomePackets),"other reset isolation");
            a.PublishHostVictoryOutcome(); Check(a.publishes==2 && !object.ReferenceEquals(first,a.hostVictoryOutcomePackets),"new publish after reset");
        }
        static void ReplayGates() {
            foreach(bool client in new[]{false,true}) foreach(string scene in new[]{null,"base","fs_guide","fs_convict"})
            for(int leases=0;leases<4;leases++) {
                var p=new EtgMultiplayerPlugin {IsClient=client, floor=scene==null?null:new Floor{scene=scene}};
                if((leases&1)!=0) p.guideEndingLease.Current=Make(0);
                if((leases&2)!=0) p.convictEndingLease.Current=Make(7);
                p.rejectFloorRead=!client || leases!=0; p.rejectReplayRead=!client;
                Check(p.ClientEndingReplayRequired==(client && (leases!=0 || scene=="fs_guide" || scene=="fs_convict")),"required role/scene/live lease");
                p.terminalReplaySettlement.AbortReplay(); p.rejectReplayRead=true; p.rejectFloorRead=true;
                Check(!p.ClientEndingReplayRequired,"abort short circuit");
            }
            for(int bits=0;bits<8;bits++) {
                var p=new EtgMultiplayerPlugin(); p.convictEndingLease.Current=Make(bits);
                Check(p.ClientEndingReplayReady==(bits==7),"convict readiness");
                p.guideEndingLease.Current=Make(bits); p.convictEndingLease.Current=Make(7); p.rejectConvictRead=true;
                Check(p.ClientEndingReplayReady==(bits==7),"guide wins even when not ready");
            }
            var guarded=new EtgMultiplayerPlugin(); var pending=Make(1); pending.Driver=null;
            guarded.convictEndingLease.Current=pending; Check(!guarded.ClientEndingReplayReady,"convict reads driver only after native victory");
            guarded.guideEndingLease.Current=pending; pending.Finished=false; pending.NativeVictoryReached=true;
            Check(!guarded.ClientEndingReplayReady,"guide reads driver only when finished");
            var aborted=Make(7); aborted.Driver.Result=BossNativePresentationDriver.Exit.Aborted;
            guarded.guideEndingLease.Current=aborted; guarded.convictEndingLease.Current=aborted;
            Check(!guarded.ClientEndingReplayReady,"aborted guide driver"); guarded.guideEndingLease.Current=null;
            Check(!guarded.ClientEndingReplayReady,"aborted convict driver");
            Check(!new EtgMultiplayerPlugin().ClientEndingReplayReady,"empty not ready");
        }
        static void Timeout() {
            Time.now=10f; Time.reads=0; GameManager.hasReads=GameManager.instanceReads=0; GameManager.current=null;
            var p=new EtgMultiplayerPlugin {floor=new Floor{scene="fs_guide"},accept=true};
            p.rejectReplayRead=true; p.TickTerminalCoordination();
            Check(Time.reads==0 && GameManager.hasReads==0 && p.pages==0,"tick without authority");
            p.rejectReplayRead=false; p.ReceiveHostVictoryOutcome();
            Check(Time.reads==2 && p.pages==0 && !p.clientEndingReplayAborted,"first authority uses unscaled clock");
            Time.now=14.99f; p.ReceiveHostVictoryOutcome();
            Check(Time.reads==3 && GameManager.hasReads==0 && p.pages==0,"duplicate neither extends deadline nor reads manager early");
            Time.now=15; p.TickTerminalCoordination();
            Check(GameManager.hasReads==1 && GameManager.instanceReads==0 && !p.clientEndingReplayAborted && p.pages==0,"deadline but no manager");
            p.guideEndingLease.Current=Make(3); p.convictEndingLease.Current=Make(7);
            Time.now=90; Time.forbidden=true; p.ReceiveHostVictoryOutcome();
            p.guideEndingLease.Current=null; p.convictEndingLease.Current=Make(3); p.TickTerminalCoordination(); Time.forbidden=false;
            Check(p.pages==0 && !p.clientEndingReplayAborted && GameManager.hasReads==1,"late started but unfinished replay never times out");
            p.convictEndingLease.Current=null; // Still overdue: the missing object may now time out.
            GameManager.current=new GameManager();
            var actual=new GameManager {
                AllPlayers=new[]{new PlayerController {name="a",log=p.log},null,new PlayerController {name="b",log=p.log}},
                MainCameraController=new CameraController {ManualControl=true,log=p.log}
            };
            p.afterPast=delegate {GameManager.current=actual;}; p.settlementDisplay.HasPacket=true;
            p.TickTerminalCoordination();
            string trace=string.Join("|",p.log.ToArray());
            Check(trace=="boss!|past!|a:past|a:time tube|b:past|b:time tube|camera:off|camera:track|timeout|past!|boss!|page|apply","cleanup/order after abort: "+trace);
            Check(p.clientEndingReplayAborted && p.pages==1 && p.applies==1 && GameManager.instanceReads==1,"real opener after cleanup");
            p.TickTerminalCoordination(); Check(p.pages==1 && p.applies==1,"finalized packet not reapplied");
            foreach(bool camera in new[]{false,true}) {
                var q=new EtgMultiplayerPlugin {floor=new Floor{scene="fs_convict"},accept=true};
                GameManager.current=new GameManager { MainCameraController=camera?new CameraController {ManualControl=false,log=q.log}:null };
                float start=Time.now+1f; Time.now=start; q.ReceiveHostVictoryOutcome(); Time.now=start+5f; q.TickTerminalCoordination();
                Check(string.Join("|",q.log.ToArray())=="boss!|past!|timeout|past!|boss!|page","null players or nonmanual/null camera");
            }
        }
        static void PageAndSettlement() {
            var p=new EtgMultiplayerPlugin(); p.guideEndingLease.Current=Make(7); p.convictEndingLease.Current=Make(0);
            p.settlementDisplay.HasPacket=true; p.rejectFloorRead=true;
            p.page=delegate {Check(p.guideEndingCompleted==0 && p.convictEndingCompleted==0 && p.guideEndingLease.Current!=null && p.convictEndingLease.Current!=null,"page runs before releasing live leases");};
            p.ReceiveHostVictoryOutcome();
            Check(p.pages==1 && p.applies==0 && p.guideEndingLease.releases==0 && p.convictEndingLease.releases==0,"refused page keeps both leases and packet");
            p.guideEndingLease.releasing=delegate {Check(p.guideEndingCompleted==1 && p.convictEndingCompleted==0,"guide increments before releasing");};
            p.convictEndingLease.releasing=delegate {Check(p.convictEndingCompleted==1 && p.guideEndingLease.Current==null,"convict follows guide");};
            p.accept=true; p.TickTerminalCoordination(); p.TickTerminalCoordination();
            Check(p.pages==2 && p.applies==1 && p.guideEndingLease.releases==1 && p.convictEndingLease.releases==1,"accepted once, same packet not reapplied");
            var q=new EtgMultiplayerPlugin {accept=true}; q.guideEndingLease.Current=Make(7);
            q.page=delegate { q.guideEndingLease.Current=null; q.convictEndingLease.Current=Make(7); }; q.ReceiveHostVictoryOutcome();
            Check(q.guideEndingCompleted==0 && q.convictEndingCompleted==1,"read live slots after a synchronous page callback");
            foreach(bool packet in new[]{false,true}) foreach(bool final in new[]{false,true}) {
                var r=new EtgMultiplayerPlugin {victorySettlementRequested=true,settlementFinalized=final,rejectReplayRead=true,rejectFloorRead=true};
                r.guideEndingLease.Current=Make(0); r.settlementDisplay.HasPacket=packet;
                r.ReceiveHostVictoryOutcome(); Check(r.pages==0 && r.guideEndingLease.Current!=null && r.applies==(packet&&!final?1:0),"already requested / packet / finalized");
            }
            var host=new EtgMultiplayerPlugin {IsClient=false,rejectReplayRead=true,rejectFloorRead=true};
            host.settlementDisplay.HasPacket=true; host.ReceiveHostVictoryOutcome(); host.TickTerminalCoordination();
            Check(host.pages==0 && host.applies==0,"non-client never opens or applies");
        }
        // The page-opening latch has no live writer in this revision. Seed only that dormant bit
        // to check its reset, and read the raw deadline so a missing zero cannot hide behind the next receipt.
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        float StoredDeadline() {
            var old=GetType().GetField("clientEndingStartDeadline",hidden);
            return old!=null ? (float)old.GetValue(this) : (float)terminalReplaySettlement.GetType().GetField("clientEndingStartDeadline",hidden).GetValue(terminalReplaySettlement);
        }
        void SeedPageOpening() {
            var old=GetType().GetField("clientVictoryPageOpening",hidden);
            if(old!=null) old.SetValue(this,true);
            else terminalReplaySettlement.GetType().GetProperty("PageOpening",hidden).SetValue(terminalReplaySettlement,true,null);
        }
        static void ClientReset() {
            var a=new EtgMultiplayerPlugin {floor=new Floor{scene="fs_guide"},accept=true};
            var b=new EtgMultiplayerPlugin {floor=new Floor{scene="fs_convict"},accept=true};
            Time.now=10; a.ReceiveHostVictoryOutcome(); Time.now=12; b.ReceiveHostVictoryOutcome();
            a.SeedPageOpening(); b.SeedPageOpening();
            Check(a.clientVictoryPageOpening && b.clientVictoryPageOpening && a.StoredDeadline()==15 && b.StoredDeadline()==17,"non-default independent reset inputs");
            a.PublishHostVictoryOutcome(); a.terminalReplaySettlement.AbortReplay(); a.terminalReplaySettlement.AcceptLifecyclePhase(2);
            a.settlementDisplay.reset=delegate {Check(!a.clientEndingReplayAborted && a.terminalSettlementPhase==0 && a.hostVictoryOutcomePackets==null && !a.clientVictoryPageOpening && a.StoredDeadline()==0,"reset completed before display reset");};
            a.ResetTerminalCoordination();
            Check(b.StoredDeadline()==17 && b.clientVictoryPageOpening,"other instance keeps deadline and latch");
            GameManager.current=new GameManager(); Time.now=17;
            a.TickTerminalCoordination(); b.TickTerminalCoordination();
            Check(a.pages==0 && a.settlementDisplay.resets==1 && b.pages==1 && b.clientEndingReplayAborted && b.settlementDisplay.resets==0,"reset removes only this instance's authority");
            Time.now=40; a.ReceiveHostVictoryOutcome(); Time.now=44.99f; a.TickTerminalCoordination(); Check(a.pages==0,"fresh deadline after reset");
            Time.now=45; a.TickTerminalCoordination(); Check(a.pages==1 && a.clientEndingReplayAborted,"new deadline boundary");
        }
        public static int RunTerminalTests() {
            checks=0; HostPublication(); ReplayGates(); Timeout(); PageAndSettlement(); ClientReset(); return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ($product + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::RunTerminalTests()
"PASS T3-P3-W14-04 checks=$checks mode=$(if ($Baseline) {'baseline'} else {'candidate'}) C#5/in-memory; Unity/network not run"
