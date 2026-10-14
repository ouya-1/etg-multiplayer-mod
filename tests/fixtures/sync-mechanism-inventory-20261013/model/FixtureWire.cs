// 合成模型 FixtureWire：与 FixturePlugin 刻意重名/异值，用来验证
// “同名常量只能按声明类型限定作用域”的判定。
namespace EtgMultiplayer
{
    public static class FixtureWire
    {
        // 与 FixturePlugin.MsgFixtureAlpha(0x40) 同名异值
        public const byte MsgFixtureAlpha = 0x99;
        // 唯一字面量：供 FixturePlugin.MsgFixtureBeta 的别名解析
        public const byte MsgFixtureBeta = 0x41;
    }
}
