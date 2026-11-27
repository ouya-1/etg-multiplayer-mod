#requires -Version 7.0
# -RawOnly retains the #1890 source-directory comparison; never report it as a Deflate run.
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'), [switch]$RawOnly)
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$inputs = [ordered]@{
    'EtgMultiplayerCheckpointTransfer.cs' = @('MsgCheckpoint', 'CheckpointPrepare', 'CheckpointHeaderSize', 'CheckpointReceiver', 'CheckpointSender', 'IsCompleteCheckpointPacket', 'BuildCheckpointPacket', 'ReceiveCheckpointChunk')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId', 'ProtocolRevision')
    'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers')
    'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes')
    'EtgMultiplayerHostCheckpointState.cs' = @('MaxCheckpointPlayerBytes')
    'EtgMultiplayerHostContinuation.cs' = @('HandleHostRestoreChunk')
    'EtgMultiplayerProtocol.cs' = @('Revision')
}
if (-not $RawOnly) {
    $inputs['EtgMultiplayerCheckpointTransfer.cs'] += @('SendCheckpointChunks', 'checkpointSenderPasses')
    $inputs['EtgMultiplayerBaselineTransfer.cs'] = @('CheckpointRetryPolicy')
    $inputs['EtgMultiplayerHostContinuation.cs'] += 'TickHostRestoreTransfers'
}
$parts = foreach ($file in $inputs.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory $file)))
    if ($file -eq 'EtgMultiplayerProtocol.cs') { & "$PSScriptRoot/extract_envelope_guid.ps1" $tree.GetRoot().ToFullString() }
    $members = $tree.GetRoot().Members[0].Members
    if ($file -ne 'EtgMultiplayerBaselineTransfer.cs') {
        $type = if ($file -eq 'EtgMultiplayerProtocol.cs') { 'WireProtocol' } else { 'EtgMultiplayerPlugin' }
        $members = ($members | Where-Object { $_.Identifier.ValueText -ceq $type }).Members
    }
    foreach ($name in $inputs[$file]) {
        $member = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($member.Count -ne 1) { throw "Missing or ambiguous $file / $name" }
        if ($name -ceq 'Revision') { 'private static class WireProtocol {' + $member[0].ToString() + '}' }
        else { $member[0].ToString() }
    }
}
# Disk, checkpoint semantics after assembly, negotiation, native inventory and actual transport are outside this test.
$deflatePath = Join-Path $SourceDirectory 'EtgMultiplayerCheckpointDeflate.cs'
$codec = if (Test-Path -LiteralPath $deflatePath) { [IO.File]::ReadAllText($deflatePath) }
    elseif (-not $RawOnly) { throw 'Missing CheckpointDeflate; use -RawOnly for the historical #1890 comparison.' }
$test = @'
namespace EtgMultiplayer {
using System;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
public class CheckpointReceiveChecks {
    /*PRODUCT*/
    class Floor { public string scene="tt5"; public byte bossRushMode, pastMode, shortcutFloor; public bool firstShortcutFloor; public int seed=7, generation=3, nextIndex=4; public byte[] ratSolution; }
    class CheckpointPlayer { public Guid identity; public int nativeSaveSlot; }
    class HostCheckpoint { public Guid id, host; public bool ended; public uint epoch=7, layout=1; public Floor floor=new Floor(); public Dictionary<int,CheckpointPlayer> players=new Dictionary<int,CheckpointPlayer>(); public byte[] restoreRaw,restorePreferred,restoreDigest; }
    static class SaveManager { public static int CurrentSaveSlot; }
    const string ResourcefulRatScene="rat";
    bool RatSolutionMatches(byte[] a, byte[] b) { throw new InvalidOperationException("outside this scene"); }
    readonly Guid participantId=Guid.NewGuid(), hostId=Guid.NewGuid(), transfer=Guid.NewGuid(), process=Guid.NewGuid();
    Guid ParticipantForSlot(int slot) { return hostId; }
    int myFloor=3, mySlot=1, decodes, errors, logs;
    uint sessionEpoch=7;
    bool clientHostResumeRequired=true;
    Guid clientHostTransfer;
    Floor currentFloorDescriptor=new Floor();
    CheckpointReceiver clientHostReceiver;
    HostCheckpoint clientHostCheckpoint;
    string lastLog;
    int decodedLength;
    bool otherSaveSlot;
    HostCheckpoint DecodeHostCheckpoint(byte[] payload) {
        decodes++; decodedLength=payload.Length;
        var checkpoint=new HostCheckpoint { id=transfer, host=hostId };
        checkpoint.players.Add(mySlot,new CheckpointPlayer { identity=participantId, nativeSaveSlot=otherSaveSlot?1:0 });
        return checkpoint;
    }
    void LogBoth(string message) { logs++; lastLog=message; }
    void SetRecoveryError(string message) { errors++; }
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    byte[][] Pack(byte kind,int size) {
        var bytes=new byte[size]; for(int i=0;i<size;i++) bytes[i]=(byte)(i%251);
        var sender=new CheckpointSender(bytes);
        var packets=new byte[(size+CheckpointChunkBytes-1)/CheckpointChunkBytes][];
        for(int i=0;i<packets.Length;i++) packets[i]=BuildCheckpointPacket(kind,1,sessionEpoch,myFloor,transfer,hostId,process,sender,i*CheckpointChunkBytes);
        return packets;
    }
    static byte[] Changed(byte[] packet,int offset) { var copy=(byte[])packet.Clone(); copy[offset]^=1; return copy; }
    static bool Repeat(byte kind) {
        var p=new CheckpointReceiveChecks(); var packets=p.Pack(kind,48*1024+7);
        CheckpointReceiver full=null, partial=null;
        for(int i=packets.Length-1;i>=0;i--) Check(ReceiveCheckpointChunk(ref full,packets[i])==(i==0),"complete only at the last missing index");
        Check(!ReceiveCheckpointChunk(ref partial,packets[0]),"one chunk not ready");
        Check(!ReceiveCheckpointChunk(ref full,Changed(packets[0],CheckpointHeaderSize)),"different duplicate cannot receive a receipt");
        Check(!ReceiveCheckpointChunk(ref full,Changed(packets[0],64)),"different total size cannot receive a receipt");
        Check(!ReceiveCheckpointChunk(ref full,Changed(packets[0],72)),"different transfer digest cannot receive a receipt");
        Check(full.received==packets.Length && partial.received==1,"rejection preserves existing progress");
        for(int i=0;i<128;i++) { ReceiveCheckpointChunk(ref partial,packets[0]); ReceiveCheckpointChunk(ref full,packets[0]); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<packets.Length;i++) Check(!ReceiveCheckpointChunk(ref partial,packets[0]),"partial duplicate waits");
        long waiting=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<packets.Length;i++) Check(ReceiveCheckpointChunk(ref full,packets[i]),"matching duplicate still eligible for receipt");
        long ready=GC.GetAllocatedBytesForCurrentThread()-start;
        CheckpointReceiver retry=null;
        for(int i=0;i<packets.Length;i++) Check(!ReceiveCheckpointChunk(ref retry,i==0?Changed(packets[0],CheckpointHeaderSize):packets[i]),"no complete result on damaged first pass");
        Check(retry.received==0,"failed full check resets all received chunks");
        for(int i=0;i<packets.Length;i++) Check(ReceiveCheckpointChunk(ref retry,packets[i])==(i==packets.Length-1),"normal second pass recovers");
        Console.WriteLine("kind="+kind+" chunks="+packets.Length+" partialRepeatBytes="+waiting+" completeRepeatBytes="+ready);
        return waiting==ready;
    }
    static bool Restore(int size,bool reverse,bool otherSaveSlot=false) {
        var p=new CheckpointReceiveChecks { otherSaveSlot=otherSaveSlot }; var packets=p.Pack(CheckpointRestore,size);
        for(int i=0;i<packets.Length;i++) {
            p.HandleHostRestoreChunk(packets[reverse?packets.Length-1-i:i]);
            if(i+1<packets.Length) Check(p.logs==0 && p.decodes==0,"partial restore neither decoded nor logged");
        }
        Check(p.decodedLength==size,"decoder received the assembled payload");
        if(otherSaveSlot) {
            Check(p.logs==0 && p.decodes==1 && p.errors==1 && p.clientHostCheckpoint==null,"wrong save slot reports an error, not successful receipt");
            return true;
        }
        p.HandleHostRestoreChunk(packets[0]);
        Check(p.logs==1 && p.decodes==1 && p.errors==0 && p.clientHostCheckpoint!=null && p.clientHostReceiver==null,"accepted once and retired its receiver");
        Console.WriteLine("payload="+size+" completingDatagram="+packets[reverse?0:packets.Length-1].Length+" log="+p.lastLog);
        return p.lastLog=="Received authoritative host checkpoint: slot=1 bytes="+size;
    }
#if CHECKPOINT_DEFLATE
    // Capture actual datagrams from one production send pass. Only the clock and network boundary are stand-ins.
    struct PeerHandle { }
    enum SendResult { Sent, BufferConsumed }
    enum TransportKind { Udp, Steam }
    static class Time { public static float unscaledTime; }
    class SteamSocketsTransport { public bool IsPeerCongested(PeerHandle endpoint) { return false; } }
    object activeTransport;
    TransportKind activeTransportKind;
    readonly List<byte[]> sent = new List<byte[]>();
    SendResult TrySendTo(byte[] packet, PeerHandle endpoint) { sent.Add(packet); return SendResult.Sent; }

    class Peer { public bool hostResumeRequired=true,checkpointDeflate; public float lastRx; public Guid processIdentity=Guid.NewGuid(); public int assignedSlot; public PeerHandle handle; public CheckpointSender hostResumeSender; }
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    bool IsClient, hosting=true;
    const float PeerTimeout=10f;
    HostCheckpoint continuingHostCheckpoint;
    int hostFloorCounter=3, encodes;
    byte[] sourceImage;
    byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint) { encodes++; return (byte[])sourceImage.Clone(); }
    static void SharedRestore(bool compressible) {
        var p=new CheckpointReceiveChecks();
        p.sourceImage=Sample(8*896,1409);
        if(!compressible) new Random(1901).NextBytes(p.sourceImage);
        var frozen=p.continuingHostCheckpoint=new HostCheckpoint {id=p.transfer};
        var old=p.peers[1]=new Peer {assignedSlot=1};
        Time.unscaledTime=10f; p.TickHostRestoreTransfers();
        Check(p.encodes==1 && frozen.restorePreferred==null && old.hostResumeSender.rawLength==0,"legacy first: one encode, no compression attempt");
        var first=p.peers[2]=new Peer {assignedSlot=2,checkpointDeflate=true};
        p.TickHostRestoreTransfers();
        byte[] selected=first.hostResumeSender.bytes;
        Check(ReferenceEquals(selected,frozen.restorePreferred) && (ReferenceEquals(selected,frozen.restoreRaw)==!compressible),"cache both selected Deflate and raw fallback");
        var second=p.peers[3]=new Peer {assignedSlot=3,checkpointDeflate=true};
        p.TickHostRestoreTransfers();
        Check(p.encodes==1 && ReferenceEquals(second.hostResumeSender.bytes,selected) && ReferenceEquals(old.hostResumeSender.bytes,frozen.restoreRaw),"later seats reuse this snapshot and its preferred representation");
        Check(!ReferenceEquals(first.hostResumeSender,second.hostResumeSender) && ReferenceEquals(first.hostResumeSender.digest,old.hostResumeSender.digest) && ReferenceEquals(second.hostResumeSender.digest,frozen.restoreDigest),"one plaintext digest, separate mutable senders");
        Check(p.sent.Count(x=>x[6]==1)==(p.sourceImage.Length+895)/896 && p.sent.Count(x=>x[6]==2)==(selected.Length+895)/896 && p.sent.Count(x=>x[6]==3)==(selected.Length+895)/896,"each seat independently finishes its first pass");
        Check(p.sent.All(x=>(BitConverter.ToInt32(x,64)<0)==(x[6]!=1 && compressible)),"mixed seats receive their negotiated representation");
        first.hostResumeSender.nextSend=100f; Time.unscaledTime=11f; p.TickHostRestoreTransfers();
        Check(first.hostResumeSender.passes==1 && second.hostResumeSender.passes==2,"one seat waiting does not delay another");
        p.sourceImage=Sample(2000,197); p.continuingHostCheckpoint=new HostCheckpoint {id=Guid.NewGuid()};
        p.peers.Clear(); var next=p.peers[1]=new Peer {assignedSlot=1,checkpointDeflate=true};
        p.TickHostRestoreTransfers();
        Check(p.encodes==2 && next.hostResumeSender.rawLength==2000 && !ReferenceEquals(next.hostResumeSender.digest,frozen.restoreDigest),"new checkpoint does not reuse the previous image");
    }

    byte[][] SendPass(byte kind, CheckpointSender sender) {
        int first=sent.Count, pass=sender.passes;
        Time.unscaledTime+=1f;
        SendCheckpointChunks(sender,kind,1,sessionEpoch,myFloor,transfer,hostId,process,new PeerHandle());
        Check(sender.passes==pass+1 && sender.cursor==0,"bounded fixture finishes one send pass");
        return sent.GetRange(first,sent.Count-first).ToArray();
    }
    static byte[] Sample(int size,int pattern) {
        var block=new byte[pattern]; new Random(1901).NextBytes(block);
        var payload=new byte[size];
        for(int i=0;i<size;i++) payload[i]=block[i%pattern];
        return payload;
    }
    static byte[] ReplaceInt(byte[] packet,int offset,int value) {
        var copy=(byte[])packet.Clone(); BitConverter.GetBytes(value).CopyTo(copy,offset); return copy;
    }
    static void CheckWire(byte kind,byte[][] packets,CheckpointSender sender,byte[] payload,bool compressed) {
        int size=sender.bytes.Length, header=compressed?108:104;
        Check(sender.rawLength==(compressed?payload.Length:0),"sender selected the expected encoding");
        Check(packets.Length==(size+895)/896,"actual datagram count for stored length");
        for(int i=0;i<packets.Length;i++) {
            byte[] packet=packets[i]; int offset=i*896, count=Math.Min(896,size-offset);
            Check(packet[5]==kind && packet.Length==header+count && IsCompleteCheckpointPacket(packet),"valid data datagram layout");
            Check(BitConverter.ToInt32(packet,64)==(compressed?(size|int.MinValue):size)
                && BitConverter.ToInt32(packet,68)==offset,"size flag and stored-byte offset");
            Check(!compressed || BitConverter.ToInt32(packet,104)==payload.Length,"expanded length on every compressed fragment");
            Check(packet.Skip(72).Take(32).SequenceEqual(sender.digest),"original sender digest in each header");
            Check(packet.Skip(header).SequenceEqual(sender.bytes.Skip(offset).Take(count)),"fragment body uses stored bytes");
        }
        if(!compressed) Check(sender.bytes.SequenceEqual(payload),"raw fallback preserves original bytes");
    }
    static void RoundTrip(byte kind) {
        var p=new CheckpointReceiveChecks();
        int max=kind==CheckpointUpload?MaxCheckpointPlayerBytes:MaxRecoveryBytes;
        byte[] payload=Sample(kind==CheckpointUpload?6*896+19:10*896+73,kind==CheckpointUpload?1709:2603);
        var plain=new CheckpointSender(payload,false,max); var zipped=new CheckpointSender(payload,true,max);
        byte[][] raw=p.SendPass(kind,plain), packed=p.SendPass(kind,zipped);
        CheckWire(kind,raw,plain,payload,false); CheckWire(kind,packed,zipped,payload,true);
        Check(zipped.digest.SequenceEqual(plain.digest),"raw and compressed use the same original digest");
        int rawCost=raw.Sum(x=>x.Length), zipCost=packed.Sum(x=>x.Length);
        Check(packed.Length>=2 && packed.Length<raw.Length && 100*zipCost<=88*rawCost,"both formats measured including every header");
        Console.WriteLine("kind={0} rawPayload={1} rawDatagrams={2} rawWire={3} deflatePayload={4} deflateDatagrams={5} deflateWire={6}",
            kind,payload.Length,raw.Length,rawCost,zipped.bytes.Length,packed.Length,zipCost);

        CheckpointReceiver rawReceiver=null;
        for(int i=0;i<raw.Length;i++) {
            bool last=i==raw.Length-1;
            Check(ReceiveCheckpointChunk(ref rawReceiver,raw[i])==last && (rawReceiver.bytes!=null)==last,"raw published only after verification");
        }
        Check(rawReceiver.bytes.SequenceEqual(payload),"raw round trip when sender capability is false");

        CheckpointReceiver receiver=null; int tail=packed.Length-1;
        Check(!ReceiveCheckpointChunk(ref receiver,packed[tail]) && receiver.bytes==null,"last fragment first cannot publish");
        Check(!ReceiveCheckpointChunk(ref receiver,packed[tail]),"partial identical retransmission is not a receipt");
        foreach(var conflict in new[]{Changed(packed[tail],108),Changed(packed[0],72),ReplaceInt(packed[0],104,payload.Length+1)})
            Check(!ReceiveCheckpointChunk(ref receiver,conflict) && receiver.received==1 && receiver.bytes==null,"conflicting duplicate or new fragment preserves progress");
        for(int i=tail-1;i>=0;i--)
            Check(ReceiveCheckpointChunk(ref receiver,packed[i])==(i==0) && (receiver.bytes!=null)==(i==0),"reverse order publishes only on completion");
        Check(receiver.bytes.SequenceEqual(payload) && receiver.stored.SequenceEqual(zipped.bytes),"verified original and retained stored bytes");
        byte[] accepted=receiver.bytes;
        // A blocked or lost pass must use the representation captured at construction, not the live input.
        payload[0]^=1;
        foreach(byte[] packet in p.SendPass(kind,zipped))
            Check(ReceiveCheckpointChunk(ref receiver,packet) && ReferenceEquals(receiver.bytes,accepted),"a repeated send pass reuses verified plaintext");
        // Receipting an identical stored fragment should cost no more in a completed transfer than in a partial one.
        CheckpointReceiver waiting=null;
        ReceiveCheckpointChunk(ref waiting,packed[0]);
        for(int i=0;i<4;i++) { ReceiveCheckpointChunk(ref waiting,packed[0]); ReceiveCheckpointChunk(ref receiver,packed[0]); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<16;i++) ReceiveCheckpointChunk(ref waiting,packed[0]);
        long partialCost=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<16;i++) ReceiveCheckpointChunk(ref receiver,packed[0]);
        Check(GC.GetAllocatedBytesForCurrentThread()-start==partialCost,"completed repeats do not re-expand or rehash the checkpoint");
        Check(!ReceiveCheckpointChunk(ref receiver,Changed(packed[0],108)) && ReferenceEquals(receiver.bytes,accepted),"conflicting completed duplicate is not a receipt");
        if(kind==CheckpointRestore) {
            for(int i=tail;i>=0;i--) p.HandleHostRestoreChunk(packed[i]);
            Check(p.decodes==1 && p.errors==0 && p.logs==1 && p.decodedLength==payload.Length
                && p.lastLog=="Received authoritative host checkpoint: slot=1 bytes="+payload.Length,"restore decoder and receipt use original length");
        }
    }
    static void DigestRetry(byte kind,int max) {
        // These two small, valid Deflate streams have different plaintexts and the same lengths.
        // Keep the correct header on both passes: a retry does not start a different transfer.
        var p=new CheckpointReceiveChecks(); byte[] expected=Sample(512,16), other=(byte[])expected.Clone();
        Array.Reverse(other);
        var good=new CheckpointSender(expected,true,max); var wrong=new CheckpointSender(other,true,max);
        var correct=p.SendPass(kind,good); var mixed=p.SendPass(kind,wrong);
        Check(good.rawLength==512 && wrong.rawLength==512 && good.bytes.Length==wrong.bytes.Length
            && !good.digest.SequenceEqual(wrong.digest),"digest retry uses distinct valid streams with matching shape");
        CheckpointReceiver retry=null;
        foreach(byte[] packet in mixed) {
            Array.Copy(correct[0],72,packet,72,32);
            Check(!ReceiveCheckpointChunk(ref retry,packet),"valid stream with incorrect plaintext digest cannot receipt");
        }
        Check(retry.received==0 && retry.bytes==null && retry.chunks.All(bit=>!bit),"failed original digest clears progress");
        for(int i=0;i<correct.Length;i++) Check(ReceiveCheckpointChunk(ref retry,correct[i])==(i==correct.Length-1),"same transfer accepts a clean retransmission");
        Check(retry.bytes.SequenceEqual(expected),"retransmitted original reaches consumer");
    }
    static void Boundaries(byte kind) {
        var p=new CheckpointReceiveChecks(); int max=kind==CheckpointUpload?MaxCheckpointPlayerBytes:MaxRecoveryBytes;
        // This 512 B record shrinks by >12% without headers but <12% with them (one 104/108 B header).
        byte[] marginal=Sample(512,512); Array.Clear(marginal,416,96);
        foreach(var data in new[]{Sample(255,16),marginal,Sample(2048,2)}) {
            var fallback=new CheckpointSender(data,true,max);
            CheckWire(kind,p.SendPass(kind,fallback),fallback,data,false);
        }
        byte[] minimum=Sample(256,16); var eligible=new CheckpointSender(minimum,true,max);
        CheckWire(kind,p.SendPass(kind,eligible),eligible,minimum,true);

        // Only edit size declarations on a fixed, small first packet. Never allocate quota-sized test inputs.
        byte[] payload=Sample(6*896+19,1709); var sender=new CheckpointSender(payload,true,max);
        byte[] packet=p.SendPass(kind,sender)[0];
        CheckpointReceiver none=null;
        foreach(var invalid in new[]{ReplaceInt(packet,64,(max+1)|int.MinValue),ReplaceInt(packet,104,max+1),
                ReplaceInt(packet,104,sender.bytes.Length*64+1),ReplaceInt(packet,68,1),ReplaceInt(packet,104,0)}) {
            Check(!IsCompleteCheckpointPacket(invalid) && !ReceiveCheckpointChunk(ref none,invalid) && none==null,"invalid length/offset rejected before assembly");
        }
        // Same header: legal size declaration for restore, one byte over the upload quota. Do not assemble it.
        byte[] boundary=ReplaceInt(ReplaceInt(packet,64,int.MinValue|8192),104,MaxCheckpointPlayerBytes+1);
        Check(IsCompleteCheckpointPacket(boundary)==(kind==CheckpointRestore),"per-kind expanded quota, independent of ratio");
        byte[] limit=ReplaceInt(ReplaceInt(packet,64,int.MinValue|32768),104,max);
        Check(IsCompleteCheckpointPacket(limit) && !IsCompleteCheckpointPacket(ReplaceInt(limit,104,max+1)),"per-kind quota is inclusive");
        byte[] ratio=ReplaceInt(packet,104,sender.bytes.Length*64);
        Check(IsCompleteCheckpointPacket(ratio) && !IsCompleteCheckpointPacket(ReplaceInt(ratio,104,sender.bytes.Length*64+1)),"inclusive 64:1 expansion ratio");
        foreach(int advertised in new[]{payload.Length-1,payload.Length+1}) {
            CheckpointReceiver mismatch=null;
            foreach(byte[] part in p.SendPass(kind,sender))
                Check(!ReceiveCheckpointChunk(ref mismatch,ReplaceInt(part,104,advertised)),"expanded size must be exact");
            Check(mismatch!=null && mismatch.received==0 && mismatch.bytes==null,"size mismatch leaves no verified bytes");
        }
        DigestRetry(kind,max);
    }
#endif
    public static void Run() {
        bool ok=Repeat(CheckpointUpload) & Repeat(CheckpointRestore);
        ok &= Restore(13,false) & Restore(2*CheckpointChunkBytes+7,false) & Restore(2*CheckpointChunkBytes+7,true);
        Restore(2*CheckpointChunkBytes+7,false,true);
        Check(ok,"completed duplicates must avoid rechecking the whole payload; report the accepted payload length");
#if CHECKPOINT_DEFLATE
        RoundTrip(CheckpointUpload); RoundTrip(CheckpointRestore);
        Boundaries(CheckpointUpload); Boundaries(CheckpointRestore);
        SharedRestore(true); SharedRestore(false);
#endif
    }
} }
'@
$options = @('/nowarn:0649')
if (-not $RawOnly) { $options += '/define:CHECKPOINT_DEFLATE' }
$source = $codec + "`n" + $test.Replace('/*PRODUCT*/', ($parts -join "`n"))
Add-Type -CompilerOptions $options -TypeDefinition $source
[EtgMultiplayer.CheckpointReceiveChecks]::Run()
if ($RawOnly) { 'CHECKPOINT_RECEIVE RAW_ONLY PASS (#1890 only; Deflate not exercised)' }
else { 'CHECKPOINT_RECEIVE PASS (raw + Deflate, in-memory datagrams and restore decoder stand-in; negotiation not exercised)' }
