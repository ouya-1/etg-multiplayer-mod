// 合成模型 FixtureShared：跨类同名异值 + 第三个类里的非限定 case。
// [control:wire-cross-class-case] FixtureSharedUser 既没有声明 MsgFixtureShared，
// 也没有 using static，因此它的 case 绝不能算到 FixtureSharedA 或 FixtureSharedB 头上：
// 必须记成 CASE_UNRESOLVED（作用域无法离线判定）。
namespace EtgMultiplayer
{
    public static class FixtureSharedA
    {
        public const byte MsgFixtureShared = 0x50;
    }

    public static class FixtureSharedB
    {
        public const byte MsgFixtureShared = 0x51;
    }

    public static class FixtureSharedUser
    {
        public void HandleSharedPacket(byte[] data)
        {
            switch (data[4])
            {
                case MsgFixtureShared: return;
            }
        }
    }
}
