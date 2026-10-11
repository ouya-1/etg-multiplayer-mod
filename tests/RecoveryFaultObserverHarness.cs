using System;
using System.Collections.Generic;

public static partial class RecoveryFaultObserverHarness
{
    public static string[] Run()
    {
        List<string> rows = new List<string>();
        Check(rows, "null-cache-preserved", RecoveryFaultBytesSame(null, null));
        Check(rows, "null-cache-not-empty", !RecoveryFaultBytesSame(null, new byte[0]));
        Check(rows, "empty-cache-not-null", !RecoveryFaultBytesSame(new byte[0], null));
        Check(rows, "null-cache-not-payload", !RecoveryFaultBytesSame(null, new byte[] { 1 }));
        Check(rows, "payload-not-null-cache", !RecoveryFaultBytesSame(new byte[] { 1 }, null));
        Check(rows, "empty-cache-preserved", RecoveryFaultBytesSame(new byte[0], new byte[0]));
        Check(rows, "payload-preserved", RecoveryFaultBytesSame(new byte[] { 1, 2 }, new byte[] { 1, 2 }));
        Check(rows, "payload-changed", !RecoveryFaultBytesSame(new byte[] { 1, 2 }, new byte[] { 1, 3 }));
        Check(rows, "payload-length-changed", !RecoveryFaultBytesSame(new byte[] { 1 }, new byte[] { 1, 0 }));
        return rows.ToArray();
    }

    private static void Check(List<string> rows, string name, bool ok)
    {
        rows.Add((ok ? "PASS " : "FAIL ") + name);
    }
}
