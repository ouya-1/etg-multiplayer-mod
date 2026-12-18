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
$baseLines = git --no-optional-locks -C $repo show "$($baseline):src/$original"
if ($LASTEXITCODE -ne 0 -or !$baseLines) { throw 'Pinned baseline unavailable' }
$old = (Plugin ($baseLines -join [char]10)).Members
$rootFields = @()
$all = @()
foreach ($suffix in 's','Authority','Protocol','NativeHooks','World','Feedback') {
    $path = Resolve-ProductFile "$prefix$suffix.cs"
    $count = [IO.File]::ReadAllLines($path).Length
    $cap = if ($suffix -eq 's') {1200} else {1800}
    if ($count -gt $cap) { throw "$path length $count exceeds $cap" }
    $class = Plugin ([IO.File]::ReadAllText($path))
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
$mark = Find-Method $all MarkActiveItemRetired
$handle = Find-Method $all HandleActiveItemUse
$condition = @($handle.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('ActiveEffectRetirementRules.IsMarked')
})
if ($condition.Count -ne 1) { throw 'Expected one unproven replay condition' }
$reject = $condition[0].Condition.ToString().Replace('connection.assignedSlot','slot')
function Select-Statements($method,[string]$match) {
    $statements = @($method.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -cmatch $match
    })
    if ($statements.Count -ne 2) { throw "Retirement reset wiring drift: $match" }
    ($statements | ForEach-Object { $_.ToString() }) -join [char]10
}
$rebind = Find-Method $all RetireActiveItemAnswersForRebind
$clear = Select-Statements (Find-Method $all ClearActiveItemState) '^activeItem(Watermarks|RetiredBits)\.Clear\(\);$'
$runtime = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
class Probe {
    readonly Dictionary<int,uint> activeItemWatermarks = new Dictionary<int,uint>();
    readonly Dictionary<int,ulong> activeItemRetiredBits = new Dictionary<int,ulong>();
    readonly Dictionary<int,Guid> activeItemAnswerIncarnation = new Dictionary<int,Guid>();
    readonly Dictionary<Guid,object> activeItemAnswers = new Dictionary<Guid,object>();
    readonly Dictionary<Guid,object> activeItemAnswerOrder = new Dictionary<Guid,object>();
    readonly Dictionary<int,object> activeItemShieldUntil = new Dictionary<int,object>();
    int activeItemAnswerSlotRebinds;
    void RetireCheeseWheelSlot(int slot) {}
    void ClearActiveItemSlotReceipts(int slot) {}
    void ClearActiveItemNextAllowedForSlot(int slot) {}
    void LogBoth(string text) {}
    $mark
    bool Reject(int slot,uint ordinal) {
        uint watermark;
        return $reject;
    }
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
        Clear();
        Check(!Reject(1,0) && !Reject(2,uint.MaxValue), "floor full clear");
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
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $rulePath $testFile
    if ($LASTEXITCODE -ne 0) { throw "Framework C#5 compile exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Retirement probe exit $LASTEXITCODE" }
    "C3_INTEGRITY PASS members=$($all.Count) orderedFields=$($rootFields.Count) baseline=$baseline"
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    if ([IO.File]::Exists($testFile)) { [IO.File]::Delete($testFile) }
    [IO.Directory]::Delete($scratch)
}
