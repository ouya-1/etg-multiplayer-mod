using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace UnityEngine
{
    public sealed class GUIStyle { }
    public sealed class GUISkin { public GUIStyle button = new GUIStyle(); }
    public static class GUI { public static GUISkin skin = new GUISkin(); }
    public sealed class GUILayoutOption { }
    public static class GUILayout
    {
        public static bool click;
        public static int buttonCalls;
        public static GUILayoutOption Height(float value) { return new GUILayoutOption(); }
        public static bool Button(string label, GUIStyle style, params GUILayoutOption[] options)
        { buttonCalls++; return click; }
        public static bool Button(string label, params GUILayoutOption[] options)
        { buttonCalls++; return click; }
    }
}
namespace EtgMultiplayer
{
    internal static class UiTheme { public static GUIStyle PanelDangerButton; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PortSetting { public int Value = 7777; }
        private sealed class StatusLabel { public string Text = "original status"; }
        private sealed class UdpAdapter
        {
            public bool invalidHandle;
            public readonly List<IPEndPoint> requests = new List<IPEndPoint>();
            public PeerHandle HandleFor(IPEndPoint target)
            {
                requests.Add(target);
                return new PeerHandle { value = invalidHandle ? 0 : target.Port };
            }
        }
        private readonly PortSetting cfgRemotePort = new PortSetting();
        private readonly StatusLabel networkMenuStatus = new StatusLabel();
        private UdpAdapter udpTransport = new UdpAdapter();
        private object activeTransport;
        private bool recoveryRuntimeEnabled = true, steamBridgeInstalled = true, panelOpen = true;
        private bool reopenNetworkMenuAfterLeave;
        private object networkMenu = new object();
        private string ipField = "original address", steamNotice = "old notice";
        private float steamNoticeUntil = 90f;
        private int persistCalls, dumpCalls;
        private static string ConnectionText(PeerHandle handle) { return handle.ToString(); }
        private static string TransportName(TransportKind kind) { return kind.ToString(); }
        private void PersistClientRecovery() { persistCalls++; events.Add("persist"); }
        private void DumpFrameSeries() { dumpCalls++; }
    }
}
