#requires -Version 7.0
# Exercise the production cursor and floor-scoped ledger in memory, without Unity.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
function Read-Unit([string]$unit) {
    $leaf = "EtgMultiplayer$unit.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
$cursor = Read-Unit EnvTransactionCursor
$ledger = Read-Unit TransactionLedger
$fixture = @'
namespace EtgMultiplayer
{
    public static class Stage26EnvTxnCursorTest
    {
        private static int checks;

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new System.Exception(description);
            checks++;
        }

        private static int Exercise()
        {
            int completed = 0;
            for (uint i = 0; i < 16384; i++)
            {
                EnvTransactionCursor cursor = new EnvTransactionCursor(i);
                if (cursor.Next() != i + 1u) break;
                cursor.Observe(uint.MaxValue);
                if (cursor.Next() != 1u) break;
                cursor.Reset();
                if (cursor.Current != 0u) break;
                completed++;
            }
            return completed;
        }

        public static void Run()
        {
            EnvTransactionCursor cursor = new EnvTransactionCursor();
            Check(cursor.Current == 0u, "initial water mark");
            Check(cursor.Next() == 1u && cursor.Current == 1u, "first transaction");
            Check(cursor.Next() == 2u && cursor.Current == 2u, "normal increment");
            cursor.Observe(40u);
            Check(cursor.Current == 40u, "explicit transaction advances");
            cursor.Observe(40u);
            cursor.Observe(7u);
            cursor.Observe(0u);
            Check(cursor.Current == 40u && cursor.Next() == 41u, "equal, lower and zero cannot rewind");

            cursor.Observe(uint.MaxValue - 1u);
            Check(cursor.Next() == uint.MaxValue, "numeric advance beyond half the serial range");
            cursor.Observe(1u);
            Check(cursor.Current == uint.MaxValue, "explicit low id is not a wrap");
            Check(cursor.Next() == 1u && cursor.Current == 1u, "wrap skips zero");
            Check(cursor.Next() == 2u, "increment after wrap");

            EnvironmentTransactionLedger ledger = new EnvironmentTransactionLedger();
            cursor.Observe(17u);
            ledger.Admit(cursor.Current, EnvironmentTransactionLedger.Executed);
            Check(!ledger.IsNew(17u) && ledger.Contains(17u), "old floor remembers transaction");
            cursor.Next();
            ledger.Clear();
            cursor.Reset();
            Check(cursor.Current == 0u && !ledger.HasHighest, "floor reset");
            cursor.Observe(17u);
            Check(cursor.Current == 17u && ledger.IsNew(17u) && !ledger.Contains(17u),
                "same explicit transaction is fresh on the new floor");
            Check(cursor.Next() == 18u, "continue from reused transaction");
            cursor.Reset();
            Check(cursor.Next() == 1u, "automatic numbering restarts at one");

            Check(Exercise() == 16384, "warm cursor paths");
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            int completed = Exercise();
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Check(completed == 16384, "measured cursor paths");
            Check(allocated == 0, "cursor allocated on the managed heap");
            System.Console.WriteLine("PASS Stage 2.6: {0} checks, {1} cursor cycles, {2} B", checks, completed, allocated);
        }
    }
}
'@
$source = $ledger, $cursor, $fixture -join [Environment]::NewLine
$type = Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+','/checked+' -PassThru |
    Where-Object Name -eq 'Stage26EnvTxnCursorTest'
$type::Run()
