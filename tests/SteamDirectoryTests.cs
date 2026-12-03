using System;
using System.Collections.Generic;
using EtgMultiplayer;
using Steamworks;

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }

    public enum EFriendRelationship { None, k_EFriendRelationshipFriend }

    public static class SteamFriends
    {
        public static bool IsFriend;
        public static ulong LastPersona;
        public static string GetFriendPersonaName(CSteamID owner)
        { LastPersona = owner.m_SteamID; return "Test host"; }
        public static EFriendRelationship GetFriendRelationship(CSteamID owner)
        { return IsFriend ? EFriendRelationship.k_EFriendRelationshipFriend : EFriendRelationship.None; }
    }

    public static class SteamMatchmaking
    {
        public static readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public static ulong Owner;
        public static int Count, Limit;
        public static ulong[] Members;
        public static string GetLobbyData(CSteamID lobby, string key)
        { string value; return Data.TryGetValue(key, out value) ? value : ""; }
        public static CSteamID GetLobbyOwner(CSteamID lobby) { return new CSteamID(Owner); }
        public static int GetNumLobbyMembers(CSteamID lobby) { return Count; }
        public static int GetLobbyMemberLimit(CSteamID lobby) { return Limit; }
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index)
        { return new CSteamID(index < Members.Length ? Members[index] : 0); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string DiscoveryMod = "etg-multiplayer";
        private const int RecoveryFormat = 6;
        private bool directoryFriends;
        private string steamLastEnterDetail = "none";
        private readonly UnavailableLocations directoryLocations = new UnavailableLocations();
        private sealed class UnavailableLocations { internal int Estimate(CSteamID lobby, string visibility) { return -1; } }
        public uint Content = 0xA8311B8B;
        // 迁移期两种后端同时在世，所以夹具的能力串必须可设：本类型只编译
        // `EtgMultiplayerSteamDirectory.cs` 里抽出来的三个方法（不含 `EtgMultiplayerMod.cs`），
        // 产品侧的 `ActiveSteamTransportCapability` 是 `SelectedSteamBackendKind()` 的单点取值，
        // 这里必须补一个同名成员替身，否则抽出来的方法根本没得读。
        public string Capability = SteamTransportCapabilities.Sockets;
        private string ActiveSteamTransportCapability { get { return Capability; } }
        private uint LocalContentFingerprint() { return Content; }
        private string OwnSteamId() { return "76561198983401411"; }
        public SteamRoomListing Read(bool friends)
        {
            directoryFriends = friends;
            return ReadDirectoryRoom(109775242868956417UL);
        }
        public bool Authorize(out bool recovering)
        {
            return ValidateSteamRoomAuthority(new CSteamID(109775242868956417UL),
                SteamMatchmaking.GetLobbyData(default(CSteamID), SteamLobbyMetadata.Key), out recovering);
        }
    }
}

internal static class SteamDirectoryTests
{
    private const ulong Host = 76561199134276282UL;
    // The fixtures below are 2026-09-26 read-only captures of a real room, with the proto
    // field re-stamped to the revision under test.  The product refuses every other revision,
    // so fixtures frozen at the captured 76 collapsed every case below into one proto mismatch
    // (measured 2026-09-28: "live capture is visible before membership" failed after the
    // 2026-09-27 work raised Revision from 76 to 79).
    private const int Revision = EtgMultiplayer.WireProtocol.CompatibilityRevision;
    private static int checks;
    private static void Check(bool value, string name)
    { checks++; if (!value) throw new Exception(name); }

    // 计划 11.1 的正式八键形状。夹具里所有"真实房间"样本都从这里生成，
    // 这样加键/改键序时不会只改到一半。
    private static string Metadata(string proto, string transport, string host = "76561199134276282")
    {
        return "v=2;t=" + transport + ";p=" + proto + ";r=6;c=A8311B8B;h=" + host + ";s=fc716dd0;j=1";
    }

    private static void Setup()
    {
        SteamMatchmaking.Data.Clear();
        // Captured by the read-only probe on 2026-09-26 before joining this real room,
        // re-stamped to the v2/t schema under test.
        SteamMatchmaking.Data["etgm"] = Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets);
        SteamMatchmaking.Data["etgm_mod"] = "etg-multiplayer";
        SteamMatchmaking.Data["etgm_discovery"] = "1";
        SteamMatchmaking.Data["etgm_proto"] = Revision.ToString();
        SteamMatchmaking.Data["etgm_name"] = "Public room";
        SteamMatchmaking.Data["etgm_phase"] = "lobby";
        SteamMatchmaking.Data["etgm_visibility"] = "public";
        SteamMatchmaking.Data["etgm_mode"] = "standard";
        SteamMatchmaking.Owner = 0;
        SteamMatchmaking.Count = 1;
        SteamMatchmaking.Limit = 4;
        SteamMatchmaking.Members = new ulong[] { Host };
        SteamFriends.IsFriend = false;
        SteamFriends.LastPersona = 0;
    }

    private static void OwnerChecks()
    {
        Setup();
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        SteamRoomListing room = plugin.Read(false);
        Check(room != null && room.Compatible && room.Joinable, "live capture is visible before membership");
        Check(room.Id == "109775242868956417" && room.Members == 1 && room.Capacity == 4 && room.Proto == Revision,
            "listing preserves Steam result");
        Check(SteamFriends.LastPersona == Host && room.Host == "Test host", "display name uses advertised host");
        bool recovering;
        Check(!plugin.Authorize(out recovering) && !recovering, "unknown actual owner NEVER authorizes P2P");
        Check(plugin.Read(true) != null, "friend listing also handles unknown actual owner");
        SteamMatchmaking.Owner = Host;
        Check(plugin.Read(false) != null, "matching known owner is listed");
        Check(plugin.Authorize(out recovering) && !recovering, "actual member owner can authorize after joining");
        SteamMatchmaking.Owner = Host + 1;
        Check(plugin.Read(false) == null, "known owner mismatch is excluded");
        Check(!plugin.Authorize(out recovering), "known owner mismatch cannot authorize");
        SteamMatchmaking.Owner = Host;
        SteamMatchmaking.Members = new ulong[0];
        Check(!plugin.Authorize(out recovering), "actual owner must still be a lobby member");
        foreach (string invalid in new[] { "0", "18446744073709551616", "not-an-id", "" })
        {
            Setup();
            SteamMatchmaking.Data["etgm"] = Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets, invalid);
            Check(plugin.Read(false) == null, "invalid advertised host " + invalid);
        }
    }

    private static void OtherFilters()
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        bool recovering;
        Setup();
        SteamMatchmaking.Data["etgm_visibility"] = "friends";
        Check(plugin.Read(false) == null, "friends-only room excluded from public tab");
        Check(plugin.Read(true) != null, "friend candidate can be inspected");
        SteamMatchmaking.Owner = Host;
        Check(!plugin.Authorize(out recovering), "nonfriend cannot authorize friends-only room");
        SteamFriends.IsFriend = true;
        Check(plugin.Authorize(out recovering), "actual friend can authorize");
        foreach (string phase in new[] { "publishing", "closing" })
        {
            Setup();
            SteamMatchmaking.Data["etgm_phase"] = phase;
            Check(plugin.Read(false) == null, "hidden phase " + phase);
        }
        foreach (string key in new[] { "etgm_mod", "etgm_discovery", "etgm" })
        {
            Setup();
            SteamMatchmaking.Data.Remove(key);
            Check(plugin.Read(false) == null, "missing metadata " + key);
        }
        foreach (int count in new[] { 0, 5 })
        {
            Setup();
            SteamMatchmaking.Count = count;
            Check(plugin.Read(false) == null, "invalid count " + count);
        }
        Setup();
        SteamMatchmaking.Limit = 5;
        Check(plugin.Read(false) == null, "unexpected capacity excluded");
        Setup();
        SteamMatchmaking.Count = 4;
        Check(plugin.Read(false) != null && !plugin.Read(false).Joinable, "full room remains not joinable");
        Setup();
        SteamMatchmaking.Data["etgm"] = SteamMatchmaking.Data["etgm"].Replace("j=1", "j=0");
        Check(!plugin.Read(false).Joinable, "closed room remains not joinable");
        foreach (string text in new[] {
            Metadata((Revision - 1).ToString(), SteamTransportCapabilities.Sockets),
            Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets).Replace(";r=6;", ";r=5;"),
            Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets).Replace("c=A8311B8B", "c=DEADBEEF") })
        {
            Setup();
            SteamMatchmaking.Data["etgm"] = text;
            SteamRoomListing room = plugin.Read(false);
            Check(room != null && !room.Compatible && !room.Joinable, "incompatible room cannot be joined");
            SteamMatchmaking.Owner = Host;
            Check(!plugin.Authorize(out recovering), "authorization retains capability checks");
        }
        // 计划 11.1/11.3：传输能力不同是**单独**一类不兼容，且"未知 t"不得默认成任一种后端。
        // 六键旧房间（无 v/t）也要能被列出来，但必须显示为不兼容、点不进去。
        foreach (string text in new[] {
            Metadata(Revision.ToString(), SteamTransportCapabilities.LegacyP2P),
            Metadata(Revision.ToString(), "sns1"),
            Metadata(Revision.ToString(), "zz9"),
            "p=" + Revision + ";r=6;c=A8311B8B;h=76561199134276282;s=fc716dd0;j=1" })
        {
            Setup();
            SteamMatchmaking.Data["etgm"] = text;
            SteamRoomListing room = plugin.Read(false);
            Check(room != null && !room.Compatible && !room.Joinable, "transport mismatch is not joinable: " + text);
            SteamMatchmaking.Owner = Host;
            Check(!plugin.Authorize(out recovering), "transport mismatch cannot authorize: " + text);
        }
        // Code-level identity can match while the room still cannot admit a Legacy peer.
        Setup();
        SteamMatchmaking.Owner = Host;
        plugin.Capability = SteamTransportCapabilities.LegacyP2P;
        SteamMatchmaking.Data["etgm"] = Metadata(Revision.ToString(), plugin.Capability);
        Check(plugin.Read(false).Compatible && !plugin.Read(false).Joinable && !plugin.Authorize(out recovering),
            "legacy public is inspectable, never admitted");
        SteamMatchmaking.Data["etgm_phase"] = "in_run";
        SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = "76561198983401411";
        Check(!plugin.Read(false).Joinable && !plugin.Authorize(out recovering), "retained legacy seat cannot authorize public");
        SteamMatchmaking.Data["etgm_visibility"] = "friends";
        Check(plugin.Read(true).Joinable && plugin.Authorize(out recovering) && recovering, "retained legacy friends room still recovers");
        plugin.Capability = SteamTransportCapabilities.Sockets;
        // 半升级（只有 v 或只有 t）连解析都不该过：房间形状不合法，目录里根本不出现，
        // 免得"猜一个后端"这种默认行为在列表里发生。
        foreach (string text in new[] {
            "v=1;p=" + Revision + ";r=6;c=A8311B8B;h=76561199134276282;s=fc716dd0;j=1",
            "v=2;p=" + Revision + ";r=6;c=A8311B8B;h=76561199134276282;s=fc716dd0;j=1" })
        {
            Setup();
            SteamMatchmaking.Data["etgm"] = text;
            Check(plugin.Read(false) == null, "half-upgraded metadata is not listed: " + text);
        }
        // 重复键：同一个键出现两次，形状就不合法 —— 不能让"后写覆盖前写"把两份半截元数据拼成一个
        // 看起来正常的房间。这里故意给重复的键配上**互相冲突**的值：只要还有 last-wins，就会有一个
        // 版本被静默接受（t 那条尤其危险：它决定后端）。
        foreach (string text in new[] {
            Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets).Replace(";j=1", ";j=1;j=0"),
            Metadata(Revision.ToString(), SteamTransportCapabilities.Sockets).Replace(
                ";t=" + SteamTransportCapabilities.Sockets,
                ";t=" + SteamTransportCapabilities.Sockets + ";t=" + SteamTransportCapabilities.LegacyP2P) })
        {
            Setup();
            SteamMatchmaking.Data["etgm"] = text;
            Check(plugin.Read(false) == null, "duplicate metadata keys are not listed: " + text);

            SteamLobbyMetadata parsedMeta;
            string parseError;
            Check(!SteamLobbyMetadata.TryParse(text, out parsedMeta, out parseError),
                "duplicate metadata keys do not parse: " + text);
            Check(parseError != null && parseError.StartsWith("duplicate-metadata-key:"),
                "the parse error names the repeated key, got: " + parseError);
        }
        // 反向隔离：本端预期旧后端（过渡期 Legacy 客户端）时，sns1 房间也必须被判成不兼容。
        // 否则旧后端客户端会把 Sockets 房间显示成可加入，进去才发现根本收不到包。
        Setup();
        plugin.Capability = SteamTransportCapabilities.LegacyP2P;
        SteamRoomListing legacyView = plugin.Read(false);
        Check(legacyView != null && !legacyView.Compatible && !legacyView.Joinable,
            "legacy client must not join a sns1 room");
        SteamMatchmaking.Owner = Host;
        Check(!plugin.Authorize(out recovering), "legacy client cannot authorize a sns1 room");
        plugin.Capability = SteamTransportCapabilities.Sockets;
        Check(plugin.Read(false).Compatible, "capability switch restores compatibility");
        Setup();
        plugin.Content = 0;
        Check(!plugin.Read(false).Compatible && !plugin.Read(false).Joinable, "missing local content fails closed");
    }

    public static int Main()
    {
        try
        {
            OwnerChecks();
            OtherFilters();
            Console.WriteLine("STEAM_DIRECTORY PASS checks=" + checks + " product-methods=actual transport=offline");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("STEAM_DIRECTORY FAIL " + error); return 1; }
    }
}
