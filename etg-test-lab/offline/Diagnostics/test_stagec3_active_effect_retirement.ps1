#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$src = Join-Path $repo 'src'
function Resolve-ProductFile([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $leaf" }
    $found[0].FullName
}
$prefix = 'EtgMultiplayerActiveEffect'
$original = $prefix + 's.cs'
$baseline = '68f9f7f98818be122b3e271238a0345cee4ea23c'
foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$code) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$parse)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "C#5 syntax error: $errors" }
    $t.GetRoot()
}
function Plugin([string]$code) {
    $unit = Tree $code
    $classes = @($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($classes.Count -ne 1) { throw 'Expected exactly one plugin partial per source' }
    $classes[0]
}
function Canon([string]$text) { $text.Replace([string][char]13,'') }
function Find-Method($members,[string]$name) {
    $found = @($members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw "Missing or ambiguous method: $name" }
    $found[0]
}
# Both historical witnesses are pinned, local reads; the live behavior below
# is selected independently from the current service owners.
$split = 'c6a7d470e329e564af96c70b3e9001b31b2d77fd'
$baseLines = git --no-optional-locks --no-replace-objects --no-lazy-fetch -c protocol.allow=never -C $repo show --no-ext-diff --no-textconv "$($baseline):src/$original"
if ($LASTEXITCODE -ne 0 -or !$baseLines) { throw 'Pinned baseline unavailable' }
$old = (Plugin ($baseLines -join [char]10)).Members
$rootFields = @()
$all = @()
foreach ($suffix in 's','Authority','Protocol','NativeHooks','World','Feedback') {
    $path = "src/$prefix$suffix.cs"
    $lines = @(git --no-optional-locks --no-replace-objects --no-lazy-fetch -c protocol.allow=never -C $repo show --no-ext-diff --no-textconv "$($split):$path")
    if ($LASTEXITCODE -ne 0 -or !$lines.Count) { throw "Pinned C3 split unavailable: $path" }
    $count = $lines.Count
    $cap = if ($suffix -eq 's') {1200} else {1800}
    if ($count -gt $cap) { throw "$path length $count exceeds $cap" }
    $class = Plugin ($lines -join [char]10)
    $fields = @($class.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
    if ($suffix -eq 's') { $rootFields = $fields }
    elseif ($fields.Count) { throw 'Field declarations were moved to a different partial' }
    $all += @($class.Members)
    Write-Output "LINES $prefix$suffix.cs $count/$cap"
}
$oldFields = @($old | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
if ($oldFields.Count -ne $rootFields.Count) { throw 'Field count changed' }
for ($i=0; $i -lt $oldFields.Count; $i++) {
    if ((Canon $oldFields[$i].ToString()) -cne (Canon $rootFields[$i].ToString())) { throw "Field order or initializer changed at index $i" }
}
$expected = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
foreach ($member in $old) {
    $text = Canon $member.ToString()
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        switch -CaseSensitive ($member.Identifier.ValueText) {
            HandleActiveItemUse {
                $text = $text.Replace('watermark - ordinal >= 64','ActiveEffectRetirementRules.IsOutside(watermark - ordinal)').Replace(
                    '(activeItemRetiredBits[connection.assignedSlot] & (1UL << (int)(watermark - ordinal))) != 0',
                    'ActiveEffectRetirementRules.IsMarked(activeItemRetiredBits[connection.assignedSlot], watermark - ordinal)')
            }
            MarkActiveItemRetired {
                $text = $text.Replace('advance >= 64 ? 1UL : (retired << (int)advance) | 1UL','ActiveEffectRetirementRules.Advance(retired, advance)').Replace(
                    'if (age < 64) activeItemRetiredBits[slot] = retired | (1UL << (int)age);',
                    'if (!ActiveEffectRetirementRules.IsOutside(age)) activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Mark(retired, age);')
            }
        }
    }
    if (!$expected.ContainsKey($text)) { $expected[$text]=0 }
    $expected[$text]++
}
foreach ($member in $all) {
    $text = Canon $member.ToString()
    if (!$expected.ContainsKey($text) -or $expected[$text] -le 0) { throw "Unexpected changed or extra member: $($text.Split([char]10)[0])" }
    $expected[$text]--
}
if ($all.Count -ne $old.Count -or @($expected.Values | Where-Object { $_ -ne 0 }).Count) { throw 'One or more original members are missing' }
$rulePath = Resolve-ProductFile "$($prefix)RetirementRules.cs"
$rules = [IO.File]::ReadAllText($rulePath)
$ruleTree = Tree $rules
if ([IO.File]::ReadAllLines($rulePath).Length -gt 1800 -or
    $rules -cmatch '\b(partial|UnityEngine|PlayerController|EtgMultiplayerPlugin)\b') { throw 'Retirement rules must be small and independent' }
function CurrentType([string]$file,[string]$type) {
    $tree = Tree ([IO.File]::ReadAllText((Resolve-ProductFile $file)))
    $classes = @($tree.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($classes.Count -ne 1) { throw "Expected one live $type in $file" }
    $classes[0]
}
$protocol = CurrentType "$($prefix)Protocol.cs" 'ActiveItemProtocolFlow'
$authority = CurrentType "$($prefix)Authority.cs" 'ActiveItemAuthorityFlow'
$hostDecl = CurrentType "$($prefix)s.cs" 'EtgMultiplayerPlugin'
$access = CurrentType 'EtgMultiplayerItemSustainedTxns.cs' 'EtgMultiplayerPlugin'
$state = CurrentType 'EtgMultiplayerActiveEffectsState.cs' 'EtgMultiplayerActiveEffectsState'
$cancel = [Threading.CancellationToken]::None
$symbolComparer = [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default
function Same-Symbol($left,$right) {
    return ($null -ne $left -and $null -ne $right -and $symbolComparer.Equals($left,$right))
}
# PowerShell hides SyntaxNode.SyntaxTree on Roslyn's derived node wrappers.
# Use the real common SyntaxNode property, not a separately parsed copy.
$treeProperty = [Microsoft.CodeAnalysis.SyntaxNode].GetProperty('SyntaxTree',[Reflection.BindingFlags]'Public,NonPublic,Instance')
function Bound-Tree($node) { $treeProperty.GetValue($node) }
function New-RetirementCompilation($hostNode,$accessNode,$stateNode) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@((Bound-Tree $hostNode),(Bound-Tree $accessNode),(Bound-Tree $stateNode))
    $bcl = [Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('C3RetirementOwnership').AddSyntaxTrees($trees).AddReferences($bcl)
}
function Read-Symbol($model,$expr) {
    if ($null -ne $expr) { [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$expr,$cancel).Symbol }
}
function Test-ThisFieldAccess($node) {
    return $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
        ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
         $node.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.ThisExpressionSyntax])
}
function Assert-RetirementOwner($compilation,$hostNode,$accessNode) {
    $owner = @($hostNode.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'activeEffectsState'
    })
    $getter = @($accessNode.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'AuthorityState'
    })
    $wrongOwner = 'Retirement commands lost the active item state owner'
    if ($owner.Count -ne 1 -or $owner[0].Declaration.Variables.Count -ne 1 -or $getter.Count -ne 1 -or
        $getter[0].AccessorList.Accessors.Count -ne 1) { throw $wrongOwner }
    $get = $getter[0].AccessorList.Accessors[0]
    if ($get.Keyword.Text -cne 'get' -or !$get.Body -or $get.Body.Statements.Count -ne 1 -or
        $get.Body.Statements[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]) { throw $wrongOwner }
    $ret = $get.Body.Statements[0]
    if (!(Test-ThisFieldAccess $ret.Expression)) { throw $wrongOwner }
    $hostModel = $compilation.GetSemanticModel((Bound-Tree $hostNode))
    $accessModel = $compilation.GetSemanticModel((Bound-Tree $accessNode))
    $hostType = $compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
    $stateType = $compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerActiveEffectsState')
    $storage = $owner[0].Declaration.Variables[0]
    $field = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($hostModel,$storage,$cancel)
    $property = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($accessModel,$getter[0],$cancel)
    $init = $storage.Initializer.Value
    if (!$field.IsReadOnly -or $field.IsStatic -or $property.IsStatic -or $property.SetMethod -or
        !(Same-Symbol $field.ContainingType $hostType) -or !(Same-Symbol $property.ContainingType $hostType) -or
        !(Same-Symbol $field.Type $stateType) -or !(Same-Symbol $property.Type $stateType) -or
        !(Same-Symbol (Read-Symbol $accessModel $ret.Expression) $field) -or
        $init -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ObjectCreationExpressionSyntax] -or
        $init.ArgumentList.Arguments.Count -ne 0 -or $init.Initializer -or
        !(Same-Symbol ([Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetTypeInfo($hostModel,$init,$cancel).Type) $stateType)) { throw $wrongOwner }
    [pscustomobject]@{ Field=$field; Return=$ret }
}
$semantic = New-RetirementCompilation $hostDecl $access $state
$ownedState = Assert-RetirementOwner $semantic $hostDecl $access
$fields = foreach ($name in 'activeItemWatermarks','activeItemRetiredBits','activeItemAnswerIncarnation','activeItemAnswerSlotRebinds') {
    $hits = @($state.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -ccontains $name})
    if ($hits.Count -ne 1) { throw "Expected actual retirement field $name" }
    $hits[0].ToString()
}
$mark = (Find-Method $state.Members MarkActiveItemRetired).ToString()
$query = (Find-Method $state.Members IsActiveItemRetired).ToString()
$slotClear = (Find-Method $state.Members ClearActiveItemRetirementForSlot).ToString()
$worldClear = (Find-Method $state.Members ClearActiveItemRetirement).ToString()
$handle = Find-Method $authority.Members HandleActiveItemUse
$condition = @($handle.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq 'host.AuthorityState.IsActiveItemRetired(connection.assignedSlot, ordinal)'
})
if ($condition.Count -ne 1) { throw 'Expected one live unproven replay query' }
# Bind the actual world reset to its per-host owner; it must execute before the generation changes.
function Select-RetirementClears($compilation,$hostNode,$stateNode,$ownership) {
    $method = Find-Method $hostNode.Members ClearActiveItemState
    $model = $compilation.GetSemanticModel((Bound-Tree $hostNode))
    $stateModel = $compilation.GetSemanticModel((Bound-Tree $stateNode))
    $command = Find-Method $stateNode.Members ClearActiveItemRetirement
    $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($stateModel,$command,$cancel)
    $calls = @($method.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Same-Symbol (Read-Symbol $model $_) $symbol) })
    $generation = @($method.Body.Statements | Where-Object { $_.ToString() -ceq 'activeEffectsState.activeItemAnswerGeneration++;' })
    if ($calls.Count -ne 1 -or $generation.Count -ne 1) { throw 'Expected one world reset and generation advance' }
    $call=$calls[0]; $statement=$call.Parent
    if ($statement -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -or
        ![object]::ReferenceEquals($statement.Parent,$method.Body) -or $statement.SpanStart -gt $generation[0].SpanStart -or
        !(Same-Symbol (Read-Symbol $model $call.Expression.Expression) $ownership.Field)) {
        throw 'Retirement dictionary Clear is not an unconditional owner call'
    }
    $flow=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$method.Body.Statements[0],$statement)
    if (!$flow.Succeeded -or !$flow.EndPointIsReachable -or $flow.ExitPoints.Length) { throw 'Bypassed world retirement reset' }
    $clearStarts = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in 'activeItemWatermarks','activeItemRetiredBits') {
        $field = @($stateNode.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($field.Count -ne 1 -or $field[0].Modifiers.Text -cnotcontains 'private' -or $field[0].Modifiers.Text -cnotcontains 'readonly' -or $field[0].Modifiers.Text -ccontains 'static') { throw "Wrong retirement dictionary owner: $name" }
        $dict=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($stateModel,$field[0].Declaration.Variables[0],$cancel)
        $clears=@($command.Body.Statements | Where-Object { $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.Expression.Name.Identifier.ValueText -ceq 'Clear' -and (Same-Symbol (Read-Symbol $stateModel $_.Expression.Expression.Expression) $dict) })
        if ($clears.Count -ne 1 -or $clears[0].Expression.ArgumentList.Arguments.Count -ne 0) { throw "Expected live owner dictionary clear: $name" }
        $reach = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($stateModel,$command.Body.Statements[0],$clears[0])
        if (!$reach.Succeeded -or !$reach.EndPointIsReachable -or $reach.ExitPoints.Length) { throw "Bypassed owner dictionary clear: $name" }
        [void]$clearStarts.Add($clears[0].SpanStart)
    }
    # Both bound calls must be the straight-line prefix. This also excludes a
    # throw, diverging loop or side-effectful call not represented as an ExitPoint.
    if (!$clearStarts.Contains($command.Body.Statements[0].SpanStart) -or !$clearStarts.Contains($command.Body.Statements[1].SpanStart)) { throw 'Owner clears are not a straight-line prefix' }
    $statement
}
$rebind = (Find-Method $authority.Members RetireActiveItemAnswersForRebind).ToString().
    Replace('internal static void RetireActiveItemAnswersForRebind(EtgMultiplayerPlugin host,','private void RetireActiveItemAnswersForRebind(').
    Replace('host.AuthorityState.','').Replace('host.AuthorityRetireCheeseWheelSlot','RetireCheeseWheelSlot').
    Replace('host.AuthorityLogBoth','LogBoth').Replace('(host, slot)','(slot)')
$clearStatements = @(Select-RetirementClears $semantic $hostDecl $state $ownedState)
$clear = (($clearStatements | ForEach-Object { $_.ToString() }) -join [char]10).Replace('activeEffectsState.','')
# Mutate the actual source spans in memory, never the worktree.
$accessCode = (Bound-Tree $access).GetText($cancel).ToString()
$retSpan = $ownedState.Return.Span
$fakeGetter = Plugin ($accessCode.Remove($retSpan.Start,$retSpan.Length).Insert($retSpan.Start,'/* return activeEffectsState; */ return null;'))
$hostCode = (Bound-Tree $hostDecl).GetText($cancel).ToString()
$from = $clearStatements[0].SpanStart
$length = $clearStatements[0].Span.Length
$wrongBranch = Plugin ($hostCode.Remove($from,$length).Insert($from,
    'if (activeEffectsState == null) { ' + $hostCode.Substring($from,$length) + ' }'))
$stateCode = (Bound-Tree $state).GetText($cancel).ToString()
$ownerClear = Find-Method $state.Members ClearActiveItemRetirement
function ThirdSeatPoison($position,[string]$field) {
    $unit = Tree ($stateCode.Insert($position,"if ($field.ContainsKey(3)) return; "))
    $hits = @($unit.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerActiveEffectsState' })
    if ($hits.Count -ne 1) { throw 'Missing mutated state owner' }
    $hits[0]
}
$structuralControls = @(
    @{ name='comment-masks-wrong-owner'; reason='Retirement commands lost the active item state owner'; access=$fakeGetter; host=$hostDecl; state=$state },
    @{ name='clears-only-in-wrong-branch'; reason='Retirement dictionary Clear is not an unconditional owner call'; access=$access; host=$wrongBranch; state=$state },
    @{ name='seat3-before-first-clear'; reason='Bypassed owner dictionary clear: activeItemWatermarks'; access=$access; host=$hostDecl; state=(ThirdSeatPoison $ownerClear.Body.Statements[0].SpanStart 'activeItemWatermarks') },
    @{ name='seat3-between-clears'; reason='Bypassed owner dictionary clear: activeItemRetiredBits'; access=$access; host=$hostDecl; state=(ThirdSeatPoison $ownerClear.Body.Statements[1].SpanStart 'activeItemRetiredBits') }
)
foreach ($control in $structuralControls) {
    try {
        $check = New-RetirementCompilation $control.host $control.access $control.state
        $stateCheck = Assert-RetirementOwner $check $control.host $control.access
        $null = Select-RetirementClears $check $control.host $control.state $stateCheck
    } catch {
        if (!$_.Exception.Message.Contains($control.reason)) { throw }
        Write-Output "C3_MUTATION rejected=$($control.name)"
        continue
    }
    throw "Retirement structural mutation escaped: $($control.name)"
}
Write-Output "C3_STRUCTURAL_MUTATIONS rejected=$($structuralControls.Count)"
$runtime = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
class Probe {
$($fields -join [char]10)
    readonly Dictionary<Guid,object> activeItemAnswers = new Dictionary<Guid,object>();
    readonly Dictionary<Guid,object> activeItemAnswerOrder = new Dictionary<Guid,object>();
    readonly Dictionary<int,object> activeItemShieldUntil = new Dictionary<int,object>();
    // The rebind counter is projected alongside the live retirement dictionaries.
    void RetireCheeseWheelSlot(int slot) {}
    void ClearActiveItemSlotReceipts(int slot) {}
    void ClearActiveItemNextAllowedForSlot(int slot) {}
    void LogBoth(string text) {}
    $mark
    $query
    $slotClear
    $worldClear
    bool Reject(int slot,uint ordinal) { return IsActiveItemRetired(slot, ordinal); }
    $rebind
    void Clear() { $clear }
    int checks;
    void Check(bool value,string name) { if (!value) throw new Exception(name); checks++; }
    void Run() {
        Check(!Reject(1,0), "untouched slot");
        MarkActiveItemRetired(1,1);
        Check(Reject(1,1), "duplicate");
        MarkActiveItemRetired(1,64);
        Check(Reject(1,1) && !Reject(1,2), "retain marked 63 but not neighboring empty bit");
        Check(Reject(1,0) && !Reject(1,65), "outside at 64; future accepted");
        MarkActiveItemRetired(1,2);
        Check(Reject(1,2) && Reject(1,1), "late retirement retains neighbors");
        MarkActiveItemRetired(1,128);
        Check(activeItemRetiredBits[1]==1UL && Reject(1,64) && !Reject(1,65), "64 advance clears and never shifts mod64");
        MarkActiveItemRetired(1,63);
        Check(activeItemRetiredBits[1]==1UL, "out-of-window mark is a no-op");
        MarkActiveItemRetired(2,uint.MaxValue);
        Check(Reject(2,uint.MaxValue) && Reject(2,0), "unsigned numbering retains original ordering");
        var prior = new Guid("00000000-0000-0000-0000-000000000001");
        var next = new Guid("00000000-0000-0000-0000-000000000002");
        activeItemAnswerIncarnation[1]=prior;
        RetireActiveItemAnswersForRebind(1,prior);
        Check(Reject(1,128) && activeItemAnswerSlotRebinds==0, "same binding retains its watermark");
        RetireActiveItemAnswersForRebind(1,next);
        Check(!Reject(1,128) && Reject(2,uint.MaxValue) && activeItemAnswerSlotRebinds==1, "rebind resets only the selected slot");
        MarkActiveItemRetired(1,0);
        Check(Reject(1,0), "same slot starts a fresh namespace");
        RetireActiveItemAnswersForRebind(1,Guid.Empty);
        Check(!Reject(1,0) && Reject(2,uint.MaxValue), "release clears the selected slot");
        MarkActiveItemRetired(3,17);
        Check(Reject(3,17), "third seat retirement is live before world reset");
        Clear();
        Check(!Reject(1,0) && !Reject(2,uint.MaxValue), "floor full clear");
        Check(!Reject(3,17) && activeItemWatermarks.Count==0 && activeItemRetiredBits.Count==0, "third seat and both dictionaries fully cleared");
        var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        for(uint i=0;i<256;i++) { MarkActiveItemRetired(1,i); Reject(1,i); }
        long start=allocated();
        for(uint i=256;i<10256;i++) { MarkActiveItemRetired(1,i); if(!Reject(1,i)) throw new Exception("warm mark/query"); }
        long bytes=allocated()-start;
        Check(bytes==0,"warm mark/query allocated "+bytes);
        Console.WriteLine("C3_HOT 10000 mark/query bytes="+bytes);
        Clear();
        var random = new Random(2500);
        var truth = new HashSet<uint>();
        uint top = 0;
        for (int step=0; step<2048; step++) {
            uint v = (uint)random.Next(0,8192);
            MarkActiveItemRetired(1,v);
            truth.Add(v);
            if (v > top) top=v;
            uint q = (uint)Math.Max(0,(int)top-random.Next(-4,72));
            Check(Reject(1,q)==(q<=top && (top-q>=64 || truth.Contains(q))), "reference model at "+step);
        }
    }
    static void Main() { var p=new Probe(); p.Run(); Console.WriteLine("C3_RETIREMENT PASS checks="+p.checks); }
}
"@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Framework C# compiler unavailable' }
$scratch = Join-Path $env:TEMP ('.c3-retirement-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$testFile = Join-Path $scratch 'Probe.cs'
$exe = Join-Path $scratch 'Probe.exe'
try {
    [IO.File]::WriteAllText($testFile,$runtime)
    & $csc /nologo /noconfig /langversion:5 /r:System.dll /r:System.Core.dll /target:exe "/out:$exe" $rulePath $testFile
    if ($LASTEXITCODE -ne 0) { throw "Framework C#5 compile exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Retirement probe exit $LASTEXITCODE" }
    "C3_INTEGRITY PASS members=$($all.Count) orderedFields=$($rootFields.Count) baseline=$baseline"
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    if ([IO.File]::Exists($testFile)) { [IO.File]::Delete($testFile) }
    [IO.Directory]::Delete($scratch)
}
