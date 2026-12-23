#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$callers = [ordered]@{
    BigShotgun = 'transaction'; CrestConversation = 'request'; DemonFaceWater = 'transaction'
    DoorLock = 'txn'; Fireplace = 'txn'; HangingInteraction = 'transaction'; Kickable = 'txn'
    EnvActionSendSynergies = 'txn'; NpcBlockner = 'transaction'; NpcPersonalRewards = 'request'
    RatTrapdoor = 'value.Sequence'; Torch = 'transaction'; TruthChest = 'txn'; CursePots = 'txn'
}
$viaPlugin = 'DemonFaceWater','Torch','TruthChest'
$sites = @{}
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$sourceByName = @{}
foreach ($file in $files) {
    if ($sourceByName.ContainsKey($file.Name)) { throw "Ambiguous C# source basename: $($file.Name)" }
    $sourceByName[$file.Name] = $file
}

# The native request adapter owns the ID, not the standalone coordinator. Bind its
# transaction to the actual production base symbol, not a fixture or a same-name type.
$crestIndex = New-TestInputIndex -SourceFiles @(
    $sourceByName['EtgMultiplayerCrestConversation.cs'].FullName
    $sourceByName['EtgMultiplayerCrestOffering.cs'].FullName
)
$hostTxn = $crestIndex.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin+CrestOfferingTransaction')
$baseTxn = $crestIndex.Compilation.GetTypeByMetadataName('EtgMultiplayer.CrestOfferingCoordinator+Transaction')
if (!$hostTxn -or !$baseTxn -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($hostTxn.BaseType, $baseTxn)) {
    throw 'Crest request adapter is not using the standalone coordinator transaction'
}

# Inspect syntax, not comments, reflection strings or the read-only Bracket Key log.
foreach ($file in $files) {
    $path = [IO.Path]::GetRelativePath($root, $file.FullName)
    $source = [IO.File]::ReadAllText($file.FullName)
    if ($source -cnotmatch 'environmentRequest(Counter|Cursor)|NextEnvironmentRequestId|ResolveEnvironmentTransaction') { continue }
    $tree = [CSharpSyntaxTree]::ParseText($source)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Cannot parse $path" }
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken) { continue }
        $id = $token.ValueText
        if ($id -cnotin 'environmentRequestCounter','environmentRequestCursor','NextEnvironmentRequestId','ResolveEnvironmentTransaction') { continue }
        $node = $token.Parent
        if ($id -ceq 'environmentRequestCounter') { throw "Retired direct counter in $path : $node" }
        if ($id -ceq 'environmentRequestCursor') {
            if ($file.Name -ceq 'EtgMultiplayerEnvironmentState.cs' -and $node -is [VariableDeclaratorSyntax]) {
                if ($cursorField) { throw "Duplicate cursor declaration in $path" }
                $cursorField = $node.Parent.Parent.ToString()
            } elseif ($file.Name -cne 'EtgMultiplayerEnvironment.cs') { throw "Direct cursor access in $path : $node" }
            continue
        }
        # Hanging requests now allocate in this one host adapter; keep counting and checking that site.
        $hangingSender = $file.Name -ceq 'EtgMultiplayerEnvironmentRequests.cs' -and
            @($node.Ancestors() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SendHangingInteractionRequest' }).Count -eq 1
        if (!$hangingSender -and $file.Name -cin 'EtgMultiplayerEnvironment.cs','EtgMultiplayerEnvironmentRequests.cs','EtgMultiplayerEnvironmentSceneObjects.cs') {
            if ($node -is [MethodDeclarationSyntax]) {
                if ($id -ceq 'NextEnvironmentRequestId') { $nextId = $node.ToString() }
                else { $resolve = $node.ToString() }
            }
            continue
        }
        if ($node.Parent -is [MemberAccessExpressionSyntax]) { $node = $node.Parent }
        while ($node.Parent -is [ParenthesizedExpressionSyntax]) { $node = $node.Parent }
        $expr = $node.Parent
        $name = if ($hangingSender) { 'HangingInteraction' } else { $file.Name -creplace '^EtgMultiplayer(\w+)\.cs$', '$1' }
        if (!$callers.Contains($name) -or $sites.ContainsKey($name)) { throw "Unexpected site in $path : $expr" }
        # The coordinator does not allocate IDs. Its host adapter still owns this one request.
        if ($name -ceq 'CrestConversation') {
            $method = $expr.Ancestors() | Where-Object { $_ -is [MethodDeclarationSyntax] } | Select-Object -First 1
            if ($method.Identifier.ValueText -cne 'RequestCrestOffering' -or $method.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') {
                throw "Crest resolver outside the request adapter in $path : $expr"
            }
        }
        $rhs = if ($name -ceq 'CursePots') { 'plugin.NextEnvironmentRequestId()' }
               elseif ($name -cin $viaPlugin) { 'plugin.ResolveEnvironmentTransaction()' }
               else { 'ResolveEnvironmentTransaction()' }
        $assignment = $expr.Parent
        if ($assignment -is [EqualsValueClauseSyntax]) { $assignment = $assignment.Parent }
        $actual = ($assignment.DescendantTokens() | ForEach-Object Text) -join ''
        if ($actual -cne "$($callers[$name])=$rhs") { throw "Wrong assignment in $path : $assignment" }
        $sites[$name] = $expr.ToString()
    }
}
if (!$cursorField -or !$resolve -or !$nextId) { throw 'Missing environment cursor, resolver or next-ID wrapper' }
$i = 0
$cases = foreach ($name in $callers.Keys) {
    if (!$sites.ContainsKey($name)) { throw "Missing site: $name" }
    "case $i : return $($sites[$name]);"
    $i++
}
"PASS Stage 2.7 static: $($files.Count) C# files, 13 resolver calls, 1 CursePots wrapper, 0 external cursor writes"

# Compile the real assignment expressions, field, wrapper and cursor together.
# Each site starts at each seed; all following calls share the same counter.
if (!$sourceByName.ContainsKey('EtgMultiplayerEnvTransactionCursor.cs')) { throw 'Missing environment transaction cursor source' }
$cursor = [IO.File]::ReadAllText($sourceByName['EtgMultiplayerEnvTransactionCursor.cs'].FullName)
$fixture = @"
namespace EtgMultiplayer
{
    public sealed class Stage27EnvTxn
    {
        private sealed class CursorState { $cursorField }
        private readonly CursorState environmentState = new CursorState();
        $resolve
        $nextId
        private uint Call(int site)
        {
            var plugin = this;
            switch (site)
            {
                $($cases -join [Environment]::NewLine)
                default: throw new System.ArgumentOutOfRangeException("site");
            }
        }

        public static void Run()
        {
            const int count = $($sites.Count);
            int curseSite = $([array]::IndexOf(@($callers.Keys), 'CursePots'));
            int rejectedLegacyZero = 0;
            uint[] seeds = { 0u, 1u, 0x7fffffffu, uint.MaxValue - 1u, uint.MaxValue };
            int steps = 0;
            foreach (uint seed in seeds)
            for (int first = 0; first < count; first++)
            {
                var candidate = new Stage27EnvTxn();
                if (seed != 0u) candidate.environmentState.environmentRequestCursor.Resolve(seed);
                uint legacy = seed;
                for (int step = 0; step < count * 2; step++)
                {
                    int site = (first + step) % count;
                    uint expected = ++legacy;
                    bool oldCurseZero = site == curseSite && expected == 0u;
                    if (expected == 0u) expected = ++legacy;
                    uint actual = candidate.Call(site);
                    uint current = candidate.environmentState.environmentRequestCursor.Current;
                    if (actual != expected || current != legacy)
                        throw new System.Exception(string.Format("seed={0} site={1} step={2} expected={3} got={4} counter={5}",
                            seed, site, step, expected, actual, current));
                    if (oldCurseZero) {
                        if (actual != 1u) throw new System.Exception("CursePots returned the retired zero ID");
                        rejectedLegacyZero++;
                    }
                    steps++;
                }
            }
            if (rejectedLegacyZero == 0) throw new System.Exception("Missing CursePots wrap control");
            System.Console.WriteLine("PASS Stage 2.7 differential: {0} sequences, {1} IDs + counters; wrap regular=1 CursePots=1; rejected legacy zeros={2}",
                count * seeds.Length, steps, rejectedLegacyZero);
        }
    }
}
"@
Add-Type -TypeDefinition ($cursor + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/checked-'
[EtgMultiplayer.Stage27EnvTxn]::Run()
