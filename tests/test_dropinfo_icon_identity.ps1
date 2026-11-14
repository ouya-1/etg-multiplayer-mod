param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$Compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe'
)
$ErrorActionPreference = 'Stop'
$drop = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoPanel.cs') -Raw
$score = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerScoreboard.cs') -Raw
# Only the named small methods/classes below are extracted; no game assemblies or native execution.
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists' }
$scriptDirectory = $PSScriptRoot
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
$nativeRender = (Extract-Block $score 'private SettlementIcon RenderNativeSettlementIcon(').
    Replace('NormalizeSettlementIconMaterial(renderer);', 'ObserveNativeSprite(collection, spriteId);').
    Replace('Bounds untrimmed = sprite.GetUntrimmedBounds();', 'if (nativeMissing) throw new Exception("native fixture missing"); Bounds untrimmed = sprite.GetUntrimmedBounds();')
if (!$nativeRender.Contains('ObserveNativeSprite(collection, spriteId);')) { throw 'Native fixture observation not injected' }
if (!$nativeRender.Contains('native fixture missing')) { throw 'Native fixture failure hook not injected' }
$fallbackIcon = Extract-Block $score 'private SettlementIcon ResolveCollectionIconFallback('
$resolveIcon = Extract-Block $score 'private SettlementIcon ResolveCollectionIcon('
$parts = @(
    (Extract-Block $drop 'private sealed class DropInfoRow'),
    (Extract-Block $drop 'private int ComputeDropInfoSignature('),
    (Extract-Block $drop 'private SettlementIcon DropInfoIcon('),
    (Extract-Block $drop 'private void ClearDropInfoIcon('),
    (Extract-Block $drop 'private void DrawDropInfoIcon('),
    (Extract-Block $drop 'private static Rect FitDropInfoIcon('),
    (Extract-Block $score 'private sealed class SettlementIcon'),
    (Extract-Block $score 'private static void DestroySettlementTexture('),
    $nativeRender,
    $fallbackIcon,
    $resolveIcon
)
if ($resolveIcon.IndexOf('private SettlementIcon ResolveCollectionIcon(', [StringComparison]::Ordinal) -ne 0) {
    throw 'Wrong resolver extraction: ' + $resolveIcon
}
$build = [regex]::Match($drop, 'row\.pickupId = pickup\.PickupObjectId;\s+row\.collection = candidate\.sprite\.Collection;\s+row\.spriteId = candidate\.sprite\.spriteId;').Value
if (!$build) { throw 'Selected row resource assignments missing' }
foreach ($gate in @('if (!DropInfoPanelGate())', 'if (dropInfoRow == null)', 'if (height > available)')) {
    if (!$drop.Contains($gate + "`r`n            {`r`n                ClearDropInfoIcon();") -and
        !$drop.Contains($gate + "`n            {`n                ClearDropInfoIcon();")) { throw "Hidden cleanup missing: $gate" }
}
if (!(Extract-Block $score 'private void ClearSettlementIconCache(').Contains('ClearDropInfoIcon();')) { throw 'End cleanup missing' }
$stubs = [IO.File]::ReadAllText((Join-Path $scriptDirectory 'SettlementIconRenderFakes.cs.txt'))
$tests = @'
    private static int checkedCases;
    public static int Main() {
        IconTests h = new IconTests();
        h.Run();
        h.RunNativeRenderCleanup();
        Console.WriteLine("PASS selected-pair/cache/UV and native-render cleanup checks=" + checkedCases + "; Unity/native player not executed.");
        return 0;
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
        dropInfoIconResolveBudget = 1; SettlementIcon first = DropInfoIcon(row); RenderTexture firstTarget = first.renderedTexture;
        Check(first != third && lastCollection == a && lastSprite == 0 && borrowedCalls == 0, "no same-ID third image");
        selected.sprite.Collection = b; row = BuildSelected(selected); dropInfoIconResolveBudget = 1;
        SettlementIcon second = DropInfoIcon(row); RenderTexture secondTarget = second.renderedTexture;
        Check(firstTarget.destroyed && second != first && second != third && nativeCalls == 2, "collection switch releases owned target");
        Check(DropInfoIcon(row) == second && nativeCalls == 2, "cached with exhausted budget");
        DrawDropInfoIcon(row, new Rect(0, 0, 30, 30)); Check(GUI.drawn == second.texture && GUI.slots == 0 && nativeCalls == 2, "draw selected cache without another render");
        selected.sprite.spriteId = 1; row = BuildSelected(selected);
        Check(DropInfoIcon(row) == null && secondTarget.destroyed && nativeCalls == 2, "sprite switch releases before budget deferral");
        dropInfoIconResolveBudget = 1; SettlementIcon current = DropInfoIcon(row); RenderTexture currentTarget = current.renderedTexture;
        dropInfoIconResolveBudget = 1; Check(DropInfoIcon(row) == current && nativeCalls == 3, "no per-draw rendering");
        ClearDropInfoIcon(); Check(currentTarget.destroyed && dropInfoCurrentIcon == null && !dropInfoIconResolved, "hidden/end helper release");
        nativeMissing = true; selected.sprite.Collection = a; selected.sprite.spriteId = 0; row = BuildSelected(selected); dropInfoIconResolveBudget = 1;
        SettlementIcon shared = DropInfoIcon(row); Check(shared.texture == atlas && shared.renderedTexture == null, "shared atlas fallback");
        Check(Near(shared.uv.x, .2f) && Near(shared.uv.y, .1f) && Near(shared.uv.width, .4f) && Near(shared.uv.height, .2f), "asymmetric UV uses vMin");
        Check(Near(shared.aspect, 2), "aspect retained");
        def.flipped = tk2dSpriteDefinition.FlipMode.TPackerCW; ClearDropInfoIcon(); Check(!atlas.destroyed, "shared atlas not destroyed");
        dropInfoIconResolveBudget = 1; Check(DropInfoIcon(row) == null, "rotated fallback missing slot"); int calls = nativeCalls;
        dropInfoIconResolveBudget = 1; DrawDropInfoIcon(row, new Rect(0, 0, 30, 30));
        Check(nativeCalls == calls && GUI.slots == 1 && GUI.labels == 1 && dropInfoIconMissing == 1, "missing cached and drawn as slot");
        def.flipped = tk2dSpriteDefinition.FlipMode.Tk2d; Check(ResolveCollectionIconFallback(a, 0) == null, "all non-None rotations rejected");
        nativeMissing = false; SettlementIcon native = ResolveCollectionIcon(a, 0); Check(native.renderedTexture != null, "native mesh remains first priority"); DestroySettlementTexture(native);
        ClearDropInfoIcon(); Check(!atlas.destroyed && borrowedCalls == 0, "final cleanup ownership");
    }
    private void RunNativeRenderCleanup() {
        long successesBefore = settlementIconNativeRenders;
        long failuresBefore = settlementIconNativeRenderFailures;
        RenderNativeSettlementIcon(nativeCollection, 0);
        nativeCalls--;
        RenderTexture.lastCreated = null;
        Check(!nativeMissing && !settlementIconCamera.failRender, "native success precondition");
        settlementIconCamera.failRender = true;
        settlementIconCamera.targetTexture = new RenderTexture();
        nativeMissing = false;
        SettlementIcon failure = RenderNativeSettlementIcon(nativeCollection, 0);
        RenderTexture failedTarget = RenderTexture.lastCreated;
        Check(failure == null, "actual Render exception returns missing");
        Check(failedTarget != null && failedTarget.destroyed, "actual exception destroys unowned target");
        Check(settlementIconCamera.targetTexture == null, "actual exception unbinds camera target");
        Check(settlementIconNativeRenderFailures == failuresBefore + 1 && settlementIconNativeRenders == successesBefore + 1, "actual failure accounting");
        settlementIconCamera.failRender = false;
        nativeMissing = false;
        settlementIconCamera.targetTexture = new RenderTexture();
        SettlementIcon recovered = RenderNativeSettlementIcon(nativeCollection, 0);
        Check(recovered != null && recovered.renderedTexture == RenderTexture.lastCreated, "success after failure returns actual target");
        Check(!recovered.renderedTexture.destroyed, "success preserves ownership transfer");
        Check(settlementIconCamera.targetTexture == null && settlementIconNativeRenders == successesBefore + 2, "success unbinds and counts render");
        DestroySettlementTexture(recovered);
        Check(recovered.renderedTexture == null, "returned target follows existing cache cleanup");
    }
}
'@
$source = $stubs + ($parts -join "`n") + "`nprivate DropInfoRow BuildSelected(PickupHighlightCandidate candidate) { PickupObject pickup = candidate.pickup; DropInfoRow row = new DropInfoRow(); $build row.name = `"selected`"; return row; }`n" + $tests
$expectedMethods = @('private sealed class SettlementIcon', 'private SettlementIcon RenderNativeSettlementIcon', 'private SettlementIcon ResolveCollectionIconFallback', 'private SettlementIcon ResolveCollectionIcon(')
foreach ($method in $expectedMethods) { if (!$source.Contains($method)) { throw "Generated source lacks " + $method } }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$cs = Join-Path $OutputDirectory 'DropInfoIconTests.cs'
$exe = Join-Path $OutputDirectory 'DropInfoIconTests.exe'
[IO.File]::WriteAllText($cs, $source, [Text.UTF8Encoding]::new($false))
& $Compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" $cs
if ($LASTEXITCODE -ne 0) { throw 'C#5 stub compilation failed' }
& $exe
$testExit = $LASTEXITCODE
foreach ($generatedFile in @($cs, $exe)) {
    if (Test-Path -LiteralPath $generatedFile) {
        $item = Get-Item -LiteralPath $generatedFile -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated file reparse point' }
        Remove-Item -LiteralPath $item.FullName
    }
}
if ($testExit -ne 0) { throw 'DropInfo icon behavior check failed' }
