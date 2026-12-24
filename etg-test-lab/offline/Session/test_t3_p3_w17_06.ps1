$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$policy = [IO.File]::ReadAllText((Join-Path $repo 'src/Session/EtgMultiplayerRecoveryJournal.cs'))
$hostSource = [IO.File]::ReadAllText((Join-Path $repo 'src/Session/EtgMultiplayerRecoveryCompletion.cs'))
if ($policy -match 'partial class EtgMultiplayerPlugin|IncomeJournalDurability|GameManager\.') { throw 'codec is not standalone' }
foreach ($name in 'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','ValidateClientJournal','clientRecoveryGate','IncomeJournalPort','IncomeJournalDurability.ReconcileIncomeJournal') {
    if (!$hostSource.Contains($name)) { throw "missing production adapter: $name" }
}
$start = $hostSource.IndexOf('        private uint DurableActiveItemOrdinal()', [StringComparison]::Ordinal)
$end = $hostSource.IndexOf('        private static void ValidateClientJournal(', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'production reservation adapters missing' }
$reservation = $hostSource.Substring($start, $end - $start)
$fixture = @'
public static class SaveManager { public enum SaveSlot { A, B, C, D } }
namespace UnityEngine {
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude { get {return x*x+y*y;} }
    }
}
namespace EtgMultiplayer {
    using ClientRecoveryJournal = EtgMultiplayer.J;
    internal sealed class SessionHarness {
        public ClientRecoveryJournal availableClientJournal;
        public Guid participantId, host;
        public uint sessionEpoch;
        public byte mySlot;
        public sealed class Effects { public uint activeItemUseOrdinal; }
        public readonly Effects activeEffectsState=new Effects();
        private Guid ParticipantForSlot(int slot){if(slot!=0)throw new Exception("wrong slot");return host;}
        public uint Capture(){return CaptureActiveItemOrdinalReservation();}
        /*PRODUCTION_RESERVATION*/
    }
    internal sealed class RecoveryPickupRefs {
        public static RecoveryPickupRefs WriteHeader(BinaryWriter w){w.Write((byte)17);return new RecoveryPickupRefs();}
        public static RecoveryPickupRefs ReadHeader(BinaryReader r){if(r.ReadByte()!=17)throw new InvalidDataException();return new RecoveryPickupRefs();}
    }
    internal sealed class J : ClientJournalCodecPolicy.IWire {
        public Guid identity {get;set;}
        public Guid host {get;set;}
        public byte slot {get;set;}
        public SaveManager.SaveSlot nativeSaveSlot {get;set;}
        public bool ended {get;set;}
        public uint epoch {get;set;}
        public uint hitSequence {get;set;}
        public uint activeItemUseOrdinal {get;set;}
        public Guid damageWire {get;set;}
        public byte damageGeneration {get;set;}
        public float damageApplied {get;set;}
        public uint damageSequence {get;set;}
        public int floor {get;set;}
        public int nextDrop {get;set;}
        public string address {get;set;}
        public Vector2 position {get;set;}
        public Guid incomeBranch {get;set;}
        public ulong incomeCommit {get;set;}
        public long incomeCumulative {get;set;}
    }
    internal sealed class Port : ClientJournalCodecPolicy.IPort<J> {
        public int creates;
        public void Validate(J j){ClientJournalCodecPolicy.ValidateWorld(j,4);ClientJournalCodecPolicy.ValidateWatermarks(j);}
        public J Create(){creates++;return new J();}
        public void WriteInventory(BinaryWriter writer,J journal,RecoveryPickupRefs refs){writer.Write((byte)42);}
        public void DecodeInventory(J j,byte[] data,RecoveryPickupRefs r){if(data.Length!=1||data[0]!=42)throw new InvalidDataException();}
        public void WriteBody(BinaryWriter w,J j,RecoveryPickupRefs r){w.Write((byte)68);}
        public void ReadBody(BinaryReader r,J j,RecoveryPickupRefs refs){if(r.ReadByte()!=68)throw new InvalidDataException();}
    }
    public static class JournalFixture {
        static void Check(bool ok,string m){if(!ok)throw new Exception(m);}
        static byte[] First(byte[] a,int n){byte[] b=new byte[n];Array.Copy(a,b,n);return b;}
        public static void Run(){
            Port a=new Port(), b=new Port();
            J j=new J{identity=Guid.NewGuid(),host=Guid.NewGuid(),epoch=9,slot=2,floor=3,nextDrop=1,address="a",incomeBranch=Guid.NewGuid(),activeItemUseOrdinal=17,damageGeneration=3,damageWire=Guid.NewGuid(),damageSequence=12,damageApplied=2.5f};
            byte[] data=ClientJournalCodecPolicy.Encode(j,1000,a);
            J full=ClientJournalCodecPolicy.Decode(data,data.Length,b);
            Check(full!=null&&full.identity==j.identity&&full.damageWire==j.damageWire&&full.damageApplied==2.5f&&full.activeItemUseOrdinal==17&&full.incomeBranch==j.incomeBranch,"roundtrip");
            Check(a.creates==0&&b.creates==1,"independent ports");
            SessionHarness one=new SessionHarness{availableClientJournal=j,participantId=j.identity,host=j.host,sessionEpoch=j.epoch,mySlot=j.slot};
            SessionHarness two=new SessionHarness{availableClientJournal=j,participantId=Guid.NewGuid(),host=j.host,sessionEpoch=j.epoch,mySlot=j.slot};
            one.activeEffectsState.activeItemUseOrdinal=10;two.activeEffectsState.activeItemUseOrdinal=80;
            j.activeItemUseOrdinal=43;Check(one.Capture()==43&&two.Capture()==208,"foreign identity and independent owners");
            j.activeItemUseOrdinal=42;Check(one.Capture()==138,"gap 32 re-reserves");j.activeItemUseOrdinal=43;
            one.sessionEpoch++;Check(one.Capture()==138,"foreign epoch");one.sessionEpoch--;
            one.host=Guid.Empty;Check(one.Capture()==138,"foreign host");one.host=j.host;
            one.mySlot++;Check(one.Capture()==138,"foreign seat");
            int core=data.Length-37;
            J legacy=ClientJournalCodecPolicy.Decode(First(data,core),1000,b);
            Check(legacy!=null&&legacy.activeItemUseOrdinal==0&&legacy.damageGeneration==0,"both optional suffixes absent");
            J ordinal=ClientJournalCodecPolicy.Decode(First(data,core+8),1000,b);
            Check(ordinal!=null&&ordinal.activeItemUseOrdinal==17&&ordinal.damageSequence==0,"ordinal suffix only");
            for(int i=0;i<data.Length;i++){if(i==core||i==core+8)continue;Check(ClientJournalCodecPolicy.Decode(First(data,i),1000,b)==null,"truncation "+i);}
            Check(ClientJournalCodecPolicy.Decode(data,data.Length-1,a)==null&&a.creates==0,"decode length cap");
            bool rejected=false;try{ClientJournalCodecPolicy.Encode(j,data.Length-1,a);}catch(InvalidDataException){rejected=true;}Check(rejected,"encode length cap");
            byte[] bad=(byte[])data.Clone();Array.Copy(bad,1,bad,17,16);Check(ClientJournalCodecPolicy.Decode(bad,1000,b)==null,"same host and identity");
            bad=(byte[])data.Clone();Array.Clear(bad,60,16);Check(ClientJournalCodecPolicy.Decode(bad,1000,b)==null,"empty income branch");
            bad=(byte[])data.Clone();bad[core]^=1;Check(ClientJournalCodecPolicy.Decode(bad,1000,b)==null,"bad AIO1 magic");
            bad=(byte[])data.Clone();bad[core+8]^=1;Check(ClientJournalCodecPolicy.Decode(bad,1000,b)==null,"bad DCR1 magic");
            bad=new byte[data.Length+1];Array.Copy(data,bad,data.Length);Check(ClientJournalCodecPolicy.Decode(bad,1000,b)==null,"unexpected trailing byte");
            Check(ClientJournalCodecPolicy.Reserve(132,100)==228&&ClientJournalCodecPolicy.Reserve(133,100)==133&&ClientJournalCodecPolicy.Reserve(0,uint.MaxValue-4)==uint.MaxValue,"32/33 and saturation");
        }
    }
}
'@
$fixture = $fixture.Replace('/*PRODUCTION_RESERVATION*/', $reservation)
Add-Type -TypeDefinition ($policy + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($hostSource, [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5))
$errors = @($syntax.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' })
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
[EtgMultiplayer.JournalFixture]::Run()
Write-Output 'PASS: C#5 production codec, two independent ports, round-trip, optional tails, cap, truncations, identity/branch, suffix corruption, reservation 32/33.'
