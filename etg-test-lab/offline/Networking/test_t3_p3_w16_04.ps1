#requires -Version 7.0
# #3015. Compile the real room, adapters, admission predicate and signal routing.
# Native UI, transport and session teardown are observation boundaries, not live services.
param([switch]$CompareBaseline)
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $root src
$team = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerTeamEntry.cs'
$cultist = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCultistSelection.cs'
$base = '6264553faa31b79068d6c4a5274fdc3d30db4887'
$lf = [char]10
function Unit([string]$path) { [IO.File]::ReadAllText((Join-Path $src $path)) }
function OldUnit([string]$path) {
    $lines = git --no-optional-locks -C $root cat-file blob ($base + ':src/' + $path)
    if ($LASTEXITCODE) { throw "Missing local W16 baseline: $path" }
    $lines -join $lf
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$options)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join '; ') }
    $tree.GetRoot()
}
function TypeNode($unit,[string]$name) {
    $hits = @($unit.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "Expected one top-level $name" }
    $hits[0]
}
function Member($type,[string]$name) {
    $hits = @($type.Members | Where-Object {
        ($_.Identifier.ValueText -ceq $name -and !$_.ExplicitInterfaceSpecifier) -or $name -cin @($_.Declaration.Variables.Identifier.ValueText)
    })
    if ($hits.Count -ne 1) { throw "Expected one $($type.Identifier).$name, found $($hits.Count)" }
    $hits[0]
}
$roomText = Unit $team
$roomUnit = Parse $roomText
$flow = TypeNode $roomUnit 'TeamRoomEntryFlow'
if ($roomUnit.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $roomUnit.Members[0].Members.Count -ne 1 -or
    $flow.Modifiers.ToString() -cne 'internal static' -or @($flow.Members | Where-Object {
        $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        @($_.ParameterList.Parameters | Where-Object { $_.Type.ToString() -ceq 'EtgMultiplayerPlugin' }).Count
    }).Count) { throw 'Flow must be a stateless namespace-level service without a plugin parameter' }
$cult = Parse (Unit $cultist)
$plugin = TypeNode $cult 'EtgMultiplayerPlugin'
$port = Member $plugin 'TeamRoomPort'
$liveFields = @($port.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch '\bconst\b'
})
if ($liveFields.Count -ne 1 -or $liveFields[0].ToString() -cne 'private readonly EtgMultiplayerPlugin owner;' -or
    @($port.Members | Where-Object { $_.Type -and $_.Type.ToString() -cin 'EtgMultiplayerPlugin','FoyerTeamEntryStateCore','FoyerLobbyMembershipCore','SteamNoticeCore' }).Count) {
    throw 'Room port exposes mutable room/plugin state'
}
$names = ('coopSignals CoopSignalPort SendCoopPing SendCoopPhrase CoopSignalFloor TryGetCoopPing TryGetCoopPhrase ' +
    'HandleCoopSignal HandleCoopSignalUplink teamEntry teamEntryCommitted teamLeaveConfirmUntil teamRoomJoined teamOwnSlot ' +
    'clientTeamEntryGranted TeamRoomOpen TeamRoomEntries TickTeamRoom ShowTeamRoom TeamHostDisconnected TeamRoomNoticeText ' +
    'StartTeamCharacterSelection LeaveTeamRoom ClearPendingSteamJoin LeaveNetworkSession CloseTeamRoom').Split(' ')
$glue = @($port.ToString(); foreach ($name in $names) { (Member $plugin $name).ToString() }) -join $lf
foreach ($field in 'coopSignals','teamEntry') {
    if ((Member $plugin $field).Modifiers.ToString() -cne 'private readonly') { throw "Lost per-instance $field" }
}
function Wrap([string]$ns,[string]$source) { "namespace $ns {" + $lf + $source + $lf + '}' }
function PluginPart([string]$body) {
    "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" +
        $lf + $body + $lf + '} }'
}
$foyer = TypeNode (Parse (Unit 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobby.cs')) 'EtgMultiplayerPlugin'
$runtime = @((Parse (Unit 'Runtime/EtgMultiplayerMod.cs')).Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Modifiers.ToString() -ceq 'public sealed partial' })
if ($runtime.Count -ne 1) { throw 'Expected one main runtime plugin declaration' }
$runtime = $runtime[0]
$session = TypeNode (Parse (Unit 'Session/EtgMultiplayerSession.cs')) 'EtgMultiplayerPlugin'
$menu = TypeNode (Parse (Unit 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs')) 'EtgMultiplayerPlugin'
$identity = TypeNode (Parse (Unit 'Session/EtgMultiplayerIdentity.cs')) 'ParticipantIdentityFlow'
# Project the unchanged permission byte and the two real client guards, not a reimplementation.
$txGrant = @((Member $identity 'BuildSlotAssignment').Body.Statements | Where-Object {
    $_.ToString().StartsWith('packet[44] =',[StringComparison]::Ordinal)
})
$rxGrant = @($session.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Statement.ToString().StartsWith('sessionAdmission.ObserveTeamEntryGrant(')
})
$uiGrant = @((Member $menu 'TickNativeNetworkMenu').Body.Statements | Where-Object {
    $_.Condition -and $_.Condition.ToString().Contains('clientTeamEntryGranted')
})
if ($txGrant.Count -ne 1 -or $rxGrant.Count -ne 1 -or $uiGrant.Count -ne 1) { throw 'Cannot project the grant wire/UI path' }
$board = TypeNode (Parse (Unit 'Session/EtgMultiplayerLobbyPanel.cs')) 'LobbyBoardEntry'
$origin = TypeNode (Parse (Unit 'Networking/EtgMultiplayerHybridTransport.cs')) 'PeerTransportOrigin'
$predicate = @(
    foreach ($name in 'ConnectedLobbyMembers','ConnectedLobbySteamOriginMask','LobbyAdmissionsClear','LobbyReconnectHoldSeconds',
        'lobbyEpoch','lobbyMembers','lastPublishedLobbyHoldMask','lobbyHostLostAt','lobbyNameAt') { (Member $foyer $name).ToString() }
    foreach ($name in 'MaxPeers','MsgLeaveSession','NativeLeaveSendCount') { (Member $runtime $name).ToString() }
    (Member $session 'PeerTimeout').ToString()
) -join $lf
$protocol = Unit 'Networking/EtgMultiplayerProtocol.cs'
$cut = $protocol.IndexOf('    public sealed class RemotePoseGate',[StringComparison]::Ordinal)
if ($cut -lt 0) { throw 'Missing protocol boundary' }
$protocol = $protocol.Substring(0,$cut) + '}'
$shared = @(
    $protocol
    ('namespace EtgMultiplayer { ' + $board.ToString() + $lf + $origin.ToString() + ' }')
    (PluginPart $predicate)
    foreach ($p in 'Gameplay/ItemsAndOther/Coop/CoopSignalState.cs','Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopSignals.cs',
        'Gameplay/ItemsAndOther/Coop/EtgMultiplayerFoyerTeamEntryStateCore.cs',
        'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobbyMembershipCore.cs',
        'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobbyNavigationCore.cs',
        'Gameplay/ItemsAndOther/UI/EtgMultiplayerNetworkMenuJoinViewCore.cs','Networking/EtgMultiplayerSteamNoticeCore.cs',
        'Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs','Session/EtgMultiplayerRosterAnnouncementLedgerCore.cs') { Unit $p }
)
$engine = @'
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
    public static class Mathf {
        public static float Max(float a,float b){return System.Math.Max(a,b);}
        public static int CeilToInt(float n){return (int)System.Math.Ceiling(n);}
    }
    public static class Object {
        public static object Found; public static int Finds;
        public static T FindObjectOfType<T>() where T:class { Finds++;return Found as T; }
    }
}
'@
$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
    public struct PeerHandle { internal int Id; }
    class MainMenuFoyerController {} class dfButton {}
    class Panel { internal bool IsVisible; } class Label { internal string Text; }
    static class dfGUIManager {
        internal static Panel Modal; internal static int Pushes;
        internal static bool ModalStackContainsControl(Panel p) {return Modal==p;}
        internal static void PushModal(Panel p) { Modal=p;Pushes++; }
    }
    static class Foyer { internal static bool DoMainMenu=true; }
    class GameManager {
        internal static bool HasInstance=true; internal static GameManager Instance=new GameManager();
        internal bool IsLoadingLevel;
    }
    enum TransportKind { Lan,Steam } enum SteamLobbyPhase { Ready,Suspended,Reconnecting }
    enum LinkState { Connecting,Connected } class SteamRoom { internal SteamLobbyPhase Phase; }
    class ErrorSink { internal string Last; internal void SetLinkError(string s){Last=s;} }

    public partial class EtgMultiplayerPlugin {
        internal sealed class Peer {
            internal int assignedSlot; internal uint originBinding; internal bool contentVerified,recoveryRequired;
            internal float lastRx; internal bool hasPos; internal ushort floor; internal PeerHandle handle;
        }
        private readonly FoyerLobbyMembershipCore lobbyMembership=new FoyerLobbyMembershipCore();
        private readonly FoyerLobbyNavigationCore foyerLobbySelection=new FoyerLobbyNavigationCore();
        private readonly NetworkMenuJoinViewCore networkMenuJoinView=new NetworkMenuJoinViewCore();
        private readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();
        private readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
        private readonly SteamNoticeCore steamNoticeCore=new SteamNoticeCore();
        private readonly ErrorSink connectionState=new ErrorSink();
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly Dictionary<int,bool> lobbyHolds=new Dictionary<int,bool>();
        private readonly HashSet<int> steamHandles=new HashSet<int>();
        private readonly Dictionary<int,string> lobbyNames=new Dictionary<int,string>();
        private readonly List<string> log=new List<string>();
        private byte lobbyHoldMask,lobbySteamOriginMask,mySlot;
        private uint lobbyRetiredEpoch,sessionEpoch=17,localOriginBinding=100,currentEnvelopeBinding;
        private readonly Guid wireSessionId=new Guid("2cd400c1-58aa-4232-b76a-7c7c796a35d9");
        private int myFloor=7,hostFloorCounter=7,currentFloorDescriptor=7;
        private bool hosting,IsClient,sessionStarted,localSessionLeftNatively,SteamHasLobby,UsesUdpTransport;
        private bool hostFloorLoading,ClientRecoveryBlocked,HasManualPeer,steamHost;
        private float lobbyBroadcastAt; private string steamError="",localPlayerName="Local";
        private LinkState link=LinkState.Connected; private TransportKind activeTransportKind;
        private SteamRoom steamLobby; private LobbyBoardEntry[] steamBoard;
        private PeerHandle manualPeer; private WireEnvelope lastEnvelope;
        private MainMenuFoyerController networkMainMenu { get{return networkMenuJoinView.MainMenu;} }
        private Panel networkMenu; private Label networkMenuStatus=new Label();
        private enum NetworkMenuView { Choose,Steam }
        private NetworkMenuView view;
        private NetworkMenuView networkMenuView {get{return view;}}
        private bool pendingRuleEditMenu;
        private byte[] deliveredGrant;
        private void ReceiveGrant(byte[] data){ /*RX_NODES*/ }
        private void PollClientSelection(){ /*MENU_NODES*/ }
        private bool IsSteamPeerHandle(PeerHandle k){return steamHandles.Contains(k.Id);}
        private bool IsFoyerLobbyChatActive(){return false;}
        private LobbyBoardEntry[] SteamLobbyBoardEntries(){return steamBoard;}
        private bool SteamIsHostSide(){return steamHost;}
        private void UpdateLobbyHolds(){log.Add("holds");}
        private void ResetLobbyReadiness(){log.Add("readiness");}
        private bool SetSteamRoomJoinable(bool open,string phase){log.Add("joinable:"+open+":"+phase);return true;}
        private void SendLobbyState(){log.Add("state");}
        private void SendOwnLobbyName(){log.Add("name");}
        private static string MenuText(string en,string zh){return en;}
        private void CreateNativeNetworkMenu(MainMenuFoyerController m){networkMenu=new Panel();log.Add("create");}
        private void SetNativeMenuButtonsVisible(bool visible){log.Add("buttons:"+visible);}
        private void SetNetworkMenuView(NetworkMenuView mode){view=mode;log.Add("view:"+mode);}
        private void EnterFoyerFromNetworkMenu(){log.Add("enter:"+rosterAnnouncements.TryBeginAnnouncement(0,true));}
        private struct ParticipantIdentityPort {
            private readonly EtgMultiplayerPlugin owner;
            internal ParticipantIdentityPort(EtgMultiplayerPlugin owner){this.owner=owner;}
            internal bool teamEntryCommitted {get{return owner.teamEntryCommitted;}}
        }
        private byte[] BuildSlotAssignment(Peer p) {
            ParticipantIdentityPort port=new ParticipantIdentityPort(this);
            byte[] packet=new byte[45];packet[0]=0xA1;packet[1]=(byte)p.assignedSlot;
            /*TX_NODES*/
            return packet;
        }
        private static byte[] BuildPacket(byte op,byte slot,Vector3 pos){return new byte[]{op};}
        private void SendTo(byte[] packet,PeerHandle k) {
            if(packet.Length==45 && packet[0]==0xA1) {
                Check(foyerLobbySelection.IsCollapsed,"collapse before grant"); deliveredGrant=packet;
                log.Add("grant:"+k.Id+":"+packet[1]+":"+packet[44]);
            }
            else if(packet.Length==1 && packet[0]==MsgLeaveSession) log.Add("leave:"+k.Id);
            else {
                string err;
                if(!EnvelopeCodec.TryRead(packet,packet.Length,out lastEnvelope,out err)) throw new Exception(err);
                log.Add("relay:"+k.Id+":"+lastEnvelope.OriginBindingId);
            }
        }
        private void NotifyManualPeerOfLeave(byte[] p){Check(p.Length==1 && p[0]==MsgLeaveSession,"manual packet");log.Add("manual");}
        private void ResetLocalSessionState(){log.Add("reset");sessionStarted=false;teamEntry.ResetForLobbyReturn();}
        private void SteamSessionTeardown(string reason){log.Add("teardown:"+reason);}
        private bool ClientFloorEstablished(){return myFloor>0;}
        private static bool FloorAlreadyStandsHere(int d){return d==7;}
        private uint LocalOriginBinding(){return localOriginBinding;}
        // Identity admission itself is a separate subsystem; enforce binding+slot at its seam.
        private bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return binding==p.originBinding && p.assignedSlot==slot;}
        private void SendWorldPacket(byte[] p,PeerHandle k){log.Add("up:"+k.Id+":"+p[5]+":"+p[6]);}
        private Peer Seat(int slot,int key,bool verified) {
            PeerHandle handle=new PeerHandle{Id=key};
            Peer peer=new Peer{assignedSlot=slot,originBinding=(uint)(100+slot),handle=handle,contentVerified=verified,hasPos=true,floor=7};
            peers.Add(handle,peer); remotePlayers[slot]=peer;return peer;
        }
        private static int checks;
        private static void Check(bool b,string label){if(!b)throw new Exception(label);checks++;}
        private string Events(){return string.Join(",",log.ToArray());}

        private static string Starts() {
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin();
            h.hosting=true;c.IsClient=true;c.mySlot=1;
            Foyer.DoMainMenu=false;Check(!h.TeamRoomOpen() && !h.StartTeamCharacterSelection(),"not main menu");Foyer.DoMainMenu=true;
            h.sessionStarted=true;Check(!h.TeamRoomOpen() && !h.StartTeamCharacterSelection(),"already started");h.sessionStarted=false;
            Check(c.TeamRoomOpen() && !c.StartTeamCharacterSelection() && !c.teamEntryCommitted,"client cannot grant");
            c.view=NetworkMenuView.Steam;c.ReceiveGrant(new byte[45]);c.PollClientSelection();
            Check(!c.clientTeamEntryGranted && c.log.Count==0,"no byte 44 grant, no client entry");
            Peer good=h.Seat(1,11,true),unknown=h.Seat(2,22,false),noSlot=h.Seat(0,33,true);
            good.handle=new PeerHandle{Id=111};
            noSlot.lastRx=PeerTimeout;
            Check(!h.StartTeamCharacterSelection() && !h.teamEntryCommitted && h.log.Count==0,"fresh unverified");
            unknown.lastRx=PeerTimeout;noSlot.lastRx=0;Check(!h.StartTeamCharacterSelection(),"unassigned");
            noSlot.lastRx=PeerTimeout;good.recoveryRequired=true;Check(!h.StartTeamCharacterSelection(),"recovering");
            good.recoveryRequired=false;GameManager.HasInstance=false;Check(!h.StartTeamCharacterSelection(),"no game manager");
            GameManager.HasInstance=true;GameManager.Instance.IsLoadingLevel=true;Check(!h.StartTeamCharacterSelection(),"loading");
            GameManager.Instance.IsLoadingLevel=false;
            Check(UnityEngine.Object.Finds==0,"guards before UI");
            Check(!h.StartTeamCharacterSelection() && UnityEngine.Object.Finds==1 && !h.teamEntryCommitted,"no native menu");
            UnityEngine.Object.Found=new MainMenuFoyerController();h.rosterAnnouncements.TryBeginAnnouncement(0,true);
            Check(h.StartTeamCharacterSelection() && h.teamEntryCommitted && !c.teamEntryCommitted,"host admission");
            Check(h.Events()=="grant:11:1:1,enter:True","grant old key/commit before send, skip unverified/slot zero");
            Check(!h.StartTeamCharacterSelection() && h.log.Count==2,"duplicate start");
            c.pendingRuleEditMenu=true;c.ReceiveGrant(h.deliveredGrant);c.PollClientSelection();
            Check(!c.clientTeamEntryGranted && c.log.Count==0,"no admission while editing rules");
            c.pendingRuleEditMenu=false;c.ReceiveGrant(h.deliveredGrant);c.ReceiveGrant(new byte[45]);
            Check(c.clientTeamEntryGranted && !h.clientTeamEntryGranted,"sticky client grant, per instance");
            c.view=NetworkMenuView.Choose;c.PollClientSelection();c.view=NetworkMenuView.Steam;
            c.mySlot=0;c.PollClientSelection();c.mySlot=1;c.link=LinkState.Connecting;c.PollClientSelection();
            Check(c.log.Count==0 && !c.foyerLobbySelection.IsCollapsed,"client UI/slot/link guards");
            c.link=LinkState.Connected;c.PollClientSelection();
            Check(c.foyerLobbySelection.IsCollapsed && c.Events()=="enter:True","granted connected client enters selection");
            return h.Events()+"|"+c.Events();
        }

        private static string Rooms() {
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin();
            h.hosting=true; h.UsesUdpTransport=true; h.SteamHasLobby=true; h.steamHost=true;
            h.Seat(1,10,true);h.Seat(2,20,true);h.steamHandles.Add(20);
            h.lobbyHolds.Add(3,true);h.lobbyHoldMask=8;h.lobbyNames[1]="LAN-A";
            Check(h.TeamRoomEntries()==null,"null Steam board");
            h.steamBoard=new LobbyBoardEntry[4];h.steamBoard[0]=new LobbyBoardEntry{Present=true,Host=true,Name="Steam H"};
            h.steamBoard[1]=new LobbyBoardEntry{Present=true,Name="Steam B"};
            LobbyBoardEntry[] entries=h.TeamRoomEntries();
            Check(object.ReferenceEquals(entries,h.steamBoard) && entries[0].Host && entries[1].Name=="Steam B","keep Steam prefix");
            Check(entries[2].LanSlot==1 && entries[2].Name=="LAN-A" && !entries[2].Self && !entries[2].Reconnecting && entries[2].Origin==PeerTransportOrigin.Lan,"append live LAN seat");
            Check(entries[3].Name=="LAN Player 4" && entries[3].Reconnecting,"append only unrepresented hold");
            Time.unscaledTime=5;h.lobbyBroadcastAt=5;h.TickTeamRoom();
            Check(h.lobbyEpoch!=0 && h.lobbyMembers==15 && h.lastPublishedLobbyHoldMask==8,"host epoch/membership");
            Check(h.Events()=="holds,readiness,joinable:True:lobby,state","host publish ordering");
            h.log.Clear();h.lobbyBroadcastAt=6;h.TickTeamRoom();Check(h.Events()=="holds","unchanged host no publish");
            h.lobbyHoldMask=0;h.TickTeamRoom();Check(h.Events()=="holds,holds,joinable:True:lobby","hold-only republish no readiness reset");

            c.IsClient=true;c.mySlot=3;c.ShowTeamRoom();c.ShowTeamRoom();
            Check(c.teamRoomJoined && c.teamOwnSlot==3 && c.networkMenu.IsVisible && c.view==NetworkMenuView.Steam && dfGUIManager.Pushes==1,"joined UI/modal once");
            c.mySlot=0;c.SteamHasLobby=true;c.lobbyMembership.ReconcileMembers(15);c.lobbyHoldMask=8;c.lobbySteamOriginMask=5;
            c.steamBoard=new LobbyBoardEntry[3];c.steamBoard[0]=new LobbyBoardEntry{Present=true,Name="Steam"};
            entries=c.TeamRoomEntries();Check(entries[1].Name=="LAN Player 2" && !entries[1].Self && entries[2].Self && entries[2].Reconnecting,"client hybrid slot fallback");
            c.SteamHasLobby=false;c.lobbyNames[1]="Friend";entries=c.TeamRoomEntries();
            Check(entries.Length==4 && entries[0].Host && entries[0].Reconnecting && entries[0].Origin==PeerTransportOrigin.Steam,"LAN board host state");
            Check(entries[3].Present && entries[3].Self && entries[3].Name=="Local" && entries[1].Name=="Friend","LAN per-slot names");
            c.mySlot=1;c.TickTeamRoom();Check(c.teamOwnSlot==1 && c.lobbyHostLostAt<0,"remember assigned slot");
            return h.Events()+"|"+c.Events();
        }

        private static string LossAndLeave() {
            EtgMultiplayerPlugin c=new EtgMultiplayerPlugin(),h=new EtgMultiplayerPlugin();
            c.IsClient=true;c.mySlot=2;c.HasManualPeer=true;c.ShowTeamRoom();c.log.Clear();
            c.activeTransportKind=TransportKind.Steam;c.SteamHasLobby=true;
            Check(c.TeamHostDisconnected(),"missing Steam session");
            c.steamLobby=new SteamRoom{Phase=SteamLobbyPhase.Suspended};Check(c.TeamHostDisconnected(),"suspended");
            c.steamLobby.Phase=SteamLobbyPhase.Reconnecting;Check(c.TeamHostDisconnected(),"reconnecting");
            c.steamLobby.Phase=SteamLobbyPhase.Ready;Check(!c.TeamHostDisconnected(),"ready Steam");
            c.steamError="Steam error";c.steamNoticeCore.Show("banner",1,99);Check(c.TeamRoomNoticeText()=="Steam error","error precedence");
            c.steamError="";Time.unscaledTime=99;Check(c.TeamRoomNoticeText()=="banner","notice active");
            Time.unscaledTime=100;Check(c.TeamRoomNoticeText()=="","notice exact expiry");
            c.activeTransportKind=TransportKind.Lan;c.SteamHasLobby=false;c.link=LinkState.Connecting;
            Time.unscaledTime=10;c.TickTeamRoom();Check(c.lobbyHostLostAt==10 && c.TeamRoomNoticeText().EndsWith("30s"),"hold starts");
            Time.unscaledTime=39.75f;c.TickTeamRoom();Check(c.TeamRoomNoticeText().EndsWith("1s") && c.teamRoomJoined,"before hold deadline");
            c.link=LinkState.Connected;c.TickTeamRoom();Check(c.lobbyHostLostAt<0 && c.teamRoomJoined,"reconnected resets timer");
            c.link=LinkState.Connecting;c.mySlot=0;Time.unscaledTime=50;c.TickTeamRoom();
            Check(c.teamOwnSlot==2 && c.lobbyHostLostAt==50,"slot zero retains last assigned seat");
            c.log.Clear();c.networkMenuJoinView.SteamJoinAccepted("old");c.steamNoticeCore.Show("old",50,100);
            Time.unscaledTime=80;c.TickTeamRoom();
            Check(c.Events()=="manual,reset,teardown:team-leave,view:Choose","hold expiry: notify, reset, teardown, close; no extra name");
            Check(!c.teamRoomJoined && c.connectionState.Last=="Host connection lost; left the team." && c.networkMenuStatus.Text==c.connectionState.Last && !c.networkMenuJoinView.Joining && c.steamNoticeCore.Until==0,"timeout cleanup");

            h.hosting=true;h.Seat(1,11,false);h.Seat(0,12,true);
            Time.unscaledTime=10;h.LeaveTeamRoom();Check(h.teamLeaveConfirmUntil==13 && h.log.Count==0,"first click arms");
            Time.unscaledTime=13.25f;h.LeaveTeamRoom();Check(h.teamLeaveConfirmUntil==16.25f && h.log.Count==0,"late click re-arms");
            Time.unscaledTime=16.25f;h.LeaveTeamRoom();
            Check(h.Events()=="leave:11,leave:11,leave:11,reset,teardown:team-leave,view:Choose","inclusive confirmation, assigned seats only");
            h.log.Clear();h.LeaveNetworkSession("replace",false);Check(h.Events()=="reset,teardown:replace","silent teardown");
            EtgMultiplayerPlugin idle=new EtgMultiplayerPlugin();idle.LeaveTeamRoom();Check(idle.log.Count==0,"closed room ignores leave");
            idle.hosting=true;Time.unscaledTime=0;idle.LeaveTeamRoom();
            Check(idle.Events()=="reset,teardown:team-leave,view:Choose","initial zero is an inclusive confirmation deadline");
            return c.Events()+"|"+h.Events();
        }

        private static string Signals() {
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin();
            h.hosting=true;h.sessionStarted=true;c.sessionStarted=true;c.IsClient=true;c.mySlot=2;
            Time.unscaledTime=3;Peer origin=h.Seat(1,11,true);h.Seat(2,22,true);h.Seat(3,33,true).floor=6;
            c.Seat(1,11,true); c.manualPeer=new PeerHandle{Id=40};
            byte[] ping=CoopSignalWire.Build(new CoopSignal {Kind=CoopSignalKind.Ping,Slot=1,Sequence=1,X=2,Y=3});
            float x,y;byte id;
            h.currentEnvelopeBinding=102;h.HandleCoopSignalUplink(ping,origin);
            Check(h.log.Count==0 && !h.TryGetCoopPing(1,out x,out y),"wrong uplink binding");
            h.currentEnvelopeBinding=101;origin.lastRx=PeerTimeout;h.HandleCoopSignalUplink(ping,origin);
            Check(!h.TryGetCoopPing(1,out x,out y) && h.log.Count==0,"expired sender");
            origin.lastRx=0;h.HandleCoopSignalUplink(ping,origin);
            Check(h.Events()=="relay:22:101" && h.lastEnvelope.SessionEpoch==17 && h.lastEnvelope.WireSessionId==h.wireSessionId && h.lastEnvelope.Floor==7,"only admitted same-floor recipient, correct envelope");
            Check(h.TryGetCoopPing(1,out x,out y) && x==2 && y==3 && !c.TryGetCoopPing(1,out x,out y),"two-instance signal storage");
            h.HandleCoopSignalUplink(ping,origin);Check(h.log.Count==1,"duplicate signal");
            c.currentEnvelopeBinding=102;c.HandleCoopSignal(ping);Check(!c.TryGetCoopPing(1,out x,out y),"wrong downlink binding");
            c.currentEnvelopeBinding=101;c.mySlot=1;c.HandleCoopSignal(ping);Check(!c.TryGetCoopPing(1,out x,out y),"self echo");
            c.mySlot=2;c.HandleCoopSignal(ping);Check(c.TryGetCoopPing(1,out x,out y),"bound downlink");
            c.myFloor=6;Check(!c.TryGetCoopPing(1,out x,out y),"hidden on other floor");c.myFloor=7;
            c.SendCoopPing(float.NaN,1);c.SendCoopPhrase(6);Check(c.log.Count==0,"invalid local values");
            c.SendCoopPhrase(4);c.SendCoopPhrase(5);
            Check(c.Events()=="up:40:2:1" && c.TryGetCoopPhrase(2,out id) && id==4 && !h.TryGetCoopPhrase(2,out id),"local phrase cooldown and isolation");
            c.localSessionLeftNatively=true;Check(!c.TryGetCoopPhrase(2,out id),"left native hides state");
            Time.unscaledTime=9;Check(!h.TryGetCoopPing(1,out x,out y),"ping exact expiry");
            return h.Events()+"|"+c.Events();
        }
        public static string Run() {
            checks=0;Time.unscaledTime=1;UnityEngine.Object.Found=null;UnityEngine.Object.Finds=0;
            dfGUIManager.Modal=null;dfGUIManager.Pushes=0;
            string trace=Starts()+";"+Rooms()+";"+LossAndLeave()+";"+Signals();
            return checks+" checks: "+trace;
        }
    }
}
'@
$fixture = $fixture.Replace('/*TX_NODES*/',$txGrant[0].ToString()).Replace('/*RX_NODES*/',$rxGrant[0].ToString()).Replace('/*MENU_NODES*/',$uiGrant[0].ToString())
function Suite([string]$ns,[bool]$original) {
    foreach ($unit in $shared) { Wrap $ns $unit }
    if ($original) { Wrap $ns (OldUnit $team) }
    else { Wrap $ns $roomText; Wrap $ns (PluginPart $glue) }
    Wrap $ns $fixture
}
$code = @($engine; Suite W16Current $false; if ($CompareBaseline) {
    $env:GIT_NO_LAZY_FETCH='1'
    $oldCult = Parse (OldUnit $cultist)
    $oldPlugin = TypeNode $oldCult 'EtgMultiplayerPlugin'
    if (($oldCult.Usings.ToString() -cne $cult.Usings.ToString()) -or $plugin.Members.Count -ne $oldPlugin.Members.Count+$names.Count+1) {
        throw 'Cultist using context or member set changed'
    }
    for ($i=0;$i -lt $oldPlugin.Members.Count;$i++) {
        if ($oldPlugin.Members[$i].ToString() -cne $plugin.Members[$i].ToString()) { throw "Changed existing Cultist member $i" }
    }
    Suite W16Original $true
}) -join $lf
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$actual=[W16Current.EtgMultiplayer.EtgMultiplayerPlugin]::Run()
if ($CompareBaseline) {
    $before=[W16Original.EtgMultiplayer.EtgMultiplayerPlugin]::Run()
    if ($actual -cne $before) { throw "Room trace drift: baseline=$before current=$actual" }
    "T3-P3-W16-04 baseline $base matched checks and effect traces."
}
"T3-P3-W16-04 PASS (offline C#5; no Unity, Steam or network): $actual"
