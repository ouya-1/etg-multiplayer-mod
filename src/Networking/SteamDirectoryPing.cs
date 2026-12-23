using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal sealed class SteamDirectoryPing
    {
        // SDK v1.65: k_cchMaxSteamNetworkingPingLocationString includes the NUL.
        private const int Capacity = 1024;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetMarker([Out] byte[] marker, int capacity);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EstimatePing(byte[] local, byte[] remote);

        private bool attempted;
        private SteamSocketsNative native;
        private GetMarker getMarker;
        private EstimatePing estimatePing;

        private void Bind(string trustedRoot)
        {
            if (attempted || string.IsNullOrEmpty(trustedRoot)) return;
            attempted = true;
            SteamSocketsNativeFailure failure;
            string error;
            if (!SteamSocketsNative.TryLoad(Path.Combine(trustedRoot, SteamSocketsNative.ModuleFileName), trustedRoot,
                out native, out failure, out error)) return;
            getMarker = native.OptionalExport<GetMarker>("EgmNet_GetLocalPingMarker");
            estimatePing = native.OptionalExport<EstimatePing>("EgmNet_EstimateDirectoryPing");
        }

        internal string LocalMarker(string trustedRoot)
        {
            Bind(trustedRoot);
            if (getMarker == null) return string.Empty;
            byte[] buffer = new byte[Capacity];
            int length = getMarker(buffer, buffer.Length);
            return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : string.Empty;
        }

        // The Steam lobby metadata boundary: never marshal an embedded NUL as a valid
        // prefix, truncate a marker, or inspect the SDK's evolving string syntax.
        private static byte[] EncodeMarker(string marker)
        {
            if (string.IsNullOrEmpty(marker) || marker.Length >= Capacity || marker.IndexOf('\0') >= 0) return null;
            int bytes = Encoding.UTF8.GetByteCount(marker);
            if (bytes >= Capacity) return null;
            byte[] result = new byte[bytes + 1];
            Encoding.UTF8.GetBytes(marker, 0, marker.Length, result, 0);
            return result;
        }

        internal int Estimate(string localMarker, string remoteMarker, string trustedRoot)
        {
            Bind(trustedRoot);
            if (estimatePing == null) return -1;
            byte[] local = EncodeMarker(localMarker), remote = EncodeMarker(remoteMarker);
            return local == null || remote == null ? -1 : estimatePing(local, remote);
        }

        internal void Dispose()
        {
            getMarker = null;
            estimatePing = null;
            if (native != null) native.Dispose();
            native = null;
            attempted = false;
        }
    }
}
