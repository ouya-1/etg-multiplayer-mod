// I12 夹具：base 链 scope 精确绑定的"正确"程序集（Correct.Library, Version=1.0.0.0）。
// 主审 I11 反例：Wrong.Library 里有同全名 Example.Base，若只按 FullName 跳转就会拿错的顶替。
// 只用于离线 Cecil 元数据判定，不部署、不执行。
using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]

namespace Example
{
    // [control:native-scope-correct-base] 继承正控目标：Example.Derived 的 BaseType.Scope 指向本程序集，
    // 绑定必须报出**本程序集**的 SHA256/MVID。
    public class Base
    {
        public void Hit()
        {
        }
    }
}
