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
        private const byte MsgLobbyReady = 0xA5;
        private const byte MsgLobbyState = 0xA6;
        private const byte MsgLobbyAck = 0xA7;
        private const byte MsgLobbyName = 0xA8;
        private const byte MsgLobbyFoyerReady = 0xA9;
        private const byte MsgLobbyGameplayBegin = 0xAA;
        private const byte MsgLobbyKick = 0xAB;
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private dfButton[] foyerLobbyKickButtons;
        private dfButton foyerLobbyCharacterButton;
        private dfLabel[] foyerLobbyEventLines;
        private readonly List<string> foyerLobbyEvents = new List<string>();
        private int foyerKickConfirmSlot = -1;
        private Guid foyerKickConfirmIdentity;
        private float foyerKickConfirmUntil;
        private uint lobbyEpoch, lobbyRevision, lobbyStartId, lobbySeenRevision, lobbyRequestId, lobbyRetiredEpoch;
        private byte lobbyMembers, lobbyReady, lobbyAcks, lobbyStage, lobbySeconds, lobbyFoyerMask;
        // 设计 §5.2：房主可编辑房间规则（首版一条：同角色策略），随快照作为权威状态下发；
        // 默认允许重复角色，与首版原有行为一致。
        private byte lobbyRules = FoyerLobbyRules.DefaultRules;
        // 同角色策略的逐席位"角色 ID + 1"读数（0 = 未知/空位）与最近一次算出的冲突掩码。
        private readonly byte[] lobbyCharacterMask = new byte[MaxPeers + 1];
        private byte lobbyConflictMask;
        // 设计 §8：大厅掉线保留窗口 30 秒（与 PeerTimeout 协调：8s 判离线，再保留 30s 等原身份重连，
        // 不是第二套互相矛盾的连接超时）。
        private const float LobbyReconnectHoldSeconds = 30f;
        private readonly Dictionary<int, float> lobbyHolds = new Dictionary<int, float>();
        private byte lobbyHoldMask;
        private readonly byte[] lobbyHoldSeconds = new byte[MaxPeers + 1];
        private float lobbyHostLostAt = -1f;
        private bool lobbyReadyPending, lobbyReadyDesired, lobbyReturning;
        private float lobbyRequestAt, lobbyBroadcastAt, lobbyPrepareAt, lobbyCountdownAt, lobbyNameAt, lobbyFoyerAt;
        private float lobbyStartDiagnosticAt, lobbyReadyEpochDiagnosticAt, foyerReadyEpochDiagnosticAt,
            lobbyStateEpochDiagnosticAt;
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly uint[] lobbyAcknowledgedRequests = new uint[MaxPeers + 1];
        private readonly float[] lobbyReadyRequestTimes = new float[MaxPeers + 1];
        private readonly float[] lobbyNameRequestTimes = new float[MaxPeers + 1];
        private byte lobbyLocalCharacter = 255;
        private dfPanel foyerLobbyPanel;
        private dfTextureSprite foyerLobbyTopBar, foyerLobbySideBar, foyerLobbyBottomBar;
        private dfLabel foyerLobbyTitle, foyerLobbyStatus, foyerLobbyConnection, foyerLobbyNotice;
        private dfLabel[] foyerLobbyRuleLines;
        private dfLabel[] foyerLobbyNames;
        private dfLabel[] foyerLobbyDetails;
        private dfTextureSprite[] foyerLobbyIcons;
        private dfButton foyerLobbyReadyButton, foyerLobbyStartButton, foyerLobbyInviteButton, foyerLobbyInfoButton;
        private dfButton foyerLobbyRulesButton;
        private dfButton foyerLobbyLeaveButton, foyerLobbyCollapseButton;
        // 用户裁定（2026-09-24）：大厅是和设计稿一样的**占满画面**的面板，插入在进入选角大厅之前，
        // 不是悬浮在选角大厅右上角的小窗；面板打开期间本机玩法输入由 UI 接管（设计 §2.5），
        // 收起后才允许在前厅自由移动（夹具的"等待不锁输入"断言配合收起点）。
        private bool foyerLobbyCollapsed;
        private const string FoyerLobbyInput = "etgm-foyer-lobby";
        private PlayerController foyerLobbyInputPlayer;
        private float foyerLobbyLeaveConfirmUntil;
        private dfAtlas foyerLobbyButtonAtlas;
        private Material foyerLobbyButtonMaterial;
        private Texture2D foyerLobbyButtonFill, foyerLobbyButtonHover;
        private readonly List<string> foyerLanAddresses = new List<string>();
        private int foyerLanIndex;
        private bool foyerLanScanned;
        private dfGUIManager foyerLobbyManager;
        private dfTextureSprite foyerLobbyBackground;
        // 用户要求（2026-09-24）：面板自适应分辨率——记录基准字号与当前缩放，按屏幕变化重排。
        private float foyerLobbyLayoutScale = -1f;
        private float foyerLobbyTitleScale = 1f;
        private float foyerLobbyStatusScale = 1f;
        private readonly Dictionary<string, Texture2D> foyerLobbyTextures = new Dictionary<string, Texture2D>();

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

        private void ResetFoyerLobby()
        {
            ResetFoyerRushEntry();
            lobbyEpoch = lobbyRevision = lobbyStartId = lobbySeenRevision = 0;
            lobbyMembers = lobbyReady = lobbyAcks = lobbyStage = lobbyFoyerMask = 0;
            lobbyRules = FoyerLobbyRules.DefaultRules;
            lobbyConflictMask = 0;
            lobbyReturning = false;
            lobbyReadyPending = false;
            lobbyBroadcastAt = 0f;
            foyerGateDiagnosticAt = lobbyStartDiagnosticAt = lobbyReadyEpochDiagnosticAt =
                foyerReadyEpochDiagnosticAt = lobbyStateEpochDiagnosticAt = 0f;
            lobbyNames.Clear();
            foyerLobbyEvents.Clear();
            lobbyHolds.Clear();
            lobbyHoldMask = 0;
            Array.Clear(lobbyHoldSeconds, 0, lobbyHoldSeconds.Length);
            lobbyHostLostAt = -1f;
            foyerLobbyCollapsed = true;
            teamEntryCommitted = clientTeamEntryGranted = false;
            teamLeaveConfirmUntil = 0f;
            teamRoomJoined = false;
            teamOwnSlot = 0;
            foyerKickConfirmSlot = -1;
            foyerKickConfirmIdentity = Guid.Empty;
            Array.Clear(lobbyAcknowledgedRequests, 0, lobbyAcknowledgedRequests.Length);
            lobbyLocalCharacter = 255;
            foyerLanScanned = false;
            foyerLanAddresses.Clear();
            foyerLanIndex = 0;
            HideFoyerLobby();
        }

        private void RetireFoyerLobby()
        {
            bool returning = hosting && !IsClient && sessionStarted;
            // 设计 §4：发现字段的 phase 要反映"全队正在回大厅"；回到 LobbyOpen 后
            // TickFoyerLobby 会把它写回 lobby 并恢复 joinable（返回期间不接受新成员）。
            if (returning && SteamHasLobby) SetSteamRoomJoinable(false, "returning");
            lobbyRetiredEpoch = lobbyEpoch;
            ResetFoyerLobby();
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
            peer.lastRx = 0f;
            peer.handle = default(PeerHandle);
            participants[peer.participantId] = peer;
            lobbyHolds[peer.assignedSlot] = Time.unscaledTime + LobbyReconnectHoldSeconds;
            lobbyHoldMask |= (byte)(1 << peer.assignedSlot);
            NoteLobbyEvent("P" + (peer.assignedSlot + 1)
                + MenuText(" lost connection; seat held 30s", " 掉线，保留席位 30 秒"));
            ResetLobbyReadiness();
            lobbyRevision++;
            SendLobbyState();
            return true;
        }

        private bool LobbySeatHeld(int slot)
        {
            return lobbyHolds.ContainsKey(slot);
        }

        private void ClearLobbyHold(int slot)
        {
            if (!lobbyHolds.Remove(slot)) return;
            lobbyHoldMask &= (byte)~(1 << slot);
            lobbyHoldSeconds[slot] = 0;
            NoteLobbyEvent("P" + (slot + 1) + MenuText(" reconnected", " 已重连"));
            ResetLobbyReadiness();
            lobbyRevision++;
        }

        // 重连回到原席位：清掉保留标记并立刻下发一份新快照（客户端不必等 0.5s 周期）。
        private bool ClearLobbyHoldAndResend(int slot)
        {
            if (!lobbyHolds.ContainsKey(slot)) return false;
            ClearLobbyHold(slot);
            SendLobbyState();
            return true;
        }

        private void ReleaseLobbyHold(int slot)
        {
            lobbyHolds.Remove(slot);
            lobbyHoldMask &= (byte)~(1 << slot);
            lobbyHoldSeconds[slot] = 0;
            Peer held = null;
            foreach (KeyValuePair<Guid, Peer> entry in participants)
                if (entry.Value.assignedSlot == slot) { held = entry.Value; break; }
            if (held != null)
            {
                ReleaseSteamParticipant(held.participantId);
                participants.Remove(held.participantId);
                if (held.handle.IsValid) peers.Remove(held.handle);
            }
            RemoveRemotePlayer(slot);
            lobbyNames.Remove(slot);
            lobbyMembers &= (byte)~(1 << slot);
            lobbyFoyerMask &= (byte)~(1 << slot);
            NoteLobbyEvent("P" + (slot + 1)
                + MenuText(" reconnect window expired", " 重连保留超时，已离开"));
            ResetLobbyReadiness();
            lobbyRevision++;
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

        private void RemoveLobbyMember(int slot, Guid expectedIdentity)
        {
            if (!hosting || IsClient || sessionStarted || lobbyStage != 0
                || slot < 1 || slot > MaxPeers || expectedIdentity == Guid.Empty
                || !LocalFoyerReady()) return;
            PeerHandle handle = default(PeerHandle);
            Peer member = null;
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
                if (entry.Value.assignedSlot == slot) { handle = entry.Key; member = entry.Value; break; }
            if (member == null || member.participantId != expectedIdentity) return;
            string steamId = activeTransportKind == TransportKind.Steam ? SteamIdOfPeer(handle) : "";
            lobbyRemovedIdentities.Add(member.participantId);
            if (steamId.Length > 0) lobbyRemovedSteamIds.Add(steamId);
            NoteLobbyEvent(MenuText("Removed ", "已移出 ") + "P" + (slot + 1));
            QueueLobbyRemoval(member.participantId, member.admissionAttempt, handle, slot, false);
            peers.Remove(handle);
            DropConnection(handle, member, "removed");
            ReleaseDepartedSeat(member, "lobby-removed");
            lobbyMembers = ConnectedLobbyMembers();
            lobbyFoyerMask &= lobbyMembers;
            SendLobbyState();
        }

        private void AcceptLobbyKick(byte[] packet)
        {
            if (packet[6] == 0) AcceptLobbyRemoval(packet);
        }

        private void SelectNextLobbyCharacter()
        {
            if (sessionStarted || lobbyStage != 0 || lobbyReadyPending || !LocalFoyerReady()
                || (lobbyReady & (1 << (IsClient ? mySlot : 0))) != 0 || Foyer.Instance == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController old = gm.PrimaryPlayer;
            FoyerCharacterSelectFlag[] flags =
                Foyer.Instance.GetComponentsInChildren<FoyerCharacterSelectFlag>(true);
            GameObject nextPrefab = null;
            GameObject firstPrefab = null;
            int current = (int)old.characterIdentity;
            int nextIdentity = int.MaxValue;
            int firstIdentity = int.MaxValue;
            // 设计 §5.3：房主把同角色策略设成"禁止"时，本机选角跳过已被队友占用的角色；
            // 读数未知的席位不算占用（宁可多给一个选项，也不假装知道队友选了什么）。
            bool forbidDuplicates = !FoyerLobbyRules.SameCharacterAllowed(lobbyRules);
            int ownLobbySlot = IsClient ? mySlot : 0;
            if (forbidDuplicates) CollectLobbyCharacterMask();
            for (int i = 0; i < flags.Length; i++)
            {
                FoyerCharacterSelectFlag flag = flags[i];
                if (flag == null || flag.IsCoopCharacter || flag.IsAlternateCostume
                    || flag.IsEevee || flag.IsGunslinger || !flag.PrerequisitesFulfilled()
                    || !flag.CanBeSelected() || string.IsNullOrEmpty(flag.CharacterPrefabPath)) continue;
                GameObject prefab = BraveResources.Load(flag.CharacterPrefabPath) as GameObject;
                PlayerController character = prefab == null ? null : prefab.GetComponent<PlayerController>();
                if (character == null || (byte)character.characterIdentity > 10) continue;
                int identity = (int)character.characterIdentity;
                if (forbidDuplicates)
                {
                    bool taken = false;
                    for (int slot = 0; slot <= MaxPeers; slot++)
                        if (slot != ownLobbySlot && (lobbyMembers & (1 << slot)) != 0
                            && lobbyCharacterMask[slot] == identity + 1) taken = true;
                    if (taken) continue;
                }
                if (identity < firstIdentity) { firstIdentity = identity; firstPrefab = prefab; }
                if (identity > current && identity < nextIdentity)
                {
                    nextIdentity = identity;
                    nextPrefab = prefab;
                }
            }
            if (nextPrefab == null) nextPrefab = firstPrefab;
            if (nextPrefab == null)
            {
                if (forbidDuplicates)
                    NoteLobbyEvent(MenuText("Every selectable character is taken by a teammate",
                        "可选角色已被队友占满"));
                return;
            }
            if (nextIdentity == int.MaxValue && firstIdentity == current) return;
            GameObject created = null;
            try
            {
                created = UnityEngine.Object.Instantiate(nextPrefab, old.transform.position, Quaternion.identity);
                created.SetActive(true);
                PlayerController replacement = created.GetComponent<PlayerController>();
                if (replacement == null) { UnityEngine.Object.Destroy(created); return; }
                replacement.PlayerIDX = 0;
                replacement.Reinitialize();
                gm.PrimaryPlayer = replacement;
                GameManager.PlayerPrefabForNewGame = nextPrefab;
                GameManager.PlayerPrefabForNewGame = null;
                Foyer.Instance.ProcessPlayerEnteredFoyer(replacement);
                Foyer.Instance.PlayerCharacterChanged(replacement);
                UnityEngine.Object.Destroy(old.gameObject);
                lastSentIdentity = 255;
                lobbyLocalCharacter = (byte)replacement.characterIdentity;
                if (hosting && !IsClient) ResetLobbyReadiness();
                LogBoth("Lobby character changed to " + replacement.characterIdentity);
            }
            catch (Exception error)
            {
                gm.PrimaryPlayer = old;
                if (created != null) UnityEngine.Object.Destroy(created);
                LogBoth("Lobby character change failed: " + error);
            }
        }

        private void ResetLobbyReadiness()
        {
            if (lobbyStage != 0 && SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            lobbyReady = lobbyAcks = lobbyStage = 0;
            lobbyReadyPending = false;
            lobbyRevision++;
            lobbyBroadcastAt = 0f;
            Array.Clear(lobbyAcknowledgedRequests, 0, lobbyAcknowledgedRequests.Length);
        }

        // 设计 §5.2/§5.3：只有房主、且只在 LobbyOpen（未倒计时、未在返回、未开局）能改规则；
        // 改完清空所有人的准备并说明原因。准备掩码是房主权威的，所以客户端下一份快照就会看到清空。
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
            lobbyRules = FoyerLobbyRules.ToggleSameCharacter(lobbyRules);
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
            if (!hosting || IsClient || lobbyEpoch == 0) return;
            byte[] state = new byte[148];
            WritePacketHeader(state, MsgLobbyState, 0, Vector3.zero, 0, 0, 0);
            state[6] = lobbyMembers;
            state[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, state, 8, 4);
            Array.Copy(BitConverter.GetBytes(lobbyRevision), 0, state, 12, 4);
            state[16] = lobbyReady;
            state[17] = lobbyStage;
            state[18] = lobbyStage == 2
                ? (byte)Mathf.Clamp(Mathf.CeilToInt(lobbyCountdownAt - Time.unscaledTime), 0, 3)
                : (byte)0;
            state[19] = lobbyFoyerMask;
            Array.Copy(BitConverter.GetBytes(lobbyStartId), 0, state, 20, 4);
            // 设计 §5.2/§8：重连保留的槽位与剩余秒数（每槽位 1 字节，槽位 0 是房主，不需要）。
            state[140] = lobbyHoldMask;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                float remain;
                state[140 + slot] = lobbyHolds.TryGetValue(slot, out remain)
                    ? (byte)Mathf.Clamp(Mathf.CeilToInt(remain - Time.unscaledTime), 0, 30)
                    : (byte)0;
            }
            // 设计 §5.2/§7.2：房间规则是权威共享状态，跟着快照走；[145..147] 保留为 0。
            state[144] = lobbyRules;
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
                Array.Copy(BitConverter.GetBytes(lobbyAcknowledgedRequests[i]), 0, state, 124 + 4 * i, 4);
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
                lobbyReadyPending = true;
                lobbyRequestId++;
                if (lobbyRequestId == 0) lobbyRequestId++;
                lobbyRequestAt = 0f;
                SendLobbyReadyRequest();
            }
            else if (hosting)
            {
                if (lobbyStage != 0) CancelLobbyStart();
                if (desired) lobbyReady |= 1;
                else lobbyReady &= 0xFE;
                lobbyRevision++;
                SendLobbyState();
            }
        }

        private void SendLobbyReadyRequest()
        {
            if (!lobbyReadyPending || !IsClient || lobbyEpoch == 0 || mySlot == 0) return;
            byte[] packet = BuildPacket(MsgLobbyReady, (byte)mySlot, Vector3.zero);
            packet[6] = lobbyReadyDesired ? (byte)1 : (byte)0;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(lobbyRequestId), 0, packet, 12, 4);
            SendTo(packet, manualPeer);
            lobbyRequestAt = Time.unscaledTime + 0.4f;
        }

        private void AcceptLobbyReady(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || sessionStarted || !LocalFoyerReady()) return;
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
            if (packet[6] == 1) lobbyReady |= bit;
            else lobbyReady &= (byte)~bit;
            lobbyAcknowledgedRequests[peer.assignedSlot] = request;
            lobbyRevision++;
            SendLobbyState();
        }

        private void AcceptLobbyName(byte[] packet, PeerHandle from)
        {
            Peer peer;
            if (!hosting || IsClient || sessionStarted || !peers.TryGetValue(from, out peer)
                || peer.assignedSlot < 1 || peer.assignedSlot > MaxPeers
                || !peer.contentVerified || peer.lastRx >= PeerTimeout) return;
            if (Time.unscaledTime - lobbyNameRequestTimes[peer.assignedSlot] < 0.1f) return;
            lobbyNameRequestTimes[peer.assignedSlot] = Time.unscaledTime;
            string name = SteamRoomText.Clean(Encoding.UTF8.GetString(packet, 8, packet[6]), 24);
            string old;
            if (name.Length > 0 && (!lobbyNames.TryGetValue(peer.assignedSlot, out old) || old != name))
            {
                lobbyNames[peer.assignedSlot] = name;
                lobbyRevision++;
                SendLobbyState();
            }
        }

        private void SendOwnLobbyName()
        {
            if (!IsClient || mySlot == 0 || !HasManualPeer || string.IsNullOrEmpty(localPlayerName)) return;
            byte[] name = Encoding.UTF8.GetBytes(SteamRoomText.Clean(localPlayerName, 24));
            byte[] packet = new byte[8 + name.Length];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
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
            Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, packet, 8, 4);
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
            lobbyFoyerMask |= bit;
            lobbyRevision++;
            SendLobbyState();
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
            byte previousRules = lobbyRules;
            lobbyEpoch = epoch;
            lobbySeenRevision = revision;
            lobbyMembers = packet[6];
            lobbyReady = packet[16];
            lobbyStage = packet[17];
            lobbySeconds = packet[18];
            lobbyFoyerMask = packet[19];
            lobbyStartId = BitConverter.ToUInt32(packet, 20);
            lobbyHoldMask = packet[140];
            for (int slot = 1; slot <= MaxPeers; slot++) lobbyHoldSeconds[slot] = packet[140 + slot];
            lobbyRules = packet[144];
            if (lobbyMembers != previousMembers) NoteMemberMaskChange(previousMembers, lobbyMembers);
            if (lobbyStage == 0 && previousStage != 0) NoteLobbyEvent(MenuText("Depart cancelled", "出发已取消"));
            if (lobbyStage == 2 && previousStage != 2) NoteLobbyEvent(MenuText("Departing...", "正在出发…"));
            if (lobbyRules != previousRules)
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
                lobbyReadyPending = false;
            if (lobbyStage == 1 && LocalFoyerReady())
            {
                byte[] ack = BuildPacket(MsgLobbyAck, (byte)mySlot, Vector3.zero);
                ack[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, ack, 8, 4);
                Array.Copy(BitConverter.GetBytes(lobbyStartId), 0, ack, 12, 4);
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
            lobbyAcks |= (byte)(1 << peer.assignedSlot);
        }

        private void CancelLobbyStart()
        {
            if (lobbyStage == 0) return;
            ResetFoyerRushEntry();
            lobbyStage = lobbyAcks = 0;
            lobbyRevision++;
            if (SteamHasLobby) SetSteamRoomJoinable(true, "lobby");
            NoteLobbyEvent(MenuText("Depart cancelled", "出发已取消"));
            SendLobbyState();
        }

        private void RequestLobbyStart()
        {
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
            lobbyStage = 1;
            lobbyAcks = 1;
            lobbyStartId++;
            if (lobbyStartId == 0) lobbyStartId++;
            lobbyPrepareAt = Time.unscaledTime;
            lobbyRevision++;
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
                if (activeTransportKind == TransportKind.Steam)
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
            TickTeamRoom();
            if (hosting && !IsClient && lobbyStage != 0
                && GameManager.Instance != null && GameManager.Instance.IsPaused)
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
                    lobbyEpoch = unchecked((uint)Environment.TickCount);
                    if (lobbyEpoch == 0 || lobbyEpoch == lobbyRetiredEpoch) lobbyEpoch++;
                    if (lobbyEpoch == 0) lobbyEpoch = 1;
                    lobbyRevision = 1;
                    lobbyFoyerMask = 1;
                }
                // The epoch may already exist from the main-menu team room.
                lobbyFoyerMask |= 1;
                byte members = ConnectedLobbyMembers();
                if (members != lobbyMembers)
                {
                    NoteMemberMaskChange(lobbyMembers, members);
                    lobbyMembers = members;
                    lobbyFoyerMask &= members;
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
                    if ((conflicts & lobbyReady) != 0)
                    {
                        lobbyReady &= (byte)~conflicts;
                        lobbyRevision++;
                        lobbyBroadcastAt = 0f;
                    }
                }
                else lobbyConflictMask = 0;
                // Readiness is physical presence at the entrance, not a UI toggle.
                lobbyRules = FoyerLobbyRules.DefaultRules;
                byte assembled = FoyerAssemblyMask();
                if (lobbyReady != assembled)
                {
                    lobbyReady = assembled;
                    lobbyRevision++;
                    lobbyBroadcastAt = 0f;
                }
                if (lobbyReturning && (lobbyFoyerMask & members) == members
                    && (!SteamHasLobby || SetSteamRoomJoinable(true, "lobby")))
                {
                    lobbyReturning = false;
                    lobbyRevision++;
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
                        lobbyStage = 2;
                        lobbyCountdownAt = Time.unscaledTime + 3f;
                        lobbyRevision++;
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
                        if (SteamHasLobby) SetSteamRoomJoinable(false, "in_run");
                        StartSession();
                        BroadcastSessionState();
                    }
                    else CancelLobbyStart();
                }
                if (Time.unscaledTime >= lobbyBroadcastAt) SendLobbyState();
            }
            else if (lobbyReadyPending && Time.unscaledTime >= lobbyRequestAt)
                SendLobbyReadyRequest();
            // 设计 §8：房主失联时客户端进入重连等待；超过保留窗口就离房（不选新房主）。
            if (IsClient && !sessionStarted && lobbyEpoch != 0)
            {
                if (link == LinkState.Connecting)
                {
                    if (lobbyHostLostAt < 0f) lobbyHostLostAt = Time.unscaledTime;
                    else if (Time.unscaledTime - lobbyHostLostAt > LobbyReconnectHoldSeconds)
                    {
                        lobbyHostLostAt = -1f;
                        linkError = MenuText("Host connection lost; leaving the room.",
                            "房主连接中断，已离开房间。");
                        LeaveMultiplayerToMainMenu();
                        return;
                    }
                }
                else lobbyHostLostAt = -1f;
            }
            if (IsClient && Time.unscaledTime >= lobbyNameAt)
            {
                SendOwnLobbyName();
                lobbyNameAt = Time.unscaledTime + 2f;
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
                    if (hint != null && hint.IsVisible) foyerLobbyHiddenHint = flag;
                    flag.ToggleOverheadElementVisibility(false);
                }
            }
            if (player == null || foyerLobbyInputPlayer == player) return;
            if (foyerLobbyInputPlayer != null) foyerLobbyInputPlayer.ClearInputOverride(FoyerLobbyInput);
            player.SetInputOverride(FoyerLobbyInput);
            foyerLobbyInputPlayer = player;
        }

        private FoyerCharacterSelectFlag foyerLobbyHiddenHint;

        private void ReleaseFoyerLobbyInput()
        {
            if (foyerLobbyInputPlayer != null)
                foyerLobbyInputPlayer.ClearInputOverride(FoyerLobbyInput);
            foyerLobbyInputPlayer = null;
            if (foyerLobbyHiddenHint != null && Foyer.Instance != null
                && Foyer.Instance.CurrentSelectedCharacterFlag == foyerLobbyHiddenHint)
                foyerLobbyHiddenHint.ToggleOverheadElementVisibility(true);
            foyerLobbyHiddenHint = null;
        }

        // 内部/夹具入口：切换大厅面板展开态（收起后本机玩法输入在下一帧交还）。
        internal void SetFoyerLobbyCollapsed(bool collapsed)
        {
            foyerLobbyCollapsed = collapsed;
        }

        internal bool FoyerLobbyInputHeld()
        {
            return foyerLobbyInputPlayer != null;
        }

        private void DisposeFoyerLobbyUi()
        {
            if (foyerLobbyPanel != null) UnityEngine.Object.Destroy(foyerLobbyPanel.gameObject);
            foyerLobbyPanel = null;
            if (foyerLobbyButtonMaterial != null) UnityEngine.Object.Destroy(foyerLobbyButtonMaterial);
            foyerLobbyButtonMaterial = null;
            foyerLobbyButtonAtlas = null;
            foreach (Texture2D texture in foyerLobbyTextures.Values)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            foyerLobbyTextures.Clear();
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
            catch (Exception e) { LogBoth("Local network address enumeration failed: " + e.GetType().Name); }
        }

        // 设计 §5.1/§5.2：名单行显示该玩家与主机之间的 RTT；测不到就 `--`（不伪造 0 ms）。
        // #361：与游戏内 HUD 同一规则、同一来源（主机已发布的四槽快照）；客户端自己那一行同样显示，
        // 主机那一行（槽位 0）没有「到主机」的链路，快照里就是未知。
        private string LobbyLatencyText(int slot, bool self)
        {
            float ms = DisplayedPingMs(slot);
            return ms < 0f ? "  --" : "  " + Mathf.RoundToInt(ms) + "ms";
        }

        private Texture2D LobbySprite(string name, bool browser)
        {
            string key = (browser ? "browser_" : "lobby_") + name;
            Texture2D cached;
            if (foyerLobbyTextures.TryGetValue(key, out cached)) return cached;
            foyerLobbyTextures[key] = null;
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
                    foyerLobbyTextures[key] = texture;
                    return texture;
                }
            }
            catch (Exception) { return null; }
        }
    }
}
