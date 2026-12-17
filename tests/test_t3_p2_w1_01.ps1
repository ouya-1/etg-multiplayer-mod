#requires -Version 7.0
# #2630. Read only src; both the Roslyn audit and the product slice stay in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RepairAudit
{
    static bool Target(string s)
    {
        return s == "goopRepairSigLowest" || s == "goopRepairSigCut"
            || s == "goopRepairSigExpected" || s == "goopRepairSigCount";
    }

    public static SyntaxNode Parse(string text)
    {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }

    public static int Violations(SyntaxNode root, bool ownerFile)
    {
        var owner = ownerFile ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(t => t.Identifier.ValueText == "RepairSignatureCore") : null;
        int errors = 0;
        foreach (var n in root.DescendantNodes())
        {
            var field = n as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => Target(v.Identifier.ValueText))
                && (field.Parent != owner || !field.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    || field.Modifiers.Any(SyntaxKind.StaticKeyword))) errors++;
            var property = n as PropertyDeclarationSyntax;
            if (property != null && Target(property.Identifier.ValueText)
                && (property.AccessorList == null || property.AccessorList.Accessors.Count != 1
                    || !property.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) errors++;

            var id = n as IdentifierNameSyntax;
            if (id == null || !Target(id.Identifier.ValueText)) continue;
            SyntaxNode expr = id;
            var access = id.Parent as MemberAccessExpressionSyntax;
            if (access != null && access.Name == id) expr = access;
            while (expr.Parent is ParenthesizedExpressionSyntax) expr = expr.Parent;
            var arg = expr.Parent as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { errors++; continue; }
            if (owner != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner) continue;
            var assign = expr.Parent as AssignmentExpressionSyntax;
            if ((assign != null && assign.Left == expr) || expr.Parent is PostfixUnaryExpressionSyntax
                || expr.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                || expr.Parent.IsKind(SyntaxKind.PreDecrementExpression)) errors++;
        }
        return errors;
    }
}
'@
$negative = [RepairAudit]::Parse(@'
class Bad { void Test() {
    s.goopRepairSigCount = 7; ++s.goopRepairSigCut; goopRepairSigLowest--;
    s.goopRepairSigExpected += 1; F(ref s.goopRepairSigCount, out goopRepairSigLowest);
    int read = s.goopRepairSigCount;
} }
'@)
if ($negative.ContainsDiagnostics -or [RepairAudit]::Violations($negative,$false) -ne 6) { throw 'Negative controls' }

$dir = Join-Path $src 'Gameplay/ItemsAndOther/Goop'
$owner = 'EtgMultiplayerRepairSignatureCore.cs'
$units = @{}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    $tree = [RepairAudit]::Parse([IO.File]::ReadAllText($file.FullName))
    $local = $file.DirectoryName -eq [IO.Path]::GetFullPath($dir)
    if ([RepairAudit]::Violations($tree,($local -and $file.Name -eq $owner))) { throw "External write/ref/out or ownership: $file" }
    if ($local -and $file.Name -in $owner,'EtgMultiplayerGoopState.cs','EtgMultiplayerGoopRecovery.cs','EtgMultiplayerGoop.cs') {
        if ($tree.ContainsDiagnostics) { throw "C#5 syntax: $file" }
        $units[$file.Name] = $tree.Members[0].Members[0].Members
    }
}
$core = $units[$owner].Where({ $_.Identifier.ValueText -ceq 'RepairSignatureCore' })[0]
$fields = $core.Members.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
$names = @($fields.Declaration.Variables.Identifier.ValueText | Sort-Object)
if (($names -join ',') -cne 'goopRepairSigCount,goopRepairSigCut,goopRepairSigExpected,goopRepairSigLowest') { throw 'Core fields' }
$reset = $core.Members.Where({ $_.Identifier.ValueText -ceq 'ResetForFloor' })[0].Body
if (($reset.ToString() -replace '\s','') -cne '{goopRepairSigLowest=goopRepairSigExpected=0UL;goopRepairSigCut=0;goopRepairSigCount=0;}') { throw 'Reset order' }

# Execute the real tick branch and the reset with its two immediate neighbours.
$state = $units['EtgMultiplayerGoopState.cs']
$needed = 'goopNextExpectedOpId','goopUnresolvedOpIds','goopBaselineTailPending','goopRepairNoProgress','goopDeferredPrompt','goopBaselineProactiveAt'
$declarations = foreach ($field in $state) {
    if ($field.Declaration.Variables[0].Identifier.ValueText -cin $needed) { $field.ToString() }
}
$tick = $units['EtgMultiplayerGoopRecovery.cs'].Where({ $_.Identifier.ValueText -ceq 'TickGoopRepair' })[0].Body.Statements
$branch = @($tick | Where-Object { $_.ToString().Contains('goopState.ObserveRepairSignature(') })
if ($branch.Count -ne 1) { throw 'Tick signature branch' }
$clear = $units['EtgMultiplayerGoop.cs'].Where({ $_.Identifier.ValueText -ceq 'ClearGoopState' })[0].Body.Statements
$commands = @($clear | ForEach-Object { $_.ToString() })
$i = [Array]::IndexOf($commands,'goopState.ResetRepairSignature();')
if ($i -lt 1 -or $commands[$i-1] -cne 'goopState.goopDeferredPrompt = false;' -or
    $commands[$i+1] -cne 'goopState.goopBaselineProactiveAt = -1000f;') { throw 'Floor reset position' }
$projection = @"
using System;
using System.Collections.Generic;
$([IO.File]::ReadAllText((Join-Path $dir $owner)))
namespace EtgMultiplayer {
internal sealed partial class EtgMultiplayerGoopState {
    $($declarations -join [Environment]::NewLine)
}
public static class RepairProbe {
    static void Tick(EtgMultiplayerGoopState goopState, ulong lowest, uint cut) {
        $($branch[0].ToString())
    }
    static void Clear(EtgMultiplayerGoopState goopState) {
        $($commands[($i-1)..($i+1)] -join [Environment]::NewLine)
    }
"@ + @'
    static int checks;
    static void Check(bool ok, string why) {
        checks++;
        if (!ok) throw new Exception(why);
    }
    static bool Is(EtgMultiplayerGoopState s, ulong low, uint cut, ulong expected, int count) {
        return s.goopRepairSigLowest == low && s.goopRepairSigCut == cut
            && s.goopRepairSigExpected == expected && s.goopRepairSigCount == count;
    }
    public static int Run() {
        var a = new EtgMultiplayerGoopState();
        var b = new EtgMultiplayerGoopState();
        Check(Is(a,0,0,0,0) && Is(b,0,0,0,0), "defaults");
        a.goopNextExpectedOpId = 0;
        Check(!a.ObserveRepairSignature(0,0), "same zero");
        Check(a.ObserveRepairSignature(ulong.MaxValue,0) && Is(a,ulong.MaxValue,0,0,0), "lowest only");
        Check(a.ObserveRepairSignature(ulong.MaxValue,uint.MaxValue), "cut only");
        a.goopNextExpectedOpId = 1UL << 40;
        Check(a.ObserveRepairSignature(ulong.MaxValue,uint.MaxValue), "expected only");
        a.goopUnresolvedOpIds.Add(9);
        Check(a.ObserveRepairSignature(ulong.MaxValue,uint.MaxValue), "count only");
        Check(!a.ObserveRepairSignature(ulong.MaxValue,uint.MaxValue)
            && Is(a,ulong.MaxValue,uint.MaxValue,1UL << 40,1), "same nonzero");
        Check(Is(b,0,0,0,0), "isolation");
        Tick(b,2,3);
        Check(Is(b,2,3,1,0), "second instance");
        Tick(a,ulong.MaxValue,uint.MaxValue);
        Check(a.goopRepairNoProgress == 1, "unchanged gap");
        Tick(a,9,3);
        Check(a.goopRepairNoProgress == 0 && Is(a,9,3,1UL << 40,1), "progress");
        a.goopBaselineTailPending = true;
        Tick(a,9,3);
        Check(a.goopRepairNoProgress == 1, "tail with gap");
        a.goopUnresolvedOpIds.Clear();
        Tick(a,0,3); Tick(a,0,3);
        Check(a.goopRepairNoProgress == 0, "empty pending tail");
        a.goopBaselineTailPending = false;
        Tick(a,0,3);
        Check(a.goopRepairNoProgress == 1, "empty ordinary replay");
        a.goopUnresolvedOpIds.Add(9);
        Tick(a,9,3);
        a.goopDeferredPrompt = true; a.goopBaselineProactiveAt = 4f;
        Clear(a);
        Check(Is(a,0,0,0,0) && !a.goopDeferredPrompt && a.goopBaselineProactiveAt == -1000f, "floor clear");
        Clear(a);
        Check(Is(a,0,0,0,0) && Is(b,2,3,1,0), "repeat clear isolation");
        Check(a.ObserveRepairSignature(9,3) && Is(a,9,3,1UL << 40,1), "same after reset");
        return checks;
    }
}
}
'@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.RepairProbe]::Run()
"PASS T3-P2-W1-01 #2630: src=$($files.Count) private=4 getters=4 externalWrites=0 ref/out=0 negatives=6/6 C#5=$count/$count resetOrder=PASS"
