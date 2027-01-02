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

    internal sealed class SteamDirectoryCoordinator
    {
        private readonly EtgMultiplayerPlugin.SteamDirectoryHost port;
        internal SteamDirectoryCoordinator(EtgMultiplayerPlugin.SteamDirectoryHost port) { this.port = port; }

        // LobbyRemovalFlow is shared with the session layer; never share entries between owners.
        private struct LobbyRemovalPort : LobbyRemovalFlow.IPort
        {
            private readonly SteamDirectoryCoordinator directory;
            internal LobbyRemovalPort(SteamDirectoryCoordinator owner) { directory = owner; }
            public Dictionary<Guid, EtgMultiplayerPlugin.PendingLobbyRemoval> Entries { get { return directory.pendingLobbyRemovals; } }
            public bool Hosting { get { return directory.port.Hosting; } }
            public bool Client { get { return directory.port.Client; } }
            public byte Kick { get { return directory.port.Kick; } }
            public byte Hello { get { return directory.port.Hello; } }
            public byte Reject { get { return directory.port.Reject; } }
            public float Now { get { return Time.unscaledTime; } }
            public string SteamId(PeerHandle handle) { return directory.port.IsSteamPeer(handle) ? directory.port.PeerSteamId(handle) : ""; }
            public byte[] Build(Guid attempt, int slot, bool rejection) { return directory.BuildLobbyRemoval(attempt, slot, rejection); }
            public void Send(byte[] packet, PeerHandle handle) { directory.port.Send(packet, handle); }
            public void Forget(string id, PeerHandle handle)
            {
                if (id.Length > 0) directory.port.Forget(id);
                else directory.port.CloseRemovedPeer(handle);
            }
            public Guid ReadId(byte[] packet, int offset) { return directory.port.ReadId(packet, offset); }
        }

        internal const byte RejectReasonRemoved = 5;
        internal readonly Dictionary<Guid, EtgMultiplayerPlugin.PendingLobbyRemoval> pendingLobbyRemovals =
            new Dictionary<Guid, EtgMultiplayerPlugin.PendingLobbyRemoval>();

        private byte[] BuildLobbyRemoval(Guid attempt, int slot, bool rejection)
        {
            byte[] packet = new byte[40];
            port.WriteRemovalHeader(packet, rejection ? port.Reject : port.Kick, rejection ? RejectReasonRemoved : (byte)0);
            packet[7] = port.Protocol;
            LobbyRemovalFlow.LobbyRemovalWrite32(packet, 8, unchecked((uint)port.Epoch));
            packet[12] = (byte)slot;
            Array.Copy(attempt.ToByteArray(), 0, packet, 24, 16);
            return packet;
        }

        internal void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle handle, int slot, bool rejection)
        {
            LobbyRemovalFlow.QueueLobbyRemoval(new LobbyRemovalPort(this), identity, attempt, handle, slot, rejection);
        }

        internal bool SteamRemovalPending(string sender)
        {
            return LobbyRemovalFlow.SteamRemovalPending(new LobbyRemovalPort(this), sender);
        }

        internal bool HasPendingLobbyRemovalForHandle(PeerHandle handle)
        {
            return LobbyRemovalFlow.HasPendingLobbyRemovalForHandle(new LobbyRemovalPort(this), handle);
        }

        internal void FinishLobbyRemoval(Guid identity)
        {
            LobbyRemovalFlow.FinishLobbyRemoval(new LobbyRemovalPort(this), identity);
        }

        internal void ClearLobbyRemovals()
        {
            LobbyRemovalFlow.ClearLobbyRemovals(new LobbyRemovalPort(this));
        }

        internal void TickLobbyRemovals()
        {
            LobbyRemovalFlow.TickLobbyRemovals(new LobbyRemovalPort(this));
        }

        internal bool HandleRemovedPeerPacket(byte[] packet, PeerHandle from, int offset = 0)
        {
            return LobbyRemovalFlow.HandleRemovedPeerPacket(new LobbyRemovalPort(this), packet, from, offset);
        }

        internal void AcceptLobbyRemoval(byte[] packet)
        {
            if (!port.Client || port.Attempt == Guid.Empty
                || port.ReadId(packet, 24) != port.Attempt) return;
            byte[] ack = (byte[])packet.Clone();
            ack[4] = port.Kick;
            ack[6] = 1;
            for (int i = 0; i < 3; i++) port.Send(ack, port.ManualPeer);
            string message = port.Text("You were removed by the room host.", "已被房主移出房间。");
            if (port.ExitAfterRemoval(message)) return;
            port.ReleaseProtection();
            port.ResetSession();
            port.Teardown("removed-from-lobby");
            port.LinkError(message);
            port.Log("LOBBY_REMOVED terminal; automatic retries stopped.");
            if (GameManager.HasInstance)
            {
                if (GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
                GameManager.Instance.LoadMainMenu();
                port.ReopenMenuAfterLeave();
            }
        }

        private const string DiscoveryMod = "etg-multiplayer";
        private string steamRoomName = "";
        internal readonly SteamRoomDirectoryVisibilityCore steamDirectoryVisibility = new SteamRoomDirectoryVisibilityCore();
        internal SteamRoomVisibility RoomVisibility { get { return steamDirectoryVisibility.RoomVisibility; } }
        internal readonly List<SteamRoomListing> directoryRooms = new List<SteamRoomListing>();
        internal readonly EtgMultiplayerPlugin.SteamDirectoryTailState steamDirectoryTailState = new EtgMultiplayerPlugin.SteamDirectoryTailState();
        internal bool DirectoryBusy { get; private set; }
        internal bool DirectoryFriends { get; set; }
        internal bool DirectoryOnlyJoinable { get; set; }
        internal bool DirectoryOnlyCompatible { get; set; }
        internal bool DirectoryNearby { get; set; }
        private const float DirectoryRefreshSeconds = 15f;
        internal readonly SteamDirectoryLocations directoryLocations = new SteamDirectoryLocations();
        private float steamDifficultyRetryAt;
        private byte steamPublishedDifficulty = byte.MaxValue;
        private int steamPublishedSeats;
        private float directoryRefreshAt;
        private string directoryError = "", directoryJoinTarget = "";
        private float directoryCompletedAt = -1f;
        private string directoryCompletedClock = "";
        private uint directoryRevision;
        private bool directoryStale;
        private readonly SteamParticipantBindings steamParticipantBindings = new SteamParticipantBindings();
        private bool steamRoomPublicationPending;
        private float steamRoomPublicationAt;
        internal const float SteamMembershipRefreshSeconds = 1f;
        internal readonly Dictionary<ulong, string> steamMembershipSnapshot = new Dictionary<ulong, string>(SteamLobbySession.Capacity);
        internal readonly List<ulong> steamMembershipOrder = new List<ulong>(SteamLobbySession.Capacity);
        internal readonly List<string> steamMembershipNames = new List<string>(SteamLobbySession.Capacity);
        private ulong steamMembershipLobby;
        private SteamLobbySession steamMembershipSession;
        private int steamMembershipOperation;
        private int steamMembershipPublishedVersion;

        internal string SteamRoomName { get { return steamRoomName; } set { steamRoomName = value; } }
        internal string DirectoryError { get { return directoryError; } }
        internal string DirectoryJoinTarget { get { return directoryJoinTarget; } }
        internal float DirectoryCompletedAt { get { return directoryCompletedAt; } }
        internal string DirectoryCompletedClock { get { return directoryCompletedClock; } }
        internal uint DirectoryRevision { get { return directoryRevision; } }
        internal bool DirectoryStale { get { return directoryStale; } }
        internal bool SteamRoomPublicationPending { get { return steamRoomPublicationPending; } }

        internal bool RefreshSteamMembership(ulong departed = 0UL)
        {
            if (port.Lobby == null || port.LobbyId.m_SteamID == 0UL) return false;
            bool scopeChanged = steamMembershipLobby != port.LobbyId.m_SteamID || steamMembershipSession != port.Lobby
                || steamMembershipOperation != port.Lobby.OperationGeneration;
            bool publish = false;
            float now = Time.unscaledTime;
            if (steamDirectoryVisibility.TryBeginMembershipRefresh(scopeChanged, now, SteamMembershipRefreshSeconds))
            {
                steamMembershipLobby = port.LobbyId.m_SteamID;
                steamMembershipSession = port.Lobby;
                steamMembershipOperation = port.Lobby.OperationGeneration;
                steamMembershipOrder.Clear();
                try
                {
                    int count = SteamMatchmaking.GetNumLobbyMembers(port.LobbyId);
                    if (count >= 1 && count <= SteamLobbySession.Capacity)
                        for (int index = 0; index < count; index++)
                        {
                            ulong member = SteamMatchmaking.GetLobbyMemberByIndex(port.LobbyId, index).m_SteamID;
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
            if (publish || steamMembershipPublishedVersion != port.Lobby.LobbyMembersVersion)
            {
                port.Lobby.SetLobbyMembers(steamMembershipNames);
                steamMembershipPublishedVersion = port.Lobby.LobbyMembersVersion;
            }
            return true;
        }

        internal bool IsActualSteamMember(string id)
        {
            ulong member;
            string known;
            return ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                && RefreshSteamMembership() && steamMembershipSnapshot.TryGetValue(member, out known) && known == id;
        }

        internal static bool IsActualSteamMember(CSteamID lobby, string id)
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

        internal bool IsExpectedSteamMember(string id)
        {
            ulong member;
            string known;
            return ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                && RefreshSteamMembership() && steamMembershipSnapshot.TryGetValue(member, out known)
                && known == id && !port.Removed(known) && ExpectedSteamLobbyMember(member, known);
        }

        private bool ExpectedSteamLobbyMember(ulong member, string id)
        {
            ulong host = port.Lobby.HostSteamIdValue;
            bool hostSide = port.IsHostSide();
            bool retained = steamParticipantBindings.Contains(id);
            if (hostSide && (port.Started || port.Returning || port.Stage != 0) && !retained)
            {
                bool allowHotJoin = port.Started && !port.Returning && port.Stage == 0
                    && port.AllowJoinHere()
                    && port.OccupiedSeats() < SteamLobbySession.Capacity;
                if (!allowHotJoin) return false;
            }
            if (hostSide && RoomVisibility == SteamRoomVisibility.Friends
                && !retained && port.Lobby.SlotOf(id) < 0)
            {
                if (SteamFriends.GetFriendRelationship(new CSteamID(member))
                    != EFriendRelationship.k_EFriendRelationshipFriend) return false;
            }
            return port.Lobby.ExpectedLobbyMember(id, member == host);
        }

        internal bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot)
        {
            if (!port.IsSteamPeer(handle)) return true;
            string sender = port.PeerSteamId(handle);
            if (!IsExpectedSteamMember(sender)) return false;
            int previous = steamParticipantBindings.Count;
            bool accepted = steamParticipantBindings.TryBind(port.Lobby, sender, identity, slot);
            if (accepted && previous != steamParticipantBindings.Count) PublishSteamRecoveryMembers();
            return accepted;
        }

        internal bool IsSteamControlPeer(string id)
        {
            ulong member;
            string known;
            if (!ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out member)
                || !RefreshSteamMembership() || !steamMembershipSnapshot.TryGetValue(member, out known) || known != id) return false;
            return port.Removed(known) ? port.IsHostSide() : ExpectedSteamLobbyMember(member, known);
        }

        internal bool SteamPacketAuthorized(ulong member, byte[] packet, int offset, int count)
        {
            string id;
            if (!RefreshSteamMembership() || !steamMembershipSnapshot.TryGetValue(member, out id))
            {
                if (packet != null && count >= 8 && offset >= 0 && offset <= packet.Length - count
                    && packet[offset + 4] == port.Leave
                    && port.CompletePacket(packet, offset, count)
                    && port.Lobby != null)
                {
                    string memberId = member.ToString(CultureInfo.InvariantCulture);
                    if (port.IsHostSide() ? steamParticipantBindings.Contains(memberId)
                        : (port.Lobby.HostSteamIdValue != 0UL && member == port.Lobby.HostSteamIdValue))
                        return true;
                }
                return false;
            }
            if (!port.Removed(id)) return ExpectedSteamLobbyMember(member, id);
            if (!port.IsHostSide() || packet == null || count < 8 || offset < 0 || offset > packet.Length - count)
                return false;
            byte opcode = packet[offset + 4];
            return (opcode == port.Hello || (opcode == port.Kick && packet[offset + 6] == 1)
                || (opcode == port.Leave && steamParticipantBindings.Contains(id)))
                && port.CompletePacket(packet, offset, count);
        }

        internal void ReleaseSteamParticipant(Guid identity)
        {
            string sender = steamParticipantBindings.Release(port.Lobby, identity);
            if (sender.Length > 0) PublishSteamRecoveryMembers();
            if (sender.Length > 0 && !SteamRemovalPending(sender))
                port.Forget(sender);
        }

        private void PublishSteamRecoveryMembers()
        {
            if (!port.HasLobby || !port.IsHostSide()) return;
            steamRoomPublicationPending = true;
            steamRoomPublicationAt = 0f;
        }

        internal void TickSteamRoomPublication()
        {
            if (port.HasLobby && Time.unscaledTime >= steamDirectoryTailState.directoryMarkerAt)
            {
                steamDirectoryTailState.directoryMarkerAt = Time.unscaledTime + DirectoryRefreshSeconds;
                if (port.IsHostSide()) directoryLocations.Publish(port.LobbyId,
                    RoomVisibility == SteamRoomVisibility.Public, port.BridgeRoot());
            }
            if (!port.HasLobby || !port.IsHostSide()) return;
            // 仅改难度时不重开准入，也不必等下一次房间阶段变化。
            if (Time.unscaledTime >= steamDifficultyRetryAt)
            {
                byte preset = port.Difficulty();
                if (preset != steamPublishedDifficulty) PublishSteamDifficulty(preset);
            }
            if (steamRoomPublicationPending)
            {
                if (Time.unscaledTime < steamRoomPublicationAt) return;
            }
            else if (port.Started || port.Returning || port.Stage != 0 || port.OccupiedSeats() == steamPublishedSeats) return;
            // Retry the current gameplay phase, not a failed transition that may
            // have been cancelled while the SDK was unavailable.
            string phase = port.Started ? "in_run" : port.Returning ? "returning"
                : port.Stage != 0 ? "starting" : "lobby";
            SetSteamRoomJoinable(phase == "lobby", phase);
        }

        internal void ReleaseStaleSteamLobby(ulong value)
        {
            if (value == 0 || value == port.LobbyId.m_SteamID) return;
            if (port.Lobby != null && port.Lobby.CurrentLobbyId == value.ToString(CultureInfo.InvariantCulture)) return;
            try { SteamMatchmaking.LeaveLobby(new CSteamID(value)); }
            catch (Exception e) { port.Log("Stale lobby cleanup: " + e.Message); }
        }

        internal bool PublishSteamDiscovery(string phase)
        {
            if (port.LobbyId.m_SteamID == 0) return false;
            int seats = port.OccupiedSeats();
            string[,] fields = {
                { "etgm_mod", DiscoveryMod }, { "etgm_discovery", "1" },
                { "etgm_proto", WireProtocol.CompatibilityRevision.ToString(CultureInfo.InvariantCulture) },
                { "etgm_name", SteamRoomText.Clean(steamRoomName, 64) },
                { "etgm_phase", phase }, { "etgm_mode", "standard" },
                { SteamRejoinRules.MetadataKey, steamParticipantBindings.RecoveryMembers },
                { SteamRejoinRules.MidRunJoinMetadataKey, (port.AllowMidRunJoin && (!port.Started || port.AllowJoinHere())) ? "1" : "0" },
                { "etgm_members", seats.ToString(CultureInfo.InvariantCulture) },
                { "etgm_visibility", RoomVisibility == SteamRoomVisibility.Public ? "public" : "friends" }
            };
            for (int i = 0; i < fields.GetLength(0); i++)
                if (!SteamMatchmaking.SetLobbyData(port.LobbyId, fields[i, 0], fields[i, 1])) return false;
            steamPublishedSeats = seats;
            PublishSteamDifficulty(port.Difficulty());
            PublishSteamModManifest();
            return true;
        }

        private void PublishSteamModManifest()
        {
            string[] chunks = LocalModInventory.GetHostModChunks();
            SteamMatchmaking.SetLobbyData(port.LobbyId, SteamModManifest.LobbyKeyCount,
                chunks.Length.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < chunks.Length; i++)
                SteamMatchmaking.SetLobbyData(port.LobbyId, SteamModManifest.ChunkKey(i), chunks[i]);
        }

        private void PublishSteamDifficulty(byte preset)
        {
            if (preset == byte.MaxValue) return; // 建房草稿阶段可能还没有权威档位。
            try
            {
                if (SteamMatchmaking.SetLobbyData(port.LobbyId, SteamLobbyMetadata.DifficultyKey,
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

        internal bool SetSteamRoomJoinable(bool joinable, string phase)
        {
            if (!port.HasLobby || !port.IsHostSide()) return true;
            bool published = TrySetSteamRoomJoinable(joinable, phase);
            steamRoomPublicationPending = !published;
            steamRoomPublicationAt = Time.unscaledTime + 1f;
            port.RefreshRoster(); // Apply connect changes on the host now, without waiting for the roster tick.
            return published;
        }

        private bool TrySetSteamRoomJoinable(bool joinable, string phase)
        {
            try
            {
                if (!SteamMatchmaking.SetLobbyJoinable(port.LobbyId, false)) return false;
                SteamLobbyMetadata meta;
                string error;
                if (!SteamLobbyMetadata.TryParse(SteamMatchmaking.GetLobbyData(port.LobbyId, SteamLobbyMetadata.Key),
                    out meta, out error)) return false;
                meta.Joinable = joinable;
                int totalMembers = port.OccupiedSeats();
                bool midRunOpen = port.AllowMidRunJoin && (phase != "in_run" || port.AllowJoinHere());
                bool open = SteamRejoinRules.SdkJoinable(joinable, phase, steamParticipantBindings.Count,
                    midRunOpen, totalMembers, SteamLobbySession.Capacity);
                if (!open && joinable && phase == "lobby" && steamParticipantBindings.Count > 0)
                    open = RefreshSteamMembership() && steamParticipantBindings.HasAbsentMember(steamMembershipNames);
                return SteamMatchmaking.SetLobbyData(port.LobbyId, SteamLobbyMetadata.Key, meta.Serialize())
                    && PublishSteamDiscovery(phase)
                    && (!open || SteamMatchmaking.SetLobbyJoinable(port.LobbyId, true));
            }
            catch (Exception e) { port.Disposition.RecordError(e.Message); return false; }
        }

        internal bool ChangeSteamVisibility(SteamRoomVisibility next)
        {
            // 设计 §4.2：仅房主、仅 LobbyReady 阶段、未开局且不在出发倒计时中可改。
            if (!port.IsHostSide() || port.Started || next == SteamRoomVisibility.Unselected
                || !SteamVisibilityChangeAvailable()
                || port.Stage != 0 || port.Returning) return false;
            if (next == SteamRoomVisibility.Public && EtgMultiplayerPlugin.SelectedSteamBackendKind() == SteamBackendKind.LegacyP2P)
            {
                port.Disposition.RecordError(port.Text("Legacy P2P supports friends-only rooms.", "Legacy P2P 仅支持好友房。"));
                return false;
            }
            // A friend can already be connecting before the host sees its first callback.
            // Keep this lobby ID friends-only; a new public lobby starts with no ICE permission.
            if (next == SteamRoomVisibility.Public && RoomVisibility == SteamRoomVisibility.Friends
                && EtgMultiplayerPlugin.SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                port.Disposition.RecordError(port.Text("To make a public Sockets room, leave this friends-only room and create a new public room.",
                    "要开公开房，请退出当前 Sockets 好友房，再新建公开房。"));
                return false;
            }
            port.Disposition.ClearError();
            try
            {
                if (!SteamMatchmaking.SetLobbyJoinable(port.LobbyId, false)) return false;
                ELobbyType type = next == SteamRoomVisibility.Public ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
                if (!SteamMatchmaking.SetLobbyType(port.LobbyId, type))
                { SetSteamRoomJoinable(true, "lobby"); return false; }
                steamDirectoryVisibility.SelectRoomVisibility(next);
                directoryLocations.Publish(port.LobbyId, next == SteamRoomVisibility.Public, port.BridgeRoot());
                if (SetSteamRoomJoinable(true, "lobby"))
                {
                    port.Notice(next == SteamRoomVisibility.Public
                        ? port.Text("Room is now public.", "房间已设为公开。")
                        : port.Text("Room is now friends only. Teammates already in stay.",
                            "房间已设为仅好友可见；已准入的队友保留。"), 4f);
                    return true;
                }
                // Keep the confirmed SDK type, even when metadata publication fails.
                port.Disposition.RecordError(port.Text("Visibility changed, but publication failed. Room is closed to new joins.",
                    "可见性已更改，但发布失败，已暂停新成员加入。"));
                return false;
            }
            catch (Exception e) { port.Disposition.RecordError(e.Message); return false; }
        }

        internal bool SteamVisibilityChangeAvailable()
        {
            return port.IsHostSide() && !port.Started && !port.Returning && port.Stage == 0
                && !port.EntryCommitted && Foyer.DoMainMenu && port.Lobby != null
                && (port.Lobby.Phase == SteamLobbyPhase.LobbyReady
                    || port.Lobby.Phase == SteamLobbyPhase.SessionHandshake);
        }

        internal bool ValidateSteamRoomAuthority(CSteamID lobby, string text, out bool recovering)
        {
            recovering = false;
            SteamLobbyMetadata meta;
            string error;
            if (!SteamLobbyMetadata.TryParse(text, out meta, out error)) return false;
            uint content = port.Content();
            if (content == 0 || !meta.MatchesCapabilities(WireProtocol.CompatibilityRevision, port.RecoveryFormat,
                content.ToString("X8"), EtgMultiplayerPlugin.ActiveSteamTransportCapability)) return false;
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
            int preJoinCount = IsActualSteamMember(lobby, port.OwnId()) && memberCount > 0
                ? memberCount - 1 : memberCount;
            int advertisedMembers;
            int effectiveCount = int.TryParse(SteamMatchmaking.GetLobbyData(lobby, "etgm_members"), NumberStyles.None,
                CultureInfo.InvariantCulture, out advertisedMembers) && advertisedMembers > preJoinCount
                ? advertisedMembers : preJoinCount;
            if (owner != meta.HostSteamId || owner == port.OwnId() || !IsActualSteamMember(lobby, owner)
                || SteamMatchmaking.GetLobbyData(lobby, "etgm_mod") != DiscoveryMod
                || SteamMatchmaking.GetLobbyData(lobby, "etgm_discovery") != "1"
                || !SteamRejoinRules.CanJoin(meta.Joinable, phase, members, port.OwnId(),
                    midRunAllowed, effectiveCount, memberCap)) return false;
            recovering = SteamRejoinRules.IsRecoveryPhase(phase)
                && SteamRejoinRules.Contains(members, port.OwnId());
            if (!recovering && phase == "in_run" && midRunAllowed && memberCap > 0 && effectiveCount < memberCap)
                port.Disposition.MarkMidRunEntry();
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
            if (phase == "publishing" || phase == "closing" || (!DirectoryFriends && visibility != "public")) return null;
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
            uint content = port.Content();
            bool compatible = content != 0 && meta.MatchesCapabilities(WireProtocol.CompatibilityRevision, port.RecoveryFormat,
                content.ToString("X8"), EtgMultiplayerPlugin.ActiveSteamTransportCapability);
            string difficulty = SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.DifficultyKey);
            if (difficulty != "0" && difficulty != "1" && difficulty != "2" && difficulty != "3") difficulty = "";
            bool hasModList;
            List<ModEntry> hostMods = ReadSteamModManifest(lobby, out hasModList);
            return new SteamRoomListing {
                Id = id.ToString(CultureInfo.InvariantCulture),
                Name = SteamRoomText.Clean(SteamMatchmaking.GetLobbyData(lobby, "etgm_name"), 64),
                Host = SteamRoomText.Clean(SteamFriends.GetFriendPersonaName(owner), 48),
                Members = combinedCount, Capacity = cap, Phase = phase, Visibility = visibility, Proto = meta.Protocol,
                Recovery = meta.Recovery, Backend = meta.TransportCapability, PredictedMs = directoryLocations.Estimate(lobby, visibility),
                Mode = SteamRoomText.Clean(SteamMatchmaking.GetLobbyData(lobby, "etgm_mode"), 16),
                DifficultyCode = difficulty,
                HasModList = hasModList,
                HostMods = hostMods,
                Compatible = compatible,
                Joinable = compatible && SteamTransportCapabilities.SupportsVisibility(meta.TransportCapability, visibility)
                    && (phase != "lobby" || visibility == "public"
                        || SteamFriends.GetFriendRelationship(owner) == EFriendRelationship.k_EFriendRelationshipFriend)
                    && SteamRejoinRules.CanJoin(meta.Joinable, phase,
                    SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MetadataKey), port.OwnId(),
                    SteamMatchmaking.GetLobbyData(lobby, SteamRejoinRules.MidRunJoinMetadataKey) == "1", combinedCount, cap)
                    && (count < cap || IsActualSteamMember(lobby, port.OwnId()))
            };
        }

        private static List<ModEntry> ReadSteamModManifest(CSteamID lobby, out bool hasModList)
        {
            hasModList = false;
            string countText = SteamMatchmaking.GetLobbyData(lobby, SteamModManifest.LobbyKeyCount);
            int chunkCount;
            if (string.IsNullOrEmpty(countText)
                || !int.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out chunkCount)
                || chunkCount < 0)
                return null;
            hasModList = true;
            if (chunkCount == 0) return new List<ModEntry>();
            int limit = Math.Min(chunkCount, SteamModManifest.MaxChunks);
            List<string> chunks = new List<string>(limit);
            for (int i = 0; i < limit; i++)
                chunks.Add(SteamMatchmaking.GetLobbyData(lobby, SteamModManifest.ChunkKey(i)));
            return SteamModManifest.ParseChunks(chunks);
        }

        internal void RequestSteamDirectory(bool force)
        {
            port.Install();
            if (directoryJoinTarget.Length > 0 || (!force && DirectoryBusy)
                || (!force && Time.unscaledTime < steamDirectoryTailState.directoryNextClick)) return;
            if (force && DirectoryBusy)
            {
                steamDirectoryTailState.directoryGeneration++;
                steamDirectoryTailState.directoryPending.Clear();
                DirectoryBusy = false;
                if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            }
            if (port.Lobby == null || !port.Lobby.SteamEntryAvailable)
            { directoryError = port.Availability(); return; }
            EnsureDirectoryCallback();
            steamDirectoryTailState.directoryNextClick = Time.unscaledTime + 2f;
            directoryRefreshAt = Time.unscaledTime + DirectoryRefreshSeconds;
            steamDirectoryTailState.directoryDeadline = Time.unscaledTime + 10f;
            DirectoryBusy = true; directoryError = ""; steamDirectoryTailState.directoryIncoming.Clear(); steamDirectoryTailState.directoryPending.Clear();
            int generation = ++steamDirectoryTailState.directoryGeneration;
            try
            {
                directoryLocations.BeginQuery(port.BridgeRoot());
                if (DirectoryFriends)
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
                if (DirectoryOnlyCompatible)
                    SteamMatchmaking.AddRequestLobbyListStringFilter("etgm_proto", WireProtocol.CompatibilityRevision.ToString(),
                        ELobbyComparison.k_ELobbyComparisonEqual);
                // A full lobby can still contain this account after its game
                // process restarts. Apply the account-aware join filter locally.
                SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(0);
                SteamMatchmaking.AddRequestLobbyListDistanceFilter(DirectoryNearby ? ELobbyDistanceFilter.k_ELobbyDistanceFilterClose
                    : ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
                SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
                if (steamDirectoryTailState.directoryQuery == null) steamDirectoryTailState.directoryQuery = CallResult<LobbyMatchList_t>.Create();
                steamDirectoryTailState.directoryQuery.Set(SteamMatchmaking.RequestLobbyList(), delegate(LobbyMatchList_t data, bool io)
                {
                    if (generation != steamDirectoryTailState.directoryGeneration || !DirectoryBusy) return;
                    try
                    {
                        if (io) { FailDirectory(port.Text("Steam query failed. Please try again.", "Steam 查询失败，请重试。")); return; }
                        for (int i = 0; i < data.m_nLobbiesMatching && i < 50; i++)
                        {
                            SteamRoomListing room = ReadDirectoryRoom(SteamMatchmaking.GetLobbyByIndex(i).m_SteamID);
                            if (room != null) steamDirectoryTailState.directoryIncoming.Add(room);
                        }
                        CompleteDirectory();
                    }
                    catch (Exception e) { FailDirectory(port.Text("Failed to read rooms: ", "读取房间失败：") + e.GetType().Name); }
                });
            }
            catch (Exception e) { FailDirectory(port.Text("Steam query failed: ", "Steam 查询失败：") + e.GetType().Name); }
        }

        private void CompleteDirectory()
        {
            directoryRooms.Clear();
            steamDirectoryTailState.directoryIncoming.Sort(SteamRoomListing.Compare);
            directoryRooms.AddRange(steamDirectoryTailState.directoryIncoming);
            DirectoryBusy = false; directoryError = "";
            directoryCompletedAt = Time.unscaledTime;
            directoryCompletedClock = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            directoryStale = false;
            steamDirectoryTailState.directoryFailureCount = 0;
            directoryRevision++;
        }

        private void FailDirectory(string reason)
        {
            if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            DirectoryBusy = false; directoryError = reason;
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
                    // Steam may deliver the reply before this frame's directory tick.
                    if (ExpireDirectoryJoin()) return;
                    directoryJoinTarget = "";
                    if (data.m_bSuccess == 0) { directoryError = port.Text("Room closed or unreachable.", "房间已关闭或无法访问。"); return; }
                    SteamRoomListing room = ReadDirectoryRoom(data.m_ulSteamIDLobby);
                    if (room == null || !room.Joinable) { directoryError = port.Text("Room is full, seat not reserved, or incompatible.", "房间已满、未保留你的席位或版本不兼容。"); return; }
                    if (!port.Join(id)) { directoryError = port.Disposition.Error; return; }
                    port.DirectoryJoinAccepted(id);
                    return;
                }
                if (!DirectoryBusy || !steamDirectoryTailState.directoryPending.Remove(data.m_ulSteamIDLobby)) return;
                if (data.m_bSuccess != 0)
                {
                    SteamRoomListing room = ReadDirectoryRoom(data.m_ulSteamIDLobby);
                    if (room != null) steamDirectoryTailState.directoryIncoming.Add(room);
                }
                if (steamDirectoryTailState.directoryPending.Count == 0) CompleteDirectory();
            }
            catch (Exception e) { FailDirectory(port.Text("Failed to read rooms: ", "读取房间失败：") + e.GetType().Name); }
        }

        internal void JoinDirectoryRoom(string id)
        {
            ulong value;
            if (directoryJoinTarget.Length > 0 || !ulong.TryParse(id, out value)) return;
            EnsureDirectoryCallback();
            directoryJoinTarget = id; steamDirectoryTailState.directoryJoinDeadline = Time.unscaledTime + 10f;
            if (!SteamMatchmaking.RequestLobbyData(new CSteamID(value)))
            { directoryJoinTarget = ""; directoryError = port.Text("Could not verify room. Refresh and retry.", "无法验证房间，请刷新后重试。"); }
        }

        private bool ExpireDirectoryJoin()
        {
            if (directoryJoinTarget.Length == 0 || Time.unscaledTime < steamDirectoryTailState.directoryJoinDeadline) return false;
            directoryJoinTarget = "";
            directoryError = port.Text("Room verification timed out. Please retry.", "验证房间超时，请重试。");
            return true;
        }

        internal void TickSteamDirectory()
        {
            if (DirectoryBusy && Time.unscaledTime >= steamDirectoryTailState.directoryDeadline) FailDirectory(port.Text("Steam query timed out; keeping last results.", "Steam 查询超时，保留上次结果。"));
            ExpireDirectoryJoin();
            if (steamDirectoryVisibility.DirectoryVisible && !DirectoryBusy && directoryJoinTarget.Length == 0
                && Time.unscaledTime >= directoryRefreshAt)
                RequestSteamDirectory(false);
        }

        internal void CancelSteamDirectory()
        {
            DirectoryBusy = false;
            steamDirectoryVisibility.HideDirectory();
            steamDirectoryTailState.directoryGeneration++; steamDirectoryTailState.directoryPending.Clear(); directoryJoinTarget = "";
            if (steamDirectoryTailState.directoryQuery != null) steamDirectoryTailState.directoryQuery.Cancel();
            steamDirectoryTailState.directoryQuery = null;
            if (steamDirectoryTailState.directoryDataUpdate != null) steamDirectoryTailState.directoryDataUpdate.Unregister();
            steamDirectoryTailState.directoryDataUpdate = null;
        }

        internal void ClearSteamParticipantBindings()
        {
            steamParticipantBindings.Clear();
            steamRoomPublicationPending = false;
            steamRoomPublicationAt = steamDirectoryTailState.directoryMarkerAt = steamDifficultyRetryAt = 0f;
            steamPublishedDifficulty = byte.MaxValue;
            steamPublishedSeats = 0;
            try { port.ClearPresence(); }
            catch (Exception e) { port.Disposition.RecordError(e.Message); }
        }
    }
}
