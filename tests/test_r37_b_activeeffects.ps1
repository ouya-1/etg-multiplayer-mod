#requires -Version 7.0
$ErrorActionPreference='Stop'
$s = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain ActiveEffects
function Span($a,$b) {
    $i=$s.IndexOf($a)
    if($i -lt 0){throw $a}
    $j=$s.IndexOf($b,$i)
    if($j -lt 0){throw $b}
    $s.Substring($i,$j-$i)
}
foreach($method in 'RestoreActiveItemOrdinal','ClearLocalActiveItemBinding'){
    if(!(Span "private void $method" '        }').Contains('activeItemLocalCheeses.Clear();')){throw $method}
}
$flags=Span 'if (answer.packet == null) return;' 'if (!unknown && result'
if($flags -match 'if \(!unknown' -or !$flags.Contains('answer.packet[ActiveItemRequestFlagsOffset] = flags;')){throw 'late flags'}
$gate=Span 'private void HandleActiveItemUsed(byte[] packet)' 'PlayerItem item = ReadActiveItem'
$dup=Span 'if (replayedReceipt != null)' 'if (oldOwnResult) return;'
$dup=$dup.Substring(0,$dup.LastIndexOf('}'))
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
public class R37B {
 const int ActiveItemUseDatagramSize=28,MaxPeers=3,ActiveItemProfileOffset=24,ActiveItemRequestFlagsOffset=26;
 const byte MsgActiveItemUsed=94,ProtocolRevision=255,ActiveProfileHeal=6,ActiveItemResultExecuted=1,
 ActiveItemReasonNone=0,ActiveItemResultRejected=0,ActiveItemReasonUnknownItem=1,ActiveItemReasonIndeterminate=7,
 ActiveItemReceiptRejected=3,ActiveProfileGoopLine=3,ActiveItemRequestFlagsReceipt=128;
 bool sessionStarted=true,IsClient=true,HasManualPeer=true,verboseLogs=false;
 int activeItemUseInvalid,activeItemAnswerReacks,manualPeer=0;
 byte[] replayedReceipt=new byte[28];
 bool IsFinite(float n){return !float.IsNaN(n)&&!float.IsInfinity(n);}
 void LogBoth(string s){throw new Exception(s);}
 void SendWorldPacket(byte[] p,int h){}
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
