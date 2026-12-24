#requires -Version 7.0
# #2893: run the real recovery entry points, pickup byte codec, reference map and native-layout
# detection in memory. Only the game database and pickup classes are stand-ins.
param([ValidatePattern('^[0-9a-fA-F]{7,40}$')][string]$Baseline)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Source([string]$path) {
    if ($Baseline) {
        $lines = @(git --no-optional-locks -C $root show ($Baseline + ':src/' + $path))
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $path at $Baseline" }
        return ($lines -join [Environment]::NewLine)
    }
    [IO.File]::ReadAllText((Join-Path $root ('src/' + $path)))
}
function Members([string]$source, [string]$owner, [string[]]$names) {
    $unit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $classes = @($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    if ($classes.Count -ne 1) { throw "Expected one $owner" }
    $decls = foreach ($name in $names) {
        $match = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($match.Count -ne 1) { throw "Expected one $owner.$name" }
        $match[0].ToString()
    }
    $decls -join [Environment]::NewLine
}

$plugin = 'EtgMultiplayerPlugin'
$codec = Source 'Session/EtgMultiplayerRecoveryPickupState.cs'
$state = Source 'Session/EtgMultiplayerRecoveryState.cs'
$pickup = Source 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupState.cs'
$adapterNames = @('EncodeRecoveryPickupState','DecodeRecoveryPickupState')
$oldOwner = $codec -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b'
if (!$Baseline -and ($oldOwner -or $codec -notmatch '\binternal\s+static\s+class\s+RecoveryPickupStateCodec\b')) {
    throw 'Recovery pickup policy must be a namespace-level static class, not a plugin partial.'
}
$adapters = if (!$oldOwner) { Members $state $plugin $adapterNames }
$refsSource = Source 'Session/EtgMultiplayerRecoveryPickupRefs.cs'
$refsUnit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($refsSource).GetRoot()
$topRefs = @($refsUnit.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'RecoveryPickupRefs' })
# Baselines with a nested refs type used the plugin's private methods directly.
$refsBridges = if (!$Baseline -or $topRefs.Count) {
    if ($topRefs.Count -ne 1 -or $topRefs[0].Modifiers.ToString() -cne 'internal sealed') {
        throw 'Expected namespace-level RecoveryPickupRefs'
    }
    $refsHost = Source 'Session/EtgMultiplayerHostCheckpointState.cs'
    if ($refsHost -notmatch 'CompatPickupWireMap\s+CurrentRecoveryPickupMap\s*\(') {
        $refsHost = Source 'Session/EtgMultiplayerDifficultyScaling.cs'
    }
    Members $refsHost $plugin @('CurrentRecoveryPickupMap','RequirePickupReference','RecoveryPickupKind')
}
$decls = @(
    $adapters
    $refsBridges
    Members $pickup $plugin @('MaxPickupStateBytes','PickupStateMinimum','PickupState','EquipmentKind','PickupStateEncodedSize',
        'TryMetronomeLayout','TryMetronomeGun','EncodePickupState','EncodePickupStateCore','DecodePickupStateCore')
    Members $state $plugin @('RequireRecovery','RecoveryEquipment','WriteRecoveryEquipment','ReadRecoveryEquipment')
    Members (Source 'Gameplay/Combat/EtgMultiplayerCombat.cs') $plugin @('IsFinite')
    Members (Source 'World/EtgMultiplayerNpcJailKey.cs') $plugin @('NpcJailKeyId')
) -join [Environment]::NewLine
$catalog = Members (Source 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerCompatPickups.cs') 'CompatPickupCatalog' @('MaxKeyBytes','byKey','byId','Register','TryGetKey')
$units = @(
    if (!$Baseline) { Source 'Networking/PickupWire.cs' }
    $codec
    $refsSource
    Source 'Networking/EtgMultiplayerCompatWireMap.cs'
    Source 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatCatalogHello.cs'
    Source 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatEquipmentRefs.cs'
)
$usings = @('using System.Linq;')
$bodies = foreach ($unit in $units) {
    $start = $unit.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal)
    if ($start -lt 0) { throw 'Missing product namespace' }
    $usings += @($unit.Substring(0,$start) -split '\r?\n' | Where-Object { $_ -match '^using .+;' })
    $unit.Substring($start)
}
$fixture = @'
public class PickupObject { public int PickupObjectId; }
public sealed class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency { get; set; } }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public class MetronomeItem : PassiveItem {
    public virtual void MidGameSerialize(List<object> values) { }
    public virtual void MidGameDeserialize(List<object> values) { }
}
public sealed class InheritedMetronome : MetronomeItem { }
public sealed class CustomWriter : MetronomeItem { public override void MidGameSerialize(List<object> values) { } }
public sealed class CustomReader : MetronomeItem { public override void MidGameDeserialize(List<object> values) { } }
public static class PickupObjectDatabase {
    public static List<PickupObject> Items;
    public static PickupObject GetById(int id) { return id >= 0 && id < Items.Count ? Items[id] : null; }
}
namespace EtgMultiplayer {
internal sealed class CompatPickupCatalog { __CATALOG__ }
public partial class EtgMultiplayerPlugin {
    private static readonly EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    private CompatPickupWireMap pickupWireMap;
    __PRODUCT__

    // The two installations have the same keys but different local numbers.
    private sealed class Install {
        private readonly List<PickupObject> items = new List<PickupObject>();
        private readonly CompatPickupCatalog keys = new CompatPickupCatalog();
        private readonly CompatPickupWireMap map;
        internal void Use() { PickupObjectDatabase.Items = items; Instance.pickupWireMap = map; }
        private void Add(int id, PickupObject item, string key = null) {
            while (items.Count <= id) items.Add(null);
            item.PickupObjectId = id; items[id] = item;
            if (key != null && !keys.Register(key,id)) throw new Exception("bad fixture key");
        }
        internal Install(int delta) {
            Add(1,new Gun()); Add(2,new MetronomeItem()); Add(3,new InheritedMetronome());
            Add(4,new CustomWriter()); Add(5,new PassiveItem()); Add(6,new CustomReader()); Add(823,new Gun());
            Add(1900+delta,new Gun(),"w6:a"); Add(1700+delta,new Gun(),"w6:b");
            Add(2200+delta,new InheritedMetronome(),"w6:c");
            map = CompatPickupWireMap.Build(items,keys);
        }
    }
    private static Install sender, receiver;
    private static RecoveryPickupRefs write, read;
    private static int checks, rejects;
    private static void Check(bool ok, string why) {
        if (!ok) throw new Exception(why);
        ++checks;
    }
    private static void Reject(Action act, string message) {
        try { act(); }
        catch (InvalidDataException ex) { Check(ex.Message == message, "wrong rejection: " + ex.Message); ++rejects; return; }
        throw new Exception("accepted invalid input: " + message);
    }
    private static PickupState Item(int id, byte kind, params object[] extras) {
        return new PickupState { pickupId=id, kind=kind, flags=7, ammo=11, clip=2, timeCooldown=0.25f,
            damageCooldown=5.5f, roomCooldown=3, uses=4, extra=new List<object>(extras) };
    }

    // Independent layout oracle for these integer-extra fixtures, including the exact flag byte.
    private static byte[] Bytes(int id, byte kind, byte flags, int[] merged, params int[] extras) {
        using (MemoryStream m = new MemoryStream()) using (BinaryWriter w = new BinaryWriter(m)) {
            w.Write((ushort)id); w.Write(kind); w.Write(flags); w.Write(11); w.Write(2);
            w.Write(0.25f); w.Write(5.5f); w.Write(3); w.Write(4); w.Write((byte)merged.Length);
            foreach (int gun in merged) w.Write((ushort)gun);
            w.Write((ushort)extras.Length); foreach (int v in extras) { w.Write((byte)1); w.Write(v); }
            return m.ToArray();
        }
    }
    private static readonly int[] none = new int[0];
    private const string BadMark = "Unrecognized saved Metronome subclass gun link.";
    private const string BadLayout = "Invalid saved Metronome gun link.";
    private const string BadKind = "Wrong pickup kind in recovery.";
    private const string Unknown = "Unknown or unmarked external pickup in recovery.";
    private static void Link(int id, int wireId, int otherId, int gun, int wireGun, int otherGun, bool mark) {
        sender.Use(); PickupState input = Item(id,2,gun,37);
        byte[] b = EncodeRecoveryPickupState(input,write);
        Check(b.SequenceEqual(Bytes(wireId,2,(byte)(7 | (mark ? 0x40 : 0)),none,wireGun,37)), "link bytes " + id + "/" + gun);
        Check(input.pickupId == id && (int)input.extra[0] == gun && (int)input.extra[1] == 37, "mutated sender");
        receiver.Use(); PickupState result = DecodeRecoveryPickupState(b,read);
        Check(result.pickupId == otherId && result.kind == 2 && result.flags == 7 &&
            result.extra.Count == 2 && (int)result.extra[0] == otherGun && (int)result.extra[1] == 37, "link result");
        b[3] ^= 0x40;
        Reject(delegate { DecodeRecoveryPickupState(b,read); },BadMark);
    }
    public static string RunPickupRecoveryCases() {
        sender = new Install(0); receiver = new Install(100);
        sender.Use();
        using (MemoryStream h = new MemoryStream()) {
            write = RecoveryPickupRefs.WriteHeader(new BinaryWriter(h)); h.Position=0;
            receiver.Use(); read = RecoveryPickupRefs.ReadHeader(new BinaryReader(h));
        }
        Check(read.Stamped && write.Stamped, "stable directory not selected");
        Check(typeof(PickupState).IsNestedPrivate, "pickup DTO exposed");
        foreach (string name in new string[]{"EncodeRecoveryPickupState","DecodeRecoveryPickupState"}) {
            var m = typeof(EtgMultiplayerPlugin).GetMethod(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            Check(m != null && m.IsPrivate,"entry point exposed or missing: " + name);
        }

        Link(2,2,2,823,823,823,false); Link(2,2,2,1900,824,2000,false);
        Link(3,3,3,823,823,823,false); Link(3,3,3,1900,824,2000,true); Link(3,3,3,1700,825,1800,true);
        Link(2200,826,2300,1900,824,2000,true); Link(2200,826,2300,1,1,1,false);
        // Overriding either native method makes extras opaque, even on a valid wire-slot collision.
        Link(4,4,4,824,824,824,false); Link(6,6,6,1900,1900,1900,false); Link(5,5,5,824,824,824,false);

        sender.Use(); PickupState gun = Item(1900,1);
        gun.mergedGunIds.AddRange(new int[]{1700,823,1900,1700});
        byte[] bytes = EncodeRecoveryPickupState(gun,write);
        Check(bytes.SequenceEqual(Bytes(824,1,7,new int[]{825,823,824,825})),"mapped gun/merge bytes");
        Check(gun.mergedGunIds.SequenceEqual(new int[]{1700,823,1900,1700}),"mutated merge ids");
        receiver.Use(); PickupState decoded = DecodeRecoveryPickupState(bytes,read);
        Check(decoded.pickupId == 2000 && decoded.mergedGunIds.SequenceEqual(new int[]{1800,823,2000,1800}),"merge order");
        // Use the production equipment framing too: the outer merged list is separate from the embedded record.
        RecoveryEquipment equipment = new RecoveryEquipment { state=gun };
        equipment.mergedGuns.AddRange(new int[]{1900,823,1700,823,1900});
        using (MemoryStream stream = new MemoryStream()) {
            sender.Use(); WriteRecoveryEquipment(new BinaryWriter(stream),new List<RecoveryEquipment>{equipment},1,write);
            var expectedTail = new byte[]{5,0x38,3,0x37,3,0x39,3,0x37,3,0x38,3};
            Check(stream.ToArray().SequenceEqual(new byte[]{1,0,(byte)bytes.Length,0}.Concat(bytes).Concat(expectedTail)),"equipment framing");
            var result = new List<RecoveryEquipment>(); stream.Position=0; receiver.Use();
            ReadRecoveryEquipment(new BinaryReader(stream),result,1,1,read);
            Check(stream.Position == stream.Length && result.Count == 1 && result[0].state.pickupId == 2000 &&
                result[0].state.mergedGunIds.SequenceEqual(new int[]{1800,823,2000,1800}) &&
                result[0].mergedGuns.SequenceEqual(new int[]{2000,823,1800,823,2000}),"equipment round trip");
        }
        sender.Use();
        byte[] spent = EncodeRecoveryPickupState(Item(5,2,true),write);
        byte[] unspent = EncodeRecoveryPickupState(Item(5,2),write);
        receiver.Use();
        var passive = DecodeRecoveryPickupState(spent,read);
        Check(passive.pickupId == 5 && passive.kind == 2 && passive.extra.Count == 1 && true.Equals(passive.extra[0]),
            "consumed passive boolean survives the recovery codec");
        Check(DecodeRecoveryPickupState(unspent,read).extra.Count == 0, "unspent passive keeps empty state");
        foreach (var sample in new[] { new RecoveryEquipment { state=Item(5,2), Scalar=7 }, new RecoveryEquipment { state=Item(1900,1), Scalar=1.25f } }) {
            foreach (float bonus in new[] { 0f, 1f }) {
                sample.state.bonusCurse = bonus;
                sender.Use(); byte[] tagged=EncodeRecoveryPickupState(sample.state,write);
                receiver.Use(); var restored=new RecoveryEquipment { state=DecodeRecoveryPickupState(tagged,read) };
                Check(object.Equals(restored.Scalar,sample.Scalar) && restored.state.pickupId==(sample.state.kind==1?2000:5),"typed recovery scalar and pickup id");
                Check(restored.state.bonusCurse == bonus && !restored.state.pedestalMimic, "curse survives independently of scalar and id mapping");
            }
        }
        sender.Use(); byte[] legacy = EncodeRecoveryPickupState(Item(3,2,1900,37),null);
        Check(legacy.SequenceEqual(Bytes(3,2,7,none,1900,37)), "legacy bytes");
        Check((int)DecodeRecoveryPickupState(legacy,null).extra[0] == 1900, "legacy local link");
        legacy[3] |= 0x40; Check(DecodeRecoveryPickupState(legacy,null) == null, "legacy marked record");
        Check(EncodeRecoveryPickupState(Item(2,2),write).SequenceEqual(Bytes(2,2,7,none)), "empty native extras");
        Check(DecodeRecoveryPickupState(Bytes(2,2,7,none),read).extra.Count == 0, "empty native extras read");
        Check(DecodeRecoveryPickupState(new byte[0],read) == null, "short input");
        Reject(delegate { EncodeRecoveryPickupState(null,write); }, "Invalid equipment state.");
        Reject(delegate { EncodeRecoveryPickupState(Item(3,2,1900),write); }, BadLayout);
        Reject(delegate { EncodeRecoveryPickupState(Item(3,2,"bad",1),write); }, BadLayout);
        Reject(delegate { EncodeRecoveryPickupState(Item(3,2,-1,1),write); }, BadLayout);
        Reject(delegate { EncodeRecoveryPickupState(Item(3,2,5,1),write); }, BadKind);
        Reject(delegate { EncodeRecoveryPickupState(Item(3,2,999,1),write); }, Unknown);
        gun.mergedGunIds[1] = 5; Reject(delegate { EncodeRecoveryPickupState(gun,write); }, BadKind);
        receiver.Use();
        Reject(delegate { DecodeRecoveryPickupState(Bytes(3,2,7,none,1),read); }, BadLayout);
        Reject(delegate { DecodeRecoveryPickupState(Bytes(3,2,7,none,-1,1),read); }, BadLayout);
        Reject(delegate { DecodeRecoveryPickupState(Bytes(3,2,0x47,none,826,1),read); }, BadKind);
        Reject(delegate { DecodeRecoveryPickupState(Bytes(3,2,0x47,none,827,1),read); }, Unknown);
        Reject(delegate { DecodeRecoveryPickupState(Bytes(824,1,7,new int[]{823,5}),read); }, BadKind);
        Reject(delegate { DecodeRecoveryPickupState(Bytes(827,1,7,none),read); }, Unknown);
        using (MemoryStream raw = new MemoryStream(new byte[16]{1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0})) {
            RecoveryPickupRefs unstamped = RecoveryPickupRefs.ReadHeader(new BinaryReader(raw));
            Reject(delegate { DecodeRecoveryPickupState(Bytes(824,1,7,none),unstamped); }, Unknown);
            Check((int)DecodeRecoveryPickupState(Bytes(3,2,7,none,823,9),unstamped).extra[0] == 823,"unstamped stock link");
        }
        return checks + " checks; " + rejects + " exact InvalidData rejections";
    }
}
}
'@
$fixture = $fixture.Replace('__PRODUCT__',$decls).Replace('__CATALOG__',$catalog)
$source = (@($usings | Select-Object -Unique) + @($bodies) + @($fixture)) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
$result = [EtgMultiplayer.EtgMultiplayerPlugin]::RunPickupRecoveryCases()
$mode = if ($Baseline) { $Baseline } else { 'worktree' }
"W6-03 PASS ($mode): $result; in-memory C# 5, no game or save I/O."
