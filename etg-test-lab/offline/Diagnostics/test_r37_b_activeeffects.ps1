#requires -Version 7.0
$ErrorActionPreference='Stop'
$s = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain ActiveEffects
function Span($a,$b,$inputText=$s) {
    $i=$inputText.IndexOf($a)
    if($i -lt 0){throw $a}
    $j=$inputText.IndexOf($b,$i)
    if($j -lt 0){throw $b}
    $inputText.Substring($i,$j-$i)
}
foreach($method in 'RestoreActiveItemOrdinal','ClearLocalActiveItemBinding'){
    if(!(Span "private void $method" '        }').Contains('activeItemLocalCheeses.Clear();')){throw $method}
}
$src = (Resolve-Path (Join-Path $PSScriptRoot '../../../src')).Path
function Read-Product([string]$leaf) {
    $hits = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $leaf)
    if ($hits.Count -ne 1) { throw "Expected one source: $leaf" }
    [IO.File]::ReadAllText($hits[0].FullName)
}
$authority = Read-Product 'EtgMultiplayerActiveEffectAuthority.cs'
$protocol = Read-Product 'EtgMultiplayerActiveEffectProtocol.cs'
$ledger = Read-Product 'EtgMultiplayerActiveUseLedgerCore.cs'
$ledgerMembers = foreach ($pattern in 'private long activeItemUseInvalid;', 'internal long UseInvalid \{[^\r\n]+\}', 'internal void RecordInvalidUse\(\) \{[^\r\n]+\}') {
    $found = [regex]::Matches($ledger,$pattern)
    if ($found.Count -ne 1) { throw "Ledger member not unique: $pattern" }
    $found[0].Value
}
$flags=(Span 'if (answer.packet == null) return;' 'if (!unknown && result' $authority).Replace('V.','')
if($flags -match 'if \(!unknown' -or !$flags.Contains('answer.packet[ActiveItemRequestFlagsOffset] = flags;')){throw 'late flags'}
$gate=(Span 'internal static void HandleActiveItemUsed(EtgMultiplayerPlugin host, byte[] packet)' 'PlayerItem item = ReadActiveItem' $protocol).
    Replace('internal static void HandleActiveItemUsed(EtgMultiplayerPlugin host, byte[] packet)','private void HandleActiveItemUsed(byte[] packet)').
    Replace('EtgMultiplayerActiveEffectsState state = host.AuthorityState;', 'R37B host = this; State state = host.AuthorityState;').
    Replace('EtgMultiplayerPlugin.EconomyPacketAccess.','').Replace('V.','').Replace('ValidationValues.','')
$dup=(Span 'if (replayedReceipt != null)' 'if (oldOwnResult) return;' $protocol).Replace('V.','').Replace('Limits.','')
$dup=$dup.Substring(0,$dup.LastIndexOf('}'))
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
public class R37B {
 const int ActiveItemUseDatagramSize=28,MaxPeers=3,ActiveItemProfileOffset=24,ActiveItemRequestFlagsOffset=26;
 const byte MsgActiveItemUsed=94,ProtocolRevision=255,ActiveProfileHeal=6,ActiveItemResultExecuted=1,
 ActiveItemReasonNone=0,ActiveItemResultRejected=0,ActiveItemReasonUnknownItem=1,ActiveItemReasonIndeterminate=7,
 ActiveItemReceiptRejected=3,ActiveProfileGoopLine=3,ActiveItemRequestFlagsReceipt=128;
 sealed class Ledger { $($ledgerMembers -join [Environment]::NewLine) }
 sealed class State { public readonly Ledger activeUseLedger=new Ledger(); public int activeItemAnswerReacks; }
 readonly State AuthorityState=new State();
 bool AuthoritySessionStarted=true, AuthorityIsClient=true, ProtocolHasHost=true, AuthorityVerboseLogs=false;
 long activeItemUseInvalid { get { return AuthorityState.activeUseLedger.UseInvalid; } }
 int activeItemAnswerReacks { get { return AuthorityState.activeItemAnswerReacks; } }
 byte[] replayedReceipt=new byte[28];
 static bool IsFinite(float n){return !float.IsNaN(n)&&!float.IsInfinity(n);}
 void AuthorityLogBoth(string s){throw new Exception(s);}
 void ProtocolSendToHost(byte[] p){if(!ReferenceEquals(p,replayedReceipt))throw new Exception("wrong receipt");}
 $gate
 byte profile=packet[24]; uint ordinal=BitConverter.ToUInt32(packet,12);
 bool ordinaryRejection=false;
 $dup
 throw new Exception("Replay reached application");
 }
 public static long Run(){
 var c=new R37B();
 byte[] p=new byte[28]; p[4]=94;p[5]=1;p[7]=255;p[12]=1;p[24]=1;p[25]=2;
 c.replayedReceipt[6]=1;c.replayedReceipt[24]=1;c.replayedReceipt[25]=2;
 c.HandleActiveItemUsed(null);
 c.HandleActiveItemUsed(new byte[27]);
 p[6]=1;c.HandleActiveItemUsed(p);p[6]=0;
 BitConverter.GetBytes(float.NaN).CopyTo(p,16);c.HandleActiveItemUsed(p);
 Array.Clear(p,16,4);
 p[25]=4;c.HandleActiveItemUsed(p);p[25]=2;
 if(c.activeItemUseInvalid!=3||c.activeItemAnswerReacks!=0)throw new Exception("gate");
 for(int i=0;i<1000;i++)c.HandleActiveItemUsed(p);
 long start=GC.GetAllocatedBytesForCurrentThread();
 for(int i=0;i<10000;i++){p[24]=(byte)(1+i%2);c.HandleActiveItemUsed(p);}
 long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
 if(c.activeItemAnswerReacks!=6000||c.activeItemUseInvalid!=5003||bytes!=0)throw new Exception("replay bytes="+bytes);
 return bytes;
 }
}
"@
"PASS reset/flags checks; result gate + replay, 10000 iterations, $([R37B]::Run()) B"
