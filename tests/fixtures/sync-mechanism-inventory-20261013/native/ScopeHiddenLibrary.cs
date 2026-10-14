// I12 夹具：base 链"不完整"用的隐藏程序集（Hidden.Library）。
// Example.Partial 继承本程序集的 Example.HiddenBase；工具**不会**被供给本程序集，
// 因此 Partial 的 base 链必须判为不完整 —— 配合"本层同名但签名不匹配"的负控，
// 结果必须是 UNKNOWN，绝不许因为本层没匹配就断言全链缺失（主审 I11 静态复查）。
// 只用于离线 Cecil 元数据判定，不部署、不执行。
using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]

namespace Example
{
    public class HiddenBase
    {
        // [control:native-scope-incomplete-overload] 深层匹配重载：只有链走完才允许断言"不存在"
        public void Overloaded(string value)
        {
        }
    }
}
