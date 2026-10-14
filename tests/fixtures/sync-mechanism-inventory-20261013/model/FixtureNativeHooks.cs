// 合成模型 FixtureNativeHooks：原生绑定、继承、重载、接收者分类与动态入口的正负控。
// 目标类型来自运行期私有编译的 native/FixtureNative.cs。
namespace EtgMultiplayer
{
    public partial class FixturePlugin
    {
        // [control:native-bound] 精确类型 + 方法 + 元数据身份
        public void InstallFixtureNativeHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNative), "BoundMethod"), null, null);
        }

        // [control:native-inherited] 方法只存在于基类 → BOUND_NATIVE_INHERITED 且记录 declaringType
        public void InstallFixtureInheritedHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNativeDerived), "BaseOnlyMethod"), null, null);
        }

        // [control:native-overload-arity] 按 arity 选中重载 (int)
        public void InstallFixtureOverloadHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNative), "OverloadedMethod", new[] { typeof(int) }), null, null);
        }

        // [control:native-arity-mismatch] 名字存在但 arity 不匹配 → NOT_FOUND_IN_METADATA（带原因）
        public void InstallFixtureArityHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNative), "OverloadedMethod", new[] { typeof(int), typeof(int) }), null, null);
        }

        // [control:native-absent] 目标方法根本不在夹具原生程序集
        public void InstallFixtureAbsentHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNative), "AbsentMethodFromFixtureAssembly"), null, null);
        }

        // [control:native-dynamic] 目标名不是字面量 → UNKNOWN
        public void InstallFixtureDynamicHooks()
        {
            harmony.Patch(AccessTools.Method(typeof(FixtureNative), DynamicTargetName), null, null);
        }

        // [control:instance-receiver] 大写接收者 Instance 是静态实例属性，不是原生类型：
        // 只能记 ownercall + UNKNOWN，绝不能当 hooktarget 去查元数据
        public void WireFixtureInstanceRegistrations()
        {
            Instance.RegisterDeathSummaryPage();
        }

        // [control:lowercase-receiver] 小写接收者 = 实例/拥有者适配注册
        public void WireFixtureOwnerRegistrations()
        {
            fixtureProcessor.RegisterEffect();
        }

        // [control:disabled-by-design] 下面的注释让安装器判定为设计停用
        // try { InstallFixtureDisabledHooks(); } catch { }
        public void InstallFixtureDisabledHooks()
        {
        }
    }
}
