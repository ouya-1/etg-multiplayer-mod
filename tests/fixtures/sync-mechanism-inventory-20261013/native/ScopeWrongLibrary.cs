// I12 夹具：与 Correct.Library **同全名**类型、但程序集身份不同的"错误"程序集（Wrong.Library）。
// 用来证明：只供给本程序集时，Example.Derived 的 base 链必须因"scope 指向 Correct.Library 未供给"而 UNKNOWN，
// 绝不许用本程序集的同名 Example.Base 顶替（主审 I11 原文反例）。
// 只用于离线 Cecil 元数据判定，不部署、不执行。
using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]

namespace Example
{
    public class Base
    {
        public void Hit()
        {
        }
    }
}
