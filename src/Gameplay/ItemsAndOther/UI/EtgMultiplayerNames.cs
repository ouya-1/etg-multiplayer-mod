using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : PlayerOutlines.IView
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NamesNative
        {
            [FieldOffset(0)] internal uint Word;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        private static void NamesWrite32(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException();
            NamesNative bytes = new NamesNative { Word = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        // 0x82 player names:  [5] slot, [6] length, [7] ProtocolRevision,
        //                      [8..8+len) UTF-8 display name (len <= 24)
        private const byte MsgPlayerName = 0x82;
        private const int PlayerNameMaxBytes = 24;
        private const float DisconnectBannerGrace = 2.5f;

        private static readonly string[] slotLabels = { "P1", "P2", "P3", "P4" };
        private string localPlayerName;
        private float playerNameSendTimer;
        private bool playerNameAnnounced;
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly NoticeClickBlockClockCore noticeClickBlockClock = new NoticeClickBlockClockCore();

        // ---------- name acquisition (Steam persona or fallback) ----------

        private void InitializePlayerName()
        {
            localPlayerName = LoadSteamPersonaName();
            if (string.IsNullOrEmpty(localPlayerName))
                localPlayerName = "Player" + (boundPort > 0 ? ("-" + boundPort) : "");
            localPlayerName = SanitizePlayerName(localPlayerName);
            LogBoth("Player display name: " + localPlayerName);
        }

        private static string SanitizePlayerName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string cleaned = name.Replace("\r", "").Replace("\n", "").Replace("\t", "").Trim();
            byte[] bytes = Encoding.UTF8.GetBytes(cleaned);
            if (bytes.Length > PlayerNameMaxBytes)
            {
                int length = PlayerNameMaxBytes;
                while ((bytes[length] & 0xC0) == 0x80) length--;
                cleaned = Encoding.UTF8.GetString(bytes, 0, length);
            }
            return cleaned;
        }

        // The game ships without the Steamworks managed assembly, so the
        // persona name is read the way offline tools do: the Steam install
        // path from the registry, then the auto-login (or most recent) user
        // in loginusers.vdf. Not the Steam API, but the same value.
        private static string LoadSteamPersonaName()
        {
            try
            {
                string steamPath = null;
                try
                {
                    object value = Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                    steamPath = value as string;
                }
                catch { }
                if (steamPath == null)
                {
                    object value = Registry.GetValue(
                        @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null);
                    steamPath = value as string;
                }
                if (string.IsNullOrEmpty(steamPath)) return null;
                string vdf = Path.Combine(Path.Combine(steamPath.Replace('/', '\\'), "config"),
                    "loginusers.vdf");
                if (!File.Exists(vdf)) return null;
                string best = null;
                long bestStamp = -1;
                bool bestAuto = false;
                string[] lines = File.ReadAllLines(vdf);
                string account = null;
                string persona = null;
                bool autoLogin = false;
                long stamp = -1;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length > 0 && line[0] != '"')
                    {
                        if (line == "}" && account != null)
                        {
                            bool take = account != null && !bestAuto
                                && (autoLogin || stamp > bestStamp || best == null);
                            if (autoLogin && !bestAuto) take = true;
                            if (take)
                            {
                                best = !string.IsNullOrEmpty(persona) ? persona : account;
                                bestStamp = stamp;
                                bestAuto = autoLogin;
                            }
                            account = null; persona = null; autoLogin = false; stamp = -1;
                        }
                        continue;
                    }
                    string[] parts = SplitVdfLine(line);
                    if (parts == null) continue;
                    if (parts[0] == "PersonaName") persona = parts[1];
                    else if (parts[0] == "AccountName") account = parts[1];
                    else if (parts[0] == "AutoLogin") autoLogin = parts[1] == "1";
                    else if (parts[0] == "Timestamp")
                        long.TryParse(parts[1], out stamp);
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        // A vdf line looks like:  "Key"  "Value"  (tabs between).  Extract
        // every quoted token, then pair them up.
        private static string[] SplitVdfLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            List<string> parts = new List<string>();
            int i = 0;
            while (i < line.Length && parts.Count < 4)
            {
                if (line[i] != '"') { i++; continue; }
                i++;                       // past the opening quote
                int start = i;
                while (i < line.Length && line[i] != '"') i++;
                if (i >= line.Length) break;  // unterminated quote
                parts.Add(line.Substring(start, i - start));
                i++;                       // past the closing quote
            }
            return parts.Count >= 2 ? new string[] { parts[0], parts[1] } : null;
        }

        // ---------- name exchange ----------

        private byte[] BuildPlayerNamePacket()
        {
            // R12（计划 14.4 的"中文长名"）：名字要在**发送端**就按字节截到 `PlayerNameMaxBytes`，
            // 而且包的分配长度必须与 [6] 声明的长度一致。原来按完整字节长度分配、却只声明截断后的
            // 长度，于是任何超过 24 字节的名字（也就是 8 个以上汉字）发出去的包都不满足接收端的
            // `packet.Length == 8 + packet[6]`，被当成不完整包**静默丢掉**——长中文名根本传不过去
            // （实测 `20260918-070947-948`：C 端公告"地牢里的第四个倒霉蛋"，另外三端的名字表里
            // 仍是旧的 Steam 昵称，`Slot 2 display name:` 一行都没有）。
            byte[] name = Encoding.UTF8.GetBytes(SanitizePlayerName(localPlayerName) ?? "");
            int length = Math.Min(name.Length, PlayerNameMaxBytes);
            byte[] packet = new byte[8 + length];
            NamesWrite32(packet, 0, unchecked((uint)Magic));
            packet[4] = MsgPlayerName;
            packet[5] = (byte)(IsClient ? mySlot : 0);
            packet[6] = (byte)length;
            packet[7] = ProtocolRevision;
            Array.Copy(name, 0, packet, 8, length);
            return packet;
        }

        private bool IsCompletePlayerNamePacket(byte[] packet)
        {
            return IsCompletePlayerNamePacketSlice(new PacketSlice(packet));
        }

        private static bool IsCompletePlayerNamePacketSlice(PacketSlice packet)
        {
            return packet.Length >= 8 && packet[6] <= PlayerNameMaxBytes
                && packet.Length == 8 + packet[6] && packet[7] == ProtocolRevision
                && packet[5] <= MaxPeers + 1;
        }

        private void HandlePlayerNamePacket(byte[] packet)
        {
            if (!sessionStarted || !IsCompletePlayerNamePacket(packet)) return;
            int slot = packet[5];
            if (slot == (IsClient ? mySlot : 0))
            {
                playerNameAnnounced = true;
                return;
            }
            string name = packet[6] == 0 ? "" : Encoding.UTF8.GetString(packet, 8, packet[6]);
            name = SanitizePlayerName(name);
            if (name.Length == 0) return;
            string previous;
            if (!playerNames.TryGetValue(slot, out previous) || previous != name)
            {
                playerNames[slot] = name;
                LogBoth("Slot " + slot + " display name: " + name);
            }
            if (!IsClient && hosting) RelayPlayerName(packet);
        }

        private void RelayPlayerName(byte[] packet)
        {
            BroadcastWorldPacket(packet);
        }

        private void TickPlayerName(float dt)
        {
            if (!sessionStarted || string.IsNullOrEmpty(localPlayerName)) return;
            playerNameSendTimer -= dt;
            if (playerNameSendTimer > 0f) return;
            // Keep announcing alongside the identity packet cadence: cheap,
            // and a lost announcement self-heals within a second.
            playerNameSendTimer = 1f;
            if (IsClient)
            {
                if (mySlot > 0) SendWorldPacket(BuildPlayerNamePacket(), manualPeer);
            }
            else if (hosting)
            {
                BroadcastWorldPacket(BuildPlayerNamePacket());
            }
        }

        private string DisplayName(int slot)
        {
            // 本端自己的座位不进名字表（自己的名字是本地的），所以先认本地那一份，
            // 否则结算表上自己的那一行会显示成"P3"这种占位（实测 `20260918-070947-948`）。
            if (slot == (IsClient ? mySlot : 0) && !string.IsNullOrEmpty(localPlayerName))
                return localPlayerName;
            string name;
            if (playerNames.TryGetValue(slot, out name) && !string.IsNullOrEmpty(name)) return name;
            return (uint)slot < slotLabels.Length ? slotLabels[slot] : "P" + (slot + 1);
        }

        private void ClearPlayerNames()
        {
            playerNames.Clear();
            playerNameAnnounced = false;
            playerNameSendTimer = 0f;
        }

        // ---------- shared notice overlay (#9 disconnect, #2 rescue hint) ----------

        // The two notice overlays share one unscaled-time deadline per plugin instance.
        private sealed class NoticeClickBlockClockCore
        {
            private float noticeClickBlockUntil;

            internal bool IsBlocked(float now)
            {
                return now < noticeClickBlockUntil;
            }

            internal void BlockAfterExitClick(float now)
            {
                noticeClickBlockUntil = now + 1f;
            }
        }

        private bool SessionOverlayAllowed()
        {
            GameManager gm = GameManager.Instance;
            return sessionStarted && gm != null && !gm.IsLoadingLevel && !settlementVisible;
        }

        private void DrawNotices()
        {
            if (!SessionOverlayAllowed() || noticeClickBlockClock.IsBlocked(Time.unscaledTime)) return;
            List<int> waiting = null;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == (IsClient ? mySlot : 0)) continue;
                if (!WaitingForReconnect(slot)) continue;
                if (waiting == null) waiting = new List<int>();
                waiting.Add(slot);
            }
            if (waiting == null) return;
            GameManager gm = GameManager.Instance;
            bool paused = gm != null && gm.IsPaused;
            // 断线横幅与“退出联机”按钮：像素骨框横幅 + 深底金边按钮（触发/文案逻辑不变）。
            // P5-27：框宽/框高/按钮几何/字号一律 基准值 × HudScale()（1080p 及以下 scale=1，观感不变）；
            // 字号用 Max 兜底，保证只放大不缩小。top 本来就是屏高比例，不需要再乘。
            float scale = HudScale();
            float width = Mathf.Min(460f * scale, Screen.width - 40f * scale);
            float height = (76f + (paused ? 0f : 30f)) * scale;
            float top = Screen.height * 0.28f;
            Rect box = UiSkin.BannerRect(Screen.width * 0.5f, top, width, height);
            UiSkin.DrawBanner(box, BuildDisconnectBanner(waiting), Mathf.Max(14, Mathf.RoundToInt(14f * scale)));
            if (!paused && UiSkin.DrawButton(new Rect(box.x + width * 0.25f, box.yMax - 36f * scale,
                width * 0.5f, 28f * scale), MenuText("Leave Session", "退出联机"),
                Mathf.Max(13, Mathf.RoundToInt(13f * scale))))
            {
                noticeClickBlockClock.BlockAfterExitClick(Time.unscaledTime);
                LeaveMultiplayerToMainMenu();
            }
        }

        private string BuildDisconnectBanner(List<int> slots)
        {
            StringBuilder names = new StringBuilder();
            for (int i = 0; i < slots.Count; i++)
            {
                if (i > 0) names.Append(i == slots.Count - 1 ? " & " : ", ");
                names.Append(DisplayName(slots[i]));
            }
            return MenuText("Waiting for " + names + " to reconnect...\n(They can rejoin without restarting)",
                "正在等待 " + names + " 重新连接…\n(对方无需重启即可重新加入)");
        }

        private bool WaitingForReconnect(int slot)
        {
            if (!IsClient)
            {
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot == slot) return peer.lastRx > DisconnectBannerGrace;
                // 局内超时只移除连接，显式离开才释放主机保留的身份。
                return hosting && ParticipantSlotReserved(slot);
            }
            Peer remote;
            return remotePlayers.TryGetValue(slot, out remote) && remote.lastRx > DisconnectBannerGrace;
        }

        // ---------- rescue hint (#2) ----------

        private void DrawRescueHints()
        {
            GameManager gm = GameManager.Instance;
            if (!SessionOverlayAllowed() || gm == null || gm.IsPaused || gm.PrimaryPlayer == null) return;
            PlayerController player = gm.PrimaryPlayer;
            if (localDowned)
            {
                DrawCenteredHint(MenuText("You are down - waiting for a teammate to revive you",
                    "你已倒地 - 等待队友救援"), new Color(1f, 0.55f, 0.4f));
                return;
            }
            if (player.IsInputOverridden || player.CurrentInputState != PlayerInputState.AllInput
                || settlementPending || settlementFinalized || panelOpen) return;
            Vector2 here = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            foreach (KeyValuePair<int, CoopLife> pair in coopLives)
            {
                if (pair.Key == (IsClient ? mySlot : 0) || !pair.Value.downed) continue;
                Vector2 there;
                if (!TryCoopAnchor(pair.Key, out there)) continue;
                if ((there - here).sqrMagnitude > RescueRadius * RescueRadius) continue;
                Camera camera = gm.MainCameraController != null ? gm.MainCameraController.Camera : null;
                Vector2 screen;
                if (!WorldToHud(camera, there, out screen)) continue;
                Rect hudRect = CameraHudRect(camera);
                float tipScale = HudScale();
                Rect label, progress, hint;
                CoopHudRects(screen, hudRect, tipScale, out label, out progress, out hint);
                UiSkin.DrawTip(hint, MenuText("Hold interact to revive", "长按交互键救援"),
                    Mathf.Max(12, Mathf.RoundToInt(12f * tipScale)));
            }
        }

        // ---------- on-screen player markers ----------
        // 2026-09-17：头顶小三角（屏幕空间、按槽位色）已删除。身份识别改由**身体描边**按槽位颜色
        // 承担（`OutlineColorForSlot`，与左上角队伍 HUD 同色）；四个角色站在一起时描边即可区分，
        // 小三角只是重复一层视觉噪声。失去的唯一能力是"队友在屏幕外/身体被隐藏时的边缘提示"，
        // 这部分交给小地图与队伍 HUD。
        private readonly PlayerOutlines playerOutlines = new PlayerOutlines();

        private bool HighlightTeammates
        {
            get { return cfgHighlightTeammates == null || cfgHighlightTeammates.Value; }
        }
        bool PlayerOutlines.IView.HighlightTeammates { get { return HighlightTeammates; } }
        void PlayerOutlines.IView.MarkCold() { playerOutlineColdFrameMarker.Mark(); }
        void PlayerOutlines.IView.LogOutlineError(string message) { LogBoth(message); }

        private void TickLocalOutline()
        {
            bool client = IsClient;
            PlayerController player = cfgHighlightSelf != null && cfgHighlightSelf.Value
                && (client ? mySlot > 0 && link == LinkState.Connected : hosting)
                && GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            playerOutlines.TickLocalOutline(this, player, client ? mySlot : 0, RemoteOverrideColorId);
        }
        private void RestoreLocalOutline() { playerOutlines.RestoreLocalOutline(RemoteOverrideColorId); }
        private void EnsureRemoteOutline(int slot, tk2dBaseSprite body, byte character)
        {
            playerOutlines.EnsureRemoteOutline(this, slot, body, character);
        }
        private void ReleaseRemoteOutline(int slot, string reason, bool count) { playerOutlines.ReleaseRemoteOutline(slot, reason, count); }
        private void SetRemoteOutlineVisible(int slot, bool value) { playerOutlines.SetRemoteOutlineVisible(slot, value); }
        private void RecordOutlineCpu(float ms, bool warm) { playerOutlines.RecordOutlineCpu(ms, warm); }

        // FourPlayerScenario and PerfOutlineProbe use these names on the plugin instance.
        private long outlineCreated { get { return playerOutlines.Created; } }
        private int outlineSpritesLive { get { return playerOutlines.Live; } }
        private float[] outlineCpuMs { get { return playerOutlines.Samples; } }
        private int outlineCpuCount { get { return playerOutlines.SampleCount; } }
        private int outlineCpuCursor { get { return playerOutlines.Cursor; } }
        private long outlineFrames { get { return playerOutlines.Frames; } }
        private long outlineColdFrames { get { return playerOutlines.ColdFrames; } }
        private string DescribeOutlines() { return playerOutlines.DescribeOutlines(); }

        private void DrawCenteredHint(string text, Color color)
        {
            // P5-27：屏幕底部的居中大字提示同样随分辨率缩放（框 460x28 / 距底 130 / 字号 14）。
            float scale = HudScale();
            UiSkin.DrawTip(new Rect((Screen.width - 460f * scale) * 0.5f, Screen.height - 130f * scale,
                460f * scale, 28f * scale), text, Mathf.Max(14, Mathf.RoundToInt(14f * scale)), color);
        }
    }
}
