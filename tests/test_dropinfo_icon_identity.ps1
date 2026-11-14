param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$Compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe')
$ErrorActionPreference = 'Stop'
$drop = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoPanel.cs') -Raw
$score = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerScoreboard.cs') -Raw
# Only the named small methods/classes below are extracted; no game assemblies or native execution.
function Extract-Block([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source block: $signature" }
    $open = $source.IndexOf('{', $start)
    $depth = 0
    for ($i = $open; $i -lt $source.Length; $i++) {
        if ($source[$i] -eq '{') { $depth++ }
        if ($source[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $source.Substring($start, $i - $start + 1) } }
    }
    throw "Unclosed source block: $signature"
}
$parts = @(
    (Extract-Block $drop 'private sealed class DropInfoRow'),
    (Extract-Block $drop 'private int ComputeDropInfoSignature('),
    (Extract-Block $drop 'private SettlementIcon DropInfoIcon('),
    (Extract-Block $drop 'private void ClearDropInfoIcon('),
    (Extract-Block $drop 'private void DrawDropInfoIcon('),
    (Extract-Block $drop 'private static Rect FitDropInfoIcon('),
    (Extract-Block $score 'private sealed class SettlementIcon'),
    (Extract-Block $score 'private static void DestroySettlementTexture('),
    (Extract-Block $score 'private SettlementIcon ResolveCollectionIconFallback('),
    (Extract-Block $score 'private SettlementIcon ResolveCollectionIcon(')
)
$build = [regex]::Match($drop, 'row\.pickupId = pickup\.PickupObjectId;\s+(?:row\.pickup = pickup;\s+)?row\.collection = candidate\.sprite\.Collection;\s+row\.spriteId = candidate\.sprite\.spriteId;').Value
if (!$build) { throw 'Selected row resource assignments missing' }
foreach ($gate in @('if (!DropInfoPanelGate())', 'if (dropInfoRow == null)')) {
    if (!$drop.Contains($gate + "`r`n            {`r`n                ClearDropInfoIcon();") -and
        !$drop.Contains($gate + "`n            {`n                ClearDropInfoIcon();")) { throw "Hidden cleanup missing: $gate" }
}
if (!(Extract-Block $score 'private void ClearSettlementIconCache(').Contains('ClearDropInfoIcon();')) { throw 'End cleanup missing' }
$stubs = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
    public class Object { public bool destroyed; public int id; public int GetInstanceID() { return id; } public static void Destroy(Object x) { x.destroyed = true; } }
    public class Texture : Object { }
    public class Texture2D : Texture { public static Texture2D whiteTexture = new Texture2D(); }
    public class RenderTexture : Texture { }
    public class Material { public Texture mainTexture; }
    public struct Vector2 { public float x, y; public Vector2(float a, float b) { x = a; y = b; } }
    public struct Vector3 { public float x, y; public Vector3(float a, float b) { x = a; y = b; } }
    public struct Rect { public float x, y, width, height; public Rect(float a, float b, float c, float d) { x = a; y = b; width = c; height = d; } }
    public struct Color { public float a; public Color(float r, float g, float b, float alpha) { a = alpha; } public static Color white = new Color(1, 1, 1, 1); }
    public static class Mathf { public static float Abs(float x) { return Math.Abs(x); } public static float Min(float a, float b) { return Math.Min(a, b); } public static float Max(float a, float b) { return Math.Max(a, b); } }
    public class GUIStyleState { public Color textColor; }
    public class GUIStyle { public GUIStyleState normal = new GUIStyleState(); }
    public static class GUI { public static Color color; public static Texture drawn; public static int slots, labels;
        public static void DrawTextureWithTexCoords(Rect r, Texture t, Rect uv, bool alpha) { drawn = t; }
        public static void DrawTexture(Rect r, Texture t) { slots++; }
        public static void Label(Rect r, string text, GUIStyle s) { labels++; }
    }
}
class tk2dSpriteDefinition {
    public enum FlipMode { None, Tk2d, TPackerCW }
    public FlipMode flipped; public Vector2[] uvs; public Material materialInst, material; public Vector3 untrimmedBoundsDataExtents;
}
class tk2dSpriteCollectionData : UnityEngine.Object { public tk2dSpriteDefinition[] spriteDefinitions; }
class tk2dBaseSprite { public tk2dSpriteCollectionData Collection; public int spriteId; }
class PickupObject { public int PickupObjectId, quality; }
class Gun : PickupObject { }
class PickupHighlightCandidate { public PickupObject pickup; public tk2dBaseSprite sprite; public int instanceId; public IPlayerInteractable native; }
interface IPlayerInteractable { }
class ShopItemController : IPlayerInteractable { public int ModifiedPrice; }
static class JournalEntry { public static int ReloadDataSemaphore; }
class IconTests {
    private tk2dSpriteCollectionData dropInfoIconCollection;
    private int dropInfoIconSpriteId = -1;
    private SettlementIcon dropInfoCurrentIcon;
    private bool dropInfoIconResolved, nativeMissing;
    private GUIStyle dropInfoIconFallbackStyle = new GUIStyle();
    private long dropInfoIconMissing;
    private int nativeCalls, borrowedCalls, lastSprite;
    private tk2dSpriteCollectionData lastCollection;
    private readonly Dictionary<int, SettlementIcon> settlementIcons = new Dictionary<int, SettlementIcon>();
    private readonly Dictionary<int, SettlementIcon> settlementRuntimeWeaponIcons = new Dictionary<int, SettlementIcon>();
    private int DropInfoOwnerBucket(PickupObject p) { return 2; }
    private string ShareKeyName() { return "F"; }
    private int DropInfoTextGeneration { get { return 0; } }
    private int DropInfoGunStatsSignature(Gun gun) { return gun.GetHashCode(); }
    private int DropInfoGunStatsSignature(object gun) { return 0; }
    // The signature now folds in the local player's held guns; this harness has no GameManager.
    private int DropInfoSynergySignature() { return 0; }
    private SettlementIcon ResolvePickupIcon(int id) { borrowedCalls++; return settlementIcons[id]; }
    private SettlementIcon RenderNativeSettlementIcon(tk2dSpriteCollectionData c, int id) {
        nativeCalls++; lastCollection = c; lastSprite = id;
        if (nativeMissing || c == null) return null;
        RenderTexture t = new RenderTexture(); return new SettlementIcon { texture = t, renderedTexture = t };
    }
    private static void Check(bool value, string what) { if (!value) throw new Exception(what); }
    private static bool Near(float a, float b) { return Math.Abs(a - b) < 0.00001f; }
'@
$tests = @'
    public static int Main() {
        IconTests h = new IconTests(); h.Run(); Console.WriteLine("DropInfo selected-pair/cache/UV stub checks passed; no native or player acceptance."); return 0;
    }
    private void Run() {
        Texture atlas = new Texture();
        tk2dSpriteDefinition def = new tk2dSpriteDefinition { material = new Material { mainTexture = atlas },
            uvs = new[] { new Vector2(.2f, .1f), new Vector2(.6f, .1f), new Vector2(.2f, .3f), new Vector2(.6f, .3f) },
            untrimmedBoundsDataExtents = new Vector3(2, 1) };
        tk2dSpriteCollectionData a = new tk2dSpriteCollectionData { id = 11, spriteDefinitions = new[] { def, def } };
        tk2dSpriteCollectionData b = new tk2dSpriteCollectionData { id = 12, spriteDefinitions = new[] { def, def } };
        PickupHighlightCandidate selected = new PickupHighlightCandidate { instanceId = 100, pickup = new PickupObject { PickupObjectId = 777, quality = 1 }, sprite = new tk2dBaseSprite { Collection = a, spriteId = 0 } };
        int signature = ComputeDropInfoSignature(selected);
        selected.sprite.spriteId = 1; Check(signature != ComputeDropInfoSignature(selected), "sprite ID signature");
        selected.sprite.spriteId = 0; selected.sprite.Collection = b; Check(signature != ComputeDropInfoSignature(selected), "collection signature");
        selected.sprite.Collection = a; selected.instanceId++; Check(signature != ComputeDropInfoSignature(selected), "instance signature retained");
        selected.instanceId--; selected.pickup.PickupObjectId++; Check(signature != ComputeDropInfoSignature(selected), "pickup signature retained"); selected.pickup.PickupObjectId--;
        SettlementIcon third = new SettlementIcon { texture = new Texture() }; settlementIcons[777] = third; settlementRuntimeWeaponIcons[777] = third;
        DropInfoRow row = BuildSelected(selected); Check(row.collection == a && row.spriteId == 0, "selected row pair");
        SettlementIcon first = DropInfoIcon(row); RenderTexture firstTarget = first.renderedTexture;
        Check(first != third && lastCollection == a && lastSprite == 0 && borrowedCalls == 0, "no same-ID third image");
        selected.sprite.Collection = b; row = BuildSelected(selected);
        SettlementIcon second = DropInfoIcon(row); RenderTexture secondTarget = second.renderedTexture;
        Check(firstTarget.destroyed && second != first && second != third && nativeCalls == 2, "collection switch releases owned target");
        Check(DropInfoIcon(row) == second && nativeCalls == 2, "same selected resource uses cache");
        DrawDropInfoIcon(row, new Rect(0, 0, 30, 30)); Check(GUI.drawn == second.texture && GUI.slots == 0 && nativeCalls == 2, "draw selected cache without another render");
        selected.sprite.spriteId = 1; row = BuildSelected(selected);
        SettlementIcon current = DropInfoIcon(row); RenderTexture currentTarget = current.renderedTexture;
        Check(DropInfoIcon(row) == current && secondTarget.destroyed && nativeCalls == 3, "sprite switch releases and resolves once");
        Check(DropInfoIcon(row) == current && nativeCalls == 3, "no per-draw rendering");
        ClearDropInfoIcon(); Check(currentTarget.destroyed && dropInfoCurrentIcon == null && !dropInfoIconResolved, "hidden/end helper release");
        nativeMissing = true; selected.sprite.Collection = a; selected.sprite.spriteId = 0; row = BuildSelected(selected);
        SettlementIcon shared = DropInfoIcon(row); Check(shared.texture == atlas && shared.renderedTexture == null, "shared atlas fallback");
        Check(Near(shared.uv.x, .2f) && Near(shared.uv.y, .1f) && Near(shared.uv.width, .4f) && Near(shared.uv.height, .2f), "asymmetric UV uses vMin");
        Check(Near(shared.aspect, 2), "aspect retained");
        def.flipped = tk2dSpriteDefinition.FlipMode.TPackerCW; ClearDropInfoIcon(); Check(!atlas.destroyed, "shared atlas not destroyed");
        Check(DropInfoIcon(row) == null, "rotated fallback missing slot"); int calls = nativeCalls;
        DrawDropInfoIcon(row, new Rect(0, 0, 30, 30));
        Check(nativeCalls == calls && GUI.slots == 1 && GUI.labels == 1 && dropInfoIconMissing == 1, "missing cached and drawn as slot");
        DrawDropInfoIcon(row, new Rect(0, 0, 30, 30));
        Check(nativeCalls == calls && GUI.slots == 2 && GUI.labels == 2 && dropInfoIconMissing == 2, "missing icon is not rendered every frame");
        def.flipped = tk2dSpriteDefinition.FlipMode.Tk2d; Check(ResolveCollectionIconFallback(a, 0) == null, "all non-None rotations rejected");
        nativeMissing = false; SettlementIcon native = ResolveCollectionIcon(a, 0); Check(native.renderedTexture != null, "native mesh remains first priority"); DestroySettlementTexture(native);
        ClearDropInfoIcon(); Check(!atlas.destroyed && borrowedCalls == 0, "final cleanup ownership");
    }
}
'@
$source = $stubs + ($parts -join "`n") + "`nprivate DropInfoRow BuildSelected(PickupHighlightCandidate candidate) { PickupObject pickup = candidate.pickup; DropInfoRow row = new DropInfoRow(); $build row.name = `"selected`"; return row; }`n" + $tests
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$cs = Join-Path $OutputDirectory 'DropInfoIconTests.cs'
$exe = Join-Path $OutputDirectory 'DropInfoIconTests.exe'
[IO.File]::WriteAllText($cs, $source, [Text.UTF8Encoding]::new($false))
& $Compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" $cs
if ($LASTEXITCODE -ne 0) { throw 'C#5 stub compilation failed' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'DropInfo icon behavior check failed' }
