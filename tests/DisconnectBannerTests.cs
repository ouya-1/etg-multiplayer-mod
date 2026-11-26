using System;
using System.Collections.Generic;
using System.Text;

namespace DisconnectBannerTests
{
    public class Probe
    {
        /* PRODUCT MEMBERS */

        private class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>(); // endpoint -> connection
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool IsClient, hosting = true, sessionStarted = true, settlementVisible = false, chinese;
        private int mySlot, leaveCalls, checks, failures;
        private string localPlayerName = "Local";

        private static class Time { public static float unscaledTime = 1000f; }
        private class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel, IsPaused; }
        private static class Screen { public const int width = 1920, height = 1080; }
        private struct Rect { public float x, yMax; public Rect(float x, float y, float w, float h) { this.x = x; yMax = y + h; } }
        private static class Mathf {
            public static float Min(float a, float b) { return Math.Min(a, b); }
            public static int Max(int a, int b) { return Math.Max(a, b); }
            public static int RoundToInt(float n) { return (int)Math.Round(n); }
        }
        private static class UiSkin {
            public static string banner, button;
            public static bool click;
            public static Rect BannerRect(float x, float y, float w, float h) { return new Rect(x, y, w, h); }
            public static void DrawBanner(Rect box, string text, int size) { banner = text; }
            public static bool DrawButton(Rect box, string text, int size) { button = text; return click; }
        }
        private float HudScale() { return 1f; }
        private string MenuText(string en, string zh) { return chinese ? zh : en; }
        private void LeaveMultiplayerToMainMenu() { leaveCalls++; }
        private void Check(string label, bool ok) {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private void Notice(string label, string names = null) {
            UiSkin.banner = UiSkin.button = null;
            DrawNotices();
            string expected = names == null ? null : chinese
                ? "正在等待 " + names + " 重新连接…\n(对方无需重启即可重新加入)"
                : "Waiting for " + names + " to reconnect...\n(They can rejoin without restarting)";
            Check(label, UiSkin.banner == expected && UiSkin.button == (names == null || GameManager.Instance.IsPaused
                ? null : chinese ? "退出联机" : "Leave Session"));
        }
        private void CheckIdleAllocations(string label) {
            for (int i = 0; i < 128; i++) DrawNotices();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1024; i++) DrawNotices();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("IDLE " + label + " draws=1024 managedBytes=" + bytes);
            Check(label + " idle allocations", bytes == 0);
        }
        private void Host() {
            Notice("empty run");
            Guid first = Guid.NewGuid(), second = Guid.NewGuid();
            Peer a = participants[first] = peers[10] = new Peer { assignedSlot = 1 };
            Peer b = participants[second] = peers[20] = new Peer { assignedSlot = 2 };
            playerNames[1] = playerNames[2] = "Twin";
            a.lastRx = 2.5f;
            Notice("fresh plus exact grace");
            CheckIdleAllocations("host with active peers");
            a.lastRx = 2.50001f;
            Notice("host timer just over grace at uptime 1000", "Twin");
            a.lastRx = 7.99f;
            Notice("still connected before timeout", "Twin");
            a.lastRx = 8f;
            peers.Remove(10); // post-TickPeerMaintenance: identity remains, connection and remote row gone
            Notice("expired connection with retained identity", "Twin");
            b.lastRx = 3f;
            Notice("same display name, two different waiting seats", "Twin & Twin");
            peers[30] = a; // post-Hello: original identity in its original seat at a fresh endpoint
            a.lastRx = 0f;
            Notice("reattached first seat; second still silent", "Twin");
            b.lastRx = 0f;
            Notice("both fresh after reattach");
            peers.Remove(30); // no intermediate warning draw for this new timeout
            a.lastRx = 8f;
            Notice("retained immediately after last fresh draw", "Twin");
            settlementVisible = true;
            Notice("settlement hides retained banner");
            settlementVisible = false;
            hosting = false;
            Notice("non-host does not claim reservations");
            hosting = true;
            peers[30] = a;
            a.lastRx = 0f;
            Notice("second attachment fresh before leaving");
            peers.Remove(30);
            participants.Remove(first); // post-HandlePeerLeaveRequest: stale name is not a reservation
            Notice("explicitly released; same-named peer still connected");
            a = participants[Guid.NewGuid()] = peers[40] = new Peer { assignedSlot = 1 };
            Notice("different identity reuses released seat");
            playerNames[1] = "Next";
            a.lastRx = b.lastRx = 4f;
            peers[50] = new Peer { assignedSlot = 3, lastRx = 3f };
            Notice("slot order and fallback name", "Next, Twin & P4");
            chinese = true;
            GameManager.Instance.IsPaused = true;
            Notice("already paused: same text, no button", "Next, Twin & P4");
            GameManager.Instance.IsPaused = false;
            UiSkin.click = true;
            Notice("leave action", "Next, Twin & P4");
            Notice("click debounce");
            Check("leave called once without pausing", leaveCalls == 1 && !GameManager.Instance.IsPaused);
            UiSkin.click = false;
            Time.unscaledTime += 2f;
            sessionStarted = false;
            Notice("foyer ignores in-run notices");
            sessionStarted = true;
            GameManager.Instance.IsLoadingLevel = true;
            Notice("loading hides overlay");
            GameManager.Instance.IsLoadingLevel = false;
        }
        private void Client() {
            IsClient = true; hosting = false; mySlot = 1; Time.unscaledTime = 1000f;
            playerNames[0] = "Host"; playerNames[2] = "Peer";
            peers[10] = new Peer { assignedSlot = 0, lastRx = 8f };
            participants[Guid.NewGuid()] = new Peer { assignedSlot = 2, lastRx = 8f };
            remotePlayers[1] = new Peer { assignedSlot = 1, lastRx = 8f };
            Notice("client missing remote row: no retained/self inference");
            var host = remotePlayers[0] = new Peer { assignedSlot = 0, lastRx = 2.5f };
            Notice("client exact grace ignores transport age");
            CheckIdleAllocations("client with active host");
            host.lastRx = 2.50001f;
            Notice("client timer just over grace at uptime 1000", "Host");
            host.lastRx = 3f;
            Notice("client displays silent host", "Host");
            remotePlayers[2] = new Peer { assignedSlot = 2, lastRx = 3f };
            Notice("client displays two silent remote rows", "Host & Peer");
            remotePlayers.Remove(2);
            Notice("client roster drops peer while other identity data lags", "Host");
            host.lastRx = 0f;
            Notice("client host fresh again");
        }
        public static int Run() {
            Probe host = new Probe(), client = new Probe();
            host.Host(); client.Client();
            int failures = host.failures + client.failures;
            Console.WriteLine("DISCONNECT_BANNER checks=" + (host.checks + client.checks) + " failures=" + failures + " native=false");
            return failures;
        }
    }
}
