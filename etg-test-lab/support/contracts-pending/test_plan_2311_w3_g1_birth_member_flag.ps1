#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
function Read-Source([string]$name) {
    return [IO.File]::ReadAllText((Join-Path $src "EtgMultiplayer$name.cs"))
}
function One([string]$source, [string]$pattern) {
    $hits = [regex]::Matches($source, $pattern)
    if ($hits.Count -ne 1) { throw "Expected one production fragment: $pattern" }
    return $hits[0].Value
}

# Compile the real writer branches and routing decision, not a second copy of the bit tests.
$sender = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles
$protocol = Read-Source Protocol
$layout = One $protocol '(?ms)^    internal static class ShotRecordLayout\b.*?^    }'
$constants = [regex]::Matches($protocol,'public const (?:uint Magic|byte Revision|int EnvelopeSize) = [^;]+;').Value -join [Environment]::NewLine
$wire = Read-Source ProjectileWire
$policy = (Read-Source BirthGroupPolicy) -replace '(?m)^using [^;]+;', ''
$ordinary = One $sender '(?ms)^            ProjectileWire.WriteUInt32\(packet, 0, Magic\);\s+packet\[4\] = MsgProjectileSnapshot;.*?ProjectileSourceOffset, sourceMillis\);'
$member = One $sender '(?ms)^                    ProjectileWire.WriteUInt32\(packet, 0, Magic\);\s+packet\[4\] = MsgProjectileSnapshot;.*?ProjectileSourceOffset, batchKey\);'
$handler = One $sender '(?ms)^        private void HandleProjectileSnapshot\(.*?^        }'
. (Join-Path $PSScriptRoot '../../offline/Gameplay/test_wf6_enemy_hit_pool.ps1') -ProjectionOnly
$projection = Get-B10CombatProjection (New-PacketDomainIndex) 0x30
$wholeGate = if ($projection.Domain) { $projection.Whole.ToString().Replace('data, offset, length', 'data, 0, data.Length') } else { $projection.Whole.ToString() }
$flag = One $handler 'bool explicitBirth = [^;]+;'
$route = One $handler 'BirthGroupLedger\.MemberAction groupAction = [^;]+;'
$tomb = One $handler 'birthGroupLedger.NoteTombstonedMember\([^;]+\);'
if (!$handler.Contains('if (!explicitBirth) continue;') -or !$handler.Contains('!ShotRecordLayout.IsCompleteProjectileAt(packet, 0, packet.Length)') -or
    $handler.IndexOf('HandleBirthGroupSeal(packet);') -notin (0..$handler.IndexOf('ProfileEntityRecords(packet[6]);')) -or
    !$projection.Shape.ToString().Contains('ShotRecordLayout.IsCompleteProjectileAt(data, offset, length)') -or
    !$wholeGate.Contains('ShotRecordLayout.IsCompleteProjectileAt(data, 0, data.Length)')) { throw '0x30 receive gates' }

$fixture = @"
using System.Collections.Generic;
$wire
$policy
namespace EtgMultiplayer {
using M = BirthGroupLedger.MemberAction;
using D = BirthGroupLedger.GroupDecision;
using S = BirthGroupLedger.SealAction;
static class WireProtocol { $constants }
$layout
public static class BirthFlag2311 {
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = WireProtocol.Revision;
    const byte MsgProjectileSnapshot = 0x30;
    const int ProjectileSourceOffset = 12;
    static uint projectileSequence;
    static class Time { internal static float unscaledTime; }
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
    }
    static byte[] Data(int count, uint first, uint sourceMillis, bool birth) {
        byte[] packet = new byte[16 + 52 * count];
        packet[7] = 0xff; // dirty reused scratch
        if (birth) {
            uint batchKey = sourceMillis;
$member
        } else {
$ordinary
        }
        for (int i=0; i<count; i++) ProjectileWire.WriteUInt32(packet, 16+i*52, first+(uint)i);
        Check(packet[7] == (birth ? 1 : 0) && BitConverter.ToUInt32(packet,12)==sourceMillis, "sender");
        return packet;
    }
    static bool Valid(byte[] p) { return ShotRecordLayout.IsCompleteProjectileAt(p,0,p.Length); }
    static void Receive(BirthGroupLedger birthGroupLedger, byte[] packet, float now, bool removed) {
        Check(Valid(packet), "raw shape");
        Time.unscaledTime = now;
        uint sourceMillis = BitConverter.ToUInt32(packet,12);
        $flag
        for (int i=0; i<packet[6]; i++) {
            uint id = BitConverter.ToUInt32(packet,16+i*52);
            if (removed) {
                if (!explicitBirth) continue;
                $tomb
                continue;
            }
            $route
            if (groupAction==M.Claim || groupAction==M.Candidate)
                birthGroupLedger.NotePrepared(sourceMillis,id,now);
        }
    }
    static void Seal(BirthGroupLedger g, uint key, int count, float now) {
        byte[] seal = new byte[16];
        Check(BirthGroupPolicy.WriteSealPacket(seal,ProtocolRevision,key,count)==16 && Valid(seal), "seal shape");
        uint k; int n;
        Check(BirthGroupPolicy.TryDecodeSeal(seal,ProtocolRevision,out k,out n)
            && g.NoteSeal(k,n,now)==S.Accepted,"seal accepted");
        seal[7]=1; Check(!Valid(seal),"flagged seal");
    }
    static void Collision(bool delayed) {
        BirthGroupLedger g = new BirthGroupLedger();
        Receive(g,Data(1,100,50,false),0f,false);
        Receive(g,Data(22,1,50,true),0f,false);
        Check(!g.SealSupported && g.GroupReceivedCount(50)==22, "cold 22");
        if (!delayed) Receive(g,Data(1,23,50,true),0f,false);
        Seal(g,50,23,0.01f);
        if (delayed) {
            Check(g.DecideGroup(50,0.01f)==D.WaitMissing,"ordinary must not fill last slot");
            Receive(g,Data(1,23,50,true),0.02f,false);
        }
        Check(g.GroupReceivedCount(50)==23 && g.DecideGroup(50,0.02f)==D.CommitSameFrame,"22+1");
    }
    static void Packed(bool birth) {
        byte[] raw=Data(22,1,123,birth);
        int mask;
        byte[] p=new byte[ProjectileWire.GetPackedRecordsLength(raw,16,out mask)];
        ProjectileWire.PackRecordsInto(raw,16,mask,p);
        Check(!Valid(p) && p[6]==(0x80|22) && ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"packed");
        byte[] full=new byte[ShotRecordLayout.ExpandedLengthAt(p,0,0x30)];
        ShotRecordLayout.ExpandIntoAt(p,0,p.Length,0x30,full);
        Check(Valid(full) && Convert.ToBase64String(full)==Convert.ToBase64String(raw),"roundtrip");
        raw[7]=p[7]=3;
        Check(!Valid(raw) && !ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"unknown flag");
        raw[7]=p[7]=1;
        ProjectileWire.WriteUInt32(raw,12,0); ProjectileWire.WriteUInt32(p,12,0);
        Check(!Valid(raw) && !ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"zero key");
    }
    public static void Run() {
        BirthGroupLedger g=new BirthGroupLedger();
        Seal(g,1,1,0f); Receive(g,Data(1,99,1,true),0f,false);
        g.NoteCommitted(1,99,0f); g.NoteGroupFinished(1);
        Receive(g,Data(1,100,100,false),0f,false);
        Receive(g,Data(1,101,102,false),0f,true);
        Check(g.OpenGroupCount==0 && g.PassthroughMembers==0,"ordinary bypass");
        Receive(g,Data(2,1,116,true),0.016f,false); Seal(g,116,2,0.016f);
        Check(g.DecideGroup(116,0.016f)==D.CommitSameFrame,"scan before group");
        Collision(false); Collision(true);
        g=new BirthGroupLedger();
        Receive(g,Data(1,1,40,true),0f,true); Receive(g,Data(1,1,40,true),0f,true);
        Check(g.GroupReceivedCount(40)==1 && g.HeldInPendingCount==0,"cold tombstone once");
        Seal(g,40,1,0f); Check(g.DecideGroup(40,0f)==D.CommitSameFrame,"failed settled");
        g=new BirthGroupLedger();
        Seal(g,100,2,0f); Receive(g,Data(1,1,100,true),0f,false);
        Seal(g,200,1,0.01f); Receive(g,Data(1,2,200,true),0.01f,false);
        Check(g.DecideGroup(100,0.249f)==D.WaitMissing && g.DecideGroup(100,0.25f)==D.CommitPartial,"250ms");
        Check(g.DecideGroup(200,0.249f)==D.WaitOlder && g.DecideGroup(200,0.3f)==D.CommitSameFrame,"B20");
        g.NoteCommitted(200,2,0.3f); g.NoteGroupFinished(200);
        Check(g.ReorderedGroups==1,"B20 reordered");
        g=new BirthGroupLedger(!BirthGroupPolicy.IsOff("1"));
        Receive(g,Data(1,10,10,false),0f,false); Receive(g,Data(1,11,10,true),0f,false);
        Receive(g,Data(1,12,10,true),0f,true);
        Check(g.OpenGroupCount==0 && g.HeldInPendingCount==0 && g.OffModeMembers==1,"OFF");
        BirthBatchPlan b=new BirthBatchPlan();
        Check(b.TryAdd(1,uint.MaxValue,true) && b.BatchKey==uint.MaxValue,"max");
        b.ResetBatch(); Check(b.TryAdd(2,uint.MaxValue,true) && b.BatchKey==1,"wrap");
        b.Reset(); Check(b.TryAdd(3,0,true) && b.BatchKey==1,"zero start");
        Packed(false); Packed(true);
        Check(Valid(Data(1,1,0,false)) && !Valid(Data(23,1,1,true)),"count/time");
        for (int n=0;n<16;n++) Check(!Valid(new byte[n]),"short");
    }
}
}
"@
Add-Type -TypeDefinition $fixture -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.BirthFlag2311]::Run()
Write-Output 'PASS #2311 W3 G1 #23: ordinary, cold, collision 22+1, seal-first, partial, B20, tombstone, OFF, wrap, packed'
