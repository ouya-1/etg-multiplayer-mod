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

        private UdpConnectTarget(string text, string host, int port, IPAddress address)
        {
            Text = text;
            this.host = host;
            this.port = port;
            if (address != null) Endpoint = new IPEndPoint(address, port);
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
            else if (IPAddress.TryParse(host, out address))
            {
                if (address.AddressFamily != AddressFamily.InterNetwork) return null;
            }
            // Uri.CheckHostName accepts labels ending in a hyphen, including incomplete names like 123-.
            else if (host.Length > 254 || host.EndsWith("-", StringComparison.Ordinal) || host.Contains("-.")
                || Uri.CheckHostName(host) != UriHostNameType.Dns) return null;
            return new UdpConnectTarget(value, host, port, address);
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
                    if (address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        Endpoint = new IPEndPoint(address, port);
                        break;
                    }
            }
            catch (SocketException) { }
        }
    }
}
