using System;

namespace EtgMultiplayer
{
    // #282: 楼层/入场就绪判定抽成纯布尔谓词，不引用 Unity 或 Assembly-CSharp 类型，
    // 离线夹具（tests/ReadinessPolicyTests.cs）可以直接编译、逐输入穷举。
    // 参数顺序即语义顺序：allInput -> foyerOnly -> isFoyer -> loading -> downedByUs。
    internal static class ReadinessPolicy
    {
        internal static bool InputReady(bool allInput, bool foyerOnly, bool isFoyer, bool loading, bool downedByUs)
        {
            if (allInput) return true;
            if (foyerOnly) return isFoyer;
            return downedByUs && !loading;   // 仅剩“我们自己倒地”这一已知未就绪原因时按意图放行
        }
    }
}
