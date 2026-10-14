// I12 scope 专用合成模型（不是产品源码）：只提供 base 链 scope 精确绑定的三个调用点。
// 与主夹具分开，是为了让 scope 场景的"已供给程序集"变化不会牵动主夹具的身份断言。
// 只做 Roslyn 语法解析，不需要真正可编译。
namespace EtgMultiplayer
{
    public partial class FixturePlugin
    {
        // [control:native-scope-installer] 三个目标都属于"基类在外部程序集"的形态
        public void InstallFixtureScopeHooks()
        {
            // Example.Derived : Correct.Library 的 Example.Base（Wrong.Library 里有同全名类型）
            harmony.Patch(AccessTools.Method(typeof(Example.Derived), "Hit", Type.EmptyTypes), null, null);

            // Example.Partial : Hidden.Library 的 Example.HiddenBase；本层同名但签名不匹配
            harmony.Patch(AccessTools.Method(typeof(Example.Partial), "Overloaded", new[] { typeof(string) }), null, null);

            // Cecil 构造的同名 self-base（scope 指向未供给的 Missing.Library）
            harmony.Patch(AccessTools.Method(typeof(Example.SelfRef), "Hit", Type.EmptyTypes), null, null);
        }

        // 调用点（让 InstallFixtureScopeHooks 是 HAS_CALLSITE 而不是 MISSING_CALLSITE）
        public void BootstrapScopeHooks()
        {
            InstallFixtureScopeHooks();
        }
    }
}
