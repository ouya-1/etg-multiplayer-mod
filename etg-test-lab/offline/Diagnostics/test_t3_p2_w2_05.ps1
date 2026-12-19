#requires -Version 7.0
# #2646. In-memory C#5; replace Unity clock, transport and game sampling only.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$state = 'EtgMultiplayer.EtgMultiplayerWeaponsState'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Member([string]$id) { Get-TestMember -Index $index -Id $id }
$core = Member "T:$state.WeaponDescriptorPublicationCore"
$owner = Member "F:$state.publication"
if ($core.Node.Modifiers.ToString() -cne 'private sealed' -or
    $owner.Node.Modifiers.ToString() -cne 'private readonly' -or
    $owner.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new WeaponDescriptorPublicationCore()') {
    throw 'Wrong publication ownership'
}
$fields = 'lastBuiltWeaponDescriptor','descriptorResendAt','weaponDescriptorFailStreak',
    'weaponDescriptorFailSuppressed','weaponDescriptorHadFailure','localEquipmentRevision','descriptorRefused'
$views = 'localEquipmentRevision','descriptorRefused'
foreach ($name in $fields) {
    if ((Member "F:$state.WeaponDescriptorPublicationCore.$name").Node.Modifiers.ToString() -cne 'private') {
        throw "Non-private or static $name"
    }
}
foreach ($name in $views) {
    $view = (Member "P:$state.$name").Node
    if ($view.AccessorList.Accessors.Count -ne 1 -or $view.AccessorList.Accessors[0].Keyword.Text -cne 'get') {
        throw "Writable facade $name"
    }
}
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        if ($m.Modifiers.Text -cnotcontains 'private') {throw "Visible storage: $m"}
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin 'ushort','long' -or $m.AccessorList.Accessors.Count -ne 1) {throw "Export: $m"}
    } elseif ($m.ReturnType.ToString() -cnotin 'void','bool') {throw "Export: $m"}
}
function Leaks($tree) {
    if ($tree.ToString() -cnotmatch $pattern) {return}
    foreach ($token in $tree.GetRoot().DescendantTokens()) {
        if ($token.ValueText -cnotin $fields) {continue}
        if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($token.Span)) {continue}
        if ($token.ValueText -cin $views) {
            if ($token.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
                $tree.FilePath -ceq $core.Path) {continue}
            $access = $token.Parent.Parent
            if ($access -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $access.Expression.ToString() -ceq 'weaponsState') {
                $p = $access.Parent
                if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and !$p.RefOrOutKeyword.Text) {continue}
                if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Right -eq $access) {continue}
                if ($p.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::AddExpression) {continue}
                # Explicit scalar port getter returns the value, not a mutable alias.
                if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and $p.Expression -eq $access -and $p.Parent.Parent.Keyword.Text -ceq 'get') {continue}
            }
        }
        "$($tree.FilePath):$($token.ValueText)"
    }
}
$pattern = ($fields -join '|') + '|\\[uU]'
$bad = @(foreach ($tree in $index.Compilation.SyntaxTrees) {Leaks $tree})
if ($bad.Count) {throw "Outside writes/aliases: $bad"}
$negative = 'weaponsState.descriptorRefused++;','weaponsState.localEquipmentRevision = 2;',
    'F(ref weaponsState.localEquipmentRevision);','F(out weaponsState.descriptorRefused);',
    'weaponsState.lastBuiltWeaponDescriptor[4] = 0;','weaponsState.weaponDescriptorFailStreak += 2;'
foreach ($mutation in $negative) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class T { void Test() { $mutation } }", $core.Node.SyntaxTree.Options)
    if (@($tree.GetDiagnostics()).Count -or @(Leaks $tree).Count -ne 1) {throw "Missed $mutation"}
}
function Ordered([string]$src,[string[]]$tokens) {
    $p = 0
    foreach ($t in $tokens) {
        $p = $src.IndexOf($t,$p,[StringComparison]::Ordinal)
        if ($p -lt 0) {throw "Order: $t"}
        $p += $t.Length
    }
}
Ordered $core.Source @('void Invalidate()', 'lastBuiltWeaponDescriptor = null;', 'descriptorResendAt = 0f;',
    'weaponDescriptorFailStreak = 0;', 'weaponDescriptorFailSuppressed = 0;', 'weaponDescriptorHadFailure = false;')
Ordered $core.Source @('void Publish(', 'descriptorResendAt = now + backoff;', 'plugin.BuildWeaponDescriptor(pkt)',
    'lastBuiltWeaponDescriptor = pkt;', 'plugin.BroadcastDescriptor(pkt)', 'localEquipmentRevision = previousRevision;',
    'lastBuiltWeaponDescriptor = previousDescriptor;', 'weaponDescriptorUseB = previousUseB;')
$source = @(
'using System; namespace PublicationTest {'
'static class Time { internal static float unscaledTime; }'
'static class Mathf { internal static float Min(float a,float b){ return Math.Min(a,b); } }'
'static class ProjectileWire {'
'public static void WriteUInt16(byte[] p,int i,ushort v){ BitConverter.GetBytes(v).CopyTo(p,i); }'
'public static void WriteUInt32(byte[] p,int i,uint v){ BitConverter.GetBytes(v).CopyTo(p,i); } }'
'internal class EtgMultiplayerWeaponsState {'
$owner.Source
$core.Source
$opType='EtgMultiplayer.WeaponOperationReplayCore'
'private sealed class OperationTimerProjection {'
(Member "F:$opType.weaponFailureLogAt").Source
(Member "P:$opType.FailureLogAt").Source
(Get-TestMember -Index $index -TypeName $opType -Kind Method -Name RecordFailureLog).Source
'} readonly OperationTimerProjection operationReplay = new OperationTimerProjection();'
foreach ($v in $views) { (Member "P:$state.$v").Source }
foreach ($m in 'AdvanceEquipmentRevision','RefuseDescriptor','PublishDescriptor','DescriptorDue','PublishedSecondaryMatches','InvalidatePublication') {
    (Get-TestMember -Index $index -TypeName $state -Kind Method -Name $m).Source
}
'} public class EtgMultiplayerPlugin {'
foreach ($f in 'WeaponDescriptorSize','WeaponDescriptorKindGun') { (Member "F:$plugin.$f").Source }
'static class WeaponDescriptorFlow {'
(Get-TestMember -Index $index -TypeName 'EtgMultiplayer.WeaponDescriptorFlow' -Kind Method -Name SameWeaponIdentity).Source
'}'
(Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name SameWeaponIdentity).Source
@'
    readonly EtgMultiplayerWeaponsState s = new EtgMultiplayerWeaponsState();
    byte[] observed;
    byte id = 7;
    bool reject, failBuild, failSend, early;
    string log;
    int exceptions;
    static int checks;
    static void Check(bool good,string name) { checks++; if(!good) throw new Exception(name); }
    internal void BuildWeaponDescriptor(byte[] pkt) {
        early = s.DescriptorDue(Time.unscaledTime);
        if (failBuild) throw new InvalidOperationException();
        Array.Clear(pkt,0,pkt.Length);
        ProjectileWire.WriteUInt16(pkt,8,s.localEquipmentRevision);
        pkt[40]=id; pkt[44]=4; pkt[46]=5; pkt[56]=6; pkt[57]=1;
    }
    internal bool BroadcastDescriptor(byte[] pkt) {
        observed = pkt;
        if (failSend) throw new InvalidOperationException();
        return !reject;
    }
    internal void LogDescriptor(string message) { log=message; }
    internal void LogDescriptorFailure(Exception e) { exceptions++; }
    bool Matches(byte x) {return s.PublishedSecondaryMatches(x,4,5,6);}
    void Try(float now,float delay) {
        Time.unscaledTime=now;
        s.PublishDescriptor(this,1234);
        Check(!early && !s.DescriptorDue(now+delay-0.001f) && s.DescriptorDue(now+delay),"retry "+now);
    }
    void Exercise() {
        var other=new EtgMultiplayerPlugin();
        Check(s.localEquipmentRevision==1 && s.descriptorRefused==0 && !Matches(7) && s.DescriptorDue(0),"defaults");
        Try(0,2);
        byte[] a=observed;
        Check(a.Length==58 && Matches(7) && BitConverter.ToUInt32(a,28)==1234,"publish");
        reject=true; id=8; Try(2,.25f);
        byte[] b=observed;
        Check(a!=b && BitConverter.ToUInt16(b,8)==2 && s.localEquipmentRevision==1 && Matches(7),"reject rollback");
        Try(2.25f,.5f);
        Check(observed==b && Matches(7),"retry buffer");
        failSend=true; Try(2.75f,1); failSend=false;
        Check(observed==b && s.localEquipmentRevision==1 && Matches(7),"throw rollback");
        failBuild=true; Try(3.75f,2); failBuild=false;
        Check(exceptions==2 && Matches(7),"build rollback");
        reject=false; Try(5.75f,2);
        Check(observed==b && Matches(8) && s.localEquipmentRevision==2 && log.Contains("4 failures (suppressed=1)"),"recover");
        s.AdvanceEquipmentRevision(); id=9; Try(8,2);
        Check(s.localEquipmentRevision==3 && observed==a,"no double advance");
        reject=true; Try(10,.25f); Try(10.25f,.5f);
        s.RefuseDescriptor(); s.InvalidatePublication();
        Check(!Matches(9) && s.localEquipmentRevision==3 && s.descriptorRefused==1 && s.DescriptorDue(0),"invalidate");
        log=null; reject=false; Try(11,2);
        Check(log==null && observed==b,"reset flags and preserve choice");
        for (int i=3; i<=65535; i++) s.AdvanceEquipmentRevision();
        Check(s.localEquipmentRevision==1,"skip zero");
        Check(other.s.localEquipmentRevision==1 && other.s.descriptorRefused==0 && other.s.DescriptorDue(0) && !other.Matches(9),"isolation");
        other.Try(0,2);
        Check(other.observed!=a && other.observed!=b,"separate arrays");
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414'
$count = [PublicationTest.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-05 C#5 src=$($index.Sources.Count) private=7 externalWrites=0 refOut=0 negatives=$($negative.Count) instances=2 checks=$count"
