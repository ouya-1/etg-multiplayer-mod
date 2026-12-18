#requires -Version 7.0
# Gitea #3074: no SDK, network, game process or disk compiler outputs.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = '482c1432b'
$directoryFile = 'src/Networking/EtgMultiplayerSteamDirectory.cs'
$hostFile = 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Previous([string]$path) {
    $lines = git -C $root show "${base}:$path"
    if ($LASTEXITCODE -ne 0) { throw "Missing reference source $base $path" }
    $lines -join [Environment]::NewLine
}
function ParseTree([string]$source, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse, $name)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    ,$tree
}
$index = @{}
function Nodes([string]$path) {
    if (!$index.ContainsKey($path)) {
        $index[$path] = @((ParseTree (Source $path) $path).GetRoot().DescendantNodes())
    }
    $index[$path]
}
function Definition([string]$path, [string]$kind, [string]$name) {
    $matches = @(Nodes $path | Where-Object {
        if ($_.GetType().Name -cne $kind) { return $false }
        if ($kind -eq 'FieldDeclarationSyntax') { return @($_.Declaration.Variables.Identifier.ValueText) -ccontains $name }
        $_.Identifier.ValueText -ceq $name
    })
    if ($matches.Count -ne 1) { throw "Expected one production $kind $name in $path; got $($matches.Count)" }
    $matches[0].ToString()
}
function PortContracts($unit) {
    $unit.DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'MethodDeclarationSyntax' -and
        ($_.Identifier.ValueText -match '(Prefix|Postfix|Transpiler|Finalizer)$' -or
         $_.ToString() -match '\b(TryPatch|HarmonyMethod|Patch)\s*[<(]')
    } | ForEach-Object { $_.ToString().Replace("`r`n","`n") }
}
$oldDir = Previous $directoryFile
$oldHost = Previous $hostFile
$newDir = Source $directoryFile
$newHost = Source $hostFile
$d0 = (ParseTree $oldDir 'base directory').GetRoot()
$d1 = (ParseTree $newDir 'candidate directory').GetRoot()
$h0 = (ParseTree $oldHost 'base host').GetRoot()
$h1 = (ParseTree $newHost 'candidate host').GetRoot()
if ((@($d0.Usings | ForEach-Object ToString) -join '|') -cne (@($d1.Usings | ForEach-Object ToString) -join '|') -or
    (@($h0.Usings | ForEach-Object ToString) -join '|') -cne (@($h1.Usings | ForEach-Object ToString) -join '|')) { throw 'using context changed' }
if ((@(PortContracts $h0) -join "`n") -cne (@(PortContracts $h1) -join "`n") -or @(PortContracts $d1).Count -ne 0) { throw 'Harmony contract moved' }
$domain = @($d1.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'SteamDirectoryCoordinator' })
if ($domain.Count -ne 1 -or $domain[0].Modifiers.ToString() -cne 'internal sealed' -or
    $domain[0].Parent.GetType().Name -ne 'NamespaceDeclarationSyntax' -or $domain[0].Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $newDir -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'standalone directory type missing' }
$begin = $newHost.IndexOf('        #region Steam directory host ports', [StringComparison]::Ordinal)
if ($begin -lt 0) { throw 'typed ports not found' }
$end = $newHost.IndexOf('        #endregion', $begin, [StringComparison]::Ordinal)
if ($end -lt 0) { throw 'incomplete typed ports' }
$ports = $newHost.Substring($begin,$end-$begin) -replace '(?m)^\s*#region[^\n]*',''
$hostUsings = @($h1.Usings | ForEach-Object ToString) -join "`n"
$projectedHost = $hostUsings + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $ports + "`n} }"
$common = [Collections.Generic.List[string]]::new()
foreach ($path in @('src/Session/EtgMultiplayerLobbyRemoval.cs','src/Session/EtgMultiplayerConnectionStateCore.cs',
    'src/Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs','src/Gameplay/ItemsAndOther/UI/EtgMultiplayerNetworkMenuJoinViewCore.cs',
    'src/Networking/EtgMultiplayerSteamParticipantBindings.cs','src/Networking/EtgMultiplayerSteamRoomDirectoryVisibilityCore.cs',
    'src/Networking/EtgMultiplayerSteamRoomDispositionCore.cs','src/Networking/EtgMultiplayerJoinClockCore.cs',
    'src/Networking/EtgMultiplayerSteamRejoinRules.cs','src/Networking/SteamRoomListing.cs','src/Networking/SteamDirectoryLocations.cs')) {
    $common.Add((Source $path))
}
$lobby = 'src/Networking/EtgMultiplayerSteamLobby.cs'
$transport = 'src/Networking/EtgMultiplayerTransport.cs'
$protocol = 'src/Networking/EtgMultiplayerProtocol.cs'
$sharedTypes = @(
    foreach ($name in @('SteamAdmission','SteamLobbyPhase','SteamJoinDecision')) { Definition $lobby EnumDeclarationSyntax $name }
    Definition $lobby ClassDeclarationSyntax SteamLobbySession
    Definition $lobby ClassDeclarationSyntax SteamLobbyMetadata
    Definition $lobby StructDeclarationSyntax SteamLobbyDecision
    Definition $transport StructDeclarationSyntax PeerHandle
    Definition $transport EnumDeclarationSyntax SteamBackendKind
    Definition $transport ClassDeclarationSyntax SteamTransportCapabilities
) -join "`n"
$common.Add(("using System; using System.Net; using System.Globalization; using System.Collections.Generic; using System.Text;`n" +
    "namespace EtgMultiplayer { $sharedTypes }"))
$wireConsts = @(foreach ($name in @('Revision','CompatibilityRevision','Magic')) { Definition $protocol FieldDeclarationSyntax $name }) -join "`n"
$readGuid = Definition $protocol MethodDeclarationSyntax ReadGuid
$projectile='src/Networking/EtgMultiplayerProjectileWire.cs'
$writers = @(Definition $projectile StructDeclarationSyntax FloatBits
    foreach ($name in @('WriteUInt16','WriteUInt32','WriteSingle')) { Definition $projectile MethodDeclarationSyntax $name }) -join "`n"
$pluginDeps = @(Definition 'src/Runtime/EtgMultiplayerMod.cs' MethodDeclarationSyntax WritePacketHeader
    Definition 'src/Session/EtgMultiplayerIdentity.cs' MethodDeclarationSyntax ReadParticipantId
    foreach ($name in @('Magic','MsgLeaveSession')) { Definition 'src/Runtime/EtgMultiplayerMod.cs' FieldDeclarationSyntax $name }
    foreach ($name in @('MsgHello','ProtocolRevision')) { Definition 'src/Session/EtgMultiplayerIdentity.cs' FieldDeclarationSyntax $name }
    Definition 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobby.cs' FieldDeclarationSyntax MsgLobbyKick
    Definition 'src/Session/EtgMultiplayerSession.cs' FieldDeclarationSyntax MsgReject
    Definition 'src/Session/EtgMultiplayerRecoveryState.cs' FieldDeclarationSyntax RecoveryFormat) -join "`n"
$common.Add("using System; using System.Runtime.InteropServices; using UnityEngine;
namespace HarmonyLib { internal struct NamespaceOnly {} }
namespace EtgMultiplayer { public static class WireProtocol { $wireConsts }
internal static class EnvelopeCodec { $readGuid }
internal static class ProjectileWire { $writers }
public partial class EtgMultiplayerPlugin { $pluginDeps } }")
$common.Add(@'
using System;
using System.Collections.Generic;
using Steamworks;

public sealed class MainMenuFoyerController {}
public sealed class dfButton {}
public static class Foyer { public static bool DoMainMenu = true; }
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsPaused;
    public int Menus, Unpauses;
    public void LoadMainMenu() { Menus++; }
    public void ForceUnpause() { IsPaused = false; Unpauses++; }
}
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
    public static class Mathf { public static float Min(float a, float b) { return Math.Min(a, b); } }
}
namespace Steamworks
{
    public struct CSteamID { public ulong m_SteamID; public CSteamID(ulong n) { m_SteamID = n; } }
    public struct LobbyMatchList_t { public uint m_nLobbiesMatching; }
    public struct LobbyDataUpdate_t { public ulong m_ulSteamIDLobby; public byte m_bSuccess; }
    public struct GameID { public uint AppID() { return 1; } }
    public struct FriendGameInfo_t { public GameID m_gameID; public CSteamID m_steamIDLobby; }
    public struct SteamAPICall_t { public int Index; }
    public enum EFriendRelationship { None, k_EFriendRelationshipFriend }
    public enum EFriendFlags { k_EFriendFlagImmediate }
    public enum ELobbyComparison { k_ELobbyComparisonEqual }
    public enum ELobbyDistanceFilter { k_ELobbyDistanceFilterClose, k_ELobbyDistanceFilterWorldwide }
    public enum ELobbyType { k_ELobbyTypePublic, k_ELobbyTypeFriendsOnly }
    public sealed class CallResult<T>
    {
        // Captured replies remain callable so the production generation/busy checks, not the fake, decide.
        public static readonly List<Action<T,bool>> Replies = new List<Action<T,bool>>();
        public int Cancellations;
        public static CallResult<T> Create() { return new CallResult<T>(); }
        public void Set(SteamAPICall_t call, Action<T,bool> reply) { Replies.Add(reply); }
        public void Cancel() { Cancellations++; }
    }
    public sealed class Callback<T>
    {
        public Action<T> Notify; public bool Active = true;
        public static Callback<T> Create(Action<T> reply) { return new Callback<T> { Notify = reply }; }
        public void Unregister() { Active = false; }
    }
    public static class SteamUtils { public static uint GetAppID() { return 1; } }
    public static class SteamFriends
    {
        public static ulong FriendRoom;
        public static EFriendRelationship GetFriendRelationship(CSteamID id) { return EFriendRelationship.None; }
        public static string GetFriendPersonaName(CSteamID id) { return "Local"; }
        public static int GetFriendCount(EFriendFlags flags) { return FriendRoom == 0 ? 0 : 1; }
        public static CSteamID GetFriendByIndex(int index, EFriendFlags flags) { return new CSteamID(900); }
        public static bool GetFriendGamePlayed(CSteamID id, out FriendGameInfo_t game)
        { game = new FriendGameInfo_t { m_steamIDLobby = new CSteamID(FriendRoom) }; return true; }
    }
    public static class SteamMatchmaking
    {
        public static readonly Dictionary<ulong,ulong[]> Members = new Dictionary<ulong,ulong[]>();
        private static readonly Dictionary<string,string> Fields = new Dictionary<string,string>();
        public static ulong[] Results = new ulong[0];
        public static int Queries, Enumerations, DataRequests;
        public static int GetNumLobbyMembers(CSteamID lobby) { Enumerations++; return Members[lobby.m_SteamID].Length; }
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int i) { return new CSteamID(Members[lobby.m_SteamID][i]); }
        public static CSteamID GetLobbyOwner(CSteamID lobby) { return GetLobbyMemberByIndex(lobby, 0); }
        public static int GetLobbyMemberLimit(CSteamID lobby) { return 4; }
        public static string GetLobbyData(CSteamID lobby, string key)
        { string v; return Fields.TryGetValue(lobby.m_SteamID + ":" + key, out v) ? v : ""; }
        public static bool SetLobbyData(CSteamID lobby, string key, string value)
        { Fields[lobby.m_SteamID + ":" + key] = value; return true; }
        public static bool DeleteLobbyData(CSteamID lobby, string key) { return Fields.Remove(lobby.m_SteamID + ":" + key); }
        public static bool SetLobbyJoinable(CSteamID lobby, bool open) { return true; }
        public static bool SetLobbyType(CSteamID lobby, ELobbyType type) { return true; }
        public static void LeaveLobby(CSteamID id) {}
        public static bool RequestLobbyData(CSteamID lobby) { DataRequests++; return true; }
        public static CSteamID GetLobbyByIndex(int i) { return new CSteamID(Results[i]); }
        public static SteamAPICall_t RequestLobbyList() { return new SteamAPICall_t { Index = ++Queries }; }
        public static void AddRequestLobbyListStringFilter(string key,string val, ELobbyComparison cmp) {}
        public static void AddRequestLobbyListFilterSlotsAvailable(int slots) {}
        public static void AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter distance) {}
        public static void AddRequestLobbyListResultCountFilter(int count) {}
    }
}
namespace EtgMultiplayer
{
    internal sealed class SteamDirectoryPing
    {
        internal string LocalMarker(string root) { return ""; }
        internal int Estimate(string a, string b, string root) { return -1; }
        internal void Dispose() {}
    }
    internal sealed class LocalPresence { internal int Clears; internal void Clear() { Clears++; } }
}
'@)
$common.Add(@'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Steamworks;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting, IsClient, sessionStarted, lobbyReturning, teamEntryCommitted, allowMidRunJoin;
        private byte lobbyStage;
        private uint lobbyEpoch = 0x01020304;
        private PeerHandle manualPeer = new PeerHandle { id = 10 };
        private SteamLobbySession steamLobby = new SteamLobbySession(true);
        private CSteamID steamLobbyId;
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly SteamRoomDispositionCore steamRoomDisposition = new SteamRoomDispositionCore();
        private readonly LocalPresence steamRoomPresence = new LocalPresence();
        private readonly EtgMultiplayerConnectionStateCore connectionState = new EtgMultiplayerConnectionStateCore();
        private readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
        private readonly NetworkMenuJoinViewCore networkMenuJoinView = new NetworkMenuJoinViewCore();
        private readonly EtgMultiplayerJoinClockCore joinClock = new EtgMultiplayerJoinClockCore();
        private string steamError { get { return steamRoomDisposition.Error; } }
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<int> destinations = new List<int>();
        private readonly List<string> calls = new List<string>();
        private readonly Dictionary<int,string> steamPeers = new Dictionary<int,string>();
        private bool SteamHasLobby { get { return steamLobbyId.m_SteamID != 0; } }
        private bool SteamIsHostSide() { return hosting && !IsClient; }
        internal static SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        internal static string ActiveSteamTransportCapability { get { return SteamTransportCapabilities.Sockets; } }
        private string SteamAvailabilityDetail() { return "unavailable"; }
        private static string SteamSocketsBridgeRoot() { return ""; }
        private static string OwnSteamId() { return ClientId.ToString(CultureInfo.InvariantCulture); }
        private uint LocalContentFingerprint() { return 0x12345678; }
        private bool IsSteamPeerHandle(PeerHandle h) { return steamPeers.ContainsKey(h.id); }
        private string SteamIdOfPeer(PeerHandle h) { return steamPeers[h.id]; }
        private static string MenuText(string english, string chinese) { return english; }
        private bool MidRunJoinAllowedInCurrentScene() { return true; }
        private int OccupiedRunSeats() { return 2; }
        internal byte GetAuthoritativeLobbyDifficultyPresetCode() { return 1; }
        private void ForgetSteamPeerRecord(string id) { calls.Add("forget:" + id); }
        private void ReleaseRecoveryProtection() { calls.Add("release"); }
        private void ResetLocalSessionState() { calls.Add("reset"); sessionAdmission.EndAdmissionAttempt(); }
        private void SteamSessionTeardown(string reason) { calls.Add("teardown:" + reason); }
        private void LogBoth(string msg) { calls.Add("log:" + msg); }
        private void SendTo(byte[] packet, PeerHandle h) { sent.Add(packet); destinations.Add(h.id); }
        private void RefreshSteamRoster() {}
        private void SetSteamNotice(string text, float seconds) {}
        private void InstallSteamBridge() {}
        private bool BeginSteamJoinLobby(string id) { calls.Add("join:" + id); return true; }
        private enum NetworkMenuView { Connecting }
        private void SetNetworkMenuView(NetworkMenuView view) { calls.Add("view:" + view.ToString()); }
        private static bool IsCompletePacket(byte[] data, int offset, int count)
        { return data != null && count == 40 && offset >= 0 && offset <= data.Length - count; }

        private const ulong HostId = 10000000000000001UL, ClientId = 10000000000000002UL, Third = 10000000000000003UL;
        private const ulong A = 20000000000000001UL, B = 20000000000000002UL;
        private static int positives, negatives;
        private static void Check(bool ok, string name) { if (!ok) throw new Exception("positive: " + name); positives++; }
        private static void Reject(bool ok, string name) { if (!ok) throw new Exception("negative: " + name); negatives++; }
        private static string S(ulong id) { return id.ToString(CultureInfo.InvariantCulture); }
        private static string Meta()
        {
            return new SteamLobbyMetadata { Protocol = WireProtocol.CompatibilityRevision, Recovery = RecoveryFormat,
                ContentHash = "12345678", HostSteamId = S(HostId), SessionLabel = "room",
                TransportCapability = ActiveSteamTransportCapability, Joinable = true }.Serialize();
        }
        private static void Seed(ulong lobby, params ulong[] ids)
        {
            CSteamID key = new CSteamID(lobby); SteamMatchmaking.Members[lobby] = ids;
            SteamMatchmaking.SetLobbyData(key, SteamLobbyMetadata.Key, Meta());
            SteamMatchmaking.SetLobbyData(key, "etgm_mod", "etg-multiplayer");
            SteamMatchmaking.SetLobbyData(key, "etgm_discovery", "1");
            SteamMatchmaking.SetLobbyData(key, "etgm_phase", "lobby");
            SteamMatchmaking.SetLobbyData(key, "etgm_visibility", "public");
            SteamMatchmaking.SetLobbyData(key, "etgm_name", "test-" + S(lobby));
        }
        private void Scope(ulong lobby, bool host)
        {
            hosting = host; IsClient = !host; steamLobbyId = new CSteamID(lobby);
            if (host) {
                int operation = steamLobby.BeginCreateLobby(S(HostId));
                Check(steamLobby.HandleLobbyCreated(operation,true,S(lobby)) && steamLobby.NoteHostSessionStarted(),"host lobby ready");
            } else {
                int operation = steamLobby.BeginJoinLobby(S(lobby));
                Check(steamLobby.HandleLobbyEnter(operation,true,S(lobby),Meta(),2,
                    WireProtocol.CompatibilityRevision,RecoveryFormat,"12345678",ActiveSteamTransportCapability).OpenTransport,"client lobby ready");
                steamLobby.NoteTransportOpened(true,"test");
            }
            steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Public);
        }
        private static byte[] Ack(byte[] packet, Guid attempt)
        { byte[] data=(byte[])packet.Clone(); data[4]=MsgLobbyKick; data[6]=1; attempt.ToByteArray().CopyTo(data,24); return data; }
        private static void Removal(EtgMultiplayerPlugin h, EtgMultiplayerPlugin c)
        {
            Time.unscaledTime = 10f;
            Guid id=Guid.NewGuid(), other=Guid.NewGuid(), wrong=Guid.NewGuid();
            c.sessionAdmission.BeginAdmissionAttempt(); Guid attempt=c.admissionAttemptId;
            PeerHandle peer=new PeerHandle { id=7 };
            h.steamPeers[7]=S(ClientId); c.steamPeers[7]=S(Third);
            h.QueueLobbyRemoval(Guid.Empty,attempt,peer,2,false);
            h.QueueLobbyRemoval(id,Guid.Empty,peer,2,false);
            Reject(h.sent.Count==0 && h.pendingLobbyRemovals.Count==0,"empty identity/attempt");
            h.QueueLobbyRemoval(id,attempt,peer,2,false);
            byte[] kick=h.sent[0];
            Check(h.sent.Count==1 && h.destinations[0]==7 && h.SteamRemovalPending(S(ClientId)),"host queues one removal");
            Check(kick.Length==40 && BitConverter.ToUInt32(kick,0)==Magic && kick[4]==MsgLobbyKick && kick[5]==0
                && kick[6]==0 && kick[7]==ProtocolRevision && BitConverter.ToUInt32(kick,8)==h.lobbyEpoch
                && kick[12]==2 && ReadParticipantId(kick,24)==attempt,"40 byte kick envelope");
            Reject(!c.HasPendingLobbyRemovalForHandle(peer),"host queue does not populate client");
            h.QueueLobbyRemoval(id,attempt,peer,2,false);
            Reject(h.sent.Count==1 && h.pendingLobbyRemovals.Count==1,"duplicate removal does not resend");
            c.QueueLobbyRemoval(other,wrong,peer,3,true);
            Check(c.sent.Count==1 && c.sent[0][4]==MsgReject && c.sent[0][6]==RejectReasonRemoved
                && c.sent[0][7]==ProtocolRevision && c.sent[0][12]==3 && c.SteamRemovalPending(S(Third)),"separate reject record");
            Time.unscaledTime=10.49f; h.TickLobbyRemovals();
            Reject(h.sent.Count==1,"host not due");
            Time.unscaledTime=10.5f; h.TickLobbyRemovals(); c.TickLobbyRemovals();
            Check(h.sent.Count==2 && Object.ReferenceEquals(kick,h.sent[1]),"host retry at half second");
            Reject(c.sent.Count==1,"client tick does not send");
            Reject(!c.HandleRemovedPeerPacket(Ack(kick,attempt),peer) && c.pendingLobbyRemovals.Count==1,"client cannot finish host ack");
            Check(h.HandleRemovedPeerPacket(Ack(kick,wrong),peer),"consume unrelated ack on removed handle");
            Reject(h.HasPendingLobbyRemovalForHandle(peer),"wrong attempt must not finish");
            h.AcceptLobbyRemoval(kick); c.AcceptLobbyRemoval(Ack(kick,wrong));
            Reject(h.sent.Count==2 && c.sent.Count==1 && c.admissionAttemptId==attempt,"wrong side or wrong attempt cannot remove");
            GameManager.Instance.IsPaused=true;
            c.AcceptLobbyRemoval(kick);
            Check(c.sent.Count==4 && c.destinations[1]==10 && c.destinations[2]==10 && c.destinations[3]==10
                && c.sent[1][4]==MsgLobbyKick && c.sent[1][6]==1 && kick[6]==0 && ReadParticipantId(c.sent[1],24)==attempt,"three acks to host without editing kick");
            Check(string.Join("|",c.calls.ToArray())=="release|reset|teardown:removed-from-lobby|log:LOBBY_REMOVED terminal; automatic retries stopped."
                && c.connectionState.LinkError=="Removed by room host." && c.sessionAdmission.ReopenNetworkMenuAfterLeave
                && GameManager.Instance.Menus==1 && GameManager.Instance.Unpauses==1,"teardown order and menu state");
            c.AcceptLobbyRemoval(kick);
            Reject(c.sent.Count==4 && c.admissionAttemptId==Guid.Empty && GameManager.Instance.Menus==1,"duplicate terminal packet");
            Check(h.HandleRemovedPeerPacket(c.sent[1],peer) && !h.HasPendingLobbyRemovalForHandle(peer)
                && h.calls.Count==1 && h.calls[0]=="forget:"+S(ClientId),"matching ack finishes the host entry");
            Reject(c.HasPendingLobbyRemovalForHandle(peer) && c.SteamRemovalPending(S(Third)),"host finish cannot remove client record");
            h.FinishLobbyRemoval(id);
            Reject(h.calls.Count==1,"duplicate finish cannot forget twice");
            c.FinishLobbyRemoval(other);
            Check(!c.HasPendingLobbyRemovalForHandle(peer) && c.calls[c.calls.Count-1]=="forget:"+S(Third),"client explicit finish uses client records");
            h.QueueLobbyRemoval(id,attempt,peer,1,false); c.QueueLobbyRemoval(other,wrong,peer,3,true);
            c.ClearLobbyRemovals();
            Check(c.pendingLobbyRemovals.Count==0 && h.pendingLobbyRemovals.Count==1,"client clear is local");
            h.ClearLobbyRemovals();
            Check(h.pendingLobbyRemovals.Count==0 && !h.SteamRemovalPending(S(ClientId)),"host clear");
        }

        private static void Membership(EtgMultiplayerPlugin h, EtgMultiplayerPlugin c)
        {
            Time.unscaledTime=20f;
            Check(h.RefreshSteamMembership() && h.IsActualSteamMember(S(ClientId)) && h.IsExpectedSteamMember(S(ClientId)),"host snapshot");
            Check(c.RefreshSteamMembership() && c.IsExpectedSteamMember(S(HostId)),"client expects its host");
            Reject(!c.IsExpectedSteamMember(S(ClientId)) && !h.IsExpectedSteamMember(S(HostId)),"opposite role");
            int reads=SteamMatchmaking.Enumerations;
            Reject(!h.IsExpectedSteamMember("0"+S(ClientId)) && SteamMatchmaking.Enumerations==reads,"noncanonical membership and cached lookup");
            h.lobbyRemovedSteamIds.Add(S(ClientId));
            byte[] ordinary=new byte[40]; ordinary[4]=0x10;
            Reject(!h.IsExpectedSteamMember(S(ClientId)) && !h.SteamPacketAuthorized(ClientId,ordinary,0,40),"removed ID denied ordinary traffic");
            Check(h.IsSteamControlPeer(S(ClientId)),"host may finish a removal");
            Reject(c.lobbyRemovedSteamIds.Count==0 && c.IsExpectedSteamMember(S(HostId)),"removed set did not escape owner");
            h.lobbyRemovedSteamIds.Clear();
            Guid identity=Guid.NewGuid(); PeerHandle p=new PeerHandle {id=7};
            Check(h.BindSteamParticipant(p,identity,1) && h.steamLobby.SlotOf(S(ClientId))==1,"real lobby binding");
            h.ReleaseSteamParticipant(identity);
            Check(h.steamLobby.SlotOf(S(ClientId))<0,"release real binding");
            // A generation change in the same lobby must preempt the 1 s throttle.
            int old=h.steamLobby.OperationGeneration;
            Seed(A,HostId,Third); h.Scope(A,true);
            Check(h.steamLobby.OperationGeneration!=old && h.IsActualSteamMember(S(Third)),"new operation refreshes immediately");
            Reject(!h.IsExpectedSteamMember(S(ClientId)),"stale member in earlier operation");
            // Switch only the lobby id, then only the session object, without advancing the clock.
            Seed(B,HostId,ClientId); h.steamLobbyId=new CSteamID(B);
            Check(h.IsActualSteamMember(S(ClientId)),"new lobby id refreshes immediately");
            Reject(!h.IsActualSteamMember(S(Third)),"prior-lobby member not retained");
            Seed(B,HostId,Third); h.steamLobby=new SteamLobbySession(true); h.Scope(B,true);
            Check(h.IsExpectedSteamMember(S(Third)),"replacement session snapshot");
            Seed(B,HostId,ClientId);
            Check(h.IsActualSteamMember(S(Third)) && !h.IsActualSteamMember(S(ClientId)),"membership throttle");
            Time.unscaledTime=21f;
            Check(h.IsExpectedSteamMember(S(ClientId)) && !h.IsActualSteamMember(S(Third)),"membership refresh at one second");
            h.steamDirectoryVisibility.InvalidateMembership();
            Check(h.RefreshSteamMembership(ClientId) && h.steamMembershipOrder.Count==1,"explicit departure excluded even in old SDK roster");
            Reject(!h.steamMembershipSnapshot.ContainsKey(ClientId),"removed SDK member excluded");
            h.ClearSteamParticipantBindings();
            Check(h.steamRoomPresence.Clears==1 && c.steamRoomPresence.Clears==0,"clear presence on current owner");
        }

        private static void Directory(EtgMultiplayerPlugin h, EtgMultiplayerPlugin c)
        {
            Time.unscaledTime=100f; Seed(A,HostId,ClientId); Seed(B,HostId,Third);
            SteamMatchmaking.Results=new ulong[]{B,A};
            h.steamDirectoryVisibility.ShowDirectory();
            Check(h.directoryRevision==0 && h.directoryCompletedAt==-1f && h.directoryCompletedClock=="","fresh completion markers");
            h.RequestSteamDirectory(true); c.RequestSteamDirectory(true);
            var replies=CallResult<LobbyMatchList_t>.Replies;
            var old=replies[0]; var client=replies[1];
            var hr=h.steamDirectoryTailState.directoryDataUpdate;
            var cr=c.steamDirectoryTailState.directoryDataUpdate;
            Check(h.directoryBusy && c.directoryBusy && !Object.ReferenceEquals(hr,cr),"independent registrations");
            h.RequestSteamDirectory(true); var current=replies[2];
            Check(replies.Count==3 && Object.ReferenceEquals(hr,h.steamDirectoryTailState.directoryDataUpdate),"forced requery reuses own callback");
            var two=new LobbyMatchList_t { m_nLobbiesMatching=2 };
            old(two,true);
            Reject(h.directoryBusy && h.directoryRevision==0 && h.directoryError=="" && c.directoryBusy,"stale-generation query callback");
            current(two,false);
            DateTime clock;
            Check(!h.directoryBusy && h.directoryRevision==1 && h.directoryCompletedAt==100f
                && DateTime.TryParseExact(h.directoryCompletedClock,"HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out clock)
                && !h.directoryStale && h.directoryError=="","completed timestamp clock revision");
            Check(h.directoryRooms.Count==2 && h.directoryRooms[0].Id==S(A) && h.directoryRooms[1].Id==S(B)
                && h.directoryRooms[0].Joinable && h.directoryRooms[0].Proto==WireProtocol.CompatibilityRevision,"verified and sorted rows");
            Reject(c.directoryRooms.Count==0 && c.directoryRevision==0 && c.directoryBusy,"host completion cannot complete client");
            string marker=h.directoryCompletedClock; Time.unscaledTime=101f; current(two,false); current(two,true);
            Reject(h.directoryRevision==1 && h.directoryCompletedAt==100f && h.directoryCompletedClock==marker && h.directoryError=="","duplicate completion/failure");
            client(two,true);
            Check(!c.directoryBusy && c.directoryError!="" && !c.directoryStale && c.directoryRevision==0 && h.directoryError=="","failure on client only");
            Time.unscaledTime=114.999f; h.TickSteamDirectory();
            Reject(replies.Count==3 && !h.directoryBusy,"no directory refresh before 15 s");
            Time.unscaledTime=115f; h.TickSteamDirectory();
            Check(h.directoryBusy && replies.Count==4,"automatic refresh at 15 s");
            Time.unscaledTime=125f; h.TickSteamDirectory();
            Check(!h.directoryBusy && h.directoryStale && h.directoryRooms.Count==2 && h.directoryRevision==1
                && h.directoryCompletedAt==100f && h.directoryCompletedClock==marker,"timeout retains rows and last good markers");
            replies[3](two,false);
            Reject(h.directoryStale && h.directoryRevision==1,"late completion after timeout");
            h.CancelSteamDirectory();
            Check(!hr.Active && cr.Active && h.steamDirectoryTailState.directoryDataUpdate==null,"unregister only owned callback");
            h.directoryFriends=true; h.directoryNearby=true; h.directoryOnlyJoinable=true; h.directoryOnlyCompatible=true;
            Reject(!c.directoryFriends && !c.directoryNearby && !c.directoryOnlyJoinable && !c.directoryOnlyCompatible,"option state isolated");
            SteamFriends.FriendRoom=A; h.RequestSteamDirectory(true); var friend=h.steamDirectoryTailState.directoryDataUpdate;
            Check(friend!=hr && friend.Active && h.directoryBusy && h.steamDirectoryTailState.directoryPending.Contains(A),"new friend query and callback");
            friend.Notify(new LobbyDataUpdate_t {m_ulSteamIDLobby=B,m_bSuccess=1});
            Reject(h.directoryBusy && h.directoryRevision==1,"unrequested friend lobby callback");
            friend.Notify(new LobbyDataUpdate_t {m_ulSteamIDLobby=A,m_bSuccess=1});
            Check(!h.directoryBusy && !h.directoryStale && h.directoryRevision==2 && h.directoryCompletedAt==125f && h.directoryRooms.Count==1,"friend query completes exactly once");
            friend.Notify(new LobbyDataUpdate_t {m_ulSteamIDLobby=A,m_bSuccess=1});
            Reject(h.directoryRevision==2 && h.directoryRooms.Count==1,"duplicate friend update");
            h.JoinDirectoryRoom(S(B));
            friend.Notify(new LobbyDataUpdate_t {m_ulSteamIDLobby=A,m_bSuccess=1});
            Reject(h.directoryJoinTarget==S(B) && !h.networkMenuJoinView.Joining,"wrong join target");
            friend.Notify(new LobbyDataUpdate_t {m_ulSteamIDLobby=B,m_bSuccess=1});
            Check(h.directoryJoinTarget=="" && h.networkMenuJoinView.Joining && h.networkMenuJoinView.FromBrowser
                && h.joinClock.ConnectStarted==125f && !c.networkMenuJoinView.Joining && h.calls[h.calls.Count-1]=="view:Connecting","join accepted on correct owner and UI clock");
            h.CancelSteamDirectory(); c.CancelSteamDirectory();
            Check(!cr.Active && !friend.Active && !h.steamDirectoryVisibility.DirectoryVisible,"final cancellations");
        }

        private static void Census(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c)
        {
            Type t=typeof(EtgMultiplayerPlugin); const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var service=t.GetField("steamDirectory",flags);
            foreach (string name in new string[]{"pendingLobbyRemovals","directoryRooms","steamMembershipSnapshot","steamMembershipOrder","steamMembershipNames","steamDirectoryTailState"}) {
                FieldInfo field=t.GetField(name,flags);
                Check(field!=null && field.IsInitOnly && field.GetValue(h)!=null && !Object.ReferenceEquals(field.GetValue(h),field.GetValue(c)),"per-instance census root "+name);
                if(service!=null) {
                    object domain=service.GetValue(h); var original=domain.GetType().GetField(name,flags);
                    if(original==null || !Object.ReferenceEquals(original.GetValue(domain),field.GetValue(h)))
                        throw new Exception("read-only view is not the actual service collection: "+name);
                }
            }
            Type tail=t.GetField("steamDirectoryTailState",flags).FieldType;
            Check(tail.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+SteamDirectoryTailState"
                && tail.GetField("directoryPending",flags).FieldType==typeof(HashSet<ulong>)
                && tail.GetField("directoryIncoming",flags).FieldType==typeof(List<SteamRoomListing>),"two allowlisted nested census leaves");
        }
        public static string RunDirectoryCases()
        {
            var h=new EtgMultiplayerPlugin(); var c=new EtgMultiplayerPlugin();
            Seed(A,HostId,ClientId); h.Scope(A,true); c.Scope(A,false);
            Census(h,c); Removal(h,c); Membership(h,c); Directory(h,c);
            return "positive="+positives+"; negative="+negatives+"; wire="+ProtocolRevision+"; compat="+WireProtocol.CompatibilityRevision+"; removal=40B";
        }
    }
}
'@)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$compile = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
function RunCases([string]$label, [string[]]$extra) {
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($unit in (@($common) + $extra)) {
        $trees.Add((ParseTree $unit "$label-$($trees.Count).cs"))
    }
    $assembly = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("DirectoryW2103$label", $trees.ToArray(), $refs, $compile)
    $bytes = [IO.MemoryStream]::new()
    try {
        $result=$assembly.Emit($bytes)
        if (!$result.Success) { throw (@($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
        $type = [Reflection.Assembly]::Load($bytes.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        try { $type.GetMethod('RunDirectoryCases').Invoke($null,$null) }
        catch { throw "$label : $($_.Exception.GetBaseException().Message)" }
    } finally { $bytes.Dispose() }
}
$before = RunCases Baseline @($oldDir)
$after = RunCases Candidate @($newDir,$projectedHost)
if ($before -cne $after) { throw "Differential failure: $before / $after" }
Write-Output "PASS W21-03 CSharp5 in-memory: baseline $before"
Write-Output "PASS W21-03 CSharp5 in-memory: candidate $after; 2 isolated owners; existing Harmony methods/registrations and both using lists unchanged"
