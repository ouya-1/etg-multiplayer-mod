using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Screen { public static int height = 1080; }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value, MidpointRounding.ToEven); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Clamp01(float value) { return Clamp(value, 0f, 1f); }
    }
    public struct Vector2 { public float x, y; public static Vector2 zero { get { return new Vector2(); } } }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float left, float top, float wide, float high) { x = left; y = top; width = wide; height = high; }
    }
    public struct Color
    {
        public float red, green, blue, alpha;
        public Color(float first, float second, float third, float opacity = 1f) { red = first; green = second; blue = third; alpha = opacity; }
        public static Color white { get { return new Color(1f, 1f, 1f); } }
        public static Color gray { get { return new Color(0.5f, 0.5f, 0.5f); } }
    }
    public enum TextAnchor { UpperLeft }
    public class GUIStyleState { public Color textColor; }
    public class GUIStyle
    {
        public int fontSize;
        public TextAnchor alignment;
        public GUIStyleState normal = new GUIStyleState();
        public GUIStyle() { }
        public GUIStyle(GUIStyle source) { fontSize = source.fontSize; alignment = source.alignment; normal.textColor = source.normal.textColor; }
    }
    public class GUISkin { public GUIStyle label = new GUIStyle(); }
    public class Texture2D { public static Texture2D whiteTexture = new Texture2D(); }
    public class Camera { public bool enabled = true; }
    public static class GUI
    {
        public sealed class LabelCall { public Rect rect; public string text; public GUIStyle style; }
        public static GUISkin skin = new GUISkin();
        public static Color color = Color.white;
        public static readonly List<LabelCall> labels = new List<LabelCall>();
        public static void Label(Rect rect, string text, GUIStyle style) { labels.Add(new LabelCall { rect = rect, text = text, style = style }); }
        public static void DrawTexture(Rect rect, Texture2D texture) { }
    }
}

namespace EtgMultiplayer
{
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool IsBossIntro;
        public bool IsFoyer, IsLoadingLevel, IsPaused;
    }
    public class UiManager { public bool enabled = true; public Camera RenderCamera = new Camera(); }
    public class GameUIRoot
    {
        public static GameUIRoot Instance = new GameUIRoot();
        public UiManager Manager = new UiManager();
        public bool IsCoreUIVisible() { return true; }
    }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private void RemoveDoctorParticipant(int slot) { }
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId = Guid.Empty;
            public float rttMs = 333f;
            public uint lastSentStamp = 0u, lastPeerStamp = 0u;
            public int rttEchoMisses = 0;
        }
        private sealed class PlayerVitals { public float health = 3f, maximum = 6f, armor = 1f; }
        private sealed class GunSoulResetPlan { }
        private interface ITransport { }
        private sealed class CompositeHostTransport : ITransport
        {
            public void ForgetPeer(PeerHandle peer) { throw new NotSupportedException("This fixture has no hybrid transport."); }
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private readonly Dictionary<int, string> lobbyNames = new Dictionary<int, string>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly List<int> pendingDrillRoomEvents = new List<int>();
        private readonly List<int> pendingEnemyHits = new List<int>();
        private readonly List<string> logs = new List<string>();
        private readonly GunSoulResetPlan gunSoulReset = null;
        private readonly CompositeHostTransport hybridHostTransport = null;
        private readonly ITransport activeTransport = null;
        private bool verboseLogs;
        private bool sessionStarted = true, settlementVisible = false, gameOverRequested = false, hosting, fixtureClient;
        private bool IsClient { get { return fixtureClient; } }
        private byte mySlot, lobbyFoyerMask = 15;
        private bool hasRosterRevision = true;
        private uint rosterRevision = 0;
        private enum LinkState { Connected, Connecting }
        private LinkState link = LinkState.Connected;
        private string linkError;
        private int discardedConnections;
        private static int checks, failures;

        private Vector2 HudOrigin() { return Vector2.zero; }
        private bool NativeHealthBottom(out float bottom) { bottom = 0f; return false; }
        private string DisplayName(int slot) { return "Player" + slot; }
        private bool IsCoopDown(int slot) { return false; }
        private void LogBoth(string message) { logs.Add(message); }
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer peer) { discardedConnections++; }
        private void BeginGunSoulWorldRecovery() { throw new NotSupportedException("This fixture has no Gun Soul recovery."); }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void ClearSuperhotClock() { }
        private void ClearGhosts() { }
        private void ClearRemotePlayers() { remotePlayers.Clear(); }
        private void ResetMidRunJoinState() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void DumpLinkLedger(Peer peer, string reason) { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static EtgMultiplayerPlugin Ready(byte ownSlot, float now, bool verbose = true)
        {
            Time.unscaledTime = now;
            GameManager.Instance = new GameManager();
            GameUIRoot.Instance = new GameUIRoot();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin
                { mySlot = ownSlot, fixtureClient = ownSlot != 0, hosting = ownSlot == 0, verboseLogs = verbose };
            for (int slot = 0; slot < 4; slot++)
            {
                plugin.playerVitals.Add(slot, new PlayerVitals());
                if (slot != ownSlot) plugin.remotePlayers.Add(slot, new object());
                plugin.peers.Add(new PeerHandle { id = slot }, new Peer { assignedSlot = slot });
            }
            plugin.PublishPingSnapshot(new ushort[] { PingUnknown, 60, 90, 120 }, now);
            return plugin;
        }

        private Dictionary<int, string> Draw()
        {
            GUI.labels.Clear();
            DrawTeamVitals();
            Dictionary<int, string> rows = new Dictionary<int, string>();
            foreach (GUI.LabelCall latency in GUI.labels)
            {
                if (!object.ReferenceEquals(latency.style, teamLatencyStyle)) continue;
                foreach (GUI.LabelCall name in GUI.labels)
                {
                    if (!object.ReferenceEquals(name.style, teamNameStyle) || name.rect.y != latency.rect.y) continue;
                    int slot = int.Parse(name.text.Substring(1, 1), CultureInfo.InvariantCulture) - 1;
                    rows.Add(slot, latency.text);
                }
            }
            return rows;
        }

        private void CheckLog(Dictionary<int, string> rows, int mask, string name)
        {
            string latest = logs.FindLast(delegate(string message) { return message.StartsWith("HUD-PING ", StringComparison.Ordinal); });
            Match match = Regex.Match(latest ?? "", @"^HUD-PING role=(host|client) s0=(\S+) s1=(\S+) s2=(\S+) s3=(\S+) visible=(\d+) own=(\d+) ");
            bool matches = match.Success && match.Groups[6].Value == mask.ToString(CultureInfo.InvariantCulture);
            for (int slot = 0; slot < 4 && matches; slot++)
            {
                string actual;
                matches &= match.Groups[slot + 2].Value == (rows.TryGetValue(slot, out actual) ? actual : "--");
            }
            Check(matches, name);
            Console.WriteLine("OBS " + (latest ?? "missing HUD-PING"));
        }

        private static bool AllUnknown(Dictionary<int, string> rows)
        {
            if (rows.Count != 4) return false;
            foreach (string text in rows.Values) if (text != "--") return false;
            return true;
        }

        public static int RunPingHudCases()
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Console.WriteLine("MODEL actual product method slices; GUI.Label arguments captured by style and row; native rendering/screenshots unverified; no WINDOW pairing.");
            EtgMultiplayerPlugin host = Ready(0, 100f);
            Dictionary<int, string> first = host.Draw();
            Check(first.Count == 4 && first[1] == "60ms", "gui/host-peer-60ms-actual-label");
            Check(first[0] == "--" && first[2] == "90ms" && first[3] == "120ms", "gui/host-unknown-and-other-peer-labels");
            Check(host.pingVisibleMask == 15, "visible/all-four-rows");
            host.CheckLog(first, 15, "log/initial-rows-match-gui");
            EtgMultiplayerPlugin quiet = Ready(0, 100f, false);
            Dictionary<int, string> quietRows = quiet.Draw();
            Check(quietRows.Count == 4 && quietRows[1] == "60ms" && quiet.logs.Count == 0,
                "log/quiet-hud-renders-the-table-without-detail");
            int logCount = host.logs.Count;
            bool reused = true;
            for (int draw = 0; draw < 20; draw++)
            {
                Time.unscaledTime += 0.01f;
                Dictionary<int, string> next = host.Draw();
                for (int slot = 0; slot < 4; slot++) reused &= object.ReferenceEquals(first[slot], next[slot]);
            }
            Check(reused, "cache/repeated-draws-pass-same-string-objects-to-gui");
            Check(host.logs.Count == logCount, "log/repeated-draws-respect-five-second-cadence");

            host.playerVitals.Remove(2);
            Time.unscaledTime = 105f;
            Dictionary<int, string> hidden = host.Draw();
            Check(hidden.Count == 3 && !hidden.ContainsKey(2) && host.pingVisibleMask == 11, "visible/missing-row-not-drawn-and-mask-cleared");
            Check(object.ReferenceEquals(first[2], host.pingRowText[2]), "cache/hidden-row-retains-reusable-text");
            host.CheckLog(hidden, 11, "log/hidden-row-has-no-stale-displayed-value");
            Time.unscaledTime = 106f;
            host.PublishPingSnapshot(new ushort[] { PingUnknown, 60, 180, 120 }, Time.unscaledTime);
            host.Draw();
            Check(object.ReferenceEquals(first[2], host.pingRowText[2]), "cache/hidden-row-not-refreshed-until-drawn");
            host.playerVitals.Add(2, new PlayerVitals());
            Time.unscaledTime = 110f;
            Dictionary<int, string> restored = host.Draw();
            Check(restored[2] == "180ms" && !object.ReferenceEquals(first[2], restored[2]) && host.pingVisibleMask == 15,
                "gui/reappearing-row-refreshes-from-latest-table");
            host.CheckLog(restored, 15, "log/reappearing-row-matches-refreshed-gui");

            Time.unscaledTime = 115f;
            GameManager.Instance.IsPaused = true;
            Dictionary<int, string> paused = host.Draw();
            Check(paused.Count == 0 && GUI.labels.Count == 0 && host.pingVisibleMask == 0, "visible/hidden-hud-clears-mask-before-early-return");
            host.LogPingRows();
            host.CheckLog(paused, 0, "log/hidden-hud-has-no-stale-displayed-values");
            GameManager.Instance.IsPaused = false;
            Dictionary<int, string> unpaused = host.Draw();
            Check(unpaused[2] == "180ms" && host.pingVisibleMask == 15, "gui/unhidden-hud-restores-current-values");

            EtgMultiplayerPlugin client = Ready(1, 200f);
            Dictionary<int, string> clientRows = client.Draw();
            Check(clientRows[1] == "60ms" && client.mySlot == 1, "gui/client-own-row-60ms");
            Check(clientRows[0] == "--", "gui/client-host-row-unknown");
            client.CheckLog(clientRows, 15, "log/client-own-row-matches-gui");
            Time.unscaledTime = 215f;
            Check(client.Draw()[1] == "60ms", "expiry/exactly-fifteen-seconds-still-known");
            Time.unscaledTime = 215.01f;
            Dictionary<int, string> stale = client.Draw();
            Check(AllUnknown(stale), "gui/over-fifteen-seconds-all-labels-unknown");
            Time.unscaledTime = 220f;
            client.Draw();
            client.CheckLog(stale, 15, "log/expired-rows-show-unknown");
            client.PublishPingSnapshot(new ushort[] { PingUnknown, 75, 90, 120 }, Time.unscaledTime);
            Check(client.Draw()[1] == "75ms", "gui/new-table-refreshes-expired-text");

            client.nextPingReportAt = 999f;
            client.ClearPingSnapshot();
            bool cleared = client.nextPingReportAt == 0f;
            for (int slot = 0; slot < 4; slot++) cleared &= client.reportedPingMs[slot] < 0f && client.reportedPingAt[slot] == 0f;
            Check(cleared && AllUnknown(client.Draw()), "clear/real-clear-snapshot-resets-table-age-deadline-and-gui");

            client = Ready(1, 300f);
            client.Draw();
            client.nextPingReportAt = 999f;
            client.pendingDrillRoomEvents.Add(1);
            client.pendingEnemyHits.Add(1);
            PeerHandle hostHandle = new PeerHandle { id = 0 };
            client.DropConnection(hostHandle, client.peers[hostHandle], "expired");
            cleared = client.nextPingReportAt == 0f;
            for (int slot = 0; slot < 4; slot++) cleared &= client.reportedPingMs[slot] < 0f && client.reportedPingAt[slot] == 0f;
            Check(cleared, "drop/real-drop-connection-clears-ping-table-and-age");
            Check(client.discardedConnections == 1 && client.mySlot == 0 && client.link == LinkState.Connecting &&
                client.linkError == "Host timed out; reconnecting." && !client.hasRosterRevision &&
                client.remotePlayers.Count == 0 && client.pendingEnemyHits.Count == 0 && client.pendingDrillRoomEvents.Count == 0,
                "drop/client-disconnect-branch-executed");
            Dictionary<int, string> dropped = client.Draw();
            Check(AllUnknown(dropped), "gui/drop-connection-invalidates-previous-visible-values");
            Time.unscaledTime = 305f;
            client.Draw();
            client.CheckLog(dropped, 15, "log/drop-connection-has-no-old-row-values");

            Console.WriteLine("PING-HUD " + (failures == 0 ? "PASS" : "FAIL") + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class PingHudProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunPingHudCases(); }
    }
}
