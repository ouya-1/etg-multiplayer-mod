using System;

namespace EtgMultiplayer
{
    // Legacy 只借用 Utils；缺桥、缺可选导出或 SDK 拒绝均不改变 Legacy/UDP 的可用性。
    internal sealed class SteamRelayWarmup
    {
        private bool attempted;

        internal void RequestOnce(string bridgePath, string trustedRoot, Action<string> log)
        {
            if (attempted) return;
            attempted = true;
            try
            {
                SteamSocketsNative native;
                SteamSocketsNativeFailure failure;
                string error;
                if (!SteamSocketsNative.TryLoad(bridgePath, trustedRoot, out native, out failure, out error))
                {
                    log("Steam relay warm-up skipped: " + failure);
                    return;
                }
                using (native)
                {
                    int result = native.WarmRelayAccess();
                    log(result == (int)EgmNetResult.EGMT_OK ? "Steam relay warm-up requested (Legacy)."
                        : "Steam relay warm-up skipped: " + SteamSocketsNative.DescribeResult(result));
                }
            }
            catch (Exception error) { log("Steam relay warm-up skipped: " + error.Message); }
        }
    }
}
