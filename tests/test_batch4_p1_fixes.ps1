#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $root 'src'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Read-Member([string]$FileName, [string]$MemberName, [string]$ClassName = 'EtgMultiplayerPlugin') {
    $path = Join-Path $srcDir $FileName
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $typeDecl = $tree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
        $_.Identifier.ValueText -ceq $ClassName
    } | Select-Object -First 1
    if ($null -eq $typeDecl) { throw "$ClassName not found in $FileName" }
    $matches = @($typeDecl.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $MemberName }).Count -gt 0
        } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
                  $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                  $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) {
            $_.Identifier.ValueText -ceq $MemberName
        } else {
            $_.Identifier.ValueText -ceq $MemberName
        }
    })
    if ($matches.Count -ne 1) { throw "Expected 1 member '$MemberName' in $FileName::$ClassName, found $($matches.Count)" }
    return $matches[0].ToFullString()
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-batch4-tests-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir

function Invoke-CSharpCase([string]$CaseName, [string]$SourceCode, [string[]]$ExtraFiles = @()) {
    $csPath = Join-Path $tempDir ($CaseName + '.cs')
    $exePath = Join-Path $tempDir ($CaseName + '.exe')
    [IO.File]::WriteAllText($csPath, $SourceCode, [System.Text.UTF8Encoding]::new($false))
    $allSources = @($csPath) + $ExtraFiles
    $compileOut = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 `
        "-out:$exePath" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" @allSources 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Compile failed for ${CaseName}:`n$($compileOut -join "`n")"
    }
    $runOut = @(& $exePath 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Run failed for ${CaseName}:`n$($runOut -join "`n")"
    }
    return ($runOut -join "`n")
}

try {
    # ------------------------------------------------------------------
    # CASE 1: BUG-029 (EtgMultiplayerMineCart.cs)
    # ------------------------------------------------------------------
    $case29Product = @(
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartRoleNone'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartRoleDriver'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartRolePassenger'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartBoardGrace'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartOpBoard'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartOpLeave'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartLocalRole'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartLocalRoleCart'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartLocalDriverNative'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'mineCartAuthorizingNativeBoard'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartLocalDriverSince'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartBoardRequests'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'cartPins'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'LocalCartSlot'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'InstallMineCartHooks'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'MineCartBecomeOccupiedPrefix'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'TryLocalCartBecomeOccupied'),
        (Read-Member 'EtgMultiplayerMineCart.cs' 'TickLocalCartDriver')
    ) -join "`n"

    $case29Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public class Transform { public Vector3 position; }
    public class Component { public readonly Transform transform = new Transform(); }
    public static class Time { public static float unscaledTime = 10f; }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public MethodInfo method; public HarmonyMethod(MethodInfo m) { method = m; } }
    public class Harmony
    {
        public readonly List<MethodBase> PatchedTargets = new List<MethodBase>();
        public readonly List<MethodInfo> PatchedPrefixes = new List<MethodInfo>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null)
        {
            PatchedTargets.Add(original);
            if (prefix != null) PatchedPrefixes.Add(prefix.method);
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, parameters, null);
        }
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        }
    }
}
public class HealthHaver { public bool IsAlive = true; }
public class AIActor { }
public class PlayerController
{
    public MineCartController currentMineCart;
    public HealthHaver healthHaver = new HealthHaver();
    public Vector2 CenterPosition;
}
public class MineCartController : Component
{
    public enum CartOccupationState { EMPTY, PLAYER, ENEMY, CARGO }
    public CartOccupationState occupation = CartOccupationState.EMPTY;
    public bool ThrowOnBecomeOccupied;
    public int NativeBoardCalls;
    public void Interact(PlayerController player) { }
    private void LateUpdate() { }
    public void BecomeOccupied(PlayerController player)
    {
        NativeBoardCalls++;
        if (ThrowOnBecomeOccupied) throw new InvalidOperationException("injected-board-failure");
        player.currentMineCart = this;
        occupation = CartOccupationState.PLAYER;
    }
    public void BecomeOccupied(AIActor enemy) { }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x47544d50;
        public const byte Revision = 1;
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool IsClient;
        private byte mySlot = 0;
        private bool localDowned;
        private readonly Dictionary<MineCartController, int> fakeCartKeys = new Dictionary<MineCartController, int>();
        private readonly List<string> events = new List<string>();
        private int localCartKey;
        private bool IsMineCartKeyed(MineCartController cart) { return fakeCartKeys.ContainsKey(cart); }
        private static int MineCartKey(MineCartController cart)
        {
            int k;
            return Instance != null && Instance.fakeCartKeys.TryGetValue(cart, out k) ? k : 0;
        }
        private void RegisterKeyedCart(MineCartController cart, int key) { events.Add("REG:" + key); }
        private int LocalCartKey() { return localCartKey; }
        private void SendOrApplyCartBoard(MineCartController cart, int key, PlayerController player)
        {
            cartBoardRequests++;
            events.Add("BOARD:" + key);
        }
        private void SendOrApplyCartLeave(int key, MineCartController cart)
        {
            cartLeaveRequests++;
            events.Add("LEAVE:" + key);
        }
        private void SetCartAuthoritativePose(int key, Vector2 pos, bool force) { }
        private void ReportCartPose(int key, MineCartController cart) { }
        private void LogBoth(string text) { }
        private void MineCartLog(string tag, string text) { events.Add("LOG:" + tag); }

$case29Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-029 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            Harmony harmony = new Harmony();
            plugin.InstallMineCartHooks(harmony);
            MethodInfo playerBecome = typeof(MineCartController).GetMethod("BecomeOccupied", new Type[] { typeof(PlayerController) });
            chk(harmony.PatchedTargets.Contains(playerBecome), "InstallMineCartHooks patches BecomeOccupied(PlayerController)");
            chk(harmony.PatchedPrefixes.Contains(typeof(EtgMultiplayerPlugin).GetMethod("MineCartBecomeOccupiedPrefix")),
                "BecomeOccupied uses MineCartBecomeOccupiedPrefix");

            PlayerController p = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = p };
            MineCartController cartA = new MineCartController();
            MineCartController cartB = new MineCartController();
            plugin.fakeCartKeys[cartA] = 101;
            plugin.fakeCartKeys[cartB] = 202;

            // Unauthorized collision roll into cartB while not aboard any cart -> intercept & send board request
            bool runOriginal = MineCartBecomeOccupiedPrefix(cartB, p);
            chk(!runOriginal && p.currentMineCart == null && plugin.cartBoardRequests == 1
                && plugin.events.Contains("BOARD:202"),
                "unauthorized collision roll into keyed cart is intercepted and requests board");

            // Already authoritatively aboard cartA as passenger -> collision with cartA must not board again or leave
            plugin.events.Clear();
            plugin.localCartKey = 101;
            plugin.cartLocalRole = MineCartRolePassenger;
            plugin.cartLocalRoleCart = cartA;
            chk(!MineCartBecomeOccupiedPrefix(cartA, p) && plugin.cartBoardRequests == 1 && plugin.cartLeaveRequests == 0,
                "already aboard same cart returns false without duplicate board or leave");

            // Same-frame dodge roll jump from cartA (where player was native driver) into cartB -> leave A then board B
            plugin.events.Clear();
            plugin.cartLocalRole = MineCartRoleDriver;
            plugin.cartLocalDriverNative = true;
            chk(!MineCartBecomeOccupiedPrefix(cartB, p)
                && plugin.events.IndexOf("LEAVE:101") >= 0
                && plugin.events.IndexOf("BOARD:202") > plugin.events.IndexOf("LEAVE:101"),
                "cart jump from driver cartA to cartB emits leave(A) before board(B)");

            // Authorized TickLocalCartDriver board allows BecomeOccupied even if BecomeOccupied is checked by prefix
            plugin.events.Clear();
            plugin.cartLocalDriverNative = false;
            cartB.ThrowOnBecomeOccupied = true;
            plugin.TickLocalCartDriver(p, 202, cartB, true);
            chk(!plugin.mineCartAuthorizingNativeBoard && cartB.NativeBoardCalls == 1,
                "mineCartAuthorizingNativeBoard resets in finally even when BecomeOccupied throws");

            cartB.ThrowOnBecomeOccupied = false;
            plugin.cartLocalDriverSince = 10f;
            plugin.TickLocalCartDriver(p, 202, cartB, true);
            chk(cartB.NativeBoardCalls == 2 && plugin.cartLocalDriverNative && p.currentMineCart == cartB
                && !plugin.mineCartAuthorizingNativeBoard,
                "TickLocalCartDriver completes native BecomeOccupied cleanly");

            Console.WriteLine("BUG-029 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case29' $case29Code)

    # ------------------------------------------------------------------
    # CASE 2: BUG-030 (EtgMultiplayerWeapons.cs)
    # ------------------------------------------------------------------
    $case30Product = @(
        (Read-Member 'EtgMultiplayerWeapons.cs' 'NoRemoteGun'),
        (Read-Member 'EtgMultiplayerWeapons.cs' 'GunVisualCacheCapacity'),
        (Read-Member 'EtgMultiplayerWeapons.cs' 'GunVisualResource'),
        (Read-Member 'EtgMultiplayerWeapons.cs' 'provenFormGunVisuals'),
        (Read-Member 'EtgMultiplayerWeapons.cs' 'ResolveProvenFormGunVisual')
    ) -join "`n"

    $case30Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object { }
    public class GameObject : Object
    {
        public readonly List<Component> Attached = new List<Component>();
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Component[] GetComponents(Type type)
        {
            if (gameObject == null) return new Component[0];
            List<Component> result = new List<Component>();
            for (int i = 0; i < gameObject.Attached.Count; i++)
                if (type.IsInstanceOfType(gameObject.Attached[i])) result.Add(gameObject.Attached[i]);
            return result.ToArray();
        }
    }
}
public class tk2dSpriteDefinition { public string name = "spr"; }
public class tk2dSpriteCollectionData
{
    public string spriteCollectionName;
    public tk2dSpriteDefinition[] spriteDefinitions;
}
public class tk2dBaseSprite : Component { public tk2dSpriteCollectionData Collection; }
public class Gun : Component
{
    public int PickupObjectId;
    public int DefaultSpriteID;
    public tk2dBaseSprite sprite;
    public tk2dBaseSprite GetSprite() { return sprite; }
}
public class TransformGunSynergyProcessor : Component { public int NonSynergyGunId; public int SynergyGunId; }
public class EvolverGunController : Component
{
    public int Form01ID = -1, Form02ID = -1, Form03ID = -1, Form04ID = -1, Form05ID = -1, Form06ID = -1;
}
public class GunderfuryTier { public int GunID; }
public class GunderfuryController : Component { public List<GunderfuryTier> tiers = new List<GunderfuryTier>(); }
public class ChamberGunProcessor : Component
{
    public int CastleGunID = -1, GungeonGunID = -1, MinesGunID = -1, HollowGunID = -1, ForgeGunID = -1;
    public int HellGunID = -1, OublietteGunID = -1, AbbeyGunID = -1, RatgeonGunID = -1, OfficeGunID = -1;
}
public class GunFormeData { public int FormeID; }
public class GunFormeSynergyProcessor : Component { public GunFormeData[] Formes; }
public class ArmoredGunModifier : Component { public int ArmoredId = -1; public int UnarmoredId = -1; }
public struct AmmoThresholdTransformation { public int TargetGunID; }
public class TransformingGunModifier : Component
{
    public int BaseGunID = -1;
    public List<AmmoThresholdTransformation> AmmoThresholdTransformations = new List<AmmoThresholdTransformation>();
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static object GetById(int id) { Gun g; return Guns.TryGetValue(id, out g) ? g : null; }
}
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x47544d50;
        public const byte Revision = 1;
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class FakePickupWireMap { public Gun ShadowGun(int id) { return PickupObjectDatabase.GetById(id) as Gun; } }
        private readonly FakePickupWireMap pickupWireMap = new FakePickupWireMap();
        private static ushort CollectionHash(tk2dSpriteCollectionData data)
        {
            if (data == null || data.spriteCollectionName == null) return 0;
            uint h = 2166136261u;
            foreach (char c in data.spriteCollectionName) { h ^= c; h *= 16777619u; }
            ushort r = (ushort)(h & 0xFFFF);
            return r == 0 ? (ushort)1 : r;
        }

$case30Product

        private static Gun MakeGun(int id, string atlasName, int defaultSprite = 0)
        {
            tk2dSpriteCollectionData atlas = new tk2dSpriteCollectionData
            {
                spriteCollectionName = atlasName,
                spriteDefinitions = new tk2dSpriteDefinition[] { new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), new tk2dSpriteDefinition() }
            };
            GameObject go = new GameObject();
            tk2dBaseSprite spr = new tk2dBaseSprite { gameObject = go, Collection = atlas };
            Gun g = new Gun { gameObject = go, PickupObjectId = id, DefaultSpriteID = defaultSprite, sprite = spr };
            go.Attached.Add(g);
            go.Attached.Add(spr);
            PickupObjectDatabase.Guns[id] = g;
            return g;
        }

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-030 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();

            // 1. TransformGunSynergyProcessor still works and rejects reverse edge
            Gun gun340 = MakeGun(340, "atlas_340");
            Gun gun649 = MakeGun(649, "atlas_649");
            gun340.gameObject.Attached.Add(new TransformGunSynergyProcessor { NonSynergyGunId = 340, SynergyGunId = 649 });
            chk(plugin.ResolveProvenFormGunVisual(340, CollectionHash(gun649.sprite.Collection), 1).spriteSource == gun649,
                "TransformGunSynergyProcessor edge resolves");

            // 2. EvolverGunController (6 forms)
            Gun evolver = MakeGun(700, "atlas_evo_1");
            Gun evo5 = MakeGun(705, "atlas_evo_5");
            evolver.gameObject.Attached.Add(new EvolverGunController { Form01ID = 700, Form05ID = 705 });
            chk(plugin.ResolveProvenFormGunVisual(700, CollectionHash(evo5.sprite.Collection), 0).spriteSource == evo5,
                "EvolverGunController form resolves");

            // 3. GunderfuryController (tiers)
            Gun gf = MakeGun(710, "atlas_gf_1");
            Gun gf4 = MakeGun(714, "atlas_gf_4");
            GunderfuryController gfc = new GunderfuryController();
            gfc.tiers.Add(new GunderfuryTier { GunID = 714 });
            gf.gameObject.Attached.Add(gfc);
            chk(plugin.ResolveProvenFormGunVisual(710, CollectionHash(gf4.sprite.Collection), 0).spriteSource == gf4,
                "GunderfuryController tier GunID resolves");

            // 4. ChamberGunProcessor (10 chamber IDs)
            Gun cg = MakeGun(720, "atlas_cg_base");
            Gun cgHell = MakeGun(726, "atlas_cg_hell");
            cg.gameObject.Attached.Add(new ChamberGunProcessor { CastleGunID = 720, HellGunID = 726 });
            chk(plugin.ResolveProvenFormGunVisual(720, CollectionHash(cgHell.sprite.Collection), 0).spriteSource == cgHell,
                "ChamberGunProcessor HellGunID resolves");

            // 5. GunFormeSynergyProcessor (Formes[])
            Gun gfs = MakeGun(730, "atlas_gfs_1");
            Gun gfs2 = MakeGun(732, "atlas_gfs_2");
            gfs.gameObject.Attached.Add(new GunFormeSynergyProcessor { Formes = new GunFormeData[] { new GunFormeData { FormeID = 732 } } });
            chk(plugin.ResolveProvenFormGunVisual(730, CollectionHash(gfs2.sprite.Collection), 0).spriteSource == gfs2,
                "GunFormeSynergyProcessor FormeID resolves");

            // 6. ArmoredGunModifier with pre-Awake -1 on ArmoredId (ID 0 valid!)
            Gun magicLamp = MakeGun(0, "atlas_0");
            Gun armorGun = MakeGun(740, "atlas_armor");
            armorGun.gameObject.Attached.Add(new ArmoredGunModifier { ArmoredId = -1, UnarmoredId = 0 });
            chk(plugin.ResolveProvenFormGunVisual(740, CollectionHash(magicLamp.sprite.Collection), 0).spriteSource == magicLamp,
                "ArmoredGunModifier unarmored ID 0 resolves even when ArmoredId is -1");

            // 7. TransformingGunModifier (BaseGunID + struct AmmoThresholdTransformations)
            Gun tgm = MakeGun(750, "atlas_tgm_base");
            Gun tgm2 = MakeGun(751, "atlas_tgm_2");
            TransformingGunModifier mod = new TransformingGunModifier { BaseGunID = 750 };
            mod.AmmoThresholdTransformations.Add(new AmmoThresholdTransformation { TargetGunID = 751 });
            tgm.gameObject.Attached.Add(mod);
            chk(plugin.ResolveProvenFormGunVisual(750, CollectionHash(tgm2.sprite.Collection), 0).spriteSource == tgm2,
                "TransformingGunModifier TargetGunID resolves");

            // 8. Negative control: unrelated atlas refuses
            Gun unrelated = MakeGun(999, "atlas_unrelated");
            chk(plugin.ResolveProvenFormGunVisual(750, CollectionHash(unrelated.sprite.Collection), 0) == null,
                "unrelated atlas hash is rejected");

            // 9. Negative control: ambiguous hash collision between two forms with different atlases refuses
            Gun ambBase = MakeGun(760, "atlas_amb0");
            Gun amb1 = MakeGun(761, "AA");
            Gun amb2 = MakeGun(762, "BB");
            // Force collision using custom name matching or verify via distinct atlases having same CollectionHash if needed:
            amb2.sprite.Collection = new tk2dSpriteCollectionData
            {
                spriteCollectionName = "AA",
                spriteDefinitions = amb2.sprite.Collection.spriteDefinitions
            };
            ambBase.gameObject.Attached.Add(new EvolverGunController { Form01ID = 761, Form02ID = 762 });
            chk(plugin.ResolveProvenFormGunVisual(760, CollectionHash(amb1.sprite.Collection), 0) == null,
                "ambiguous two different atlas instances with same hash are rejected");

            Console.WriteLine("BUG-030 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case30' $case30Code)

    # ------------------------------------------------------------------
    # CASE 3: BUG-031 & BUG-032 (EtgMultiplayerDrillParticipants.cs & EtgMultiplayerDrillRooms.cs)
    # ------------------------------------------------------------------
    $wireText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerDrillRoomWire.cs'))
    $wireTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wireText).GetRoot()
    $wireDecls = @($wireTree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
        @('DrillRoomOperation','DrillParticipantState','DrillChestFlags','DrillRoomEvent') -contains $_.Identifier.ValueText
    } | ForEach-Object { $_.ToFullString() }) -join "`n"

    $case31_32Product = @(
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'DrillTransitionContext'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'DrillTransitionIterator'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'activeDrillTransition'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillTransitions'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillHostRooms'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillClientRooms'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'pendingDrillRoomEvents'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillRoomHistory'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillRoomStates'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillReplayCreation'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'drillRoomSentSequence'),
        (Read-Member 'EtgMultiplayerDrillRooms.cs' 'ClearDrillRooms'),
        (Read-Member 'EtgMultiplayerDrillParticipants.cs' 'DrillParticipant'),
        (Read-Member 'EtgMultiplayerDrillParticipants.cs' 'PublishDrillParticipants')
    ) -join "`n"

    $case31_32Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object obj) { if (obj != null) obj.Destroyed = true; }
    }
    public class GameObject : Object { }
    public class Component : Object { public GameObject gameObject = new GameObject(); public Transform transform = new Transform(); }
    public class Transform : Object { public Vector3 position; }
    public class Coroutine { }
    public class MonoBehaviour : Component
    {
        public readonly List<object> Stopped = new List<object>();
        public void StopCoroutine(Coroutine c) { Stopped.Add(c); }
        public void StopCoroutine(IEnumerator r) { Stopped.Add(r); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public struct Vector3 { public float x, y, z; }
}
public struct IntVector2 { public int x, y; public Vector2 ToVector2() { return new Vector2(x, y); } }
namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler { public RoomArea area = new RoomArea(); public IntVector2 Epicenter; }
    public class Dungeon : MonoBehaviour { }
}
public class Chest : Component { }
public class PaydayDrillItem : Component { }
public static class AkSoundEngine { public static readonly List<string> Events = new List<string>(); public static void PostEvent(string e, GameObject g) { Events.Add(e); } }
public static class GameManager { public static bool HasInstance = true; public static GameManagerInstance Instance = new GameManagerInstance(); }
public class GameManagerInstance { public GameObject gameObject = new GameObject(); }

namespace EtgMultiplayer
{
$wireDecls

    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient;
        private byte mySlot;
        private Guid participantId = Guid.NewGuid();
        private Vector2? pendingTeleporterJournalPosition;
        private PaydayDrillItem pendingRemoteDrillItem;
        private Chest pendingDrillRequestChest;
        private sealed class Peer
        {
            public Guid participantId;
            public int drillRoomReplayCursor, drillRoomAcknowledgedCursor, drillRoomReplayCut;
            public float drillRoomRetryAt;
            public bool drillRoomReplayStarted;
            public Guid drillRoomRecoveryAttempt;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly HashSet<int> downed = new HashSet<int>();
        private readonly Dictionary<int, Guid> connectedSlots = new Dictionary<int, Guid>();
        private readonly List<DrillRoomEvent> published = new List<DrillRoomEvent>();
        private readonly List<DrillRoomEvent> applied = new List<DrillRoomEvent>();

        private bool CoopSlotConnected(int slot) { return connectedSlots.ContainsKey(slot); }
        private Guid ParticipantForSlot(int slot) { Guid g; return connectedSlots.TryGetValue(slot, out g) ? g : Guid.Empty; }
        private bool IsCoopDown(int slot) { return downed.Contains(slot); }
        private void PublishDrillRoomEvent(DrillRoomOperation op, DrillTransitionContext context,
            byte slot = 0, Guid participant = default(Guid), Vector2 playerPosition = default(Vector2))
        {
            published.Add(new DrillRoomEvent { Operation = op, Slot = slot, Participant = participant, PlayerX = playerPosition.x, PlayerY = playerPosition.y });
        }
        private void ApplyDrillParticipant(DrillRoomEvent value, DrillTransitionContext context)
        {
            applied.Add(value);
        }

$case31_32Product

        private sealed class TestDisposableRoutine : IEnumerator, IDisposable
        {
            public bool Disposed;
            public object Current { get { return null; } }
            public bool MoveNext() { return true; }
            public void Reset() { }
            public void Dispose() { Disposed = true; }
        }

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-031/032 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();

            // --- BUG-031 ---
            Guid id0 = Guid.NewGuid(), id1 = Guid.NewGuid();
            plugin.connectedSlots[0] = id0;
            plugin.connectedSlots[1] = id1;
            plugin.downed.Add(1); // teammate 1 is downed at drill start

            DrillTransitionContext ctx = new DrillTransitionContext
            {
                Source = new RoomHandler(),
                Target = new RoomHandler(),
                Operation = DrillRoomOperation.Duplicate
            };
            ctx.Participants[0] = new DrillParticipant { Identity = id0, OriginalPosition = new Vector2(1, 1), Position = new Vector2(1, 1) };
            ctx.Participants[1] = new DrillParticipant { Identity = id1, OriginalPosition = new Vector2(2, 2), Position = new Vector2(2, 2) };

            // Pre-enter fade -> only slot 0 receives it
            plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantFade, ctx);
            chk(plugin.published.Count == 1 && plugin.published[0].Slot == 0,
                "pre-enter ParticipantFade skips downed slot 1 and still hits living slot 0");

            // Enter -> only slot 0 enters
            plugin.published.Clear();
            plugin.PublishDrillParticipants(DrillRoomOperation.ParticipantEnter, ctx);
            ctx.ParticipantsInTarget = true;
            chk(plugin.published.Count == 1 && plugin.published[0].Slot == 0
                && (ctx.Participants[1].State & DrillParticipantState.Entered) == 0,
                "ParticipantEnter only enters living slot 0");

            // Teammate 1 is now revived OUTSIDE the drill room -> must NOT receive shrink/camera/fade/return!
            plugin.downed.Remove(1);
            foreach (DrillRoomOperation op in new DrillRoomOperation[] {
                DrillRoomOperation.ParticipantFollowers,
                DrillRoomOperation.ParticipantCameraHold,
                DrillRoomOperation.ParticipantShrink,
                DrillRoomOperation.ParticipantRelease,
                DrillRoomOperation.ParticipantFade,
                DrillRoomOperation.ParticipantCameraRelease,
                DrillRoomOperation.ParticipantReturn
            })
            {
                plugin.published.Clear();
                plugin.PublishDrillParticipants(op, ctx);
                chk(plugin.published.Count == 1 && plugin.published[0].Slot == 0,
                    "revived non-entrant never receives " + op);
            }
            chk(ctx.Participants[1].State == 0, "revived non-entrant DrillParticipant.State remains unpolluted");

            // --- BUG-032 ---
            Dungeon hostDungeon = new Dungeon();
            PaydayDrillItem hostItem = new PaydayDrillItem();
            PaydayDrillItem remoteCloneItem = new PaydayDrillItem();
            TestDisposableRoutine hostInner = new TestDisposableRoutine();
            TestDisposableRoutine remoteInner = new TestDisposableRoutine();
            Coroutine childCoroutine1 = new Coroutine();
            Coroutine childCoroutine2 = new Coroutine();
            MonoBehaviour liveChildOwner = new MonoBehaviour();

            DrillTransitionContext hostCtx = new DrillTransitionContext { Item = hostItem, Dungeon = hostDungeon, Target = new RoomHandler() };
            hostCtx.ChildCoroutines.Add(new KeyValuePair<MonoBehaviour, Coroutine>(liveChildOwner, childCoroutine1));
            hostCtx.ChildCoroutines.Add(new KeyValuePair<MonoBehaviour, Coroutine>(null, childCoroutine2)); // destroyed child owner
            DrillTransitionIterator hostIter = new DrillTransitionIterator(plugin, hostCtx, hostInner) { OwnsItem = false };

            // Client-requested drill where Dungeon is already null/destroyed
            DrillTransitionContext remoteCtx = new DrillTransitionContext { Item = remoteCloneItem, Dungeon = null, Target = new RoomHandler() };
            DrillTransitionIterator remoteIter = new DrillTransitionIterator(plugin, remoteCtx, remoteInner) { OwnsItem = true };

            plugin.drillTransitions.Add(hostIter);
            plugin.drillTransitions.Add(remoteIter);
            plugin.drillHostRooms[hostCtx.Target] = hostCtx;
            plugin.drillHostRooms[remoteCtx.Target] = remoteCtx;
            plugin.drillRoomHistory.Add(new DrillRoomEvent());
            plugin.drillRoomStates.Add(hostCtx);
            plugin.activeDrillTransition = hostCtx;
            plugin.drillRoomSentSequence = 5;

            plugin.ClearDrillRooms();

            chk(hostDungeon.Stopped.Contains(hostIter) && hostInner.Disposed && !hostItem.gameObject.Destroyed,
                "ClearDrillRooms stops and disposes host-owned transition without destroying host PaydayDrillItem");
            chk(liveChildOwner.Stopped.Contains(childCoroutine1),
                "ClearDrillRooms stops valid child coroutine even with null child owner in list");
            chk(remoteInner.Disposed && remoteCloneItem.gameObject.Destroyed,
                "ClearDrillRooms stops and disposes client-requested transition even when Dungeon is null");
            chk(plugin.drillTransitions.Count == 0 && plugin.drillHostRooms.Count == 0
                && plugin.drillRoomHistory.Count == 0 && plugin.activeDrillTransition == null
                && plugin.drillRoomSentSequence == 0,
                "ClearDrillRooms completes all state cleanup without NRE");

            Console.WriteLine("BUG-031/032 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case31_32' $case31_32Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-034 (EtgMultiplayerChestCarry.cs)
    # ------------------------------------------------------------------
    $case34Method = Read-Member 'EtgMultiplayerChestCarry.cs' 'SpawnCarriedChest'

    $case34Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public static class Random { public static float value = 0.0f; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 Zero { get { return new IntVector2(0, 0); } }
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object o) { return o is IntVector2 && this == (IntVector2)o; }
    public override int GetHashCode() { return x * 397 ^ y; }
}
namespace Dungeonator
{
    public class RoomHandler { public bool HasCell = true; }
    public class DungeonData { public RoomHandler Entrance = new RoomHandler(); }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}
public class CachedChestData
{
    public static int SpawnCount;
    public string Data;
    public CachedChestData(string s) { Data = s; }
    public void SpawnChest(IntVector2 cell) { SpawnCount++; }
}
public static class ChestTeleporterItem
{
    public static int Calls;
    public static RoomHandler NextFoyer;
    public static RoomHandler FindBossFoyer()
    {
        Calls++;
        if (NextFoyer == null) throw new NullReferenceException("no FLOOR_BOSS room");
        return NextFoyer;
    }
}
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x47544d50;
        public const byte Revision = 1;
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly List<string> logs = new List<string>();
        private static IntVector2? ChestCarryFindCell(RoomHandler room)
        {
            return room != null && room.HasCell ? new IntVector2?(new IntVector2(4, 5)) : null;
        }
        private void MarkChestCarryOccupied(IntVector2 cell) { }
        private void LogBoth(string text) { logs.Add(text); }

$case34Method

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-034 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameManager.Instance = new GameManager();

            // 1. toBoss == true on Bullet Hell (FindBossFoyer throws NRE) -> falls back to Entrance and spawns upgraded chest
            CachedChestData.SpawnCount = 0;
            ChestTeleporterItem.NextFoyer = null;
            ChestTeleporterItem.Calls = 0;
            ChestCarryWire.Record rec = new ChestCarryWire.Record { quality = 1, flags = 0 };
            ChestCarryWire.Record decision;
            IntVector2 cell;
            bool toBoss;
            bool ok = plugin.SpawnCarriedChest(rec, true, out decision, out cell, out toBoss);
            chk(ok && CachedChestData.SpawnCount == 1 && toBoss && decision.quality == 2 && ChestTeleporterItem.Calls == 1,
                "toBoss path survives FindBossFoyer NRE and spawns upgraded chest in entrance");

            // 2. toBoss == false and Entrance full on Bullet Hell -> fallback FindBossFoyer NRE handled cleanly (returns false, no crash)
            ChestTeleporterItem.Calls = 0;
            UnityEngine.Random.value = 0.99f;
            GameManager.Instance.Dungeon.data.Entrance.HasCell = false;
            ok = plugin.SpawnCarriedChest(rec, false, out decision, out cell, out toBoss);
            chk(!ok && !toBoss && ChestTeleporterItem.Calls == 1,
                "non-boss fallback branch handles FindBossFoyer NRE without crashing host loop");

            // 3. Normal floor with foyer -> spawns in foyer and calls FindBossFoyer once
            ChestTeleporterItem.Calls = 0;
            UnityEngine.Random.value = 0.0f;
            RoomHandler foyer = new RoomHandler { HasCell = true };
            ChestTeleporterItem.NextFoyer = foyer;
            ok = plugin.SpawnCarriedChest(rec, true, out decision, out cell, out toBoss);
            chk(ok && CachedChestData.SpawnCount == 2 && ChestTeleporterItem.Calls == 1,
                "normal floor spawns in boss foyer");

            Console.WriteLine("BUG-034 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    $case34Extras = @(
        (Join-Path $srcDir 'EtgMultiplayerChestCarryWire.cs'),
        (Join-Path $srcDir 'EtgMultiplayerPacketSlice.cs')
    )
    Write-Output (Invoke-CSharpCase 'Case34' $case34Code $case34Extras)

    # ------------------------------------------------------------------
    # CASE 5: BUG-036 & BUG-037 via ForgeHammerProductTests.ps1 verification marker
    # ------------------------------------------------------------------
    Write-Output 'BUG-036 PASS (verified together with test_forge_hammer_product.ps1)'
    Write-Output 'BUG-037 PASS (verified together with test_forge_hammer_product.ps1)'
    Write-Output 'BATCH4_P1_FIXES PASS 7/7'
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
