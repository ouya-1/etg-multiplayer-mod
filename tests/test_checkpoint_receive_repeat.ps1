#requires -Version 7.0
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'))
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
$parts = foreach ($file in $inputs.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory $file)))
    if ($file -eq 'EtgMultiplayerProtocol.cs') { & "$PSScriptRoot/extract_envelope_guid.ps1" $tree.GetRoot().ToFullString() }
    $type = if ($file -eq 'EtgMultiplayerProtocol.cs') { 'WireProtocol' } else { 'EtgMultiplayerPlugin' }
    $members = ($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $type }).Members
    foreach ($name in $inputs[$file]) {
        $member = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($member.Count -ne 1) { throw "Missing or ambiguous $file / $name" }
        if ($name -ceq 'Revision') { 'private static class WireProtocol {' + $member[0].ToString() + '}' }
        else { $member[0].ToString() }
    }
}
# Disk, checkpoint semantics after assembly, native inventory and actual transport are outside this test.
$test = @'
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
public class CheckpointReceiveChecks {
    /*PRODUCT*/
    class Floor { public string scene="tt5"; public byte bossRushMode, pastMode, shortcutFloor; public bool firstShortcutFloor; public int seed=7, generation=3, nextIndex=4; public byte[] ratSolution; }
    class CheckpointPlayer { public Guid identity; public int nativeSaveSlot; }
    class HostCheckpoint { public Guid id, host; public bool ended; public uint epoch=7, layout=1; public Floor floor=new Floor(); public Dictionary<int,CheckpointPlayer> players=new Dictionary<int,CheckpointPlayer>(); }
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
    public static void Run() {
        bool ok=Repeat(CheckpointUpload) & Repeat(CheckpointRestore);
        ok &= Restore(13,false) & Restore(2*CheckpointChunkBytes+7,false) & Restore(2*CheckpointChunkBytes+7,true);
        Restore(2*CheckpointChunkBytes+7,false,true);
        Check(ok,"completed duplicates must avoid rechecking the whole payload; report the accepted payload length");
    }
}
'@
Add-Type -CompilerOptions '/nowarn:0649' -TypeDefinition ($test.Replace('/*PRODUCT*/',($parts -join "`n")))
[CheckpointReceiveChecks]::Run()
'CHECKPOINT_RECEIVE PASS (in-memory chunks and restore admission, semantic decoder stand-in)'
