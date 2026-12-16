#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
$callers = [ordered]@{
    BigShotgun = 'transaction'; CrestOffering = 'request'; DemonFaceWater = 'transaction'
    DoorLock = 'txn'; Fireplace = 'txn'; HangingInteraction = 'transaction'; Kickable = 'txn'
    EnvActionSendSynergies = 'txn'; NpcBlockner = 'transaction'; NpcPersonalRewards = 'request'
    RatTrapdoor = 'value.Sequence'; Torch = 'transaction'; TruthChest = 'txn'; CursePots = 'txn'
}
$viaPlugin = 'DemonFaceWater','HangingInteraction','Torch','TruthChest'
$sites = @{}
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$sourceByName = @{}
foreach ($file in $files) {
    if ($sourceByName.ContainsKey($file.Name)) { throw "Ambiguous C# source basename: $($file.Name)" }
    $sourceByName[$file.Name] = $file
}

# Inspect syntax, not comments, reflection strings or the read-only Bracket Key log.
foreach ($file in $files) {
    $path = [IO.Path]::GetRelativePath($root, $file.FullName)
    $source = [IO.File]::ReadAllText($file.FullName)
    if ($source -cnotmatch 'environmentRequestCounter|ResolveEnvironmentTransaction') { continue }
    $tree = [CSharpSyntaxTree]::ParseText($source)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "Cannot parse $path" }
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken) { continue }
        $id = $token.ValueText
        if ($id -cnotin 'environmentRequestCounter','ResolveEnvironmentTransaction') { continue }
        $node = $token.Parent
        # Original domain-internal calls moved with these two partials.
        if ($file.Name -cin 'EtgMultiplayerEnvironment.cs','EtgMultiplayerEnvironmentRequests.cs','EtgMultiplayerEnvironmentSceneObjects.cs') {
            if ($node -is [MethodDeclarationSyntax]) { $wrapper = $node.ToString() }
            if ($node -is [VariableDeclaratorSyntax]) { $field = $node.Parent.Parent.ToString() }
            continue
        }
        if ($node.Parent -is [MemberAccessExpressionSyntax]) { $node = $node.Parent }
        while ($node.Parent -is [ParenthesizedExpressionSyntax]) { $node = $node.Parent }
        $expr = $node.Parent
        if ($id -ceq 'environmentRequestCounter') {
            $write = (($expr -is [PrefixUnaryExpressionSyntax] -or $expr -is [PostfixUnaryExpressionSyntax]) -and
                $expr.OperatorToken.Text -in '++','--') -or
                ($expr -is [AssignmentExpressionSyntax] -and $expr.Left -eq $node) -or
                ($expr -is [ArgumentSyntax] -and $expr.RefKindKeyword.Text -in 'ref','out')
            if (!$write) { continue }
            if ($file.Name -cne 'EtgMultiplayerCursePots.cs') { throw "Direct counter write in $path : $expr" }
        }
        $name = $file.Name -creplace '^EtgMultiplayer(\w+)\.cs$', '$1'
        if (!$callers.Contains($name) -or $sites.ContainsKey($name)) { throw "Unexpected site in $path : $expr" }
        $rhs = if ($name -ceq 'CursePots') { '++plugin.environmentRequestCounter' }
               elseif ($name -cin $viaPlugin) { 'plugin.ResolveEnvironmentTransaction()' }
               else { 'ResolveEnvironmentTransaction()' }
        $assignment = $expr.Parent
        if ($assignment -is [EqualsValueClauseSyntax]) { $assignment = $assignment.Parent }
        $actual = ($assignment.DescendantTokens() | ForEach-Object Text) -join ''
        if ($actual -cne "$($callers[$name])=$rhs") { throw "Wrong assignment in $path : $assignment" }
        $sites[$name] = $expr.ToString()
    }
}
if (!$field -or !$wrapper) { throw 'Missing environment counter or resolver' }
$i = 0
$cases = foreach ($name in $callers.Keys) {
    if (!$sites.ContainsKey($name)) { throw "Missing site: $name" }
    "case $i : return $($sites[$name]);"
    $i++
}
"PASS Stage 2.7 static: $($files.Count) C# files, 13 shared calls, 1 CursePots single ++, 0 other external writes"

# Compile the real assignment expressions, field, wrapper and cursor together.
# Each site starts at each seed; all following calls share the same counter.
if (!$sourceByName.ContainsKey('EtgMultiplayerEnvTransactionCursor.cs')) { throw 'Missing environment transaction cursor source' }
$cursor = [IO.File]::ReadAllText($sourceByName['EtgMultiplayerEnvTransactionCursor.cs'].FullName)
$fixture = @"
namespace EtgMultiplayer
{
    public sealed class Stage27EnvTxn
    {
        $field
        $wrapper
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
            const int curse = $([array]::IndexOf(@($callers.Keys), 'CursePots'));
            uint[] seeds = { 0u, 1u, 0x7fffffffu, uint.MaxValue - 1u, uint.MaxValue };
            int steps = 0;
            foreach (uint seed in seeds)
            for (int first = 0; first < count; first++)
            {
                var candidate = new Stage27EnvTxn { environmentRequestCounter = seed };
                uint legacy = seed;
                for (int step = 0; step < count * 2; step++)
                {
                    int site = (first + step) % count;
                    uint expected = ++legacy;
                    if (site != curse && expected == 0u) expected = ++legacy;
                    uint actual = candidate.Call(site);
                    if (actual != expected || candidate.environmentRequestCounter != legacy)
                        throw new System.Exception(string.Format("seed={0} site={1} step={2} expected={3} got={4} counter={5}",
                            seed, site, step, expected, actual, candidate.environmentRequestCounter));
                    steps++;
                }
            }
            System.Console.WriteLine("PASS Stage 2.7 differential: {0} sequences, {1} IDs + counters; wrap regular=1 CursePots=0",
                count * seeds.Length, steps);
        }
    }
}
"@
Add-Type -TypeDefinition ($cursor + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/checked-'
[EtgMultiplayer.Stage27EnvTxn]::Run()
