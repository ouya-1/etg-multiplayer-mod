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

        internal static bool IsBreakablePacket(byte[] packet)
        {
            return packet != null && packet.Length > 25 && packet[25] >= 1 && packet[25] <= 3;
        }

        internal static bool IsForcedMajorBreak(bool forceDamageOverride, float damage)
        {
            return forceDamageOverride && damage >= 100000f;
        }

        internal static bool IsIdempotentBreakRequest(byte[] packet, int packetSize, byte damagedStatus,
            byte minorKind, byte majorKind, byte objectKind)
        {
            if (packet == null || packet.Length != packetSize || packet[24] != damagedStatus) return false;
            byte kind = packet[25];
            if (kind == minorKind || kind == objectKind) return true;
            if (kind == majorKind)
                return IsForcedMajorBreak((packet[27] & 4) != 0, System.BitConverter.ToSingle(packet, 28));
            return false;
        }
    }
}
