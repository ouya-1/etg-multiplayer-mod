#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$owner = Join-Path $src 'Gameplay/Combat/EtgMultiplayerCombatHitScopeCore.cs'
$combat = Join-Path $src 'Gameplay/Combat/EtgMultiplayerCombat.cs'
$keys = 'applyingHitSlot','applyingEffectSlot','applyingEffectCause','currentHitAck'
$counts = @(0,0,0,0)
$parts = @{}
$units = 'EtgMultiplayerCombat','EtgMultiplayerCombatHitScopeCore','EtgMultiplayerActiveEffectWorld','EtgMultiplayerPlayerOrbitalDamage','EtgMultiplayerTeleporterPrototype','EtgMultiplayerWorld','EtgMultiplayerHealthEffects'
function Mutation($token) {
    foreach ($p in $token.Parent.Ancestors()) {
        if ($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -in 'ref','out') { return 'ref/out' }
        if ($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($token.Span)) { return 'write' }
        if (($p -is [PrefixUnaryExpressionSyntax] -or $p -is [PostfixUnaryExpressionSyntax]) -and $p.OperatorToken.Text -in '++','--','&') { return 'write/escape' }
        if ($p -is [StatementSyntax]) { break }
    }
    return ''
}
function Audit([string]$source,[string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($source,$opts,$path)
    $unit = [IO.Path]::GetFileNameWithoutExtension($path)
    if ($unit -cin $units) {
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
        $parts[$unit] = $tree.GetRoot().Members[0].Members[0]
    }
    if ($source -cnotmatch 'ActiveWorldHitScope|applyingHitSlot|applyingEffectSlot|applyingEffectCause|currentHitAck|combatHitScope|ActiveWorldHitScope|\\[uU]') { return }
    $root = $tree.GetRoot()
    $inside = $null
    if ($path -eq $owner) {
        $inside = $parts[$unit]
        if ($inside -isnot [ClassDeclarationSyntax] -or $inside.Identifier.ValueText -cne 'CombatHitScopeCore' -or
            $inside.Modifiers.ToString() -cne 'internal sealed' -or $inside.Parent -isnot [NamespaceDeclarationSyntax] -or
            $inside.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $inside.Parent.Members.Count -ne 1 -or
            $inside.Parent.Parent -isnot [CompilationUnitSyntax] -or $root.Members.Count -ne 1) { throw 'missing standalone internal sealed Core' }
        $fields = @(foreach ($m in $inside.Members) {
            if ($m -is [FieldDeclarationSyntax]) {
                if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'int','string','EtgMultiplayerPlugin.HitTicket') { throw "mutable or shared field: $m" }
                foreach ($v in $m.Declaration.Variables) { $v.Identifier.ValueText }
            } elseif ($m -is [PropertyDeclarationSyntax]) {
                if ($m.Type.ToString() -cnotin 'int','EtgMultiplayerPlugin.HitTicket' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "mutable surface: $m" }
            } elseif ($m -is [MethodDeclarationSyntax]) {
                if ($m.ReturnType.ToString() -cnotin 'void','EffectFrame' -or $m.ParameterList.ToString() -match '\b(ref|out)\b') { throw "mutable return/ref: $m" }
            } elseif ($m -is [StructDeclarationSyntax] -and $m.Identifier.ValueText -ceq 'EffectFrame') {
                foreach ($field in $m.Members) { if ($field -isnot [ConstructorDeclarationSyntax] -and ($field -isnot [FieldDeclarationSyntax] -or $field.Modifiers.ToString() -cne 'public readonly' -or $field.Declaration.Type.ToString() -cnotin 'int','string')) { throw "mutable snapshot: $field" } }
            } else { throw "unexpected Core member: $m" }
        })
        if ($fields.Count -ne 4 -or (Compare-Object $keys $fields -CaseSensitive)) { throw 'Core field set' }
    }
    foreach ($t in $root.DescendantTokens()) {
        $name = $t.ValueText
        if ($name -cnotin $keys -and $name -cnotin 'combatHitScope','ActiveWorldHitScope') { continue }
        $op = Mutation $t
        if ($inside -and $inside.Span.Contains($t.Span)) {
            if ($op -eq 'write') { $counts[[Array]::IndexOf($keys,$name)]++ }
            elseif ($op) { throw "Field escape in Core: $name $op" }
            continue
        }
        if ($op) { throw "External mutation: $path $name $op" }
        if ($name -ceq 'ActiveWorldHitScope') {
            if ($unit -ceq 'EtgMultiplayerActiveEffects' -and $t.Parent -is [PropertyDeclarationSyntax] -and
                $t.Parent.ToString() -ceq 'internal CombatHitScopeCore ActiveWorldHitScope { get { return combatHitScope; } }') { continue }
            $access = $t.Parent.Parent
            if ($unit -cne 'EtgMultiplayerActiveEffectWorld' -or $access -isnot [MemberAccessExpressionSyntax] -or
                $access.ToString() -cne 'host.ActiveWorldHitScope' -or $access.Parent -isnot [MemberAccessExpressionSyntax] -or
                $access.Parent.Expression.Span -ne $access.Span -or $access.Parent.Name.ToString() -cnotin 'CaptureEffect','BeginEffect','DescribeEffect','RestoreEffect' -or
                $access.Parent.Parent -isnot [InvocationExpressionSyntax] -or $access.Parent.Parent.Expression.Span -ne $access.Parent.Span) { throw "Core alias/escape: $path $name" }
            continue
        }
        if ($name -ceq 'combatHitScope') {
            $bridge = $t.Parent.Ancestors() | Where-Object { $_ -is [PropertyDeclarationSyntax] } | Select-Object -First 1
            if ($unit -ceq 'EtgMultiplayerActiveEffects' -and $bridge.ToString() -ceq 'internal CombatHitScopeCore ActiveWorldHitScope { get { return combatHitScope; } }') { continue }
            if ($t.Parent -is [VariableDeclaratorSyntax] -and $path -eq $combat -and $t.Parent.Parent.Parent.ToString() -ceq 'private readonly CombatHitScopeCore combatHitScope = new CombatHitScopeCore();') { continue }
            $n = $t.Parent
            if ($n.Parent -is [MemberAccessExpressionSyntax] -and $n.Parent.Name.Span -eq $n.Span) { $n = $n.Parent }
            if ($n.Parent -isnot [MemberAccessExpressionSyntax] -or $n.Parent.Expression.Span -ne $n.Span -or $unit -cnotin $units[0..5]) { throw "Core alias/escape: $path $n" }
        } elseif ($name -cnotin 'applyingHitSlot','applyingEffectSlot') {
            throw "Private field escaped: $path $name"
        } elseif ($t.Parent -is [PropertyDeclarationSyntax]) {
            $getter = if ($name -ceq 'applyingHitSlot') { 'HitSlot' } else { 'EffectSlot' }
            if ($path -ne $combat -or $t.Parent.ToString() -cne "private int $name { get { return combatHitScope.$getter; } }") { throw "Mutable facade: $name" }
        } elseif ($t.Parent -isnot [IdentifierNameSyntax]) { throw "Shadow declaration: $path $name" }
    }
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $trivia.ToString() -cmatch 'applyingHitSlot|applyingEffectSlot|applyingEffectCause|currentHitAck|combatHitScope|ActiveWorldHitScope|\\[uU]') { throw "Unaudited disabled branch: $path" }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach ($file in $files) { Audit ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
if (($counts -join '/') -cne '2/3/3/3') { throw "Unexpected Core assignments: $counts" }
$bad = 'plugin.applyingHitSlot++;','plugin.applyingEffectSlot |= 1;','F(ref plugin.applyingHitSlot);','F(out plugin.applyingEffectSlot);','currentHitAck = t;','plugin.\u0061pplyingEffectCause = "bad";','var escaped = combatHitScope;','var escaped = plugin.ActiveWorldHitScope;'
foreach ($b in $bad) {
    try { Audit "class X { void Bad() { $b } }" 'Negative.cs' }
    catch { if ($_.Exception.Message -match '^(External mutation|Core alias/escape):') { continue }; throw }
    throw "Failed negative control: $b"
}
function Member($unit,$name) {
    $m = @(foreach ($n in $parts["EtgMultiplayer$unit"].Members) { if ($n.Identifier.ValueText -ceq $name) { $n } })
    if ($m.Count -ne 1) { throw "Expected one $unit/$name" }
    $m[0].ToString()
}
function Ordered($s,[string[]]$fragments) {
    $offset=0
    foreach ($v in $fragments) { $at=$s.IndexOf($v,$offset,[StringComparison]::Ordinal); if ($at -lt 0) {throw "Missing/misordered: $v"}; $offset=$at+$v.Length }
}
Ordered (Member 'Combat' 'HandleEnemyHit') @('previousSlot = applyingHitSlot','BeginHit(connection.assignedSlot)','inlineApplyStart','try','ApplyRemoteEnemyDamage(','finally','personal = remoteHitDamage.personal;','remoteHitDamage = previousDamage;','combatHitScope.RestoreHit(previousSlot);')
Ordered (Member 'Combat' 'DrainHitRecords') @('previousSlot = applyingHitSlot','BeginHit(hit.connection != null ? hit.connection.assignedSlot : -1)','deferredApplyStart','try','ApplyRemoteEnemyDamage(','finally','personal = remoteHitDamage.personal;','remoteHitDamage = previousDamage;','combatHitScope.RestoreHit(previousSlot);')
Ordered (Member 'PlayerOrbitalDamage' 'BlueGuonOrbitalRoomAction') @('previous = plugin.applyingHitSlot','BeginHit(0)','try','room.ApplyActionToNearbyEnemies(','finally { plugin.combatHitScope.RestoreHit(previous); }')
Ordered (Member 'ActiveEffectWorld' 'ExecuteAuthoritativeActiveProfile') @('CaptureEffect()','BeginEffect(slot)','DescribeEffect("profile=" + profile + " item=" + itemId + " ordinal=" + ordinal)','try','finally','RestoreEffect(previousEffect)')
Ordered (Member 'TeleporterPrototype' 'TeleporterRemoteTelefrag') @('CaptureEffect()','previousOrdinal = teleporterTelefragOrdinal','BeginEffect(slot)','DescribeEffect("profile=7 item=" + item.PickupObjectId + " ordinal=" + ordinal)','teleporterTelefragOrdinal = ordinal','try','.Invoke(','finally','RestoreEffect(previousEffect)','teleporterTelefragOrdinal = previousOrdinal')
Ordered (Member 'Combat' 'HandleEnemyHitBatchAck') @('previous = combatHitScope.Ack','BeginAck(owners[i])','try','ReadHitAckRecord(','ObserveLifeOrbAck(','ReadHitAckRecord(','ObservePunchoutAck(','ReadHitAckRecord(','HandleEnemyHitAck(','finally { combatHitScope.RestoreAck(previous); }')
Ordered (Member 'World' 'DispatchClientWorldPacket') @('previous = combatHitScope.Ack','previousBatch = currentHitAckBatch','++hitReceiveDepth','try','currentHitAckBatch = batch ? data : null','BeginBatchAck()','owners[i] = CaptureHitAck','++hitAckScratchDepth','else combatHitScope.BeginAck(CaptureHitAck(BitConverter.ToUInt32(data, 8)))','HandleWorldPacket(data, from)','finally','RestoreAck(previous)','currentHitAckBatch = previousBatch','hitAckScratchDepth = depth','Array.Clear','--hitReceiveDepth')
Ordered (Member 'Combat' 'ResetCombatSession') @('ResetEffectAttributionScope();','combatHitScope.ResetEffect();','effectAttributedDamage = 0d;','worldUnknownDamage = 0d;')
Ordered (Member 'HealthEffects' 'CaptureStatusParticipant') @('applyingHitSlot >= 0 ? applyingHitSlot','applyingEffectAttributionSlot >= 0 ? applyingEffectAttributionSlot','applyingEffectSlot >= 0 ? applyingEffectSlot','devolverScope != null')
$fixture = @(
'using System; class PunchoutGunController {} namespace EtgMultiplayer { public struct PeerHandle {} public class EtgMultiplayerPlugin {'
'internal sealed class KillSynergyCollision {}'
'#pragma warning disable 0649 // Other hit lifecycle writers are outside this scope fixture.'
(Member 'Combat' 'PendingEnemyHit')
'#pragma warning restore 0649'
(Member 'Combat' 'HitTicket')
@'
private static int checks;
private static void Check(bool ok,string s) { if (!ok) throw new Exception(s); ++checks; }
private static void Defaults(CombatHitScopeCore c) {
    CombatHitScopeCore.EffectFrame f=c.CaptureEffect();
    Check(c.HitSlot == -1 && c.EffectSlot == -1 && f.Slot == -1 && f.Cause == "none","slot/cause defaults");
    Check(c.Ack.sequence==0 && c.Ack.lease==0 && c.Ack.generation==0 && c.Ack.owner==null,"ticket defaults");
}
public static int Run() {
    var a=new CombatHitScopeCore(); var b=new CombatHitScopeCore(); Defaults(a); Defaults(b);
    int h0=a.HitSlot; var e0=a.CaptureEffect(); var q0=a.Ack;
    var owner=new PendingEnemyHit(-1) { sequence=19, generation=27, lease=54 };
    a.BeginHit(2); a.BeginEffect(3); a.DescribeEffect("outer"); a.BeginAck(new HitTicket(owner));
    int h1=a.HitSlot; var e1=a.CaptureEffect(); var q1=a.Ack;
    try {
        a.BeginHit(0); a.BeginEffect(1);
        Check(a.CaptureEffect().Cause=="outer" && a.EffectSlot==1,"effect slot installed before cause");
        a.DescribeEffect("inner"); a.BeginBatchAck();
        Check(a.HitSlot==0 && a.EffectSlot==1 && a.CaptureEffect().Cause=="inner" && a.Ack.sequence==0,"nested scopes");
        var batch=a.Ack;
        try { a.BeginAck(new HitTicket(41u)); Check(a.Ack.sequence==41 && a.Ack.owner==null,"missing ACK"); throw new InvalidOperationException(); }
        finally { a.RestoreAck(batch); Check(a.Ack.sequence==0,"restore batch"); }
    } catch (InvalidOperationException) {
        Check(a.HitSlot==0 && a.EffectSlot==1,"inner values before finally");
    } finally { a.RestoreHit(h1); a.RestoreEffect(e1); a.RestoreAck(q1); }
    Check(a.HitSlot==2 && a.EffectSlot==3 && a.CaptureEffect().Cause=="outer","restored prior slots/cause");
    Check(a.Ack.sequence==19 && a.Ack.generation==27 && a.Ack.lease==54 && Object.ReferenceEquals(a.Ack.owner,owner),"restored exact ACK owner/lease");
    Defaults(b); a.ResetEffect();
    Check(a.EffectSlot==-1 && a.CaptureEffect().Cause=="none" && a.HitSlot==2 && a.Ack.owner==owner,"effect-only reset");
    a.RestoreEffect(e1); Check(a.CaptureEffect().Cause=="outer","saved frame survives reset");
    a.RestoreHit(h0); a.RestoreEffect(e0); a.RestoreAck(q0); Defaults(a); Defaults(b);
    return checks;
} } }
'@
[IO.File]::ReadAllText($owner)
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$checks=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W4-08: Roslyn files=$($files.Count), target fields=4->1 owner, private Core fields=4, external writes/ref/out=0/0, Core writes=$($counts -join '/'), negatives=$($bad.Count), integration order=9, C#5 runtime checks=$checks"
