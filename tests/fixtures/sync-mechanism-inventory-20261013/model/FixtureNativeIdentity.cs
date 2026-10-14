// 合成模型 FixtureNativeIdentity：I10 精确身份/歧义负控的调用点。
// 目标类型来自运行期私有编译的两个夹具原生程序集（native/FixtureNative*.cs），
// 本文件只做 Roslyn 语法解析，不需要真正可编译。
namespace EtgMultiplayer
{
    public partial class FixturePlugin
    {
        // [control:native-identity-installer] 下面所有 patch 都属于这个安装器
        public void InstallFixtureIdentityHooks()
        {
            // [control:native-ambiguous-overloads] 同 arity 不同类型，无显式 Type[] → AMBIGUOUS_OVERLOADS
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Ambiguous"), null, null);

            // [control:native-exact-type-array] 字面量 Type[] → 精确命中 Exact(int, string)
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Exact", new[] { typeof(int), typeof(string) }), null, null);

            // [control:native-empty-types] Type.EmptyTypes → 精确命中 Nada()
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Nada", Type.EmptyTypes), null, null);

            // [control:native-empty-types-mismatch] Type.EmptyTypes 但只有 1 参重载 → NOT_FOUND_IN_METADATA
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "OnlyInt", Type.EmptyTypes), null, null);

            // [control:native-generic] 泛型方法且无类型实参 → UNKNOWN
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Generic"), null, null);

            // [control:native-hiding] 派生与基类都声明 Hidden → AMBIGUOUS_HIDING
            harmony.Patch(AccessTools.Method(typeof(Example.Wilson), "Hidden"), null, null);

            // [control:native-wrong-namespace] 完全限定名不存在：绝不许按叶子名回退到 Example.Native
            harmony.Patch(AccessTools.Method(typeof(WrongNamespace.Native), "Ambiguous"), null, null);

            // [control:native-cross-assembly] 同全名类型存在于两个程序集 → AMBIGUOUS_TYPE
            harmony.Patch(AccessTools.Method(typeof(Example.Cross), "Alpha"), null, null);

            // [control:native-reference-assembly-identity] 只在第二个程序集里存在的类型：
            // 必须 BOUND_NATIVE 且报出引用程序集自己的 SHA256/MVID
            harmony.Patch(AccessTools.Method(typeof(Example.SecondOnly), "Beta", Type.EmptyTypes), null, null);

            // [control:native-case-exact] 精确大小写正控：类型/方法/参数类型都对 → BOUND_NATIVE
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Hit", new[] { typeof(int) }), null, null);

            // [control:native-case-wrong-type] 类型大小写错（example.Native）→ 绝不绑到 Example.Native
            harmony.Patch(AccessTools.Method(typeof(example.Native), "Hit", new[] { typeof(int) }), null, null);

            // [control:native-case-wrong-method] 方法大小写错（hit）→ 绝不绑到 Hit
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "hit", new[] { typeof(int) }), null, null);

            // [control:native-case-wrong-parameter] 参数类型大小写错（system.int32）→ 绝不绑到 System.Int32
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "Hit", new[] { typeof(system.int32) }), null, null);

            // [control:cross-assembly-base] 基类只在参考程序集里：继承方法必须跨程序集解析成功
            harmony.Patch(AccessTools.Method(typeof(Example.ChainDerived), "ChainOnly"), null, null);

            // [control:base-chain-complete] 全链都在已供给元数据内 → 对不存在的方法可以断言 NOT_FOUND_IN_METADATA
            harmony.Patch(AccessTools.Method(typeof(Example.ChainDerived), "AbsentEverywhere"), null, null);

            // [control:native-scope-wrong-assembly] BaseType.Scope 指向 Correct.Library：
            // 只供给 Wrong.Library（同全名 Example.Base）时必须 UNKNOWN，绝不许拿它顶替；
            // 供给 Correct.Library 时必须 BOUND_NATIVE_INHERITED 且身份=Correct.Library。
            harmony.Patch(AccessTools.Method(typeof(Example.Derived), "Hit", Type.EmptyTypes), null, null);

            // [control:native-scope-incomplete-overload] 本层同名但签名不匹配 + base 链不完整 → UNKNOWN
            harmony.Patch(AccessTools.Method(typeof(Example.Partial), "Overloaded", new[] { typeof(string) }), null, null);

            // [control:native-scope-self-name] 同名 self-base 指向未供给程序集：
            // 绝不许当成"类型系统根"而断言缺失 → UNKNOWN
            harmony.Patch(AccessTools.Method(typeof(Example.SelfRef), "Hit", Type.EmptyTypes), null, null);

            // [control:type-array-unknown-size] new Type[1] 无 initializer：长度非 0 不是空签名 → UNKNOWN，
            // 绝不许猜成 0 参数去绑 0 参重载（主审 I12 原文探针 #1）
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "ShapeUnknownSize", new Type[1]), null, null);

            // 动态长度 new Type[Length()] 同样不可静态确定 → UNKNOWN
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "ShapeUnknownSize", new Type[Length()]), null, null);

            // [control:type-array-zero] new Type[0] 是显式空签名（合法正控）→ 允许绑 0 参重载
            harmony.Patch(AccessTools.Method(typeof(Example.Native), "ShapeZeroSize", new Type[0]), null, null);

            // [control:not-access-tools-api] 不是已知 API：带前缀 / 大小写不同 / 别名未证
            // 都必须保持 UNKNOWN，绝不许当成 AccessTools.Method 去精确绑定（主审 I12 原文探针 #2）
            harmony.Patch(NotAccessTools.Method(typeof(Example.Native), "Nada", Type.EmptyTypes), null, null);
            harmony.Patch(accesstools.method(typeof(Example.Native), "Nada", Type.EmptyTypes), null, null);
            harmony.Patch(SomeHelper.AccessTools.Method(typeof(Example.Native), "Nada", Type.EmptyTypes), null, null);
        }
    }
}
