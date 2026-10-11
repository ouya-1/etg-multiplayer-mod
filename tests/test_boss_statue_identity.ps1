$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-statue-identity-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerBossChildren.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('BossChildSources','BossChildSourcePath','BossChildPath','FindHighPriestAmulet')) {
    $m = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($m.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
$pieces.Add('}')
$baseline = $pieces -join "`r`n"
$extracted = Join-Path $run 'BossStatueMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot 'BossStatueIdentityTests.cs'
Copy-Item $source,$fixture,$PSCommandPath -Destination $run
@($source,$fixture,$PSCommandPath,$extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
if (!$body.Contains('foreach (tk2dBaseSprite source in BossChildSources(actor))') -or
    !$body.Contains('string path = BossChildSourcePath(source, actor);') -or
    !$body.Contains('bool valid = packet[6] == children.parts.Count;')) {
    throw 'Semantic identity must feed the complete-map contract; do not accept arbitrary intersections'
}
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'BossStatueTests.exe'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw "Identity compilation failed: $run" }
$baselineOutput = @(& $exe 2>&1)
if ($LASTEXITCODE -ne 0) { throw "Identity regression failed: $run" }
$baselineOutput | Tee-Object -FilePath (Join-Path $run 'result.log')
$completion = @($baselineOutput | Where-Object { "$_" -match '^checks=\d+ failures=0$' })
if ($completion.Count -ne 1) { throw 'Identity baseline did not complete' }
$checkCount = [regex]::Match($completion[0], '^checks=(\d+)').Groups[1].Value
$apiPieces = @('using UnityEngine; ' + $baseline, 'public partial class EtgMultiplayerPlugin {')
$apiInputs = @()
foreach ($dependency in @(
    @('EtgMultiplayerMeduziCrawl.cs', 'FindMeduziCrawl'),
    @('EtgMultiplayerMineFlayerVisuals.cs', 'FindMineFlayerCountdown')
)) {
    $path = Join-Path $project ('src/' + $dependency[0])
    $apiInputs += $path
    Copy-Item -LiteralPath $path -Destination $run
    $actual = [IO.File]::ReadAllText($path)
    $method = [regex]::Matches($actual, '(?ms)^        private [^\r\n]*\b' + $dependency[1] + '\([^)]*\).*?^        \}')
    if ($method.Count -ne 1) { throw "Identity API dependency extraction mismatch: $($dependency[1])" }
    $apiPieces += $method[0].Value
}
$apiPieces += '}'
$apiSource = Join-Path $run 'IdentityRealApi.cs'
[IO.File]::WriteAllText($apiSource, ($apiPieces -join "`r`n"))
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data/Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
& $csc -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $run 'identity-real-api.dll')" @references $apiSource *> (Join-Path $run 'real-api-compile.log')
if ($LASTEXITCODE -ne 0) { throw "Identity real engine API compilation failed: $run" }
@($source,$fixture,$PSCommandPath,$extracted,$apiSource) + $apiInputs |
    ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output 'IDENTITY-REAL-API-COMPILE PASS nativeUnityExecution=False'
$mutations = @(
    @{ Name='cannon-pair-omitted'; Old='new List<tk2dBaseSprite> { left, right }'; New='new List<tk2dBaseSprite> { left }'; Failure='Cannonbalrog exact authored pair excludes body and transient effects' },
    @{ Name='cannon-left-ambiguous'; Old='if (left != null && left != eye) return new List<tk2dBaseSprite>();'; New=''; Failure='ambiguous Cannonbalrog left eye rejects complete map' },
    @{ Name='cannon-right-ambiguous'; Old='if (right != null && right != eye) return new List<tk2dBaseSprite>();'; New=''; Failure='ambiguous Cannonbalrog right eye rejects complete map' },
    @{ Name='cannon-collection'; Old='|| eye.Collection.name != "Boss_Giant_Powderskull_Collection"'; New=''; Failure='foreign collection cannot impersonate Cannonbalrog eye' },
    @{ Name='cannon-parent'; Old='eye.transform.parent != actor.transform || '; New=''; Failure='nested effect cannot impersonate Cannonbalrog eye' },
    @{ Name='cannon-outline'; Old=' || eye.IsOutlineSprite'; New=''; Failure='outline cannot impersonate Cannonbalrog eye' },
    @{ Name='cannon-root'; Old=' || eye == actor.sprite'; New=''; Failure='Cannonbalrog root sprite cannot impersonate eye' },
    @{ Name='cannon-right-name'; Old='eye.transform.name == "right eye"'; New='eye.transform.name.StartsWith("right eye")'; Failure='missing exact Cannonbalrog name refuses partial pair' },
    @{ Name='cannon-partial-pair'; Old='return left != null && right != null'; New='return left != null || right != null'; Failure='missing Cannonbalrog collection refuses partial pair' },
    @{ Name='cannon-left-path'; Old='return "$etgm-cannonbalrog/left-eye/";'; New='return "$etgm-cannonbalrog/right-eye/";'; Failure='Cannonbalrog eye semantic identities are distinct' },
    @{ Name='cannon-right-path'; Old='return "$etgm-cannonbalrog/right-eye/";'; New='return "$etgm-cannonbalrog/left-eye/";'; Failure='Cannonbalrog eye semantic identities are distinct' },
    @{ Name='priest-head-omitted'; Old='if (priest.head != null && priest.head.sprite != null) priestSources.Add(priest.head.sprite);'; New=''; Failure='exact authored priest head and amulet are mirrored' },
    @{ Name='priest-amulet-omitted'; Old='if (amulet != null && !priestSources.Contains(amulet)) priestSources.Add(amulet);'; New=''; Failure='exact authored priest head and amulet are mirrored' },
    @{ Name='priest-amulet-collection-unguarded'; Old='|| source.Collection == null || source.Collection.name != "Boss_High_Priest_Collection") continue;'; New=') continue;'; Failure='off-collection amulet impostor is rejected by identity' },
    @{ Name='priest-amulet-name-unguarded'; Old='|| source.transform.parent != actor.transform || source.transform.name != "amulet"'; New='|| source.transform.parent != actor.transform'; Failure='off-collection amulet impostor is rejected by identity' },
    @{ Name='priest-head-hierarchy'; Old='return "$etgm-high-priest/head/";'; New='return BossChildPath(source.transform, actor.transform);'; Failure='priest head identity survives native reparent' },
    @{ Name='priest-amulet-hierarchy'; Old='return "$etgm-high-priest/amulet/";'; New='return BossChildPath(source.transform, actor.transform);'; Failure='priest amulet has its own semantic identity' },
    @{ Name='priest-amulet-collides-head'; Old='return "$etgm-high-priest/amulet/";'; New='return "$etgm-high-priest/head/";'; Failure='priest amulet has its own semantic identity' },
    @{ Name='detached-references-dropped'; Old='sources.Add(effect.sprite);'; New=';'; Failure='detached native land and attack references remain mapped' },
    @{ Name='attached-double-counted'; Old=' && !sources.Contains(effect.sprite)'; New=''; Failure='attached serialized effects appear exactly once' },
    @{ Name='land-identity-hierarchy'; Old='return "$etgm-statue/land-vfx/";'; New='return BossChildPath(source.transform, actor.transform);'; Failure='serialized effect identity survives native reparent and sibling reorder' },
    @{ Name='attack-identity-hierarchy'; Old='return "$etgm-statue/attack-vfx/";'; New='return BossChildPath(source.transform, actor.transform);'; Failure='serialized effect identity survives native reparent and sibling reorder' },
    @{ Name='semantic-identity-collision'; Old='return "$etgm-statue/attack-vfx/";'; New='return "$etgm-statue/land-vfx/";'; Failure='same-named effects have distinct semantic identities' },
    @{ Name='ordinary-path-lost'; Old='return BossChildPath(source.transform, actor.transform);'; New='return "generic";'; Failure='ordinary child keeps hierarchy identity' }
)
foreach ($m in $mutations) {
    if ([regex]::Matches($baseline,[regex]::Escape($m.Old)).Count -ne 1) { throw "Mutation not unique: $($m.Name)" }
    $cs = Join-Path $run ($m.Name+'.cs'); $mutantExe = Join-Path $run ($m.Name+'.exe')
    [IO.File]::WriteAllText($cs,$baseline.Replace($m.Old,$m.New))
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $cs $fixture *> (Join-Path $run ($m.Name+'-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($m.Name)" }
    $output = @(& $mutantExe 2>&1); $code = $LASTEXITCODE
    $output | Set-Content (Join-Path $run ($m.Name+'-result.log')) -Encoding utf8
    $completed = @($output | Where-Object { "$_" -match "^checks=$checkCount failures=[1-9]\d*$" })
    if ($code -ne 1 -or $completed.Count -ne 1 -or
        ($output -join "`n") -notmatch [regex]::Escape('FAIL '+$m.Failure)) {
        throw "Expected identity mutation did not complete with its assertion: $($m.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($m.Name)"
}
Write-Output "BOSS-STATUE-IDENTITY-EVIDENCE $run"
