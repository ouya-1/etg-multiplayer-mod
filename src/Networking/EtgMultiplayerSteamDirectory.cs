using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public enum SteamRoomVisibility { Unselected, Public, Friends }

    public static class SteamRoomText
    {
        public static string Clean(string value, int maxBytes)
        {
            StringBuilder result = new StringBuilder();
            int bytes = 0;
            foreach (char c in value ?? "")
            {
                if (char.IsControl(c) || char.IsSurrogate(c) || c == '<' || c == '>' || c == '[' || c == ']') continue;
                int size = c <= 0x7F ? 1 : c <= 0x7FF ? 2 : 3;
                if (bytes + size > maxBytes) break;
                result.Append(c); bytes += size;
            }
            return result.ToString().Trim();
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // W13-05: lobby-removal transport adapter, per-plugin records stay reflectable.
        private struct LobbyRemovalPort : LobbyRemovalFlow.IPort
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal LobbyRemovalPort(EtgMultiplayerPlugin owner) { plugin = owner; }
            public Dictionary<Guid, PendingLobbyRemoval> Entries { get { return plugin.pendingLobbyRemovals; } }
            public bool Hosting { get { return plugin.hosting; } }
            public bool Client { get { return plugin.IsClient; } }
            public byte Kick { get { return MsgLobbyKick; } }
            public byte Hello { get { return MsgHello; } }
            public byte Reject { get { return MsgReject; } }
            public float Now { get { return Time.unscaledTime; } }
            public string SteamId(PeerHandle handle) { return plugin.IsSteamPeerHandle(handle) ? plugin.SteamIdOfPeer(handle) : ""; }
            public byte[] Build(Guid attempt, int slot, bool rejection) { return plugin.BuildLobbyRemoval(attempt, slot, rejection); }
            public void Send(byte[] packet, PeerHandle handle) { plugin.SendTo(packet, handle); }
            public void Forget(string id) { plugin.ForgetSteamPeerRecord(id); }
            public Guid ReadId(byte[] packet, int offset) { return ReadParticipantId(packet, offset); }
        }

        private const byte RejectReasonRemoved = 5;
        private Guid admissionAttemptId { get { return sessionAdmission.AdmissionAttemptId; } }
        internal sealed class PendingLobbyRemoval
        {
            public PeerHandle handle;
            public Guid attempt;
            public string steamId;
            public byte[] packet;
            public float nextSendAt, expiresAt;
        }
        private readonly Dictionary<Guid, PendingLobbyRemoval> pendingLobbyRemovals =
            new Dictionary<Guid, PendingLobbyRemoval>();

        private byte[] BuildLobbyRemoval(Guid attempt, int slot, bool rejection)
        {
            byte[] packet = new byte[40];
            WritePacketHeader(packet, rejection ? MsgReject : MsgLobbyKick, 0, Vector3.zero,
                rejection ? RejectReasonRemoved : (byte)0, 0, 0);
            packet[7] = ProtocolRevision;
            LobbyRemovalFlow.LobbyRemovalWrite32(packet, 8, unchecked((uint)lobbyEpoch));
            packet[12] = (byte)slot;
            Array.Copy(attempt.ToByteArray(), 0, packet, 24, 16);
            return packet;
        }

        private void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle handle, int slot, bool rejection)
        {
            LobbyRemovalFlow.QueueLobbyRemoval(new LobbyRemovalPort(this), identity, attempt, handle, slot, rejection);
        }

        private bool SteamRemovalPending(string sender)
        {
            return LobbyRemovalFlow.SteamRemovalPending(new LobbyRemovalPort(this), sender);
        }

        private bool HasPendingLobbyRemovalForHandle(PeerHandle handle)
        {
            return LobbyRemovalFlow.HasPendingLobbyRemovalForHandle(new LobbyRemovalPort(this), handle);
        }

        private void FinishLobbyRemoval(Guid identity)
        {
            LobbyRemovalFlow.FinishLobbyRemoval(new LobbyRemovalPort(this), identity);
        }

        private void ClearLobbyRemovals()
        {
            LobbyRemovalFlow.ClearLobbyRemovals(new LobbyRemovalPort(this));
        }

        private void TickLobbyRemovals()
        {
            LobbyRemovalFlow.TickLobbyRemovals(new LobbyRemovalPort(this));
        }

        private bool HandleRemovedPeerPacket(byte[] packet, PeerHandle from, int offset = 0)
        {
            return LobbyRemovalFlow.HandleRemovedPeerPacket(new LobbyRemovalPort(this), packet, from, offset);
        }

        private void AcceptLobbyRemoval(byte[] packet)
        {
            if (!IsClient || admissionAttemptId == Guid.Empty
                || ReadParticipantId(packet, 24) != admissionAttemptId) return;
            byte[] ack = (byte[])packet.Clone();
            ack[4] = MsgLobbyKick;
            ack[6] = 1;
            for (int i = 0; i < 3; i++) SendTo(ack, manualPeer);
            ReleaseRecoveryProtection();
            ResetLocalSessionState();
            SteamSessionTeardown("removed-from-lobby");
            connectionState.SetLinkError(MenuText("Removed by room host.", "已被房主移出房间。"));
            LogBoth("LOBBY_REMOVED terminal; automatic retries stopped.");
            if (GameManager.HasInstance)
            {
                if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                GameManager.Instance.LoadMainMenu();
                sessionAdmission.RequestMenuReopenAfterLeave();
            }
        }
        // End lobby-removal adapter.

        private const string DiscoveryMod = "etg-multiplayer";
        private string steamRoomName = "";
        private readonly SteamRoomDirectoryVisibilityCore steamDirectoryVisibility = new SteamRoomDirectoryVisibilityCore();
        private SteamRoomVisibility steamRoomVisibility { get { return steamDirectoryVisibility.RoomVisibility; } }
        private readonly List<SteamRoomListing> directoryRooms = new List<SteamRoomListing>();
        private sealed class SteamDirectoryTailState
        {
            internal CallResult<LobbyMatchList_t> directoryQuery;
            internal Callback<LobbyDataUpdate_t> directoryDataUpdate;
            internal readonly HashSet<ulong> directoryPending = new HashSet<ulong>();
            internal readonly List<SteamRoomListing> directoryIncoming = new List<SteamRoomListing>();
            internal float directoryMarkerAt;
            internal int directoryGeneration;
            internal float directoryDeadline, directoryNextClick;
            internal float directoryJoinDeadline;
            internal int directoryFailureCount;
        }
        private readonly SteamDirectoryTailState steamDirectoryTailState = new SteamDirectoryTailState();
        private bool directoryBusy, directoryFriends, directoryOnlyJoinable;
        private bool directoryOnlyCompatible, directoryNearby;
        private const float DirectoryRefreshSeconds = 15f;
        private readonly SteamDirectoryLocations directoryLocations = new SteamDirectoryLocations();
        private float steamDifficultyRetryAt;
        private byte steamPublishedDifficulty = byte.MaxValue;
        private float directoryRefreshAt;
        private string directoryError = "", directoryJoinTarget = "";
        private float directoryCompletedAt = -1f;
        private string directoryCompletedClock = "";
        private uint directoryRevision;
        private bool directoryStale;
        private readonly SteamParticipantBindings steamParticipantBindings = new SteamParticipantBindings();
        private bool steamRoomPublicationPending;
        private float steamRoomPublicationAt;
        private const float SteamMembershipRefreshSeconds = 1f;
        private readonly Dictionary<ulong, string> steamMembershipSnapshot = new Dictionary<ulong, string>(SteamLobbySession.Capacity);
        private readonly List<ulong> steamMembershipOrder = new List<ulong>(SteamLobbySession.Capacity);
        private readonly List<string> steamMembershipNames = new List<string>(SteamLobbySession.Capacity);
        private ulong steamMembershipLobby;
        private SteamLobbySession steamMembershipSession;
        private int steamMembershipOperation;
        private int steamMembershipPublishedVersion;

        private bool RefreshSteamMembership(ulong departed = 0UL)
        {
            if (steamLobby == null || steamLobbyId.m_SteamID == 0UL) return false;
            bool scopeChanged = steamMembershipLobby != steamLobbyId.m_SteamID || steamMembershipSession != steamLobby
                || steamMembershipOperation != steamLobby.OperationGeneration;
            bool publish = false;
            float now = Time.unscaledTime;
            if (steamDirectoryVisibility.TryBeginMembershipRefresh(scopeChanged, now, SteamMembershipRefreshSeconds))
            {
                steamMembershipLobby = steamLobbyId.m_SteamID;
                steamMembershipSession = steamLobby;
                steamMembershipOperation = steamLobby.OperationGeneration;
                steamMembershipOrder.Clear();
                try
                {
                    int count = SteamMatchmaking.GetNumLobbyMembers(steamLobbyId);
                    if (count >= 1 && count <= SteamLobbySession.Capacity)
                        for (int index = 0; index < count; index++)
                        {
                            ulong member = SteamMatchmaking.GetLobbyMemberByIndex(steamLobbyId, index).m_SteamID;
                            if (member != 0UL && member != departed && !steamMembershipOrder.Contains(member))
                                steamMembershipOrder.Add(member);
                        }
                }
                catch (Exception) { steamMembershipOrder.Clear(); }

                bool changed = scopeChanged || steamMembershipOrder.Count != steamMembershipSnapshot.Count;
                if (!changed)
                    foreach (ulong member in steamMembershipOrder)
                        if (!steamMembershipSnapshot.ContainsKey(member)) { changed = true; break; }
                if (changed)
                {
                    steamMembershipSnapshot.Clear();
                    steamMembershipNames.Clear();
                    foreach (ulong member in steamMembershipOrder)
                    {
                        string text = member.ToString(CultureInfo.InvariantCulture);
                        steamMembershipSnapshot.Add(member, text);
                        steamMembershipNames.Add(text);
                    }
                    publish = true;
                }
            }
            if (steamMembershipOrder.Count == 0) return false;
            if (publish || steamMembershipPublishedVersion != steamLobby.LobbyMembersVersion)
            {
                steamLobby.SetLobbyMembers(steamMembershipNames);
                steamMembershipPublishedVersion = steamLobby.LobbyMembersVersion;
            }
            return true;
        }

        private bool IsActualSteamMember(string id)
        {
            ulong member;
            string known;
            return ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                && RefreshSteamMembership() && steamMembershipSnapshot.TryGetValue(member, out known) && known == id;
        }

        private static bool IsActualSteamMember(CSteamID lobby, string id)
        {
            if (lobby.m_SteamID == 0 || string.IsNullOrEmpty(id)) return false;
            try
            {
                int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
                if (count < 1 || count > SteamLobbySession.Capacity) return false;
                for (int i = 0; i < count; i++)
                    if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID.ToString(CultureInfo.InvariantCulture) == id)
                        return true;
            }
            catch (Exception) { }
            return false;
        }

        private bool IsExpectedSteamMember(string id)
        {
            ulong member;
            string known;
            return ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                && RefreshSteamMembership() && steamMembershipSnapshot.TryGetValue(member, out known)
                && known == id && !lobbyRemovedSteamIds.Contains(known) && ExpectedSteamLobbyMember(member, known);
        }

        private bool ExpectedSteamLobbyMember(ulong member, string id)
        {
            ulong host = steamLobby.HostSteamIdValue;
            bool hostSide = SteamIsHostSide();
            bool retained = steamParticipantBindings.Contains(id);
            if (hostSide && (sessionStarted || lobbyReturning || lobbyStage != 0) && !retained)
            {
                bool allowHotJoin = sessionStarted && !lobbyReturning && lobbyStage == 0
                    && MidRunJoinAllowedInCurrentScene()
                    && OccupiedRunSeats() < SteamLobbySession.Capacity;
                if (!allowHotJoin) return false;
            }
            if (hostSide && steamRoomVisibility == SteamRoomVisibility.Friends
                && !retained && steamLobby.SlotOf(id) < 0)
            {
                if (SteamFriends.GetFriendRelationship(new CSteamID(member))
                    != EFriendRelationship.k_EFriendRelationshipFriend) return false;
            }
            return steamLobby.ExpectedLobbyMember(id, member == host);
        }

        private bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot)
        {
            if (!IsSteamPeerHandle(handle)) return true;
            string sender = SteamIdOfPeer(handle);
            if (!IsExpectedSteamMember(sender)) return false;
            int previous = steamParticipantBindings.Count;
            bool accepted = steamParticipantBindings.TryBind(steamLobby, sender, identity, slot);
            if (accepted && previous != steamParticipantBindings.Count) PublishSteamRecoveryMembers();
            return accepted;
        }

        private bool IsSteamControlPeer(string id)
        {
            ulong member;
            string known;
            if (!ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                || !RefreshSteamMembership() || !steamMembershipSnapshot.TryGetValue(member, out known) || known != id) return false;
            return lobbyRemovedSteamIds.Contains(known) ? SteamIsHostSide() : ExpectedSteamLobbyMember(member, known);
        }

        private bool SteamPacketAuthorized(ulong member, byte[] packet, int offset, int count)
        {
            string id;
            if (!RefreshSteamMembership() || !steamMembershipSnapshot.TryGetValue(member, out id))
            {
                if (packet != null && count >= 8 && offset >= 0 && offset <= packet.Length - count
                    && packet[offset + 4] == MsgLeaveSession
                    && IsCompletePacket(packet, offset, count)
                    && steamLobby != null)
                {
                    string memberId = member.ToString(CultureInfo.InvariantCulture);
                    if (SteamIsHostSide() ? steamParticipantBindings.Contains(memberId)
                        : (steamLobby.HostSteamIdValue != 0UL && member == steamLobby.HostSteamIdValue))
                        return true;
                }
                return false;
            }
            if (!lobbyRemovedSteamIds.Contains(id)) return ExpectedSteamLobbyMember(member, id);
            if (!SteamIsHostSide() || packet == null || count < 8 || offset < 0 || offset > packet.Length - count)
                return false;
            byte opcode = packet[offset + 4];
            return (opcode == MsgHello || (opcode == MsgLobbyKick && packet[offset + 6] == 1)
                || (opcode == MsgLeaveSession && steamParticipantBindings.Contains(id)))
                && IsCompletePacket(packet, offset, count);
        }

        private void ReleaseSteamParticipant(Guid identity)
        {
            string sender = steamParticipantBindings.Release(steamLobby, identity);
            if (sender.Length > 0) PublishSteamRecoveryMembers();
            if (sender.Length > 0 && !SteamRemovalPending(sender))
                ForgetSteamPeerRecord(sender);
        }

        private void PublishSteamRecoveryMembers()
        {
            if (!SteamHasLobby || !SteamIsHostSide()) return;
            steamRoomPublicationPending = true;
            steamRoomPublicationAt = 0f;
            TickSteamRoomPublication();
        }

        private void TickSteamRoomPublication()
        {
            if (SteamHasLobby && Time.unscaledTime >= steamDirectoryTailState.directoryMarkerAt)
            {
                steamDirectoryTailState.directoryMarkerAt = Time.unscaledTime + DirectoryRefreshSeconds;
                if (SteamIsHostSide()) directoryLocations.Publish(steamLobbyId,
                    steamRoomVisibility == SteamRoomVisibility.Public, SteamSocketsBridgeRoot());
            }
            // 仅改难度时不重开准入，也不必等下一次房间阶段变化。
            if (SteamHasLobby && Time.unscaledTime >= steamDifficultyRetryAt && SteamIsHostSide())
            {
                byte preset = GetAuthoritativeLobbyDifficultyPresetCode();
                if (preset != steamPublishedDifficulty) PublishSteamDifficulty(preset);
            }
            if (!steamRoomPublicationPending || Time.unscaledTime < steamRoomPublicationAt
                || !SteamHasLobby || !SteamIsHostSide()) return;
            // Retry the current gameplay phase, not a failed transition that may
            // have been cancelled while the SDK was unavailable.
            string phase = sessionStarted ? "in_run" : lobbyReturning ? "returning"
                : lobbyStage != 0 ? "starting" : "lobby";
            SetSteamRoomJoinable(phase == "lobby", phase);
        }

        private void ReleaseStaleSteamLobby(ulong value)
        {
            if (value == 0 || value == steamLobbyId.m_SteamID) return;
            if (steamLobby != null && steamLobby.CurrentLobbyId == value.ToString(CultureInfo.InvariantCulture)) return;
            try { SteamMatchmaking.LeaveLobby(new CSteamID(value)); }
            catch (Exception e) { LogBoth("Stale lobby cleanup: " + e.Message); }
        }

        private bool PublishSteamDiscovery(string phase)
        {
            if (steamLobbyId.m_SteamID == 0) return false;
            string[,] fields = {
                { "etgm_mod", DiscoveryMod }, { "etgm_discovery", "1" },
                { "etgm_proto", WireProtocol.CompatibilityRevision.ToString(CultureInfo.InvariantCulture) },
                { "etgm_name", SteamRoomText.Clean(steamRoomName, 64) },
                { "etgm_phase", phase }, { "etgm_mode", "standard" },
                { SteamRejoinRules.MetadataKey, steamParticipantBindings.RecoveryMembers },
                { SteamRejoinRules.MidRunJoinMetadataKey, (allowMidRunJoin && (!sessionStarted || MidRunJoinAllowedInCurrentScene())) ? "1" : "0" },
                { "etgm_members", OccupiedRunSeats().ToString(CultureInfo.InvariantCulture) },
                { "etgm_visibility", steamRoomVisibility == SteamRoomVisibility.Public ? "public" : "friends" }
            };
            for (int i = 0; i < fields.GetLength(0); i++)
                if (!SteamMatchmaking.SetLobbyData(steamLobbyId, fields[i, 0], fields[i, 1])) return false;
            PublishSteamDifficulty(GetAuthoritativeLobbyDifficultyPresetCode());
            return true;
        }

        private void PublishSteamDifficulty(byte preset)
        {
            if (preset == byte.MaxValue) return; // 建房草稿阶段可能还没有权威档位。
            try
            {
                if (SteamMatchmaking.SetLobbyData(steamLobbyId, SteamLobbyMetadata.DifficultyKey,
                    preset.ToString(CultureInfo.InvariantCulture)))
                {
                    steamPublishedDifficulty = preset;
                    steamDifficultyRetryAt = 0f;
                    return;
                }
            }
            catch (Exception) { } // 与延迟标记一样，展示键失败不能阻止建房或加入。
            steamDifficultyRetryAt = Time.unscaledTime + 1f;
        }

        private bool SetSteamRoomJoinable(bool joinable, string phase)
        {
            if (!SteamHasLobby || !SteamIsHostSide()) return true;
            bool published = TrySetSteamRoomJoinable(joinable, phase);
            steamRoomPublicationPending = !published;
            steamRoomPublicationAt = Time.unscaledTime + 1f;
            RefreshSteamRoster(); // Apply connect changes on the host now, without waiting for the roster tick.
            return published;
        }

        private bool TrySetSteamRoomJoinable(bool joinable, string phase)
        {
            try
            {
                if (!SteamMatchmaking.SetLobbyJoinable(steamLobbyId, false)) return false;
                SteamLobbyMetadata meta;
                string error;
                if (!SteamLobbyMetadata.TryParse(SteamMatchmaking.GetLobbyData(steamLobbyId, SteamLobbyMetadata.Key),
                    out meta, out error)) return false;
                meta.Joinable = joinable;
                int totalMembers = OccupiedRunSeats();
                bool midRunOpen = allowMidRunJoin && (phase != "in_run" || MidRunJoinAllowedInCurrentScene());
                return SteamMatchmaking.SetLobbyData(steamLobbyId, SteamLobbyMetadata.Key, meta.Serialize())
                    && PublishSteamDiscovery(phase)
                    && (!SteamRejoinRules.SdkJoinable(joinable, phase, steamParticipantBindings.Count,
                        midRunOpen, totalMembers, SteamLobbySession.Capacity)
                        || SteamMatchmaking.SetLobbyJoinable(steamLobbyId, true));
            }
            catch (Exception e) { steamRoomDisposition.RecordError(e.Message); return false; }
        }

        private bool ChangeSteamVisibility(SteamRoomVisibility next)
        {
            // 设计 §4.2：仅房主、仅 LobbyReady 阶段、未开局且不在出发倒计时中可改。
            if (!SteamIsHostSide() || sessionStarted || next == SteamRoomVisibility.Unselected
                || !SteamVisibilityChangeAvailable()
                || lobbyStage != 0 || lobbyReturning) return false;
            if (next == SteamRoomVisibility.Public && SelectedSteamBackendKind() == SteamBackendKind.LegacyP2P)
            {
                steamRoomDisposition.RecordError(MenuText("Legacy P2P supports friends-only rooms.", "Legacy P2P 仅支持好友房。"));
                return false;
            }
            // A friend can already be connecting before the host sees its first callback.
            // Keep this lobby ID friends-only; a new public lobby starts with no ICE permission.
            if (next == SteamRoomVisibility.Public && steamRoomVisibility == SteamRoomVisibility.Friends
                && SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                steamRoomDisposition.RecordError(MenuText("To make a public Sockets room, leave this friends-only room and create a new public room.",
                    "要开公开房，请退出当前 Sockets 好友房，再新建公开房。"));
                return false;
            }
            steamRoomDisposition.ClearError();
            try
            {
                if (!SteamMatchmaking.SetLobbyJoinable(steamLobbyId, false)) return false;
                ELobbyType type = next == SteamRoomVisibility.Public ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
                if (!SteamMatchmaking.SetLobbyType(steamLobbyId, type))
                { SetSteamRoomJoinable(true, "lobby"); return false; }
                steamDirectoryVisibility.SelectRoomVisibility(next);
                directoryLocations.Publish(steamLobbyId, next == SteamRoomVisibility.Public, SteamSocketsBridgeRoot());
                if (SetSteamRoomJoinable(true, "lobby"))
                {
                    SetSteamNotice(next == SteamRoomVisibility.Public
                        ? MenuText("Room is now public.", "房间已设为公开。")
                        : MenuText("Room is now friends only. Teammates already in stay.",
                            "房间已设为仅好友可见；已准入的队友保留。"), 4f);
                    return true;
                }
                // Keep the confirmed SDK type, even when metadata publication fails.
                steamRoomDisposition.RecordError(MenuText("Visibility changed, but publication failed. Room is closed to new joins.",
                    "可见性已更改，但发布失败，已暂停新成员加入。"));
                return false;
            }
            catch (Exception e) { steamRoomDisposition.RecordError(e.Message); return false; }
        }

        private bool SteamVisibilityChangeAvailable()
        {
            return SteamIsHostSide() && !sessionStarted && !lobbyReturning && lobbyStage == 0
                && !teamEntryCommitted && Foyer.DoMainMenu && steamLobby != null
                && (steamLobby.Phase == SteamLobbyPhase.LobbyReady
                    || steamLobby.Phase == SteamLobbyPhase.SessionHandshake);
        }

        private bool ValidateSteamRoomAuthority(CSteamID lobby, string text, out bool recovering)
        {
            recovering = false;
            SteamLobbyMetadata meta;
            string error;
            if (!SteamLobbyMetadata.TryParse(text, out meta, out error)) return false;
            uint content = LocalContentFingerprint();
            if (content == 0 || !meta.MatchesCapabilities(WireProtocol.CompatibilityRevision, RecoveryFormat,
                content.ToString("X8"), ActiveSteamTransportCapability)) return false;
            string owner = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID.ToString(CultureInfo.InvariantCulture);
            string visibility = SteamMatchmaking.GetLobbyData(lobby, "etgm_visibility");
            string phase = SteamMatchmaking.GetLobbyData(lobby, "etgm_phase");
            string members = SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MetadataKey);
            bool midRunAllowed = SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MidRunJoinMetadataKey) == "1";
            int memberCount = SteamMatchmaking.GetNumLobbyMembers(lobby);
            int memberCap = SteamMatchmaking.GetLobbyMemberLimit(lobby);
            // ValidateSteamRoomAuthority runs inside LobbyEnter_t, where OwnSteamId is already
            // counted in GetNumLobbyMembers(lobby). Subtract self so the 4th player joining a
            // 3/4 mid-run room is evaluated against pre-join occupancy (3 < 4).
            int preJoinCount = IsActualSteamMember(lobby, OwnSteamId()) && memberCount > 0
                ? memberCount - 1 : memberCount;
            int advertisedMembers;
            int effectiveCount = int.TryParse(SteamMatchmaking.GetLobbyData(lobby, "etgm_members"), NumberStyles.None,
                CultureInfo.InvariantCulture, out advertisedMembers) && advertisedMembers > preJoinCount
                ? advertisedMembers : preJoinCount;
            if (owner != meta.HostSteamId || owner == OwnSteamId() || !IsActualSteamMember(lobby, owner)
                || SteamMatchmaking.GetLobbyData(lobby, "etgm_mod") != DiscoveryMod
                || SteamMatchmaking.GetLobbyData(lobby, "etgm_discovery") != "1"
                || !SteamRejoinRules.CanJoin(meta.Joinable, phase, members, OwnSteamId(),
                    midRunAllowed, effectiveCount, memberCap)) return false;
            recovering = SteamRejoinRules.IsRecoveryPhase(phase)
                && SteamRejoinRules.Contains(members, OwnSteamId());
            if (!recovering && phase == "in_run" && midRunAllowed && memberCap > 0 && effectiveCount < memberCap)
                steamRoomDisposition.MarkMidRunEntry();
            ulong host;
            return SteamTransportCapabilities.SupportsVisibility(meta.TransportCapability, visibility)
                && (visibility == "public" || recovering || (ulong.TryParse(owner, out host)
                    && SteamFriends.GetFriendRelationship(new CSteamID(host)) == EFriendRelationship.k_EFriendRelationshipFriend));
        }

        private void EnsureDirectoryCallback()
        {
            if (steamDirectoryTailState.directoryDataUpdate == null) steamDirectoryTailState.directoryDataUpdate = Callback<LobbyDataUpdate_t>.Create(OnDirectoryData);
        }

        private SteamRoomListing ReadDirectoryRoom(ulong id)
        {
            CSteamID lobby = new CSteamID(id);
            if (SteamMatchmaking.GetLobbyData(lobby, "etgm_mod") != DiscoveryMod
                || SteamMatchmaking.GetLobbyData(lobby, "etgm_discovery") != "1") return null;
            string phase = SteamMatchmaking.GetLobbyData(lobby, "etgm_phase");
            string visibility = SteamMatchmaking.GetLobbyData(lobby, "etgm_visibility");
            if (phase == "publishing" || phase == "closing" || (!directoryFriends && visibility != "public")) return null;
            SteamLobbyMetadata meta;
            string error;
            if (!SteamLobbyMetadata.TryParse(SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.Key), out meta, out error)) return null;
            ulong advertisedHost;
            if (!ulong.TryParse(meta.HostSteamId, NumberStyles.None, CultureInfo.InvariantCulture,
                out advertisedHost) || advertisedHost == 0) return null;
            CSteamID owner = SteamMatchmaking.GetLobbyOwner(lobby);
            if (owner.m_SteamID != 0
                && owner.m_SteamID.ToString(CultureInfo.InvariantCulture) != meta.HostSteamId) return null;
            // Steam may not expose the owner before joining. This is display data only;
            // ValidateSteamRoomAuthority still requires the actual owner after LobbyEnter.
            if (owner.m_SteamID == 0) owner = new CSteamID(advertisedHost);
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby), cap = SteamMatchmaking.GetLobbyMemberLimit(lobby);
            if (count < 1 || cap != 4 || count > cap) return null;
            int advertisedMembers;
            int combinedCount = int.TryParse(SteamMatchmaking.GetLobbyData(lobby, "etgm_members"), NumberStyles.None,
                CultureInfo.InvariantCulture, out advertisedMembers) && advertisedMembers >= count && advertisedMembers <= cap
                ? advertisedMembers : count;
            uint content = LocalContentFingerprint();
            bool compatible = content != 0 && meta.MatchesCapabilities(WireProtocol.CompatibilityRevision, RecoveryFormat,
                content.ToString("X8"), ActiveSteamTransportCapability);
            string difficulty = SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.DifficultyKey);
            if (difficulty != "0" && difficulty != "1" && difficulty != "2" && difficulty != "3") difficulty = "";
            return new SteamRoomListing {
                Id = id.ToString(CultureInfo.InvariantCulture),
                Name = SteamRoomText.Clean(SteamMatchmaking.GetLobbyData(lobby, "etgm_name"), 64),
                Host = SteamRoomText.Clean(SteamFriends.GetFriendPersonaName(owner), 48),
                Members = combinedCount, Capacity = cap, Phase = phase, Visibility = visibility, Proto = meta.Protocol,
                Recovery = meta.Recovery, Backend = meta.TransportCapability, PredictedMs = directoryLocations.Estimate(lobby, visibility),
                Mode = SteamRoomText.Clean(SteamMatchmaking.GetLobbyData(lobby, "etgm_mode"), 16),
                DifficultyCode = difficulty,
                Compatible = compatible,
                Joinable = compatible && SteamTransportCapabilities.SupportsVisibility(meta.TransportCapability, visibility)
                    && SteamRejoinRules.CanJoin(meta.Joinable, phase,
                    SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MetadataKey), OwnSteamId(),
                    SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MidRunJoinMetadataKey) == "1", combinedCount, cap)
                    && (combinedCount < cap || IsActualSteamMember(lobby, OwnSteamId()))
            };
        }

        private void RequestSteamDirectory(bool force)
        {
            InstallSteamBridge();
            if (directoryJoinTarget.Length > 0 || (!force && directoryBusy)
                || (!force && Time.unscaledTime < steamDirectoryTailState.directoryNextClick)) return;
            if (force && directoryBusy)
            {
                steamDirectoryTailState.directoryGeneration++;
                steamDirectoryTailState.directoryPending.Clear();
                directoryBusy = false;
                if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            }
            if (steamLobby == null || !steamLobby.SteamEntryAvailable)
            { directoryError = SteamAvailabilityDetail(); return; }
            EnsureDirectoryCallback();
            steamDirectoryTailState.directoryNextClick = Time.unscaledTime + 2f;
            directoryRefreshAt = Time.unscaledTime + DirectoryRefreshSeconds;
            steamDirectoryTailState.directoryDeadline = Time.unscaledTime + 10f;
            directoryBusy = true; directoryError = ""; steamDirectoryTailState.directoryIncoming.Clear(); steamDirectoryTailState.directoryPending.Clear();
            int generation = ++steamDirectoryTailState.directoryGeneration;
            try
            {
                directoryLocations.BeginQuery(SteamSocketsBridgeRoot());
                if (directoryFriends)
                {
                    int count = Math.Min(SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate), 500);
                    for (int i = 0; i < count && steamDirectoryTailState.directoryPending.Count < 50; i++)
                    {
                        FriendGameInfo_t game;
                        CSteamID friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                        if (!SteamFriends.GetFriendGamePlayed(friend, out game)
                            || game.m_gameID.AppID() != SteamUtils.GetAppID() || game.m_steamIDLobby.m_SteamID == 0) continue;
                        if (steamDirectoryTailState.directoryPending.Add(game.m_steamIDLobby.m_SteamID)
                            && !SteamMatchmaking.RequestLobbyData(game.m_steamIDLobby))
                            steamDirectoryTailState.directoryPending.Remove(game.m_steamIDLobby.m_SteamID);
                    }
                    if (steamDirectoryTailState.directoryPending.Count == 0) CompleteDirectory();
                    return;
                }
                SteamMatchmaking.AddRequestLobbyListStringFilter("etgm_mod", DiscoveryMod, ELobbyComparison.k_ELobbyComparisonEqual);
                SteamMatchmaking.AddRequestLobbyListStringFilter("etgm_discovery", "1", ELobbyComparison.k_ELobbyComparisonEqual);
                if (directoryOnlyCompatible)
                    SteamMatchmaking.AddRequestLobbyListStringFilter("etgm_proto", WireProtocol.CompatibilityRevision.ToString(),
                        ELobbyComparison.k_ELobbyComparisonEqual);
                // A full lobby can still contain this account after its game
                // process restarts. Apply the account-aware join filter locally.
                SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(0);
                SteamMatchmaking.AddRequestLobbyListDistanceFilter(directoryNearby ? ELobbyDistanceFilter.k_ELobbyDistanceFilterClose
                    : ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
                SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
                if (steamDirectoryTailState.directoryQuery == null) steamDirectoryTailState.directoryQuery = CallResult<LobbyMatchList_t>.Create();
                steamDirectoryTailState.directoryQuery.Set(SteamMatchmaking.RequestLobbyList(), delegate(LobbyMatchList_t data, bool io)
                {
                    if (generation != steamDirectoryTailState.directoryGeneration || !directoryBusy) return;
                    try
                    {
                        if (io) { FailDirectory(MenuText("Steam query failed. Please try again.", "Steam 查询失败，请重试。")); return; }
                        for (int i = 0; i < data.m_nLobbiesMatching && i < 50; i++)
                        {
                            SteamRoomListing room = ReadDirectoryRoom(SteamMatchmaking.GetLobbyByIndex(i).m_SteamID);
                            if (room != null) steamDirectoryTailState.directoryIncoming.Add(room);
                        }
                        CompleteDirectory();
                    }
                    catch (Exception e) { FailDirectory(MenuText("Failed to read rooms: ", "读取房间失败：") + e.GetType().Name); }
                });
            }
            catch (Exception e) { FailDirectory(MenuText("Steam query failed: ", "Steam 查询失败：") + e.GetType().Name); }
        }

        private void CompleteDirectory()
        {
            directoryRooms.Clear();
            steamDirectoryTailState.directoryIncoming.Sort(SteamRoomListing.Compare);
            directoryRooms.AddRange(steamDirectoryTailState.directoryIncoming);
            directoryBusy = false; directoryError = "";
            directoryCompletedAt = Time.unscaledTime;
            directoryCompletedClock = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            directoryStale = false;
            steamDirectoryTailState.directoryFailureCount = 0;
            directoryRevision++;
        }

        private void FailDirectory(string reason)
        {
            if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            directoryBusy = false; directoryError = reason;
            directoryStale = directoryRooms.Count > 0;
            steamDirectoryTailState.directoryFailureCount++;
            // 有限退避（设计 §5.1）：失败后 2/4/8/16/30 秒，成功一次即清零；手动刷新仍受同一冷却约束。
            float backoff = Mathf.Min(30f, 2f * (float)Math.Pow(2, Math.Min(steamDirectoryTailState.directoryFailureCount, 4)));
            steamDirectoryTailState.directoryNextClick = Time.unscaledTime + backoff;
            steamDirectoryTailState.directoryPending.Clear(); steamDirectoryTailState.directoryGeneration++;
        }

        private void OnDirectoryData(LobbyDataUpdate_t data)
        {
            try
            {
                string id = data.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture);
                if (id == directoryJoinTarget)
                {
                    directoryJoinTarget = "";
                    if (data.m_bSuccess == 0) { directoryError = MenuText("Room closed or unreachable.", "房间已关闭或无法访问。"); return; }
                    SteamRoomListing room = ReadDirectoryRoom(data.m_ulSteamIDLobby);
                    if (room == null || !room.Joinable) { directoryError = MenuText("Room is full, seat not reserved, or incompatible.", "房间已满、未保留你的席位或版本不兼容。"); return; }
                    if (!BeginSteamJoinLobby(id)) { directoryError = steamError; return; }
                    networkMenuJoinView.SteamJoinAccepted(id);
                    networkMenuJoinView.MarkDirectoryOrigin();
                    joinClock.BeginAttempt(Time.unscaledTime);
                    SetNetworkMenuView(NetworkMenuView.Connecting);
                    return;
                }
                if (!directoryBusy || !steamDirectoryTailState.directoryPending.Remove(data.m_ulSteamIDLobby)) return;
                if (data.m_bSuccess != 0)
                {
                    SteamRoomListing room = ReadDirectoryRoom(data.m_ulSteamIDLobby);
                    if (room != null) steamDirectoryTailState.directoryIncoming.Add(room);
                }
                if (steamDirectoryTailState.directoryPending.Count == 0) CompleteDirectory();
            }
            catch (Exception e) { FailDirectory(MenuText("Failed to read rooms: ", "读取房间失败：") + e.GetType().Name); }
        }

        private void JoinDirectoryRoom(string id)
        {
            ulong value;
            if (directoryJoinTarget.Length > 0 || !ulong.TryParse(id, out value)) return;
            EnsureDirectoryCallback();
            directoryJoinTarget = id; steamDirectoryTailState.directoryJoinDeadline = Time.unscaledTime + 10f;
            if (!SteamMatchmaking.RequestLobbyData(new CSteamID(value)))
            { directoryJoinTarget = ""; directoryError = MenuText("Could not verify room. Refresh and retry.", "无法验证房间，请刷新后重试。"); }
        }

        private void TickSteamDirectory()
        {
            if (directoryBusy && Time.unscaledTime >= steamDirectoryTailState.directoryDeadline) FailDirectory(MenuText("Steam query timed out; keeping last results.", "Steam 查询超时，保留上次结果。"));
            if (directoryJoinTarget.Length > 0 && Time.unscaledTime >= steamDirectoryTailState.directoryJoinDeadline)
            { directoryJoinTarget = ""; directoryError = MenuText("Room verification timed out. Please retry.", "验证房间超时，请重试。"); }
            if (steamDirectoryVisibility.DirectoryVisible && !directoryBusy && directoryJoinTarget.Length == 0
                && Time.unscaledTime >= directoryRefreshAt)
                RequestSteamDirectory(false);
        }

        private void CancelSteamDirectory()
        {
            directoryBusy = false;
            steamDirectoryVisibility.HideDirectory();
            steamDirectoryTailState.directoryGeneration++; steamDirectoryTailState.directoryPending.Clear(); directoryJoinTarget = "";
            if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            steamDirectoryTailState.directoryQuery = null;
            if (steamDirectoryTailState.directoryDataUpdate != null) steamDirectoryTailState.directoryDataUpdate.Unregister();
            steamDirectoryTailState.directoryDataUpdate = null;
        }

        private void ClearSteamParticipantBindings()
        {
            steamParticipantBindings.Clear();
            steamRoomPublicationPending = false;
            steamRoomPublicationAt = steamDirectoryTailState.directoryMarkerAt = steamDifficultyRetryAt = 0f;
            steamPublishedDifficulty = byte.MaxValue;
            try { steamRoomPresence.Clear(); }
            catch (Exception e) { steamRoomDisposition.RecordError(e.Message); }
        }
    }
}
