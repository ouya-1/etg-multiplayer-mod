#requires -Version 7
# #2681: standalone CoreCLR projection; no Unity assemblies, build or network.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$coreFile = Join-Path $src 'World/EtgMultiplayerChallengeSnapshotClockCore.cs'
$names = 'challengeOwnerSequence','challengeSnapshotSequence','challengeSnapshotTimer','receivedChallengeSnapshot'
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt).GetRoot() }
function Need($ok,$msg) { if (!$ok) { throw $msg } }
function Violations($root,$allowed) {
    foreach ($tok in $root.DescendantTokens()) {
        if ($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or $tok.ValueText -cnotin $names) { continue }
        if (!$allowed -or !$allowed.Span.Contains($tok.Span)) { "outside core: $tok"; continue } # also rejects reads and duplicate fields
        for ($n=$tok.Parent; $null -ne $n; $n=$n.Parent) {
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefKindKeyword.Text -cin 'out','ref') { "ref/out: $tok"; break }
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.RefExpressionSyntax]) { "ref: $tok"; break }
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) { break }
        }
    }
}
$source = [IO.File]::ReadAllText($coreFile)
$owner = (Parse $source).Members[0].Members[0]
Need ($owner.Identifier.ValueText -ceq 'ChallengeSnapshotClockCore') 'clock owner missing'
$fields = @(foreach ($m in $owner.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        Need (($m.Modifiers.Text -join ' ') -ceq 'private' -and $m.Declaration.Type.ToString() -cin 'uint','float') "not private primitive instance state: $m"
        $m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }
    } else {
        Need ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.ReturnType.ToString() -cin 'void','uint','bool' -and $m.ParameterList.ToString() -cnotmatch '\b(out|ref)\b') "unexpected storage escape: $m"
    }
})
Need ($fields.Count -eq 4 -and !(Compare-Object $names $fields -CaseSensitive)) 'four fields'
$pattern = '(?:' + ($names -join '|') + ')|\\[uU]'
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
foreach ($f in $files) {
    $raw = [IO.File]::ReadAllText($f.FullName)
    if ($raw -cnotmatch $pattern) { continue } # includes escaped identifiers; comments/strings are not field references
    $allowed = if ($f.FullName -eq $coreFile) { $owner }
    $bad = @(Violations (Parse $raw) $allowed)
    Need (!$bad.Count) "$($f.FullName): $bad"
}
$neg = 'x.challengeSnapshotTimer=3;','++x.challengeOwnerSequence;','x.challengeSnapshotSequence--;','F(ref x.receivedChallengeSnapshot);','F(out x.challengeOwnerSequence);','x.chall\u0065ngeSnapshotTimer+=1;'
foreach ($s in $neg) { Need (@(Violations (Parse "class Bad { void F() {$s} }") $null).Count -eq 1) "negative escaped: $s" }
function SourceClass($rel, $type='EtgMultiplayerPlugin') {
    $root=Parse ([IO.File]::ReadAllText((Join-Path $src $rel))); Need (!$root.ContainsDiagnostics) "$rel syntax: $($root.GetDiagnostics())"
    $classes = @($root.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    Need ($classes.Count -eq 1) "missing/ambiguous $type in $rel"
    $classes[0]
}
function Method($c,$name) {
    $ms=@($c.Members | Where-Object { $_.Identifier.ValueText -ceq $name }); Need ($ms.Count -eq 1) "missing/ambiguous $name"; $ms[0]
}
function Slice($stmts,$start,$end) {
    $parts=@(); $taking=$false
    foreach ($s in $stmts) {
        $t=$s.ToString()
        if ($t.StartsWith($start,[StringComparison]::Ordinal)) { $taking=$true }
        if ($taking) { $parts += $t; if ($t.StartsWith($end,[StringComparison]::Ordinal)) { return ($parts -join [Environment]::NewLine) } }
    }
    throw "missing slice: $start -> $end"
}
$world=SourceClass 'World/EtgMultiplayerChallengeRooms.cs'
$transport=SourceClass 'Networking/EtgMultiplayerChallengeRoomTransport.cs'
$rooms=SourceClass 'World/EtgMultiplayerRooms.cs'
$npc=SourceClass 'World/EtgMultiplayerNpcGunslingChallenge.cs'
$sleep=SourceClass 'World/EtgMultiplayerSleepingEnvFinders.cs'
$storage=@($world.Members | Where-Object { $_.ToString() -ceq 'private readonly ChallengeSnapshotClockCore challengeClock = new ChallengeSnapshotClockCore();' })
Need ($storage.Count -eq 1) 'one clock per plugin'
$receive=Slice (Method $transport 'HandleRoomChallengePacket').Body.Statements 'uint snapshot =' 'challengeClock.AcceptSnapshot(snapshot);'
$group=Slice (Method $world 'ClearNetworkChallengeRooms').Body.Statements 'challengeClock.ClearOwnerEvents();' 'challengeClock.RequestSnapshot();'
Need ($group -match 'ClearOwnerEvents\(\);\s*challengeRoomCache.challengeProfileTimer = 0f;\s*challengeClock.RequestSnapshot\(\);') 'group reset order'
$network=Slice (Method $rooms 'ClearNetworkRooms').Body.Statements 'challengeClock.ClearNetworkSnapshots();' 'ClearNetworkChallengeRooms();'
$hostBlock=@((Method $world 'TickActiveNetworkChallengeRooms').Body.Statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq '!IsClient' })
Need ($hostBlock.Count -eq 1) 'host tick block'
$tick=Slice $hostBlock[0].Statement.Statements 'bool active =' 'if (challengeRoomCache.challengeSnapshotWasActive'
foreach ($m in @((Method $world 'RoomChallengeEnteredCombatPrefix'),(Method $world 'RoomChallengeSuppressionPostfix'),(Method $world 'StopRoomChallengeGroup'),(Method $world 'TickNetworkChallengeRooms'))) {
    Need ($m.ToString().Contains('challengeClock.RequestSnapshot();')) "missing wake: $($m.Identifier)"
}
foreach ($m in @((Method $npc 'AcceptNpcGunslingTarget'),(Method $sleep 'AcceptSleepingNpcGunslingTargetPostfix'))) {
    Need ($m.ToString() -match 'target.IsGunslingKingChallengeRoom = true;\s*(?:__instance\.)?challengeClock.RequestSnapshot\(\);') 'target change does not wake snapshot'
}
$activeMethod=(Method $world 'TickActiveNetworkChallengeRooms').ToString()
Need ($activeMethod -match '(?s)TriggerNewChallenges.*?challengeClock.RequestSnapshot\(\);' -and $hostBlock[0].ToString() -match 'challengeSnapshotWasActive = false;\s*challengeClock.RequestSnapshot\(\);') 'activation or dungeon change does not wake clock'
Need ($activeMethod -match 'WriteEvent\(ChallengeRoomWire.OwnerProfile,\s*NetworkRoomKey\([^\n]+\), 0, challengeClock.NextOwnerEvent\(') 'profile uses wrong counter'
$publisher=SourceClass 'Networking/EtgMultiplayerChallengeRoomTransport.cs' 'ChallengeRoomSnapshotPublisher'
Need ((Method $transport 'BroadcastRoomChallengeSnapshot').ToString() -match 'ChallengeRoomSnapshotPublisher\.Broadcast\([^;]*,\s*challengeClock,') 'snapshot loses the owner clock'
Need ((Method $publisher 'Broadcast').ToString().Contains('WriteSnapshot(clock.NextSnapshot(),')) 'snapshot uses wrong counter'
Need ((Method $transport 'SendOwnerRoomChallengeEvent').ToString().Contains('challengeClock.NextOwnerEvent()')) 'owner event uses wrong counter'
$harness=@"
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
using System.Reflection;
public class Clock2681Test {
    $($storage[0].ToString())
    class Cache { public float challengeProfileTimer; public bool challengeSnapshotWasActive; }
    readonly Cache challengeRoomCache=new Cache();
    int sent,applied; static int checks;
    void BroadcastRoomChallengeSnapshot(){sent++;}
    enum ChallengeModeType : byte { None, Active, Other }
    class ChallengeManager { public static ChallengeModeType ChallengeModeType; public static ChallengeManager Instance; public ChallengeModeType ChallengeMode=ChallengeModeType.Active; }
    class Rules {public byte ChallengeMode;}
    readonly Rules activeFloorDifficultyRules=new Rules(); bool hasLockedFloorDifficulty=true;
    static class DifficultyModesPolicy {public static bool ShouldAcceptChallengeSnapshot(byte floor,byte mode){return floor!=255;} }
    int CaptureRecoveryChallengeMode(){return (int)ChallengeManager.ChallengeModeType;}
    class ChallengeModifier {}
    List<ChallengeModifier> RoomChallengeCatalog(ChallengeManager root){return new List<ChallengeModifier>{new ChallengeModifier()};}
    class Area {public int basePosition=1;} class RoomHandler {public Area area=new Area();}
    class Data {public List<RoomHandler> rooms=new List<RoomHandler>{new RoomHandler()};}
    class Dungeon {public Data data=new Data();}
    class GameManager {public static GameManager Instance=new GameManager();public Dungeon Dungeon=new Dungeon();}
    int NetworkRoomKey(int n){return n;}
    static class ChallengeRoomWire {
        public class GroupRecord { public int Room; public byte Mode; public ushort[] Modifiers; }
        public static List<GroupRecord> ReadSnapshot(byte[] p){return new List<GroupRecord>{new GroupRecord{Room=p[12],Mode=p[13],Modifiers=new ushort[]{p[14]}}};}
    }
    void Receive(byte[] packet) { $receive applied++; }
    void Packet(uint seq,int mode,int room,int entryMode,int mod){
        var p=new byte[15];Buffer.BlockCopy(BitConverter.GetBytes(seq),0,p,8,4);p[7]=(byte)mode;p[12]=(byte)room;p[13]=(byte)entryMode;p[14]=(byte)mod;Receive(p);
    }
    void Tick(float dt,int mode){$tick}
    void ClearNetworkChallengeRooms(){ $group }
    void ClearNetworkRooms(){ $network }
    static void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
    T Field<T>(string name){return (T)typeof(ChallengeSnapshotClockCore).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(challengeClock);}
    void State(uint owner,uint send,uint rx,float remaining){
        Check(Field<uint>("challengeOwnerSequence")==owner,"owner sequence");
        Check(Field<uint>("challengeSnapshotSequence")==send,"send sequence");
        Check(Field<uint>("receivedChallengeSnapshot")==rx,"receive sequence");
        Check(Field<float>("challengeSnapshotTimer")==remaining,"cadence");
    }
    void ReceiveCases(){
        ChallengeManager.Instance=new ChallengeManager();ChallengeManager.ChallengeModeType=ChallengeModeType.Active;
        hasLockedFloorDifficulty=false;Packet(8,0,1,1,0);Check(!challengeClock.IsStaleSnapshot(8),"unlocked None");
        hasLockedFloorDifficulty=true;activeFloorDifficultyRules.ChallengeMode=255;Packet(8,0,1,1,0);
        Check(!challengeClock.IsStaleSnapshot(8),"policy before None");activeFloorDifficultyRules.ChallengeMode=1;
        Packet(5,0,1,1,0); Check(challengeClock.IsStaleSnapshot(5) && ChallengeManager.ChallengeModeType==ChallengeModeType.None,"None must commit before mode switch");
        Packet(5,1,1,1,0);Packet(4,1,1,1,0);Check(ChallengeManager.ChallengeModeType==ChallengeModeType.None,"equal/older ignored before mode switch");
        Packet(6,1,1,1,0);Check(!challengeClock.IsStaleSnapshot(6) && ChallengeManager.ChallengeModeType==ChallengeModeType.Active,"active mode transition must stay retryable");
        ChallengeManager.Instance=null;Packet(6,1,1,1,0);Check(!challengeClock.IsStaleSnapshot(6),"no root");
        ChallengeManager.Instance=new ChallengeManager();Packet(6,1,7,1,0);Check(!challengeClock.IsStaleSnapshot(6),"missing room");
        Packet(6,1,1,2,0);Check(!challengeClock.IsStaleSnapshot(6),"room mode mismatch");
        Packet(6,1,1,1,1);Check(!challengeClock.IsStaleSnapshot(6) && applied==0,"bad modifier cannot consume sequence");
        Packet(6,1,1,1,0);Check(challengeClock.IsStaleSnapshot(6) && applied==1,"validated retry consumed");
        Packet(6,1,1,1,0);Check(applied==1,"duplicate was applied");
        Packet(7,0,1,1,0);Packet(8,0,1,1,0);Check(challengeClock.IsStaleSnapshot(8) && applied==1,"None cleared groups but retained receive watermark");
    }
    public static int Run(){
        var a=new Clock2681Test();var b=new Clock2681Test();a.State(0,0,0,0);b.State(0,0,0,0);
        Check(a.challengeClock.NextOwnerEvent()==1 && a.challengeClock.NextOwnerEvent()==2 && a.challengeClock.NextSnapshot()==1,"independent counters");
        a.Tick(8f,0);Check(a.sent==0,"never active, no idle snapshots");
        a.Tick(0,1);Check(a.sent==1,"first active");a.Tick(0.125f,1);Check(a.sent==1,"not yet active");a.Tick(0.125f,1);Check(a.sent==2,"quarter-second boundary");
        a.Tick(0.25f,0);Check(a.sent==3,"first None uses previous due time");a.Tick(1.75f,0);Check(a.sent==3,"idle delay");a.Tick(0.25f,0);Check(a.sent==4,"two-second boundary");
        a.Tick(0.125f,1);Check(a.sent==4,"reactivation not immediate");a.Tick(0.125f,1);Check(a.sent==5,"reactivation caps 2s to quarter-second");
        a.challengeClock.RequestSnapshot();a.Tick(0,1);Check(a.sent==6,"external combat/target wake");
        a.ReceiveCases();a.State(0,1,8,0);b.State(0,0,0,0);
        b.challengeClock.NextOwnerEvent();b.challengeClock.NextSnapshot();b.challengeClock.AcceptSnapshot(27);b.Tick(0,1);
        a.challengeClock.NextOwnerEvent();a.Tick(0,1);a.challengeRoomCache.challengeProfileTimer=1f;a.ClearNetworkChallengeRooms();
        a.State(0,1,8,0);Check(a.challengeRoomCache.challengeProfileTimer==0f,"profile reset");b.State(1,1,27,0.25f);
        a.challengeClock.NextOwnerEvent();a.Tick(0,1);a.ClearNetworkRooms();a.State(0,0,0,0);b.State(1,1,27,0.25f);
        Check(a.challengeClock.NextSnapshot()==1 && a.challengeClock.NextOwnerEvent()==1 && !a.challengeClock.IsStaleSnapshot(1),"fresh network");
        return checks;
    }
}}
"@
Add-Type -TypeDefinition ($source+[Environment]::NewLine+$harness) -CompilerOptions '/langversion:5'
$n=[EtgMultiplayer.Clock2681Test]::Run()
"PASS T3-P2-W5-04 #2681: src=$($files.Count) fields=4 externalReads=0 externalWrites=0 refOut=0 mutableEscapes=0 negative=$($neg.Count) runtime=$n (C#5 CoreCLR; no game)"
