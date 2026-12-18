#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$CheckBehavior)
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
function Resolve-Source([string]$leaf) {
    $found = $files.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
$envFile = Resolve-Source 'EtgMultiplayerEnvironment.cs'
$envStateFile = Resolve-Source 'EtgMultiplayerEnvironmentState.cs'
# Scan identifiers, not comments, string literals or the separate reset statistic.
foreach ($file in $files) {
    $code = [IO.File]::ReadAllText($file.FullName)
    if ($code -cnotmatch '\benvironmentRequest(Counter|Cursor)\b|\\[uU][0-9a-fA-F]{4}') { continue }
    $tree = [CSharpSyntaxTree]::ParseText($code)
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken) { continue }
        if ($token.ValueText -ceq 'environmentRequestCounter' -or
            ($token.ValueText -ceq 'environmentRequestCursor' -and $file.FullName -ne $envFile -and $file.FullName -ne $envStateFile)) {
            $line = $token.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            throw "Counter bypass: $($file.FullName):$line ($token)"
        }
    }
}
$envCode = [IO.File]::ReadAllText($envFile)
$envStateCode = [IO.File]::ReadAllText($envStateFile)
if ($envStateCode -cnotmatch 'internal readonly EtgMultiplayerEnvTransactionCursor environmentRequestCursor\s*=\s*new EtgMultiplayerEnvTransactionCursor\(\);' -or
    $envCode -cnotmatch 'ResetEnvironmentRequestCursor\(\);') { throw 'Missing cursor owner or floor reset' }
$pot = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerCursePots.cs'))
$log = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerRoomDamageControlSummons.cs'))
if (!$pot.Contains('uint txn = plugin.NextEnvironmentRequestId();')) { throw 'CursePots must take one ID' }
if (!$log.Contains('sent ? " txn=" + plugin.PeekEnvironmentRequestId()')) { throw 'Bracket Key must only peek' }
"PASS static: $($files.Count) C# sources, no legacy counter identifier or external cursor access"
if (!$CheckBehavior) { return }

# Compile just the real field, plugin methods and cursor in memory, with checked arithmetic.
$cursor = [IO.File]::ReadAllText((Resolve-Source 'EtgMultiplayerEnvTransactionCursor.cs'))
$cursorField = [CSharpSyntaxTree]::ParseText($envStateCode).GetRoot().DescendantNodes() | Where-Object {
    $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.Text -ceq 'environmentRequestCursor'
}
$methods = [CSharpSyntaxTree]::ParseText($envCode).GetRoot().DescendantNodes() | Where-Object {
    $_ -is [MethodDeclarationSyntax] -and $_.Identifier.Text -cin
        'ResolveEnvironmentTransaction','NextEnvironmentRequestId','PeekEnvironmentRequestId','ResetEnvironmentRequestCursor'
}
$fixture = @"
namespace EtgMultiplayer {
    internal sealed class EtgMultiplayerEnvironmentState {
        $($cursorField -join [Environment]::NewLine)
    }
    public sealed class CloseoutTest {
        private readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
        $($methods -join [Environment]::NewLine)
        private void Exercise() {
            for (int i = 0; i < 16384; i++) {
                ResetEnvironmentRequestCursor();
                if (PeekEnvironmentRequestId() != 0u || ResolveEnvironmentTransaction(0u) != 1u ||
                    NextEnvironmentRequestId() != 2u || ResolveEnvironmentTransaction(uint.MaxValue - 1u) != uint.MaxValue - 1u ||
                    ResolveEnvironmentTransaction(7u) != 7u || PeekEnvironmentRequestId() != uint.MaxValue - 1u ||
                    ResolveEnvironmentTransaction() != uint.MaxValue || NextEnvironmentRequestId() != 1u ||
                    PeekEnvironmentRequestId() != 1u || ResolveEnvironmentTransaction(uint.MaxValue) != uint.MaxValue ||
                    ResolveEnvironmentTransaction() != 1u) throw new System.Exception("cursor progression");
            }
        }
        public static void Run() {
            var a = new CloseoutTest();
            var b = new CloseoutTest();
            a.Exercise();
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            a.Exercise();
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            if (b.PeekEnvironmentRequestId() != 0u || bytes != 0) throw new System.Exception("shared cursor or hot allocation");
            System.Console.WriteLine("PASS CoreCLR: isolated owners, 16384 warmed cycles, {0} B", bytes);
        }
    }
}
"@
Add-Type -TypeDefinition ($cursor + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/checked+','/optimize+'
[EtgMultiplayer.CloseoutTest]::Run()
