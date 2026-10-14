// 合成夹具原生程序集 #2（I10/I11/I12）：与主夹具同命名空间下再声明一个 Example.Cross，
// 用来证明"跨程序集同全名"必须标 AMBIGUOUS_TYPE，而不是悄悄挑第一个程序集。
// I11 追加：跨程序集基类 Example.ChainRoot（主程序集里的派生类要继承它）。
// I12 移除：原先的 System.Object 元数据垫片 —— 主审指出不得用夹具假根冒充"真实 BCL 链已走完"；
//           现在夹具程序集引用真实 mscorlib（只读元数据参与解析），根以 BaseType 为空为准。
namespace Example
{
    public static class Cross
    {
        public static void Beta()
        {
        }
    }

    // [control:native-reference-assembly-identity] 只存在于第二个程序集：
    // 绑定必须报出"引用程序集"自己的 SHA256/MVID，不能沿用主程序集身份。
    public static class SecondOnly
    {
        public static void Beta()
        {
        }
    }

    // [control:cross-assembly-base] 主程序集里的 ChainDerived 继承本类型：
    // 继承方法必须在**已供给的参考程序集**里被找到，而不是因为 MVID 不同就报缺失。
    public class ChainRoot
    {
        public void ChainOnly()
        {
        }
    }
}
