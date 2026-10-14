// I12 夹具：派生程序集（ScopeDerived.dll）。两个类型的 BaseType.Scope 都指向**外部程序集**：
//   Example.Derived : Example.Base      → scope = Correct.Library, Version=1.0.0.0
//   Example.Partial : Example.HiddenBase → scope = Hidden.Library, Version=1.0.0.0（工具不给它）
// 编译时同时引用 Correct.Library / Wrong.Library / Hidden.Library；
// 判定时只按真实 scope 供给，禁止按类型名在所有已供给程序集里兜底挑选。
// 只用于离线 Cecil 元数据判定，不部署、不执行。
using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]

namespace Example
{
    // [control:native-scope-wrong-assembly] 只供给 Wrong.Library 时必须是 UNKNOWN；
    // 供给 Correct.Library（无论是否同时供给 Wrong.Library）时必须 BOUND_NATIVE_INHERITED 且身份指向 Correct.Library。
    public class Derived : Base
    {
    }

    // [control:native-scope-incomplete-overload] 本层声明 Overloaded(int)，
    // 调用点用 Overloaded(string)；基类 HiddenBase 不在已供给元数据里 → 必须 UNKNOWN。
    public class Partial : HiddenBase
    {
        public void Overloaded(int value)
        {
        }
    }
}
