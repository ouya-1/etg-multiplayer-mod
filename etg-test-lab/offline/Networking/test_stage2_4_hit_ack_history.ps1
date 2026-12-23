#requires -Version 7.0
# Compile the pure production history under C# 5; no Unity or game.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$leaf = 'EtgMultiplayerClientHitCallbackAckHistory.cs'
$found = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src') | Where-Object Name -eq $leaf)
if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
$history = Get-Content -Raw -LiteralPath $found[0].FullName
$fixture = @'
namespace EtgMultiplayer
{
    public static class Stage24HitAckHistoryTest
    {
        private static int checks;

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new System.Exception(description);
            checks++;
        }

        private static int Exercise(ClientHitCallbackAckHistory history)
        {
            int duplicates = 0;
            for (uint i = 0; i < 16384; i++)
            {
                uint epoch = (i >> 8) + 1;
                if (history.SeenOrRecord(epoch, i + 1)) duplicates++;
                if (history.SeenOrRecord(epoch, i + 1)) duplicates++;
            }
            return duplicates;
        }

        public static void Run()
        {
            ClientHitCallbackAckHistory history = new ClientHitCallbackAckHistory();
            Check(history.SeenOrRecord(0, 0) && history.Cursor == 0, "preserve initial zero sentinel");
            Check(!history.SeenOrRecord(0, uint.MaxValue) && history.Cursor == 1, "accept maximum sequence");
            Check(!history.SeenOrRecord(0, 1) && history.Cursor == 2, "accept sequence wrap");
            Check(!history.SeenOrRecord(0, 7) && !history.SeenOrRecord(0, 3), "accept out-of-order sequences");
            Check(history.SeenOrRecord(0, 7) && history.SeenOrRecord(0, uint.MaxValue)
                && history.Cursor == 4, "duplicates do not move the cursor");
            Check(!new ClientHitCallbackAckHistory().Contains(7), "histories are instance-local");

            history = new ClientHitCallbackAckHistory();
            for (uint i = 1; i <= 64; i++)
                Check(!history.SeenOrRecord(1, i), "accept all 64 distinct sequences");
            Check(history.Cursor == 0 && history.Contains(1) && history.Contains(64), "full ring wraps cursor");
            Check(history.SeenOrRecord(1, 1) && history.Cursor == 0, "duplicate does not renew oldest entry");
            Check(!history.SeenOrRecord(1, 65) && history.Cursor == 1 && !history.Contains(1)
                && history.Contains(2) && history.Contains(64), "65th unique ACK evicts only the oldest");
            Check(!history.SeenOrRecord(1, 1) && history.Cursor == 2 && !history.Contains(2),
                "evicted ACK is new on replay and evicts the next oldest");

            Check(!history.SeenOrRecord(2, 65) && history.Cursor == 1 && !history.Contains(1)
                && !history.Contains(64), "epoch change clears old contents and resets the cursor before lookup");
            Check(history.SeenOrRecord(2, 65) && history.Cursor == 1, "new epoch tracks its own duplicates");
            Check(!history.SeenOrRecord(1, 65) && history.Cursor == 1, "every epoch change resets, not just increases");

            ClientHitCallbackAckHistory hot = new ClientHitCallbackAckHistory();
            Check(Exercise(hot) == 16384, "warm duplicate and miss paths");
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            int duplicates = Exercise(hot);
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Check(duplicates == 16384, "measured path included 16384 misses and 16384 duplicates");
            Check(bytes == 0, "unexpected steady-state heap allocation");
            System.Console.WriteLine("PASS Stage 2.4: {0} checks, 32768 calls incl. epoch resets, {1} B", checks, bytes);
        }
    }
}
'@
$type = Add-Type -TypeDefinition ($history + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object Name -eq 'Stage24HitAckHistoryTest'
$type::Run()
