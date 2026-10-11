// Offline witnesses: compile unchanged product sources and selected exact methods.
// SDK and Unity boundaries are fakes. No real Steam process, account or game is used.
using System;
using System.Collections.Generic;
using EtgMultiplayer;
using Steamworks;

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
}

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }
    public enum EP2PSend { k_EP2PSendReliable, k_EP2PSendUnreliableNoDelay }
    public enum EResult { k_EResultOK }
    public enum EChatRoomEnterResponse { k_EChatRoomEnterResponseSuccess = 1 }
    public struct SteamAPICall_t { }
    public struct LobbyCreated_t { public EResult m_eResult; public ulong m_ulSteamIDLobby; }
    public struct LobbyEnter_t
    {
        public uint m_EChatRoomEnterResponse;
        public ulong m_ulSteamIDLobby;
        public bool m_bLocked;
    }
    public struct P2PSessionRequest_t { public CSteamID m_steamIDRemote; }
    public struct P2PSessionConnectFail_t
    {
        public CSteamID m_steamIDRemote;
        public byte m_eP2PSessionError;
    }
    public struct P2PSessionState_t
    {
        public byte m_bConnectionActive, m_bConnecting, m_eP2PSessionError, m_bUsingRelay;
        public int m_nBytesQueuedForSend, m_nPacketsQueuedForSend;
        public uint m_nRemoteIP;
        public ushort m_nRemotePort;
    }
    public sealed class FakeCallResult { public void Set(SteamAPICall_t call) { } }
    public static class SteamMatchmaking
    {
        public static string Metadata;
        public static SteamAPICall_t JoinLobby(CSteamID id) { return new SteamAPICall_t(); }
        public static string GetLobbyData(CSteamID id, string key) { return Metadata; }
        public static int GetNumLobbyMembers(CSteamID id) { return 2; }
    }
    public static class SteamNetworking
    {
        public static int Accepts, Closes;
        public static uint HeadBytes;
        public static bool AcceptP2PSessionWithUser(CSteamID id) { Accepts++; return true; }
        public static bool CloseP2PSessionWithUser(CSteamID id) { Closes++; return true; }
        public static bool IsP2PPacketAvailable(out uint size, int channel)
        {
            size = channel == 0 ? HeadBytes : 0;
            return size > 0;
        }
        public static bool ReadP2PPacket(byte[] buffer, uint size, out uint read, out CSteamID id, int channel)
        {
            id = new CSteamID(76561198000000002UL);
            read = HeadBytes;
            if (size < HeadBytes) return false;
            HeadBytes = 0;
            return true;
        }
        public static bool SendP2PPacket(CSteamID id, byte[] data, uint size, EP2PSend type, int channel)
        {
            return true;
        }
        public static bool GetP2PSessionState(CSteamID id, out P2PSessionState_t state)
        {
            state = new P2PSessionState_t();
            return true;
        }
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const int Revision = 64; }
    public partial class EtgMultiplayerPlugin
    {
        private SteamLobbySession steamLobby;
        private int steamOperation;
        private CSteamID steamLobbyId;
        private string steamError = "", steamContentHash = "A1B2C3D4", steamLastEnterDetail = "";
        private long steamSessionRequests, steamPacketsAccepted, steamSessionFailures;
        private long steamCreateResults, steamEnterResults;
        private bool sessionStarted, hosting, HasManualPeer;
        private const int RecoveryFormat = 5;
        private enum TransportKind { Udp, Steam }
        private TransportKind activeTransportKind;
        private ITransport activeTransport;
        private FakeCallResult steamJoinResult = new FakeCallResult();
        private string openedHost;

        // Boundaries intentionally faked; target method bodies are extracted unchanged.
        private void InstallSteamBridge() { }
        private void NoteSteamCallback(string text, bool stale) { }
        private void LogBoth(string text) { }
        private void SetSteamEvent(string text) { }
        private void SetSteamNotice(string text, float seconds) { }
        private string MenuText(string english, string chinese) { return english; }
        private string TransportName(TransportKind kind) { return kind.ToString(); }
        private void PublishSteamMetadata(CSteamID id) { }
        private void OpenSteamTransport(string host) { openedHost = host; }
        private void LeaveSteamLobby(string reason) { steamLobby.Leave(reason); }

        private static readonly string Host = "76561198000000001";
        private static readonly string Room = "109775241000000001";
        private static int witnesses, misses;

        private static void Witness(string id, bool reproduced, string detail)
        {
            Console.WriteLine((reproduced ? "REPRODUCED " : "NOT_REPRODUCED ") + id + " " + detail);
            if (reproduced) witnesses++; else misses++;
        }

        private static EtgMultiplayerPlugin HostPlugin()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.steamLobby = new SteamLobbySession(true);
            p.steamOperation = p.steamLobby.BeginCreateLobby(Host);
            p.steamLobby.HandleLobbyCreated(p.steamOperation, true, Room);
            p.steamLobby.NoteHostSessionStarted();
            p.steamLobbyId = new CSteamID(ulong.Parse(Room));
            p.hosting = true;
            p.sessionStarted = false;
            return p;
        }

        private static string Metadata()
        {
            return "p=64;r=5;c=A1B2C3D4;h=" + Host + ";s=run-test;j=1";
        }

        public static int Main()
        {
            witnesses = misses = 0;
            EtgMultiplayerPlugin p = HostPlugin();
            SteamNetworking.Accepts = 0;
            p.OnSteamP2PSessionRequest(new P2PSessionRequest_t {
                m_steamIDRemote = new CSteamID(76561198999999999UL)
            });
            Witness("S01", SteamNetworking.Accepts == 1 && p.steamLobby.AdmittedCount == 0,
                "actual P2P callback accepts arbitrary numeric stranger before admission/roster check");

            p = HostPlugin();
            UnityEngine.Time.realtimeSinceStartup = 0;
            p.OnSteamP2PSessionConnectFail(new P2PSessionConnectFail_t {
                m_steamIDRemote = new CSteamID(76561198000000002UL), m_eP2PSessionError = 4
            });
            p.TickSteamReconnect(0);
            UnityEngine.Time.realtimeSinceStartup = 1;
            p.TickSteamReconnect(1);
            SteamMatchmaking.Metadata = Metadata();
            p.OnSteamLobbyEnter(new LobbyEnter_t {
                m_EChatRoomEnterResponse = 1, m_ulSteamIDLobby = ulong.Parse(Room)
            }, false);
            Witness("S02", p.openedHost == Host && !p.steamLobby.ExpectedPeer("76561198000000003", false),
                "guest failure sends host through client join path; host is now its own target");

            p = new EtgMultiplayerPlugin();
            p.activeTransportKind = TransportKind.Steam;
            p.HasManualPeer = true;
            Witness("S03", !p.UseSteamTransport(),
                "already-bound Steam client cannot reselect same transport for reconnect");

            p = new EtgMultiplayerPlugin();
            p.steamLobby = new SteamLobbySession(true);
            p.steamOperation = p.steamLobby.BeginCreateLobby(Host);
            p.BeginSteamJoinLobby("109775241000000009");
            p.OnSteamLobbyCreated(new LobbyCreated_t {
                m_eResult = EResult.k_EResultOK, m_ulSteamIDLobby = ulong.Parse(Room)
            }, false);
            Witness("S04", p.steamLobby.CurrentLobbyId == Room && p.steamLobby.Phase == SteamLobbyPhase.LobbyReady,
                "late create callback uses latest shared generation and overwrites pending join");

            SteamLobbyMetadata parsed;
            string error;
            bool accepted = SteamLobbyMetadata.TryParse(
                "p=64;r=5;h=" + Host + ";s=run-test;j=1", out parsed, out error);
            Witness("S05", accepted && parsed.MatchesCapabilities(64, 5, "FFFFFFFF"),
                "missing content hash passes metadata parser and capability match");

            SteamP2PTransport transport = new SteamP2PTransport();
            transport.Listen();
            SteamNetworking.HeadBytes = 9000;
            SteamNetworking.Closes = 0;
            SteamPacket packet;
            bool first = transport.TryReceiveSteam(out packet);
            bool second = transport.TryReceiveSteam(out packet);
            Witness("S06", !first && !second && SteamNetworking.HeadBytes == 9000
                && SteamNetworking.Closes == 0 && transport.OversizeUnreadable == 2,
                "oversize fake SDK head remains queued after repeated real adapter receives");
            Console.WriteLine("STEAM_REVIEW_WITNESSES " + witnesses + "/6 misses=" + misses);
            return misses == 0 ? 0 : 1;
        }
    }
}
