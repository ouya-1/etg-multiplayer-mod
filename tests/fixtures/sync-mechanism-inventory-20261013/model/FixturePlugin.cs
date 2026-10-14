// 合成模型 FixturePlugin：不是产品源码，只为 tools/inventory_sync_mechanisms.ps1 的
// 正负控提供可解释输入。每个刻意构造的形态都在 tests/test_inventory_sync_mechanisms.ps1
// 里有对应断言，名称与注释一一对应。
namespace EtgMultiplayer
{
    public partial class FixturePlugin
    {
        // [control:wire-literal] 正常字面量消息
        public const byte MsgFixtureAlpha = 0x40;
        // [control:wire-alias-resolved] 跨类别名，目标字面量唯一 → 应解析出 0x41
        public const byte MsgFixtureBeta = FixtureWire.MsgFixtureBeta;
        // [control:wire-declared-only] 有声明但没有 handler/validator case
        public const byte MsgFixtureGamma = 0x42;
        // [control:wire-validator-only] 只有形状校验 case，没有 handler
        public const byte MsgFixtureDelta = 0x43;
        // [control:wire-alias-ambiguous] 目标叶名有 0x40/0x99 两个字面量 → 必须保持 unresolved
        public const byte MsgFixtureAmbiguous = FixtureWire.MsgFixtureAlpha;
        // [control:profile] 主动道具 profile 常量族（只算声明，不算实现）
        public const byte ActiveProfileFixtureItem = 0x01;

        // [control:hook-has-callsite] 有调用点的 hook 安装器
        public void InstallFixtureHooks()
        {
        }

        // [control:hook-missing-callsite] 没有任何调用点
        public void InstallUnusedHooks()
        {
        }

        public void WireFixtureHooks()
        {
            InstallFixtureHooks();
        }

        // [control:wire-scope-local] 非限定 case；MsgFixtureAlpha 在 FixturePlugin(0x40) 与
        // FixtureWire(0x99) 都声明，本类自己声明 → 必须归到 FixturePlugin，不得算 FixtureWire
        public void HandleFixturePacket(byte[] data)
        {
            switch (data[4])
            {
                case MsgFixtureAlpha: return;
                case MsgFixtureBeta: return;
                case FixtureWire.MsgFixtureAlpha: return;
            }
        }

        // [control:wire-validator-only] 形状校验器路径
        public bool ValidateFixtureShape(byte[] data)
        {
            switch (data[4])
            {
                case MsgFixtureDelta: return true;
            }

            return false;
        }

        // [control:register-missing-use] 拥有者/资源适配注册声明，但无人调用
        public static void RegisterFixtureAdapters()
        {
        }
    }
}
