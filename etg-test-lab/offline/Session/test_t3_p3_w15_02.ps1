#requires -Version 7.0
# W15-02: actual C# 5 recovery reference codec, wire maps, and host bridges.
# No native game objects, disk journals or save slots are used.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Src($rel) { [IO.File]::ReadAllText((Join-Path $root "src/$rel")) }
function Pick($source, $owner, $names) {
    $rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $types = @($rootNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    if ($types.Count -ne 1) { throw "Missing or ambiguous type $owner" }
    foreach ($n in $names) {
        $matched = @($types[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $n) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $n)
        })
        if ($matched.Count -ne 1) { throw "Missing or ambiguous: $owner.$n" }
        $matched[0].ToString()
    }
}
$exitUnit = Src 'Session/EtgMultiplayerRecoveryPickupRefs.cs'
if ($exitUnit -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'Plugin partial still present' }
$units = @($exitUnit
    Src 'Session/EtgMultiplayerRecoveryRecordRefs.cs'
    Src 'Session/EtgMultiplayerRecoveryPickupState.cs'
    Src 'Networking/EtgMultiplayerCompatWireMap.cs'
    Src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatCatalogHello.cs'
    Src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatEquipmentRefs.cs'
)
$imports = @('using System.Linq;')
$parts = foreach ($unit in $units) {
    if ($unit -match 'EtgMultiplayerPlugin\.RecoveryPickupRefs') { throw 'Stale nested codec reference' }
    $i = $unit.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal)
    if ($i -lt 0) { throw 'Missing namespace' }
    $imports += @($unit.Substring(0,$i) -split '\r?\n' | Where-Object { $_ -match '^using .+;' })
    $unit.Substring($i)
}
$owner = 'EtgMultiplayerPlugin'
$bridge = @(
    Pick (Src 'Session/EtgMultiplayerDifficultyScaling.cs') $owner @('CurrentRecoveryPickupMap','RequirePickupReference','RecoveryPickupKind')
    Pick (Src 'Session/EtgMultiplayerRecoveryState.cs') $owner @('RequireRecovery')
    Pick (Src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs') $owner @('EquipmentKind')
) -join [Environment]::NewLine
$catalog = (Pick (Src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerCompatPickups.cs') 'CompatPickupCatalog' @('MaxKeyBytes','byKey','byId','Register','TryGetKey')) -join [Environment]::NewLine
$fixture = @'
public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject {}
public class PassiveItem : PickupObject {}
public class MetronomeItem : PassiveItem {}
public class PlayerItem : PickupObject {}
public class KeyBulletPickup : PickupObject {}
public class SilencerItem : PickupObject {}
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class HealthPickup : PickupObject {}
public class AmmoPickup : PickupObject {}
public class NPCCellKeyItem : PickupObject {}
public static class PickupObjectDatabase {
    internal static List<PickupObject> Items;
    public static PickupObject GetById(int id) {
        return Items != null && id >= 0 && id < Items.Count ? Items[id] : null;
    }
}
namespace EtgMultiplayer {
internal sealed class CompatPickupCatalog { __CATALOG__ }
public partial class EtgMultiplayerPlugin {
    private static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    private CompatPickupWireMap pickupWireMap;
    __BRIDGE__
    private static int checks;
    private static void Check(bool ok,string msg) { if (!ok) throw new Exception(msg); checks++; }
    private static void Reject(Action a,string expected) {
        try { a(); } catch (InvalidDataException e) { Check(e.Message == expected,e.Message); return; }
        throw new Exception("Not rejected: " + expected);
    }
    private const string BadDir = "Pickup directory is not ready for recovery.";
    private const string Wrong = "Wrong pickup kind in recovery.";
    private const string Unknown = "Unknown or unmarked external pickup in recovery.";
    private static CompatPickupWireMap Install(int external, bool named) {
        // These are precisely the valid stock slots; retain holes in the installed table.
        byte[] mask = (byte[])typeof(CompatPickupWireMap).GetField("StockSlots",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        var items=new List<PickupObject>(); var names=new CompatPickupCatalog();
        for (int i=0;i<CompatPickupWireMap.FirstExternal;++i) {
            items.Add((mask[i>>3] & (1<<(i&7)))==0 ? null : new Gun{PickupObjectId=i});
        }
        if (external>=0) {
            while (items.Count<=external) items.Add(null);
            items[external]=new PassiveItem{PickupObjectId=external};
            if (named && !names.Register("w15:reference",external)) throw new Exception("bad test catalog");
        }
        PickupObjectDatabase.Items=items;
        return Instance.pickupWireMap=CompatPickupWireMap.Build(items,names);
    }
    public static string Run() {
        Check(typeof(RecoveryPickupRefs).IsSealed && !typeof(RecoveryPickupRefs).IsNested,"codec not standalone sealed");
        var buf=new MemoryStream(); var w=new BinaryWriter(buf); var r=new BinaryReader(buf);
        var stock=Install(-1,false);
        var writer=RecoveryPickupRefs.WriteHeader(w);
        Check(!writer.Stamped && buf.Length==0 && writer==stock.RecoveryWriter,"stock write");
        w.Write((byte)7); w.Write(0UL); w.Write(1UL); buf.Position=1;
        var plain=RecoveryPickupRefs.ReadHeader(r);
        Check(!plain.Stamped && buf.Position==1 && plain!=writer,"stock header rewind at nonzero position");
        Check(plain.ReadId(1,1)==1,"stock id");
        var src=Install(1600,true); buf.SetLength(0); buf.Position=0;
        var a=RecoveryPickupRefs.WriteHeader(w); byte[] header=buf.ToArray();
        Check(a.Stamped && header.Length==24 && header.Take(16).All(v=>v==0) &&
            BitConverter.ToUInt64(header,16)==src.CatalogStamp,"sentinel and stamp");
        a.localTrades=new byte[]{11}; a.storedTrades=new byte[]{12}; var wr=a.StoreId; var card=a.StoreCardId;
        var b=RecoveryPickupRefs.WriteHeader(w);
        Check(b==a && b!=writer && b.StoreId==wr && b.StoreCardId==card && b.localTrades==a.localTrades && b.storedTrades==a.storedTrades,"writer map cache/delegates/buffers");
        Check(wr(1600,2)==824 && card(1600)==824 && a.WriteText("1,1600")=="1,824","stable writes");
        Reject(delegate { a.WriteId(1600,1); },Wrong);
        var dst=Install(2700,true);
        Check(dst!=src && dst.CatalogStamp==src.CatalogStamp,"stable identity across local ids");
        w.Write((byte)42); buf.Position=0;
        var one=RecoveryPickupRefs.ReadHeader(r); var two=RecoveryPickupRefs.ReadHeader(r);
        Check(buf.Position==48 && r.ReadByte()==42 && one.Stamped && two.Stamped && one!=two && one!=a,"fresh readers/exact consumption");
        Check(one.ReadId(824,2)==2700 && one.ReadCardId(824)==2700 && one.ReadText("824,1")=="2700,1","stable reads");
        Reject(delegate {one.ReadId(824,1);},Wrong); Reject(delegate {one.ReadId(825,2);},Unknown);
        var legacy=new BinaryReader(new MemoryStream(new byte[]{1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0}));
        var unmarked=RecoveryPickupRefs.ReadHeader(legacy);
        Check(legacy.BaseStream.Position==0 && unmarked.ReadId(1,1)==1,"legacy rewind");
        Reject(delegate {unmarked.ReadId(824);},Unknown);
        Reject(delegate {unmarked.ReadCardId(824);},"Invalid or unmarked equipment in recovery card.");
        Reject(delegate {unmarked.ReadText("1,824");},"Invalid equipment list in recovery.");
        header[23]^=1;
        Reject(delegate {RecoveryPickupRefs.ReadHeader(new BinaryReader(new MemoryStream(header)));},"Saved pickup directory does not match this installation.");
        foreach (int id in new int[]{1800,65536}) {
            var bad=Install(id,id==65536);
            Check(id==1800 ? bad.HasUnnamedExternal : bad.HasWideLocalIds,"bad directory fixture");
            var empty=new MemoryStream();
            Reject(delegate {RecoveryPickupRefs.WriteHeader(new BinaryWriter(empty));},BadDir);
            Check(empty.Length==0 && bad.RecoveryWriter==null,"no partial write");
            Reject(delegate {RecoveryPickupRefs.ReadHeader(new BinaryReader(new MemoryStream(new byte[24])));},BadDir);
        }
        Instance=null;
        Reject(delegate {RecoveryPickupRefs.WriteHeader(w);},BadDir);
        return checks+" checks passed";
    }
}
}
'@
$fixture=$fixture.Replace('__CATALOG__',$catalog).Replace('__BRIDGE__',$bridge)
Add-Type -TypeDefinition ((@($imports | Select-Object -Unique) + @($parts) + @($fixture)) -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
"W15-02: $([EtgMultiplayer.EtgMultiplayerPlugin]::Run())"
