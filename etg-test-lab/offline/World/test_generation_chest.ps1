#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../../..'
. (Join-Path $repo 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $repo 'src')
$types = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Dungeonator;
public struct Vector3 {
    public float x, y;
    public static implicit operator Vector2(Vector3 v) { return new Vector2 { x = v.x, y = v.y }; }
    public RoomHandler GetAbsoluteRoom() { return RoomHandler.current; }
    public IntVector2 IntXY() { return new IntVector2 { x = (int)x, y = (int)y }; }
}
class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
class Transform { public Vector3 position; }
class FloorChestPlacer { public Transform transform = new Transform(); }
public class GameObject {
    public bool activeInHierarchy = true;
    public Chest chest;
    public T GetComponent<T>() where T:class { return chest as T; }
}
class LockAnimator { public LockAnimator renderer { get { return this; } } public bool enabled; }
public partial class Chest {
    public enum SpecialChestIdentifier { NORMAL, RAT, SECRET_RAINBOW }
    public SpecialChestIdentifier ChestIdentifier;
    internal GameObject gameObject = new GameObject();
    internal LockAnimator LockAnimator = new LockAnimator();
    internal Transform transform = new Transform();
    public bool IsMimic, IsGlitched, IsRainbowChest, IsLocked, IsLockBroken, IsSealed, PreventFuse, IsMirrorChest;
    public string name;
    public int rainbows, idles;
    public void BecomeRainbowChest() { rainbows++; }
    public void BecomeGlitchChest() { IsGlitched = true; }
    public IEnumerator MimicIdle() { yield break; }
    public void StartCoroutine(IEnumerator routine) { idles++; }
}
class AccessTools { public static MethodInfo Method(Type t, string name) { throw new Exception(name); } }
public struct IntVector2 {
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public int x, y;
    public static IntVector2 operator +(IntVector2 a, IntVector2 b) {
        return new IntVector2 { x = a.x + b.x, y = a.y + b.y };
    }
}
namespace Dungeonator {
    class DungeonPlaceableVariant { public GameObject nonDatabasePlaceable; }
    class DungeonPlaceable {
        public string name;
        public List<DungeonPlaceableVariant> variantTiers = new List<DungeonPlaceableVariant>();
    }
    public class RoomHandler { public static RoomHandler current; public RoomHandler area { get { return this; } } public IntVector2 basePosition; }
}
class PickupObject { public enum ItemQuality { D = 1, C, B, A, S } }
'@
foreach ($name in 'ShrineChestResult','SharedKeyCategory','SharedKeyReason','SharedKeyPhase',
    'SharedKeyTxOutcome','SharedKeyPurchase','SharedKeyPacket','SharedKeyCheckpoint','SharedKeyLedger') {
    $types += (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
}
$types += Get-Content -Raw (Join-Path $PSScriptRoot 'GeneratedChestInteractionTests.cs')
$syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($types, $index.Compilation.SyntaxTrees[0].Options)
$index.Compilation = $index.Compilation.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($syntax))
$methods = foreach ($name in 'GenerationChestChoice','ApplyGenerationChestQuality',
    'GenerationChestVariant','GenerationChestUnlock','GeneratedChestKey','ApplyGeneratedChestInitialization',
    'CoopChestPlacementPostfix','HasVisibleLockAnimator','ChestInitializationFlags',
    'ApplyShrineChestInitialization','ApplyChestInitialization',
    'ChestKeyInteractPrefix','OpenChestForClient','ResolveAuthoritativeChest','ResolveChestIdAlias',
    'ChestBecameMimic','SharedKeyTarget','BuildEnvironmentRequestPacket',
    'EncodeGenAuthoritySnapshot','DecodeGenAuthoritySnapshot') {
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name $name).Source
}
$members = foreach ($name in 'ChestKeyEscrow','ChestRejectReason','RemoteChestAcquisition') {
    (Get-TestMember -Index $index -Id "T:EtgMultiplayer.EtgMultiplayerPlugin.$name").Source
}
$identity = (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.ComputeEnvironmentId(System.Byte,Vector3)').Source
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$types
public partial class EtgMultiplayerPlugin {
    $identity
    // The native acquisition callback that sets RemoteChestAcquisition.triggered is outside this fixture.
#pragma warning disable 0649
    $($members -join [Environment]::NewLine)
#pragma warning restore 0649
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    static bool genDiagOpen = true;
    bool IsClient, generationAssemblyOpen = true;
    bool sessionStarted = true, coopChestMode = false;
    ShrineChestResult initializingShrineChest = null;
    static bool IsNpcPersonalReward(Chest chest) { return false; }
    static FieldInfo ShrineChestMimicField = typeof(Chest).GetField("IsMimic");
    static MethodInfo ShrineChestMimicIdle = typeof(Chest).GetMethod("MimicIdle");
    static Dictionary<string,string> genDiagSeen = new Dictionary<string,string>();
    Dictionary<string,string> received = new Dictionary<string,string>();
    bool GenAuthorityTryOverride(string key, out string value) { return received.TryGetValue(key, out value); }
    $($methods -join [Environment]::NewLine)

    static void Place(RoomHandler room, int x, PickupObject.ItemQuality rolled, int synergy,
        PickupObject.ItemQuality expected, int expectedSynergy) {
        IntVector2 at = new IntVector2 { x = x, y = 8 };
        PickupObject.ItemQuality? quality = rolled;
        ApplyGenerationChestQuality(ref quality, at, room);
        int result = GenerationChestChoice(synergy, at, room, true);
        if (quality != expected || result != expectedSynergy) throw new Exception("Wrong chest at " + x);
    }
    public static void Run() {
        var room = new RoomHandler { basePosition = new IntVector2 { x = 90, y = 30 } };
        var table = new DungeonPlaceable { name = "Secret_Room_Chest_Placeable" };
        foreach (string name in new[] { "Chest_Wood_Two_Items", "Chest_Green", "Chest_Silver" }) {
            var chest = new Chest { name = name, IsLocked = table.variantTiers.Count != 0 };
            chest.LockAnimator.enabled = chest.IsLocked;
            table.variantTiers.Add(new DungeonPlaceableVariant { nonDatabasePlaceable = new GameObject { chest = chest } });
        }
        var wood = table.variantTiers[0];
        var locked = table.variantTiers[1];
        var silver = table.variantTiers[2];
        var a = new IntVector2 { x = 7, y = 8 };
        var b = new IntVector2 { x = 8, y = 8 };
        var c = new IntVector2 { x = 9, y = 8 };
        var placer = new FloorChestPlacer();
        placer.transform.position = new Vector3 { x = 95, y = 36 };
        GenerationChestVariant(locked, table, room, a, false);
        GenerationChestVariant(wood, table, room, b, false);
        GenerationChestVariant(silver, table, room, c, false);
        var empty = new IntVector2 { x = 10, y = 8 };
        GenerationChestVariant(null, table, room, empty, false);
        GenerationChestUnlock(true, placer);
        Chest host = locked.nonDatabasePlaceable.chest;
        host.transform.position = new Vector3 { x = 96.875f, y = 38 };
        CoopChestPlacementPostfix(host);
        var mimic = new Chest { name = "wood", IsMimic = true };
        CoopChestPlacementPostfix(mimic);
        var rainbow = new Chest { name = "secret", IsRainbowChest = true,
            ChestIdentifier = Chest.SpecialChestIdentifier.SECRET_RAINBOW };
        CoopChestPlacementPostfix(rainbow);
        CoopChestPlacementPostfix(new Chest { name = "rat", IsLocked = true, ChestIdentifier = Chest.SpecialChestIdentifier.RAT });
        CoopChestPlacementPostfix(new Chest { name = "glitch", IsGlitched = true });
        CoopChestPlacementPostfix(new Chest { name = "broken", IsLockBroken = true, IsSealed = true, PreventFuse = true });
        const PickupObject.ItemQuality green = PickupObject.ItemQuality.B, red = PickupObject.ItemQuality.A;
        Place(room, 4, green, 0, green, 0);
        Place(room, 5, red, 1, red, 1);
        string snapshot = EncodeGenAuthoritySnapshot(genDiagSeen);
        genDiagSeen.Clear();
        Instance = new EtgMultiplayerPlugin { IsClient = true };
        DecodeGenAuthoritySnapshot(snapshot, Instance.received);
        for (int load = 0; load < 2; load++) {
            if (GenerationChestVariant(locked, table, room, b, false) != wood ||
                GenerationChestVariant(wood, table, room, a, false) != locked ||
                GenerationChestVariant(wood, table, room, c, false) != silver ||
                GenerationChestVariant(wood, table, room, empty, false) != null ||
                GenerationChestVariant(wood, table, room, a, true) != wood ||
                GenerationChestVariant(wood, table, new RoomHandler(), a, false) != wood)
                throw new Exception("Wrong native tier, neighbor, actor pass or missing cell");
            if (!GenerationChestUnlock(false, placer)) throw new Exception("Wrong lock override");
            placer.transform.position.x++;
            if (GenerationChestUnlock(false, placer)) throw new Exception("Neighbor adopted lock override");
            placer.transform.position.x--;
            var client = new Chest { name = host.name, transform = host.transform };
            if (!ApplyShrineChestInitialization(client) || !client.IsLocked || !HasVisibleLockAnimator(client))
                throw new Exception("Visible green lock missing");
            var special = new Chest { name = "wood", IsLocked = true };
            if (!ApplyShrineChestInitialization(special) || !special.IsMimic || special.idles != 1 || special.IsLocked)
                throw new Exception("Mimic initialization");
            special = new Chest { name = "secret" };
            if (!ApplyShrineChestInitialization(special) || special.rainbows != 1 || special.ChestIdentifier != rainbow.ChestIdentifier)
                throw new Exception("Secret rainbow identity");
            special = new Chest { name = "rat" };
            if (!ApplyShrineChestInitialization(special) || !special.IsLocked || HasVisibleLockAnimator(special)
                || special.ChestIdentifier != Chest.SpecialChestIdentifier.RAT) throw new Exception("Rat / hidden lock");
            special = new Chest { name = "glitch" };
            if (!ApplyShrineChestInitialization(special) || !special.IsGlitched) throw new Exception("Glitch");
            special = new Chest { name = "broken" };
            if (!ApplyShrineChestInitialization(special) || !special.IsLockBroken || !special.IsSealed || !special.PreventFuse)
                throw new Exception("Broken lock or seal");
            if (ApplyShrineChestInitialization(new Chest { name = "wood", IsMirrorChest = true })) throw new Exception("Mirror");
            Instance.received.Clear();
            DecodeGenAuthoritySnapshot(snapshot, Instance.received);
        }
        Place(room, 5, green, 0, red, 1);
        Place(room, 4, red, 1, green, 0);
        Place(room, 4, green, 1, green, 0);
        Place(new RoomHandler(), 4, red, 1, red, 1);
        Instance.generationAssemblyOpen = false;
        Instance.initializingShrineChest = new ShrineChestResult { flags = ShrineChestResult.Locked };
        var runtime = new Chest { name = "wood" };
        if (!ApplyShrineChestInitialization(runtime) || !runtime.IsLocked || !HasVisibleLockAnimator(runtime)
            || runtime.IsMimic) throw new Exception("Runtime shrine lost its own authority");
        Instance.initializingShrineChest = null;
        if (GenerationChestVariant(wood, table, room, a, false) != wood || GenerationChestUnlock(false, placer)
            || ApplyShrineChestInitialization(mimic)) throw new Exception("Runtime chest adopted floor result");
        Place(room, 4, red, 1, red, 1);
        TestInteractions(room);
    }
}
"@
[EtgMultiplayerPlugin]::Run()
'PASS generated chest tiers, locks, variants, restored snapshot, runtime isolation, payment and terminal requests'
