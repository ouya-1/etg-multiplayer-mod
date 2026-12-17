using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly ReconnectWait reconnectWait = new ReconnectWait();

        // One host decision for one missing participant on this floor. A subsequent outage never opts in.
        private sealed class ReconnectWait
        {
            public const string InputKey = "etgm-reconnect-wait";
            public PlayerController LockedPlayer { get; private set; }
            public byte Slot { get; private set; } // 0 = continue; host is never a wait target
            private int floor;
            private Peer target;
            private GameObject clock;

            private static int ActiveFloor(EtgMultiplayerPlugin p)
            {
                if (!p.sessionStarted || p.localSessionLeftNatively || p.pendingFoyerRestart
                    || NativeBreachReturnSignal() != null
                    || p.gameOverRequested || p.settlementPending || p.settlementFinalized || p.settlementVisible
                    || p.IsHostOrClientLoading() || GameManager.Instance.IsFoyer
                    || GameManager.Instance.PrimaryPlayer == null || (p.lobbyLoadMembers != 0 && !p.lobbyGameplayBegun)) return 0;
                if (!p.IsClient) return p.hosting ? p.hostFloorCounter : 0;
                return p.mySlot != 0 && !p.clientRecoveryRequired && !p.clientHostResumeRequired
                    && p.ClientFloorEstablished() ? p.myFloor : 0;
            }

            private void Set(EtgMultiplayerPlugin p, byte slot, int generation)
            {
                if (Slot == slot && (slot == 0 || floor == generation)) return;
                Slot = slot;
                floor = generation;
                if (slot == 0)
                {
                    target = null;
                    BraveTime.ClearMultiplier(clock);
                    if (LockedPlayer != null) LockedPlayer.ClearInputOverride(InputKey);
                    LockedPlayer = null;
                }
                else
                {
                    if (clock == null)
                    {
                        clock = new GameObject("EtgmReconnectWaitClock");
                        clock.transform.SetParent(p.transform, false);
                    }
                    LockedPlayer = GameManager.Instance.PrimaryPlayer;
                    LockedPlayer.SetInputOverride(InputKey);
                    BraveTime.SetTimeScaleMultiplier(0f, clock);
                }
                if (!p.IsClient) p.rosterAnnouncements.AdvanceMembershipRevision();
            }

            public void Clear(EtgMultiplayerPlugin p) { Set(p, 0, 0); }

            public void Tick(EtgMultiplayerPlugin p)
            {
                if (Slot == 0) return;
                bool done = ActiveFloor(p) != floor;
                if (!done && !p.IsClient)
                {
                    Peer seat, live;
                    done = !p.participants.TryGetValue(target.participantId, out seat) || seat != target
                        || (p.peers.TryGetValue(target.handle, out live) && live == target
                            && !live.recoveryRequired && !live.hostResumeRequired && !live.transportRecoveryPending
                            && live.loadedFloor == floor);
                }
                if (!done) return;
                Clear(p);
                if (!p.IsClient) p.BroadcastRoster();
            }

            // 0x07 already checks the host, wire session, epoch and roster revision. The floor tag
            // applies to BOTH values: a delayed 'continue' from another floor is not a decision here.
            public void Accept(EtgMultiplayerPlugin p, byte[] packet)
            {
                int generation = BitConverter.ToUInt16(packet, 22);
                if (generation != 0 && generation == ActiveFloor(p)) Set(p, packet[16], generation);
            }

            // Reuse #1822 for grace-period warnings. Only a retained seat with no live attachment
            // offers a pause; don't confuse an early warning, a released seat or a new identity with it.
            public bool Draw(EtgMultiplayerPlugin p)
            {
                int choices = 0;
                if (Slot == 0)
                {
                    if (p.IsClient || !p.hosting || !p.sessionStarted) return false;
                    foreach (Peer seat in p.participants.Values)
                        if (seat.assignedSlot > 0 && !p.peers.ContainsKey(seat.handle)) choices |= 1 << seat.assignedSlot;
                    if (choices == 0) return false;
                }
                int generation = ActiveFloor(p);
                if (generation == 0 || p.IsBlockingOverlayUiOpen() || p.noticeClickBlockClock.IsBlocked(Time.unscaledTime)
                    || (Slot == 0 && !NativeFloorReady(p.currentFloorDescriptor))) return false;
                float scale = p.HudScale();
                float width = Mathf.Min(460f * scale, Screen.width - 40f * scale);
                Rect box = UiSkin.BannerRect(Screen.width * 0.5f, Screen.height * 0.28f, width, 72f * scale);
                int font = Mathf.Max(13, Mathf.RoundToInt(14f * scale));
                string text = Slot == 0 ? MenuText("World running · disconnected seats reserved", "世界继续运行 · 已为掉线队友保座")
                    : MenuText("World paused · waiting for ", "世界已暂停 · 等待回归：") + p.DisplayName(Slot);
                UiSkin.DrawBanner(box, text, font);
                float y = box.yMax;
                if (Slot == 0)
                {
                    for (int i = 1; i <= MaxPeers; i++)
                    {
                        if ((choices & (1 << i)) == 0) continue;
                        string label = MenuText("Pause for ", "暂停等待 ") + slotLabels[i] + " · " + p.DisplayName(i);
                        if (UiSkin.DrawButton(new Rect(box.x, y, width, 28f * scale), label, font))
                        {
                            target = p.participants[p.ParticipantForSlot(i)];
                            Set(p, (byte)i, generation);
                            p.BroadcastRoster();
                            return true;
                        }
                        y += 30f * scale;
                    }
                }
                else if (!p.IsClient)
                {
                    if (UiSkin.DrawButton(new Rect(box.x, y, width, 28f * scale), MenuText("Continue now", "立即继续"), font))
                    {
                        Clear(p);
                        p.BroadcastRoster();
                        return true;
                    }
                    y += 30f * scale;
                }
                if (UiSkin.DrawButton(new Rect(box.x + width * 0.25f, y, width * 0.5f, 28f * scale),
                    MenuText("Leave Session", "退出联机"), font))
                {
                    p.noticeClickBlockClock.BlockAfterExitClick(Time.unscaledTime);
                    p.LeaveMultiplayerToMainMenu();
                }
                return true;
            }
        }
    }
}
