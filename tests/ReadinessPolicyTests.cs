using System;
using System.IO;
using System.Text;

// #282 F3：ReadinessPolicy 的离线穷举用例。纯 CLR（csc -langversion:5 + System.dll/System.Core.dll），
// 不引用 UnityEngine/Assembly-CSharp；C9 以真实产品源码文本做契约断言（不是复制算法）。
internal static class ReadinessPolicyTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string id, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + id + " " + label);
    }

    private static bool Ready(bool allInput, bool foyerOnly, bool isFoyer, bool loading, bool downedByUs)
    {
        return EtgMultiplayer.ReadinessPolicy.InputReady(allInput, foyerOnly, isFoyer, loading, downedByUs);
    }

    // C8 mutant：C2 输入的精确副本删掉 fallback。它必须与产品谓词不一致，否则夹具无法把
    // “我们自己的倒地放行”与“一律不放行”区分开。非产品路径，不作回归证明。
    private static bool MutantWithoutFallback(bool allInput, bool foyerOnly, bool isFoyer, bool loading, bool downedByUs)
    {
        if (allInput) return true;
        if (foyerOnly) return isFoyer;
        return false;
    }

    private static string CollapseWhitespace(string text)
    {
        StringBuilder builder = new StringBuilder(text.Length);
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { pendingSpace = true; continue; }
            if (pendingSpace && builder.Length > 0) builder.Append(' ');
            pendingSpace = false;
            builder.Append(c);
        }
        return builder.ToString();
    }

    private static int FindInOrder(string text, string anchor, string[] tokens)
    {
        int at = text.IndexOf(anchor, StringComparison.Ordinal);
        if (at < 0) return -1;
        int cursor = at + anchor.Length;
        for (int i = 0; i < tokens.Length; i++)
        {
            int hit = text.IndexOf(tokens[i], cursor, StringComparison.Ordinal);
            if (hit < 0) return -1;
            cursor = hit + tokens[i].Length;
        }
        return cursor;
    }

    private static bool InputReadyBody(string reconnectPath, out string body, out string detail)
    {
        body = null;
        detail = "";
        if (string.IsNullOrEmpty(reconnectPath) || !File.Exists(reconnectPath))
        {
            detail = "missing reconnect source: " + (reconnectPath == null ? "(null)" : reconnectPath);
            return false;
        }
        string source = CollapseWhitespace(File.ReadAllText(reconnectPath));
        int start = source.IndexOf("private static bool NativePlayerInputReady(", StringComparison.Ordinal);
        if (start < 0) { detail = "NativePlayerInputReady missing"; return false; }
        int open = source.IndexOf('{', start);
        if (open < 0) { detail = "body brace missing"; return false; }
        int depth = 1;
        int end = -1;
        for (int i = open + 1; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0) { end = i; break; }
            }
        }
        if (end < 0) { detail = "body unclosed"; return false; }
        body = source.Substring(start, end - start + 1);
        return true;
    }

    private static bool SourceContract(string reconnectPath, out string detail)
    {
        string body;
        if (!InputReadyBody(reconnectPath, out body, out detail)) return false;
        if (body.IndexOf("Instance.IsClient", StringComparison.Ordinal) < 0)
        {
            detail = "client guard missing"; return false;
        }
        if (body.IndexOf("!Instance.settlementPending", StringComparison.Ordinal) < 0)
        {
            detail = "settlementPending guard missing"; return false;
        }
        if (body.IndexOf("!Instance.settlementFinalized", StringComparison.Ordinal) < 0)
        {
            detail = "settlementFinalized guard missing"; return false;
        }
        if (body.IndexOf("IsLoadingLevel", StringComparison.Ordinal) < 0)
        {
            detail = "loading guard missing"; return false;
        }
        if (body.IndexOf("CoopDownInput", StringComparison.Ordinal) >= 0)
        {
            detail = "downing lock must not be cleared or set here"; return false;
        }
        int ordered = FindInOrder(body, "ReadinessPolicy.InputReady(", new string[]
        {
            "AllInput", "FoyerInputOnly", "IsFoyer", "IsLoadingLevel", "downLock"
        });
        if (ordered < 0)
        {
            detail = "input argument order drifted"; return false;
        }
        return true;
    }

    public static int Main(string[] args)
    {
        string reconnect = args != null && args.Length > 0 ? args[0] : null;
        // C1–C7：谓词真值表。
        Check(Ready(true, false, false, false, false), "C1", "plain AllInput is ready");
        Check(Ready(false, false, false, false, true), "C2", "only our own downing is ready");
        Check(!Ready(false, false, false, false, false), "C3", "a foreign input lock is not ready");
        Check(!Ready(false, false, false, true, true), "C4", "downing never bypasses a native load");
        Check(Ready(false, true, true, false, false), "C5", "foyer-only input needs the foyer");
        Check(!Ready(false, true, false, false, false), "C6", "foyer-only input outside the foyer is not ready");
        Check(Ready(false, true, true, false, true), "C7", "foyer-only downing combination is ready");
        // C8：夹具灵敏度（mutant 必须与 C2 产品结果不同）。
        bool mutant = MutantWithoutFallback(false, false, false, false, true);
        Check(!mutant && Ready(false, false, false, false, true), "C8", "mutant without fallback disagrees on C2");
        // C9：F1 源码契约（只读文本，容许任意空白）。
        string detail;
        bool contract = SourceContract(reconnect, out detail);
        Check(contract, "C9", "NativePlayerInputReady keeps the client/downing contract" + (contract ? "" : " [" + detail + "]"));
        // C11/C12：分支优先级与恢复基线。
        Check(!Ready(false, true, false, false, true), "C11", "foyerOnly branch stays ahead of downing");
        Check(Ready(true, false, false, false, true), "C12", "restored input is ready even while downing is latched");
        Console.WriteLine("READINESS-POLICY checks=" + checks + " failures=" + failures
            + " reconnect=" + (string.IsNullOrEmpty(reconnect) ? "-" : Path.GetFileName(reconnect)));
        return failures == 0 ? 0 : 1;
    }
}
