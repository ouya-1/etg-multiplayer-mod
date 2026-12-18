#requires -Version 7
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join ';') }
    $tree.GetRoot()
}
function Audit([string]$s) {
    $tree = Parse $s
    foreach ($t in $tree.DescendantTokens()) {
        if ($t.ValueText -cin 'steamNotice','steamNoticeUntil') { throw 'legacy storage' }
        if ($t.ValueText -ceq 'steamNoticeCore') {
            $p = $t.Parent
            if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
                if ($p.Parent.Parent.ToString() -cne 'private readonly SteamNoticeCore steamNoticeCore = new SteamNoticeCore();') { throw 'owner' }
            } elseif ($p.Parent.ToString() -cnotin 'steamNoticeCore.Show','steamNoticeCore.Clear','steamNoticeCore.Text','steamNoticeCore.Until' -or
                $p.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -or
                ($p.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.Parent.Parent.RefKindKeyword.Text)) { throw 'escape/write' }
        }
    }
    return $tree
}
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) src
$files = @(Get-ChildItem $src -File -Recurse -Filter '*.cs')
$members = @{}
foreach ($file in $files) {
    $s = [IO.File]::ReadAllText($file.FullName)
    if ($s -cnotmatch '\b(?:steamNotice(?:Until|Core)?|SteamNoticeCore)\b') { continue }
    $tree = Audit $s
    if ($file.Name -ceq 'EtgMultiplayerSteamNoticeCore.cs') {
        $core = $s
        $c = $tree.Members[0].Members[0]
        if ($c.Modifiers.ToString() -cne 'internal sealed' -or $s -match '\b(set|static|ref|out)\b') { throw 'core modifiers' }
        if (@($c.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -ceq 'private' }).Count -ne 2) { throw 'storage' }
        continue
    }
    if ($file.Name -cnotin 'EtgMultiplayerSteamBridge.cs','EtgMultiplayerTeamEntry.cs') { throw "foreign use $file" }
    $plugin = $tree.Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
    $fields = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch 'const|static' })
    $expected = if ($file.Name -like '*SteamBridge.cs') { 51 } else { 5 }
    $rel = [IO.Path]::GetRelativePath((([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))),$file.FullName).Replace('\','/')
    $before = git --no-optional-locks -C (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) show ("380f8a1a:"+$rel)
    if($LASTEXITCODE){throw "Historical notice layout: $rel"}
    $oldPlugin = (Parse ($before -join [char]10)).Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
    $oldFields = @($oldPlugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch 'const|static' })
    $oldNames=@($oldFields.Declaration.Variables.Identifier.Text); $newNames=@($fields.Declaration.Variables.Identifier.Text)
    $bridge=$expected -eq 51
    $lost=if ($bridge){'pendingSteamRemovedReturnToMenu,steamError,steamLastEnterDetail,steamSocketsBoundPeer,steamUnexpectedPeers'}else{'clientTeamEntryGranted,teamEntryCommitted,teamLeaveConfirmUntil,teamOwnSlot,teamRoomJoined'}
    $added=if($bridge){'steamBoundPeerHandle,steamRoomDisposition'}else{'teamEntry'}
    if ($oldNames.Count -ne $expected -or $newNames.Count -ne $(if($bridge){48}else{1}) -or
        (($oldNames|Where-Object {$_ -cnotin $newNames}|Sort-Object) -join ',') -cne $lost -or
        (($newNames|Where-Object {$_ -cnotin $oldNames}|Sort-Object) -join ',') -cne $added) {throw "direct count/field owners: $file"}
    foreach ($f in $fields) {
        if ($f.Declaration.Type.ToString() -ceq 'SteamNoticeCore') {
            if ($expected -ne 51 -or $owner) { throw 'duplicate owner' }
            $owner = $f.ToString()
        }
    }
    foreach ($m in $plugin.Members) {
        if ($m.Identifier.Text -cin 'SetSteamNotice','DrawSteamNotice','TeamRoomNoticeText','LeaveNetworkSession','ClearPendingSteamJoin','LeaveTeamRoom') {
            $members.Add($m.Identifier.Text,$m.ToString())
        }
    }
}
if (!$owner -or !$core -or $members.Count -ne 6) { throw 'projection' }
foreach ($bad in 'string steamNotice;', 'float steamNoticeUntil;', 'SteamNoticeCore steamNoticeCore;', 'void X(){steamNoticeCore.Text="";}', 'void X(){F(ref steamNoticeCore.Until);}') {
    $caught = $false
    try { $null = Audit "class X1 { $bad }" } catch { if ($_.Exception.Message -notin 'legacy storage','owner','escape/write') { throw }; $caught = $true }
    if (!$caught) { throw "missed $bad" }
}
function ReadNoticeUnit($leaf) {
    $hit=@($files|Where-Object Name -ceq $leaf)
    if ($hit.Count -ne 1) {throw "Notice fixture dependency: $leaf"}
    [IO.File]::ReadAllText($hit[0].FullName)
}
$teamCore=ReadNoticeUnit 'EtgMultiplayerFoyerTeamEntryStateCore.cs'
$view=ReadNoticeUnit 'EtgMultiplayerNetworkMenuJoinViewCore.cs'
$code = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
class MainMenuFoyerController {} class dfButton {}
public sealed class NoticeFixture {
    $owner
    $($members.Values -join [Environment]::NewLine)
    class Time { internal static float unscaledTime; }
    class Mathf {
        internal static float Max(float a,float b){return Math.Max(a,b);}
        internal static int Max(int a,int b){return Math.Max(a,b);}
        internal static float Min(float a,float b){return Math.Min(a,b);}
        internal static int CeilToInt(float a){return (int)Math.Ceiling(a);}
        internal static int RoundToInt(float a){return (int)Math.Round(a);}
    }
    struct Rect {}
    class Screen { internal const int width=900,height=500; }
    class UiSkin {
        internal static string banner;
        internal static Rect BannerRect(float a,float b,float c,float d){return new Rect();}
        internal static void DrawBanner(Rect r,string s,int i){banner=s;}
    }
    bool board, lost, SteamHasLobby, hosting, IsClient, HasManualPeer;
    string steamError, order="";
    float lobbyHostLostAt;
    readonly FoyerTeamEntryStateCore teamEntry=new FoyerTeamEntryStateCore();
    readonly NetworkMenuJoinViewCore networkMenuJoinView=new NetworkMenuJoinViewCore();
    float teamLeaveConfirmUntil { get { return teamEntry.LeaveConfirmUntil; } }
    bool steamJoining { get { return networkMenuJoinView.Joining; } }
    string steamJoinLobbyTarget { get { return (string)typeof(NetworkMenuJoinViewCore).GetField("steamJoinLobbyTarget",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(networkMenuJoinView); } }
    const float LobbyReconnectHoldSeconds=30f;
    bool SteamBoardActive(){return board;}
    float HudScale(){return 1;}
    bool TeamHostDisconnected(){return lost;}
    string MenuText(string en,string zh){return en;}
    bool TeamRoomOpen(){return true;}
    void CloseTeamRoom(string s,bool notify){LeaveNetworkSession("team-leave",notify);}
    struct Vector3 { internal static Vector3 zero; }
    struct PeerHandle {}
    class Peer { internal int assignedSlot; }
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    const int NativeLeaveSendCount=3, MsgLeaveSession=1;
    byte[] BuildPacket(int n,int b,Vector3 v){return new byte[1];}
    void SendTo(byte[] b,PeerHandle p){}
    void NotifyManualPeerOfLeave(byte[] b){}
    void ResetLocalSessionState(){order+="R";}
    void SteamSessionTeardown(string reason){Check(steamJoining && steamNoticeCore.Text=="new"); order+="T";}
    static int n;
    static void Check(bool ok){n++;if(!ok)throw new Exception("check "+n);}
    public static void Run(){
        NoticeFixture a=new NoticeFixture(), b=new NoticeFixture();
        SteamNoticeCore x=a.steamNoticeCore;
        Check(x.Text=="" && x.Until==0f && !ReferenceEquals(x,b.steamNoticeCore));
        Time.unscaledTime=10;
        a.SetSteamNotice("first",5);
        x.Show(null,99,8); x.Show("",100,8); a.SetSteamNotice("",9);
        Check(x.Text=="first" && x.Until==15);
        a.SetSteamNotice("new",2);
        Check(x.Text=="new" && x.Until==12 && b.steamNoticeCore.Text=="");
        a.SteamHasLobby=true;a.steamError="err";a.lost=true;a.lobbyHostLostAt=8;
        Check(a.TeamRoomNoticeText()=="Host connection lost. Reconnecting: 28s");
        a.lost=false;Check(a.TeamRoomNoticeText()=="err");
        a.SteamHasLobby=false;Time.unscaledTime=11.999f;
        Check(a.TeamRoomNoticeText()=="new");
        a.board=true;a.DrawSteamNotice();Check(UiSkin.banner==null);
        a.board=false;a.DrawSteamNotice();Check(UiSkin.banner=="new");
        UiSkin.banner=null;Time.unscaledTime=12;a.DrawSteamNotice();
        Check(UiSkin.banner==null && a.TeamRoomNoticeText()=="" && x.Text=="new");
        Time.unscaledTime=float.NaN;a.DrawSteamNotice();
        Check(UiSkin.banner=="new" && a.TeamRoomNoticeText()=="");
        Time.unscaledTime=10;a.networkMenuJoinView.SteamJoinAccepted("xyz");Check(a.steamJoining && a.steamJoinLobbyTarget=="xyz");
        a.LeaveTeamRoom();Check(a.order=="" && x.Text=="new" && x.Until==12);
        a.LeaveTeamRoom();Check(a.order=="RT" && !a.steamJoining && a.steamJoinLobbyTarget=="");
        Check(x.Text=="" && x.Until==0);
        UiSkin.banner=null;Time.unscaledTime=-1;a.DrawSteamNotice();Check(UiSkin.banner==null);
        Console.WriteLine("C5 checks="+n+" negatives=5 outsideWrites=0 direct=51+5->48+1 sources=$($files.Count)");
    }
}
$core
$teamCore
$view
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[NoticeFixture]::Run()
