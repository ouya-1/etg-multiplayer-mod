param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$ScoreboardRevision,
    [ValidateSet('None', 'InstantiateSource', 'SharedFallback', 'UntrackedFallback', 'MissingRetirement')]
    [string]$Mutation = 'None',
    [string]$Compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe')
$ErrorActionPreference = 'Stop'
$drop = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoPanel.cs') -Raw
$score = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerScoreboard.cs') -Raw
if ($ScoreboardRevision) {
    $score = (git -C $SourceRoot show "${ScoreboardRevision}:src/EtgMultiplayerScoreboard.cs") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read scoreboard revision' }
}
# Only the named small methods/classes below are extracted; no game assemblies or native execution.
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$outputAncestor = [IO.DirectoryInfo]::new($OutputDirectory)
while ($null -ne $outputAncestor) {
    if ($outputAncestor.Exists -and ($outputAncestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output ancestor is a reparse point'
    }
    $outputAncestor = $outputAncestor.Parent
}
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
    Replace('NormalizeSettlementIconMaterial(renderer);', 'ObserveNativeSprite(collection, spriteId); NormalizeSettlementIconMaterial(renderer);').
    Replace('Bounds untrimmed = sprite.GetUntrimmedBounds();', 'if (nativeMissing) throw new Exception("native fixture missing"); Bounds untrimmed = sprite.GetUntrimmedBounds();')
if (!$nativeRender.Contains('ObserveNativeSprite(collection, spriteId);')) { throw 'Native fixture observation not injected' }
if (!$nativeRender.Contains('native fixture missing')) { throw 'Native fixture failure hook not injected' }
$normalizeMaterial = Extract-Block $score 'private void NormalizeSettlementIconMaterial('
$mutationBefore = $normalizeMaterial
switch ($Mutation) {
    'InstantiateSource' { $normalizeMaterial = $normalizeMaterial.Replace('Material source = renderer.sharedMaterial;', 'Material source = renderer.material;') }
    'SharedFallback' { $normalizeMaterial = $normalizeMaterial.Replace('source = renderer.material;', 'source = renderer.sharedMaterial;') }
    'UntrackedFallback' { $normalizeMaterial = $normalizeMaterial.Replace('settlementIconDisplayMaterial = source;', '') }
    'MissingRetirement' { $normalizeMaterial = $normalizeMaterial.Replace('UnityEngine.Object.Destroy(settlementIconDisplayMaterial);', 'settlementIconDisplayMaterial = null;') }
}
if ($Mutation -ne 'None' -and $normalizeMaterial -eq $mutationBefore) { throw 'Material mutation did not change source' }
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
    (Extract-Block $score 'private void ClearSettlementIconCache('),
    $normalizeMaterial,
    $nativeRender,
    $fallbackIcon,
    $resolveIcon
)
if ($resolveIcon.IndexOf('private SettlementIcon ResolveCollectionIcon(', [StringComparison]::Ordinal) -ne 0) {
    throw 'Wrong resolver extraction: ' + $resolveIcon
}
$build = [regex]::Match($drop, 'row\.pickupId = pickup\.PickupObjectId;\s+(?:row\.pickup = pickup;\s+)?row\.collection = candidate\.sprite\.Collection;\s+row\.spriteId = candidate\.sprite\.spriteId;').Value
if (!$build) { throw 'Selected row resource assignments missing' }
foreach ($gate in @('if (!DropInfoPanelGate())', 'if (dropInfoRow == null)')) {
    if (!$drop.Contains($gate + "`r`n            {`r`n                ClearDropInfoIcon();") -and
        !$drop.Contains($gate + "`n            {`n                ClearDropInfoIcon();")) { throw "Hidden cleanup missing: $gate" }
}
if (!(Extract-Block $score 'private void ClearSettlementIconCache(').Contains('ClearDropInfoIcon();')) { throw 'End cleanup missing' }
$stubs = [IO.File]::ReadAllText((Join-Path $scriptDirectory 'SettlementIconRenderFakes.cs.txt'))
$tests = @'
    private static int checkedCases;
    public static int Main() {
        try {
            new IconTests().RunMaterialOwnership();
            IconTests h = new IconTests();
            h.Run();
            h.RunNativeRenderCleanup();
            h.ClearSettlementIconCache();
            Console.WriteLine("PASS selected-pair/cache/UV, material ownership and native-render cleanup checks=" + checkedCases + "; Unity/native player not executed.");
            return 0;
        }
        catch (Exception error) {
            Console.WriteLine("FAIL checks=" + checkedCases + " " + error.Message);
            return 1;
        }
    }
    private void RunMaterialOwnership() {
        int materialStart = Material.created.Count;
        Material firstAsset = new Material { sharedAsset = true, mainTexture = new Texture(), color = Color.black };
        Material secondAsset = new Material { sharedAsset = true, mainTexture = new Texture(), color = Color.black };
        firstAsset.colors["_Color"] = Color.black;
        firstAsset.colors["_TintColor"] = Color.black;
        firstAsset.colors["_EmissionColor"] = Color.white;
        firstAsset.colors["_EmissiveColor"] = Color.white;
        firstAsset.floats["_Saturation"] = 0f;
        firstAsset.floats["_Desaturation"] = 1f;
        firstAsset.floats["_EmissivePower"] = 8f;
        tk2dSpriteCollectionData materialCollection = new tk2dSpriteCollectionData {
            spriteDefinitions = new[] {
                new tk2dSpriteDefinition { material = firstAsset },
                new tk2dSpriteDefinition { materialInst = secondAsset, material = firstAsset }
            }
        };
        MeshRenderer renderer = settlementIconStage.GetComponent<MeshRenderer>();
        Shader.available = true;
        SettlementIcon firstIcon = RenderNativeSettlementIcon(materialCollection, 0);
        Material firstClean = renderer.sharedMaterial;
        Check(firstIcon != null && firstClean != firstAsset, "clean render owns display material");
        Check(renderer.materialReads == 0 && renderer.materialClones == 0, "clean render never instantiates source");
        Check(firstClean == settlementIconDisplayMaterial && firstClean.mainTexture == firstAsset.mainTexture,
            "clean material tracks actual atlas");
        Check(firstClean.color.Equals(Color.white) && firstAsset.color.Equals(Color.black), "clean tint leaves shared asset unchanged");
        SettlementIcon secondIcon = RenderNativeSettlementIcon(materialCollection, 1);
        Material secondClean = renderer.sharedMaterial;
        Check(secondIcon != null && firstClean.destroyed && !secondClean.destroyed, "sprite change retires prior clean material");
        Check(secondClean.mainTexture == secondAsset.mainTexture && secondClean == settlementIconDisplayMaterial,
            "sprite change uses materialInst atlas");
        Check(renderer.materialReads == 0 && Material.created.Count == materialStart + 4, "two clean renders allocate only two displays");
        NormalizeSettlementIconMaterial(renderer);
        Material repeatedClean = renderer.sharedMaterial;
        Check(secondClean.destroyed && repeatedClean.mainTexture == secondAsset.mainTexture, "repeat clean normalization retains atlas");

        Shader.available = false;
        SettlementIcon fallbackIcon = RenderNativeSettlementIcon(materialCollection, 0);
        Material fallback = renderer.sharedMaterial;
        Check(fallbackIcon != null && fallback != firstAsset && !fallback.sharedAsset, "fallback modifies owned clone");
        Check(renderer.materialClones == 1 && repeatedClean.destroyed, "fallback retires previous clean material");
        Check(fallback == settlementIconDisplayMaterial, "fallback registered for existing cache cleanup");
        Check(fallback.colors["_Color"].Equals(Color.white) && fallback.colors["_TintColor"].Equals(Color.white), "fallback removes tint");
        Check(fallback.colors["_EmissionColor"].Equals(Color.black) && fallback.colors["_EmissiveColor"].Equals(Color.black), "fallback removes emission color");
        Check(Near(fallback.floats["_Saturation"], 1f) && Near(fallback.floats["_Desaturation"], 0f)
            && Near(fallback.floats["_EmissivePower"], 0f), "fallback removes saturation and emission overrides");
        Check(firstAsset.colors["_Color"].Equals(Color.black) && firstAsset.colors["_TintColor"].Equals(Color.black)
            && firstAsset.colors["_EmissionColor"].Equals(Color.white) && firstAsset.colors["_EmissiveColor"].Equals(Color.white), "fallback leaves shared colors unchanged");
        Check(Near(firstAsset.floats["_Saturation"], 0f) && Near(firstAsset.floats["_Desaturation"], 1f)
            && Near(firstAsset.floats["_EmissivePower"], 8f), "fallback leaves shared floats unchanged");
        NormalizeSettlementIconMaterial(renderer);
        Check(renderer.sharedMaterial == fallback && !fallback.destroyed && renderer.materialClones == 1,
            "repeat fallback retains current owned material");
        SettlementIcon nextFallbackIcon = RenderNativeSettlementIcon(materialCollection, 1);
        Material nextFallback = renderer.sharedMaterial;
        Check(nextFallbackIcon != null && fallback.destroyed && nextFallback == settlementIconDisplayMaterial,
            "fallback sprite change retires and tracks clone");
        Check(nextFallback.mainTexture == secondAsset.mainTexture && renderer.materialClones == 2,
            "fallback sprite change uses next atlas");
        Shader.available = true;
        NormalizeSettlementIconMaterial(renderer);
        Check(nextFallback.destroyed && renderer.sharedMaterial == settlementIconDisplayMaterial,
            "clean shader recovery retires fallback");
        Check(renderer.sharedMaterial.mainTexture == secondAsset.mainTexture && !renderer.sharedMaterial.destroyed,
            "clean shader recovery retains atlas");
        Shader.available = false;
        SettlementIcon lastIcon = RenderNativeSettlementIcon(materialCollection, 0);
        Material lastFallback = renderer.sharedMaterial;
        settlementIcons.Add(1, firstIcon);
        settlementRuntimeWeaponIcons.Add(2, secondIcon);
        DestroySettlementTexture(fallbackIcon);
        DestroySettlementTexture(nextFallbackIcon);
        DestroySettlementTexture(lastIcon);
        ClearSettlementIconCache();
        Check(lastFallback.destroyed && settlementIconDisplayMaterial == null, "cache cleanup destroys final fallback");
        Check(firstIcon.renderedTexture == null && secondIcon.renderedTexture == null
            && settlementIconStage == null && settlementIconCamera == null, "existing cache cleanup still releases icons and stage");
        foreach (Material material in Material.created.GetRange(materialStart, Material.created.Count - materialStart))
            Check(material.sharedAsset ? !material.destroyed : material.destroyed, "all owned materials retired and shared assets preserved");
        Check(!firstAsset.mainTexture.destroyed && !secondAsset.mainTexture.destroyed, "material cleanup preserves shared atlas textures");
        Shader.available = true;
    }
    private void Run() {
        Texture atlas = new Texture();
        tk2dSpriteDefinition def = new tk2dSpriteDefinition { material = new Material { mainTexture = atlas, sharedAsset = true },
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
& $Compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" $cs 2>&1 |
    Tee-Object -FilePath (Join-Path $OutputDirectory 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'C#5 stub compilation failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $OutputDirectory 'test.log')
$testExit = $LASTEXITCODE
[ordered]@{ sourceRoot = $SourceRoot; scoreboardRevision = $ScoreboardRevision; mutation = $Mutation;
    compileExit = 0; testExit = $testExit; nativeUnityExecution = $false } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
foreach ($generatedFile in @($cs, $exe)) {
    if (Test-Path -LiteralPath $generatedFile) {
        $item = Get-Item -LiteralPath $generatedFile -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated file reparse point' }
        Remove-Item -LiteralPath $item.FullName
    }
}
if ($testExit -ne 0) { throw 'DropInfo icon behavior check failed' }
