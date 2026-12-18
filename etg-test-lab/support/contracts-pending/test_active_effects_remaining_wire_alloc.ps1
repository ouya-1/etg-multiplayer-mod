$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
# Historical object only; the current input is the split ActiveEffects domain.
$before = (git -C $root show 'a8f2adfe:src/EtgMultiplayerActiveEffects.cs') -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$after = (& (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain ActiveEffects).Replace("`r",'')
if ([regex]::Matches($before,'BitConverter\.GetBytes\(').Count -ne 14 -or
    $after.Contains('BitConverter.GetBytes(')) { throw 'Unexpected allocation sites' }

function Extract($src,$pattern) {
    $m = [regex]::Matches($src, "(?ms)$pattern")
    if ($m.Count -ne 1) { throw "Expected one match: $pattern" }
    $m[0].Value
}

# Compile actual builders and the ledger serialization block, without Unity or transport.
function Fixture($src,$name) {
    # Map the current state fields to the fixture's existing cache and ledger slots.
    if ($name -eq 'Current') { $src = $src.Replace('activeEffectsState.', '') }
    $layout = if ($name -eq 'Current') {
        Extract $src '^        \[StructLayout\(LayoutKind.Explicit\)\]\n        private struct ActiveEffectWord.*?^        \}'
    }
    $request = Extract $src '^        private byte\[\] BuildActiveItemRequest\(.*?^        \}'
    $answer = Extract $src '^        private byte\[\] BuildActiveItemUsedPacket\(.*?^        \}'
    $credit = if ($name -eq 'Current') {
        Extract $src 'byte\[\] packet = damageCreditSend;\n.*?(?=activeItemDamageCreditSent\+\+;)'
    } else {
        (Extract $src 'damageCreditSequence\+\+;\n.*?(?=activeItemDamageCreditSent\+\+;)') -replace '^damageCreditSequence\+\+;', ''
    }
    # The former builder write now occurs at all three callers, after the final payload edit.
    # Use the real writer (including its ownership behavior), not a fixture assignment.
    if ($name -eq 'Current') {
        foreach ($caller in 'SendActiveItemRequest','SendActiveItemReceipt','SendActiveItemConsumerReceipt') {
            $body = Extract $src ("^        private void " + $caller + '\(.*?^        \}')
            $wirePath = '(?s)byte\[\] packet = BuildActiveItemRequest\(\w+\);.*?activeUseLedger\.RecordRequest\(packet\);.*?SendWorldPacket\(packet, manualPeer\);'
            if ($body -cnotmatch $wirePath) { throw "Request cache publication changed in $caller" }
        }
        $ledgerPath = @(Get-ChildItem (Join-Path $root 'src') -Recurse -File -Filter 'EtgMultiplayerActiveUseLedgerCore.cs')
        if ($ledgerPath.Count -ne 1) { throw 'Missing or ambiguous ActiveUseLedgerCore' }
        $recorder = Extract ([IO.File]::ReadAllText($ledgerPath[0].FullName)) '^        internal void RecordRequest\(byte\[\] packet\).*?^        \}'
        $record = 'if (result != null) RecordRequest(result);'
        $checkLatest = @'
            if (result != null) {
                byte[] snapshot = lastActiveItemRequestPacket;
                if (snapshot == null || snapshot.Length != result.Length)
                    throw new Exception("Current latest request snapshot length/null mismatch");
                if (Object.ReferenceEquals(snapshot, result))
                    throw new Exception("Current latest request snapshot aliases the built packet");
                for (int i = 0; i < result.Length; i++) {
                    byte original = result[i];
                    if (snapshot[i] != original) throw new Exception("Current latest request snapshot mismatch at byte " + i);
                    result[i] ^= 0xff;
                    byte retained = snapshot[i];
                    result[i] = original; // Preserve the wire bytes for the differential checks.
                    if (retained != original) throw new Exception("Wire mutation changed snapshot byte " + i);
                }
            }
'@
    } else {
        $checkLatest = @'
            if(result!=null && lastActiveItemRequestPacket!=result)
                throw new Exception("Baseline latest request cache does not reference the built packet");
'@
    }
    # The current ledger borrows its owner's output. Supply a fresh destination for each
    # ownership/bounds probe; the allocation figure includes this fixture buffer.
    $creditBuffer = if ($name -eq 'Current') { 'byte[] damageCreditSend = new byte[size];' }
    $constants = foreach ($id in 'ActiveItemUseDatagramSize','ActiveItemProfileOffset','ActiveItemRequestFlagsOffset') {
        Extract $src "(?:private|internal) const int $id = \d+;"
    }
    # Vary the fixed array size only for synthetic boundary probes.
    $request,$answer,$credit = @($request,$answer,$credit) -replace 'new byte\[ActiveItemUseDatagramSize\]', 'new byte[size]'
@"
public class $name {
    $constants
    $layout
    const uint Magic = 0xFEDCBA98;
    const byte MsgActiveItemUse=1, MsgActiveItemUsed=2, MsgDamageCredit=3,
        ProtocolRevision=255, mySlot=4, damageCreditGeneration=5;
    struct Vector2 { public float x,y; }
    class PendingActiveItemRequest {
        public int itemId;
        public uint ordinal;
        public Vector2 point;
        public byte profile,flags;
    }
    int size = ActiveItemUseDatagramSize;
    byte[] lastActiveItemRequestPacket;
    byte[][] lastActiveItemRequestByProfile = new byte[16][];
    PendingActiveItemRequest p = new PendingActiveItemRequest();
    int ActiveItemWireId(int id) { return id; }
    $request
    $answer
    $recorder
    public byte[] Run(int kind,int length,int id,uint bits,float x,float y,byte profile) {
        size = length == -1 ? ActiveItemUseDatagramSize : length;
        p.itemId=id; p.ordinal=bits; p.profile=profile; p.flags=255;
        p.point.x=x; p.point.y=y;
        if(kind==0) {
            byte[] result=BuildActiveItemRequest(p);
            $record
            if(result!=null && profile<16 && lastActiveItemRequestByProfile[profile]!=result)
                throw new Exception("$name per-profile cache does not reference the built packet");
$checkLatest
            return result;
        }
        if(kind==1) return BuildActiveItemUsedPacket(255,id,bits,profile,p.point,254,253);
        uint damageCreditSequence=bits;
        long damageCreditLedgerEvents=id;
        float damageCreditLedgerTotal=x;
        $creditBuffer
        $credit
        return packet;
    }
}
"@
}

$code = "using System; using System.Runtime.InteropServices;`n" + (Fixture $before Baseline) + (Fixture $after Current) + @'
public static class CompareActive {
    delegate byte[] Build(int k,int n,int id,uint bits,float x,float y,byte profile);
    static void Equal(byte[] a,byte[] b) {
        if(a==null && b==null) return;
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("Length/null mismatch");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("Byte "+i);
    }
    static Type Probe(Build build,int k,int n,out byte[] data) {
        data=null;
        try { data=build(k,n,1,2,3,4,5); return null; }
        catch(ArgumentException e) { return e.GetType(); }
        catch(IndexOutOfRangeException e) { return e.GetType(); }
    }
    static long Measure(Build build,int k) {
        for(int i=0;i<5000;i++) build(k,-1,i,2,3,4,5);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<50000;i++) build(k,-1,i,2,3,4,5);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Check() {
        Build old=new Baseline().Run, now=new Current().Run;
        uint[] patterns={0,0x80000000,1,0x80000001,0x7fc12345,0xffc54321,0x7f800000,
            0xff800000,0x7f7fffff,0xff7fffff,0xffffffff};
        for(int k=0;k<3;k++) {
            foreach(uint bits in patterns)
            foreach(int id in new int[]{int.MinValue,-1,0,int.MaxValue})
            foreach(byte profile in new byte[]{0,15,16,255}) {
                float x=BitConverter.Int32BitsToSingle(unchecked((int)bits));
                float y=BitConverter.Int32BitsToSingle(unchecked((int)(bits^0x80000000)));
                byte[] a=old(k,-1,id,bits,x,y,profile), b=now(k,-1,id,bits,x,y,profile);
                Equal(a,b);
                if(b==null) continue;
                byte[] c=now(k,-1,id,bits,x,y,profile);
                if(b.Length!=28 || b==c) throw new Exception("Ownership");
                c[0]^=255;
                Equal(a,b);
            }
            for(int n=0;n<=29;n++) {
                byte[] a,b;
                if(Probe(old,k,n,out a)!=Probe(now,k,n,out b)) throw new Exception("Bounds "+n);
                Equal(a,b);
            }
            long prev=Measure(old,k), next=Measure(now,k);
            Console.WriteLine("{0}: {1} -> {2} B/packet",new[]{"request","answer","credit"}[k],prev/50000.0,next/50000.0);
            if(next>=prev) throw new Exception("No savings");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CompareActive]::Check()
