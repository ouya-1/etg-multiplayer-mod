<#
Offline opcode-reachability gate.  No build, no deploy, no game launch.
Roslyn reads byte constants; dispatch and policy checks retain their bounded source domains.

Every opcode declared as `const byte Msg*`, `Message`, `AckMessage` or `BonfireMessage` is a message type that must be
dispatched by one of the three packet chains:

  * EtgMultiplayerIngressAdapter.cs -> ProtocolIngressRoutes -> bound port (client receiving)
  * EtgMultiplayerWorld.cs   -> HandleClientWorldPacket(byte[], PeerHandle)    (host receiving)
  * EtgMultiplayerSession.cs -> control domain (hello / roster / slot / floor / heartbeat)

A type that clears the two inbound gates (IsCompletePacket's shape check and IsWorldPayload's allow-list)
but matches no branch in those chains falls off the end of the `else if` chain and is dropped silently:
the feature looks wired and is dead end to end.  That is the defect shape this gate catches - it is the
complement of tests/test_r2_contracts.ps1's scope-drift gate, which only checks run/floor consistency and
therefore cannot tell "registered but never routed" from "registered and routed".

Two fidelity rules, both load bearing:

  * Declarations are normalised BY VALUE.  `const byte MsgAlias = SomeWire.PacketKind;`
    is resolved by C# constant semantics, so a chain that dispatches the alias counts as
    coverage for the underlying value - while a chain that dispatches a *different* class's message with
    the same simple name does not mask it (`MsgState` is declared four times with four distinct values:
    0x91 JammedRules, 0x93 LordOfTheJammedRules, 0x97 ShrineRules, 0x9E CompanionsWire).
  * Comments and string literals are blanked before matching, so a type name mentioned only in a comment
    is not mistaken for a dispatch.

A reachability failure includes a detached or ambiguous route, an unreachable opcode, or a domain token that cannot
be resolved to a declaration at all, which means the gate lost the ability to judge, not that the tree is
clean).  -SelfTest additionally mutates in-memory source overrides and asserts the gate turns red:
neither the repository tree nor a temporary source copy is written.

Since P1.3 this gate also guards EtgMultiplayerTransportPolicy.cs - the opcode -> channel/delivery/lane
table that P3 will send from (plan 9.2/9.3).  That file is pure data until P3, so the gate is what keeps it
attached to reality: the live classification must equal the pre-migration sets value for value, each live
row's trailing `// Msg*` name must be declared with the same value, each table row must name a real declared
opcode (unique, never the world envelope), lane count/weights and the channel->lane map must match the plan,
the delivery kind must respect the plan's rules, and the set of rows that deliberately target a different
channel than the live classification must equal the pinned audit list.  Any of those failing prints
OPCODE_REACHABILITY_POLICY_FAIL and makes the gate red; the same mutation self-test covers it.

  pwsh -NoProfile -File etg-test-lab\contracts\test_opcode_reachability.ps1
  pwsh -NoProfile -File etg-test-lab\contracts\test_opcode_reachability.ps1 -Detailed
  pwsh -NoProfile -File etg-test-lab\contracts\test_opcode_reachability.ps1 -SelfTest -Detailed
#>
param(
    [string]$SourceDirectory = '',
    [string]$ParserDirectory = '',
    [switch]$Detailed,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
Set-StrictMode -Version 2.0

# verbatim string | regular/interpolated string | char literal | line comment | block comment
# Alternation order matters: a leftmost match starting at the opening quote or `//` swallows the rest,
# so a `//` inside a string is not read as a comment and a `"` inside a comment is not read as a string.
$Script:BlankPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?s)@"(?:[^"]|"")*"' +
    '|\$?"(?:[^"\\\n]|\\.)*"' +
    "|'(?:[^'\\\n]|\\.)*'" +
    '|//[^\n]*' +
    '|/\*.*?\*/')

# `== Name` | `== Cls.Name` | `case Name:` | `case Cls.Name:`
$Script:TokenPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:==\s*|\bcase\s+)(?:(?:global::)?([A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*)\.)?(Msg[A-Za-z0-9_]*|Message|AckMessage|BonfireMessage|StateMessage|EventMessage|ProjectileMessage|AnimationMessage)\b')

# dispatch by literal value (`case 0x96:`) is a legitimate branch too
$Script:HexTokenPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:==\s*|\bcase\s+)0[xX]([0-9A-Fa-f]{1,2})\b')

$Script:ClassPattern = [System.Text.RegularExpressions.Regex]::new(
    '(?:class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)')

function Get-BlankedText {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    $evaluator = [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        return ($match.Value -replace '[^\n]', ' ')
    }
    return $Script:BlankPattern.Replace($Text, $evaluator)
}

function Get-LineStarts {
    param([string]$Text)
    $starts = New-Object 'System.Collections.Generic.List[int]'
    $starts.Add(0)
    foreach ($m in $Script:LineFeedPattern.Matches($Text)) { $starts.Add($m.Index + 1) }
    return ,$starts
}

function Get-LineNumber {
    param($LineStarts, [int]$Offset)
    $lo = 0
    $hi = $LineStarts.Count - 1
    while ($lo -lt $hi) {
        # [int] casts round-half-to-even, which can leave $mid == $hi and spin forever; floor explicitly.
        $mid = [int][Math]::Floor(($lo + $hi) / 2)
        if ($LineStarts[$mid + 1] -le $Offset) { $lo = $mid + 1 } else { $hi = $mid }
    }
    return $lo + 1
}

function Get-BraceIndex {
    param([string]$Text)
    $opens = New-Object 'System.Collections.Generic.List[int]'
    $closes = @{}
    $stack = New-Object 'System.Collections.Generic.Stack[int]'
    foreach ($m in $Script:BracePattern.Matches($Text)) {
        if ($m.Value -eq '{') { $stack.Push($m.Index); $opens.Add($m.Index) }
        elseif ($stack.Count -gt 0) { $closes[$stack.Pop()] = $m.Index }
    }
    return [pscustomobject]@{ opens = $opens; closes = $closes }
}

function Get-ClassRanges {
    param([string]$Text, $BraceIndex)
    $ranges = New-Object 'System.Collections.Generic.List[object]'
    foreach ($m in $Script:ClassPattern.Matches($Text)) {
        $open = -1
        foreach ($p in $BraceIndex.opens) { if ($p -gt $m.Index) { $open = $p; break } }
        if ($open -lt 0 -or -not $BraceIndex.closes.ContainsKey($open)) { continue }
        $ranges.Add([pscustomobject]@{
            name = $m.Groups[1].Value
            start = [int]$open
            end = [int]$BraceIndex.closes[$open]
        })
    }
    return ,$ranges
}

function Get-EnclosingClass {
    param($Ranges, [int]$Offset, [string]$Fallback)
    $best = $null
    foreach ($r in $Ranges) {
        if ($r.start -lt $Offset -and $Offset -lt $r.end) {
            if ($null -eq $best -or ($r.start -ge $best.start -and $r.end -le $best.end)) { $best = $r }
        }
    }
    if ($null -ne $best) { return $best.name }
    return $Fallback
}

function Get-OpcodeSymbolKey {
    param($Symbols, [string]$ContextClass, [string]$Reference)
    if ([string]::IsNullOrEmpty($Reference)) { return $null }
    if ($Reference.Contains('.')) {
        if ($Symbols.ContainsKey($Reference)) { return $Reference }
        return $null
    }
    $scoped = $ContextClass + '.' + $Reference
    if ($Symbols.ContainsKey($scoped)) { return $scoped }
    $hits = @($Symbols.Keys | Where-Object { $_.EndsWith('.' + $Reference, [StringComparison]::Ordinal) })
    if ($hits.Count -eq 1) { return [string]$hits[0] }
    return $null
}

function Get-AuditSource {
    param([string]$Root, [string]$Name, [hashtable]$Overrides)
    if ($Overrides.ContainsKey($Name)) { return [string]$Overrides[$Name] }
    if (!$Script:AuditFiles.ContainsKey($Name)) { throw "Missing audit source: $Name under $Root" }
    return [IO.File]::ReadAllText($Script:AuditFiles[$Name])
}

$Script:DispatchSpecs = @(
    @{ file='EtgMultiplayerModProtocolIngress.cs'; root='HandleWorldPacket'; owner='ProtocolIngressRoutes'; argc=3; adapter='EtgMultiplayerIngressAdapter.cs' }
    @{ file='EtgMultiplayerWorld.cs'; root='HandleClientWorldPacket'; owner='EtgMultiplayerPlugin'; argc=2 }
    @{ file='EtgMultiplayerSession.cs'; root='' }
)
# Match opcode mentions only where the accepted arm can reach executable work.
# A decision/return alone is a filter, even when its caller stops on true.
function Test-OpcodeArmHandoff($arm) {
    foreach ($node in $arm.DescendantNodesAndSelf()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) {
            if ($node.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                ($node.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
                 $node.Expression.OperatorToken.Text -eq '=')) { return $true }
        }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and
            $node.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { return $true }
    }
    return $false
}
function Get-OpcodeFilterSpans($body) {
    foreach ($node in $body.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) {
            if (!(Test-OpcodeArmHandoff $node.Statement)) { $node.Condition.Span }
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and $node.Expression -and
                  $node.Expression -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                  !@($node.Expression.DescendantNodesAndSelf() | Where-Object {
                      $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                      $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]
                  }).Count) {
            # Returning a comparison computes a decision; it does not handle the message.
            $node.Expression.Span
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
                  !(Test-OpcodeArmHandoff $node)) {
            foreach ($label in $node.Labels) { $label.Span }
        }
    }
}

# A preceding unconditional exit for the same selector/value shadows only later sites.
# Bind constants with Roslyn so aliases compare by value; bind the callee's selector to
# its actual argument so a guard on an unrelated parameter cannot suppress a handoff.
function Get-OpcodeComparisonKey($left, $right, $map, $model) {
    if (!$model -or !$left -or !$right) { return }
    while ($left -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $left = $left.Expression }
    while ($right -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $right = $right.Expression }
    $cancel = [Threading.CancellationToken]::None
    $leftValue = $model.GetConstantValue($left, $cancel)
    $rightValue = $model.GetConstantValue($right, $cancel)
    if ($leftValue.HasValue -eq $rightValue.HasValue) { return }
    if ($leftValue.HasValue) {
        $selectorNode = $right
        $constant = $leftValue.Value
    } else {
        $selectorNode = $left
        $constant = $rightValue.Value
    }
    if ($selectorNode -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
        ($constant -isnot [byte] -and $constant -isnot [int])) { return }
    $selector = $selectorNode.Identifier.ValueText
    if ($null -ne $map) {
        if (!$map.ContainsKey($selector)) { return }
        $selector = $map[$selector]
    }
    return "$selector=$constant"
}
function Get-OpcodeExitKeys($expr, $map, $model, [bool]$whenTrue = $true) {
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) {
        Get-OpcodeExitKeys $expr.Expression $map $model $whenTrue
    } elseif ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -and $expr.OperatorToken.Text -ceq '!') {
        Get-OpcodeExitKeys $expr.Operand $map $model (!$whenTrue)
    } elseif ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax]) {
        $op = $expr.OperatorToken.Text
        if (($whenTrue -and $op -ceq '==') -or (!$whenTrue -and $op -ceq '!=')) {
            Get-OpcodeComparisonKey $expr.Left $expr.Right $map $model
        } elseif (($whenTrue -and $op -ceq '||') -or (!$whenTrue -and $op -ceq '&&')) {
            Get-OpcodeExitKeys $expr.Left $map $model $whenTrue
            Get-OpcodeExitKeys $expr.Right $map $model $whenTrue
        }
    }
}
function Get-OpcodeShadowSpans($node, $blocked, $map, $model) {
    if (!$blocked.Count) { return }
    foreach ($part in $node.DescendantNodesAndSelf()) {
        $key = $null
        if ($part -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and $part.OperatorToken.Text -cin '==','!=') {
            $key = Get-OpcodeComparisonKey $part.Left $part.Right $map $model
        } elseif ($part -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax]) {
            $key = Get-OpcodeComparisonKey $part.Parent.Parent.Expression $part.Value $map $model
        }
        if ($key -and $blocked.ContainsKey($key)) { $part.Span }
    }
}
function Get-OpcodeRouteBodies($Spec, $Tree, $Model = $null, $AdapterTree = $null) {
    if (!$Spec.root) { return }
    $methods = @($Tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq $Spec.owner -and
        $_.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
        $_.Parent.Parent.Name.ToString() -ceq 'EtgMultiplayer'
    })
    $root = @($methods | Where-Object { $_.Identifier.ValueText -ceq $Spec.root })
    if ($root.Count -ne 1 -or !$root[0].Body -or $root[0].ParameterList.Parameters.Count -ne $Spec.argc) {
        throw "DISPATCH_ROUTE_ROOT $($Spec.file)::$($Spec.root) matches=$($root.Count)"
    }
    if ($AdapterTree) {
        $adapterModel = $Script:SemanticModelMethod.Invoke($Model.Compilation, [object[]]@($AdapterTree, $false))
        $entry = @($AdapterTree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $Spec.root -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($entry.Count -ne 1) { throw 'Expected one physical ingress entry' }
        $invocation = $entry[0].Body.Statements[0].Expression
        $bound = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($adapterModel,$invocation,[Threading.CancellationToken]::None).Symbol
        if (!$bound -or $bound.OriginalDefinition.DeclaringSyntaxReferences[0].SyntaxTree -ne $Tree -or $bound.Name -cne $Spec.root) {
            throw 'Physical ingress does not invoke the audited dispatcher'
        }
        $implementation = $bound.TypeArguments[0]
    }

    $routes = [Collections.Generic.List[object]]::new()
    $ignored = [Collections.Generic.List[object]]::new()
    $blocked = @{}
    $items = $root[0].Body.Statements
    for ($i = 0; $i -lt $items.Count; $i++) {
        $line = $items[$i]
        foreach ($span in Get-OpcodeShadowSpans $line $blocked $null $Model) { $ignored.Add($span) }
        $call = $null
        if ($line -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) {
            $call = $line.Condition
            $body = $line.Statement
            if ($body -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $body.Statements.Count -eq 1) {
                $body = $body.Statements[0]
            }
            if ($line.Else -or $body -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -or $body.Expression) {
                continue
            }
        } elseif ($i -eq $items.Count - 1 -and $line -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) {
            $call = $line.Expression # A final unconditional call also consumes the route.
        }
        if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            ($call.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
             ($AdapterTree -and $call.Expression.Expression.ToString() -ceq $root[0].ParameterList.Parameters[0].Identifier.ValueText))) {
            $argsAtSite = $call.ArgumentList.Arguments
            $helperModel = $Model
            $file = $Spec.file
            if ($call.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) {
                $contract = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($Model,$call,[Threading.CancellationToken]::None).Symbol
                $target = $implementation.FindImplementationForInterfaceMember($contract)
                if (!$target -or $target.DeclaringSyntaxReferences[0].SyntaxTree -ne $AdapterTree) { throw "DISPATCH_ROUTE_TARGET $call" }
                $method = $target.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None)
                $name = $method.Identifier.ValueText
                $helperModel = $adapterModel
                $file = $Spec.adapter
            } else {
                $name = $call.Expression.Identifier.ValueText
                $matches = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name -and $_.ParameterList.Parameters.Count -eq $argsAtSite.Count })
                if ($matches.Count -ne 1) { throw "DISPATCH_ROUTE_TARGET $($Spec.file)::$name matches=$($matches.Count)" }
                $method = $matches[0]
            }
            if (!$method.Body) { throw "DISPATCH_ROUTE_TARGET $($Spec.file)::$name has no body" }
            $map = @{}
            for ($j = 0; $j -lt $argsAtSite.Count; $j++) {
                $map[$method.ParameterList.Parameters[$j].Identifier.ValueText] = $argsAtSite[$j].Expression.ToString()
            }
            $routes.Add([pscustomobject]@{ label=$name; body=$method.Body; helper=$true; file=$file
                ignored=@(Get-OpcodeFilterSpans $method.Body) + @(Get-OpcodeShadowSpans $method.Body $blocked $map $helperModel) })
            $steps = $method.Body.Statements
            if ($steps.Count -eq 1 -and $steps[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]) {
                foreach ($key in Get-OpcodeExitKeys $steps[0].Expression $map $helperModel) { $blocked[$key] = $true }
            } elseif ($steps.Count -ge 1 -and $steps[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) {
                $yes = $steps[0].Statement
                if ($yes -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $yes.Statements.Count -eq 1) { $yes = $yes.Statements[0] }
                if ($yes -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and $yes.Expression) {
                    if ($yes.Expression.ToString() -ceq 'true') {
                        foreach ($key in Get-OpcodeExitKeys $steps[0].Condition $map $helperModel) { $blocked[$key] = $true }
                    } elseif ($yes.Expression.ToString() -ceq 'false' -and !$steps[0].Else -and $steps.Count -eq 2 -and
                        $steps[1] -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and
                        $steps[1].Expression -and $steps[1].Expression.ToString() -ceq 'true') {
                        # The filter is true only on the opposite of this early false return.
                        foreach ($key in Get-OpcodeExitKeys $steps[0].Condition $map $helperModel $false) { $blocked[$key] = $true }
                    }
                }
            }
        } else {
            foreach ($key in Get-OpcodeExitKeys $call $null $Model) { $blocked[$key] = $true }
        }
    }
    [pscustomobject]@{ label=$Spec.root; body=$root[0].Body; ignored=@($ignored.ToArray()) + @(Get-OpcodeFilterSpans $root[0].Body); helper=$false }
    $routes
}
function Invoke-OpcodeReachabilityCheck {
    param([string]$Root, [hashtable]$Overrides = @{})
    $docs = @{}
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $names = @($Script:AuditFiles.Keys) + @($Overrides.Keys)
    foreach ($name in @($names | Sort-Object -Unique)) {
        $raw = Get-AuditSource $Root $name $Overrides
        if ($raw.Length -gt 0 -and $raw[0] -eq [char]0xFEFF) { $raw = $raw.Substring(1) }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw)
        $syntaxErrors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
        if ($syntaxErrors.Count -gt 0) { throw ("invalid C# syntax: " + $name + ": " + $syntaxErrors[0]) }
        $trees.Add($tree)
        $clean = Get-BlankedText $raw
        $doc = [pscustomobject]@{
            name = $name
            tree = $tree
            clean = $clean
            lines = (Get-LineStarts $raw)
            braces = (Get-BraceIndex $clean)
            ranges = $null
            defaultClass = [IO.Path]::GetFileNameWithoutExtension($name)
        }
        $doc.ranges = Get-ClassRanges $clean $doc.braces
        if ($doc.ranges.Count -gt 0) { $doc.defaultClass = $doc.ranges[0].name }
        $docs[$name] = $doc
    }

    # Constant binding needs every source tree, including dependencies without a Msg*/Message name.
    # Missing game references are not a product build; an unresolved opcode still fails below.
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        'OpcodeReachability', $trees, $Script:ConstantReferences)
    $declarations = New-Object 'System.Collections.Generic.List[object]'
    foreach ($key in @($docs.Keys | Sort-Object)) {
        $doc = $docs[$key]
        $model = $Script:SemanticModelMethod.Invoke($compilation, [object[]]@($doc.tree, $false))
        foreach ($field in $doc.tree.GetRoot().DescendantNodes()) {
            if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
                $field.Declaration.Type.ToString() -ne 'byte' -or
                @($field.Modifiers | Where-Object { $_.ValueText -eq 'const' }).Count -eq 0) { continue }
            foreach ($variable in $field.Declaration.Variables) {
                $symbol = $variable.Identifier.ValueText
                $meduziMessage = $field.Parent.Identifier.ValueText -ceq 'MeduziPresentationWire' -and
                    $symbol -cin @('StateMessage','EventMessage','ProjectileMessage','AnimationMessage')
                if (-not $symbol.StartsWith('Msg', [StringComparison]::Ordinal) -and
                    $symbol -cne 'Message' -and $symbol -cne 'AckMessage' -and $symbol -cne 'BonfireMessage' -and !$meduziMessage) { continue }
                $bound = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol(
                    $model, $variable, [Threading.CancellationToken]::None)
                $value = $null
                $rhs = if ($null -eq $variable.Initializer) { '<missing>' } else { $variable.Initializer.Value.ToString() }
                $literal = $null -ne $variable.Initializer -and
                    $variable.Initializer.Value -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]
                if ($null -ne $bound -and $bound.HasConstantValue -and $bound.ConstantValue -is [byte]) {
                    $value = [int]$bound.ConstantValue
                }
                $declarations.Add([pscustomobject]@{
                    file = $doc.name
                    line = (Get-LineNumber $doc.lines $variable.Span.Start)
                    name = $symbol
                    className = (Get-EnclosingClass $doc.ranges $variable.Span.Start $doc.defaultClass)
                    value = $value
                    aliasBase = $(if ($literal -and $null -ne $value) { '' } else { $rhs })
                })
            }
        }
    }
    if ($declarations.Count -eq 0) { throw "no 'const byte Msg*' declarations found under $Root" }

    # ---- resolved values and fail-closed unresolved constants -------------------------------------
    $symbols = @{}
    $unresolvedAliases = New-Object 'System.Collections.Generic.List[object]'
    $declaredKeys = @{}
    foreach ($d in $declarations) {
        $key = $d.className + '.' + $d.name
        if ($declaredKeys.ContainsKey($key)) { throw ("ambiguous opcode declaration: " + $key) }
        $declaredKeys[$key] = $true
        if ($null -eq $d.value) { $unresolvedAliases.Add($d); continue }
        $symbols[$key] = [pscustomobject]@{
            value = [int]$d.value
            kind = $(if ($d.aliasBase) { 'alias->' + $d.aliasBase } else { 'literal' })
        }
    }

    $domains = New-Object 'System.Collections.Generic.List[object]'
    foreach ($spec in $Script:DispatchSpecs) {
        if (-not $docs.ContainsKey($spec.file)) { throw ("dispatch chain file not found under " + $Root + ": " + $spec.file) }
        $doc = $docs[$spec.file]
        $bodies = if ($spec.root) {
                $routeModel = $Script:SemanticModelMethod.Invoke($compilation, [object[]]@($doc.tree, $false))
                $adapterTree = if ($spec.ContainsKey('adapter')) { $docs[$spec.adapter].tree }
                Get-OpcodeRouteBodies $spec $doc.tree $routeModel $adapterTree
            }
            else { [pscustomobject]@{ label='control-domain (whole file)'; body=$doc.tree.GetRoot(); ignored=@(); helper=$false } }
        foreach ($body in $bodies) {
            $source = if ($body.helper) { $docs[$body.file] } else { $doc }
            $start = $body.body.Span.Start
            $end = $body.body.Span.End - 1
            $domains.Add([pscustomobject]@{
                file=$source.name; label=$body.label; start=$start; end=$end
                startLine=(Get-LineNumber $source.lines $start); endLine=(Get-LineNumber $source.lines $end)
                ignored=$body.ignored; helper=$body.helper; statements=$body.body
            })
        }
    }
    $evidence = @{}
    $unresolvedTokens = New-Object 'System.Collections.Generic.List[object]'
    $tokenCount = 0
    foreach ($domain in $domains) {
        $doc = $docs[$domain.file]
        $text = $doc.clean.Substring($domain.start, $domain.end - $domain.start + 1)
        $aliases = @{}
        foreach ($using in $doc.tree.GetRoot().DescendantNodes()) {
            if ($using -is [Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax] -and $using.Alias) {
                $aliases[$using.Alias.Name.Identifier.ValueText] = $using.Name.ToString().Split('.')[-1]
            }
        }
        $before = $tokenCount
        $model = $Script:SemanticModelMethod.Invoke($compilation,[object[]]@($doc.tree,$false))
        foreach ($condition in $domain.statements.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and $_.OperatorToken.Text -eq '==' -and
            $_.Left.ToString() -ceq 'type' -and $_.Right -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]
        }) {
            if ($Script:TokenPattern.IsMatch($condition.ToString()) -or @($domain.ignored | Where-Object { $_.Contains($condition.SpanStart) }).Count) { continue }
            $constant = $model.GetConstantValue($condition.Right, [Threading.CancellationToken]::None)
            if (!$constant.HasValue -or $constant.Value -isnot [byte]) { continue }
            $value = [int]$constant.Value
            if (!$evidence.ContainsKey($value)) { $evidence[$value] = [Collections.Generic.List[object]]::new() }
            $tokenCount++
            $evidence[$value].Add([pscustomobject]@{file=$domain.file; line=(Get-LineNumber $doc.lines $condition.SpanStart)
                symbol=$condition.Right.Name.ToString(); reference=$condition.Right.ToString(); isAlias=$false})
        }
        foreach ($m in $Script:TokenPattern.Matches($text)) {
            $absolute = $domain.start + $m.Index
            if (@($domain.ignored | Where-Object { $_.Contains($absolute) }).Count) { continue }
            $tokenCount++
            $qualifier = $m.Groups[1].Value
            if ($aliases.ContainsKey($qualifier)) { $qualifier = $aliases[$qualifier] }
            elseif ($qualifier.Contains('.')) { $qualifier = $qualifier.Split('.')[-1] }
            if ($m.Groups[2].Value -cin @('StateMessage','EventMessage','ProjectileMessage','AnimationMessage') -and
                $qualifier -cne 'MeduziPresentationWire') { $tokenCount--; continue }
            $reference = if ($qualifier) { $qualifier + '.' + $m.Groups[2].Value } else { $m.Groups[2].Value }
            $contextClass = Get-EnclosingClass $doc.ranges $absolute $doc.defaultClass
            if (!$qualifier -and $domain.helper) {
                $node = $doc.tree.GetRoot().FindToken(($domain.start + $m.Groups[2].Index),$false).Parent
                $binding = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$node,[Threading.CancellationToken]::None).Symbol
                if ($binding) { $contextClass = $binding.ContainingType.Name }
            }
            $key = Get-OpcodeSymbolKey -Symbols $symbols -ContextClass $contextClass -Reference $reference
            $isAlias = ($null -ne $key) -and ($symbols[$key].kind -ne 'literal')
            $site = [pscustomobject]@{
                file = $domain.file
                line = (Get-LineNumber $doc.lines $absolute)
                symbol = $m.Groups[2].Value
                reference = $reference
                isAlias = $isAlias
            }
            if ($null -eq $key) { $unresolvedTokens.Add($site); continue }
            $value = [int]$symbols[$key].value
            if (-not $evidence.ContainsKey([int]$value)) { $evidence[[int]$value] = New-Object 'System.Collections.Generic.List[object]' }
            $evidence[[int]$value].Add($site)
        }
        foreach ($m in $Script:HexTokenPattern.Matches($text)) {
            $absolute = $domain.start + $m.Index
            if (@($domain.ignored | Where-Object { $_.Contains($absolute) }).Count) { continue }
            $tokenCount++
            $value = [Convert]::ToInt32($m.Groups[1].Value, 16)
            if (-not $evidence.ContainsKey($value)) { $evidence[$value] = New-Object 'System.Collections.Generic.List[object]' }
            $evidence[$value].Add([pscustomobject]@{
                file = $domain.file
                line = (Get-LineNumber $doc.lines ($domain.start + $m.Index))
                symbol = ('0x' + $m.Groups[1].Value)
                reference = ('0x' + $m.Groups[1].Value)
                isAlias = $false
            })
        }
        # Read-only filters need not contribute a dispatch token.
    }

    # ---- declared values vs reachable values -------------------------------------------------------
    $declaredValues = @{}
    foreach ($d in $declarations) {
        if ($null -eq $d.value) { continue }
        $v = [int]$d.value
        if (-not $declaredValues.ContainsKey($v)) { $declaredValues[$v] = New-Object 'System.Collections.Generic.List[object]' }
        $declaredValues[$v].Add($d)
    }
    $unreachable = New-Object 'System.Collections.Generic.List[object]'
    $retired = New-Object 'System.Collections.Generic.List[int]'
    # Existing #1458 receive-only reservations have no business handoff.
    $retiredNames = @{4='MsgSessionStart';5='MsgFloorSync'}
    foreach ($v in @($declaredValues.Keys | Sort-Object)) {
        if ($retiredNames.ContainsKey([int]$v) -and
            !@($declaredValues[[int]$v] | Where-Object name -CNE $retiredNames[[int]$v]).Count) {
            $retired.Add([int]$v)
            $evidence.Remove([int]$v)
            continue
        }
        if ($evidence.ContainsKey([int]$v)) { continue }
        $unreachable.Add([pscustomobject]@{ value = [int]$v; declarations = $declaredValues[[int]$v] })
    }

    return [pscustomobject]@{
        root = $Root
        domains = $domains
        declarations = $declarations
        declaredValues = $declaredValues
        evidence = $evidence
        unreachable = $unreachable
        retired = $retired
        unresolvedAliases = $unresolvedAliases
        unresolvedTokens = $unresolvedTokens
        tokenCount = $tokenCount
    }
}

function Write-OpcodeReachabilityReport {
    param($Result, [switch]$Detailed)

    Write-Output 'OPCODE_REACHABILITY_DOMAINS'
    foreach ($d in $Result.domains) {
        Write-Output ('  ' + $d.label.PadRight(34) + ' ' + $d.file + ':' + $d.startLine + '-' + $d.endLine)
    }
    $pairs = $Result.declarations.Count
    $aliasCount = @($Result.declarations | Where-Object { $_.aliasBase }).Count
    $values = $Result.declaredValues.Count
    Write-Output ('OPCODE_REACHABILITY_DECLARED pairs=' + $pairs + ' values=' + $values + ' aliases=' + $aliasCount + ' domainTokens=' + $Result.tokenCount)

    foreach ($a in $Result.unresolvedAliases) {
        Write-Output ('OPCODE_REACHABILITY_ALIAS_UNRESOLVED ' + $a.file + ':' + $a.line + ' ' + $a.name + ' = ' + $a.aliasBase)
    }
    foreach ($t in $Result.unresolvedTokens) {
        Write-Output ('OPCODE_REACHABILITY_TOKEN_UNRESOLVED ' + $t.file + ':' + $t.line + ' ' + $t.reference)
    }
    foreach ($v in $Result.retired) {
        Write-Output ('OPCODE_REACHABILITY_RETIRED_RECEIVE_ONLY 0x' + $v.ToString('x2'))
    }
    foreach ($u in $Result.unreachable) {
        $names = @($u.declarations | ForEach-Object { $_.className + '.' + $_.name + ' (' + $_.file + ':' + $_.line + ')' }) -join ', '
        Write-Output ('OPCODE_REACHABILITY_UNREACHABLE 0x' + ([int]$u.value).ToString('x2') + ' ' + $names)
    }
    if ($Detailed) {
        foreach ($v in @($Result.declaredValues.Keys | Sort-Object)) {
            $v = [int]$v
            $names = @($Result.declaredValues[$v] | ForEach-Object {
                $text = $_.className + '.' + $_.name
                if ($_.aliasBase) { $text += ' = ' + $_.aliasBase }
                $text + ' @' + $_.file + ':' + $_.line
            }) -join ' ; '
            if ($v -in $Result.retired) { continue }
            $sites = $Result.evidence[$v]
            if ($null -eq $sites) { $sites = @() }
            if ($sites.Count -eq 0) {
                Write-Output ('  0x' + $v.ToString('x2') + ' UNREACHABLE ' + $names)
                continue
            }
            $hit = @($sites | ForEach-Object { $_.reference + ' @' + $_.file + ':' + $_.line }) -join ' , '
            Write-Output ('  0x' + $v.ToString('x2') + ' reachable ' + $names + ' <- ' + $hit + ' (sites=' + $sites.Count + ')')
        }
    }
    Write-Output ('OPCODE_REACHABILITY declared=' + $pairs + ' values=' + $values + ' reachable=' + ($values - $Result.unreachable.Count - $Result.retired.Count) + ' retired=' + $Result.retired.Count + ' unreachable=' + $Result.unreachable.Count + ' domains=' + $Result.domains.Count)
}

# --------------------------------------------------------------------------------------------------
# Transport policy table (plan 9.2/9.3).  EtgMultiplayerTransportPolicy.cs is the one table that
# P3 will send from, and right now it is data with no runtime consumer: exactly the shape that rots.
# This section keeps it honest while it waits:
#
#   * the live table (`LiveChannelFor`) must stay the pre-migration classification, value for value, so
#     P1.3 cannot change which channel a message travels on by accident; every live row carries the
#     message name in a trailing comment, and that name must be declared as `const byte Msg*` with a
#     value equal to the row's literal - so the table cannot drift away from the code it describes;
#   * every table row must name a real declared opcode value, values must be unique, no row may exist
#     for the world envelope (the envelope is stripped before classification), lane count/weights and
#     the channel->lane map must match the plan's numbers, the delivery kind must respect the plan's
#     rules (Bulk keeps buffered Reliable, Control never takes plain Reliable, State stays
#     UnreliableNoDelay, bare Unreliable is not used at all), and the rows that deliberately target a
#     different channel than the live classification must be exactly the pinned list - that list is the
#     P3 audit checklist, so changing it has to be a deliberate edit here.
$Script:PolicyLiveRowPattern = [System.Text.RegularExpressions.Regex]::new(
    'innerType\s*==\s*0[xX]([0-9A-Fa-f]{1,2})\s*\)?\s*//\s*(Msg[A-Za-z0-9_]*)')

$Script:PolicyReturnPattern = [System.Text.RegularExpressions.Regex]::new(
    'return\s+ChannelId\.([A-Za-z]+)\s*;')

$Script:PolicySymbolCommentPattern = [System.Text.RegularExpressions.Regex]::new(
    '//\s*(Msg[A-Za-z0-9_]*|[A-Za-z_][A-Za-z0-9_]*\.(?:Message|AckMessage|BonfireMessage))\b')

$Script:PolicyLaneCasePattern = [System.Text.RegularExpressions.Regex]::new(
    'case\s+ChannelId\.([A-Za-z]+)\s*:\s*return\s+TransportLane\.([A-Za-z]+)\s*;')

$Script:PolicyLaneWeightsPattern = [System.Text.RegularExpressions.Regex]::new(
    'LaneWeights\s*=\s*new\s+ushort\[\]\s*\{\s*([0-9]+)\s*,\s*([0-9]+)\s*,\s*([0-9]+)\s*,\s*([0-9]+)\s*\}')

$Script:PolicyLaneCountPattern = [System.Text.RegularExpressions.Regex]::new(
    'LaneCount\s*=\s*([0-9]+)\s*;')

function Invoke-TransportPolicyCheck {
    param([string]$Root, $Reachability, [hashtable]$Overrides = @{})

    $reasons = New-Object 'System.Collections.Generic.List[string]'
    $rows = New-Object 'System.Collections.Generic.List[object]'
    $liveRows = New-Object 'System.Collections.Generic.List[object]'
    $deltas = New-Object 'System.Collections.Generic.List[object]'
    $planned = New-Object 'System.Collections.Generic.List[object]'
    $declaredCount = 0
    if ($null -ne $Reachability -and $null -ne $Reachability.declaredValues) { $declaredCount = $Reachability.declaredValues.Count }
    $empty = [pscustomobject]@{
        rows = $rows; liveRows = $liveRows; deltas = $deltas; planned = $planned
        auditedCount = 0; declaredCount = $declaredCount; reasons = $reasons
    }

    $path = $Script:AuditFiles['EtgMultiplayerTransportPolicy.cs']
    if (!$path -or -not (Test-Path -LiteralPath $path -PathType Leaf)) {
        $reasons.Add('policy-file-missing ' + $path)
        return $empty
    }
    $raw = Get-AuditSource $Root 'EtgMultiplayerTransportPolicy.cs' $Overrides
    if ($raw.Length -gt 0 -and $raw[0] -eq [char]0xFEFF) { $raw = $raw.Substring(1) }
    $lines = [regex]::Split($raw, '\r?\n')

    # ---- live classification: group the `innerType == 0xNN // Msg*` rows by the `return` that ends them
    $liveStart = -1
    $liveEnd = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($liveStart -lt 0 -and $lines[$i].Contains('LiveChannelFor(byte innerType)')) { $liveStart = $i; continue }
        if ($liveStart -ge 0 -and $lines[$i] -match '^\s*return\s+ChannelId\.Event\s*;') { $liveEnd = $i; break }
    }
    if ($liveStart -lt 0 -or $liveEnd -lt 0) {
        $reasons.Add('policy-live-body-missing LiveChannelFor(byte innerType) .. return ChannelId.Event;')
    }
    else {
        $pending = New-Object 'System.Collections.Generic.List[object]'
        for ($i = $liveStart; $i -le $liveEnd; $i++) {
            $line = $lines[$i]
            if ($line -match '^\s*//') { continue }
            $rowMatch = $Script:PolicyLiveRowPattern.Match($line)
            if ($rowMatch.Success) {
                $pending.Add([pscustomobject]@{
                    line = ($i + 1)
                    value = [Convert]::ToInt32($rowMatch.Groups[1].Value, 16)
                    name = $rowMatch.Groups[2].Value
                })
                continue
            }
            if ($line -match 'innerType\s*==') {
                # A live row without its name comment: the drift check below cannot judge it, so say so.
                $reasons.Add('policy-live-row ' + 'EtgMultiplayerTransportPolicy.cs:' + ($i + 1) + ' has no "// Msg*" comment: ' + $line.Trim())
            }
            $setMatch = $Script:PolicyReturnPattern.Match($line)
            if ($setMatch.Success) {
                foreach ($p in $pending) {
                    $liveRows.Add([pscustomobject]@{
                        set = $setMatch.Groups[1].Value; value = $p.value; name = $p.name; line = $p.line
                    })
                }
                $pending.Clear()
            }
        }
        foreach ($p in $pending) {
            $reasons.Add('policy-live-row-unassigned 0x' + $p.value.ToString('x2') + ' ' + $p.name + ' at line ' + $p.line)
        }
    }

    # Pinned live classification: the pre-migration sets, exactly as EtgMultiplayerMod.cs had them.
    $expectedLive = @{
        State = @(0x01, 0x10, 0x30, 0x35, 0x79)
        Bulk = @(0x0E, 0x4D, 0x4E, 0x4F)
        Control = @(0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB)
    }
    foreach ($duplicate in @($liveRows | Group-Object value | Where-Object { $_.Count -gt 1 })) {
        $reasons.Add('policy-live-duplicate 0x' + ([int]$duplicate.Name).ToString('x2') + ' classified ' + $duplicate.Count + ' times')
    }
    foreach ($set in @('State', 'Bulk', 'Control')) {
        $actual = @($liveRows | Where-Object { $_.set -eq $set } | ForEach-Object { [int]$_.value } | Sort-Object -Unique)
        $want = @($expectedLive[$set] | Sort-Object -Unique)
        if (($actual -join ',') -ne ($want -join ',')) {
            $actualText = (($actual | ForEach-Object { '0x' + $_.ToString('x2') }) -join ',')
            $wantText = (($want | ForEach-Object { '0x' + $_.ToString('x2') }) -join ',')
            $reasons.Add('policy-live-set ' + $set + ' is ' + $actualText + ' but the pre-migration classification was ' + $wantText)
        }
    }

    $declaredByName = @{}
    foreach ($d in $Reachability.declarations) {
        if ($null -eq $d.value) { continue }
        if (-not $declaredByName.ContainsKey($d.name)) { $declaredByName[$d.name] = New-Object 'System.Collections.Generic.List[int]' }
        $declaredByName[$d.name].Add([int]$d.value)
    }
    foreach ($row in $liveRows) {
        if (-not $declaredByName.ContainsKey($row.name)) {
            $reasons.Add('policy-live-name ' + $row.name + ' (line ' + $row.line + ') is not declared as a const byte Msg* under src')
            continue
        }
        $values = @($declaredByName[$row.name])
        if (-not ($values -contains [int]$row.value)) {
            $declaredText = (@($values | ForEach-Object { $_.ToString('x2') }) -join '/')
            $reasons.Add('policy-live-drift 0x' + ([int]$row.value).ToString('x2') + ' // ' + $row.name + ' but ' + $row.name + ' is declared 0x' + $declaredText)
        }
    }

    # ---- the target table rows -------------------------------------------------------------------
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw)
    $tableVariables = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Type.ToString() -eq 'TransportOpcodePolicy[]'
    } | ForEach-Object { $_.Declaration.Variables } | Where-Object { $_.Identifier.ValueText -eq 'Table' })
    if ($tableVariables.Count -ne 1 -or $null -eq $tableVariables[0].Initializer -or
        $tableVariables[0].Initializer.Value -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ArrayCreationExpressionSyntax] -or
        $null -eq $tableVariables[0].Initializer.Value.Initializer) {
        $reasons.Add('policy-table-shape expected one initialized TransportOpcodePolicy[] Table')
    }
    else {
        foreach ($entry in $tableVariables[0].Initializer.Value.Initializer.Expressions) {
            $line = $entry.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            if ($entry -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                $entry.Expression.ToString() -cne 'Row' -or $entry.ArgumentList.Arguments.Count -ne 5) {
                $reasons.Add('policy-row-shape EtgMultiplayerTransportPolicy.cs:' + $line + ' expected five Row arguments')
                continue
            }
            $args = @($entry.ArgumentList.Arguments | ForEach-Object { $_.Expression })
            $shape = $args[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and
                $args[0].Token.Value -is [int] -and $args[0].Token.Value -ge 0 -and $args[0].Token.Value -le 255 -and
                $args[4] -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and
                $args[4].Token.Value -is [string] -and -not [string]::IsNullOrEmpty($args[4].Token.ValueText)
            $types = @('ChannelId', 'DeliveryKind', 'TransportPolicySource')
            $members = @(
                @('State', 'Control', 'Event', 'Bulk'),
                @('Unreliable', 'UnreliableNoDelay', 'Reliable', 'ReliableNoNagle'),
                @('Audited', 'Planned')
            )
            for ($at = 1; $at -le 3; $at++) {
                if ($args[$at] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                    $args[$at].Expression.ToString() -cne $types[$at - 1] -or
                    $members[$at - 1] -cnotcontains $args[$at].Name.Identifier.ValueText) { $shape = $false }
            }
            if (-not $shape) {
                $reasons.Add('policy-row-shape EtgMultiplayerTransportPolicy.cs:' + $line + ' expected byte literal, enum members and a name literal')
                continue
            }
            $endLine = $entry.GetLocation().GetLineSpan().EndLinePosition.Line
            $comment = $Script:PolicySymbolCommentPattern.Match($lines[$endLine])
            $rows.Add([pscustomobject]@{
                line = $line
                value = [int]$args[0].Token.Value
                channel = $args[1].Name.Identifier.ValueText
                delivery = $args[2].Name.Identifier.ValueText
                source = $args[3].Name.Identifier.ValueText
                name = $(if ($comment.Success) { $comment.Groups[1].Value } else { $args[4].Token.ValueText })
                runtimeName = $args[4].Token.ValueText
            })
        }
    }
    if ($rows.Count -eq 0) { $reasons.Add('policy-table-empty no Row(0xNN, ...) entries found') }

    $envelopeValues = @()
    if ($declaredByName.ContainsKey('MsgWorldEnvelope')) { $envelopeValues = @($declaredByName['MsgWorldEnvelope']) }
    $seen = @{}
    foreach ($row in $rows) {
        $value = [int]$row.value
        if (-not $Reachability.declaredValues.ContainsKey($value)) {
            $reasons.Add('policy-ghost 0x' + $value.ToString('x2') + ' ' + $row.name + ' is not a declared opcode value')
        }
        if ($seen.ContainsKey($value)) {
            $reasons.Add('policy-duplicate 0x' + $value.ToString('x2') + ' at line ' + $row.line + ' and line ' + $seen[$value].line)
        }
        else { $seen[$value] = $row }
        if ($envelopeValues -contains $value) {
            $reasons.Add('policy-envelope-row 0x' + $value.ToString('x2') + ' ' + $row.name + ' classifies the envelope, which is stripped before InnerTypeOf')
        }
        if ($row.delivery -eq 'Unreliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' uses bare Unreliable; plan 9.5 lists it as unused')
        }
        if ($row.channel -eq 'Bulk' -and $row.delivery -ne 'Reliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Bulk/' + $row.delivery + '; bulk transactions keep buffered Reliable')
        }
        if ($row.channel -eq 'Control' -and $row.delivery -eq 'Reliable') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Control/Reliable; control traffic must not wait on Nagle')
        }
        if ($row.channel -eq 'State' -and $row.delivery -ne 'UnreliableNoDelay') {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is State/' + $row.delivery + '; state snapshots stay UnreliableNoDelay')
        }
        # B5 is an expiring visual observation with application redundancy and deduplication,
        # not a transaction. Keep this exception bound to its declared wire symbol.
        $expiringVisual = $value -eq 0xB5 -and $row.name -eq 'EnemyExplosionWire.Message' -and
            @($Reachability.declarations | Where-Object {
                $_.className -eq 'EnemyExplosionWire' -and $_.name -eq 'Message' -and $_.value -eq $value
            }).Count -eq 1 -and
            $row.delivery -eq 'UnreliableNoDelay' -and $row.source -eq 'Audited'
        if ($row.channel -eq 'Event' -and ($row.delivery -eq 'Unreliable' -or $row.delivery -eq 'UnreliableNoDelay') -and -not $expiringVisual) {
            $reasons.Add('policy-delivery 0x' + $value.ToString('x2') + ' is Event/' + $row.delivery + '; events carry application transactions')
        }
        if (@('Audited', 'Planned') -notcontains $row.source) {
            $reasons.Add('policy-source 0x' + $value.ToString('x2') + ' has source ' + $row.source)
        }
    }

    # ---- P3 coverage: every declared opcode except the envelope needs a row ------------------------
    # The envelope is the one value that must NOT be classified (it is stripped before InnerTypeOf), so
    # 130 declared values leave exactly 129 rows.  While the table was still growing this was an
    # informational count; P3 closes it, and a declared opcode without a policy is now a hard failure -
    # the send boundary would have to reject real traffic it cannot classify.
    $covered = @{}
    foreach ($row in $rows) { $covered[[int]$row.value] = $true }
    # #1458: 0x04 MsgSessionStart and 0x05 MsgFloorSync are retired receive-only legacy opcodes with no outbound sender.
    $retiredReceiveOnlyValues = @(0x04, 0x05)
    $missingRows = New-Object 'System.Collections.Generic.List[string]'
    foreach ($key in @($Reachability.declaredValues.Keys | Sort-Object)) {
        if ($envelopeValues -contains $key -or $retiredReceiveOnlyValues -contains $key) { continue }
        if (-not $covered.ContainsKey([int]$key)) { $missingRows.Add('0x' + ([int]$key).ToString('x2')) }
    }
    if ($missingRows.Count -gt 0) {
        $reasons.Add('policy-coverage ' + $missingRows.Count + ' declared opcodes have no row: ' +
            ($missingRows -join ','))
    }

    foreach ($lane in @(
        [pscustomobject]@{ channel = 'State'; lane = 'State' }
        [pscustomobject]@{ channel = 'Control'; lane = 'Control' }
        [pscustomobject]@{ channel = 'Event'; lane = 'Event' }
        [pscustomobject]@{ channel = 'Bulk'; lane = 'Bulk' }
    )) {
        $caseMatch = $null
        foreach ($m in $Script:PolicyLaneCasePattern.Matches($raw)) {
            if ($m.Groups[1].Value -ne $lane.channel) { continue }
            $caseMatch = $m
            break
        }
        if ($null -eq $caseMatch) {
            $reasons.Add('policy-lane-map-missing ' + $lane.channel + ' has no case in LaneOf')
            continue
        }
        if ($caseMatch.Groups[2].Value -ne $lane.lane) {
            $reasons.Add('policy-lane-map ' + $lane.channel + ' -> ' + $caseMatch.Groups[2].Value + ' but the plan gives it ' + $lane.lane)
        }
    }
    $weights = $Script:PolicyLaneWeightsPattern.Match($raw)
    if (-not $weights.Success) { $reasons.Add('policy-lane-weights-missing LaneWeights literal not found') }
    elseif (($weights.Groups[1].Value + ',' + $weights.Groups[2].Value + ',' + $weights.Groups[3].Value + ',' + $weights.Groups[4].Value) -ne '4,8,4,1') {
        $reasons.Add('policy-lane-weights changed: ' + $weights.Value.Trim())
    }
    $laneCount = $Script:PolicyLaneCountPattern.Match($raw)
    if (-not $laneCount.Success -or $laneCount.Groups[1].Value -ne '4') {
        $reasons.Add('policy-lane-count changed: ' + $laneCount.Value.Trim())
    }

    # ---- live vs target: the pinned P3 audit list ------------------------------------------------
    $liveByValue = @{}
    foreach ($row in $liveRows) { $liveByValue[[int]$row.value] = $row.set }
    foreach ($row in @($rows | Sort-Object value)) {
        $live = 'Event'
        if ($liveByValue.ContainsKey([int]$row.value)) { $live = [string]$liveByValue[[int]$row.value] }
        if ($live -ne $row.channel) {
            $deltas.Add([pscustomobject]@{
                value = [int]$row.value; live = $live; target = $row.channel; source = $row.source; name = $row.name
            })
        }
    }
    $expectedDeltas = @{
        # C399 (3ad8f1fc): replaceable pose batch explicitly joins audited State/UnreliableNoDelay.
        0x0A = 'State'
        # C405 (199e2b53): host blank-cap control is audited Control/ReliableNoNagle.
        0xFF = 'Control'
        0x0B = 'Control'; 0x0C = 'Control'; 0x0D = 'Control'; 0x14 = 'Control'; 0x16 = 'Control'
        0x19 = 'Control'; 0x49 = 'Control'; 0x7E = 'Control'; 0x83 = 'Control'; 0x86 = 'Control'
        0xAE = 'Control'; 0x17 = 'Bulk'; 0x4B = 'Bulk'; 0x4C = 'Bulk'; 0x7B = 'State'
        # MsgPlayerShots moved from Event/ReliableNoNagle to State/UnreliableNoDelay to prevent HOL blocking under heavy gunfire.
        0x77 = 'State'
        # Existing revisions 84/86/87 author complete replaceable enemy warning snapshots.
        0xB0 = 'State'; 0xB1 = 'State'; 0xB2 = 'State'
        # Protocol 94: bounded, retryable NPC journal fragments share the existing Bulk lane.
        0xB3 = 'Bulk'; 0xB4 = 'Bulk'
        # Protocol 97: complete, replaceable native intro-eye observations.
        0xB6 = 'State'
        # Protocol 107: complete, replaceable native Gull corpse/crow observations.
        0xB7 = 'State'
        # R87: periodic replaceable room lighting and atomic visual snapshots.
        # Incomplete chunks never draw; newer sequences replace lost snapshots.
        0xB8 = 'State'; 0xB9 = 'State'; 0xBA = 'State'; 0xBB = 'State'; 0xBC = 'State'
        # Cannonbalrog smoke is an atomic, expiring visual snapshot, not a transaction.
        0xBD = 'State'
        0xBE = 'State'
        # Audio storage acknowledgements and reflection handoff transport are control traffic.
        # This pins the current table's deliberate classification, not the legacy fallback.
        0xC0 = 'Control'; 0xC1 = 'Control'
        # #240: the per-instance enemy health mirror is replaceable state (a lost delta is repaired
        # by the next 1 s snapshot and a per-entity seq rejects reordering), so the audited table
        # puts it on the State lane while the legacy classification would still fall back to Event.
        0xC2 = 'State'
        # #203: the Tarnisher vfx/shadow child-phase mirror is replaceable state too (a lost tick is
        # repaired by the next 10 Hz snapshot and a per-entity/per-track seq rejects reordering), so
        # the audited table puts 0xC3 on the State lane while the legacy classification falls back to Event.
        0xC3 = 'State'
        # #207: the SnakeGuy vfx child-animation phase is replaceable state too (a lost change is
        # repaired by the 30-frame heartbeat, and the per-entity seq rejects reordering), so the
        # audited table puts 0xC4 on the State lane while the legacy classification falls back to Event.
        0xC4 = 'State'
        # #193: audited table puts 0xC6 (DynamiteGuy vfx/spark child pose) on the State lane.
        0xC6 = 'State'
        0xC8 = 'State'
        0xD5 = 'State'
        # #94: BossDialogue's existing State-lane row needs its deliberate legacy delta.
        0xD6 = 'State'
        0x26 = 'State'
        0x27 = 'State'
        0x28 = 'State'
        0x2A = 'State'
        0x2B = 'State'
        0x2C = 'State'
        0x2D = 'State'
        0x2E = 'State'
        # #643: periodic scarf meshes repair a lost state sample.
        0xDB = 'State'
        0x65 = 'State'
        0x66 = 'State'
        0x68 = 'State'
        0x7F = 'State'
        # #1458: BabyDragun 10 Hz replaceable pose split onto State/UnreliableNoDelay; 0xF4 keeps Birth/Terminal on Event/ReliableNoNagle.
        0x6F = 'State'
        # #614/#615/#616/#619-#622/#1458: PastScene state is latest-value overwrite on State/UnreliableNoDelay; 0xFA keeps control kinds on Event/ReliableNoNagle.
        0xF5 = 'State'
        # #616: cosmic material state moved off the drill candidate's 0xF8.
        0xFC = 'State'
        # #513: actual reinforcement VFX snapshots use an independent State lane.
        0xFD = 'State'
        0xFE = 'State'; 0xD9 = 'State'
        # #564: reset receipts use the existing reliable Control lane.
        0xF1 = 'Control'
        # #529: half-second Spice samples repair a lost state packet.
        0xEB = 'State'
        # #487: periodic ghost-shot samples repair a lost state packet on their own opcode.
        0xE3 = 'State'
        # 当前策略中已有的可替换 State 通道；只同步审计清单，不改实际 lane/delivery。
        0xC9 = 'State'; 0xCA = 'State'; 0xCD = 'State'
        0xCF = 'State'; 0xD0 = 'State'; 0xD2 = 'State'; 0xD4 = 'State'
        0x1D = 'State'
        # P3 审计定版（§9.3 覆盖面补齐，2026-09-28）：下面 37 条是 61 个"迁移前靠 Event 兜底"的 opcode 里
        # 审计后**故意**改到别的 lane 的那些（其余 24 个维持 Event）。判据逐条记在
        # docs/SteamNetworkingSockets迁移策略审计_2026-09-28.md：改到 State 的必须有周期/变化重发或
        # revision 门控（丢了由下一份覆盖），改到 Control 的是请求/裁决/权威发布（可靠 + 高优先级）。
        0x12 = 'Control'; 0x15 = 'Control'; 0x46 = 'Control'; 0x47 = 'Control'; 0x50 = 'Control'
        0x54 = 'Control'; 0x62 = 'Control'; 0x63 = 'Control'; 0x8C = 'Control'; 0x98 = 'Control'
        0x99 = 'Control'; 0x9A = 'Control'; 0x9B = 'Control'; 0xA0 = 'Control'; 0xA1 = 'Control'
        0xA2 = 'Control'; 0xA3 = 'Control'; 0xC5 = 'Control'
        0x22 = 'State'; 0x34 = 'State'; 0x45 = 'State'; 0x60 = 'State'; 0x70 = 'State'
        0x71 = 'State'; 0x74 = 'State'; 0x7D = 'State'; 0x81 = 'State'; 0x82 = 'State'
        0x87 = 'State'; 0x8B = 'State'; 0x8D = 'State'; 0x8E = 'State'; 0x91 = 'State'
        0x93 = 'State'; 0x95 = 'State'; 0x9E = 'State'; 0xAC = 'State'; 0xAD = 'State'; 0xAF = 'State'
    }
    foreach ($value in @($expectedDeltas.Keys | Sort-Object)) {
        $hit = @($deltas | Where-Object { [int]$_.value -eq [int]$value })
        if ($hit.Count -eq 0) {
            $reasons.Add('policy-delta-list 0x' + ([int]$value).ToString('x2') + ' no longer switches to ' + $expectedDeltas[$value] + ' under the target table')
            continue
        }
        if ($hit[0].target -ne $expectedDeltas[$value]) {
            $reasons.Add('policy-delta-list 0x' + ([int]$value).ToString('x2') + ' targets ' + $hit[0].target + ' but the audit list says ' + $expectedDeltas[$value])
        }
    }
    foreach ($delta in $deltas) {
        if (-not $expectedDeltas.ContainsKey([int]$delta.value)) {
            $reasons.Add('policy-delta-list 0x' + ([int]$delta.value).ToString('x2') + ' moved from ' + $delta.live + ' to ' + $delta.target + ' without being added to the audit list')
        }
    }
    foreach ($row in $rows) { if ($row.source -eq 'Planned') { $planned.Add($row) } }

    return [pscustomobject]@{
        rows = $rows
        liveRows = $liveRows
        deltas = $deltas
        planned = $planned
        auditedCount = ($rows.Count - $planned.Count)
        declaredCount = $declaredCount
        reasons = $reasons
    }
}

function Write-TransportPolicyReport {
    param($Result, [switch]$Detailed)

    $bySet = @{ State = 0; Control = 0; Event = 0; Bulk = 0 }
    foreach ($row in $Result.liveRows) { $bySet[[string]$row.set] = $bySet[[string]$row.set] + 1 }
    # Event has no explicit live rows: it is the fallback of the pre-migration chain, so it is counted as 0
    # here and the total is what matters.
    $liveText = 'Control:' + $bySet['Control'] + '/State:' + $bySet['State'] + '/Bulk:' + $bySet['Bulk'] + '/Event:fallback'
    $summary = 'OPCODE_REACHABILITY_POLICY rows=' + $Result.rows.Count + ' audited=' + $Result.auditedCount +
        ' planned=' + $Result.planned.Count + ' deltas=' + $Result.deltas.Count + ' live=' + $liveText +
        ' liveRows=' + $Result.liveRows.Count + ' reasons=' + $Result.reasons.Count
    Write-Output $summary
    # Informational: how much of the declared opcode space still has no target policy.  Not a failure -
    # P3 shrinks this number row by row - but it must never grow unnoticed.
    $coverage = 'OPCODE_REACHABILITY_POLICY_COVERAGE declared=' + $Result.declaredCount + ' classified=' + $Result.rows.Count +
        ' unclassified=' + ($Result.declaredCount - $Result.rows.Count)
    Write-Output $coverage
    if ($Detailed) {
        foreach ($row in @($Result.rows | Sort-Object value)) {
            $rowText = '  0x' + ([int]$row.value).ToString('x2') + ' ' + ([string]$row.channel).PadRight(8) +
                ([string]$row.delivery).PadRight(18) + ([string]$row.source).PadRight(8) + $row.name +
                ' @EtgMultiplayerTransportPolicy.cs:' + $row.line
            Write-Output $rowText
        }
    }
    foreach ($delta in @($Result.deltas | Sort-Object value)) {
        $deltaText = 'OPCODE_REACHABILITY_POLICY_DELTA 0x' + ([int]$delta.value).ToString('x2') + ' live=' + $delta.live +
            ' target=' + $delta.target + ' source=' + $delta.source + ' ' + $delta.name
        Write-Output $deltaText
    }
    foreach ($row in @($Result.planned | Sort-Object value)) {
        $plannedText = 'OPCODE_REACHABILITY_POLICY_PLANNED 0x' + ([int]$row.value).ToString('x2') + ' target=' + $row.channel +
            '/' + $row.delivery + ' ' + $row.name + ' (needs the P3 opcode audit)'
        Write-Output $plannedText
    }
    foreach ($reason in $Result.reasons) {
        Write-Output ('OPCODE_REACHABILITY_POLICY_FAIL ' + $reason)
    }
}

# --------------------------------------------------------------------------------------------------
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$srcRoot = [IO.Path]::GetFullPath($SourceDirectory)
if (-not (Test-Path -LiteralPath $srcRoot -PathType Container)) { throw "source directory not found: $srcRoot" }
. (Join-Path $project 'tools/test_input_index.ps1')
$Script:AuditFiles = @{}
foreach ($file in Get-EtgmSourceFile $srcRoot) {
    if ($Script:AuditFiles.ContainsKey($file.Name)) {
        throw "Ambiguous audit basename $($file.Name): $($Script:AuditFiles[$file.Name]), $($file.FullName)"
    }
    $Script:AuditFiles[$file.Name] = $file.FullName
}

$Script:LineFeedPattern = [System.Text.RegularExpressions.Regex]::new("`n")
$Script:BracePattern = [System.Text.RegularExpressions.Regex]::new('[{}]')
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else {
    $built = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    if ((Test-Path -LiteralPath (Join-Path $built 'Microsoft.CodeAnalysis.dll') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $built 'Microsoft.CodeAnalysis.CSharp.dll') -PathType Leaf)) { $built }
    else { $PSHOME }
}
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $parser "$name.dll")
}
$Script:ConstantReferences = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$Script:SemanticModelMethod = [Microsoft.CodeAnalysis.Compilation].GetMethod(
    'GetSemanticModel', [type[]]@([Microsoft.CodeAnalysis.SyntaxTree], [bool]))

$baseline = Invoke-OpcodeReachabilityCheck -Root $srcRoot
Write-OpcodeReachabilityReport -Result $baseline -Detailed:$Detailed

$policy = Invoke-TransportPolicyCheck -Root $srcRoot -Reachability $baseline
Write-TransportPolicyReport -Result $policy -Detailed:$Detailed

$failures = $baseline.unreachable.Count + $baseline.unresolvedAliases.Count + $baseline.unresolvedTokens.Count + $policy.reasons.Count

# One actual handoff and one dropped event, using the same reachability collector.
$discardFixture = @'
namespace EtgMultiplayer {
    public static class CoreBRouteProof {
        const byte MsgDiscarded = 17, MsgHandled = 18, MsgCounterOnly = 19;
        static int discarded = 0, handled, counted;
        static bool Filter(byte v) { __FILTER_BODY__ }
        static void Handle() { handled++; }
        static void Discard() { discarded++; }
        static bool Handoff(byte type) {
            if (type == MsgDiscarded) { Discard(); return true; }
            if (type == MsgHandled) { Handle(); return true; }
            if (type == MsgCounterOnly) { counted += 1; return true; }
            return false;
        }
        static void Receive(byte type) { if (Filter(type)) return; if (Handoff(type)) return; }
        public static int[] Check() { Receive(17); Receive(18); Receive(19); return new[] { discarded, handled, counted }; }
    }
}
'@
$specsBefore = $Script:DispatchSpecs
$filesBefore = $Script:AuditFiles
try {
    foreach ($case in @(
        @{name='Forward'; body='return v == MsgDiscarded;'},
        @{name='Reversed'; body='return MsgDiscarded == v;'},
        @{name='NotEqual'; body='if (MsgDiscarded != v) return false; return true;'}
    )) {
        $fixtureType = 'CoreBRouteProof' + $case.name
        $fixtureName = $fixtureType + '.cs'
        $variant = $discardFixture.Replace('CoreBRouteProof', $fixtureType).Replace('__FILTER_BODY__', $case.body)
        $Script:DispatchSpecs = @(@{file=$fixtureName;root='Receive';owner=$fixtureType;argc=1})
        $Script:AuditFiles = @{}
        $proof = Invoke-OpcodeReachabilityCheck -Root $srcRoot -Overrides @{$fixtureName=$variant}
        $compiled = Add-Type -TypeDefinition $variant -PassThru | Where-Object Name -ceq $fixtureType
        $counts = $compiled::Check()
        if (($counts -join ',') -ne '0,1,1' -or ($proof.unreachable.value -join ',') -ne '17,19' -or !$proof.evidence.ContainsKey(18)) {
            throw "OPCODE_ROUTE_FILTER_CONTROL $($case.name) escaped: discarded 17 and counter 19 must be unreachable and 18 reachable"
        }
    }
} finally {
    $Script:DispatchSpecs = $specsBefore
    $Script:AuditFiles = $filesBefore
}
'OPCODE_ROUTE_FILTER_CONTROL PASS 17 handled=0 unreachable; 18 handled=1 reachable; 19 counter-only unreachable'
if ($SelfTest) {
    $fixtureName = 'OpcodeParserFixture.cs'
    if ($Script:AuditFiles.ContainsKey($fixtureName)) { throw 'self-test fixture would shadow a product source' }
    $fixture = @'
internal static class OpcodeParserDependency {
    public const byte Format = 1, PacketKind = 0xE7;
    public const byte Indirect0 = Indirect1, Indirect1 = Indirect2, Indirect2 = Indirect3,
        Indirect3 = Indirect4, Indirect4 = Indirect5, Indirect5 = Indirect6,
        Indirect6 = Indirect7, Indirect7 = Indirect8, Indirect8 = Indirect9, Indirect9 = PacketKind;
}
internal static class OpcodeParserFixture {
    public const /* separated modifiers */ byte Format = 1,
        MsgFirst = 0xE6, MsgAlias = OpcodeParserDependency.Indirect0, Message = MsgAlias, AckMessage = 0xE8,
        BonfireMessage = 0xE9;
    public const byte MsgExpression = (byte)((1 << 7) | 0x67);
    public const byte MsgMissing = OpcodeParserMissing.PacketKind;
    public const byte MsgCycleA = MsgCycleB, MsgCycleB = MsgCycleA;
    public const byte MsgOverflow = 256;
    public const byte MsgRuntime = (byte)System.Environment.TickCount;
    public const string Text = "const byte MsgString = 0xEE;";
    // const byte MsgComment = 0xEE;
    public static void Local() { const byte MsgLocal = 0xEE; }
}
'@
    $parserResult = Invoke-OpcodeReachabilityCheck -Root $srcRoot -Overrides @{ $fixtureName = $fixture }
    $fixtureDeclarations = @($parserResult.declarations | Where-Object { $_.file -eq $fixtureName })
    $fixtureValues = @{}
    foreach ($declaration in $fixtureDeclarations) { $fixtureValues[$declaration.name] = $declaration.value }
    $unresolved = @($parserResult.unresolvedAliases | Where-Object { $_.file -eq $fixtureName } | ForEach-Object { $_.name } | Sort-Object)
    $expectedUnresolved = @('MsgCycleA', 'MsgCycleB', 'MsgMissing', 'MsgOverflow', 'MsgRuntime')
    $parserChecks = [ordered]@{
        'multi-variable-comment-and-newline' = ($fixtureValues.ContainsKey('MsgFirst') -and $fixtureValues['MsgFirst'] -eq 0xE6)
        'non-message-dependency-and-long-alias' = ($fixtureValues.ContainsKey('MsgAlias') -and $fixtureValues['MsgAlias'] -eq 0xE7)
        'same-declaration-alias' = ($fixtureValues.ContainsKey('Message') -and $fixtureValues['Message'] -eq 0xE7)
        'second-wire-ack-declaration' = ($fixtureValues.ContainsKey('AckMessage') -and $fixtureValues['AckMessage'] -eq 0xE8)
        'bonfire-message-declaration' = ($fixtureValues.ContainsKey('BonfireMessage') -and $fixtureValues['BonfireMessage'] -eq 0xE9)
        'bonfire-message-routing-token' = ($Script:TokenPattern.IsMatch('else if (packet[4] == GunSoulResetWire.BonfireMessage) HandleGunSoulBonfire(packet);'))
        'constant-expression' = ($fixtureValues.ContainsKey('MsgExpression') -and $fixtureValues['MsgExpression'] -eq 0xE7)
        'comments-strings-locals-not-opcodes' = ($fixtureDeclarations.Count -eq 11 -and
            -not $fixtureValues.ContainsKey('MsgString') -and -not $fixtureValues.ContainsKey('MsgComment') -and
            -not $fixtureValues.ContainsKey('MsgLocal') -and -not $fixtureValues.ContainsKey('Format'))
        'unresolved-cycle-overflow-runtime-fail-closed' = (($unresolved -join ',') -ceq ($expectedUnresolved -join ','))
    }
    foreach ($check in $parserChecks.GetEnumerator()) {
        Write-Output ('OPCODE_REACHABILITY_PARSER_SELFTEST ' + $check.Key + ' caught=' + $check.Value)
        if (-not $check.Value) { $failures++ }
    }
    foreach ($mutation in @(
        @{ label = 'syntax-error'; source = 'internal static class OpcodeParserInvalid { const byte MsgBad = ; }'; expected = 'invalid C# syntax:*' },
        @{ label = 'duplicate-symbol'; source = 'internal static class OpcodeParserDuplicate { const byte MsgDuplicate = 1, MsgDuplicate = 2; }'; expected = 'ambiguous opcode declaration:*' }
    )) {
        $caught = $false
        try { $null = Invoke-OpcodeReachabilityCheck -Root $srcRoot -Overrides @{ $fixtureName = $mutation.source } }
        catch { if ($_.Exception.Message -notlike $mutation.expected) { throw }; $caught = $true }
        Write-Output ('OPCODE_REACHABILITY_PARSER_SELFTEST ' + $mutation.label + ' caught=' + $caught)
        if (-not $caught) { $failures++ }
    }

    # Synthetic route names let the negative survive reshuffling of the actual
    # production helpers. A detached declaration is not dispatch evidence.
    $routeSpec = @{ file='RouteFixture.cs'; root='Receive'; owner='RouteFixture'; argc=0 }
    $routeSource = 'namespace EtgMultiplayer { class RouteFixture { void Receive(){ if (Consume()) return; } bool Consume(){ return true; } } }'
    foreach ($mutation in @(
        @{ label='disconnected-helper'; text=$routeSource.Replace('if (Consume()) return;', ''); expect='' },
        @{ label='missing-helper'; text=$routeSource.Replace('bool Consume()', 'bool Detached()'); expect='DISPATCH_ROUTE_TARGET*matches=0' },
        @{ label='duplicate-helper'; text=$routeSource.Replace('bool Consume()', 'bool Consume(){ return false; } bool Consume()'); expect='DISPATCH_ROUTE_TARGET*matches=2' }
    )) {
        $caught = $false
        try {
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mutation.text)
            $bodies = @(Get-OpcodeRouteBodies $routeSpec $tree)
            if (!$mutation.expect) { $caught = $bodies.label -ccontains 'Receive' -and $bodies.label -cnotcontains 'Consume' }
        } catch { if (!$mutation.expect -or $_.Exception.Message -notlike $mutation.expect) { throw }; $caught = $true }
        Write-Output ('OPCODE_REACHABILITY_ROUTE_SELFTEST ' + $mutation.label + ' caught=' + $caught)
        if (-not $caught) { $failures++ }
    }
    $ingress = $Script:DispatchSpecs[0]
    $source = Get-AuditSource $srcRoot $ingress.file @{}
    $detached = [regex]::Replace($source, 'if \(port\.TryDown\w+\([^;]+?\)\) return;', '')
    $result = Invoke-OpcodeReachabilityCheck -Root $srcRoot -Overrides @{ $ingress.file = $detached }
    $caught = $result.unreachable.Count -gt 0 -and !$result.unresolvedTokens.Count
    Write-Output "OPCODE_REACHABILITY_ROUTE_SELFTEST detached-port caught=$caught"
    if (!$caught) { $failures++ }
    # One complete, single-line else-if branch is removed in memory, never from the worktree.
    $target = $null
    $targetSite = $null
    foreach ($v in @($baseline.evidence.Keys | Sort-Object)) {
        $sites = $baseline.evidence[$v]
        if ($null -eq $sites -or $sites.Count -ne 1 -or -not $sites[0].isAlias) { continue }
        $site = $sites[0]
        $lineText = ([IO.File]::ReadAllLines($Script:AuditFiles[$site.file]))[$site.line - 1]
        if ($lineText -notmatch '^\s*else if\b') { continue }
        $openCount = @($Script:BracePattern.Matches($lineText) | Where-Object { $_.Value -eq '{' }).Count
        $closeCount = @($Script:BracePattern.Matches($lineText) | Where-Object { $_.Value -eq '}' }).Count
        if ($openCount -eq 0 -or $openCount -ne $closeCount) { continue }
        $target = [int]$v
        $targetSite = $site
        break
    }
    if ($null -eq $target) { throw 'self-test: no single-site alias branch available to remove' }
    $rawText = Get-AuditSource $srcRoot $targetSite.file @{}
    $newline = if ($rawText.Contains("`r`n")) { "`r`n" } else { "`n" }
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($line in [regex]::Split($rawText, '\r?\n')) { $lines.Add($line) }
    $removed = $lines[$targetSite.line - 1]
    $lines.RemoveAt($targetSite.line - 1)
    $mutated = Invoke-OpcodeReachabilityCheck -Root $srcRoot -Overrides @{ $targetSite.file = ($lines -join $newline) }
    Write-OpcodeReachabilityReport -Result $mutated -Detailed:$Detailed

    $mutatedUnreachable = @($mutated.unreachable | ForEach-Object { [int]$_.value })
    $mutatedExit = if ($mutatedUnreachable.Count -gt 0 -or $mutated.unresolvedAliases.Count -gt 0 -or $mutated.unresolvedTokens.Count -gt 0) { 1 } else { 0 }
    $caught = ($mutatedUnreachable.Count -eq 1 -and $mutatedUnreachable[0] -eq $target)
    $surgical = ($mutated.declarations.Count -eq $baseline.declarations.Count) -and
        ($mutated.tokenCount -eq ($baseline.tokenCount - 1)) -and
        $mutated.unresolvedAliases.Count -eq 0 -and $mutated.unresolvedTokens.Count -eq 0
    Write-Output ('OPCODE_REACHABILITY_MUTATION removed=' + $targetSite.file + ':' + $targetSite.line + ' 0x' + $target.ToString('x2') + ' "' + $removed.Trim() + '"')
    Write-Output ('OPCODE_REACHABILITY_SELFTEST baseline_unreachable=' + $baseline.unreachable.Count + ' baseline_exit=' + $(if ($failures -gt 0) { 1 } else { 0 }) + ' mutated_unreachable=' + $mutatedUnreachable.Count + ' mutated_exit=' + $mutatedExit + ' caught=' + $caught + ' surgical=' + $surgical)
    if (-not $caught -or -not $surgical) { $failures++ }

    $policyName = 'EtgMultiplayerTransportPolicy.cs'
    $policyText = Get-AuditSource $srcRoot $policyName @{}
    $driftedText = $policyText -replace 'innerType == 0x79\)', 'innerType == 0x7A)'
    if ($driftedText -eq $policyText) { throw 'self-test: no live classification row available to drift' }
    $policyMutated = Invoke-TransportPolicyCheck -Root $srcRoot -Reachability $baseline -Overrides @{ $policyName = $driftedText }
    $driftCaught = @($policyMutated.reasons | Where-Object { $_ -like 'policy-live-drift*' }).Count -gt 0
    Write-Output ('OPCODE_REACHABILITY_POLICY_MUTATION baseline_reasons=' + $policy.reasons.Count + ' mutated_reasons=' + $policyMutated.reasons.Count + ' caught=' + $driftCaught)
    if (-not $driftCaught) { $failures++ }

    foreach ($mutation in @(
        @{ label = 'transaction-unreliable'; from = 'Row(0x7C, ChannelId.Event, DeliveryKind.ReliableNoNagle'; to = 'Row(0x7C, ChannelId.Event, DeliveryKind.UnreliableNoDelay'; reason = 'policy-delivery 0x7c*' },
        @{ label = 'visual-bare-unreliable'; from = 'Row(0xB5, ChannelId.Event, DeliveryKind.UnreliableNoDelay'; to = 'Row(0xB5, ChannelId.Event, DeliveryKind.Unreliable'; reason = 'policy-delivery 0xb5*' },
        @{ label = 'visual-wrong-symbol'; from = '// EnemyExplosionWire.Message:'; to = '// StatueEyeWire.Message:'; reason = 'policy-delivery 0xb5*' },
        @{ label = 'control-buffered-reliable'; from = 'Row(0xC1, ChannelId.Control, DeliveryKind.ReliableNoNagle'; to = 'Row(0xC1, ChannelId.Control, DeliveryKind.Reliable'; reason = 'policy-delivery 0xc1*' },
        @{ label = 'unknown-channel'; from = 'Row(0xC1, ChannelId.Control'; to = 'Row(0xC1, ChannelId.Unknown'; reason = 'policy-row-shape*' },
        @{ label = 'unknown-delivery'; from = 'Row(0xC1, ChannelId.Control, DeliveryKind.ReliableNoNagle'; to = 'Row(0xC1, ChannelId.Control, DeliveryKind.Unknown'; reason = 'policy-row-shape*' },
        @{ label = 'wrong-argument-count'; from = 'TransportPolicySource.Audited, "MsgProjectileReflectionTransport")'; to = 'TransportPolicySource.Audited)'; reason = 'policy-row-shape*' }
    )) {
        $changed = $policyText.Replace($mutation.from, $mutation.to)
        if ($changed -eq $policyText) { throw ('self-test: missing mutation target ' + $mutation.label) }
        $check = Invoke-TransportPolicyCheck -Root $srcRoot -Reachability $baseline -Overrides @{ $policyName = $changed }
        $caughtDelivery = @($check.reasons | Where-Object { $_ -like $mutation.reason }).Count -gt 0
        Write-Output ('OPCODE_REACHABILITY_POLICY_SELFTEST ' + $mutation.label + ' caught=' + $caughtDelivery)
        if (-not $caughtDelivery) { $failures++ }
    }
    Write-Output 'OPCODE_REACHABILITY_SELFTEST_STORAGE sourceCopies=0 filesystemMutations=0'
}

if ($failures -gt 0) { exit 1 }
exit 0
