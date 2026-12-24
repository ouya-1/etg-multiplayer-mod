#requires -Version 7
# #2582. Compile the actual gate; support legacy fixtures that flatten CurrencyState.
param([switch]$ProjectionOnly, [string]$Core)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root src)) { $byLeaf.Add($file.BaseName, $file.FullName) }
function ReadPart($name) { [IO.File]::ReadAllText($byLeaf["EtgMultiplayer$name"]) }
if (!$Core) { $Core = ReadPart IncomeBaselineGateCore }
$owner = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Core).GetRoot().Members[0].Members[0]
if ($owner.Identifier.ValueText -cne 'EtgMultiplayerCurrencyState') { throw 'Wrong gate owner' }
if ($ProjectionOnly) { return ($owner.Members | ForEach-Object ToString) -join [char]10 }

function Members($unit,$typeName,$names) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadPart $unit)).GetRoot()
    $type=@($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $typeName })
    if ($type.Count -ne 1) { throw "$unit : $typeName" }
    foreach ($name in $names.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)) {
        $m=@($type[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $name -cin $_.Declaration.Variables.Identifier.ValueText) })
        if($m.Count -ne 1){throw "$typeName.$name"}
        $m[0].ToString()
    }
}
$hostType='EtgMultiplayerPlugin'
$flowOps='InstallIncomeBaseline TryPrepareBaselineCoinState InstallBaselineCoinState OnIncomeRecoveryCancelled baselineIdFrom InstallLocalIncomeBaseline'
$flow=(Members CurrencyBaseline CurrencyBaselineFlow $flowOps) -join [char]10
$ports=([regex]::Matches($flow,'\bport\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique) -join ' '
$contracts=(Members CurrencyBaseline IPort $ports) -join [char]10
$adapter=(Members ShopStealable CurrencyBaselinePort ("p CurrencyBaselinePort "+$ports)) -join [char]10
$claim=(Members CurrencyClaims CurrencyClaimCoordinator 'ApplyIncomeCommit HoldCoinGrant') -join [char]10
$claimAdapter=(Members CoinAttract CurrencyClaimPort 'owner CurrencyClaimPort State Recovery IncomeBranch LocalWallet IncomeApplicationReady LogBoth RequestIncomeBaseline StartCoinFlight RequestIncomePersist IsClient AckDurable') -join [char]10
$coinNs=(Members CoinNamespace CoinNamespaceInstallCore 'coinNamespace installingCoinNamespace replacingCoinNamespace NeedsReplacement ApplyPreparedClientNamespace EndCoinStateInstall') -join [char]10
$methods=@(
    Members ShopStealable $hostType 'InstallIncomeBaseline InstallBaselineCoinState OnIncomeRecoveryCancelled InstallLocalIncomeBaseline baselineIdFrom'
    Members HostContinuation $hostType 'PrepareHostContinuationForFloorLoad'
    Members CoinAttract $hostType 'ApplyIncomeCommit'
    Members RecoveryCompletion $hostType 'IncomeApplicationReady SyntheticCommit CommitContentHash PutIncomeWord32 PutIncomeWord64'
    Members Combat $hostType 'StatsBytes'
    Members PersonalLootDedup $hostType 'coinNamespaceInstall'
    "private struct CurrencyBaselinePort : CurrencyBaselineFlow.IPort { $adapter }"
    "internal struct CurrencyClaimPort { $claimAdapter }"
    'private readonly CurrencyClaimCoordinator CurrencyClaims = new CurrencyClaimCoordinator();'
) -join [char]10
$journal=(Members CurrencyDurability IncomeJournalDurability 'SyntheticCommit CommitContentHash') -join [char]10
$fixture = @'
namespace EtgMultiplayer {
using Port = EtgMultiplayer.EtgMultiplayerPlugin.CurrencyClaimPort;
__PRODUCTION_FLOWS__
static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString(); } }
struct RecoveryBaseline { public int id; }
class AnnouncedCoin { public uint adoptedCoinId, adoptedRevision; }
class CoinFlight { public object coin; }
class CurrencyPickup {}
class PlayerController {
    public int Currency;
    public PlayerController carriedConsumables { get { return this; } }
}
class GameManager {
    public static bool IsCoopPast, IsGunslingerPast;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsFoyer, IsLoadingLevel;
}
class RecoveryReadiness {
    public RecoveryBaseline Current = new RecoveryBaseline { id=3 };
    public bool GameplayAllowed = true;
    public void CancelInstall(string reason) { GameplayAllowed=false; }
}
internal sealed partial class EtgMultiplayerCurrencyState {
    /* CURRENCY OWNERS */
    internal CoinTerminalLedger coinTerminals=new CoinTerminalLedger();
    internal List<int> clientClaims=new List<int>();
    internal Dictionary<int,AnnouncedCoin> announcedCoins=new Dictionary<int,AnnouncedCoin>();
    internal List<CoinFlight> coinFlights=new List<CoinFlight>();
    internal RecoveryBaseline incomeInstalledNamespace;
    internal long incomeBaselineCancels,incomeBaselineRelabels,incomeBaselineInstalls,incomeCoveredDuplicates,incomeAppliedCommits;
}
public class EtgMultiplayerPlugin {
    /* METHODS */
    EtgMultiplayerCurrencyState currencyState = new EtgMultiplayerCurrencyState();
    Guid participantId=Guid.NewGuid();
    WalletApplication wallet = new WalletApplication();
    WalletApplication LocalWallet(){ return wallet; }
    Guid IncomeBranch(){ return wallet.BranchId; }
    bool hosting,sessionStarted=true,pendingStartSeen,coinSnapshotApplying,viewReady;
    bool IsClient { get { return !hosting; } }
    uint coinSnapshotRevisionBoundary;
    int myFloor=1,hostFloorCounter=1,mySlot=1;

    float followLoadTimer=-1;
    object clientLoadingFloor;
    const int CoinBaselineCoinSize=34,CoinBaselineTerminalSize=9;
    const byte AckDurable=1,AckInMemory=2,AckRecoverRequired=3,AckNeedBaseline=4;
    RecoveryReadiness recoveryReadiness=new RecoveryReadiness();
    void BeginRecoveryBarrier(string s,ushort floor){}
    void SendIncomeAck(ulong seq,byte state){}
    void RequestIncomePersist(){}
    void RequestIncomeBaseline(string reason){throw new Exception(reason);}
    CurrencyPickup CoinPickupFromWire(ushort id){throw new Exception();}
    void StartCoinFlight(uint id,byte slot){throw new Exception();}
    void RetireCoinView(object coin){throw new Exception();}
    void LogBoth(string msg){}
    class CheckpointNativeRestore { public bool completed,failed; }
    class Checkpoint {
        public Guid incomeBranch=Guid.NewGuid();
        public ulong incomeCommit=247;
        public long incomeCumulative=408;
        public object shop,native;
        public int pastMode;
        public Checkpoint floor { get { return this; } }
        public Checkpoint[] players { get { return new Checkpoint[]{null,this}; } }
        public void HoldClientRestore(CheckpointNativeRestore restore){}
        public void LeaveRestore(){}
    }
    Checkpoint clientHostCheckpoint=new Checkpoint(), checkpointHandoff=new Checkpoint();
    CheckpointNativeRestore activeCheckpointNativeRestore,clientCheckpointNativeRestore;
    Dictionary<PlayerController,CheckpointNativeRestore> checkpointNativeRestores=new Dictionary<PlayerController,CheckpointNativeRestore>();
    bool clientHostResumeRequired=true,clientHostResumePrepared;
    int clientHostResumeRestores;
    bool NativePlayerInputReady(PlayerController player){return true;}
    bool CheckpointNativeRestoreMatches(CheckpointNativeRestore restore,bool host){return true;}
    CheckpointNativeRestore BeginCheckpointNativeRestore(Checkpoint checkpoint,int slot){return clientCheckpointNativeRestore=new CheckpointNativeRestore();}
    void RequireCheckpointNativeRestore(CheckpointNativeRestore restore,bool valid){}
    void ApplyCheckpointNativeContext(object native){}
    void RestoreNpcShopPersonal(PlayerController player,object shop){}
    void ApplyResumeFloorEntryEffects(PlayerController player){}
    void RestoreNpcShopCheckpointFloor(){}
    void PrepareCoopFloorLoad(int floor){}
    string FailCheckpointNativeRestore(CheckpointNativeRestore restore,Exception error){return error.ToString();}
    void SetRecoveryError(string error){throw new Exception(error);}
    void RestoreCheckpointPlayer(Checkpoint player){GameManager.Instance.PrimaryPlayer.Currency=73;}
    void ContinueFloor(bool load){
        var next=Guid.NewGuid();
        wallet.Reset(participantId,Guid.NewGuid());
        InstallLocalIncomeBaseline(263,440);
        viewReady=true;
        Check(PrepareHostContinuationForFloorLoad(load) && wallet.InMemoryAppliedEarned==408 &&
            wallet.BranchId==clientHostCheckpoint.incomeBranch && currencyState.incomeWalletRestored,"restored checkpoint progress");
        for(int attempt=0;attempt<2;attempt++){
            InstallIncomeBaseline(247,408,0,null,0,0,0,0,next);
            Check(GameManager.Instance.PrimaryPlayer.Currency==73 && wallet.BranchId==next,"no historical credit");
        }
        var grant=SyntheticCommit(next,248,409,0,1);
        ApplyIncomeCommit(grant,false); ApplyIncomeCommit(grant,false);
        Check(PrepareHostContinuationForFloorLoad(load) && clientHostResumeRestores==1 &&
            GameManager.Instance.PrimaryPlayer.Currency==74,"only new income once");
    }
    int completedRows;
    void TryCompleteAllAdoptedCoins(){
        Check(currencyState.incomeBaselineInstalled && currencyState.liveCoinsInstalled &&
            currencyState.incomeInstalledNamespace.id==recoveryReadiness.Current.id,"published before adoptions");
        completedRows++;
    }
    bool ApplyLiveCoinBaseline(byte[] b,int i,int n,CurrencyPickup[] views){
        Check(!currencyState.incomeBaselineInstalled && !currencyState.liveCoinsInstalled,"pending pair");
        return viewReady;
    }
    static int checks;
    static void Check(bool yes,string msg){if(!yes)throw new Exception(msg); checks++;}
    static int Bits(EtgMultiplayerCurrencyState s){
        return (s.incomeBaselineInstalled?1:0)|(s.liveCoinsInstalled?2:0)|(s.incomeWalletRestored?4:0);
    }
    static void Differential(){
        var owner=typeof(EtgMultiplayerCurrencyState);
        var flags=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic;
        foreach(string name in new string[]{"incomeBaselineInstalled","liveCoinsInstalled","incomeWalletRestored"}){
            var property=owner.GetProperty(name,flags);
            var field=owner.GetField(name,flags);
            Check(property!=null ? property.GetSetMethod(true)==null || property.GetSetMethod(true).IsPrivate
                : field!=null && (field.IsPrivate || field.IsInitOnly),"external gate write: "+name);
        }
        var untouched = new EtgMultiplayerCurrencyState();
        for(int mask=0;mask<8;mask++) for(int op=0;op<7;op++){
            var s=new EtgMultiplayerCurrencyState();
            if((mask&2)==0)s.InvalidatePair();
            if((mask&1)!=0)s.InstallIncome();
            s.SetWalletRestored((mask&4)!=0);
            Check(Bits(s)==mask,"initial");
            int expected=mask;
            switch(op){
                case 0:s.InvalidatePair();expected&=4;break;
                case 1:s.InstallIncome();expected|=1;break;
                case 2:s.PublishPair();expected|=3;break;
                case 3:s.InstallLocal();expected=3;break;
                case 4:s.ClearIncome();expected&=6;break;
                case 5:s.SetWalletRestored(false);expected&=3;break;
                case 6:s.SetWalletRestored(true);expected|=4;break;
            }
            Check(Bits(s)==expected && Bits(untouched)==2,"transition "+mask+"/"+op);
        }
    }
    void Exercise(){
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        wallet.Reset(participantId,a);
        InstallLocalIncomeBaseline(0,0);
        var s=currencyState;
        var player=GameManager.Instance.PrimaryPlayer;
        InstallIncomeBaseline(1,40,0,null,0,0,0,0,a);
        Check(Bits(s)==0 && !recoveryReadiness.GameplayAllowed && player.Currency==40 && completedRows==0,"failed live install");
        viewReady=true;
        InstallIncomeBaseline(1,40,0,null,0,0,0,0,a);
        Check(Bits(s)==3 && s.incomeInstalledNamespace.id==3 && player.Currency==40 && completedRows==1,"retry");
        s.SetWalletRestored(true);
        InstallIncomeBaseline(2,60,0,null,0,0,0,0,b);
        Check(Bits(s)==7 && wallet.BranchId==b && wallet.InMemoryAppliedEarned==60 &&
            s.incomeBaselineRelabels==1 && player.Currency==40,"cross branch");
        OnIncomeRecoveryCancelled("income","rebind");
        Check(Bits(s)==4 && s.incomeInstalledNamespace.id==0,"cancel");
        var late=SyntheticCommit(b,3,65,0,1);
        ApplyIncomeCommit(late,false);
        Check(Bits(s)==4 && s.coinIncomeProgress.IncomePendingNotReady==1 && player.Currency==40,"held grant");
        InstallIncomeBaseline(2,60,0,null,0,0,0,0,b);
        ApplyIncomeCommit(late,false);ApplyIncomeCommit(late,false);
        Check(player.Currency==45 && wallet.InMemoryAppliedEarned==65 && s.incomeCoveredDuplicates==1,"grant once");
        hosting=true;
        OnIncomeRecoveryCancelled("live-coins","host owns the baseline");
        Check(Bits(s)==7 && s.incomeInstalledNamespace.id==3,"host cancel does not invalidate");
        hosting=false;
        recoveryReadiness.GameplayAllowed=true;
        var invalid=SyntheticCommit(b,4,70,8,1);
        try { ApplyIncomeCommit(invalid,false); throw new Exception("missing repair"); }
        catch(Exception ex){ if(ex.Message!="coin-grant-ledger")throw; }
        Check(Bits(s)==4 && !recoveryReadiness.GameplayAllowed && player.Currency==45
            && wallet.InMemoryAppliedEarned==65,"invalid terminal withholds grant");
    }
    public static void Run(){
        Differential(); new EtgMultiplayerPlugin().Exercise();
        new EtgMultiplayerPlugin().ContinueFloor(false);
        new EtgMultiplayerPlugin().ContinueFloor(true);
        Console.WriteLine("R2 C#5 PASS checks={0} transitions=56",checks);
    }
}
}
'@
$currencyOwners = (Members CurrencyState EtgMultiplayerCurrencyState 'coinIncomeProgress incomeBaselinePersistence incomeBaselineId incomeBranchAuthority') -join [char]10
$flows=@"
internal static class CurrencyBaselineFlow { internal interface IPort { $contracts } $flow }
internal sealed class CoinNamespaceInstallCore { $coinNs }
internal static class IncomeJournalDurability { $journal }
internal sealed class CurrencyClaimCoordinator {
    private void SendIncomeAck(Port p, ulong seq, byte code) {}
    $claim
}
"@
$source = @(
    ReadPart Income
    foreach ($unit in 'IncomeBaselinePersistenceCore','CoinIncomeProgressCore','PersonalCoinRules','CoinAnnounceRingRules') {
        # Income already supplies the System and Collections.Generic imports for this single-unit build.
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadPart $unit)).GetRoot()
        $tree.Members[0].ToString()
    }
    $Core
    $fixture.Replace('__PRODUCTION_FLOWS__',$flows).Replace('/* CURRENCY OWNERS */',$currencyOwners).Replace('/* METHODS */',$methods)
) -join [char]10
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
# Execute the actual journal rebinding path, including the lost-wallet and no-live proofs.
& pwsh -NoProfile -File (Join-Path $PSScriptRoot '../Session/test_r26_a_session.ps1')
if ($LASTEXITCODE -ne 0) { throw 'R2 journal rebind regression' }
