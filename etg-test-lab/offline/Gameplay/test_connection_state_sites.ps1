#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerConnectionStateCore'
$names = 'link','linkError','sinceLastRx'

# Resolve lvalues rather than matching log strings, same-name locals or comparisons.
function Find-ConnectionWrites($index) {
    $c = $index.Compilation
    $plugin = $c.GetTypeByMetadataName($pluginName)
    $core = $c.GetTypeByMetadataName($coreName)
    if (!$plugin) { throw 'Missing EtgMultiplayerPlugin' }
    foreach ($tree in $c.SyntaxTrees) {
        $model = $null
        foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]($tree.GetRoot().DescendantNodes())) {
            if ($id.Identifier.ValueText -cnotin $names) { continue }
            $lhs = $id
            if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $lhs.Parent.Name -eq $lhs) { $lhs = $lhs.Parent }
            while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                $kind = $op.Kind().ToString()
            } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }

            if (!$model) { $model = $c.GetSemanticModel($tree) }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id)
            $symbol = $info.Symbol
            # A forbidden write to a getter-only property binds as NotAVariable.
            if (!$symbol -and $info.CandidateSymbols.Length -eq 1) { $symbol = $info.CandidateSymbols[0] }
            $line = 1 + $id.GetLocation().GetLineSpan().StartLinePosition.Line
            if (!$symbol) { throw "Unbound write: $($tree.FilePath):$line $id" }
            if ($symbol.Kind.ToString() -notin 'Property','Field') { continue }
            $eq = [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default
            if ($eq.Equals($symbol.ContainingType, $core)) {
                $caller = $model.GetEnclosingSymbol($id.SpanStart, [Threading.CancellationToken]::None)
                if ($eq.Equals($caller.ContainingType, $core)) { continue }
            } elseif (!$eq.Equals($symbol.ContainingType, $plugin)) { continue }
            [pscustomobject]@{File=[IO.Path]::GetFileName($tree.FilePath); Line=$line; Name=$id.Identifier.ValueText; Kind=$kind}
        }
    }
}

$sample = New-TestInputIndex -VirtualSource @(@{ Path='Virtual.cs'; Text=@'
namespace EtgMultiplayer {
    class Other { public int link; }
    class EtgMultiplayerPlugin {
        int link;
        int sinceLastRx { get { return 0; } }
        string linkError;
        void Check(int link, Other other) {
            link = 1; other.link = link; string s = "link="; // linkError = "";
            this.link = sinceLastRx = 1; (this.link) += 2; ++sinceLastRx; this.link--;
            Touch(ref this.link, out linkError); this.\u006cink |= 1;
        }
        void Touch(ref int n, out string s) { s = ""; }
    }
}
'@ })
$probe = @(Find-ConnectionWrites $sample | ForEach-Object { $_.Name + ':' + $_.Kind })
$want = 'link:=','sinceLastRx:=','link:+=','sinceLastRx:PreIncrementExpression','link:PostDecrementExpression','link:ref','linkError:out','link:|='
if (($probe -join ',') -cne ($want -join ',')) { throw "Operator/symbol control failed: $probe" }

$index = New-TestInputIndex -SourceDirectory $src
$writes = @(Find-ConnectionWrites $index)
if ($writes.Count) { throw "External connection writes: $($writes.Count), first: $($writes[0])" }

# Compile the actual owner, plugin field and getter bodies without Unity or a product build.
$owner = Get-TestMember -Index $index -Id "F:$pluginName.connectionState"
if ($owner.Node.Modifiers.Text -cnotcontains 'readonly' -or $owner.Node.Modifiers.Text -cnotcontains 'private') {
    throw 'Expected a private readonly connectionState'
}
$aliases = foreach ($name in $names) {
    $storage = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if ($storage.Node.Modifiers.Text -cnotcontains 'private') { throw "Exposed storage: $name" }
    $alias = Get-TestMember -Index $index -Id "P:$pluginName.$name"
    $getter = Get-TestMember -Index $index -Id ("P:$coreName." + $name.Substring(0,1).ToUpperInvariant() + $name.Substring(1))
    foreach ($property in $alias,$getter) {
        if (($property.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Not getter-only: $($property.Id)" }
    }
    $alias.Source
}
$code = @"
$(Get-Content -Raw -LiteralPath (Join-Path $src 'Session/EtgMultiplayerConnectionStateCore.cs'))
namespace EtgMultiplayer {
    public sealed class ConnectionSiteProbe {
        $($owner.Source)
        $($aliases -join [Environment]::NewLine)
        void Expect(LinkState state, string error, float silence) {
            if (link != state || linkError != error || sinceLastRx != silence)
                throw new System.Exception("Unexpected connection state: " + link + "/" + linkError + "/" + sinceLastRx);
        }
        public void Run() {
            ConnectionSiteProbe other = new ConnectionSiteProbe();
            Expect(LinkState.Idle, "", 999f);
            connectionState.SetLinkWithError(LinkState.Connecting, "timeout");
            Expect(LinkState.Connecting, "timeout", 999f);
            connectionState.SetSinceLastRx(8f);
            connectionState.SetLink(LinkState.Listening);
            Expect(LinkState.Listening, "timeout", 8f);
            connectionState.SetLinkError("rejected");
            connectionState.AdvanceSinceLastRx(0.25f);
            Expect(LinkState.Listening, "rejected", 8.25f);
            connectionState.ClearLinkError();
            Expect(LinkState.Listening, "", 8.25f);
            connectionState.ResetSinceLastRx();
            Expect(LinkState.Listening, "", 0f);
            connectionState.SetLinkWithError(LinkState.Connected, "");
            Expect(LinkState.Connected, "", 0f);
            other.Expect(LinkState.Idle, "", 999f);
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.ConnectionSiteProbe]::new().Run()
"PASS connection state: sources=$($index.Sources.Count) externalWrites=0 getterOnly=$($names.Count) controls=$($probe.Count) commands=7 instance isolation OK."
