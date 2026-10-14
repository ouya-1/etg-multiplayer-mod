// 合成夹具原生程序集：由 tests/test_inventory_sync_mechanisms.ps1 用 csc 私有编译成
// Assembly-CSharp.dll（仅元数据用途，绝不部署、不执行）。工具用 Cecil 只读元数据做绑定判定。
namespace EtgMultiplayer
{
    public class FixtureNativeBase
    {
        // [control:native-inherited] 只存在于基类
        public void BaseOnlyMethod()
        {
        }
    }

    public class FixtureNativeDerived : FixtureNativeBase
    {
    }

    public static class FixtureNative
    {
        // [control:native-bound] 存在的精确目标
        public static void BoundMethod()
        {
        }

        // [control:native-overload-arity] 重载：绑定必须按 arity 选中
        public static void OverloadedMethod()
        {
        }

        public static void OverloadedMethod(int value)
        {
        }

        // [control:instance-receiver] 注册目标
        public static void RegisterThing()
        {
        }
    }
}

namespace Example
{
    // [control:native-cross-assembly] 本类型在第二个夹具程序集里也有同全名定义
    public static class Cross
    {
        public static void Alpha()
        {
        }
    }

    public static class Native
    {
        // [control:native-case-exact] 精确大小写正控目标（主审 0B 探针用的 Hit(System.Int32)）
        public static void Hit(int value)
        {
        }

        // [control:native-ambiguous-overloads] 同 arity、不同类型参数：
        // 调用点没有显式 Type[] 时必须 AMBIGUOUS_OVERLOADS，绝不许挑第一个
        public static void Ambiguous(int value)
        {
        }

        public static void Ambiguous(string value)
        {
        }

        // [control:native-exact-type-array] 同 arity 不同类型参数，靠字面量 Type[] 精确命中
        public static void Exact(int first, string second)
        {
        }

        public static void Exact(string first, int second)
        {
        }

        // [control:native-empty-types] Type.EmptyTypes 只能命中 0 参数重载
        public static void Nada()
        {
        }

        public static void Nada(int value)
        {
        }

        // [control:native-empty-types-mismatch] 只有 1 个参数的重载 → Type.EmptyTypes 必须不匹配
        public static void OnlyInt(int value)
        {
        }

        // [control:native-generic] 泛型方法：调用点没有类型实参信息 → UNKNOWN
        public static void Generic<T>(int value)
        {
        }

        // [control:type-array-unknown-size] new Type[1] / new Type[Length()] 的长度不是可静态证明的空签名：
        // 同名重载同时存在 0 参和 1 参，猜 0 参数会误绑到 0 参重载 → 必须 UNKNOWN。
        public static void ShapeUnknownSize()
        {
        }

        public static void ShapeUnknownSize(int value)
        {
        }

        // [control:type-array-zero] new Type[0] 才是显式空签名（合法正控，允许绑 0 参重载）
        public static void ShapeZeroSize()
        {
        }

        public static void ShapeZeroSize(int value)
        {
        }
    }

    public class HideBase
    {
        // [control:native-hiding] 基类与派生类都声明 Hidden → AMBIGUOUS_HIDING
        public void Hidden()
        {
        }
    }

    public class Wilson : HideBase
    {
        public new void Hidden()
        {
        }
    }

    // [control:cross-assembly-base] 基类 ChainRoot 只在第二个（参考）程序集里：
    // 继承方法必须跨程序集解析成功，而不是"同 MVID 才算数"。
    public class ChainDerived : ChainRoot
    {
        // [control:base-chain-complete] 本类型与整条链（ChainDerived → ChainRoot → System.Object 垫片）
        // 都在已供给元数据内，因此对不存在的方法**可以**断言 NOT_FOUND_IN_METADATA。
    }
}
