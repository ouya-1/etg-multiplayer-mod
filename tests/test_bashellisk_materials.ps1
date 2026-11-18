param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$Out = '',
    [string]$GameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon',
    [switch]$SkipMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Resolve-Path -LiteralPath $Root).Path
$candidateCommit = & git -C $project rev-parse HEAD
$out = if ([string]::IsNullOrWhiteSpace($Out)) {
    Join-Path $project ('build\bashellisk-materials-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
} elseif ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $project $Out }
$out = [System.IO.Path]::GetFullPath($out)
$outParent = Split-Path -Parent $out
if ($null -eq (Get-Item -LiteralPath $outParent -ErrorAction SilentlyContinue)) {
    New-Item -ItemType Directory -Path $outParent | Out-Null
}
New-Item -ItemType Directory -Path $out | Out-Null
$inputs = foreach ($path in @('src\EtgMultiplayerBashelliskDeathMaterials.cs',
    'tests\BashelliskDeathMaterialsTests.cs','tests\test_bashellisk_materials.ps1',
    'src\EtgMultiplayerBashelliskDeathWire.cs','src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs',
    'tests\BashelliskDeathMaterialWireTests.cs','tests\BashelliskDeathMaterialCatalogTests.cs',
    'tests\BashelliskDeathMaterialStubs.cs')) {
    $source = Join-Path $project $path
    $snapshot = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{ source=$source; snapshot=$snapshot }
}
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
$frameworkReferences = @('mscorlib.dll','System.dll','System.Core.dll') |
    ForEach-Object { '-r:' + (Join-Path $framework $_) }
function Invoke-Case([string]$Name, [string]$Source, [string]$Wire = $inputs[3].snapshot) {
    $exe = Join-Path $out ($Name + '.exe')
    $compile = (& $compiler -noconfig -codepage:65001 -nologo -langversion:5 "-out:$exe" `
        @frameworkReferences $Source $inputs[1].snapshot $Wire `
        @($inputs[4..9].snapshot) 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $out ($Name + '-compile.log')) -Encoding utf8
    if ($code -ne 0) { throw "Case compilation failed: $Name`n$compile" }
    $text = (& $exe 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $out ($Name + '.log')) -Encoding utf8
    $summary = [regex]::Matches($text, '(?m)^Bashellisk materials: (\d+) checks, (\d+) failures\.\s*$')
    if ($summary.Count -ne 1 -or $text -cmatch '(?m)^UNEXPECTED ') { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$summary[0].Groups[1].Value;
        failures=[int]$summary[0].Groups[2].Value; text=$text }
}
$baseline = Invoke-Case baseline $inputs[0].snapshot
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) {
    throw "Baseline failed: $($baseline.text)"
}
$baseline.text | Write-Host
$managed = Join-Path $GameDirectory 'EtG_Data\Managed'
$api = foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll')) {
    Join-Path $managed $name
}
& $compiler -noconfig -nologo -nostdlib+ -langversion:5 -target:library "-out:$(Join-Path $out 'real-api.dll')" `
    @($api | ForEach-Object { '-r:' + $_ }) $inputs[0].snapshot @($inputs[3..6].snapshot) 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-api.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Real engine API compile failed' }
$mutations = @(
    @('main-texture','source.mainTexture != main','false','reject source 2'),
    @('palette-texture','source.GetTexture("_PaletteTex") != palette','false','reject source 3'),
    @('same-name-shader','Array.IndexOf(shaders, source.shader)','source.shader.name == shaders[0].name ? 0 : Array.IndexOf(shaders, source.shader)','reject source 1'),
    @('unknown-keyword','if (index < 0 || (keywords & (1 << index)) != 0) return false;','if (index < 0) continue; if ((keywords & (1 << index)) != 0) return false;','reject source 4'),
    @('duplicate-keyword','(keywords & (1 << index)) != 0','false','reject source 5'),
    @('capture-atomic','if (!Valid(scratch)) return false;','if (!Valid(scratch)) { Copy(scratch, destination); return false; }','atomic capture failure'),
    @('capture-valid','if (!Valid(scratch)) return false;','','reject source 8'),
    @('authored-copy','owned = new Material(authored);','owned = authored;','owned material'),
    @('shader-switch','if (owned.shader != shaders[state.Kind]) owned.shader = shaders[state.Kind];','','outline parameters 1'),
    @('main-scale','owned.SetTextureScale("_MainTex", state.MainScale);','','main UV'),
    @('main-offset','owned.SetTextureOffset("_MainTex", state.MainOffset);','','main UV'),
    @('palette-scale','owned.SetTextureScale("_PaletteTex", state.PaletteScale);','','palette UV'),
    @('palette-offset','owned.SetTextureOffset("_PaletteTex", state.PaletteOffset);','','palette UV'),
    @('atlas','if (state.Kind == SingleOutline) owned.SetVector("_AtlasData", state.Atlas);','','single pass parameters'),
    @('float-upload','owned.SetFloat(FloatNames[state.Kind][i], state.Floats[i]);','owned.SetFloat(FloatNames[state.Kind][i], 0);','float 1'),
    @('color-upload','owned.SetColor(ColorNames[i], state.Colors[i]);','owned.SetColor(ColorNames[i], new Color());','HDR hit color'),
    @('queue-upload','owned.renderQueue = state.Queue;','','queue'),
    @('keyword-reset','owned.shaderKeywords = keywords;','','complete keyword replacement'),
    @('keyword-cache','if (appliedKeywords != state.Keywords || appliedKind != state.Kind)','if (true)','reuse unchanged keywords'),
    @('apply-valid','|| !Valid(state)','|| false','reject state 4'),
    @('binding-shader','&& authored.shader == (vfxSchema ? shaders[VfxCutout] : shaders[0])','&& true','invalidated binding 0'),
    @('binding-texture','&& authored.mainTexture == main','&& true','invalidated binding 1'),
    @('binding-palette','&& authored.GetTexture("_PaletteTex") == palette','&& true','invalidated binding 2'),
    @('binding-dead-shader','&& shaders[1] != null','&& true','invalidated binding 4'),
    @('binding-dead-palette','&& (!paletteRequired || palette != null)','&& true','invalidated binding 6'),
    @('queue-lower','state.Queue < -1','false','reject source 13'),
    @('queue-upper','state.Queue > 5000','false','reject source 12'),
    @('keyword-pair','if ((state.Keywords & (3 << i)) == (3 << i)) return false;','','reject source 6'),
    @('keyword-kind','if ((state.Keywords & ~allowed) != 0) return false;','','reject source 7'),
    @('palette-padding','if (state.Kind != Lit && (state.PaletteScale.x != 0','if (false && (state.PaletteScale.x != 0','reject state 11'),
    @('atlas-padding','if (state.Kind != SingleOutline &&','if (false &&','reject state 3'),
    @('float-padding','(i >= FloatNames[state.Kind].Length && state.Floats[i] != 0)','false','reject state 8'),
    @('color-padding','if (state.Kind != Lit && i > 0 &&','if (false &&','reject state 9'),
    @('finite-nan','!float.IsNaN(value) &&','true &&','reject source 9'),
    @('finite-infinity','!float.IsInfinity(value)','true','reject source 8'),
    @('dispose','if (owned != null) UnityEngine.Object.Destroy(owned);','','dispose owned'),
    @('exception-dispose','catch { Dispose(); throw; }','catch { throw; }','upload exception cleanup'),
    @('disposed-closed','if (disposed ||','if (false ||','disposed closed'),
    @('sprite-source-identity','sprite.Collection == source','true','binding source rejected 0'),
    @('sprite-platform-identity','source.inst != collection','false','binding invalidated 0'),
    @('sprite-authored-entry','collection.materials[materialId] != authored','false','binding invalidated 1'),
    @('sprite-instance-entry','collection.materialInsts[materialId] != instance','false','binding invalidated 2'),
    @('sprite-definition-authored','definition.material == authored','true','binding invalidated 3'),
    @('sprite-definition-instance','definition.materialInst == instance','true','binding invalidated 4'),
    @('sprite-definition-index','definition.materialId == materialId','true','binding invalidated 5'),
    @('sprite-definition-null','definition != null &&','true &&','binding invalidated 6'),
    @('sprite-id-negative','|| spriteId < 0','|| false','binding invalidated 8'),
    @('sprite-id-upper','spriteId >= collection.spriteDefinitions.Length','false','binding invalidated 9'),
    @('sprite-authored-length','collection.materials.Length != tableLength','false','binding invalidated 12'),
    @('sprite-instance-length','collection.materialInsts.Length != tableLength','false','binding invalidated 13'),
    @('sprite-dead-source','if (source == null || collection == null || source.inst != collection','if (false || collection == null || source.inst != collection','binding invalidated 14'),
    @('sprite-dead-platform','if (source == null || collection == null || source.inst != collection','if (source == null || false || source.inst != collection','binding invalidated 15'),
    @('sprite-dead-authored','|| authored == null || instance == null','|| false || instance == null','binding invalidated 16'),
    @('sprite-collider','&& !(definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D','&& !(false && definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D','binding invalidated 18'),
    @('sprite-selected-table','authored = collection.materials[materialId]; instance = collection.materialInsts[materialId];','authored = collection.materials[0]; instance = collection.materialInsts[0];','binding exact table 1'),
    @('sprite-platform-texture','material = new BashelliskDeathMaterials(instance,','material = new BashelliskDeathMaterials(authored,','binding platform atlas 0'),
    @('sprite-capture-definition','&& DefinitionValid(sprite.spriteId)','&& true','binding invalidated 5'),
    @('sprite-apply-definition','&& DefinitionValid(spriteId)','&& true','binding wrong definition index 0'),
    @('sprite-table-cap','collection.materials.Length > ushort.MaxValue + 1','false','binding oversized table'),
    @('sprite-material-id','public int MaterialId { get { return materialId; } }','public int MaterialId { get { return 0; } }','binding identity 1'),
    @('sprite-dispose-material','material.Dispose(); disposed = true;','disposed = true;','binding dispose owned only 0'),
    @('bridge-layer','layer < 0 || layer > 31','false','material bridge layer -256'),
    @('bridge-final-valid','return BashelliskDeathWire.ValidMaterial(result) ? result : null;','return result;','material bridge order -32769'),
    @('bridge-main-scale','v[0] = state.MainScale.x;','v[0] = 0;','material values 0'),
    @('bridge-main-offset','v[2] = state.MainOffset.x;','v[2] = 0;','material values 0'),
    @('bridge-palette-scale','v[4] = state.PaletteScale.x;','v[4] = 0;','material values 0'),
    @('bridge-palette-offset','v[6] = state.PaletteOffset.x;','v[6] = 0;','material values 0'),
    @('bridge-atlas','v[8] = state.Atlas.x;','v[8] = 0;','material values 1'),
    @('bridge-floats','Array.Copy(state.Floats, 0, v, 12, FloatCount);','','material values 0'),
    @('bridge-colors','v[22 + i * 4] = c.r;','v[22 + i * 4] = 0;','material values 0'),
    @('bridge-from-valid','destination == null || !BashelliskDeathWire.ValidMaterial(source)','destination == null || source == null','material atomic nonfinite 0'),
    @('bridge-from-main','new Vector2(v[0], v[1])','new Vector2(v[1], v[0])','material values 0'),
    @('bridge-from-palette','new Vector2(v[4], v[5])','new Vector2(v[5], v[4])','material values 0'),
    @('bridge-from-atlas','new Vector4(v[8], v[9], v[10], v[11])','new Vector4(v[11], v[10], v[9], v[8])','material values 1'),
    @('bridge-from-floats','Array.Copy(v, 12, destination.Floats, 0, FloatCount);','','material values 0'),
    @('bridge-from-colors','new Color(v[22 + i * 4], v[23 + i * 4], v[24 + i * 4], v[25 + i * 4])','new Color()','material values 0'),
    @('catalog-reference-collision','if (!object.ReferenceEquals(prior.Source, source))','if (false)','catalog same key distinct references'),
    @('catalog-collection-cap','if (entries.Count >= MaxCollections)','if (false)','catalog collection overflow'),
    @('catalog-binding-cap','platform.materials.Length > MaxBindings - count','false','catalog binding overflow'),
    @('catalog-cumulative-cap','count += entry.Bindings.Length;','count = 0;','catalog cumulative binding overflow'),
    @('catalog-authored-snapshot','Authored = (Material[])platform.materials.Clone()','Authored = platform.materials','catalog drift invalid 1'),
    @('catalog-instance-snapshot','Instances = (Material[])platform.materialInsts.Clone()','Instances = platform.materialInsts','catalog drift invalid 2'),
    @('catalog-all-table-slots','i < entry.Authored.Length;','i < 1;','catalog drift invalid 1'),
    @('catalog-authored-slot','entry.Platform.materials[i] != entry.Authored[i]','false','catalog drift invalid 1'),
    @('catalog-instance-slot','entry.Platform.materialInsts[i] != entry.Instances[i]','false','catalog drift invalid 2'),
    @('catalog-definition-preflight','entry.Bindings[materialId].IsValid(spriteId)','true','catalog drift invalid 5'),
    @('catalog-key-output','key = entry.Key; materialId =','key = 1; materialId =','catalog capture 0'),
    @('catalog-slot-output','materialId = (ushort)definition.materialId;','materialId = 0;','catalog capture 0'),
    @('catalog-part-ownership','return new SpriteBinding(entries[key].Source, materialId, singleOutline, cutoutOutline);','return entries[key].Bindings[materialId];','catalog independent view bindings 0'),
    @('catalog-vacant-authored','object.ReferenceEquals(entry.Authored[i], null)','true','catalog sparse malformed 2'),
    @('catalog-vacant-instance','object.ReferenceEquals(instance, null)','true','catalog sparse malformed 3'),
    @('catalog-vacant-destroyed-authored','object.ReferenceEquals(entry.Authored[i], null)','entry.Authored[i] == null','catalog sparse malformed 5'),
    @('catalog-vacant-destroyed-instance','object.ReferenceEquals(instance, null)','instance == null','catalog sparse malformed 6'),
    @('catalog-vacant-referenced','&& SlotUnused(platform, i)','&& true','catalog sparse malformed 0'),
    @('catalog-vacant-unknown-definitions','if (platform.spriteDefinitions == null) return false;','if (platform.spriteDefinitions == null) return true;','catalog sparse malformed 4'),
    @('catalog-vacant-authored-drift','!object.ReferenceEquals(entry.Platform.materials[i], null)','false','catalog sparse drift invalid 0'),
    @('catalog-vacant-instance-drift','!object.ReferenceEquals(entry.Platform.materialInsts[i], null)','false','catalog sparse drift invalid 1'),
    @('catalog-vacant-authored-destroyed-drift','!object.ReferenceEquals(entry.Platform.materials[i], null)','entry.Platform.materials[i] != null','catalog sparse drift invalid 4'),
    @('catalog-vacant-instance-destroyed-drift','!object.ReferenceEquals(entry.Platform.materialInsts[i], null)','entry.Platform.materialInsts[i] != null','catalog sparse drift invalid 5'),
    @('catalog-vacant-selected','|| entry.Vacant[definition.materialId]','|| false','catalog sparse newly selected hole rejected'),
    @('catalog-vacant-positive','entry.Vacant[i] = true;','entry.Vacant[i] = false;','catalog sparse descriptor')
)
$results = @()
if (!$SkipMutations) {
$text = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$results = foreach ($mutation in $mutations) {
    if (!$text.Contains($mutation[1])) { throw "Mutation pattern absent: $($mutation[0])" }
    $path = Join-Path $out ($mutation[0] + '.cs')
    $text.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $path -Encoding utf8
    $result = Invoke-Case $mutation[0] $path
    if ($result.exit -ne 1 -or $result.checks -ne $baseline.checks -or $result.failures -lt 1 `
        -or !$result.text.Contains('FAIL ' + $mutation[3])) {
        throw "Mutation not caught completely: $($mutation[0])`n$($result.text)"
    }
    $result | Select-Object name,exit,checks,failures
}
$wireMutations = @(
    @('wire-kind','kind > 4','false','material bad header 0'),
    @('wire-layer','layer > 31','false','material bad header 1'),
    @('wire-sort-low','order < short.MinValue','false','material bad header 2'),
    @('wire-sort-high','order > short.MaxValue','false','material bad header 3'),
    @('wire-queue-low','queue < -1','false','material bad header 4'),
    @('wire-queue-high','queue > 5000','false','material bad header 5'),
    @('wire-keywords','(keywords & ~allowed) != 0','false','material bad header 8'),
    @('wire-keyword-pair','if ((keywords & (3 << i)) == (3 << i)) return false;','if (false) return false;','material bad header 7'),
    @('wire-nan','float.IsNaN(value) || float.IsInfinity(value)','float.IsInfinity(value)','material nonfinite 0'),
    @('wire-infinity','float.IsNaN(value) || float.IsInfinity(value)','float.IsNaN(value)','material nonfinite 0'),
    @('wire-palette-padding','index >= 4 && index < 8 && kind != 0','false','material padding 1 4'),
    @('wire-atlas-padding','index >= 8 && index < 12 && kind != 1','false','material padding 0 8'),
    @('wire-float-padding','index >= 12 && index < 22 && index - 12 >= (kind == 0 ? 10 : kind == 1 ? 4 : kind == 4 ? 4 : 2)','false','material padding 1 16'),
    @('wire-color-padding','index >= 26 && kind != 0','false','material padding 1 26'),
    @('wire-write-valid','!MaterialRange(data, offset) || !ValidMaterial(state)','!MaterialRange(data, offset) || state == null','material atomic nonfinite 0'),
    @('wire-read-valid','if (!ValidMaterial(data, offset)) return false;','if (!MaterialRange(data, offset)) return false;','material reserved 19'),
    @('wire-ignore-tilt','data[offset + 18] > 1','false','material bad header 9'),
    @('wire-reserved','for (int i = 19; i < 24; i++) if (data[offset + i] != 0) return false;','','material reserved 19'),
    @('wire-clear-reserved','Array.Clear(data, offset + 19, 5);','','material reserved cleared 0'),
    @('wire-write-id','Material16(data, offset, state.MaterialId);','Material16(data, offset, 0);','material headers 0'),
    @('wire-write-layer','data[offset + 3] = state.Layer;','data[offset + 3] = 0;','material headers 0'),
    @('wire-write-sort-layer','unchecked((uint)state.SortingLayer)','0','material headers 0'),
    @('wire-write-sort-order','unchecked((uint)state.SortingOrder)','0','material headers 0'),
    @('wire-write-queue','unchecked((uint)state.Queue)','0','material headers 0'),
    @('wire-write-keywords','Material16(data, offset + 16, state.Keywords);','Material16(data, offset + 16, 0);','material headers 0'),
    @('wire-write-tilt','state.IgnoreTilt ? (byte)1 : (byte)0','(byte)0','material headers 0'),
    @('wire-write-values','MaterialFloat(data, offset + 24 + i * 4, state.Values[i]);','MaterialFloat(data, offset + 24 + i * 4, 0);','material values 0'),
    @('wire-read-id','MaterialId = Material16(data, offset)','MaterialId = 0','material headers 0'),
    @('wire-read-kind','Kind = data[offset + 2]','Kind = 0','material headers 1'),
    @('wire-read-layer','Layer = data[offset + 3]','Layer = 0','material headers 0'),
    @('wire-read-sort-layer','SortingLayer = unchecked((int)Material32(data, offset + 4))','SortingLayer = 0','material headers 0'),
    @('wire-read-sort-order','SortingOrder = unchecked((int)Material32(data, offset + 8))','SortingOrder = 0','material headers 0'),
    @('wire-read-queue','Queue = unchecked((int)Material32(data, offset + 12))','Queue = 0','material headers 0'),
    @('wire-read-keywords','Keywords = Material16(data, offset + 16)','Keywords = 0','material headers 0'),
    @('wire-read-tilt','IgnoreTilt = data[offset + 18] != 0','IgnoreTilt = false','material headers 0'),
    @('wire-read-values','state.Values[i] = MaterialFloat(data, offset + 24 + i * 4);','state.Values[i] = 0;','material values 0'),
    @('frame-conflicting-bytes','if (previous[i] != packet[i]) return RejectPending();','if (false) return RejectPending();','frame conflict no hybrid 0'),
    @('frame-conflict-barrier','if (rejected) return null;','if (rejected) { rejected = false; chunks = new byte[packet[15]][]; }','frame conflict cannot reopen complete retry 0'),
    @('frame-conflict-newer-reset','rejected = false;','rejected = rejected;','frame conflict newer recovers 0'),
    @('frame-header-conflict','chunks.Length != packet[15])','chunks.Length != packet[15]) return null; if (false)','frame header conflict quarantined 0'),
    @('frame-identical-retransmit','if (previous.Length != packet.Length) return RejectPending();','return RejectPending();','frame identical duplicate completes 0')
)
$wire = Get-Content -LiteralPath $inputs[3].snapshot -Raw
$results += foreach ($mutation in $wireMutations) {
    if (!$wire.Contains($mutation[1])) { throw "Wire mutation pattern absent: $($mutation[0])" }
    $path = Join-Path $out ($mutation[0] + '.cs')
    $wire.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $path -Encoding utf8
    $result = Invoke-Case $mutation[0] $inputs[0].snapshot $path
    if ($result.exit -ne 1 -or $result.checks -ne $baseline.checks -or $result.failures -lt 1 `
        -or !$result.text.Contains('FAIL ' + $mutation[3])) {
        throw "Mutation not caught completely: $($mutation[0])`n$($result.text)"
    }
    $result | Select-Object name,exit,checks,failures
}
}
[pscustomobject]@{ result='PASS'; checks=$baseline.checks; mutants=@($results); realApiCompile=$true;
    candidateCommit=$candidateCommit; sourceFiles=@($inputs.source); nativeUnityExecution=$false;
    productBuilt=$false; formalPluginDeployed=$false } |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
"PASS $($baseline.checks) checks / $($results.Count) mutants"
"EVIDENCE $out"
