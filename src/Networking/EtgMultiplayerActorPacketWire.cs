namespace EtgMultiplayer
{
    internal static class ActorPacketWire
    {
        internal const byte MsgEnemyRemove = 0x11;
        internal const byte DeathFlagsSilentRetire = 0x04;
        internal const byte DeathFlagsDisplacerImage = 0x08;
        internal const byte MsgEnemySpawn = 0x13;
        internal const byte MsgEnemyRequest = 0x14;
        internal const byte MsgBossState = 0x70;
        internal const int BossRecordSize = 104;
        internal const byte MsgBossAssembly = 0x75;
        internal const byte MsgBossAssemblyAck = 0x76;
        internal const int BossAssemblyPacketSize = 128;
    }
}
