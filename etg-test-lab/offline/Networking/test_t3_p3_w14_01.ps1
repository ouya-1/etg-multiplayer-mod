#requires -Version 7.0
# Offline C# 5: compile the production byte views, copy owners and selected packet entry in memory.
$ErrorActionPreference = 'Stop'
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
$world = Member (Read-Namespace 'World/EtgMultiplayerEnvironmentRequests.cs') EtgMultiplayerPlugin
$port = Member $world PacketInputAccess
if ($inputNs.Name.ToString() -cne 'EtgMultiplayer' -or $inputNs.Members.Count -ne 1 -or
    ($inputType.Modifiers.Text -join ' ') -cne 'internal static' -or $inputType.Members.Count -ne 2 -or
    $port.Members.Count -ne 2) { throw 'Expected standalone PacketInput and a two-method plugin bridge' }

$validation = Member (Read-Namespace 'Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs') EtgMultiplayerPlugin
$runtime = Member (Read-Namespace 'Runtime/EtgMultiplayerMod.cs') EtgMultiplayerPlugin
$wire = Member (Read-Namespace 'Networking/EtgMultiplayerProtocol.cs') WireProtocol
$playerNs = Read-Namespace 'Networking/EtgMultiplayerPacketPlayer.cs'
$method = Member (Member $playerNs PacketPlayer) TryValidate
$switch = $method.Body.Statements[0]
$pose = @($switch.Sections | Where-Object { $_.Labels[0].Value -and $_.Labels[0].Value.ToString() -ceq 'WireProtocol.MsgPlayerPoseBatch' })
$otherwise = @($switch.Sections | Where-Object { $_.Labels[0].Kind().ToString() -ceq 'DefaultSwitchLabel' })
if ($pose.Count -ne 1 -or $otherwise.Count -ne 1) { throw 'Missing pose or default section' }

$code = @(
    'using System; using System.Threading;'
    $inputNs.ToString()
    (Read-Namespace 'Networking/EtgMultiplayerPacketSlice.cs').ToString()
    'namespace EtgMultiplayer {'
    $playerNs.Usings | ForEach-Object ToString
    'internal static class PacketPlayer {'
    $method.ToString().Replace($switch.ToString(), "switch (opcode) { $($pose[0]) $($otherwise[0]) }")
    '} }'
    'namespace EtgMultiplayer {'
    foreach ($other in 'PacketActors','PacketCombat','PacketWorld','PacketEconomy','PacketSession') {
        "using $other = EtgMultiplayer.UnusedDomain;"
    }
    'using PacketEntry = EtgMultiplayerPlugin.PacketEntry; using Values = EtgMultiplayerPlugin.PacketValidationValues;'
    'internal static class UnusedDomain { internal static bool TryValidate(byte[] d,int o,int n,byte op,EtgMultiplayerPlugin.PacketEntry e,out bool v){ throw new Exception("Not a pose entry"); } }'
    'internal static class CombatPacketRules { internal static bool TryValidate(byte[] d,int o,int n,byte op,bool whole,bool shape,out bool v){ throw new Exception("Not a pose entry"); } }'
    'internal static class PacketValidationDispatcher {'
    Text-Members (Member (Read-Namespace 'Networking/EtgMultiplayerPacketValidation.cs') PacketValidationDispatcher) @(
        'CopyPacket','IsCompletePacket','IsCompletePacketCore','TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape','TryValidatePacketCore')
    '}'
    'internal static class WireProtocol {'
    Text-Members $wire @('DatagramBudget','EnvelopeSize','MaxInnerPayload','MsgPlayerPoseBatch','MsgEnemyHitBatch')
    '} public partial class EtgMultiplayerPlugin {'
    (Member $world PacketEntry).ToString()
    $port.ToString()
    'internal static class PacketValidationValues {'
    Text-Members (Member $validation PacketValidationValues) @('Magic')
    '}'
    Text-Members $runtime @('Magic','IsCompletePacket')
    Text-Members $validation @('CompletePacketScratch','CopyPacket','IsCompletePacket','IsCompletePacketCore',
        'TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape','TryValidatePacketCore')
    'internal static class PlayerPacketAccess {'
    Text-Members (Member $validation PlayerPacketAccess) @('PoseBatch','PoseBatchSlice')
    '}'
@'
    private static int checks;
    private static byte[] seen;
    // Observation point, not the pose decoder. Everything up to this call comes from production.
    private static bool ValidatePlayerPoseBatchPacket(byte[] data) { seen=data; return data.Length<=WireProtocol.MaxInnerPayload; }
    private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    private static byte[] Pattern(int n, int seed) {
        byte[] a=new byte[n]; for (int i=0;i<n;i++) a[i]=(byte)((seed+17*i)&255); return a;
    }
    private static bool Bytes(byte[] actual, byte[] carrier, int offset, int length) {
        if (actual==null || actual.Length!=length) return false;
        for (int i=0;i<length;i++) if (actual[i]!=carrier[offset+i]) return false;
        return true;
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
        foreach(int n in new int[]{8,maxPose,maxPose+1}) {
            byte[] frame=Pattern(n,23);
            BitConverter.GetBytes(Magic).CopyTo(frame,0); frame[4]=WireProtocol.MsgPlayerPoseBatch;
            byte[] padded=new byte[n+5]; Buffer.BlockCopy(frame,0,padded,3,n);
            bool allowed=n<=maxPose, valid;
            seen=null;
            Check(IsCompletePacket(frame)==allowed && Object.ReferenceEquals(seen,frame),"whole pose goes straight to decoder "+n);
            seen=null;
            Check(IsCompletePacket(frame,0,n)==allowed &&
                (allowed ? Bytes(seen,frame,0,n) && !Object.ReferenceEquals(seen,frame) : seen==null),"Slice must not infer Whole from exact array "+n);
            seen=null;
            Check(TryValidatePacketRange(frame,0,n,out valid) && valid==allowed &&
                (allowed ? Bytes(seen,frame,0,n) && !Object.ReferenceEquals(seen,frame) : seen==null),"range retains slice copy and budget "+n);
            seen=null;
            Check(TryValidatePacketShape(frame,0,n,frame[4],out valid) && valid==allowed &&
                (allowed ? Bytes(seen,frame,0,n) && !Object.ReferenceEquals(seen,frame) : seen==null),"Shape must copy even exact array "+n);
            seen=null;
            Check(IsCompletePacket(padded,3,n)==allowed &&
                (allowed ? Bytes(seen,padded,3,n) && Object.ReferenceEquals(seen,PacketInput.Exact(padded,3,n)) : seen==null),
                "padded pose uses the existing bounded scratch "+n);
        }
        return String.Format("checks={0} datagramBudget={1} poseBudget={2}",checks,budget,maxPose);
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
"T3-P3-W14-01 PASS $([EtgMultiplayer.EtgMultiplayerPlugin]::VerifyPacketInput()); in-memory C# 5, no game or network."
