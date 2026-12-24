#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$alias = Get-TestMember -Index $index -Id "P:$plugin.applyingEffectAttributionSlot"
if (($alias.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw 'Expected getter only' }

# Inspect C# lvalues, not substrings in comments, equality tests or strings.
$begins = $ends = $restores = 0
$callers = @{}
foreach ($tree in $index.Compilation.SyntaxTrees) {
    $ids = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]($tree.GetRoot().DescendantNodes())
    foreach ($id in $ids) {
        $name = $id.Identifier.ValueText
        if ($name -ceq 'BeginEffectAttributionScope') { $begins++; continue }
        if ($name -ceq 'EndEffectAttributionScope') {
            $ends++
            $method = @([Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($id.Ancestors()))[0]
            $caller = $method.Identifier.ValueText
            if ($caller -cin 'ApplyStunHit','EraseBigShotgunEnemy') { $callers.Add($caller, $method.ToString()) }
            if ($caller -cin 'BlackHoleBodyFinalizer','BlankNativeAttributionFinalizer') { continue }
            if (!@([Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.FinallyClauseSyntax]($id.Ancestors())).Count) {
                throw "Unprotected restore in $caller"
            }
            $restores++
            continue
        }
        if ($name -cne 'applyingEffectAttributionSlot') { continue }
        $lhs = $id
        if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
        while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
        $op = $lhs.Parent
        if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) -or
            ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') -or
            $op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
            throw "Direct attribution write: $($id.GetLocation().GetLineSpan())"
        }
    }
}
if ($begins -ne $ends -or $restores + 2 -ne $ends -or $callers.Count -ne 2) {
    throw "Unexpected sites: begin=$begins end=$ends finally=$restores"
}

# Compile the real state, plugin accessors and two nested production callers.
# Only the game callbacks are stand-ins. Exceptions are outside the allocation sample.
$state = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerEffectAttributionState'
$ids = "F:$plugin.effectAttributionState",$alias.Id,"M:$plugin.BeginEffectAttributionScope(System.Int32)",
    "M:$plugin.EndEffectAttributionScope(System.Int32)","M:$plugin.ResetEffectAttributionScope"
$bridge = New-TestProjection -Index $index -MemberIds $ids
$code = @(
    'using System; namespace EtgMultiplayer {'
    $state.Source
    'public partial class EtgMultiplayerPlugin {'
    $bridge.Code
    $callers.EraseBigShotgunEnemy
    $callers.ApplyStunHit
@'
    private sealed class BehaviorSpeculator
    {
        internal EtgMultiplayerPlugin Plugin;
        internal int Calls;

        internal void Stun(float duration, bool fail)
        {
            if (Plugin.applyingEffectAttributionSlot != 0) throw new Exception("inner slot");
            Calls++;
            if (fail) throw new InvalidOperationException("native callback");
        }
    }

    private sealed class AIActor
    {
        internal BehaviorSpeculator Target;

        internal void EraseFromExistence(bool fail)
        {
            EtgMultiplayerPlugin plugin = Target.Plugin;
            if (plugin.applyingEffectAttributionSlot != 3) throw new Exception("outer slot");
            try { plugin.ApplyStunHit(Target, 1f, fail, 0); }
            finally
            {
                if (plugin.applyingEffectAttributionSlot != 3) throw new Exception("inner restore");
            }
        }
    }

    public static long Run()
    {
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
        if (p.BeginEffectAttributionScope(2) != -1 || p.applyingEffectAttributionSlot != 2)
            throw new Exception("initial slot");
        if (new EtgMultiplayerPlugin().applyingEffectAttributionSlot != -1)
            throw new Exception("shared state");
        p.ResetEffectAttributionScope();
        if (p.applyingEffectAttributionSlot != -1) throw new Exception("reset");

        AIActor actor = new AIActor { Target = new BehaviorSpeculator { Plugin = p } };
        try
        {
            p.EraseBigShotgunEnemy(actor, true, 3);
            throw new Exception("exception swallowed");
        }
        catch (InvalidOperationException)
        {
            if (p.applyingEffectAttributionSlot != -1 || actor.Target.Calls != 1)
                throw new Exception("outer exception restore");
        }
        for (int i = 0; i < 20000; ++i) p.EraseBigShotgunEnemy(actor, false, 3);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100000; ++i)
        {
            p.EraseBigShotgunEnemy(actor, false, 3);
            if (p.applyingEffectAttributionSlot != -1) throw new Exception("outer restore");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (actor.Target.Calls != 120001) throw new Exception("callback count");
        return bytes;
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
$bytes = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
if ($bytes -ne 0) { throw "Nested attribution allocated $bytes B" }
"PASS effect attribution: src=$($index.Sources.Count) writes=0 begin=$begins end=$ends finally=$restores finalizers=2"
"PASS C#5 CoreCLR: isolation reset nested exception warmup=20000 iterations=100000 allocated=$($bytes)B"
