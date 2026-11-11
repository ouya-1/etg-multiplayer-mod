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

        private dfFontBase foyerLobbyFontCache;

        // 实机缺陷（2026-09-24）：dfGUIManager.DefaultFont 在实机上把中文渲染成一串方块/竖线
        // （位图字体不含中文字形）。这里优先取游戏自己 UI 用的字体：主菜单按钮的字体（菜单界面
        // 一直用它，已验证可显示中文），其次取场景里任意原生 dfLabel 的字体，最后才回落默认字体。
        private dfFontBase FoyerLobbyFont()
        {
            if (foyerLobbyFontCache != null && foyerLobbyFontCache.IsValid) return foyerLobbyFontCache;
            foyerLobbyFontCache = null;
            if (networkMainMenu != null && networkMainMenu.NewGameButton != null)
                foyerLobbyFontCache = networkMainMenu.NewGameButton.Font;
            if (foyerLobbyFontCache == null)
                foreach (dfLabel label in UnityEngine.Object.FindObjectsOfType<dfLabel>())
                    if (label != null && label.Font != null && label.Font.IsValid)
                    {
                        foyerLobbyFontCache = label.Font;
                        break;
                    }
            if (foyerLobbyFontCache == null && foyerLobbyManager != null)
                foyerLobbyFontCache = foyerLobbyManager.DefaultFont;
            return foyerLobbyFontCache;
        }

        private dfLabel AddFoyerLabel(string name)
        {
            dfLabel label = foyerLobbyPanel.AddControl<dfLabel>();
            label.name = name;
            label.Font = FoyerLobbyFont();
            label.TextScale = 1.2f;
            label.AutoSize = false;
            label.ProcessMarkup = false;
            label.WordWrap = false;
            label.Color = LobbyInk;
            label.Size = new Vector2(360f, 32f);
            label.RelativePosition = new Vector3(0f, 0f, 0f);
            return label;
        }

        // 用户裁定（2026-09-24）：按钮背景色走 dfGUI 的 Normal/Hover/Pressed/Focus 状态色——
        // 只设 dfControl.Color 在实机上渲染成纯白块（白底白字，按钮文字完全看不见）。
        // 2026-10-27：状态色改由 LobbyButtonStyle 按身份（主操作黄铜 / 次要暗紫 / 危险绯红）统一设置，
        // 禁用态背景不再是 dfGUI 默认的纯白，而是主题的 Disabled。
        private dfButton AddFoyerButton(string name, Action<dfControl, dfMouseEventArgs> action)
        {
            return AddFoyerButton(name, action, LobbyButtonKind.Primary);
        }

        private dfButton AddFoyerButton(string name, Action<dfControl, dfMouseEventArgs> action, LobbyButtonKind kind)
        {
            dfButton button = foyerLobbyPanel.AddControl<LobbyMenuButton>();
            button.name = name;
            button.Font = FoyerLobbyFont();
            button.TextScale = 1f;
            button.Pivot = dfPivotPoint.TopLeft;
            button.Size = new Vector2(170f, 48f);
            button.RelativePosition = new Vector3(0f, 0f, 0f);
            button.IsInteractive = button.CanFocus = true;
            button.Click += delegate(dfControl control, dfMouseEventArgs args) { action(control, args); };
            LobbyButtonStyle(button, foyerLobbyButtonAtlas, "etgm-button-fill", kind);
            return button;
        }

        private void EnsureFoyerLobby()
        {
            dfGUIManager manager = GameUIRoot.Instance == null ? null : GameUIRoot.Instance.Manager;
            if (manager == null) return;
            if (foyerLobbyPanel != null && foyerLobbyManager == manager) return;
            if (foyerLobbyPanel != null) UnityEngine.Object.Destroy(foyerLobbyPanel.gameObject);
            if (foyerLobbyButtonMaterial != null) UnityEngine.Object.Destroy(foyerLobbyButtonMaterial);
            foyerLobbyButtonAtlas = null;
            foyerLobbyButtonMaterial = null;
            foyerLobbyManager = manager;
            foyerLobbyPanel = manager.AddControl<dfPanel>();
            foyerLobbyPanel.name = "EtgmFoyerLobby";
            foyerLobbyPanel.BackgroundSprite = "";
            foyerLobbyPanel.Pivot = dfPivotPoint.TopLeft;
            foyerLobbyPanel.Size = new Vector2(1280f, 720f);
            if (manager.DefaultAtlas != null && manager.DefaultAtlas.Material != null)
            {
                foyerLobbyButtonAtlas = foyerLobbyPanel.gameObject.AddComponent<dfAtlas>();
                foyerLobbyButtonMaterial = new Material(manager.DefaultAtlas.Material);
                foyerLobbyButtonMaterial.mainTexture = Texture2D.whiteTexture;
                foyerLobbyButtonAtlas.Material = foyerLobbyButtonMaterial;
                foyerLobbyButtonAtlas.AddItem(new dfAtlas.ItemInfo {
                    name = "etgm-button-fill", region = new Rect(0f, 0f, 1f, 1f), sizeInPixels = Vector2.one });
            }
            // 用户裁定（2026-09-24）：大厅是**占满整个画面**的面板（设计 §5.1 五区域），
            // 不是悬浮在选角大厅上的小窗：顶栏 / 中央场景 / 右侧名单与规则 / 底部操作 / 系统事件。
            foyerLobbyTopBar = AddFoyerBar("EtgmLobbyTopBar", 0.92f);
            foyerLobbySideBar = AddFoyerBar("EtgmLobbySideBar", 0.9f);
            foyerLobbyBottomBar = AddFoyerBar("EtgmLobbyBottomBar", 0.92f);
            BuildFoyerPresentation();
            foyerLobbyTitle = AddFoyerLabel("EtgmFoyerTitle");
            foyerLobbyConnection = AddFoyerLabel("EtgmFoyerConnection");
            foyerLobbyConnection.TextScale = 1f;
            foyerLobbyStatus = AddFoyerLabel("EtgmFoyerStatus");
            foyerLobbyStatus.TextAlignment = TextAlignment.Right;
            foyerLobbyNotice = AddFoyerLabel("EtgmFoyerNotice");
            foyerLobbyNotice.TextAlignment = TextAlignment.Center;
            foyerLobbyNotice.TextScale = 1.1f;
            foyerLobbyRuleLines = new dfLabel[3];
            for (int i = 0; i < foyerLobbyRuleLines.Length; i++)
            {
                foyerLobbyRuleLines[i] = AddFoyerLabel("EtgmLobbyRule" + i);
                foyerLobbyRuleLines[i].TextScale = 0.9f;
                foyerLobbyRuleLines[i].Color = LobbyMuted;
            }
            foyerLobbyNames = new dfLabel[MaxPeers + 1];
            foyerLobbyDetails = new dfLabel[MaxPeers + 1];
            foyerLobbyIcons = new dfTextureSprite[MaxPeers + 1];
            for (int i = 0; i <= MaxPeers; i++)
            {
                dfTextureSprite icon = foyerLobbyPanel.AddControl<dfTextureSprite>();
                icon.name = "EtgmLobbyStatusIcon" + i;
                icon.IsInteractive = false;
                icon.CanFocus = false;
                icon.Size = new Vector2(40f, 20f);
                foyerLobbyIcons[i] = icon;
                foyerLobbyNames[i] = AddFoyerLabel("EtgmLobbyMember" + i);
                foyerLobbyNames[i].TextScale = 1f;
                foyerLobbyDetails[i] = AddFoyerLabel("EtgmLobbyDetail" + i);
                foyerLobbyDetails[i].TextScale = 0.9f;
            }
            foyerLobbyKickButtons = new dfButton[MaxPeers + 1];
            for (int i = 1; i <= MaxPeers; i++)
            {
                int target = i;
                foyerLobbyKickButtons[i] = AddFoyerButton("EtgmLobbyKick" + i, delegate
                    {
                        if (foyerKickConfirmSlot != target || Time.unscaledTime > foyerKickConfirmUntil)
                        {
                            foyerKickConfirmSlot = target;
                            foyerKickConfirmIdentity = ParticipantForSlot(target);
                            foyerKickConfirmUntil = Time.unscaledTime + 3f;
                        }
                        else
                        {
                            foyerKickConfirmSlot = -1;
                            RemoveLobbyMember(target, foyerKickConfirmIdentity);
                            foyerKickConfirmIdentity = Guid.Empty;
                        }
                    }, LobbyButtonKind.Danger);
            }
            // 设计 §5.1：系统事件最多显示最近 3 条（加入、离开、规则变化、取消倒计时）。
            foyerLobbyEventLines = new dfLabel[3];
            for (int i = 0; i < foyerLobbyEventLines.Length; i++)
            {
                foyerLobbyEventLines[i] = AddFoyerLabel("EtgmLobbyEvent" + i);
                foyerLobbyEventLines[i].TextScale = 0.9f;
                foyerLobbyEventLines[i].Color = LobbyMuted;
                foyerLobbyEventLines[i].Text = "";
            }
            foyerLobbyCharacterButton = AddFoyerButton("EtgmLobbyCharacter",
                delegate { SelectNextLobbyCharacter(); }, LobbyButtonKind.Secondary);
            foyerLobbyReadyButton = AddFoyerButton("EtgmLobbyReady",
                delegate { SetOwnLobbyReady((lobbyReady & (1 << (IsClient ? mySlot : 0))) == 0); });
            foyerLobbyStartButton = AddFoyerButton("EtgmLobbyStart",
                delegate { if (lobbyStage != 0) CancelLobbyStart(); else RequestLobbyStart(); });
            foyerLobbyInviteButton = AddFoyerButton("EtgmLobbyInvite",
                delegate
                {
                    if (SteamHasLobby) SteamInviteFromGame();
                    else if (foyerLanAddresses.Count > 1)
                        foyerLanIndex = (foyerLanIndex + 1) % foyerLanAddresses.Count;
                }, LobbyButtonKind.Secondary);
            foyerLobbyInfoButton = AddFoyerButton("EtgmLobbyInfo",
                delegate
                {
                    string info = SteamHasLobby ? steamLobby.CurrentLobbyId
                        : IsClient ? ipField
                        : foyerLanAddresses.Count > 0 && boundPort > 0
                            ? foyerLanAddresses[foyerLanIndex] + ":" + boundPort : "";
                    if (info.Length > 0 && !ClipboardBridge.SetText(info))
                        LogBoth("Could not copy lobby connection information.");
                }, LobbyButtonKind.Secondary);
            // 设计 §5.1/§5.2：房主设置（首版一条：同角色策略）。客户端**没有**这个控件，
            // 房主权限也不靠"藏按钮"保证——`ToggleLobbyRules` 自己再验一次权威。
            foyerLobbyRulesButton = AddFoyerButton("EtgmLobbyRules",
                delegate { ToggleLobbyRules(); }, LobbyButtonKind.Secondary);
            // 设计 §2.5：面板可收起，收起后才在前厅自由移动（本机玩法输入由面板接管）。
            foyerLobbyCollapseButton = AddFoyerButton("EtgmLobbyCollapse",
                delegate { foyerLobbyCollapsed = !foyerLobbyCollapsed; }, LobbyButtonKind.Secondary);
            foyerLobbyLeaveButton = AddFoyerButton("EtgmLobbyLeave",
                delegate
                {
                    if (Time.unscaledTime > foyerLobbyLeaveConfirmUntil)
                        foyerLobbyLeaveConfirmUntil = Time.unscaledTime + 3f;
                    else LeaveMultiplayerToMainMenu();
                }, LobbyButtonKind.Danger);
            List<dfControl> navigation = new List<dfControl> { foyerLobbyReadyButton };
            navigation.Insert(0, foyerLobbyCharacterButton);
            if (hosting && !IsClient) navigation.Add(foyerLobbyStartButton);
            if (hosting && !IsClient)
                for (int i = 1; i <= MaxPeers; i++) navigation.Add(foyerLobbyKickButtons[i]);
            navigation.Add(foyerLobbyInfoButton);
            navigation.Add(foyerLobbyInviteButton);
            if (hosting && !IsClient) navigation.Add(foyerLobbyRulesButton);
            navigation.Add(foyerLobbyCollapseButton);
            navigation.Add(foyerLobbyLeaveButton);
            foyerLobbyTitleScale = foyerLobbyTitle.TextScale;
            foyerLobbyStatusScale = foyerLobbyStatus.TextScale;
            foyerLobbyLayoutScale = -1f;
            LayoutFoyerLobby();
            foyerLobbyNavigation.Reset(navigation);
            foyerLobbyNavigation.Refresh(foyerLobbyPanel);
        }

        private dfTextureSprite AddFoyerBar(string name, float alpha)
        {
            dfTextureSprite bar = foyerLobbyPanel.AddControl<dfTextureSprite>();
            bar.name = name;
            bar.Texture = Texture2D.whiteTexture;
            bar.Color = UiTheme.WithAlpha(UiTheme.Band, alpha);
            bar.IsInteractive = false;
            bar.CanFocus = false;
            return bar;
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

        // 用户裁定（2026-09-24）：面板占满整个画面（容器 = 整屏），内部行位/尺寸/字号按画面等比缩放
        // （设计基准 1280×720；超宽屏右栏贴右、超窄屏按同一比例收紧，不溢出、不裁按钮）。
        private void LayoutFoyerLobby()
        {
            if (foyerLobbyPanel == null || foyerLobbyManager == null) return;
            Vector2 screen = foyerLobbyManager.GetScreenSize();
            float s = PanelLayoutScale(screen);
            if (screen == foyerPresentationSize && Mathf.Abs(s - foyerLobbyLayoutScale) < 0.001f) return;
            foyerPresentationSize = screen;
            foyerLobbyLayoutScale = s;
            float w = screen.x, h = screen.y;
            float designW = w / s, designH = h / s;
            foyerLobbyPanel.Size = new Vector2(w, h);
            foyerLobbyPanel.RelativePosition = new Vector3(0f, 0f, 0f);
            foyerLobbyPanel.IsVisible = true;
            float topH = 90f, bottomH = 86f, sideW = 320f;
            foyerLobbyTopBar.RelativePosition = new Vector3(0f, 0f, 0f);
            foyerLobbyTopBar.Size = new Vector2(w, topH * s);
            foyerLobbySideBar.RelativePosition = new Vector3(w - sideW * s, topH * s, 0f);
            foyerLobbySideBar.Size = new Vector2(sideW * s, h - (topH + bottomH) * s);
            foyerLobbyBottomBar.RelativePosition = new Vector3(0f, h - bottomH * s, 0f);
            foyerLobbyBottomBar.Size = new Vector2(w, bottomH * s);
            PlaceFoyerLabel(foyerLobbyTitle, 52f, 20f, 404f, 38f, s, 1f);
            LobbyLabelStyle(foyerLobbyTitle, 28);
            PlaceFoyerLabel(foyerLobbyConnection, 84f, designH - 64f, 350f, 48f, s, 1f);
            LobbyLabelStyle(foyerLobbyConnection, 16);
            foyerLobbyConnection.WordWrap = true;
            PlaceFoyerLabel(foyerLobbyStatus, designW - 630f, 32f, 340f, 32f, s, 1f);
            LobbyLabelStyle(foyerLobbyStatus, 18);
            PlaceFoyerButton(foyerLobbyCollapseButton, designW - 244f, 24f, 90f, 42f, s);
            PlaceFoyerButton(foyerLobbyLeaveButton, designW - 142f, 24f, 112f, 42f, s);
            PlaceFoyerLabel(foyerLobbyNotice, (designW - sideW) / 2 - 160f, 364f, 320f, 38f, s, 1f);
            LobbyLabelStyle(foyerLobbyNotice, 20);
            for (int i = 0; i <= MaxPeers; i++)
            {
                float rowY = 158f + i * 90f;
                if (foyerLobbyIcons[i] != null)
                {
                    LobbyPlace(foyerLobbyIcons[i], designW - 230, rowY + 54, 16, 16, s);
                }
                PlaceFoyerLabel(foyerLobbyNames[i], designW - 226f, rowY, 164f, 26f, s, 1f);
                LobbyLabelStyle(foyerLobbyNames[i], 20);
                PlaceFoyerLabel(foyerLobbyDetails[i], designW - 208f, rowY + 52f, 96f, 22f, s, 1f);
                LobbyLabelStyle(foyerLobbyDetails[i], 14);
                if (foyerLobbyKickButtons != null && foyerLobbyKickButtons[i] != null)
                {
                    LobbyPlace(foyerLobbyKickButtons[i], designW - 54, rowY, 28, 28, s);
                    foyerLobbyKickButtons[i].Tooltip = "移出队员";
                }
            }
            for (int i = 0; i < foyerLobbyRuleLines.Length; i++)
            {
                PlaceFoyerLabel(foyerLobbyRuleLines[i], designW - 292f, 548f + i * 24f, 264f, 24f, s, 1f);
                LobbyLabelStyle(foyerLobbyRuleLines[i], 14);
            }
            for (int i = 0; i < foyerLobbyEventLines.Length; i++)
            {
                PlaceFoyerLabel(foyerLobbyEventLines[i], 36f, designH - 144f + i * 18f, designW - sideW - 72, 18f, s, 1f);
                LobbyLabelStyle(foyerLobbyEventLines[i], 14);
                // 事件行直接压在前厅地面上，没有底板：给一圈 1 像素深色描影。
                LobbyLabelShadow(foyerLobbyEventLines[i]);
            }
            float buttonY = designH - 66f;
            PlaceFoyerButton(foyerLobbyCharacterButton, 36f, 110f, 150f, 42f, s);
            PlaceFoyerButton(foyerLobbyReadyButton, designW - 490f, buttonY, 174f, 48f, s);
            PlaceFoyerButton(foyerLobbyStartButton, designW - 300f, buttonY, 264f, 48f, s);
            PlaceFoyerButton(foyerLobbyInviteButton, 450f, buttonY, 240f, 48f, s);
            PlaceFoyerButton(foyerLobbyInfoButton, 36f, buttonY, 40f, 48f, s);
            PlaceFoyerButton(foyerLobbyRulesButton, designW - 164f, 520f, 136f, 26f, s);
            LayoutFoyerPresentation(designW, designH, s);
            SetLayerRecursive(foyerLobbyPanel, foyerLobbyManager.gameObject.layer);
            foyerLobbyPanel.BringToFront();
        }

        // 设计 §5.4：精灵/行位按画面等比缩放，**文本独立按游戏 UI 缩放排版**——
        // 文字不跟着面板一起缩小（否则小分辨率下字形被压成一团、几乎不可读）。
        private static void PlaceFoyerLabel(dfLabel label, float x, float y, float w, float h,
            float s, float baseScale)
        {
            if (label == null) return;
            label.RelativePosition = new Vector3(x * s, y * s, 0f);
            label.Size = new Vector2(w * s, h * s);
            label.TextScale = baseScale;
        }

        private static void PlaceFoyerButton(dfButton button, float x, float y, float w, float h, float s)
        {
            if (button == null) return;
            button.RelativePosition = new Vector3(x * s, y * s, 0f);
            button.Size = new Vector2(w * s, h * s);
            button.TextScale = LobbyTextScale(18f, button.Font == null ? 16 : button.Font.FontSize, LobbyPixelsPerUnit(button));
        }

        private void UpdateFoyerLobby()
        {
            if (foyerLobbyPanel == null) return;
            // 字体可能在面板创建之后才就绪（主菜单/场景控件尚未建好）：一发现字体变化就整块重建，
            // 否则会留下一屏方块字。重建后本帧直接返回，下一帧按新字体排版。
            dfFontBase font = FoyerLobbyFont();
            if (foyerLobbyTitle != null && font != null && !ReferenceEquals(foyerLobbyTitle.Font, font))
            {
                DisposeFoyerLobbyUi();
                EnsureFoyerLobby();
                return;
            }
            if (!SteamHasLobby && !IsClient) ScanFoyerLanAddresses();
            LayoutFoyerLobby();
            foyerLobbyPanel.IsVisible = true;
            foyerLobbyTitle.Text = SteamHasLobby ? MenuText("STEAM ASSEMBLY", "Steam 集结前厅")
                : MenuText("IP ASSEMBLY", "IP 集结前厅");
            foyerLobbyStatus.Text = CountLobbyMembers(lobbyMembers) + "/4  "
                + (lobbyReturning || (lobbyFoyerMask & lobbyMembers) != lobbyMembers
                    ? MenuText("LOADING FOYER", "等待队员进入前厅")
                : lobbyStage == 1 ? MenuText("PREPARING", "正在确认队员") + LobbyMissingMembers(lobbyAcks)
                : lobbyStage == 2 ? MenuText("DEPARTING IN ", "出发倒计时 ") + lobbySeconds
                    : MenuText("WAITING FOR READY", "等待准备"));
            if (foyerKickConfirmSlot > 0 && Time.unscaledTime < foyerKickConfirmUntil)
                foyerLobbyStatus.Text = MenuText("CONFIRM REMOVE PLAYER ", "再次点击移出队员 ")
                    + (foyerKickConfirmSlot + 1);
            foyerLobbyConnection.Text = SteamHasLobby
                ? MenuText("ROOM ID ", "房间号 ") + steamLobby.CurrentLobbyId
                : IsClient ? MenuText("HOST ", "主机 ") + SteamRoomText.Clean(ipField, 64)
                : foyerLanAddresses.Count == 0 ? MenuText("LOCAL ADDRESS UNAVAILABLE", "无可用局域网地址")
                : MenuText("LAN ", "局域网 ") + foyerLanAddresses[foyerLanIndex] + ":" + boundPort;
            foyerLobbyNotice.Text = lobbyReturning || (lobbyFoyerMask & lobbyMembers) != lobbyMembers
                ? MenuText("Waiting for every member to reach the foyer", "等待队员进入前厅")
                : lobbyStage == 2 ? MenuText("Departing in ", "出发倒计时 ") + lobbySeconds
                : lobbyStage == 1 ? MenuText("Confirming every member", "正在确认队员")
                    + LobbyMissingMembers(lobbyAcks)
                : hosting && !IsClient
                    ? MenuText("All members must be ready, then the host departs",
                        "全员准备完成后由房主点击出发")
                    : MenuText("Waiting for the host to depart", "等待房主发起出发");
            // 设计 §5.1 右侧规则：只展示已适配的规则（模式、同角色策略、版本/内容）。
            if (foyerLobbyRuleLines != null)
            {
                foyerLobbyRuleLines[0].Text = MenuText("MODE  standard", "模式  标准");
                foyerLobbyRuleLines[1].Text = MenuText("SAME CHARACTER  ", "重复角色  ")
                    + (FoyerLobbyRules.SameCharacterAllowed(lobbyRules)
                        ? MenuText("allowed", "允许") : MenuText("forbidden", "禁止"));
                uint content = LocalContentFingerprint();
                foyerLobbyRuleLines[2].Text = MenuText("PROTOCOL  p", "协议  p") + ProtocolRevision
                    + (content == 0u ? "" : MenuText("  CONTENT ", "  内容 ") + "…"
                        + (content & 0xFFFFu).ToString("X4"));
            }
            if (foyerLobbyTopBar != null) foyerLobbyTopBar.IsVisible = true;
            if (foyerLobbyBottomBar != null) foyerLobbyBottomBar.IsVisible = true;
            if (foyerLobbySideBar != null) foyerLobbySideBar.IsVisible = !foyerLobbyCollapsed;
            if (foyerLobbyNotice != null) foyerLobbyNotice.IsVisible = !foyerLobbyCollapsed;
            if (foyerLobbyRuleLines != null)
                for (int i = 0; i < foyerLobbyRuleLines.Length; i++)
                    foyerLobbyRuleLines[i].IsVisible = !foyerLobbyCollapsed;
            if (foyerLobbyEventLines != null)
                for (int i = 0; i < foyerLobbyEventLines.Length; i++)
                    foyerLobbyEventLines[i].IsVisible = !foyerLobbyCollapsed;
            if (foyerLobbyNames != null)
                for (int i = 0; i <= MaxPeers; i++)
                {
                    if (foyerLobbyNames[i] != null) foyerLobbyNames[i].IsVisible = !foyerLobbyCollapsed;
                    if (foyerLobbyDetails[i] != null) foyerLobbyDetails[i].IsVisible = !foyerLobbyCollapsed;
                    if (foyerLobbyIcons[i] != null) foyerLobbyIcons[i].IsVisible = !foyerLobbyCollapsed;
                    if (foyerLobbyKickButtons != null && foyerLobbyKickButtons[i] != null)
                        foyerLobbyKickButtons[i].IsVisible = !foyerLobbyCollapsed && hosting && !IsClient
                            && (lobbyMembers & (1 << i)) != 0;
                }
            if (foyerLobbyCollapseButton != null)
                foyerLobbyCollapseButton.Text = foyerLobbyCollapsed
                    ? MenuText("SHOW", "展开") : MenuText("HIDE", "收起");
            HoldFoyerLobbyInput();
            if (foyerLobbyEventLines != null)
                for (int i = 0; i < foyerLobbyEventLines.Length; i++)
                {
                    int index = foyerLobbyEvents.Count - foyerLobbyEventLines.Length + i;
                    foyerLobbyEventLines[i].Text = index >= 0 && index < foyerLobbyEvents.Count
                        ? SteamRoster.FitDisplayWidth(foyerLobbyEvents[index], 60) : "";
                }
            for (int i = 0; i <= MaxPeers; i++)
            {
                bool present = (lobbyMembers & (1 << i)) != 0;
                bool ready = (lobbyReady & (1 << i)) != 0;
                bool self = i == (IsClient ? mySlot : 0);
                Peer peer;
                string character = "";
                if (self && GameManager.Instance.PrimaryPlayer != null)
                    character = GameManager.Instance.PrimaryPlayer.characterIdentity.ToString();
                else if (remotePlayers.TryGetValue(i, out peer) && peer.hasIdentity)
                    character = ((PlayableCharacters)peer.charIdentity).ToString();
                string role = i == 0 ? MenuText("HOST", "房主") : MenuText("PLAYER", "队员");
                string name;
                if (!lobbyNames.TryGetValue(i, out name) || name.Length == 0)
                    name = self ? localPlayerName : role + " " + (i + 1);
                name = FitLobbyLabel(foyerLobbyNames[i], name);
                foyerLobbyNames[i].Text = present
                    ? name : MenuText("EMPTY SLOT", "等待队友");
                bool held = (lobbyHoldMask & (1 << i)) != 0;
                foyerLobbyDetails[i].Text = present
                    ? (held
                            ? MenuText("RECONNECT ", "重连保留 ") + lobbyHoldSeconds[i] + "s"
                            : (lobbyFoyerMask & (1 << i)) == 0
                                ? MenuText("LOADING", "加载前厅")
                                : ready ? MenuText("READY", "已准备")
                                : MenuText("NOT READY", "未准备"))
                    : "可邀请加入";
                // 状态标签 = 实心色块 + 深色字：色块在 UpdateFoyerPresentation 里着色（已准备薄荷、
                // 未准备 / 加载中 Faint、重连保留天蓝）；空位没有色块，字是 Muted 左对齐。
                foyerLobbyDetails[i].Color = present ? UiTheme.Backdrop : LobbyMuted;
                foyerLobbyDetails[i].TextAlignment = present ? TextAlignment.Center : TextAlignment.Left;
                foyerLobbyDetails[i].VerticalAlignment = dfVerticalAlignment.Middle;
                foyerLobbyNames[i].Color = !present ? LobbyMuted : self ? LobbyGreen : LobbyInk;
                Texture2D icon = LobbySprite(ready && !held ? "icon_ready"
                    : held ? "icon_reconnect_0"
                    : present ? "icon_wait" : "icon_invite", false);
                foyerLobbyIcons[i].Texture = icon != null ? icon : Texture2D.whiteTexture;
                foyerLobbyIcons[i].Color = icon != null ? Color.white
                    : held ? (Color)LobbySky
                    : present ? (Color)LobbyFaint
                    : (Color)UiTheme.Line;
            }
            int own = IsClient ? mySlot : 0;
            bool ownReady = (lobbyReady & (1 << own)) != 0;
            foyerLobbyReadyButton.Text = lobbyReadyPending ? MenuText("CONFIRMING...", "正在确认...")
                : ownReady ? MenuText("CANCEL READY", "取消准备") : MenuText("READY", "准备");
            foyerLobbyReadyButton.IsEnabled = !lobbyReadyPending && (ownReady || LobbyCharactersKnown())
                && own >= 0 && own <= MaxPeers
                && (!IsClient || own > 0) && lobbyEpoch != 0;
            foyerLobbyStartButton.IsVisible = hosting && !IsClient;
            foyerLobbyStartButton.Text = lobbyStage != 0 ? MenuText("CANCEL START", "取消出发")
                : MenuText("DEPART", "出发");
            foyerLobbyStartButton.IsEnabled = lobbyStage != 0
                || FoyerLobbyRules.CanStart(hosting && !IsClient, sessionStarted,
                    LocalFoyerReady() && LobbyAdmissionsClear() && LobbyCharactersKnown()
                        && (lobbyFoyerMask & lobbyMembers) == lobbyMembers && LobbyExclusiveWorkClear(),
                    lobbyStage, lobbyMembers, lobbyReady);
            foyerLobbyInviteButton.IsVisible = (hosting && !IsClient)
                && (SteamHasLobby || foyerLanAddresses.Count > 1);
            foyerLobbyInviteButton.IsEnabled = lobbyStage == 0 && !lobbyReturning;
            foyerLobbyInviteButton.Text = SteamHasLobby ? MenuText("INVITE FRIENDS", "邀请好友")
                : MenuText("NEXT LAN ADDRESS", "切换局域网地址");
            foyerLobbyInfoButton.Text = "";
            foyerLobbyInfoButton.Tooltip = SteamHasLobby ? "复制房间号" : "复制连接地址";
            LobbyButtonIcon(foyerLobbyInfoButton, "icon_copy", false, true);
            LobbyButtonIcon(foyerLobbyInviteButton, SteamHasLobby ? "icon_invite" : "icon_ip", false, false);
            foyerLobbyInfoButton.Tooltip = SteamHasLobby ? "复制房间号" : "复制连接地址";
            foyerLobbyInfoButton.IsEnabled = SteamHasLobby || IsClient
                || (foyerLanAddresses.Count > 0 && boundPort > 0);
            foyerLobbyRulesButton.IsVisible = hosting && !IsClient;
            foyerLobbyRulesButton.IsEnabled = lobbyStage == 0 && !lobbyReturning;
            foyerLobbyRulesButton.Text = "房间设置";
            foyerLobbyLeaveButton.Text = Time.unscaledTime < foyerLobbyLeaveConfirmUntil
                ? MenuText("CONFIRM LEAVE ROOM", "确认退出")
                : hosting && !IsClient ? MenuText("DISBAND ROOM", "解散房间")
                : MenuText("LEAVE ROOM", "离开房间");
            foyerLobbyCharacterButton.Text = MenuText("CHANGE CHARACTER", "更换角色");
            foyerLobbyCharacterButton.IsEnabled = lobbyStage == 0 && !lobbyReadyPending
                && !ownReady && !lobbyReturning;
            for (int i = 1; i <= MaxPeers; i++)
            {
                dfButton kick = foyerLobbyKickButtons[i];
                kick.IsVisible = !foyerLobbyCollapsed && hosting && !IsClient && (lobbyMembers & (1 << i)) != 0;
                kick.IsEnabled = lobbyStage == 0 && !lobbyReturning;
                kick.Text = foyerKickConfirmSlot == i && Time.unscaledTime <= foyerKickConfirmUntil
                    && foyerKickConfirmIdentity == ParticipantForSlot(i) ? "!" : "X";
            }
            UpdateFoyerPresentation();
            foyerLobbyNavigation.Refresh(foyerLobbyPanel);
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
