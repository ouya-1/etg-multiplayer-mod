using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct FoyerLobbyWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Word;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;
        }

        private static void WriteFoyerLobbyWire(byte[] target, int offset, int value)
        {
            WriteFoyerLobbyWire(target, offset, unchecked((uint)value));
        }

        private static void WriteFoyerLobbyWire(byte[] target, int offset, uint value)
        {
            CopyFoyerLobbyWire(target, offset, new FoyerLobbyWireBits { Word = value });
        }

        private static void CopyFoyerLobbyWire(byte[] target, int offset, FoyerLobbyWireBits bits)
        {
            if (target == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > target.Length - 4) throw new ArgumentException();
            target[offset] = bits.B0;
            target[offset + 1] = bits.B1;
            target[offset + 2] = bits.B2;
            target[offset + 3] = bits.B3;
        }

        private const byte MsgLobbyReady = 0xA5;
        private const byte MsgLobbyState = 0xA6;
        private const byte MsgLobbyAck = 0xA7;
        private const byte MsgLobbyName = 0xA8;
        private const byte MsgLobbyFoyerReady = 0xA9;
        private const byte MsgLobbyGameplayBegin = 0xAA;
        private const byte MsgLobbyKick = 0xAB;
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly List<string> foyerLobbyEvents = new List<string>();
        private readonly FoyerLobbyMembershipCore lobbyMembership = new FoyerLobbyMembershipCore();
        private uint lobbyEpoch { get { return lobbyMembership.Epoch; } }
        private uint lobbyRevision { get { return lobbyMembership.Revision; } }
        private byte lobbyMembers { get { return lobbyMembership.Members; } }
        private byte lastPublishedLobbyHoldMask { get { return lobbyMembership.PublishedHolds; } }
        private float lobbyHostLostAt { get { return lobbyMembership.HostLostAt; } }
        private float lobbyNameAt { get { return lobbyMembership.NextNameAt; } }

        private readonly LobbyReadinessCore lobbyReadiness = new LobbyReadinessCore();
        private byte lobbyReady { get { return lobbyReadiness.Ready; } }
        private byte lobbyAcks { get { return lobbyReadiness.Acks; } }
        private byte lobbyStage { get { return lobbyReadiness.Stage; } }
        private byte lobbySeconds { get { return lobbyReadiness.Seconds; } }
        private byte lobbyFoyerMask { get { return lobbyReadiness.FoyerMask; } }
        private bool lobbyReadyPending { get { return lobbyReadiness.ReadyPending; } }
        private bool lobbyDifficultyKnown { get { return lobbyReadiness.DifficultyKnown; } }
        private RunDifficultyRules lobbyDifficulty { get { return lobbyReadiness.Difficulty; } }

        private uint lobbyStartId, lobbySeenRevision, lobbyRequestId, lobbyRetiredEpoch;
        // The authoritative lobby snapshot defaults to allowing duplicate characters and friendly goop damage.
        private readonly LobbyRuleSnapshotCore lobbyRuleSnapshot = new LobbyRuleSnapshotCore();
        private byte lobbyRules { get { return lobbyRuleSnapshot.Rules; } }
        private uint lobbyConfigRevision;
        private uint challengeCommitEpoch, challengeCommitStartId;
        private bool lobbyStartSuppressed;
        private string lobbyStartRefusal;
        private uint rejectedConfigRevision;
        private int rejectedBalance;
        // 同角色策略的逐席位"角色 ID + 1"读数（0 = 未知/空位）与最近一次算出的冲突掩码。
        private readonly byte[] lobbyCharacterMask = new byte[MaxPeers + 1];
        private byte lobbyConflictMask;
        // 设计 §8：大厅掉线保留窗口 30 秒（与 PeerTimeout 协调：8s 判离线，再保留 30s 等原身份重连，
        // 不是第二套互相矛盾的连接超时）。
        private const float LobbyReconnectHoldSeconds = 30f;
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private byte lobbyHoldMask;
        private byte lobbySteamOriginMask;
        private readonly byte[] lobbyHoldSeconds = new byte[MaxPeers + 1];
        private bool lobbyReadyDesired, lobbyReturning;
        private bool pendingRuleEditMenu;
        private float lobbyRequestAt, lobbyBroadcastAt, lobbyPrepareAt, lobbyCountdownAt, lobbyFoyerAt;
        private float lobbyStartDiagnosticAt, lobbyReadyEpochDiagnosticAt, foyerReadyEpochDiagnosticAt,
            lobbyStateEpochDiagnosticAt;
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly uint[] lobbyAcknowledgedRequests = new uint[MaxPeers + 1];
        private readonly float[] lobbyReadyRequestTimes = new float[MaxPeers + 1];
        private sealed class FoyerLobbyTailState
        {
            internal readonly float[] lobbyNameRequestTimes = new float[MaxPeers + 1];
            internal PlayerController foyerLobbyInputPlayer;
            internal Material foyerLobbyButtonMaterial;
            internal readonly Dictionary<string, Texture2D> foyerLobbyTextures = new Dictionary<string, Texture2D>();
            internal readonly dfButton[] lobbyChallengeChoices = new dfButton[3];
            internal FoyerCharacterSelectFlag foyerLobbyHiddenHint;
        }
        private readonly FoyerLobbyTailState foyerLobbyTailState = new FoyerLobbyTailState();
        private byte lobbyLocalCharacter = 255;
        private dfPanel foyerLobbyPanel;
        private dfLabel[] foyerLobbyRuleLines;
        private dfButton foyerLobbyRulesButton;
        // 用户裁定（2026-09-24）：大厅是和设计稿一样的**占满画面**的面板，插入在进入选角大厅之前，
        // 不是悬浮在选角大厅右上角的小窗；面板打开期间本机玩法输入由 UI 接管（设计 §2.5），
        // 收起后才允许在前厅自由移动（夹具的"等待不锁输入"断言配合收起点）。
        private readonly FoyerLobbyNavigationCore foyerLobbySelection = new FoyerLobbyNavigationCore();
        private bool foyerLobbyCollapsed { get { return foyerLobbySelection.IsCollapsed; } }
        private const string FoyerLobbyInput = "etgm-foyer-lobby";
        private readonly List<string> foyerLanAddresses = new List<string>();
        private int foyerLanIndex { get { return foyerLobbySelection.LanIndex; } }
        private bool foyerLanScanned;

        private bool LocalFoyerReady()
        {
            GameManager gm = GameManager.Instance;
            return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && !gm.IsPaused && gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.gameObject != null;
        }

        private byte ConnectedLobbyMembers()
        {
            byte mask = 1;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
                if (entry.Value.assignedSlot > 0 && entry.Value.lastRx < PeerTimeout)
                    mask |= (byte)(1 << entry.Value.assignedSlot);
            // 设计 §8：重连保留中的席位仍然算成员——它们计入开局条件并阻挡开局，
            // 不能被"掉线即移除成员"悄悄满足。
            foreach (int slot in lobbyHolds.Keys) mask |= (byte)(1 << slot);
            return mask;
        }

        private bool LobbyAdmissionsClear()
        {
            foreach (Peer peer in peers.Values)
                if (peer.lastRx < PeerTimeout
                    && (peer.assignedSlot == 0 || !peer.contentVerified || peer.recoveryRequired))
                    return false;
            return true;
        }

        private bool LobbyCharactersKnown()
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if ((lobbyMembers & (1 << slot)) == 0 || slot == (IsClient ? mySlot : 0)) continue;
                Peer player;
                if (!remotePlayers.TryGetValue(slot, out player) || !player.hasIdentity) return false;
            }
            return true;
        }

        private byte ConnectedLobbySteamOriginMask()
        {
            byte mask = SteamHasLobby ? (byte)1 : (byte)0;
            mask |= (byte)(lobbySteamOriginMask & lobbyHoldMask);
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0 || peer.assignedSlot > MaxPeers) continue;
                byte bit = (byte)(1 << peer.assignedSlot);
                if (IsSteamPeerHandle(pair.Key)) mask |= bit;
                else mask &= (byte)~bit;
            }
            return mask;
        }

        private void ResetFoyerLobby()
        {
            ResetFoyerRushEntry();
            lobbyStartId = lobbySeenRevision = 0;
            lobbyMembership.ClearVersion();
            challengeCommitEpoch = challengeCommitStartId = 0;
            lobbyStartSuppressed = false;
            lobbyStartRefusal = null;
            lobbyReadiness.ClearFoyerSeats();
            lobbyMembership.ClearMembers();
            lobbyRuleSnapshot.ResetForLobby();
            lobbyReadiness.ForgetDifficulty();
            lobbyConfigRevision = 0;
            lobbyConflictMask = 0;
            lobbyReturning = false;
            lobbyReadiness.RetireReadyRequest();
            lobbyBroadcastAt = 0f;
            lobbyStartDiagnosticAt = lobbyReadyEpochDiagnosticAt =
                foyerReadyEpochDiagnosticAt = lobbyStateEpochDiagnosticAt = 0f;
            foyerGateDiagnostics.ResetForLobby();
            lobbyNames.Clear();
            foyerLobbyEvents.Clear();
            lobbyHolds.Clear();
            lobbyHoldMask = 0;
            lobbySteamOriginMask = 0;
            lobbyMembership.ClearPublishedHolds();
            Array.Clear(lobbyHoldSeconds, 0, lobbyHoldSeconds.Length);
            lobbyMembership.ClearHostLoss();
            foyerLobbySelection.Collapse();
            pendingRuleEditMenu = false;
            sessionAdmission.RevokeTeamEntry();
            teamEntry.ResetForLobbyReturn();
            Array.Clear(lobbyAcknowledgedRequests, 0, lobbyAcknowledgedRequests.Length);
            lobbyLocalCharacter = 255;
            foyerLanScanned = false;
            foyerLanAddresses.Clear();
            foyerLobbySelection.ResetLanSelection();
            HideFoyerLobby();
        }

        private void RetireFoyerLobby()
        {
            bool returning = hosting && !IsClient && sessionStarted;
            bool preserveRules = hosting && !IsClient;
            byte savedLobbyRules = lobbyRules;
            RunDifficultyRules savedDifficulty = lobbyDifficulty;
            uint savedConfigRevision = lobbyConfigRevision;
            // 设计 §4：发现字段的 phase 要反映"全队正在回大厅"；回到 LobbyOpen 后
            // TickFoyerLobby 会把它写回 lobby 并恢复 joinable（返回期间不接受新成员）。
            if (returning && SteamHasLobby) SetSteamRoomJoinable(false, "returning");
            lobbyRetiredEpoch = lobbyEpoch;
            ResetFoyerLobby();
            if (preserveRules)
            {
                lobbyRuleSnapshot.ApplySnapshot(savedLobbyRules);
                lobbyReadiness.ApplyHostEdit(savedDifficulty);
                lobbyConfigRevision = savedConfigRevision;
                lobbyReadiness.ConfirmRestoredRules();
            }
            lobbyReturning = returning;
            if (returning)
                foreach (Peer peer in participants.Values)
                    if (peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers
                        && (!peer.handle.IsValid || !peers.ContainsKey(peer.handle) || peer.lastRx >= PeerTimeout))
                        lobbyHolds[peer.assignedSlot] = Time.unscaledTime + LobbyReconnectHoldSeconds;
        }

        // 设计 §5.1：系统事件最多显示最近 3 条；完整原因进本地诊断记录（LogBoth）。
        private void NoteLobbyEvent(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (foyerLobbyEvents.Count >= 3) foyerLobbyEvents.RemoveAt(0);
            foyerLobbyEvents.Add(text);
            LogBoth("LOBBY_EVENT " + text);
        }

        private void NoteMemberMaskChange(byte previous, byte current)
        {
            for (int i = 0; i <= MaxPeers; i++)
            {
                bool before = (previous & (1 << i)) != 0, now = (current & (1 << i)) != 0;
                if (before == now) continue;
                NoteLobbyEvent((i == 0 ? MenuText("Host", "主机") : "P" + (i + 1))
                    + (now ? MenuText(" joined", " 加入") : MenuText(" left", " 离开")));
            }
        }

        // 设计 §8：大厅里掉线不立刻摘席位——原身份可在 30 秒窗口内重连回原席位。
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer)
        {
            if (!hosting || IsClient || sessionStarted || (lobbyEpoch == 0 && !lobbyReturning)) return false;
            if (peer == null || peer.assignedSlot < 1 || peer.participantId == Guid.Empty) return false;
            if (lobbyHolds.ContainsKey(peer.assignedSlot)) return false;
            DiscardConnectionWork(peer);
            CloseHostPeer(handle, "expired");
            peer.lastRx = 0f;
            peer.handle = default(PeerHandle);
            participants[peer.participantId] = peer;
            lobbyHolds[peer.assignedSlot] = Time.unscaledTime + LobbyReconnectHoldSeconds;
            lobbyHoldMask |= (byte)(1 << peer.assignedSlot);
            PublishLobbyHoldChange("P" + (peer.assignedSlot + 1)
                + MenuText(" lost connection; seat held 30s", " 掉线，保留席位 30 秒"));
            return true;
        }

        private bool LobbySeatHeld(int slot)
        {
            return lobbyHolds.ContainsKey(slot);
        }

        // 重连回到原席位：清掉保留标记并立刻下发一份新快照（客户端不必等 0.5s 周期）。
        private bool ClearLobbyHoldAndResend(int slot)
        {
            if (!lobbyHolds.Remove(slot)) return false;
            lobbyHoldMask &= (byte)~(1 << slot);
            lobbyHoldSeconds[slot] = 0;
            PublishLobbyHoldChange("P" + (slot + 1) + MenuText(" reconnected", " 已重连"));
            return true;
        }

        private void ReleaseLobbyHold(int slot)
        {
            if (!lobbyHolds.Remove(slot)) return;
            lobbyHoldMask &= (byte)~(1 << slot);
            lobbyHoldSeconds[slot] = 0;
            Peer held = null;
            foreach (KeyValuePair<Guid, Peer> entry in participants)
                if (entry.Value.assignedSlot == slot) { held = entry.Value; break; }
            if (held != null)
            {
                ReleaseSteamParticipant(held.participantId);
                participants.Remove(held.participantId);
                if (held.handle.IsValid) RemovePeerAndRetire(held.handle);
            }
            RemoveRemotePlayer(slot);
            lobbyNames.Remove(slot);
            lobbyMembership.ReleaseExpiredSeat(slot);
            lobbyReadiness.LeaveFoyer(slot);
            PublishLobbyHoldChange("P" + (slot + 1)
                + MenuText(" reconnect window expired", " 重连保留超时，已离开"));
        }

        private void PublishLobbyHoldChange(string message)
        {
            NoteLobbyEvent(message);
            ResetLobbyReadiness();
            lobbyMembership.AdvanceRevision();
            SendLobbyState();
        }

        // 保留窗口的计时与到期释放（只在房主侧跑；客户端读快照里的掩码与秒数）。
        private void UpdateLobbyHolds()
        {
            if (!hosting || IsClient || sessionStarted)
            {
                if (lobbyHolds.Count != 0) lobbyHolds.Clear();
                lobbyHoldMask = 0;
                return;
            }
            List<int> expired = null;
            foreach (KeyValuePair<int, float> hold in lobbyHolds)
                if (Time.unscaledTime >= hold.Value)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(hold.Key);
                }
            if (expired != null)
                for (int i = 0; i < expired.Count; i++) ReleaseLobbyHold(expired[i]);
            lobbyHoldMask = 0;
            foreach (int slot in lobbyHolds.Keys) lobbyHoldMask |= (byte)(1 << slot);
        }

        internal struct KickTarget
        {
            internal int Slot;
            internal Guid Identity, Attempt;
            internal PeerHandle Handle;
            internal string Name;

            internal bool Matches(KickTarget other)
            {
                return Slot > 0 && Slot == other.Slot && Identity == other.Identity
                    && Attempt == other.Attempt && Handle.Equals(other.Handle);
            }
        }

        // Steam 按平台名单排列，双栈 LAN 卡片追加在末尾。显示行号不是席位。
        private KickTarget FindKickTarget(int slot, string steamId = null)
        {
            if (!hosting || IsClient || leavingSession || (!sessionStarted && (lobbyStage != 0 || lobbyReturning)))
                return default(KickTarget);
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer peer = entry.Value;
                if (peer.assignedSlot < 1 || peer.assignedSlot > MaxPeers || !peer.contentVerified
                    || peer.participantId == Guid.Empty || peer.participantId == participantId
                    || peer.admissionAttempt == Guid.Empty || peer.lastRx >= EffectivePeerTimeout(peer)) continue;
                if (steamId == null ? peer.assignedSlot != slot
                    : steamId.Length == 0 || !IsSteamPeerHandle(entry.Key) || SteamIdOfPeer(entry.Key) != steamId) continue;
                string name;
                if (sessionStarted || !lobbyNames.TryGetValue(peer.assignedSlot, out name) || string.IsNullOrEmpty(name))
                    name = DisplayName(peer.assignedSlot);
                return new KickTarget { Slot = peer.assignedSlot, Identity = peer.participantId,
                    Attempt = peer.admissionAttempt, Handle = entry.Key, Name = name };
            }
            return default(KickTarget);
        }

        private void RemoveLobbyMember(KickTarget target)
        {
            if (!target.Matches(FindKickTarget(target.Slot))) return;
            PeerHandle handle = target.Handle;
            Peer member = peers[handle];
            string steamId = IsSteamPeerHandle(handle) ? SteamIdOfPeer(handle) : "";
            lobbyRemovedIdentities.Add(target.Identity);
            if (steamId.Length > 0) lobbyRemovedSteamIds.Add(steamId);
            QueueLobbyRemoval(target.Identity, target.Attempt, handle, target.Slot, false);
            RemovePeerAndRetire(handle);
            DropConnection(handle, member, "removed");
            ReleaseDepartedSeat(member, "host-kick");
            if (reconnectWait.Slot == target.Slot) reconnectWait.Clear(this);
            rosterAnnouncements.AnnounceOnNextTick();
            if (sessionStarted) return;

            NoteLobbyEvent(MenuText("Removed ", "已移出 ") + target.Name);
            lobbyMembership.ReconcileMembers(ConnectedLobbyMembers());
            lobbyReadiness.RetainMembers(lobbyMembers);
            if (SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            SendLobbyState();
        }

        private void AcceptLobbyKick(byte[] packet)
        {
            if (packet[6] == 0) AcceptLobbyRemoval(packet);
        }

        private void ResetLobbyReadiness()
        {
            if (lobbyStage != 0 && SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            ResetFoyerRushEntry();
            lobbyReadiness.InvalidateReadiness();
            lobbyMembership.AdvanceRevision();
            lobbyBroadcastAt = 0f;
            Array.Clear(lobbyAcknowledgedRequests, 0, lobbyAcknowledgedRequests.Length);
        }

        internal byte GetAuthoritativeLobbyDifficultyPresetCode()
        {
            return lobbyDifficultyKnown ? lobbyDifficulty.PresetId : (byte)255;
        }

        internal bool CanLocalHostEditLobbyDifficulty()
        {
            return hosting && !IsClient && TeamRoomOpen() && networkMenuView == NetworkMenuView.Steam
                && lobbyEpoch != 0 && !teamEntryCommitted && lobbyStage == 0 && !lobbyReturning
                && !hostContinuationPending && continuingHostCheckpoint == null;
        }

        internal int GetLobbyPreviewPlayerCount()
        {
            return Math.Max(1, CountLobbyMembers(hosting && !IsClient ? ConnectedLobbyMembers() : lobbyMembers));
        }

        internal string FormatDifficultyPresetLabel(byte presetCode)
        {
            switch ((DifficultyPresetId)presetCode)
            {
                case DifficultyPresetId.Normal: return MenuText("Normal", "普通");
                case DifficultyPresetId.Hard: return MenuText("Hard", "困难");
                case DifficultyPresetId.Hell: return MenuText("Hell", "地狱");
                case DifficultyPresetId.Custom: return MenuText("Custom", "自定义");
                default: return MenuText("Unknown", "未知");
            }
        }

        private void ChangeRulePreset(int direction)
        {
            int current = GetAuthoritativeLobbyDifficultyPresetCode();
            int index = current == (int)DifficultyPresetId.Custom ? (direction < 0 ? 2 : 0)
                : (current + direction + 3) % 3;
            TryCommitHostLobbyDifficulty(lobbyDifficulty.WithLobbyPreset((DifficultyPresetId)index), false);
        }

        private void ToggleLobbyDifficultyFlag(byte bit)
        {
            RunDifficultyRules rules = lobbyDifficulty;
            rules.SetFlag(bit, !rules.HasFlag(bit));
            TryCommitHostLobbyDifficulty(rules, false);
        }

        private bool TryCommitHostLobbyDifficulty(RunDifficultyRules nextRules, bool persistPreference)
        {
            if (!CanLocalHostEditLobbyDifficulty()) return false;
            nextRules = nextRules.NormalizedForLobby();
            string reason;
            if (!nextRules.TryValidate(false, out reason)) return false;
            if (nextRules.Flags != lobbyDifficulty.Flags || nextRules.ChallengeMode != lobbyDifficulty.ChallengeMode
                || !nextRules.EqualsCoreDifficulty(lobbyDifficulty))
            {
                lobbyReadiness.ApplyHostEdit(nextRules);
                CommitLobbyRuleChange();
                if (SteamHasLobby) TickSteamRoomPublication();
            }
            if (persistPreference) SaveLocalHostDifficultyPreference(nextRules);
            return true;
        }

        private void CommitLobbyRuleChange()
        {
            lobbyConfigRevision++;
            ResetLobbyReadiness(); // Also advances lobbyRevision.
            SendLobbyState();
        }

        private void ToggleFriendlyGoopDamageRule()
        {
            if (!CanLocalHostEditLobbyDifficulty()) return;
            lobbyRuleSnapshot.ToggleFriendlyGoopDamage();
            bool enabled = FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules);
            LogBoth("LOBBY-RULE: friendlyGoopDamage=" + (enabled ? "1" : "0"));
            CommitLobbyRuleChange();
        }

        private void ToggleLobbyRules()
        {
            if (!hosting || IsClient || sessionStarted || lobbyEpoch == 0
                || lobbyStage != 0 || lobbyReturning)
            {
                if (hosting && !IsClient && (lobbyStage != 0 || lobbyReturning))
                    NoteLobbyEvent(MenuText("Rules cannot change while departing or returning",
                        "出发/返回过程中不能修改规则"));
                return;
            }
            lobbyRuleSnapshot.ToggleSameCharacter();
            NoteLobbyEvent(MenuText("Room rules changed: same character ", "房间规则已修改：重复角色 ")
                + (FoyerLobbyRules.SameCharacterAllowed(lobbyRules)
                    ? MenuText("allowed", "允许") : MenuText("forbidden", "禁止"))
                + MenuText(" (readiness cleared)", "（准备已清空）"));
            ResetLobbyReadiness();
            SendLobbyState();
        }

        // 逐席位角色读数（角色 ID + 1；0 = 未知/空位）。本机席位取真实角色，远端席位取
        // `remotePlayers` 的权威身份——与名单行、`LobbyCharactersKnown` 同源，不另造一套判据。
        private void CollectLobbyCharacterMask()
        {
            Array.Clear(lobbyCharacterMask, 0, lobbyCharacterMask.Length);
            int ownSlot = IsClient ? mySlot : 0;
            if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
                lobbyCharacterMask[ownSlot] =
                    (byte)((int)GameManager.Instance.PrimaryPlayer.characterIdentity + 1);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == ownSlot) continue;
                Peer player;
                if (!remotePlayers.TryGetValue(slot, out player) || player == null || !player.hasIdentity)
                    continue;
                lobbyCharacterMask[slot] = (byte)(player.charIdentity + 1);
            }
        }

        private static int FirstConflictSlot(byte mask)
        {
            for (int slot = 0; slot < 4; slot++)
                if ((mask & (1 << slot)) != 0) return slot;
            return 0;
        }

        private void SendLobbyState()
        {
            SendLobbyStateTo(default(PeerHandle));
        }

        private void SendLobbyStateTo(PeerHandle target)
        {
            if (!hosting || IsClient || sessionStarted || lobbyEpoch == 0) return;
            byte[] state = new byte[184];
            WritePacketHeader(state, MsgLobbyState, 0, Vector3.zero, 0, 0, 0);
            state[6] = lobbyMembers;
            state[7] = ProtocolRevision;
            WriteFoyerLobbyWire(state, 8, lobbyEpoch);
            WriteFoyerLobbyWire(state, 12, lobbyRevision);
            state[16] = lobbyReady;
            state[17] = lobbyStage;
            state[18] = lobbyStage == 2
                ? (byte)Mathf.Clamp(Mathf.CeilToInt(lobbyCountdownAt - Time.unscaledTime), 0, 3)
                : (byte)0;
            state[19] = lobbyFoyerMask;
            WriteFoyerLobbyWire(state, 20, lobbyStartId);
            // 设计 §5.2/§8：重连保留的槽位与剩余秒数（每槽位 1 字节，槽位 0 是房主，不需要）。
            state[140] = lobbyHoldMask;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                float remain;
                state[140 + slot] = lobbyHolds.TryGetValue(slot, out remain)
                    ? (byte)Mathf.Clamp(Mathf.CeilToInt(remain - Time.unscaledTime), 0, 30)
                    : (byte)0;
            }
            // 设计 §5.2/§7.2：房间规则是权威共享状态，跟着快照走；[145] 为 Steam 起源掩码（须为成员掩码子集），[146..147] 保留为 0。
            lobbySteamOriginMask = (byte)(ConnectedLobbySteamOriginMask() & lobbyMembers);
            state[144] = lobbyRules;
            state[145] = lobbySteamOriginMask;
            DifficultyRulesWire.Write(state, 148, lobbyDifficulty);
            WriteFoyerLobbyWire(state, 180, lobbyConfigRevision);
            if (!string.IsNullOrEmpty(localPlayerName)) lobbyNames[0] = SteamRoomText.Clean(localPlayerName, 24);
            for (int i = 0; i <= MaxPeers; i++)
            {
                string name;
                if (lobbyNames.TryGetValue(i, out name))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(SteamRoomText.Clean(name, 24));
                    state[24 + 25 * i] = (byte)bytes.Length;
                    Array.Copy(bytes, 0, state, 25 + 25 * i, bytes.Length);
                }
                WriteFoyerLobbyWire(state, 124 + 4 * i, lobbyAcknowledgedRequests[i]);
            }
            if (target.IsValid) SendTo(state, target);
            else
            {
                BroadcastPacket(state);
                lobbyBroadcastAt = Time.unscaledTime + (lobbyStage == 0 ? 0.5f : 0.15f);
            }
        }

        private void SetOwnLobbyReady(bool desired)
        {
            if (sessionStarted || !LocalFoyerReady() || mySlot > MaxPeers) return;
            if (IsClient)
            {
                if (mySlot == 0 || lobbyEpoch == 0 || !HasManualPeer) return;
                lobbyReadyDesired = desired;
                lobbyReadiness.RequestReadyChange();
                lobbyRequestId++;
                if (lobbyRequestId == 0) lobbyRequestId++;
                lobbyRequestAt = 0f;
                SendLobbyReadyRequest();
            }
            else if (hosting)
            {
                if (lobbyStage != 0) CancelLobbyStart();
                lobbyReadiness.ApplyReadyVote(1, desired);
                lobbyMembership.AdvanceRevision();
                SendLobbyState();
            }
        }

        private void SendLobbyReadyRequest()
        {
            if (!lobbyReadyPending || !IsClient || lobbyEpoch == 0 || mySlot == 0) return;
            byte[] packet = BuildPacket(MsgLobbyReady, (byte)mySlot, Vector3.zero);
            packet[6] = lobbyReadyDesired ? (byte)1 : (byte)0;
            packet[7] = ProtocolRevision;
            WriteFoyerLobbyWire(packet, 8, lobbyEpoch);
            WriteFoyerLobbyWire(packet, 12, lobbyRequestId);
            WriteFoyerLobbyWire(packet, 16, lobbyConfigRevision);
            SendTo(packet, manualPeer);
            lobbyRequestAt = Time.unscaledTime + 0.4f;
        }

        private void AcceptLobbyReady(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || sessionStarted || !LocalFoyerReady()) return;
            if (!FoyerLobbyRules.ReadyMatchesConfig(packet, lobbyConfigRevision)) return;
            uint epoch = BitConverter.ToUInt32(packet, 8);
            if (epoch != lobbyEpoch)
            {
                if (Time.unscaledTime >= lobbyReadyEpochDiagnosticAt)
                {
                    lobbyReadyEpochDiagnosticAt = Time.unscaledTime + 1f;
                    LogBoth("Lobby epoch refused: source=AcceptLobbyReady received=" + epoch
                        + " current=" + lobbyEpoch);
                }
                return;
            }
            if (!peers.TryGetValue(from, out peer) || peer.assignedSlot < 1
                || peer.assignedSlot > MaxPeers || !peer.contentVerified
                || peer.lastRx >= PeerTimeout) return;
            byte bit = (byte)(1 << peer.assignedSlot);
            if ((lobbyMembers & bit) == 0) return;
            if ((lobbyFoyerMask & bit) == 0) return;
            uint request = BitConverter.ToUInt32(packet, 12);
            uint last = lobbyAcknowledgedRequests[peer.assignedSlot];
            if (request != last && last != 0 && unchecked((int)(request - last)) <= 0) return;
            if (Time.unscaledTime - lobbyReadyRequestTimes[peer.assignedSlot] < 0.1f) return;
            lobbyReadyRequestTimes[peer.assignedSlot] = Time.unscaledTime;
            if (request == last) { SendLobbyStateTo(from); return; }
            if (lobbyStage != 0) CancelLobbyStart();
            lobbyReadiness.ApplyReadyVote(bit, packet[6] == 1);
            lobbyAcknowledgedRequests[peer.assignedSlot] = request;
            lobbyMembership.AdvanceRevision();
            SendLobbyState();
        }

        private void AcceptLobbyName(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || sessionStarted || !peers.TryGetValue(from, out peer)
                || peer.assignedSlot < 1 || peer.assignedSlot > MaxPeers
                || !peer.contentVerified || peer.lastRx >= PeerTimeout) return;
            if (Time.unscaledTime - foyerLobbyTailState.lobbyNameRequestTimes[peer.assignedSlot] < 0.1f) return;
            foyerLobbyTailState.lobbyNameRequestTimes[peer.assignedSlot] = Time.unscaledTime;
            string name = SteamRoomText.Clean(Encoding.UTF8.GetString(packet, 8, packet[6]), 24);
            string old;
            if (name.Length > 0 && (!lobbyNames.TryGetValue(peer.assignedSlot, out old) || old != name))
            {
                lobbyNames[peer.assignedSlot] = name;
                lobbyMembership.AdvanceRevision();
                SendLobbyState();
            }
        }

        private void SendOwnLobbyName()
        {
            if (!IsClient || mySlot == 0 || !HasManualPeer || string.IsNullOrEmpty(localPlayerName)) return;
            byte[] name = Encoding.UTF8.GetBytes(SteamRoomText.Clean(localPlayerName, 24));
            byte[] packet = new byte[8 + name.Length];
            WriteFoyerLobbyWire(packet, 0, Magic);
            packet[4] = MsgLobbyName;
            packet[5] = (byte)mySlot;
            packet[6] = (byte)name.Length;
            packet[7] = ProtocolRevision;
            Array.Copy(name, 0, packet, 8, name.Length);
            SendTo(packet, manualPeer);
        }

        private void SendOwnFoyerReady()
        {
            if (!IsClient || mySlot == 0 || lobbyEpoch == 0 || !HasManualPeer) return;
            byte[] packet = BuildPacket(MsgLobbyFoyerReady, (byte)mySlot, Vector3.zero);
            packet[7] = ProtocolRevision;
            WriteFoyerLobbyWire(packet, 8, lobbyEpoch);
            SendTo(packet, manualPeer);
        }

        private void AcceptFoyerReady(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || sessionStarted) return;
            uint epoch = BitConverter.ToUInt32(packet, 8);
            if (epoch != lobbyEpoch)
            {
                if (Time.unscaledTime >= foyerReadyEpochDiagnosticAt)
                {
                    foyerReadyEpochDiagnosticAt = Time.unscaledTime + 1f;
                    LogBoth("Lobby epoch refused: source=AcceptFoyerReady received=" + epoch
                        + " current=" + lobbyEpoch);
                }
                return;
            }
            if (!peers.TryGetValue(from, out peer) || peer.assignedSlot < 1
                || peer.assignedSlot > MaxPeers || !peer.contentVerified || peer.lastRx >= PeerTimeout) return;
            byte bit = (byte)(1 << peer.assignedSlot);
            if ((lobbyMembers & bit) == 0 || (lobbyFoyerMask & bit) != 0) return;
            lobbyReadiness.EnterFoyer(bit);
            lobbyMembership.AdvanceRevision();
            SendLobbyState();
            SendFoyerShortcutStateToPeer(peer);
        }

        private void AcceptLobbyState(byte[] packet)
        {
            if (!IsClient || sessionStarted || mySlot == 0) return;
            uint epoch = BitConverter.ToUInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            if (epoch == lobbyRetiredEpoch || (lobbyEpoch != 0 && epoch != lobbyEpoch))
            {
                if (Time.unscaledTime >= lobbyStateEpochDiagnosticAt)
                {
                    lobbyStateEpochDiagnosticAt = Time.unscaledTime + 1f;
                    LogBoth("Lobby epoch refused: source=AcceptLobbyState received=" + epoch
                        + " current=" + lobbyEpoch + " retired=" + lobbyRetiredEpoch);
                }
                return;
            }
            if (lobbyEpoch == epoch && unchecked((int)(revision - lobbySeenRevision)) < 0) return;
            byte previousMembers = lobbyMembers;
            byte previousStage = lobbyStage;
            bool hostLeftFoyer = (lobbyFoyerMask & 1) != 0 && (packet[19] & 1) == 0;
            byte previousRules = lobbyRules;
            uint nextConfigRevision = BitConverter.ToUInt32(packet, 180);
            bool rulesChanged = lobbyDifficultyKnown && nextConfigRevision != lobbyConfigRevision;
            RunDifficultyRules difficulty;
            string reason;
            if (!DifficultyRulesWire.TryRead(packet, 148, DifficultyRulesWire.ByteLength, false,
                out difficulty, out reason)) return;
            lobbyReadiness.AcceptDifficulty(difficulty);
            lobbyConfigRevision = nextConfigRevision;
            lobbyMembership.AcceptHostEpoch(epoch);
            lobbySeenRevision = revision;
            lobbyMembership.ReconcileMembers(packet[6]);
            lobbyReadiness.AcceptHostSnapshot(packet[16], packet[17], packet[18], packet[19]);
            lobbyStartId = BitConverter.ToUInt32(packet, 20);
            lobbyHoldMask = packet[140];
            for (int slot = 1; slot <= MaxPeers; slot++) lobbyHoldSeconds[slot] = packet[140 + slot];
            lobbyRuleSnapshot.ApplySnapshot(packet[144]);
            lobbySteamOriginMask = packet[145];
            if (rulesChanged)
            {
                // Never retransmit an old ready intent with the new revision.
                lobbyReadiness.RetireReadyRequest();
                NoteLobbyEvent(MenuText("Host changed the rules. Ready up again.", "房主已修改规则，请重新准备。"));
            }
            if (lobbyMembers != previousMembers) NoteMemberMaskChange(previousMembers, lobbyMembers);
            if (lobbyStage == 0 && previousStage != 0) NoteLobbyEvent(MenuText("Depart cancelled", "出发已取消"));
            if (lobbyStage == 2 && previousStage != 2) NoteLobbyEvent(MenuText("Departing...", "正在出发…"));
            if (((lobbyRules ^ previousRules) & FoyerLobbyRules.RuleSameCharacter) != 0)
                NoteLobbyEvent(MenuText("Host changed the rules: same character ", "房主修改规则：重复角色 ")
                    + (FoyerLobbyRules.SameCharacterAllowed(lobbyRules)
                        ? MenuText("allowed", "允许") : MenuText("forbidden", "禁止"))
                    + MenuText(" (readiness cleared)", "（准备已清空）"));
            lobbyNames.Clear();
            for (int i = 0; i <= MaxPeers; i++)
            {
                int length = packet[24 + 25 * i];
                if (length > 0)
                    lobbyNames[i] = SteamRoomText.Clean(Encoding.UTF8.GetString(packet, 25 + 25 * i, length), 24);
            }
            if (lobbyReadyPending
                && BitConverter.ToUInt32(packet, 124 + 4 * mySlot) == lobbyRequestId
                && (lobbyStage != 0 ||
                ((lobbyReady & (1 << mySlot)) != 0) == lobbyReadyDesired))
                lobbyReadiness.RetireReadyRequest();
            // A host leaving character selection clears its foyer bit in the revisioned snapshot.
            if (hostLeftFoyer && lobbyStage == 0 && !Foyer.DoMainMenu)
                ReturnTeamToLobbyForRuleEdit();
            if (lobbyStage == 1 && LocalFoyerReady())
            {
                byte[] ack = BuildPacket(MsgLobbyAck, (byte)mySlot, Vector3.zero);
                ack[7] = ProtocolRevision;
                WriteFoyerLobbyWire(ack, 8, lobbyEpoch);
                WriteFoyerLobbyWire(ack, 12, lobbyStartId);
                SendTo(ack, manualPeer);
            }
        }

        private void AcceptLobbyAck(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || lobbyStage != 1 || !LocalFoyerReady()
                || BitConverter.ToUInt32(packet, 8) != lobbyEpoch
                || BitConverter.ToUInt32(packet, 12) != lobbyStartId
                || !peers.TryGetValue(from, out peer) || peer.assignedSlot < 1
                || peer.assignedSlot > MaxPeers || peer.lastRx >= PeerTimeout
                || (lobbyFoyerMask & (1 << peer.assignedSlot)) == 0) return;
            lobbyReadiness.AcknowledgePreparation(peer.assignedSlot);
        }

        private void ReturnTeamToLobbyForRuleEdit()
        {
            if (sessionStarted || lobbyReturning || hostContinuationPending || pendingRuleEditMenu) return;
            pendingRuleEditMenu = true;
            sessionAdmission.RevokeTeamEntry();
            teamEntry.RevokeEntry();
            lobbyReadyDesired = false;
            lobbyReadiness.LeaveForRuleEdit();
            if (hosting && !IsClient)
            {
                ResetLobbyReadiness();
                SendLobbyState();
                if (SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            }
            HideFoyerLobby();
            GameManager.Instance.LoadMainMenu();
        }

        private void CancelLobbyStart()
        {
            if (lobbyStage == 0) return;
            ResetFoyerRushEntry();
            lobbyReadiness.CancelDeparture();
            lobbyMembership.AdvanceRevision();
            if (SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            NoteLobbyEvent(MenuText("Depart cancelled", "出发已取消"));
            SendLobbyState();
        }

        // Reuse the challenge row and the board's native focus/visibility list.
        // Clients keep the read-only label. No separate full-screen overlay.
        private static void LayoutLobbyChallengeChoices(EtgMultiplayerPlugin __instance)
        {
            EtgMultiplayerPlugin p = __instance;
            if (p.IsClient || !p.hosting)
            {
                foreach (dfButton choice in p.foyerLobbyTailState.lobbyChallengeChoices)
                    if (choice != null) choice.IsVisible = false;
                return;
            }
            p.ruleChallenge.IsVisible = false;
            GameStatsManager stats = GameStatsManager.Instance;
            bool rescued = stats.GetFlag(GungeonFlags.DAISUKE_ACTIVE_IN_FOYER);
            bool complete = stats.GetFlag(GungeonFlags.DAISUKE_CHALLENGE_COMPLETE);
            byte paid = (byte)ChallengeManager.ChallengeModeType;
            if (paid == (byte)ChallengeModeType.GunslingKingTemporary) paid = 0;
            byte effective = DifficultyContinuationWire.ResolveLobbyChallengeMode(p.lobbyDifficulty.ChallengeMode, paid);
            int attempts = (int)stats.GetPlayerStatValue(TrackedStats.CHALLENGE_MODE_ATTEMPTS);
            Vector3 position = p.ruleChallenge.RelativePosition;
            Vector2 size = p.ruleChallenge.Size;
            float gap = 8f * PanelLayoutScale(p.networkMenu.Size);
            for (byte i = 0; i < p.foyerLobbyTailState.lobbyChallengeChoices.Length; ++i)
            {
                byte mode = i;
                dfButton button = p.foyerLobbyTailState.lobbyChallengeChoices[i];
                if (button == null)
                {
                    button = p.CreateNetworkMenuButton("EtgmChallenge" + mode, delegate
                    {
                        RunDifficultyRules next = p.lobbyDifficulty;
                        next.ChallengeMode = mode;
                        p.TryCommitHostLobbyDifficulty(next, false);
                    });
                    button.TextAlignment = TextAlignment.Center;
                    p.networkLobbyNavigation.BoardActions.Add(button);
                    p.foyerLobbyTailState.lobbyChallengeChoices[i] = button;
                }
                bool unlocked = DifficultyModesPolicy.IsChallengeModeUnlocked(mode, rescued, complete);
                bool allowed = DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(mode, paid);
                int cost = DifficultyModesPolicy.ComputeChallengeModeCost(mode, paid, attempts);
                button.IsVisible = true;
                bool enabled = p.CanLocalHostEditLobbyDifficulty() && unlocked && allowed;
                button.Tooltip = !allowed ? MenuText("Already paid at Daisuke.", "已在大助处付款。")
                    : !unlocked ? (!rescued ? MenuText("The host must rescue Daisuke.", "房主尚未解救大助")
                        : MenuText("The host must defeat the Dragun in Challenge Mode.", "房主须先在挑战模式击败枪龙"))
                    : MenuText("Challenge Mode · Hegemony Credits: ", "挑战模式 · 霸权币：") + cost;
                string caption = (mode == 0 ? MenuText("Off", "关闭") : mode == 1 ? MenuText("Standard", "标准")
                    : MenuText("Double", "双倍")) + (cost == 0 ? "" : " " + cost);
                float width = (size.x - 2 * gap) * (i == 0 ? 0.24f : 0.38f);
                button.RelativePosition = position;
                button.Size = new Vector2(width, size.y);
                p.SetLobbySegment(button, effective == mode, caption, enabled, false);
                position.x += width + gap;
            }
        }

        private bool CommitLobbyChallengeStart()
        {
            if (challengeCommitEpoch == lobbyEpoch && challengeCommitStartId == lobbyStartId) return false;
            challengeCommitEpoch = lobbyEpoch;
            challengeCommitStartId = lobbyStartId;
            GameStatsManager stats = GameStatsManager.Instance;
            byte requested = lobbyDifficulty.ChallengeMode;
            byte paid = (byte)ChallengeManager.ChallengeModeType;
            if (paid == (byte)ChallengeModeType.GunslingKingTemporary) paid = 0;
            requested = DifficultyContinuationWire.ResolveLobbyChallengeMode(requested, paid);
            string refusal = MenuText("Challenge payment failed.", "挑战付款失败。");
            int balanceBefore = 0, cost = 0;
            bool debitStarted = false;
            try
            {
                bool rescued = stats.GetFlag(GungeonFlags.DAISUKE_ACTIVE_IN_FOYER);
                bool complete = stats.GetFlag(GungeonFlags.DAISUKE_CHALLENGE_COMPLETE);
                if (!DifficultyModesPolicy.IsChallengeModeUnlocked(requested, rescued, complete))
                {
                    refusal = !rescued ? MenuText("The host must rescue Daisuke.", "房主尚未解救大助")
                        : MenuText("The host must defeat the Dragun in Challenge Mode.", "房主须先在挑战模式击败枪龙");
                    return false;
                }
                if (!DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(requested, paid))
                {
                    refusal = MenuText("Keep the challenge already paid for at Daisuke.", "请保留已在大助处付款的挑战档位。");
                    return false;
                }
                if (foyerRushFrozen && DifficultyModesPolicy.IsConflictWithBossRush(requested, foyerRushFrozen,
                    foyerRushSelection.Value.IsBossRush, foyerRushSelection.Value.IsSuperBossRush))
                {
                    refusal = MenuText("Challenge Mode conflicts with Boss Rush.", "挑战模式与 Boss 连战互斥。");
                    return false;
                }
                cost = DifficultyModesPolicy.ComputeChallengeModeCost(requested, paid,
                    (int)stats.GetPlayerStatValue(TrackedStats.CHALLENGE_MODE_ATTEMPTS));
                if (cost > 0)
                {
                    balanceBefore = (int)stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
                    if (!stats.IsInSession || balanceBefore < cost)
                    {
                        refusal = MenuText("Cannot pay Hegemony Credits: ", "无法支付霸权币：") + cost;
                        return false;
                    }
                    debitStarted = true;
                    stats.RegisterStatChange(TrackedStats.META_CURRENCY, -cost);
                    if (balanceBefore - (int)stats.GetPlayerStatValue(TrackedStats.META_CURRENCY) != cost)
                        return false;
                }
                if (SteamHasLobby) SetSteamRoomJoinable(false, "in_run");
                RunDifficultyRules startingRules = lobbyDifficulty;
                startingRules.ChallengeMode = requested;
                startingRules.SetFlag(RunDifficultyRules.FlagTurbo, GameManager.IsTurboMode);
                startingRules.SetFlag(RunDifficultyRules.FlagRainbow, stats.rainbowRunToggled);
                startingRules.SetFlag(RunDifficultyRules.FlagBlessedHint, GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns);
                LockRunDifficultyOnSessionStart(FoyerLobbyRules.Count(lobbyMembers), startingRules);
                StartSession();
            }
            finally
            {
                if (!sessionStarted)
                {
                    if (debitStarted)
                    {
                        int refund = DifficultyModesPolicy.ComputeRollbackRefund(balanceBefore,
                            (int)stats.GetPlayerStatValue(TrackedStats.META_CURRENCY), cost);
                        if (refund > 0) stats.RegisterStatChange(TrackedStats.META_CURRENCY, refund);
                    }
                    ResetRunDifficultyState();
                    // Cancellation unfreezes the route. Keep its sensors so the reset itself
                    // does not look like everyone stepped off the elevator.
                    ShortcutElevatorController elevator = foyerRushFrozen ? foyerRushElevator : null;
                    SpeculativeRigidbody platform = foyerRushFrozen ? foyerRushFloor : null;
                    CancelLobbyStart();
                    ResetLobbyReadiness();
                    foyerRushPlatform.RestoreAfterReadyReset(elevator, platform);
                    lobbyStartSuppressed = true;
                    lobbyStartRefusal = refusal;
                    rejectedConfigRevision = lobbyConfigRevision;
                    rejectedBalance = (int)stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
                    NoteLobbyEvent(refusal);
                    ShowLayoutNotice(refusal, 2f);
                    SendLobbyState();
                }
                else if (cost > 0)
                {
                    // Create the host's new root only after the irreversible session boundary.
                    ChallengeManager.ChallengeModeType = (ChallengeModeType)requested;
                    GameUIRoot.Instance.UpdatePlayerConsumables(GameManager.Instance.PrimaryPlayer.carriedConsumables);
                    stats.MoveSessionStatsToSavedSessionStats();
                    if (!GameStatsManager.Save()) LogBoth("Challenge credit save failed.");
                }
            }
            return sessionStarted;
        }

        private void RequestLobbyStart()
        {
            if (lobbyStartSuppressed) return;
            // 按钮、热键和 tick 都会进入这里；拒绝原因共用每秒最多一行的限流。
            if (!FoyerLobbyRules.CanStart(hosting && !IsClient, sessionStarted,
                LocalFoyerReady() && LobbyAdmissionsClear() && LobbyCharactersKnown()
                    && (lobbyFoyerMask & lobbyMembers) == lobbyMembers && LobbyExclusiveWorkClear()
                    && FoyerAssemblyMask() == lobbyMembers,
                lobbyStage, lobbyMembers, lobbyReady))
            {
                if (Time.unscaledTime >= lobbyStartDiagnosticAt)
                {
                    lobbyStartDiagnosticAt = Time.unscaledTime + 1f;
                    LogBoth("Lobby depart refused: host=" + (hosting && !IsClient) + " session=" + sessionStarted
                        + " local=" + LocalFoyerReady() + " admissions=" + LobbyAdmissionsClear()
                        + " chars=" + LobbyCharactersKnown() + " foyer=" + lobbyFoyerMask
                        + " members=" + lobbyMembers + " epoch=" + lobbyEpoch
                        + " stage=" + lobbyStage + " ready=" + lobbyReady + " work=" + LobbyExclusiveWorkClear());
                }
                return;
            }
            byte members = ConnectedLobbyMembers();
            if (members != lobbyMembers)
            {
                if (Time.unscaledTime >= lobbyStartDiagnosticAt)
                {
                    lobbyStartDiagnosticAt = Time.unscaledTime + 1f;
                    LogBoth("Lobby depart members changed: observed=" + members + " current=" + lobbyMembers
                        + " epoch=" + lobbyEpoch + " stage=" + lobbyStage + " ready=" + lobbyReady);
                }
                return;
            }
            if (SteamHasLobby && !SetSteamRoomJoinable(false, "starting")) return;
            FreezeFoyerRushEntry();
            lobbyReadiness.BeginPreparation();
            lobbyStartId++;
            if (lobbyStartId == 0) lobbyStartId++;
            lobbyPrepareAt = Time.unscaledTime;
            lobbyMembership.AdvanceRevision();
            NoteLobbyEvent(MenuText("Depart requested", "已发起出发"));
            SendLobbyState();
        }

        private static int CountLobbyMembers(byte mask)
        {
            return FoyerLobbyRules.Count(mask);
        }

        // 设计 §6.4⑦：恢复、续局、换层、存档继续、回前厅都算排他事务；任一在途就不许发起开局。
        // 出发按钮与 `RequestLobbyStart`、`CanCommit` 复查共用这一个判据，避免两处条件漂移。
        private bool LobbyExclusiveWorkClear()
        {
            if (lobbyReturning) return false;
            if (clientRecoveryRequired || clientHostResumeRequired || hostContinuationPending) return false;
            if (pendingClientJournal != null || continuingHostCheckpoint != null
                || clientHostCheckpoint != null || clientLoadingFloor != null) return false;
            GameManager gm = GameManager.Instance;
            return gm == null || !gm.IsLoadingLevel;
        }

        // 设计 §7.3-6：Commit 前要确认每个成员的绑定仍然有效——连接换代过的成员不能再算进这一局。
        private bool LobbyBindingsValid()
        {
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot < 1 || (lobbyMembers & (1 << peer.assignedSlot)) == 0) continue;
                if (!peer.handle.IsValid || peer.lastRx >= PeerTimeout || peer.recoveryRequired) return false;
                if (IsSteamPeerHandle(peer.handle))
                {
                    if (!IsExpectedSteamMember(SteamIdOfPeer(peer.handle))) return false;
                }
                else if (peer.participantId != Guid.Empty && BindPeerOrigin(peer) == 0u) return false;
            }
            return true;
        }

        // "还差谁"的可读列表（设计 §7.3-4）：准备确认超时与加载慢时必须点名，而不是只说"等待中"。
        private string LobbyMissingMembers(byte mask)
        {
            string list = "";
            for (int i = 0; i <= MaxPeers; i++)
            {
                if ((lobbyMembers & (1 << i)) == 0 || (mask & (1 << i)) != 0) continue;
                list += (list.Length == 0 ? "" : ",") + "P" + (i + 1);
            }
            return list.Length == 0 ? "" : " (" + list + ")";
        }

        private void TickFoyerLobby(float dt)
        {
            TickCultistFoyerOnlineState();
            // Both LAN and Steam initialize a new room here, before TickTeamRoom publishes it.
            if (hosting && !IsClient && !lobbyDifficultyKnown && TeamRoomOpen()
                && !lobbyReturning && !hostContinuationPending && continuingHostCheckpoint == null)
            {
                lobbyReadiness.AcceptDifficulty(LoadLocalHostDifficultyPreference());
            }
            if (pendingRuleEditMenu)
            {
                if (!TeamRoomOpen() || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return;
                ShowTeamRoom();
                if (networkMenu == null || !networkMenu.IsVisible) return;
                pendingRuleEditMenu = false;
            }
            TickTeamRoom();
            if (hosting && !IsClient && lobbyStage != 0
                && GameManager.Instance != null && (GameManager.Instance.IsPaused || personalPauseActive))
                CancelLobbyStart();
            bool active = (hosting || IsClient) && !sessionStarted && !Foyer.DoMainMenu && LocalFoyerReady();
            if (!active) { HideFoyerLobby(); return; }
            byte character = (byte)GameManager.Instance.PrimaryPlayer.characterIdentity;
            if (lobbyLocalCharacter != character)
            {
                if (lobbyLocalCharacter != 255 && (lobbyReady & (1 << (IsClient ? mySlot : 0))) != 0)
                    SetOwnLobbyReady(false);
                lobbyLocalCharacter = character;
            }
            if (hosting && !IsClient)
            {
                UpdateLobbyHolds();
                if (lobbyEpoch == 0)
                {
                    lobbyMembership.BeginHostEpoch(unchecked((uint)Environment.TickCount), lobbyRetiredEpoch);
                    lobbyReadiness.OpenHostFoyer();
                }
                // The epoch may already exist from the main-menu team room.
                lobbyReadiness.EnterFoyer(1);
                byte members = ConnectedLobbyMembers();
                if (members != lobbyMembers)
                {
                    NoteMemberMaskChange(lobbyMembers, members);
                    lobbyMembership.ReconcileMembers(members);
                    lobbyReadiness.RetainMembers(members);
                    ResetLobbyReadiness();
                }
                // 设计 §5.1/§5.3：同角色策略由房主裁决。规则允许时（默认）不介入；
                // 禁止时把与更低席位撞角色的席位准备作废——不替玩家换角色，只挡住出发。
                if (!FoyerLobbyRules.SameCharacterAllowed(lobbyRules))
                {
                    CollectLobbyCharacterMask();
                    byte conflicts = FoyerLobbyRules.CharacterConflictMask(lobbyMembers, lobbyCharacterMask);
                    if (conflicts != lobbyConflictMask)
                    {
                        lobbyConflictMask = conflicts;
                        if (conflicts != 0)
                            NoteLobbyEvent(MenuText("Same-character rule: P", "同角色策略：P")
                                + (FirstConflictSlot(conflicts) + 1)
                                + MenuText(" must change character", " 需要更换角色"));
                    }
                    if (lobbyReadiness.RevokeConflicts(conflicts))
                    {
                        lobbyMembership.AdvanceRevision();
                        lobbyBroadcastAt = 0f;
                    }
                }
                else lobbyConflictMask = 0;
                // Readiness is physical presence at the entrance, not a UI toggle.
                lobbyRuleSnapshot.AllowSameCharacterForAssembly();
                byte assembled = FoyerAssemblyMask();
                if (lobbyStartSuppressed)
                {
                    if (assembled == 0 || lobbyConfigRevision != rejectedConfigRevision
                        || (int)GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY) != rejectedBalance)
                    {
                        lobbyStartSuppressed = false;
                        lobbyStartRefusal = null;
                    }
                    else
                    {
                        assembled = 0;
                        ShowLayoutNotice(lobbyStartRefusal, 1f);
                    }
                }
                if (lobbyReadiness.ReconcileAssembly(assembled))
                {
                    lobbyMembership.AdvanceRevision();
                    lobbyBroadcastAt = 0f;
                }
                if (lobbyReturning && (lobbyFoyerMask & members) == members
                    && (!SteamHasLobby || SetSteamRoomJoinable(true, "lobby")))
                {
                    lobbyReturning = false;
                    lobbyMembership.AdvanceRevision();
                }
                if (lobbyStage != 0 && ((lobbyReady & members) != members || !LocalFoyerReady()
                    || !LobbyAdmissionsClear() || !LobbyCharactersKnown()
                    || (lobbyFoyerMask & members) != members
                    || !LobbyBindingsValid() || !LobbyExclusiveWorkClear()))
                    CancelLobbyStart();
                if (lobbyStage == 1)
                {
                    if (Time.unscaledTime - lobbyPrepareAt > 5f)
                    {
                        NoteLobbyEvent(MenuText("Prepare timed out", "准备确认超时")
                            + LobbyMissingMembers(lobbyAcks));
                        CancelLobbyStart();
                    }
                    else if ((lobbyAcks & members) == members)
                    {
                        lobbyReadiness.BeginCountdown();
                        lobbyCountdownAt = Time.unscaledTime + 3f;
                        lobbyMembership.AdvanceRevision();
                        SendLobbyState();
                    }
                }
                if (lobbyStage == 2 && Time.unscaledTime >= lobbyCountdownAt)
                {
                    if (FoyerLobbyRules.CanCommit(lobbyMembers, ConnectedLobbyMembers(),
                        lobbyReady, lobbyAcks, LocalFoyerReady()
                            && LobbyAdmissionsClear() && LobbyCharactersKnown()
                            && LobbyBindingsValid() && LobbyExclusiveWorkClear()
                            && (lobbyFoyerMask & lobbyMembers) == lobbyMembers
                            && FoyerAssemblyMask() == lobbyMembers))
                    {
                        if (!CommitLobbyChallengeStart()) return;
                        if (foyerRushFrozen && (foyerRushSelection.Value.IsBossRush || foyerRushSelection.Value.IsSuperBossRush))
                            foyerRushElevator.StartCoroutine(foyerRushElevator.TriggerShortcut());
                        BroadcastSessionState();
                    }
                    else CancelLobbyStart();
                }
                if (!sessionStarted && Time.unscaledTime >= lobbyBroadcastAt) SendLobbyState();
            }
            else if (lobbyReadyPending && Time.unscaledTime >= lobbyRequestAt)
                SendLobbyReadyRequest();
            // 设计 §8：房主失联时客户端进入重连等待；超过保留窗口就离房（不选新房主）。
            if (IsClient && !sessionStarted && lobbyEpoch != 0)
            {
                if (link == LinkState.Connecting)
                {
                    if (lobbyHostLostAt < 0f) lobbyMembership.BeginHostLoss(Time.unscaledTime);
                    else if (Time.unscaledTime - lobbyHostLostAt > LobbyReconnectHoldSeconds)
                    {
                        lobbyMembership.ClearHostLoss();
                        connectionState.SetLinkError(MenuText("Host connection lost; leaving the room.",
                            "房主连接中断，已离开房间。"));
                        LeaveMultiplayerToMainMenu();
                        return;
                    }
                }
                else lobbyMembership.ClearHostLoss();
            }
            if (IsClient && Time.unscaledTime >= lobbyNameAt)
            {
                SendOwnLobbyName();
                lobbyMembership.FoyerNameSent(Time.unscaledTime);
            }
            if (IsClient && Time.unscaledTime >= lobbyFoyerAt)
            {
                SendOwnFoyerReady();
                lobbyFoyerAt = Time.unscaledTime + 0.5f;
            }
            // The native Breach owns movement, character selection and the entrance.
            // Keep the admission/load transaction, without mounting a second lobby UI.
            HideFoyerLobby();
        }

        private void HideFoyerLobby()
        {
            ReleaseFoyerLobbyInput();
            if (foyerLobbyPanel != null) foyerLobbyPanel.IsVisible = false;
        }

        // 设计 §2.5：大厅面板打开时本机玩法输入由 UI 接管；收起后（或离开大厅）释放，
        // 玩家才能在前厅自由移动。用独立 override key，不与加载屏障的锁互相覆盖。
        private void HoldFoyerLobbyInput()
        {
            if (foyerLobbyCollapsed) { ReleaseFoyerLobbyInput(); return; }
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null && Foyer.Instance != null)
            {
                FoyerCharacterSelectFlag flag = Foyer.Instance.CurrentSelectedCharacterFlag;
                if (flag != null)
                {
                    dfControl hint = HarmonyLib.AccessTools.Field(typeof(FoyerCharacterSelectFlag), "m_extantOverheadUIElement")
                        .GetValue(flag) as dfControl;
                    if (hint != null && hint.IsVisible) foyerLobbyTailState.foyerLobbyHiddenHint = flag;
                    flag.ToggleOverheadElementVisibility(false);
                }
            }
            if (player == null || foyerLobbyTailState.foyerLobbyInputPlayer == player) return;
            if (foyerLobbyTailState.foyerLobbyInputPlayer != null) foyerLobbyTailState.foyerLobbyInputPlayer.ClearInputOverride(FoyerLobbyInput);
            player.SetInputOverride(FoyerLobbyInput);
            foyerLobbyTailState.foyerLobbyInputPlayer = player;
        }


        private void ReleaseFoyerLobbyInput()
        {
            if (foyerLobbyTailState.foyerLobbyInputPlayer != null)
                foyerLobbyTailState.foyerLobbyInputPlayer.ClearInputOverride(FoyerLobbyInput);
            foyerLobbyTailState.foyerLobbyInputPlayer = null;
            if (foyerLobbyTailState.foyerLobbyHiddenHint != null && Foyer.Instance != null
                && Foyer.Instance.CurrentSelectedCharacterFlag == foyerLobbyTailState.foyerLobbyHiddenHint)
                foyerLobbyTailState.foyerLobbyHiddenHint.ToggleOverheadElementVisibility(true);
            foyerLobbyTailState.foyerLobbyHiddenHint = null;
        }

        // 内部/夹具入口：切换大厅面板展开态（收起后本机玩法输入在下一帧交还）。
        internal void SetFoyerLobbyCollapsed(bool collapsed)
        {
            if (collapsed) foyerLobbySelection.Collapse();
            else foyerLobbySelection.Expand();
        }

        internal bool FoyerLobbyInputHeld()
        {
            return foyerLobbyTailState.foyerLobbyInputPlayer != null;
        }

        private void DisposeFoyerLobbyUi()
        {
            if (foyerLobbyPanel != null) UnityEngine.Object.Destroy(foyerLobbyPanel.gameObject);
            foyerLobbyPanel = null;
            if (foyerLobbyTailState.foyerLobbyButtonMaterial != null) UnityEngine.Object.Destroy(foyerLobbyTailState.foyerLobbyButtonMaterial);
            foyerLobbyTailState.foyerLobbyButtonMaterial = null;
            foreach (Texture2D texture in foyerLobbyTailState.foyerLobbyTextures.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            foyerLobbyTailState.foyerLobbyTextures.Clear();
        }

        private void ScanFoyerLanAddresses()
        {
            if (foyerLanScanned) return;
            foyerLanScanned = true;
            try
            {
                foreach (IPAddress address in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(address) && !foyerLanAddresses.Contains(address.ToString()))
                        foyerLanAddresses.Add(address.ToString());
            }
            catch (Exception)
            {
                try
                {
                    foreach (System.Net.NetworkInformation.NetworkInterface ni in
                        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                        foreach (System.Net.NetworkInformation.UnicastIPAddressInformation uni in
                            ni.GetIPProperties().UnicastAddresses)
                        {
                            IPAddress address = uni.Address;
                            if (address != null && address.AddressFamily == AddressFamily.InterNetwork
                                && !IPAddress.IsLoopback(address) && !foyerLanAddresses.Contains(address.ToString()))
                                foyerLanAddresses.Add(address.ToString());
                        }
                    }
                }
                catch (Exception e2) { LogBoth("Local network address enumeration failed: " + e2.GetType().Name); }
            }
        }

        private Texture2D LobbySprite(string name, bool browser)
        {
            string key = (browser ? "browser_" : "lobby_") + name;
            Texture2D cached;
            if (foyerLobbyTailState.foyerLobbyTextures.TryGetValue(key, out cached)) return cached;
            foyerLobbyTailState.foyerLobbyTextures[key] = null;
            try
            {
                string root = browser ? "browser-sprites." : "sprites.";
                using (Stream stream = GetType().Assembly.GetManifestResourceStream("EtgmSprites." + root + name + ".png"))
                {
                    if (stream == null) return null;
                    byte[] bytes = new byte[stream.Length];
                    int offset = 0, read;
                    while (offset < bytes.Length && (read = stream.Read(bytes, offset, bytes.Length - offset)) > 0)
                        offset += read;
                    if (offset != bytes.Length) return null;
                    Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (!texture.LoadImage(bytes)) { UnityEngine.Object.Destroy(texture); return null; }
                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    foyerLobbyTailState.foyerLobbyTextures[key] = texture;
                    return texture;
                }
            }
            catch (Exception) { return null; }
        }
    }

    internal sealed class LobbyRuleSnapshotCore
    {
        private byte lobbyRules = FoyerLobbyRules.DefaultRules;

        internal byte Rules { get { return lobbyRules; } }

        internal void ResetForLobby() { lobbyRules = FoyerLobbyRules.DefaultRules; }
        internal void ApplySnapshot(byte rules) { lobbyRules = rules; }
        internal void ToggleFriendlyGoopDamage() { lobbyRules = FoyerLobbyRules.ToggleFriendlyGoopDamage(lobbyRules); }
        internal void ToggleSameCharacter() { lobbyRules = FoyerLobbyRules.ToggleSameCharacter(lobbyRules); }
        internal void AllowSameCharacterForAssembly() { lobbyRules |= FoyerLobbyRules.RuleSameCharacter; }

        internal void ApplyFloorGoopPolicy(bool noFriendlyGoopDamage)
        {
            if (noFriendlyGoopDamage)
                lobbyRules = (byte)(lobbyRules & ~FoyerLobbyRules.RuleFriendlyGoopDamage);
            else
                lobbyRules = (byte)(lobbyRules | FoyerLobbyRules.RuleFriendlyGoopDamage);
        }
    }
}
