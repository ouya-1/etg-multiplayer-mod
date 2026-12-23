#requires -Version 7.0
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../../src'
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
if($files.Count -lt 800){throw 'Incomplete source tree'}
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$names='^damageCredit(LedgerTotal|LedgerEvents|SentTotal|NextSendAt|Sequence|SkipLogAt|SkipLogSuppressed|Ledger)$'
function Audit($source,$name) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
    $root=$tree.GetRoot()
    if ($root.ContainsDiagnostics) {
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error'){throw "$name : $d"} }
    }
    if ($source -cnotmatch 'damageCredit(Ledger|SentTotal|NextSendAt|Sequence|SkipLog)'){return}
    $core=$null
    if($name -ceq 'EtgMultiplayerActiveEffectsState.cs'){
        $state=$root.Members[0].Members[0]
        $core=@($state.Members | Where-Object { $_.Identifier.ValueText -ceq 'DamageCreditLedgerCore' })
        if($core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'private sealed'){throw 'Core ownership'}
        $core=$core[0]
        $fields=@($state.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' } | ForEach-Object { $_.Declaration.Variables })
        $script:count=$fields.Count
        if(@($fields | Where-Object {$_.Identifier.ValueText -cmatch $names}).Count -ne 1){throw 'State shadow'}
        $private=@($core.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' })
        if($private.Count -ne 7){throw 'Core field count'}
        foreach($f in $private){
            if($f.Modifiers.ToString() -cne 'private' -or $f.Declaration.Variables[0].Identifier.ValueText -cnotmatch $names){throw 'Private per-instance storage'}
        }
        $script:body=($state.Members | Where-Object { $_.ToString() -cmatch 'damageCreditLedger\b|class DamageCreditLedgerCore' } | ForEach-Object {$_.ToString()}) -join [Environment]::NewLine
        if($script:body -cmatch '\bset\b|return damageCreditLedger;' -or $script:body -cnotmatch 'private readonly DamageCreditLedgerCore damageCreditLedger = new DamageCreditLedgerCore\(\);'){throw 'Mutable surface'}
    }
    foreach($n in $root.DescendantNodes()){
        if($core -and $core.Span.Contains($n.Span)){continue}
        $target=$null
        if($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]){$target=$n.Left}
        elseif($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefKindKeyword.ValueText -in 'ref','out'){$target=$n.Expression}
        elseif($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax] -or $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax]){
            if($n.OperatorToken.ValueText -in '++','--'){$target=$n.Operand}
        }
        if($target -and $target.ToString() -cmatch ('\b'+$names.Substring(1,$names.Length-2)+'\b')){throw "Writer: $name : $n"}
    }
}
foreach($f in $files){Audit ([IO.File]::ReadAllText($f.FullName)) $f.Name}
foreach($bad in 'x.damageCreditLedgerTotal += 1','++damageCreditSequence','F(ref damageCreditSkipLogAt)','F(out damageCreditSentTotal)'){
    try {Audit "class Bad {void M(){$bad;}}" 'negative'} catch {if($_.Exception.Message -like 'Writer:*'){continue};throw}
    throw "Accepted $bad"
}
function ReadItem($suffix){[IO.File]::ReadAllText((Join-Path $src "Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffect$suffix.cs"))}
function Ordered($s,$items){
    $at=0
    foreach($item in $items){
        $at=$s.IndexOf($item,$at,[StringComparison]::Ordinal)
        if($at -lt 0){throw "Missing or misplaced: $item"}
        $at+=$item.Length
    }
}
$ledger=Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerActiveUseLedgerCore.cs'
if(@($ledger).Count -ne 1){throw 'Missing or ambiguous actual credit ledger owner'}
$ledgerText=[IO.File]::ReadAllText($ledger.FullName)
Ordered $ledgerText @('void ClearCreditQueue()', 'damageCreditDirtySlots = 0;')
Ordered $ledgerText @('void ResetCredit()', 'activeItemDamageCreditEvents = 0;', 'BeginGeneration(0);')
Ordered $ledgerText @('void BeginGeneration(byte generation)', 'damageCreditAppliedSequence = 0;')
Ordered (ReadItem 's') @('damageCreditGeneration++;','damageCreditGeneration = 1;','ResetDamageCreditTotals();','activeUseLedger.ClearCreditQueue();','ResetDamageCreditDelivery();','activeUseLedger.ResetCredit();','ResetDamageCreditSkipLog();','summonedEntities.Clear();')
Ordered (ReadItem 'Feedback') @('AccumulateDamageCredit(amount);','damageCreditLedgerEvents <= 40','damageCreditLedgerEvents % 200','damageCreditLedgerTotal > activeEffectsState.damageCreditSentTotal','!advanced && activeEffectsState.damageCreditDirtySlots == 0','!TransportReady','gunSoulReset.frame.phase < 3','TryFlushDamageCredit(now, ActiveDamageCreditInterval, out delta)','word.Put(packet, 8);','word.Put(packet, 12);','word.Put(packet, 16);','damageCreditSentTotal - activeEffectsState.damageCreditJoinTotals[slot]','ShouldLogDamageCreditSkip(now, verboseLogs)','LogBoth("Active-item damage credit not applied','NoteDamageCreditSkipLogged(now, DamageCreditSkipLogIntervalSeconds);','applyingDamageCredit = true;','try','finally { activeEffectsState.applyingDamageCredit = false; }')
# Compile the real send path and explicit-layout writer with only time and transport seams.
function Slice($text,$pattern){
    $hits=[regex]::Matches($text,$pattern)
    if($hits.Count -ne 1){throw "Missing or ambiguous source slice: $pattern"}
    $hits[0].Value
}
$feedback=ReadItem 'Feedback'
$effects=ReadItem 's'
$methods = @(foreach ($method in 'RecordDamageCredit','TickDamageCreditLedger','PrepareActiveEffectsForNewMidRunSeat') {
    Slice $feedback ('(?ms)^        private void ' + $method + '\(.*?^        \}')
}) -join [Environment]::NewLine
$diagnostic=Slice $feedback '(?ms)^        internal struct DamageCreditDiagnostic.*?^        \}'
$word=Slice $effects '(?ms)^        \[StructLayout\([^\r\n]*\s*private struct ActiveEffectWord.*?^        \}'
$interval=Slice $effects 'private const float ActiveDamageCreditInterval = [^;]+;'
$tag=Slice $effects 'private const byte MsgDamageCredit = [^;]+;'
$size=Slice $effects 'internal const int ActiveItemUseDatagramSize = [^;]+;'
$creditMembers = @('damageCreditDirtySlots','activeItemDamageCreditEvents','activeItemDamageCreditAmount','DamageCreditDirtySlots','DamageCreditEvents','DamageCreditAmount','RecordDamageEvents','RecordDamageFlush','QueueCredit','RetireCredit')
$ledgerType=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($ledgerText,$parse).GetRoot().Members[0].Members[0]
$ledgerProjection=foreach($memberName in $creditMembers){
  $m=@($ledgerType.Members | Where-Object { $_.Identifier.ValueText -ceq $memberName -or $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName })
  if($m.Count -ne 1){throw "Missing or ambiguous ledger contract: $memberName"}
  $m[0].ToString()
}
$code=@"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ActiveItemWire=EtgMultiplayer.ActiveItemWire;
$([IO.File]::ReadAllText((Join-Path $src 'Networking/ActiveItemWire.cs')))
public class LedgerCheck {
$body
$diagnostic
$word
$interval
$tag
$size
$methods
    LedgerCheck activeEffectsState {get{return this;}}
    DamageCreditDiagnostic damageCreditDiagnostic;
    class ActiveUseLedgerCore { $($ledgerProjection -join [Environment]::NewLine) }
    readonly ActiveUseLedgerCore activeUseLedger = new ActiveUseLedgerCore();
    long damageCreditLogged, activeItemDamageCreditSent;
    long activeItemDamageCreditEvents {get{return activeUseLedger.DamageCreditEvents;}}
    int damageCreditDirtySlots {get{return activeUseLedger.DamageCreditDirtySlots;}}
    float activeItemDamageCreditAmount {get{return activeUseLedger.DamageCreditAmount;}}
    byte damageCreditGeneration=1;
    int damageCreditJoinWorld=-1, activeItemAnswerGeneration=0;
    float[] damageCreditJoinTotals=new float[4];
    byte[] damageCreditSend=new byte[ActiveItemUseDatagramSize];
    const uint Magic=0x4D475445;
    const byte ProtocolRevision=255;
    const int MaxPeers=3, PeerTimeout=20;
    bool hosting=false, TransportReady=false, verboseLogs=false;
    string ActiveItemDamageCreditLast="";
    class World {public bool worldStarted=true; public int phase=2; public World frame {get{return this;}}}
    World gunSoulReset=new World();
    class Clock {public float unscaledTime=0;}
    Clock Time=new Clock();
    class PeerHandle {}
    class Peer {public int assignedSlot=1; public int lastRx=0;}
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    enum SendResult {Sent,BufferConsumed}
    int answerRetirements;
    void RetireActiveItemAnswersForRebind(int slot, Guid id) {
        Check(slot==1 && id==Guid.Empty && damageCreditJoinTotals[slot]==damageCreditLedgerTotal, "answer retirement follows live cut");
        answerRetirements++;
    }
    void LogBoth(string s) {}
    void NoteUntoleratedDrop(Peer p, byte tag, string label) {}
    Guid ParticipantForSlot(int slot) {return Guid.Empty;}
    bool sendable=false;
    bool PeerSendable(PeerHandle key){return sendable;}
    int broadcasts=0, direct=0;
    void BroadcastWorldPacket(byte[] p){broadcasts++;}
    SendResult TrySendWorldPacketToPeer(byte[] p, PeerHandle key){direct++; return SendResult.Sent;}
    void RunHost(){
        damageCreditDiagnostic.slot=1; // Receiver-only field in the full plugin.
        for(int i=0;i<200;i++) RecordDamageCredit(.5f,i==199);
        Check(damageCreditLogged==41 && damageCreditDiagnostic.fatal && activeItemDamageCreditEvents==200,"sample cadence");
        TickDamageCreditLedger();
        Check(damageCreditSequence==0,"role");
        hosting=true; TickDamageCreditLedger();
        Check(damageCreditSequence==0,"transport");
        TransportReady=true; TickDamageCreditLedger();
        Check(damageCreditSequence==0 && damageCreditSentTotal==0,"world hold");
        gunSoulReset.phase=3; TickDamageCreditLedger();
        byte[] p=damageCreditSend;
        Check(broadcasts==1 && activeItemDamageCreditSent==1 && p.Length==28 && p[4]==0x5f && p[5]==1 &&
            BitConverter.ToUInt32(p,8)==1 && BitConverter.ToSingle(p,12)==100 && BitConverter.ToInt32(p,16)==200,"broadcast");
        Time.unscaledTime=1; TickDamageCreditLedger();
        Check(damageCreditSequence==1,"no clean zero send");
        peers.Add(new PeerHandle(),new Peer());
        RecordDamageCredit(3,false); // Not yet sent at the true admission cut.
        PrepareActiveEffectsForNewMidRunSeat(1);
        Check(answerRetirements==1 && damageCreditSentTotal==100 && damageCreditJoinTotals[1]==103, "cut uses live total");
        RecordDamageCredit(7,false); TickDamageCreditLedger();
        Check(damageCreditDirtySlots==2 && direct==0 && damageCreditSequence==2,"retained");
        sendable=true; Time.unscaledTime=1.1f; TickDamageCreditLedger();
        Check(damageCreditSequence==2 && direct==0,"retry throttled");
        Time.unscaledTime=1.2f; TickDamageCreditLedger();
        Check(direct==1 && damageCreditDirtySlots==0 && damageCreditSequence==3 && activeItemDamageCreditAmount==0 &&
            BitConverter.ToSingle(p,12)==7 && BitConverter.ToInt32(p,16)==202,"dirty zero delta, per-seat cut");
        Time.unscaledTime=2; TickDamageCreditLedger();
        Check(direct==1 && damageCreditSequence==3 && answerRetirements==1,"no resend when accepted and no new credit");
    }
    static void Check(bool ok,string label){if(!ok)throw new System.Exception(label);}
    static void Empty(LedgerCheck s){
        Check(s.damageCreditLedgerTotal==0 && s.damageCreditLedgerEvents==0 && s.damageCreditSentTotal==0 &&
            s.damageCreditSequence==0 && s.damageCreditSkipLogSuppressed==0 && s.ShouldLogDamageCreditSkip(0,false),"defaults");
    }
    public static void Run(){
        LedgerCheck a=new LedgerCheck(), b=new LedgerCheck();
        Empty(a); Empty(b);
        new LedgerCheck().RunHost();
        float d;
        a.AccumulateDamageCredit(2.5f); a.AccumulateDamageCredit(3);
        Check(a.damageCreditLedgerTotal==5.5f && a.damageCreditLedgerEvents==2 && a.damageCreditSentTotal==0,"accumulate");
        Check(a.TryFlushDamageCredit(0,.2f,out d) && d==5.5f && a.damageCreditSequence==1,"first");
        a.AccumulateDamageCredit(.5f);
        Check(!a.TryFlushDamageCredit(.19f,.2f,out d) && a.damageCreditSentTotal==5.5f && a.damageCreditSequence==1,"throttle");
        Check(a.TryFlushDamageCredit(.2f,.2f,out d) && d==.5f && a.damageCreditSequence==2,"edge");
        Check(a.TryFlushDamageCredit(.4f,.2f,out d) && d==0 && a.damageCreditSequence==3 && a.damageCreditSentTotal==6,"retry");
        a.NoteDamageCreditSkipLogged(1,10);
        Check(!a.ShouldLogDamageCreditSkip(10,false) && !a.ShouldLogDamageCreditSkip(10,false),"skip");
        Check(a.ShouldLogDamageCreditSkip(10,true) && a.ShouldLogDamageCreditSkip(11,false) && a.damageCreditSkipLogSuppressed==2,"verbose/edge");
        Empty(b);
        b.AccumulateDamageCredit(7);
        a.ResetDamageCreditTotals();
        Check(a.damageCreditSentTotal==0 && a.damageCreditSequence==3 && a.damageCreditSkipLogSuppressed==2,"totals");
        a.ResetDamageCreditDelivery();
        Check(a.damageCreditSequence==0 && a.damageCreditSkipLogSuppressed==2,"delivery");
        a.ResetDamageCreditSkipLog();
        Empty(a);
        Check(a.TryFlushDamageCredit(0,.2f,out d) && d==0 && a.damageCreditSequence==1 && b.damageCreditLedgerTotal==7,"reset isolation");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[LedgerCheck]::Run()
"PASS T3-P2-W1-02 Roslyn C#5 sources=$($files.Count) State fields=$($count+6)->$count external writes=0 negatives=4; runtime defaults/accumulate/throttle/sequence/zero-retry/skip/reset-order/isolation; real host broadcast/hold/dirty-retry/cut"
