#requires -Version 7
# In-memory C#5 compilation of the full wait controller plus the actual host adapters.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$s=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerReconnectWait.cs'))
$h=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerBackgroundInputGuard.cs'))
if ($s -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $s -notmatch 'internal sealed class ReconnectWait' -or $h -notmatch 'class EtgMultiplayerPlugin\s*:\s*ReconnectWait.IHost') { throw 'Extraction/host contract failed' }
$at=$h.IndexOf('        private readonly ReconnectWait reconnectWait')
$end=$h.IndexOf('        internal static readonly bool backgroundInputGuard')
if($at -lt 0 -or $end -lt $at){throw 'Host adapter not found'}
$adapters=$h.Substring($at,$end-$at)
$fixture=@'
namespace UnityEngine {
    public class Transform { public void SetParent(Transform p,bool world){} }
    public class GameObject { public Transform transform=new Transform(); public GameObject(string name){} }
    public struct Rect { public float x, yMax; public Rect(float x,float y,float w,float h){this.x=x;yMax=y+h;} }
    public static class Mathf { public static float Min(float a,float b){return Math.Min(a,b);} public static int Max(int a,int b){return Math.Max(a,b);} public static int RoundToInt(float f){return (int)Math.Round(f);} }
    public static class Screen { public static int width=1280,height=720; }
    public static class Time { public static float unscaledTime; }
}
namespace EtgMultiplayer {
    using System.Collections.Generic;
    internal sealed class PlayerController { internal int locks,unlocks; public void SetInputOverride(string k){if(k!=ReconnectWait.InputKey)throw new Exception("key");locks++;} public void ClearInputOverride(string k){if(k!=ReconnectWait.InputKey)throw new Exception("key");unlocks++;} }
    internal sealed class GameManager { internal static GameManager Instance=new GameManager(); internal PlayerController PrimaryPlayer; internal bool IsFoyer; }
    internal static class BraveTime { internal static GameObject last; internal static void ClearMultiplier(GameObject clock){last=clock;} internal static void SetTimeScaleMultiplier(float n,GameObject clock){if(n!=0f||clock==null)throw new Exception("clock");last=clock;} }
    internal static class UiSkin { internal static string click; public static Rect BannerRect(float x,float y,float w,float h){return new Rect(x,y,w,h);} public static void DrawBanner(Rect r,string t,int f){} public static bool DrawButton(Rect r,string t,int f){if(click==null||!t.StartsWith(click,StringComparison.Ordinal))return false;click=null;return true;} }
    public partial class EtgMultiplayerPlugin : ReconnectWait.IHost {
        /* ADAPTERS */
        private sealed class Peer {internal Guid participantId;internal int handle,assignedSlot,loadedFloor;internal bool recoveryRequired,hostResumeRequired,transportRecoveryPending;}
        readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
        private sealed class Roster {public int revision;public void AdvanceMembershipRevision(){revision++;}}
        readonly Roster rosterAnnouncements=new Roster();
        private sealed class ClickClock {public bool IsBlocked(float t){return false;}public void BlockAfterExitClick(float t){}}
        readonly ClickClock noticeClickBlockClock=new ClickClock();readonly Transform transform=new Transform();private int broadcasts;
        private bool sessionStarted=true,localSessionLeftNatively,pendingFoyerRestart,gameOverRequested,settlementPending,settlementFinalized,settlementVisible,lobbyGameplayBegun,hosting=true,IsClient,clientRecoveryRequired,clientHostResumeRequired;
        private int hostFloorCounter=7,myFloor=7,lobbyLoadMembers,mySlot=1;private object currentFloorDescriptor;private const int MaxPeers=3;
        private static readonly string[] slotLabels={"host","one","two","three"};
        private static object NativeBreachReturnSignal(){return null;}private bool IsHostOrClientLoading(){return false;}private bool ClientFloorEstablished(){return true;}private bool IsBlockingOverlayUiOpen(){return false;}
        private static bool NativeFloorReady(object d){return true;}private float HudScale(){return 1f;}private static string MenuText(string a,string b){return a;}private string DisplayName(int i){return i.ToString();}
        private Guid ParticipantForSlot(int i){foreach(Peer p in participants.Values)if(p.assignedSlot==i)return p.participantId;throw new Exception("missing seat");}private void BroadcastRoster(){broadcasts++;}private void LeaveMultiplayerToMainMenu(){throw new Exception("unexpected leave");}
        static int checks;
        static void T(bool value,string name){checks++;if(!value)throw new Exception(name);}
        static byte[] Packet(byte slot,int floor){byte[] p=new byte[24];p[16]=slot;p[22]=(byte)floor;p[23]=(byte)(floor>>8);return p;}
        public static int Run(){
            checks=0;var h=new EtgMultiplayerPlugin();var c=new EtgMultiplayerPlugin();c.IsClient=true;c.hosting=false;
            var a=new PlayerController();var b=new PlayerController();GameManager.Instance.PrimaryPlayer=a;
            var peer=new Peer{assignedSlot=2,handle=90,participantId=Guid.NewGuid(),loadedFloor=7};
            h.participants.Add(peer.participantId,peer);
            UiSkin.click="Pause for ";T(h.reconnectWait.Draw(h),"native host draw");
            T(h.reconnectWait.Slot==2&&h.reconnectWait.LockedPlayer==a&&a.locks==1&&h.broadcasts==1&&h.rosterAnnouncements.revision==1,"begin");
            GameObject firstClock=BraveTime.last;
            h.reconnectWait.Accept(h,Packet(2,7)); T(a.locks==1&&h.rosterAnnouncements.revision==1,"same binding");
            h.reconnectWait.Accept(h,Packet(0,6));T(h.reconnectWait.Slot==2&&a.unlocks==0,"stale continue");
            h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"retained");
            h.peers[peer.handle]=new Peer{loadedFloor=7};h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"same handle different reference");
            h.peers[peer.handle]=peer;
            peer.recoveryRequired=true;h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"recovery");
            peer.recoveryRequired=false;peer.hostResumeRequired=true;h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"hostResume");
            peer.hostResumeRequired=false;peer.transportRecoveryPending=true;h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"transportRecovery");
            peer.transportRecoveryPending=false;peer.loadedFloor=6;h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==2,"live floor");
            GameManager.Instance.PrimaryPlayer=b;c.reconnectWait.Accept(c,Packet(3,7));GameObject secondClock=BraveTime.last;
            T(firstClock!=secondClock&&h.reconnectWait.LockedPlayer==a&&c.reconnectWait.LockedPlayer==b,"two instances");
            peer.loadedFloor=7;h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==0&&a.unlocks==1&&h.broadcasts==2&&h.rosterAnnouncements.revision==2&&c.reconnectWait.Slot==3,"live loaded");
            c.reconnectWait.Accept(c,Packet(0,0));c.reconnectWait.Accept(c,Packet(0,8));T(c.reconnectWait.Slot==3,"both stale zeroes");
            c.reconnectWait.Accept(c,Packet(0,7));T(c.reconnectWait.Slot==0&&b.unlocks==1&&c.rosterAnnouncements.revision==0&&c.broadcasts==0,"client current continue");
            c.reconnectWait.Accept(c,Packet(1,7));c.myFloor=8;c.reconnectWait.Tick(c);T(c.reconnectWait.Slot==0&&c.broadcasts==0,"client floor transition");
            h.peers.Clear();GameManager.Instance.PrimaryPlayer=a;UiSkin.click="Pause for ";h.reconnectWait.Draw(h);
            T(BraveTime.last==firstClock,"clock reuse");h.participants[peer.participantId]=new Peer{participantId=peer.participantId,assignedSlot=2};
            h.reconnectWait.Tick(h);T(h.reconnectWait.Slot==0&&a.unlocks==2&&h.broadcasts==4,"replaced seat");
            h.reconnectWait.Clear(h);T(a.unlocks==2&&h.rosterAnnouncements.revision==4,"repeat clear");return checks;
        }
    }
}
'@
$code=$s + [Environment]::NewLine + $fixture.Replace('/* ADAPTERS */',$adapters)
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/nowarn:0649,0414')
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "W14-05: PASS ($n reconnect checks; actual controller and host adapters)"
# Require the actual bad behavior to hit its named assertion; a compiler error isn't a negative control.
$mutants=@(
    ,@('generation == host.ActiveWaitFloor()', 'generation != 0', 'stale continue')
    ,@(' && live == target', '', 'same handle different reference')
    ,@(' && !live.transportRecoveryPending', '', 'transportRecovery')
    ,@('if (!host.WaitClient) host.BroadcastWaitDecision();', 'host.BroadcastWaitDecision();', 'client floor transition')
)
for($i=0;$i -lt $mutants.Count;$i++){
    $entry=$mutants[$i];$old=$entry[0];$bad=$entry[1];$wanted=$entry[2]
    if(([regex]::Matches($code,[regex]::Escape($old))).Count -ne 1){throw "negative anchor $i changed"}
    $name="ReconnectMutation$i"
    $candidate=$code.Replace('namespace EtgMultiplayer',"namespace $name").Replace("UnityEngine","UnityEngine$name").Replace($old,$bad)
    $types=Add-Type -TypeDefinition $candidate -PassThru -CompilerOptions @('/langversion:5','/nowarn:0649,0414')
    $runner=$types | Where-Object FullName -ceq "$name.EtgMultiplayerPlugin"
    if($null -eq $runner){throw "Missing negative runner $i"}
    $reason=$null
    try { $null=$runner::Run() } catch { $reason=$_.Exception.GetBaseException().Message }
    if($reason -cne $wanted){throw "Negative ${i}: expected '$wanted', got '$reason'"}
}
Write-Output 'W14-05: 4/4 runtime negative controls rejected'
