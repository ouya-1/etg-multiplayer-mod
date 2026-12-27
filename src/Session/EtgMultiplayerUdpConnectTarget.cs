using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace EtgMultiplayer
{
    internal sealed class UdpConnectTarget
    {
        internal readonly string Text;
        private readonly string host;
        private readonly int port;
        internal IPEndPoint Endpoint { get; private set; }

        // HandleFor 保留传入的端点。分享用提交时的原文，传输和恢复仍按 IPv4 与端口识别对端。
        private sealed class DirectEndpoint : IPEndPoint
        {
            internal readonly string ShareText;

            internal DirectEndpoint(IPAddress address, int port, string text) : base(address, port)
            {
                ShareText = text.IndexOf(':') >= 0 ? text : text + ":" + port;
            }
        }

        internal static string ShareAddress(IPEndPoint endpoint)
        {
            if (endpoint == null) return "";
            var direct = endpoint as DirectEndpoint;
            return direct == null ? endpoint.ToString() : direct.ShareText;
        }

        private UdpConnectTarget(string text, string host, int port, IPAddress address)
        {
            Text = text;
            this.host = host;
            this.port = port;
            if (address != null) Endpoint = new DirectEndpoint(address, port, Text);
        }

        internal static UdpConnectTarget Parse(string text, int defaultPort)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string value = text.Trim();
            string host = value;
            int port = defaultPort;
            int colon = value.IndexOf(':');
            if (colon >= 0)
            {
                host = value.Substring(0, colon);
                string tail = value.Substring(colon + 1);
                if (tail.Length > 5 || !int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out port))
                    return null;
            }
            if (host.Length == 0 || port <= 0 || port > 65535) return null;
            bool hasLetter = false;
            foreach (char character in host)
                if (char.IsLetter(character)) { hasLetter = true; break; }
            IPAddress address;
            if (!hasLetter && host.IndexOf('-') < 0)
            {
                // IPAddress.TryParse expands short addresses and reads padded octets as octal.
                string[] parts = host.Split('.');
                if (parts.Length != 4) return null;
                byte[] octets = new byte[4];
                for (int i = 0; i < parts.Length; i++)
                    if (!byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out octets[i]))
                        return null;
                address = new IPAddress(octets);
            }
            else
            {
                // Legacy literals such as 0xC0.168.001.010 also turn the last octet into octal.
                if (IPAddress.TryParse(host, out address)) return null;
                // Uri.CheckHostName accepts labels ending in a hyphen, including incomplete names like 123-.
                if (host.Length > 254 || host.EndsWith("-", StringComparison.Ordinal) || host.Contains("-.")
                    || Uri.CheckHostName(host) != UriHostNameType.Dns) return null;
            }
            if (address != null && !IsPeerAddress(address)) return null;
            return new UdpConnectTarget(value, host, port, address);
        }

        private static bool IsPeerAddress(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any)
                || address.Equals(IPAddress.Broadcast)) return false;
            // A reply comes from an individual host, never the multicast group (224.0.0.0/4).
            byte firstOctet = address.GetAddressBytes()[0];
            return firstOctet < 224 || firstOctet > 239;
        }

        internal IAsyncResult BeginLookup()
        {
            return Dns.BeginGetHostAddresses(host, null, null);
        }

        internal void FinishLookup(IAsyncResult lookup)
        {
            try
            {
                foreach (IPAddress address in Dns.EndGetHostAddresses(lookup))
                    if (IsPeerAddress(address))
                    {
                        Endpoint = new DirectEndpoint(address, port, Text);
                        break;
                    }
            }
            catch (SocketException) { }
        }
    }
}
