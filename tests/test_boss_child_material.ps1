$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-child-material-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerBossChildren.cs'
$body = [IO.File]::ReadAllText($source)
if (-not $body.Contains('(source == actor.sprite && crackMap == null)')) {
    throw 'Dragun body must participate in the material mirror'
}
$applyIndex = $body.IndexOf('ApplyBossChildMaterial(part, crackTexture, packet, at);', [StringComparison]::Ordinal)
$spriteIndex = $body.IndexOf('sprite.SetSprite(children.collections[', [StringComparison]::Ordinal)
if ($applyIndex -lt 0 -or $spriteIndex -lt $applyIndex) {
    throw 'Material ownership must precede SetSprite on the mirrored body'
}
if (-not $body.Contains('UnityEngine.Object.Destroy(part.material)')) {
    throw 'Owned boss material must be reclaimed'
}
# #623: IsPerpendicular rebuilds through ForceBuild -> UpdateMaterial, which replaces the material
# with the shared materialInst when the copied sprite keeps OverrideMaterialMode.NONE.
$overrideIndex = $body.IndexOf('ApplyBossChildOverrideColor(part, packet, overrideAt);', [StringComparison]::Ordinal)
$perpendicularIndex = $body.IndexOf('part.mesh.Apply(sprite, perpendicular);', [StringComparison]::Ordinal)
if ($overrideIndex -lt 0 -or $perpendicularIndex -lt 0 -or $overrideIndex -lt $perpendicularIndex) {
    throw 'Override color must be applied after the last tk2d material rebuild in the tick'
}
Write-Output 'BOSS_CHILD_MATERIAL_SOURCE_CONTRACTS PASS checks=4'
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using EtgMultiplayer;')
$pieces.Add('namespace UnityEngine { public static class Object { public static void Destroy(object value) { } } }')
$pieces.Add('public partial class EtgMultiplayerPlugin {')
$sample = [regex]::Match($body, '(?ms)^        private struct BossChildSample\s*\{.*?^        \}')
if (-not $sample.Success) { throw 'Missing product child sample' }
$pieces.Add($sample.Value)
foreach ($name in @('AddBossCrackTexture', 'SampleBossChildMaterial', 'SampleBossChildOverrideColor',
    'SameBossChildColor', 'WriteBossChildColor', 'WriteBossChildMaterial',
    'ResolveBossChildMaterial', 'ApplyBossChildMaterial', 'ApplyBossChildOverrideColor')) {
    $matches = [regex]::Matches($body, '(?ms)^        private static [^{;]+\b' + $name + '\([^;{]*\)\s*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$start = $body.IndexOf('sprite.HeightOffGround = BitConverter.ToSingle(packet, at + 36);', [StringComparison]::Ordinal)
$end = $body.IndexOf('at = next;', $overrideIndex, [StringComparison]::Ordinal)
$pieces.Add('private static void ApplyEnemyFlashToBossChild(int id, object actor, BossChildView part) { }')
$pieces.Add('private static void ApplyMaterialDepthTail(BossChildView part, byte[] packet, int at, int overrideAt, Position position) { var sprite = part.sprite; var entry = new System.Collections.Generic.KeyValuePair<int, int>(); object actor = null;' + $body.Substring($start, $end - $start) + '}')
$pieces.Add('}')
$extracted = Join-Path $run 'BossChildMaterialMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'BossChildMaterialTests.cs'
$dependencies = @('src\EtgMultiplayerReplaySpriteMesh.cs','src\EtgMultiplayerBossChildrenWire.cs', 'src\EtgMultiplayerProjectileWire.cs', 'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs') | ForEach-Object { Join-Path $project $_ }
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'BossChildMaterialTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture @dependencies
if ($LASTEXITCODE -ne 0) { throw "Material test compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Material regression failed: $run" }
$mutations = @(
    @{ Name = 'shared-material'; Before = 'new Material(part.source.renderer.sharedMaterial)';
        After = 'part.source.renderer.sharedMaterial'; Expected = 'FAIL owned material' },
    @{ Name = 'omit-char'; Before = 'part.material.SetFloat("_CharAmount", BitConverter.ToSingle(packet, at + 48));';
        After = ''; Expected = 'FAIL char applied' },
    @{ Name = 'omit-emission'; Before = 'part.material.SetFloat("_CrackAmount", BitConverter.ToSingle(packet, at + 52));';
        After = ''; Expected = 'FAIL emission applied' },
    @{ Name = 'omit-uv2'; Before = 'part.sprite.GenerateUV2 = true;';
        After = ''; Expected = 'FAIL native UV2 generated' },
    @{ Name = 'unknown-texture'; Before = 'return key == 0 || children.crackTextures.TryGetValue(key, out texture);';
        After = 'children.crackTextures.TryGetValue(key, out texture); return true;'; Expected = 'FAIL unknown texture rejected' }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($extracted)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture @dependencies
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = @(& $mutantExe 2>&1)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $oldPreference
    $text = $output -join "`n"
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
Write-Output "BOSS-CHILD-MATERIAL-EVIDENCE $run"
exit 0
