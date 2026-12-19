#requires -Version 7
# In-memory C# 5 harness: actual builders and namespace stamping, no Unity or Steam.
param([switch]$CurrentBodyOnly, [switch]$CurrencyDomain, [string[]]$ProjectMethods)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$sourceDir = Join-Path $repo 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
function Source($file, $before) {
    if (!$before) { return Get-Content -Raw -LiteralPath (Resolve-CurrentSource "EtgMultiplayer$file.cs") }
    $path = "src/EtgMultiplayer$file.cs"
    $lines = git --no-optional-locks --no-replace-objects --no-lazy-fetch -c protocol.allow=never -C $repo show --no-ext-diff --no-textconv "d9e128c5:$path"
    if ($LASTEXITCODE) { throw "Missing baseline $path" }
    $lines -join "`n"
}
function Slice([string]$text, $start, $end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a, $b - $a)
}
# Use the real standalone codec rather than a copied builder or a replacement oracle.
function MemberText([string]$text,[string]$name) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $m=@($t.GetRoot().Members.Members.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $name -cin $_.Declaration.Variables.Identifier.ValueText }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if($m.Count -ne 1) {throw "Missing or ambiguous member: $name"}
    $m[0].ToString()
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
if($CurrencyDomain) {
    $paths=& (Join-Path $repo 'tools/extract_product_members.ps1') -Source $sourceDir -Domain Currency -PathsOnly
    # This mode returns plugin bodies for the pose span readers, not namespace-level services.
    $standalone = @{
        'EtgMultiplayerCurrencyClaims.cs' = 'CurrencyClaimCoordinator'
        'EtgMultiplayerCurrencyWorldView.cs' = 'WorldCoinPresentation'
        'EtgMultiplayerCurrencyAnnounceRuntime.cs' = 'CurrencyAnnounceCoordinator'
        'EtgMultiplayerCurrencyBaseline.cs' = 'CurrencyBaselineFlow'
        'EtgMultiplayerCurrencyDurability.cs' = 'IncomeJournalDurability'
        'EtgMultiplayerCurrencyPacketAdapters.cs' = 'CoinPacketBodyCodec'
    }
    $text=foreach($path in $paths){
        $raw=[IO.File]::ReadAllText($path)
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw)
        $root = $t.GetRoot()
        $ns = @($root.Members)
        if ($root.ContainsDiagnostics -or $ns.Count -ne 1 -or
            $ns[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
            $ns[0].Name.ToString() -cne 'EtgMultiplayer') { throw "Invalid currency namespace: $path" }
        $types = @($ns[0].Members)
        $leaf = [IO.Path]::GetFileName($path)
        $owner = if ($leaf -ceq 'EtgMultiplayerCurrency.cs') { 'EtgMultiplayerPlugin' } else { $standalone[$leaf] }
        if (!$owner -or $types.Count -ne 1 -or
            $types[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $types[0].Identifier.ValueText -cne $owner -or $types[0].TypeParameterList) { throw "Expected currency owner $owner in $path" }
        $cl = $types[0]
        if ((@($cl.Modifiers | ForEach-Object ValueText) -ccontains 'partial') -ne ($owner -ceq 'EtgMultiplayerPlugin')) {
            throw "Unexpected currency owner declaration: $path"
        }
        if ($owner -cne 'EtgMultiplayerPlugin') { continue }
        $raw.Substring($cl.OpenBraceToken.Span.End,$cl.CloseBraceToken.Span.Start-$cl.OpenBraceToken.Span.End)
    }
    return ($text -join [Environment]::NewLine)
}
function HarnessCodec($names) {
    # Existing projections place their stand-in Unity types inside the plugin.
    # Requalify only the owner; every emitted method is the production syntax node.
    MemberText (Source Currency $false) CoinNativeWords
    'private static class CoinPacketBodyCodec {'
    foreach($n in $names) { (MemberText (Source CurrencyPacketAdapters $false) $n).Replace('EtgMultiplayerPlugin.','') }
    '}'
}
function CurrentStampProjection {
    # Only the install/stamp path belongs in this packet fixture, not live wallet/network dependencies.
    $core = Source CoinNamespace $false
    $hostUnit = Source PersonalLootDedup $false
    'internal sealed class CoinNamespaceInstallCore {'
    foreach ($name in 'coinNamespace','installingCoinNamespace','replacingCoinNamespace','Active','BeginClientInstall',
        'NeedsReplacement','ApplyPreparedClientNamespace','EndCoinStateInstall','EndClientInstall','CoinNamespaceBytes',
        'CoinNamespaceWrite64','StampCoinPacket') { MemberText $core $name }
    '}'
    MemberText $hostUnit coinNamespaceInstall
    MemberText $hostUnit StampCoinPacket
}
if($ProjectMethods){ return (HarnessCodec $ProjectMethods) -join [Environment]::NewLine }
if($CurrentBodyOnly){
    $currency=Source Currency $false
    $codec=(Source CurrencyPacketAdapters $false).Replace('using UnityEngine;','')
    $code=@(
        'using System; using System.IO;'
        $codec.Replace('using System;','')
        'namespace EtgMultiplayer {'
        (Slice (Source Income $false) 'public struct IncomeCommit' 'public CoinOrigin Origin { get { return new CoinOrigin(SourceEventId, Ordinal); } }')
        '}'
        'public struct Vector2 { public float x,y; public static Vector2 zero {get{return new Vector2();}} }'
        'public class Display {public Display transform {get{return this;}} public Vector2 position;}'
        'static class EnvelopeCodec {public static Guid ReadGuid(byte[] d,int i){var b=new byte[16];Array.Copy(d,i,b,0,16);return new Guid(b);}}'
        'static class Mathf {public static int Clamp(int a,int b,int c){return Math.Min(c,Math.Max(a,b));}}'
        'public partial class EtgMultiplayerPlugin {'
        'internal class WorldCoin {public uint coinId,revision,ordinal;public ushort pickupObjectId;public int amount;public ulong sourceEventId;public Vector2 position;public Display pickup;}'
        Slice (Source Combat $false) '// Native byte order, like BitConverter' '// Sequential Guid matches'
        MemberText $currency CoinNativeWords
        foreach($n in 'CoinWirePose','BuildCoinSpawn','BuildCoinClaim','BuildCoinGrant','BuildCoinLedger','BuildCoinAdopt','BuildCoinRemove'){MemberText $currency $n}
        Slice $currency 'private const byte MsgCoinSpawn =' 'private const byte CoinPhaseGrounded'
        'const uint Magic=0x4D475445; const byte ProtocolRevision=255;'
        CurrentStampProjection
        @'
public static void Go(){
 var p=new EtgMultiplayerPlugin(); var coin=new WorldCoin {coinId=0x89abcdef,pickupObjectId=65534,amount=10003,revision=0xf0123456,ordinal=321,sourceEventId=0xfedcba9876543210UL,position=new Vector2{x=9,y=-8}};
 var cm=new IncomeCommit{BranchId=new Guid("01112233-4567-89ab-cdef-0123456789ab"),CoinId=coin.coinId,Ordinal=coin.ordinal,TerminalRevision=coin.revision,SourceEventId=coin.sourceEventId,CumulativeEarned=long.MinValue+7,CommitSeq=ulong.MaxValue-13,ContentHash=0x7ae24567,CollectorSlot=3};
 var at=new Vector2{x=-1.25f,y=78.5f};
 if(p.CoinWirePose(null).x!=0||p.CoinWirePose(coin).y!=-8)throw new Exception("saved pose");
 coin.pickup=new Display{position=new Vector2{x=float.NaN,y=10}};if(p.CoinWirePose(coin).x!=9)throw new Exception("NaN fallback");
 coin.pickup.position=new Vector2{x=6,y=float.PositiveInfinity};if(p.CoinWirePose(coin).y!=-8)throw new Exception("Inf fallback");
 coin.pickup.position=at;
 for(int i=0;i<6;i++){
 byte[] b=i==0?p.BuildCoinSpawn(coin):i==1?p.BuildCoinClaim(coin.coinId,coin.ordinal,at):i==2?p.BuildCoinGrant(cm,coin.amount):i==3?p.BuildCoinLedger(cm):i==4?p.BuildCoinAdopt(coin.ordinal,coin.coinId,coin.revision):p.BuildCoinRemove(coin.coinId,coin.revision,3);
 using(var ms=new MemoryStream()) using(var w=new BinaryWriter(ms)){
 w.Write(Magic);w.Write(new byte[]{0x40,0x41,0x42,0x45,0x47,0x43}[i]);w.Write((byte)255);
 switch(i){
 case 0:w.Write(coin.coinId);w.Write(coin.pickupObjectId);w.Write((ushort)coin.amount);w.Write(at.x);w.Write(at.y);w.Write(coin.revision);w.Write(coin.sourceEventId);w.Write(coin.ordinal);break;
 case 1:w.Write(coin.coinId);w.Write(coin.ordinal);w.Write(at.x);w.Write(at.y);break;
 case 2:case 3:w.Write(cm.BranchId.ToByteArray());w.Write(cm.CommitSeq);w.Write(cm.CumulativeEarned);w.Write(i==2?cm.CoinId:cm.ContentHash);w.Write(i==2?cm.ContentHash:cm.CoinId);w.Write((ushort)(i==2?10000:0));w.Write(cm.CollectorSlot);w.Write(cm.SourceEventId);w.Write(cm.Ordinal);w.Write(cm.TerminalRevision);break;
 case 4:w.Write(coin.ordinal);w.Write(coin.coinId);w.Write(coin.revision);w.Write(0u);break;
 default:w.Write(coin.coinId);w.Write((byte)3);w.Write(coin.revision);break;
 }
 if(ms.Length!=new int[]{38,22,65,65,22,15}[i])throw new Exception("body length");
 w.Write(1UL);var ex=ms.ToArray();if(ex.Length!=b.Length)throw new Exception("stamp length");
 for(int k=0;k<b.Length;k++)if(b[k]!=ex[k])throw new Exception("type "+i+" differs at "+k);
 }
 if(i==3&&!CoinPacketBodyCodec.DecodeLedger(b).Equals(cm))throw new Exception("ledger decode");
 }
 var sizes=new int[]{38,22,65,65,22,15};
 Func<int,byte[]> make=delegate(int i){return i==0?p.BuildCoinSpawn(coin):i==1?p.BuildCoinClaim(coin.coinId,coin.ordinal,at):i==2?p.BuildCoinGrant(cm,coin.amount):i==3?p.BuildCoinLedger(cm):i==4?p.BuildCoinAdopt(coin.ordinal,coin.coinId,coin.revision):p.BuildCoinRemove(coin.coinId,coin.revision,3);};
 for(int i=0;i<6;i++){
 for(int j=0;j<512;j++)GC.KeepAlive(make(i));
 long a=GC.GetAllocatedBytesForCurrentThread();
 for(int j=0;j<4096;j++)GC.KeepAlive(make(i));
 long cost=GC.GetAllocatedBytesForCurrentThread()-a;
 long z=GC.GetAllocatedBytesForCurrentThread();
 for(int j=0;j<4096;j++){GC.KeepAlive(new byte[sizes[i]]);GC.KeepAlive(new byte[sizes[i]+8]);if(i==2||i==3)GC.KeepAlive(cm.BranchId.ToByteArray());}
 long reference=GC.GetAllocatedBytesForCurrentThread()-z;
 if(cost!=reference)throw new Exception("unexpected extra/missing allocations for "+i+": "+cost+" expected "+reference);
 Console.WriteLine("layout "+i+" allocated "+cost/4096+" B/stamped packet");
 }
 Console.WriteLine("PASS six stamped layouts byte-for-byte, ledger decode, finite/missing/NaN/infinite pose");
}
} }
'@
    )
    Add-Type -TypeDefinition ($code -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
    [EtgMultiplayer.EtgMultiplayerPlugin]::Go()
    return
}
# The default Core entry checks the sixth (ledger) shape as well as the historical allocation comparison.
& $PSCommandPath -CurrentBodyOnly
function Builders($name) {
    $before = $name -eq 'Before'
    $currency = Source Currency $before
    "class $name {"
    Slice $currency 'private const byte MsgCoinSpawn =' 'private const byte CoinPhaseGrounded'
    if ($before) {
        $stamp = Source CoinNamespace $true
        Slice $stamp 'private byte[] StampCoinPacket(' 'private static bool UnpackCoinPacket('
    } else {
        CurrentStampProjection
        'public After() { coinNamespaceInstall.BeginClientInstall(coinNamespace); coinNamespaceInstall.ApplyPreparedClientNamespace(false); coinNamespaceInstall.EndCoinStateInstall(); coinNamespaceInstall.EndClientInstall(); }'
        Slice (Source Combat $false) '// Native byte order, like BitConverter' '// Sequential Guid matches'
    }
    if ($before) {
        Slice $currency 'private byte[] BuildCoinSpawn(' '// ---- per-frame maintenance'
    } else {
        HarnessCodec @('Spawn','Grant','Claim','Adopt','Remove')
        foreach($n in 'BuildCoinSpawn','BuildCoinGrant','BuildCoinClaim','BuildCoinAdopt','BuildCoinRemove') { MemberText $currency $n }
    }
    @'
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255;
    const ulong coinNamespace = 0xfedcba9876543210UL;
    struct Vector2 { public float x, y; }
    class WorldCoin {
        public uint coinId, revision, ordinal;
        public ushort pickupObjectId;
        public int amount;
        public ulong sourceEventId;
        public Vector2 position;
    }
    static Vector2 CoinWirePose(WorldCoin coin) { return coin.position; }
    static class Mathf {
        public static int Clamp(int n, int lo, int hi) { return Math.Min(hi, Math.Max(lo, n)); }
    }
    readonly WorldCoin coin = new WorldCoin();
    IncomeCommit commit;
    public void Setup(uint n, int amount, float x, float y) {
        coin.coinId = commit.CoinId = n;
        coin.amount = amount;
        coin.position = new Vector2 { x = x, y = y };
        coin.pickupObjectId = (ushort)n;
        coin.revision = commit.TerminalRevision = ~n;
        coin.ordinal = commit.Ordinal = n ^ 0x12345678;
        coin.sourceEventId = commit.SourceEventId = ((ulong)n << 32) | ~n;
        commit.BranchId = new Guid("01234567-89ab-cdef-0123-456789abcdef");
        commit.CommitSeq = ulong.MaxValue - n;
        commit.ContentHash = n ^ 0x87abcdef;
        commit.CollectorSlot = (byte)n;
        commit.CumulativeEarned = amount < 0 ? long.MinValue : long.MaxValue - n;
    }
    public byte[] Packet(int i) {
        switch (i) {
            case 0: return BuildCoinSpawn(coin);
            case 1: return BuildCoinClaim(coin.coinId, coin.ordinal, coin.position);
            case 2: return BuildCoinGrant(commit, coin.amount);
            case 3: return BuildCoinAdopt(coin.ordinal, coin.coinId, coin.revision);
            default: return BuildCoinRemove(coin.coinId, coin.revision, commit.CollectorSlot);
        }
    }
}
'@
}
$code = @(
    'using System;'
    (Slice (Source Income $false) 'public struct IncomeCommit' 'public CoinOrigin Origin { get { return new CoinOrigin(SourceEventId, Ordinal); } }')
    '}'
    Builders Before
    Builders After
    @'
public static class CoinAlloc {
    const int N = 20000;
    static long Measure(Func<int, byte[]> build, int i) {
        for (int j = 0; j < 2000; j++) build(i);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int j = 0; j < N; j++) build(i);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    public static void Run() {
        Before old = new Before();
        After now = new After();
        int[] sizes = {38,22,65,22,15};
        int[] amounts = {int.MinValue,-1,0,1,9999,10000,10001,65535,int.MaxValue};
        float[] coords = {0f,-0f,3.125f,-2.5f,float.NaN,float.NegativeInfinity,float.MaxValue};
        string[] names = {"Spawn","Claim","Grant","Adopt","Remove"};
        for (int i = 0; i < sizes.Length; i++) {
            foreach (uint n in new uint[] {0,1,0x80abcdef,uint.MaxValue})
            foreach (int amount in amounts)
            for (int j = 0; j < coords.Length; j++) {
                float y = coords[(j+1)%coords.Length];
                old.Setup(n, amount, coords[j], y);
                now.Setup(n, amount, coords[j], y);
                byte[] a = old.Packet(i), b = now.Packet(i);
                if (a.Length != sizes[i]+8 || a.Length != b.Length || ReferenceEquals(b, now.Packet(i)))
                    throw new Exception(names[i]+" size/ownership");
                for (int k = 0; k < a.Length; k++)
                    if (a[k] != b[k]) throw new Exception(names[i]+" offset "+k);
            }
            long x = Measure(old.Packet, i), z = Measure(now.Packet, i);
            Console.WriteLine("{0}: {1} -> {2} B/packet ({3:P1} saved)", names[i], x/N, z/N, 1.0-z/(double)x);
            if (x <= 0 || z*100 > x*95) throw new Exception(names[i]+" below 5%");
        }
    }
}
'@
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[CoinAlloc]::Run()
