#requires -Version 7
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join ';') }
    $tree.GetRoot()
}
$portNoticeMembers = [ordered]@{
    NoticeUntil = 'internal float NoticeUntil { get { return owner.steamNoticeCore.Until; } }'
    NoticeText = 'internal string NoticeText { get { return owner.steamNoticeCore.Text; } }'
    ClearNotice = 'internal void ClearNotice() { owner.steamNoticeCore.Clear(); }'
}
function Audit($tree,$noticeTokens,[switch]$TeamRoomPort) {
    $portNode = $null
    if ($TeamRoomPort) {
        $plugins = @($tree.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
            $_.Name.ToString() -ceq 'EtgMultiplayer'
        } | ForEach-Object Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $_.Arity -eq 0 -and $null -eq $_.TypeParameterList
        })
        $ports = @($plugins | ForEach-Object Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'TeamRoomPort' -and
            $_.Arity -eq 0 -and $null -eq $_.TypeParameterList
        })
        if ($plugins.Count -ne 1 -or $ports.Count -ne 1) { throw 'TeamRoomPort declaration' }
        $portNode = $ports[0]
        # Record tokens only from the three verified members of this exact struct node.
        $allowed = [Collections.Generic.HashSet[int]]::new()
        foreach ($spec in $portNoticeMembers.GetEnumerator()) {
            $member = @($portNode.Members | Where-Object { $_.Identifier.ValueText -ceq $spec.Key })
            $expected = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($spec.Value)
            if ($member.Count -ne 1 -or !$member[0].IsEquivalentTo($expected,$false)) {
                throw "TeamRoomPort member: $($spec.Key)"
            }
            foreach ($token in $member[0].DescendantTokens()) {
                if ($token.ValueText -ceq 'steamNoticeCore') { $null = $allowed.Add($token.SpanStart) }
            }
        }
    }
    foreach ($t in $noticeTokens) {
        if ($t.ValueText -cin 'steamNotice','steamNoticeUntil') { throw 'legacy storage' }
        if ($TeamRoomPort) {
            if ($t.ValueText -ceq 'SteamNoticeCore' -or
                ($t.ValueText -ceq 'steamNoticeCore' -and !$allowed.Contains($t.SpanStart))) { throw 'escape/write' }
            continue
        }
        if ($t.ValueText -ceq 'steamNoticeCore') {
            $p = $t.Parent
            if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
                if ($p.Parent.Parent.ToString() -cne 'private readonly SteamNoticeCore steamNoticeCore = new SteamNoticeCore();') { throw 'owner' }
            } else {
                $access = $p.Parent
                $outer = $access.Parent
                if ($access.ToString() -cnotin 'steamNoticeCore.Show','steamNoticeCore.Clear','steamNoticeCore.Text','steamNoticeCore.Until' -or
                    $outer -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -or
                    ($outer -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $outer.RefKindKeyword.Text)) { throw 'escape/write' }
            }
        }
    }
    [pscustomobject]@{ Tree=$tree; Port=$portNode }
}
$noticeNeedle = '\b(?:steamNotice(?:Until|Core)?|SteamNoticeCore)\b'
$bridgeLeaf = 'EtgMultiplayerSteamBridge.cs'
$portLeaf = 'EtgMultiplayerCultistSelection.cs'
$coreLeaf = 'EtgMultiplayerSteamNoticeCore.cs'
function Read-NoticeAudit([string]$s,[string]$leaf) {
    # Escaped C# identifiers can contain no raw notice needle. Let Roslyn decode them.
    if ($s -cnotmatch $noticeNeedle -and $s -cnotmatch '\\[uU]') { return }
    $tree = Parse $s
    $tokens = @($tree.DescendantTokens() | Where-Object {
        $_.ValueText -cin 'steamNotice','steamNoticeUntil','steamNoticeCore','SteamNoticeCore'
    })
    if (!$tokens.Count) { return }
    if ($leaf -cnotin $portLeaf,$bridgeLeaf,$coreLeaf) { throw "foreign use $leaf" }
    Audit $tree $tokens -TeamRoomPort:($leaf -ceq $portLeaf)
}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$members = @{}
foreach ($file in $files) {
    $s = [IO.File]::ReadAllText($file.FullName)
    $audit = Read-NoticeAudit $s $file.Name
    if (!$audit) { continue }
    $isPort = $file.Name -ceq $portLeaf
    $tree = $audit.Tree
    if ($file.Name -ceq $coreLeaf) {
        $core = $s
        $c = $tree.Members[0].Members[0]
        if ($c.Modifiers.ToString() -cne 'internal sealed' -or $s -match '\b(set|static|ref|out)\b') { throw 'core modifiers' }
        if (@($c.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -ceq 'private' }).Count -ne 2) { throw 'storage' }
        continue
    }
    $plugin = if ($isPort) { $audit.Port.Parent } else {
        $tree.Members[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $_.Arity -eq 0 -and $null -eq $_.TypeParameterList
        }
    }
    if (@($plugin).Count -ne 1) { throw "notice plugin declaration: $file" }
    $fields = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch 'const|static' })
    if ($isPort) {
        if ($port) { throw 'duplicate TeamRoomPort projection' }
        $port = $audit.Port
    }
    foreach ($f in $fields) {
        if ($f.Declaration.Type.ToString() -ceq 'SteamNoticeCore') {
            if ($isPort -or $owner) { throw 'duplicate owner' }
            $owner = $f.ToString()
        }
    }
    foreach ($m in $plugin.Members) {
        if ($m.Identifier.Text -cin 'SetSteamNotice','DrawSteamNotice','TeamRoomNoticeText','LeaveNetworkSession','ClearPendingSteamJoin','LeaveTeamRoom') {
            $members.Add($m.Identifier.Text,$m.ToString())
        }
    }
}
if (!$owner -or !$core -or !$port -or $members.Count -ne 6) { throw 'projection' }
$fixturePort = $portNoticeMembers.Values -join ' '
$fixtureOwner = "public partial class EtgMultiplayerPlugin { internal struct TeamRoomPort { $fixturePort }"
$foreignLeaf = 'EtgMultiplayerForeignNoticeProbe.cs'
$bad = [ordered]@{
    'legacy-text' = @('class X1 { string steamNotice; }', $bridgeLeaf, 'legacy storage')
    'legacy-until' = @('class X1 { float steamNoticeUntil; }', $bridgeLeaf, 'legacy storage')
    'holder-declaration' = @('class X1 { SteamNoticeCore steamNoticeCore; }', $bridgeLeaf, 'owner')
    'text-assignment' = @('class X1 { void X(){steamNoticeCore.Text="";} }', $bridgeLeaf, 'escape/write')
    'until-by-ref' = @('class X1 { void X(){F(ref steamNoticeCore.Until);} }', $bridgeLeaf, 'escape/write')
    'cultist-qualified-escape' = @("namespace EtgMultiplayer { $fixtureOwner void X(){owner.steamNoticeCore.Clear();} } }", $portLeaf, 'escape/write')
    'cultist-unqualified-clear' = @("namespace EtgMultiplayer { $fixtureOwner void X(){steamNoticeCore.Clear();} } }", $portLeaf, 'escape/write')
    'impostor-team-room-port' = @("namespace EtgMultiplayer { $fixtureOwner } class X1 { internal struct TeamRoomPort { $($portNoticeMembers.ClearNotice) } } }", $portLeaf, 'escape/write')
    'port-unapproved-member' = @("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { internal struct TeamRoomPort { $fixturePort void X(){owner.steamNoticeCore.Clear();} } } }", $portLeaf, 'escape/write')
    'cultist-second-holder' = @("namespace EtgMultiplayer { $fixtureOwner private readonly SteamNoticeCore steamNoticeCore = new SteamNoticeCore(); } }", $portLeaf, 'escape/write')
    'generic-homonym' = @( @(
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin<T> { internal struct TeamRoomPort { $fixturePort } } }",
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { internal struct TeamRoomPort<T> { $fixturePort } } }"
    ), $portLeaf, 'TeamRoomPort declaration')
    'escaped-foreign-identifier' = @( @(
        'class X1 { void X(){st\u0065amNoticeCore.Clear();} }',
        'class X1 { void X(){st\U00000065amNoticeCore.Clear();} }'
    ), $foreignLeaf, "foreign use $foreignLeaf")
}
foreach ($name in $bad.Keys) {
    $inputs,$leaf,$expectedError = $bad[$name]
    foreach ($inputCode in @($inputs)) {
        if ($name -ceq 'escaped-foreign-identifier' -and $inputCode -cmatch $noticeNeedle) {
            throw 'escaped fixture must have no raw notice needle'
        }
        $caught = $false
        try { $null = Read-NoticeAudit $inputCode $leaf } catch { if ($_.Exception.Message -cne $expectedError) { throw }; $caught = $true }
        if (!$caught) { throw "missed $name : $inputCode" }
    }
    Write-Output "C5 negative PASS $name"
}
function ReadNoticeUnit($leaf) {
    $hit=@($files|Where-Object Name -ceq $leaf)
    if ($hit.Count -ne 1) {throw "Notice fixture dependency: $leaf"}
    [IO.File]::ReadAllText($hit[0].FullName)
}
$teamCore=ReadNoticeUnit 'EtgMultiplayerFoyerTeamEntryStateCore.cs'
$view=ReadNoticeUnit 'EtgMultiplayerNetworkMenuJoinViewCore.cs'
function ProjectNoticeMembers($type,[string[]]$names) {
    foreach ($name in $names) {
        $hit = @($type.Members | Where-Object { $_.Identifier.Text -ceq $name -or
            $_.Declaration.Variables.Identifier.Text -ccontains $name })
        if ($hit.Count -ne 1) { throw "Missing or ambiguous notice projection: $name" }
        $hit[0].ToString()
    }
}
$portParts = (ProjectNoticeMembers $port @('owner','TeamRoomPort','MaxGuestSlots','ReconnectHold',
    'Joined','BeginLeave','LeaveConfirmUntil','HostLostAt','NoticeUntil','NoticeText','ClearNotice',
    'InMainMenu','Started','Hosting','IsClient','Slot','Connected','HasSteamLobby','SteamConnectionLost','Now',
    'SteamError','HasManualPeer','GetEnumerator','Text','LeavePacket','SendLeave','NotifyManual','ResetSession',
    'TeardownSteam','ClearSteamJoin','ShowClosed')) -join [Environment]::NewLine
$entry = (Parse (ReadNoticeUnit 'EtgMultiplayerTeamEntry.cs')).Members[0].Members |
    Where-Object { $_.Identifier.Text -ceq 'TeamRoomEntryFlow' }
$flow = (ProjectNoticeMembers $entry @('Open','HostDisconnected','NoticeText','Leave','LeaveSession','Close')) -join [Environment]::NewLine
$code = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
using Room = EtgMultiplayer.EtgMultiplayerPlugin.TeamRoomPort;
class MainMenuFoyerController {} class dfButton {}
namespace EtgMultiplayer {
public sealed class EtgMultiplayerPlugin {
    internal struct TeamRoomPort { $portParts }
    static class TeamRoomEntryFlow { $flow }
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
    bool board, SteamHasLobby, hosting, IsClient=true, HasManualPeer, sessionStarted;
    byte mySlot=1;
    enum LinkState { Connected, Lost }
    LinkState link=LinkState.Connected;
    enum TransportKind { Udp, Steam }
    TransportKind activeTransportKind;
    enum SteamLobbyPhase { Suspended, Reconnecting }
    class Lobby { internal SteamLobbyPhase Phase; }
    Lobby steamLobby;
    static class Foyer { internal static bool DoMainMenu=true; }
    enum NetworkMenuView { Choose }
    class MenuStatus { internal string Text; internal void SetLinkError(string s){} }
    MenuStatus connectionState=new MenuStatus(),networkMenuStatus=new MenuStatus();
    void SetNetworkMenuView(NetworkMenuView v){}
    string steamError, order="";
    float lobbyHostLostAt;
    readonly FoyerTeamEntryStateCore teamEntry=new FoyerTeamEntryStateCore();
    readonly NetworkMenuJoinViewCore networkMenuJoinView=new NetworkMenuJoinViewCore();
    float teamLeaveConfirmUntil { get { return teamEntry.LeaveConfirmUntil; } }
    bool teamRoomJoined { get { return teamEntry.RoomJoined; } }
    bool steamJoining { get { return networkMenuJoinView.Joining; } }
    string steamJoinLobbyTarget { get { return (string)typeof(NetworkMenuJoinViewCore).GetField("steamJoinLobbyTarget",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(networkMenuJoinView); } }
    const float LobbyReconnectHoldSeconds=30f;
    bool SteamBoardActive(){return board;}
    float HudScale(){return 1;}
    static string MenuText(string en,string zh){return en;}
    struct Vector3 { internal static Vector3 zero; }
    internal struct PeerHandle {}
    internal class Peer { internal int assignedSlot; }
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    const int NativeLeaveSendCount=3, MaxPeers=3, MsgLeaveSession=1;
    static byte[] BuildPacket(int n,int b,Vector3 v){return new byte[1];}
    void SendTo(byte[] b,PeerHandle p){}
    void NotifyManualPeerOfLeave(byte[] b){}
    void ResetLocalSessionState(){order+="R";}
    void SteamSessionTeardown(string reason){Check(steamJoining && steamNoticeCore.Text=="new"); order+="T";}
    static int n;
    static void Check(bool ok){n++;if(!ok)throw new Exception("check "+n);}
    public static void Run(){
        EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(), b=new EtgMultiplayerPlugin();
        SteamNoticeCore x=a.steamNoticeCore;
        Check(x.Text=="" && x.Until==0f && !ReferenceEquals(x,b.steamNoticeCore));
        Time.unscaledTime=10;
        a.SetSteamNotice("first",5);
        x.Show(null,99,8); x.Show("",100,8); a.SetSteamNotice("",9);
        Check(x.Text=="first" && x.Until==15);
        a.SetSteamNotice("new",2);
        Check(x.Text=="new" && x.Until==12 && b.steamNoticeCore.Text=="");
        a.SteamHasLobby=true;a.steamError="err";a.link=LinkState.Lost;a.lobbyHostLostAt=8;
        Check(a.TeamRoomNoticeText()=="Host connection lost. Reconnecting: 28s");
        a.link=LinkState.Connected;Check(a.TeamRoomNoticeText()=="err");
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
        Console.WriteLine("C5 checks="+n+" negatives=$($bad.Count) outsideWrites=0 sources=$($files.Count)");
    }
}
}
$core
$teamCore
$view
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
