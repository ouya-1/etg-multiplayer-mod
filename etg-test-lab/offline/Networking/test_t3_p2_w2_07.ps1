# Offline only. No game or build dependencies.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$reset = Join-Path $src 'Gameplay/Combat/EtgMultiplayerGunSoulReset.cs'
$names = 'localGunSoulCursedMaximum','localBonfireSequence','pendingGunSoulBonfire','gunSoulBonfireSendAt','observedGunSoulBonfire'
$pattern = '\b(' + ($names -join '|') + ')\b|\\[uU]'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$seen = @{}
function Audit($code,$path) {
    if ($code -cnotmatch $pattern) { return }
    $tree = [CSharpSyntaxTree]::ParseText($code,$options)
    foreach ($n in $tree.GetRoot().DescendantNodes()) {
        if ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $name = $v.Identifier.ValueText
                if ($name -cnotin $names) { continue }
                if ($path -ne $reset -or $n.Parent.Identifier.ValueText -cne 'GunSoulBonfireRecoveryCore' -or
                    $n.Modifiers.ToString() -cne 'private' -or $seen.ContainsKey($name)) { throw "Bad field $v" }
                $seen[$name] = 1
            }
        }
        if ($n -is [IdentifierNameSyntax] -and $n.Identifier.ValueText -ceq 'pendingGunSoulBonfire') {
            $p = $n.Parent
            if (($p -is [AssignmentExpressionSyntax] -and $p.Left -eq $n) -or
                ($p -is [BinaryExpressionSyntax] -and $p.Right.ToString() -eq 'null') -or
                ($p -is [ArgumentSyntax] -and !$p.RefKindKeyword.ValueText -and
                 $p.Parent.Parent.Expression.ToString() -cin 'BitConverter.ToInt16','plugin.SendWorldPacket')) { continue }
            throw "Forbidden packet escape: $p"
        }
        if ($n -is [AssignmentExpressionSyntax]) { $lhs = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -in 'ref','out') { $lhs = $n.Expression }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and
                $n.OperatorToken.ValueText -in '++','--') { $lhs = $n.Operand }
        else { continue }
        while ($lhs -is [ParenthesizedExpressionSyntax] -or $lhs -is [ElementAccessExpressionSyntax]) { $lhs = $lhs.Expression }
        if ($lhs -is [MemberAccessExpressionSyntax]) { $lhs = $lhs.Name }
        if ($lhs -isnot [IdentifierNameSyntax] -or $lhs.Identifier.ValueText -cnotin $names) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $reset -or $scope.Identifier.ValueText -cne 'GunSoulBonfireRecoveryCore' -or $n -is [ArgumentSyntax]) {
            throw "Forbidden write: $n in $path"
        }
    }
}
$files = @(Get-ChildItem $src -File -Filter '*.cs' -Recurse -Force)
foreach ($file in $files) { Audit ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
if ($seen.Count -ne 5) { throw 'Missing owner fields' }
$negative = 0
foreach ($bad in 'this.localGunSoulCursedMaximum = 3;', '++localBonfireSequence;', 'F(ref gunSoulBonfireSendAt);',
                 'F(out observedGunSoulBonfire);','return pendingGunSoulBonfire;', 'pendingGunSoulBonfire[0] = 0;') {
    try { Audit "class Other { void M(){ $bad } }" 'negative' }
    catch { if ($_.Exception.Message -notlike 'Forbidden *') { throw }; $negative++; continue }
    throw "Missed: $bad"
}
$tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($reset),$options)
if (@($tree.GetDiagnostics()).Count) { throw ($tree.GetDiagnostics() -join '; ') }
$members = $tree.GetRoot().Members[0].Members[0].Members
$keep = foreach ($m in $members) {
    if ($m.Identifier.ValueText -cin 'GunSoulBonfireRecoveryCore','GunSoulBonfireHandleCore','GunSoulResetBytes','localGunSoulCursedMaximum' -or
        ($m -is [FieldDeclarationSyntax] -and $m.Declaration.Variables[0].Identifier.ValueText -cin 'bonfireRecovery','gunSoulBonfireHandle')) { $m.ToString() }
}
$owners = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerGunSoulResetOwnershipCore.cs')),$options).GetRoot()
$bridge = @($members | Where-Object Identifier | Where-Object { $_.Identifier.ValueText -ceq 'ClearGunSoulReset' })
$clear = @($owners.DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ClearGunSoulReset' })
$port = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ClearPlayerAndBonfire' })
$handle = @($members | Where-Object Identifier | Where-Object { $_.Identifier.ValueText -ceq 'GunSoulBonfireHandleCore' })
if ($bridge.Count -ne 1 -or $bridge[0].ToString() -notmatch 'gunSoulResetOwnership\.ClearGunSoulReset\(new .*GunSoulResetHost\(this\)\)' -or
    $clear.Count -ne 1 -or $clear[0].ToString() -notmatch '(?s)host\.ClearPlayerAndBonfire\(\);.*gunSoulCompletedSequence = gunSoulSequence = 0' -or
    $port.Count -ne 1 -or $port[0].ToString() -notmatch '(?s)ForgetObservation.*gunSoulBonfireHandle\.Clear.*DiscardNotification.*gunSoulBonfireReceipts.Clear.*gunSoulVisitedRooms.Clear.*ResetSequence' -or
    $handle.Count -ne 1 -or $handle[0].ToString() -notmatch 'Clear\(\)\s*\{\s*networkGunSoulBonfire\s*=\s*null;') { throw 'Reset order' }
if (($keep -join ' ') -notmatch '(?s)localBonfireSequence = saved.bonfireSequence;\s+pendingGunSoulBonfire = null;\s+if \(saved.bonfirePending\) QueueNotification') { throw 'Restore order' }

$clearProjection = ($port[0].Body.Statements | Select-Object -Skip 1 | ForEach-Object ToString) -join [Environment]::NewLine
$clearProjection = $clearProjection.Replace("owner.","") + [Environment]::NewLine + $clear[0].Body.Statements[-1].ToString() + " }"
$fixture = @'
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public class EtgMultiplayerPlugin {
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    static class GunSoulResetWire { public const byte BonfireMessage = 0xF2; }
    static class Time { public static float unscaledTime; }
    struct IntVector2 { public int x,y; public IntVector2(int a,int b){ x=a;y=b; } }
    class RoomHandler { public RoomHandler area { get { return this; } } public IntVector2 basePosition = new IntVector2(-27,409); }
    class GameObject {
        public GameObject transform { get { return this; } }
        public GameObject position { get { return this; } }
        public RoomHandler GetAbsoluteRoom(){ return new RoomHandler(); }
    }
    static class ExtraLifeItem { public static GameObject LastActivatedBonfire; }
    class GunSoulRecovery { public uint bonfireSequence; public bool bonfirePending; public IntVector2 pendingBonfireRoom; }
    bool IsClient = true;
    RoomHandler networkGunSoulBonfire { get { return gunSoulBonfireHandle.Current; } }
    List<int> gunSoulBonfireReceipts = new List<int>(), gunSoulVisitedRooms = new List<int>();
    uint gunSoulCompletedSequence, gunSoulSequence;
    int manualPeer = 32, sends;
    byte[] wire;
    void SendWorldPacket(byte[] p,int target){ Check(target == 32,"peer");wire=(byte[])p.Clone();sends++; }
    // PRODUCT
    void Clear(){ // CLEAR
    static int checks;
    static void Check(bool ok,string what){ if(!ok) throw new Exception(what);checks++; }
    static object Read(GunSoulBonfireRecoveryCore c,string name) {
        return c.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
    }
    static float Due(GunSoulBonfireRecoveryCore c){ return (float)Read(c,"gunSoulBonfireSendAt"); }
    public static int Run(){
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        var x = a.bonfireRecovery; var y = b.bonfireRecovery;
        Check(x!=y && !x.HasPending && x.Sequence==0 && a.localGunSoulCursedMaximum==0 && Due(x)==0 &&
            Read(x,"observedGunSoulBonfire")==null,"defaults");
        x.RememberCursedMaximum(19);
        var fire = new GameObject();
        x.ObserveActivation(a,fire); x.ObserveActivation(a,fire);
        Check(x.Sequence==1 && x.HasPending && Due(x)==0,"dedupe");
        Time.unscaledTime=1f; x.ResendIfDue(a);
        Check(a.sends==1 && Due(x)==1.15f && BitConverter.ToString(a.wire)=="45-54-47-4D-F2-00-00-FF-01-00-00-00-E5-FF-99-01","wire");
        Time.unscaledTime=1.149f; x.ResendIfDue(a); Check(a.sends==1,"early");
        Time.unscaledTime=1.15f; x.ResendIfDue(a); Check(a.sends==2 && Due(x)==1.15f+0.15f,"due");
        var save = new GunSoulRecovery();
        x.CapturePendingRoom(save); Check(save.pendingBonfireRoom.x==-27 && save.pendingBonfireRoom.y==409,"capture");
        x.RestoreNotification(save); Check(x.Sequence==1 && x.HasPending,"older");
        save.bonfireSequence=1; x.RestoreNotification(save);
        Check(!x.HasPending && Due(x)>1.15f,"equal restore clears");
        save.bonfirePending=true; save.bonfireSequence=9; save.pendingBonfireRoom=new IntVector2(12,-9);
        x.RestoreNotification(save); Check(x.Sequence==9 && x.HasPending && Due(x)==0,"restore");
        x.ResendIfDue(a);
        Check(a.sends==3 && BitConverter.ToString(a.wire)=="45-54-47-4D-F2-00-00-FF-09-00-00-00-0C-00-F7-FF","immediate");
        x.Acknowledge(1); x.Acknowledge(10); Check(x.HasPending,"wrong ack");
        x.Acknowledge(9); Check(!x.HasPending && x.Sequence==9,"ack");
        x.RestoreNotification(save); x.ResendIfDue(a); float due=Due(x);
        var last = new GameObject(); x.RestoreObservation(last); x.ObserveActivation(a,last);
        Check(ExtraLifeItem.LastActivatedBonfire==last && x.Sequence==9,"restore observation");
        Check(!y.HasPending && y.Sequence==0 && Due(y)==0 && b.localGunSoulCursedMaximum==0,"isolation");
        b.IsClient=false; y.ObserveActivation(b,last);
        Check(b.networkGunSoulBonfire!=null && !y.HasPending && y.Sequence==0,"host");
        a.Clear();
        Check(Read(x,"observedGunSoulBonfire")==null && !x.HasPending && x.Sequence==0,"clear");
        Check(due>0 && Due(x)==due && a.localGunSoulCursedMaximum==19,"retain");
        Check(Read(y,"observedGunSoulBonfire")==last,"isolated reset");
        Check(a.gunSoulCompletedSequence==0 && a.gunSoulSequence==0,"other cursors");
        return checks;
    }
}
'@
Add-Type -TypeDefinition ($fixture.Replace('// PRODUCT',($keep -join [Environment]::NewLine)).Replace('// CLEAR',$clearProjection)) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W2-07 src=$($files.Count) fields=5 externalWrites=0 refOut=0 packetEscapes=0 negatives=$negative/6 CSharp5 checks=$count"
