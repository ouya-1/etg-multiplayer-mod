namespace EtgMultiplayer
{
    // Pure environment protocol decisions. The plugin owns clocks, queues, and wire constants.
    internal static class EnvironmentRefactorRules
    {
        internal static int ClassifyRequest(float now, float firstSentAt, float nextRetryAt,
            float totalTimeout, int wait, int resend, int expire)
        {
            // A retry must never extend the original request's lifetime.
            if (now - firstSentAt >= totalTimeout) return expire;
            return now >= nextRetryAt ? resend : wait;
        }

        internal static long TerminalStamp(byte kind, byte status, uint revision)
        {
            return ((long)revision << 16) | ((long)kind << 8) | status;
        }

        internal static bool IsReceiptTerminal(byte kind, byte status, ulong brokenKinds,
            ulong chestStatuses, byte chestKind, byte trapKind, byte brokenStatus, byte triggeredStatus)
        {
            return (status == brokenStatus && kind < 64 && (brokenKinds & (1UL << kind)) != 0UL)
                || (kind == chestKind && status < 64 && (chestStatuses & (1UL << status)) != 0UL)
                || (kind == trapKind && status == triggeredStatus);
        }
    }
}
