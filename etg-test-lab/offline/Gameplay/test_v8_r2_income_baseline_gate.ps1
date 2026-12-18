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

$all = ($byLeaf.Values | ForEach-Object { [IO.File]::ReadAllText($_) }) -join [char]10
if ($all -cmatch '\b(incomeBaselineInstalled|incomeWalletRestored|liveCoinsInstalled)\s*=(?!=)') { throw 'External flag write' }
foreach ($pair in @(@('InvalidatePair',7),@('InstallIncome',3),@('PublishPair',1),@('InstallLocal',1),@('ClearIncome',1),@('SetWalletRestored',2))) {
    if ([regex]::Matches($all,'currencyState\.'+$pair[0]+'\(').Count -ne $pair[1]) { throw "Call count: $($pair[0])" }
}
function Methods($unit,$names) {
    $type = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadPart $unit)).GetRoot().Members[0].Members[0]
    foreach ($name in $names.Split(' ')) {
        $m = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $name -cin $_.Declaration.Variables.Identifier.ValueText) })
        if ($m.Count -ne 1) { throw "$unit.$name" }
        $m[0].ToString()
    }
}
$methods = @(
    Methods CurrencyBaseline 'InstallIncomeBaseline TryPrepareBaselineCoinState InstallBaselineCoinState OnIncomeRecoveryCancelled baselineIdFrom InstallLocalIncomeBaseline'
    Methods CurrencyClaims 'ApplyIncomeCommit HoldCoinGrant'
    Methods CurrencyDurability 'IncomeApplicationReady SyntheticCommit CommitContentHash'
    Methods Combat 'StatsBytes'
    Methods CoinNamespace 'coinNamespaceInstall CoinNamespaceInstallCore'
) -join [char]10
$fixture = @'
namespace EtgMultiplayer {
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
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsFoyer, IsLoadingLevel;
}
class Barrier {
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
public class GateCases {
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
    Barrier recoveryReadiness=new Barrier();
    void BeginRecoveryBarrier(string s,ushort floor){}
    void SendIncomeAck(ulong seq,byte state){}
    void RequestIncomePersist(){}
    void RequestIncomeBaseline(string reason){throw new Exception(reason);}
    CurrencyPickup CoinPickupFromWire(ushort id){throw new Exception();}
    void StartCoinFlight(uint id,byte slot){throw new Exception();}
    void RetireCoinView(object coin){throw new Exception();}
    void LogBoth(string msg){}
    void TryCompleteAllAdoptedCoins(){}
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
        Check(Bits(s)==0 && !recoveryReadiness.GameplayAllowed && player.Currency==40,"failed live install");
        viewReady=true;
        InstallIncomeBaseline(1,40,0,null,0,0,0,0,a);
        Check(Bits(s)==3 && s.incomeInstalledNamespace.id==3 && player.Currency==40,"retry");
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
        Check(player.Currency==45 && wallet.InMemoryAppliedEarned==65,"grant once");
    }
    public static void Run(){
        Differential(); new GateCases().Exercise();
        Console.WriteLine("R2 C#5 PASS checks={0} transitions=56",checks);
    }
}
}
'@
$currencyOwners = (Methods CurrencyState 'coinIncomeProgress incomeBaselinePersistence incomeBaselineId incomeBranchAuthority') -join [char]10
$source = @(
    ReadPart Income
    foreach ($unit in 'IncomeBaselinePersistenceCore','CoinIncomeProgressCore','PersonalCoinRules','CoinAnnounceRingRules') {
        # Income already supplies the System and Collections.Generic imports for this single-unit build.
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadPart $unit)).GetRoot()
        $tree.Members[0].ToString()
    }
    $Core
    $fixture.Replace('/* CURRENCY OWNERS */',$currencyOwners).Replace('/* METHODS */',$methods)
) -join [char]10
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.GateCases]::Run()
# Execute the actual journal rebinding path, including the lost-wallet and no-live proofs.
& pwsh -NoProfile -File (Join-Path $PSScriptRoot '../Session/test_r26_a_session.ps1')
if ($LASTEXITCODE -ne 0) { throw 'R2 journal rebind regression' }
