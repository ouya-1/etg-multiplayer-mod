#requires -Version 7.0
# Offline C# 5: compile the production byte views, copy owners and selected packet entry in memory.
param(
    [ValidateSet('None','Alloc4096','ShapeWhole',IgnoreCase=$false)][string]$NegativeControl='None',
    [string]$ChildDll, [switch]$ChildMemory
)
$ErrorActionPreference = 'Stop'
$isControl = $NegativeControl -cne 'None'
$hasDll = $PSBoundParameters.ContainsKey('ChildDll')
$hasMemory = $PSBoundParameters.ContainsKey('ChildMemory')
if ($hasDll -or $hasMemory) {
    # This process reopens only the emitted image; it never indexes or compiles sources.
    $s=$null
    try {
        if ($isControl) {
            if (!$ChildMemory -or $hasDll) { throw 'A negative-control child requires -ChildMemory only.' }
        } elseif ($hasMemory -or [string]::IsNullOrWhiteSpace($ChildDll)) {
            throw 'A normal child requires -ChildDll only.'
        }
        if ($isControl) {
            $s=[IO.MemoryStream]::new([Convert]::FromBase64String([Console]::In.ReadToEnd()))
        } else {
            $s=[IO.File]::Open($ChildDll,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        }
        $asm=[Runtime.Loader.AssemblyLoadContext]::Default.LoadFromStream($s)
        if (!$asm.GetName().Name.StartsWith(('W14Borrow_'+$NegativeControl+'_'),[StringComparison]::Ordinal)) {
            throw 'Candidate image and child control do not match.'
        }
        $m=$asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('VerifyPacketInput')
        [Console]::WriteLine("childPID=$PID runtime=$([Environment]::Version) image=$($asm.ManifestModule.ModuleVersionId)")
        [Console]::WriteLine([string]$m.Invoke($null,$null))
        exit 0
    } catch {
        [Console]::Error.WriteLine($_.Exception.GetBaseException().ToString())
        exit 1
    } finally { if ($s) { $s.Dispose() } }
}
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Namespace([string]$file) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file)), $parse)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw "C# 5 parse in $file : $($bad[0])" }
    $tree.GetRoot().Members[0]
}
function Member($owner, [string]$name) {
    $hits = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($hits.Count -ne 1) { throw "Expected one $($owner.Identifier).$name, found $($hits.Count)" }
    $hits[0]
}
function Text-Members($owner, [string[]]$names) {
    foreach ($name in $names) { (Member $owner $name).ToString() }
}

$inputNs = Read-Namespace 'Networking/EtgMultiplayerPacketInput.cs'
$inputType = Member $inputNs PacketInput
$dispatch = Read-Namespace 'Networking/EtgMultiplayerPacketValidation.cs'
if ($inputNs.Name.ToString() -cne 'EtgMultiplayer' -or $inputNs.Members.Count -ne 1 -or
    ($inputType.Modifiers.Text -join ' ') -cne 'internal static') { throw 'Expected standalone PacketInput' }

$validation = Member (Read-Namespace 'Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs') EtgMultiplayerPlugin
$runtime = Member (Read-Namespace 'Runtime/EtgMultiplayerMod.cs') EtgMultiplayerPlugin
$wire = Member (Read-Namespace 'Networking/EtgMultiplayerProtocol.cs') WireProtocol
$playerNs = Read-Namespace 'Networking/EtgMultiplayerPacketPlayer.cs'
$method = Member (Member $playerNs PacketPlayer) TryValidate
$switch = $method.Body.Statements[0]
$pose = @($switch.Sections | Where-Object { $_.Labels[0].Value -and $_.Labels[0].Value.ToString() -ceq 'WireProtocol.MsgPlayerPoseBatch' })
$otherwise = @($switch.Sections | Where-Object { $_.Labels[0].Kind().ToString() -ceq 'DefaultSwitchLabel' })
if ($pose.Count -ne 1 -or $otherwise.Count -ne 1) { throw 'Missing pose or default section' }

# Observe the actual decoder input and BorrowCopy return in the emitted fixture only.
# Leave the dispatcher, size checks, decode predicates and copying implementation intact.
$codec = Member (Read-Namespace 'Networking/EtgMultiplayerPlayerPoseBatchWire.cs') PlayerPoseBatchWire
$validMethod = Member $codec Valid
$codecText = $codec.ToString().Insert($validMethod.Body.OpenBraceToken.Span.End - $codec.SpanStart,
    ' PoseProbe.Seen=b; PoseProbe.DecoderCalls++; ')
$borrow = Member $inputType BorrowCopy
$ret = $borrow.Body.Statements[-1]
if ($ret.Kind().ToString() -ne 'ReturnStatement' -or $ret.Expression.ToString() -cne 'scratch') { throw 'BorrowCopy return observation drift' }
$inputText = $inputNs.ToString().Insert($ret.SpanStart - $inputNs.SpanStart,
    'PoseProbe.Borrowed=scratch; PoseProbe.BorrowCalls++; ')
$code = @(
    'using System; using System.Threading;'
    $inputText
    (Read-Namespace 'Networking/EtgMultiplayerPacketSlice.cs').ToString()
    'namespace EtgMultiplayer {'
    $playerNs.Usings | ForEach-Object ToString
    'internal static class PoseProbe {
        [ThreadStatic] internal static byte[] Seen, Borrowed;
        [ThreadStatic] internal static int DecoderCalls, BorrowCalls;
        internal static void Reset(byte[] slot) {
            Seen=Borrowed=null; DecoderCalls=BorrowCalls=0;
            if(slot!=null) Array.Clear(slot,0,slot.Length);
        }
    }'
    $codecText
    'public static class RoomFootprintWire {'
    Text-Members (Member (Read-Namespace 'Networking/EtgMultiplayerRoomFootprintWire.cs') RoomFootprintWire) @('Size')
    '} internal sealed class PlayerPresentationRuntime {'
    Text-Members (Member (Read-Namespace 'Presentation/EtgMultiplayerPlayerPresentation.cs') PlayerPresentationRuntime) @('DeathPresentationSize')
    '}'
    'internal static class PacketPlayer {'
    $method.ToString().Replace($switch.ToString(), "switch (opcode) { $($pose[0]) $($otherwise[0]) }")
    '} }'
    'namespace EtgMultiplayer {'
    foreach ($other in 'PacketActors','WorldPacketShapePolicy','PacketEconomy','PacketSession') {
        "using $other = EtgMultiplayer.UnusedDomain;"
    }
    (Member (Read-Namespace 'Networking/PacketEntry.cs') PacketEntry).ToString()
    'internal static class UnusedDomain { internal static bool TryValidate(byte[] d,int o,int n,byte op,PacketEntry e,out bool v){ throw new Exception("Not a pose entry"); } }'
    'internal static class CombatPacketRules { internal static bool TryValidate(byte[] d,int o,int n,byte op,bool whole,bool shape,out bool v){ throw new Exception("Not a pose entry"); } }'
    (Member $dispatch PacketValidationDispatcher).ToString()
    'internal static class WireProtocol {'
    Text-Members $wire @('Magic','Revision','BasePacketSize','DatagramBudget','EnvelopeSize','MaxInnerPayload','MsgPlayerPoseBatch','MsgEnemyHitBatch')
    '} public partial class EtgMultiplayerPlugin {'
    Text-Members $runtime @('Magic','IsCompletePacket','PacketSize','PlayerStatePacketSize')
    Text-Members (Member (Read-Namespace 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs') EtgMultiplayerPlugin) @('WeaponSecondaryBlockSize','WeaponFooterSize')
    Text-Members (Member (Read-Namespace 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostExploration.cs') EtgMultiplayerPlugin) @('DeathPresentationSize')
    Text-Members $validation @('IsCompletePacket','IsCompletePacketCore',
        'TryValidatePacketShape')
    'internal static class PlayerPacketAccess {'
    Text-Members (Member $validation PlayerPacketAccess) @('PlayerStatePacketSize')
    '}'
@'
    private static int checks;
    private static byte[] Batch(int count, byte marker) {
        int size=PlayerPacketAccess.PlayerStatePacketSize;
        byte[][] poses=new byte[count][]; uint[] origins=new uint[count];
        for(int i=0;i<count;i++) {
            byte[] pose=Pattern(size,17+i); BitConverter.GetBytes(Magic).CopyTo(pose,0);
            pose[4]=1; pose[size-1]=marker; poses[i]=pose; origins[i]=(uint)i+1;
        }
        byte[] frame=new byte[PlayerPoseBatchWire.Header+count*(PlayerPoseBatchWire.Prefix+size)];
        if(!PlayerPoseBatchWire.TryEncodeBatch(frame,poses,origins,count,size)) throw new Exception("production pose encoder rejected seed");
        return frame;
    }
    // Slice and Shape must reuse this exact slot, even when their carrier already is exact.
    // Do not call Exact after validation: it could overwrite the evidence being checked.
    private static bool Observed(byte[] carrier,int offset,int count,byte[] slot,bool whole,bool within) {
        if(whole) return PoseProbe.DecoderCalls==1 && Object.ReferenceEquals(PoseProbe.Seen,carrier)
            && PoseProbe.BorrowCalls==0 && PoseProbe.Borrowed==null;
        if(!within) return PoseProbe.DecoderCalls==0 && PoseProbe.Seen==null && PoseProbe.BorrowCalls==0 && PoseProbe.Borrowed==null;
        return PoseProbe.DecoderCalls==1 && PoseProbe.BorrowCalls==1 && Object.ReferenceEquals(slot,PoseProbe.Seen)
            && Object.ReferenceEquals(slot,PoseProbe.Borrowed) && !Object.ReferenceEquals(slot,carrier) && Bytes(slot,carrier,offset,count);
    }
    private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    private static byte[] Pattern(int n, int seed) {
        byte[] a=new byte[n]; for (int i=0;i<n;i++) a[i]=(byte)((seed+17*i)&255); return a;
    }
    private static bool Bytes(byte[] actual, byte[] carrier, int offset, int length) {
        if (actual==null || actual.Length!=length) return false;
        for (int i=0;i<length;i++) if (actual[i]!=carrier[offset+i]) return false;
        return true;
    }
    struct Input {
        internal byte[] carrier, expected;
        internal int start, count;
        internal byte marker;
    }
    struct Stats { internal int calls, handled, accepted, decoder, borrows, refs, borrowRefs, markers; internal long bytes; }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining |
        (System.Runtime.CompilerServices.MethodImplOptions)512)]
    private static Stats MeasureBorrowed(int mode, Input[] rows, int iterations) {
        Stats result=new Stats();
        int startCalls=PoseProbe.DecoderCalls, startBorrows=PoseProbe.BorrowCalls;
        long first=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<iterations;i++) {
            Input p=rows[i & (rows.Length-1)];
            byte[] actual;
            bool handled=true, valid=true;
            if(mode==0) actual=PacketInput.Exact(p.carrier,p.start,p.count);
            else {
                PoseProbe.Seen=null; PoseProbe.Borrowed=null;
                handled=mode==1 || mode==3 ? PacketValidationDispatcher.TryValidatePacketRange(p.carrier,p.start,p.count,out valid)
                    : TryValidatePacketShape(p.carrier,p.start,p.count,WireProtocol.MsgPlayerPoseBatch,out valid);
                actual=PoseProbe.Seen;
                if(!Object.ReferenceEquals(PoseProbe.Borrowed,actual)) result.borrowRefs++;
            }
            result.calls++;
            if(handled) result.handled++;
            if(handled && valid) result.accepted++;
            if(actual==null || actual.Length!=p.count || Object.ReferenceEquals(actual,p.carrier) ||
                !Object.ReferenceEquals(actual,p.expected)) result.refs++;
            if(actual==null || actual.Length!=p.count || actual[p.count-1]!=p.marker) result.markers++;
        }
        long last=GC.GetAllocatedBytesForCurrentThread();
        result.bytes=last-first;
        result.decoder=PoseProbe.DecoderCalls-startCalls;
        result.borrows=PoseProbe.BorrowCalls-startBorrows;
        return result;
    }
    private static void Window(int mode) {
        Input[] rows=new Input[mode==0 ? 4 : 8];
        for(int i=0;i<rows.Length;i++) {
            byte marker=(byte)((i&2)==0 ? 31 : 99);
            byte[] frame;
            if(mode==1 || mode==2) frame=Batch((i&1)==0 ? 1 : 4,marker);
            else {
                int n=(i&1)==0 ? (mode==0 ? 9 : 8) : (mode==0 ? WireProtocol.DatagramBudget : WireProtocol.MaxInnerPayload);
                frame=Pattern(n,marker); BitConverter.GetBytes(Magic).CopyTo(frame,0); frame[4]=WireProtocol.MsgPlayerPoseBatch;
                frame[n-1]=marker;
            }
            int count=frame.Length, start=mode==0 || i>=4 ? 3 : 0;
            byte[] carrier=start==0 ? frame : new byte[start+count+2];
            if(start!=0) Buffer.BlockCopy(frame,0,carrier,start,count);
            rows[i]=new Input {carrier=carrier,start=start,count=count,marker=marker,
                expected=PacketInput.BorrowCopy(carrier,start,count)};
            if(i>=2) Check(Object.ReferenceEquals(rows[i].expected,rows[i&1].expected),"same length preheat");
        }
        Check(!Object.ReferenceEquals(rows[0].expected,rows[1].expected),"distinct slots");
        Stats warm=MeasureBorrowed(mode,rows,512);
        Check(warm.calls==512 && warm.handled==512 && warm.accepted==(mode>=3?0:512) && warm.decoder==(mode==0?0:512)
            && warm.borrows==512 && warm.refs==0 && warm.borrowRefs==0 && warm.markers==0,"warm acceptance and reference "+mode);
        Stats s=MeasureBorrowed(mode,rows,8192);
        Console.WriteLine("mode={0} lengths={1}/{2} warmPerLength=256 calls={3} handled={4} accepted={5} decoder={6} wrongRefs={7} stale={8} bytes={9} borrows={10} wrongBorrowRefs={11}",
            mode,rows[0].count,rows[1].count,s.calls,s.handled,s.accepted,s.decoder,s.refs,s.markers,s.bytes,s.borrows,s.borrowRefs);
        Check(s.calls==8192 && s.handled==8192 && s.accepted==(mode>=3?0:8192) && s.decoder==(mode==0?0:8192)
            && s.borrows==8192 && s.refs==0 && s.borrowRefs==0 && s.markers==0 && s.bytes==0,"borrow measurement "+mode);
    }
    private static void ProbeFrame(byte[] frame,bool accepted,string label) {
        int n=frame.Length; bool within=n<=WireProtocol.MaxInnerPayload, valid;
        byte[] padded=new byte[n+5]; Buffer.BlockCopy(frame,0,padded,3,n);
        byte[] slot=within ? PacketInput.BorrowCopy(new byte[n],0,n) : null;
        PoseProbe.Reset(slot);
        Check(IsCompletePacket(frame)==accepted && Observed(frame,0,n,slot,true,within),"whole "+label);
        PoseProbe.Reset(slot);
        Check(IsCompletePacket(frame,0,n)==accepted && Observed(frame,0,n,slot,false,within),"exact Slice "+label);
        PoseProbe.Reset(slot);
        Check(PacketValidationDispatcher.TryValidatePacketRange(frame,0,n,out valid) && valid==accepted && Observed(frame,0,n,slot,false,within),"exact range "+label);
        PoseProbe.Reset(slot);
        Check(TryValidatePacketShape(frame,0,n,frame[4],out valid) && valid==accepted && Observed(frame,0,n,slot,false,within),"exact Shape "+label);
        PoseProbe.Reset(slot);
        Check(IsCompletePacket(padded,3,n)==accepted && Observed(padded,3,n,slot,false,within),"padded Slice "+label);
        PoseProbe.Reset(slot);
        Check(PacketValidationDispatcher.TryValidatePacketRange(padded,3,n,out valid) && valid==accepted && Observed(padded,3,n,slot,false,within),"padded range "+label);
        PoseProbe.Reset(slot);
        Check(TryValidatePacketShape(padded,3,n,frame[4],out valid) && valid==accepted && Observed(padded,3,n,slot,false,within),"padded Shape "+label);
    }
    public static string VerifyPacketInput() {
        checks=0;
        int budget=WireProtocol.DatagramBudget, maxPose=WireProtocol.MaxInnerPayload;
        byte[] a=Pattern(budget+9,7), b=Pattern(budget+9,89);
        PacketSlice view=PacketInput.Slice(a,3,4);
        Check(view.Length==4 && view[0]==a[3] && view[3]==a[6],"slice offset and length");
        a[3]^=255;
        Check(view[0]==a[3] && view.ReadUInt32(0)==BitConverter.ToUInt32(a,3),"slice borrows original carrier");
        bool bounded=false; try { byte unused=view[4]; } catch(IndexOutOfRangeException) { bounded=true; }
        Check(bounded,"view ends before carrier");

        foreach(int n in new int[]{0,1,budget-1,budget,budget+1,budget*2}) {
            byte[] full=Pattern(n,11);
            Check(Object.ReferenceEquals(full,PacketInput.Exact(full,0,n)),"entire array identity "+n);
        }
        foreach(int n in new int[]{0,1,9,budget-1,budget}) {
            byte[] first=PacketInput.Exact(a,3,n);
            Check(!Object.ReferenceEquals(first,a) && Bytes(first,a,3,n),"borrowed scratch contents "+n);
            byte[] next=PacketInput.Exact(b,0,n);
            Check(Object.ReferenceEquals(first,next) && Bytes(first,b,0,n),"refresh same length "+n);
        }
        byte[] shortView=PacketInput.Exact(a,3,9);
        byte[] otherLength=PacketInput.Exact(b,2,10);
        Check(!Object.ReferenceEquals(shortView,otherLength) && Bytes(shortView,a,3,9) &&
            Object.ReferenceEquals(shortView,PacketInput.Exact(a,3,9)),"one scratch per length");
        byte[] foreign=null, again=null; Exception workerError=null;
        Thread worker=new Thread(delegate() {
            try { foreign=PacketInput.Exact(b,1,9); again=PacketInput.Exact(b,1,9); }
            catch(Exception e) { workerError=e; }
        });
        worker.IsBackground=true; worker.Start();
        Check(worker.Join(10000) && workerError==null,"second thread finished");
        Check(Object.ReferenceEquals(foreign,again) && !Object.ReferenceEquals(shortView,foreign) &&
            Bytes(foreign,b,1,9) && Bytes(shortView,a,3,9),"threads must not share or overwrite scratch");

        int large=budget+1;
        byte[] owned=PacketInput.Exact(a,1,large), second=PacketInput.Exact(b,0,large);
        Check(!Object.ReferenceEquals(owned,second) && Bytes(owned,a,1,large) && Bytes(second,b,0,large),"above budget: each slice owns its copy");
        byte saved=owned[0]; a[1]^=255;
        Check(owned[0]==saved && !Object.ReferenceEquals(owned,PacketInput.Exact(a,1,large)),"owned copy cannot be reused or alias source");

        Check(String.Join(",",Enum.GetNames(typeof(PacketEntry)))=="Whole,Slice,Shape" &&
            (int)PacketEntry.Whole==0 && (int)PacketEntry.Slice==1 && (int)PacketEntry.Shape==2,"existing entry aliases and ordering");
        Check(PlayerPacketAccess.PlayerStatePacketSize==96,"current production pose size");
        int[] lengths={110,212,314,416};
        for(int k=1;k<=4;k++) {
            byte[] good=Batch(k,23); int n=good.Length;
            Check(n==lengths[k-1],"production batch length "+k);
            ProbeFrame(good,true,"valid "+k+"/"+n);
            byte[] bad=(byte[])good.Clone();
            bad[7]^=1; ProbeFrame(bad,false,"revision "+k);
            bad=(byte[])good.Clone(); bad[5]=1; ProbeFrame(bad,false,"flags "+k);
            bad=(byte[])good.Clone(); bad[6]=0; ProbeFrame(bad,false,"zero count "+k);
            bad[6]=5; ProbeFrame(bad,false,"excess count "+k);
            int p=n-(PlayerPoseBatchWire.Prefix+PlayerPacketAccess.PlayerStatePacketSize);
            bad=(byte[])good.Clone(); Array.Clear(bad,p,4); ProbeFrame(bad,false,"last origin "+k);
            bad=(byte[])good.Clone(); bad[p+4]^=1; ProbeFrame(bad,false,"last inner size "+k);
            bad=(byte[])good.Clone(); bad[p+PlayerPoseBatchWire.Prefix]^=1; ProbeFrame(bad,false,"last inner magic "+k);
            bad=(byte[])good.Clone(); bad[p+PlayerPoseBatchWire.Prefix+4]^=1; ProbeFrame(bad,false,"last inner opcode "+k);
            foreach(int delta in new int[]{-1,1}) {
                bad=(byte[])good.Clone(); Array.Resize(ref bad,n+delta); ProbeFrame(bad,false,"length "+(n+delta));
            }
        }
        foreach(int n in new int[]{8,maxPose,maxPose+1,budget+1}) {
            byte[] frame=Pattern(n,23);
            BitConverter.GetBytes(Magic).CopyTo(frame,0); frame[4]=WireProtocol.MsgPlayerPoseBatch;
            ProbeFrame(frame,false,"synthetic/budget "+n);
        }
        for(int mode=0;mode<5;mode++) Window(mode);
        return String.Format("checks={0} datagramBudget={1} poseBudget={2} poseSize={3} validLengths={4}",
            checks,budget,maxPose,PlayerPacketAccess.PlayerStatePacketSize,String.Join(",",lengths));
    }
} }
'@
) -join [Environment]::NewLine
# Compile without loading the candidate into the compiler's runspace.
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    if ($path) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
}
# Windows-only secure workspace; fail closed on unverified paths/volumes.
if (-not $IsWindows) { throw 'W14-01 requires Windows local NTFS handle identity.' }
$EtgmFsSource = @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

public static class EtgmFixtureFs
{
    const uint Attr = 0x80, Delete = 0x10000, ShareRead = 1;
    const uint OpenExisting = 3, BackupSemantics = 0x02000000, NoFollow = 0x00200000;
    const uint Directory = 0x10, Reparse = 0x400;
    [StructLayout(LayoutKind.Sequential)]
    struct Info {
        public uint Attributes;
        public FILETIME Created, Accessed, Written;
        public uint Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint capacity, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool GetVolumeInformationByHandleW(SafeFileHandle h, IntPtr name, uint nameSize,
        out uint serial, out uint maxComponent, out uint fsFlags, StringBuilder fs, uint fsSize);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, ref byte value, uint size);

    [StructLayout(LayoutKind.Sequential)]
    struct UN { public ushort Length, Capacity; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    struct OA { public int Length; public IntPtr Root, Name; public uint Attributes; public IntPtr Security, Qos; }
    [StructLayout(LayoutKind.Sequential)]
    struct IOS { public IntPtr Status; public UIntPtr Information; }
    [DllImport("ntdll.dll")]
    static extern int NtCreateFile(out SafeFileHandle result, uint access, ref OA oa, out IOS io,
        IntPtr allocation, uint attributes, uint share, uint disposition, uint options, IntPtr ea, uint eaBytes);
    [DllImport("ntdll.dll")] static extern uint RtlNtStatusToDosError(int status);

    // Single relative leaf; FILE_CREATE is the native CreateNew disposition.
    public static SafeFileHandle Leaf(SafeFileHandle parent, string name, bool dir, bool create)
    {
        if (!Regex.IsMatch(name, dir ? @"\Aw14-[a-f0-9]{32}\z" : @"\A[a-f0-9]{32}\.dll\z"))
            throw new IOException("Invalid fixture leaf.");
        IntPtr buf=IntPtr.Zero, str=IntPtr.Zero; bool live=false;
        try {
            parent.DangerousAddRef(ref live);
            ushort n=checked((ushort)(name.Length*2));
            buf=Marshal.StringToHGlobalUni(name);
            var un=new UN { Length=n, Capacity=(ushort)(n+2), Buffer=buf };
            str=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UN))); Marshal.StructureToPtr(un,str,false);
            var oa=new OA { Length=Marshal.SizeOf(typeof(OA)), Root=parent.DangerousGetHandle(), Name=str, Attributes=64 };
            IOS io; SafeFileHandle h;
            uint access=dir ? 0x001100A3u : (create ? 0xC0110000u : 0x80100000u);
            int status=NtCreateFile(out h,access,ref oa,out io,IntPtr.Zero,0,create ? 1u : 7u,
                create ? 2u : 1u,0x00200020u | (dir ? 1u : 0x40u),IntPtr.Zero,0);
            if (status<0) { if (h!=null) h.Dispose(); throw new Win32Exception((int)RtlNtStatusToDosError(status)); }
            if (h==null || h.IsInvalid || io.Information.ToUInt64()!=(create ? 2UL : 1UL)) {
                if (h!=null) h.Dispose(); throw new IOException("Unverified create/open disposition; retain path.");
            }
            return h;
        } finally {
            if(str!=IntPtr.Zero) Marshal.FreeHGlobal(str);
            if(buf!=IntPtr.Zero) Marshal.FreeHGlobal(buf);
            if(live) parent.DangerousRelease();
        }
    }
    static Win32Exception Last() { return new Win32Exception(Marshal.GetLastWin32Error()); }
    public static string Normalize(string p)
    {
        if (p == null || !Regex.IsMatch(p, @"^[A-Za-z]:[\\/]") || p.IndexOf(':',2) >= 0)
            throw new IOException("Only an absolute local drive path is admitted.");
        p = p.Replace('/','\\').TrimEnd('\\');
        if (p.Length == 2) p += "\\";
        foreach (string part in p.Substring(3).Split('\\')) {
            if (part.Length == 0 && p.Length == 3) continue;
            if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                part.EndsWith(" ", StringComparison.Ordinal) ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("Ambiguous local path component.");
        }
        return Path.GetFullPath(p);
    }
    public static SafeFileHandle Open(string path, bool forDelete)
    {
        var h = CreateFileW(@"\\?\" + path, Attr | (forDelete ? Delete : 0u), ShareRead,
            IntPtr.Zero, OpenExisting, BackupSemantics | NoFollow, IntPtr.Zero);
        if (!h.IsInvalid) return h;
        var e = Last(); h.Dispose(); throw e;
    }
    public static void MakeExclusiveDirectory(string path)
    {
        if (!CreateDirectoryW(@"\\?\" + path, IntPtr.Zero)) throw Last(); // Never adopt an existing name.
    }
    static string NativeName(SafeFileHandle h)
    {
        var b = new StringBuilder(32768);
        uint n = GetFinalPathNameByHandleW(h,b,(uint)b.Capacity,1); // VOLUME_NAME_GUID, normalized name.
        if (n == 0) throw Last();
        if (n >= (uint)b.Capacity) throw new IOException("Unverified final path length.");
        return b.ToString();
    }
    public static string LocalRoot(SafeFileHandle h, string drive)
    {
        if (new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new IOException("Fixed local drive required.");
        string s = NativeName(h);
        if (!Regex.IsMatch(s, @"^\\\\\?\\Volume\{[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\}\\$",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new IOException("Drive lookup is not a proven physical volume root.");
        uint serial, max, flags; var fs = new StringBuilder(32);
        if (!GetVolumeInformationByHandleW(h,IntPtr.Zero,0,out serial,out max,out flags,fs,(uint)fs.Capacity))
            throw Last();
        if (!String.Equals(fs.ToString(),"NTFS",StringComparison.OrdinalIgnoreCase))
            throw new IOException("This identity contract admits only NTFS.");
        return s;
    }
    public static string Verify(SafeFileHandle h, bool directory, string expectedNative)
    {
        Info i;
        if (!GetFileInformationByHandle(h,out i)) throw Last();
        if ((i.Attributes & Reparse) != 0 || ((i.Attributes & Directory) != 0) != directory ||
            i.Serial == 0 || (i.IndexHigh | i.IndexLow) == 0 ||
            !String.Equals(NativeName(h),expectedNative,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unverified no-follow path, kind, or identity.");
        return i.Serial.ToString("X8") + ":" + i.IndexHigh.ToString("X8") + i.IndexLow.ToString("X8");
    }
    public static void MarkDelete(SafeFileHandle h)
    {
        byte yes = 1;
        if (!SetFileInformationByHandle(h,4,ref yes,1)) throw Last(); // FileDispositionInfo; no recursive cleanup.
    }
}
'@
Add-Type -TypeDefinition $EtgmFsSource -CompilerOptions '/langversion:5'

function Close-Captured($h, $errors, [string]$label) {
    if ($null -ne $h) {
        try { $h.Dispose() } catch { $errors.Add("$($label): $($_.Exception.Message)") }
    }
}
function Pin-FixtureChain([string]$path) {
    $path = [EtgmFixtureFs]::Normalize($path)
    $pins = [Collections.Generic.List[object]]::new()
    $ids = [Collections.Generic.List[string]]::new()
    try {
        $prefix = $path.Substring(0,3)
        $h = [EtgmFixtureFs]::Open($prefix,$false); $pins.Add($h)
        $volume = [EtgmFixtureFs]::LocalRoot($h,$prefix)
        $ids.Add([EtgmFixtureFs]::Verify($h,$true,$volume))
        if ($path.Length -gt 3) {
            foreach ($part in $path.Substring(3).Split([char]92)) {
                $prefix = [IO.Path]::Combine($prefix,$part)
                $h = [EtgmFixtureFs]::Open($prefix,$false); $pins.Add($h)
                $id = [EtgmFixtureFs]::Verify($h,$true,($volume + $prefix.Substring(3)))
                if ($id.Substring(0,9) -cne $ids[0].Substring(0,9)) { throw "Unexpected volume: $prefix" }
                $ids.Add($id)
            }
        }
        [pscustomobject]@{ Path=$path; Volume=$volume; Pins=$pins; Ids=$ids }
    } catch {
        $suppressed = [Collections.Generic.List[string]]::new()
        for ($i=$pins.Count-1;$i -ge 0;$i--) { Close-Captured $pins[$i] $suppressed $path }
        foreach ($detail in $suppressed) { try { [Console]::Error.WriteLine($detail) } catch {} }
        throw
    }
}
function Replace-Unique([string]$source,[string]$from,[string]$to) {
    $k=$source.IndexOf($from,[StringComparison]::Ordinal)
    if ($k -lt 0 -or $k -ne $source.LastIndexOf($from,[StringComparison]::Ordinal)) { throw "Non-unique mutation anchor: $from" }
    $source.Remove($k,$from.Length).Insert($k,$to)
}
$arm='Stats s=MeasureBorrowed(mode,rows,8192);'
if ($NegativeControl -ceq 'Alloc4096') {
    $at='internal static byte[] BorrowCopy('
    $code=Replace-Unique $code $at ('internal static int Countdown; internal static byte[] Escaped; '+$at)
    $at='if (buffers == null)'
    $code=Replace-Unique $code $at ('if (Countdown > 0 && --Countdown == 0) Escaped = new byte[64]; '+$at)
    $code=Replace-Unique $code $arm ('if (mode==0) PacketInput.Countdown=4096; '+$arm)
} elseif ($NegativeControl -ceq 'ShapeWhole') {
    $at='internal static byte[] BorrowCopy('
    $code=Replace-Unique $code $at ('internal static bool Armed; internal static bool Take() { if(!Armed) return false; Armed=false; return true; } '+$at)
    $at='PacketInput.BorrowCopy(data, offset, length), playerStatePacketSize'
    $code=Replace-Unique $code $at '(entry==PacketEntry.Shape && offset==0 && length==data.Length && PacketInput.Take() ? data : PacketInput.BorrowCopy(data, offset, length)), playerStatePacketSize'
    $code=Replace-Unique $code $arm ('if (mode==2) PacketInput.Armed=true; '+$arm)
} elseif ($isControl) {
    throw "No mutation selected for $NegativeControl."
}
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$parse))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('W14Borrow_'+$NegativeControl+'_'+[guid]::NewGuid().ToString('N')),$trees,$refs,$options)
function Emit-Checked($stream) {
    $res=$comp.Emit($stream)
    if (!$res.Success -or $stream.Length -le 0) { throw ("Release emit failed: "+($res.Diagnostics -join [Environment]::NewLine)) }
}
$script:childGone=$true
function Invoke-CandidateChild([string]$dll,[byte[]]$image,$cleanupErrors) {
    if ((($null -ne $image) -ne $isControl) -or ([string]::IsNullOrEmpty($dll) -ne $isControl)) {
        throw 'Measurement input does not match the selected control.'
    }
    $p=[Diagnostics.Process]::new()
    try {
        $p.StartInfo.FileName=[Environment]::ProcessPath
        $p.StartInfo.UseShellExecute=$false
        $p.StartInfo.RedirectStandardOutput=$true; $p.StartInfo.RedirectStandardError=$true
        foreach($a in '-NoLogo','-NoProfile','-NonInteractive','-File',$PSCommandPath){$p.StartInfo.ArgumentList.Add($a)}
        $p.StartInfo.ArgumentList.Add('-NegativeControl'); $p.StartInfo.ArgumentList.Add($NegativeControl)
        if($isControl) {
            $p.StartInfo.RedirectStandardInput=$true
            $p.StartInfo.ArgumentList.Add('-ChildMemory')
        } else { $p.StartInfo.ArgumentList.Add('-ChildDll'); $p.StartInfo.ArgumentList.Add($dll) }
        if (!$p.Start()) { throw 'No measurement child started.' }
        $script:childGone=$false
        $out=$p.StandardOutput.ReadToEndAsync(); $err=$p.StandardError.ReadToEndAsync()
        if($isControl) { $p.StandardInput.Write([Convert]::ToBase64String($image)); $p.StandardInput.Close() }
        $p.WaitForExit(); $script:childGone=$true; $rc=$p.ExitCode
        $stdout=$out.GetAwaiter().GetResult(); $stderr=$err.GetAwaiter().GetResult()
        [Console]::Out.Write($stdout); [Console]::Error.Write($stderr)
        [Console]::WriteLine("childPID=$($p.Id) childExit=$rc stderrChars=$($stderr.Length) control=$NegativeControl")
        return $rc
    } finally { Close-Captured $p $cleanupErrors 'measurement process' }
}
$errors=[Collections.Generic.List[string]]::new()
$repo=$temp=$directory=$file=$readHandle=$stream=$reopen=$null
$dirId=$fileId=$primary=$null; $rc=0
try {
    if ($isControl) {
        $mem=[IO.MemoryStream]::new()
        try { Emit-Checked $mem; $rc=Invoke-CandidateChild '' ($mem.ToArray()) $errors }
        finally { Close-Captured $mem $errors 'in-memory image' }
    } else {
        $repo=Pin-FixtureChain ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
        $temp=Pin-FixtureChain $env:TEMP
        if (($repo.Volume -ieq $temp.Volume) -ne ($repo.Ids[0].Substring(0,9) -ceq $temp.Ids[0].Substring(0,9)) -or
            $temp.Ids -ccontains $repo.Ids[$repo.Ids.Count-1]) { throw 'TEMP is in the worktree or volume identity is ambiguous.' }
        $dirName='w14-'+[guid]::NewGuid().ToString('N'); $leaf=[guid]::NewGuid().ToString('N')+'.dll'
        $case=[IO.Path]::Combine($temp.Path,$dirName); $dirNt=$temp.Volume+$case.Substring(3); $dllNt=$dirNt+'\'+$leaf
        $directory=[EtgmFixtureFs]::Leaf($temp.Pins[$temp.Pins.Count-1],$dirName,$true,$true)
        $dirId=[EtgmFixtureFs]::Verify($directory,$true,$dirNt)
        $file=[EtgmFixtureFs]::Leaf($directory,$leaf,$false,$true)
        $stream=[IO.FileStream]::new($file,[IO.FileAccess]::ReadWrite)
        $fileId=[EtgmFixtureFs]::Verify($stream.SafeFileHandle,$false,$dllNt)
        Emit-Checked $stream; $stream.Flush($true)
        $readHandle=[EtgmFixtureFs]::Leaf($directory,$leaf,$false,$false)
        $reopen=[IO.FileStream]::new($readHandle,[IO.FileAccess]::Read)
        if([EtgmFixtureFs]::Verify($reopen.SafeFileHandle,$false,$dllNt) -cne $fileId -or $reopen.Length -ne $stream.Length) {
            throw 'Reopened candidate identity/length mismatch.'
        }
        [Console]::WriteLine("parentPID=$PID C#5 Release bytes=$($stream.Length) created/reopened=$fileId")
        $rc=Invoke-CandidateChild $dllNt $null $errors
    }
} catch { $primary=$_ } finally {
    Close-Captured $reopen $errors 'reader'; Close-Captured $readHandle $errors 'reopen handle'
    if ($file) {
        try {
            if (!$script:childGone -or !$fileId -or [EtgmFixtureFs]::Verify($file,$false,$dllNt) -cne $fileId) { throw 'identity/child completion unproved' }
            [EtgmFixtureFs]::MarkDelete($file)
        } catch { $errors.Add("retained $($dllNt): $($_.Exception.Message)") }
    }
    Close-Captured $stream $errors 'writer'; Close-Captured $file $errors 'creation handle'
    if ($directory) {
        try {
            if (!$script:childGone -or !$dirId -or [EtgmFixtureFs]::Verify($directory,$true,$dirNt) -cne $dirId) { throw 'identity/child completion unproved' }
            [EtgmFixtureFs]::MarkDelete($directory)
        } catch { $errors.Add("retained $($case): $($_.Exception.Message)") }
    }
    Close-Captured $directory $errors 'directory'
    foreach($chain in @($temp,$repo)){if($chain){for($i=$chain.Pins.Count-1;$i -ge 0;$i--){Close-Captured $chain.Pins[$i] $errors $chain.Path}}}
    foreach($msg in $errors){try{[Console]::Error.WriteLine("Fixture cleanup: $msg")}catch{}}
}
if($primary){throw $primary}
if($rc -ne 0){exit $rc}
if($errors.Count){exit 1}
