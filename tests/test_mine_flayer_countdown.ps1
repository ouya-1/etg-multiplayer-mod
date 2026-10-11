$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/mine-flayer-countdown-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src/EtgMultiplayerMineFlayerVisuals.cs'
$fixture = Join-Path $PSScriptRoot 'MineFlayerCountdownTests.cs'
$text = [IO.File]::ReadAllText($source)
$boss = Join-Path $project 'src/EtgMultiplayerBossChildren.cs'
$body = [IO.File]::ReadAllText($boss)
$pieces = @('namespace EtgMultiplayer { using System.Collections.Generic; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('BossChildSources', 'BossChildSourcePath', 'BossChildPath')) {
    $match = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($match.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces += $match[0].Value
}
$tilt = [regex]::Matches($body, '(?s)part\.sprite\.ignoresTiltworldDepth\s*=[^;]+;')
if ($tilt.Count -ne 1) { throw 'Tilt assignment extraction mismatch' }
$pieces += 'private static void ApplyExtractedTilt(BossChildView part) { ' + $tilt[0].Value + ' }'
$pieces += '} }'
$text += "`n" + ($pieces -join "`n")
if (-not $body.Contains('|| actor.EnemyGuid == "566ecca5f3b04945ac6ce1f26dedbf4f"') -or
    -not $body.Contains('foreach (tk2dBaseSprite source in BossChildSources(actor))') -or
    -not $body.Contains('string path = BossChildSourcePath(source, actor);') -or
    -not $body.Contains('bool valid = packet[6] == children.parts.Count;') -or
    -not $body.Contains('sprite.SetSprite(children.collections[')) {
    throw 'Countdown B6 enrollment, identity, complete-map or sprite-frame wiring missing'
}
$cases = @(@{ name = 'baseline'; text = $text; failure = $null })
foreach ($mutation in @(
    @{ name = 'guid'; old = 'actor.EnemyGuid != "566ecca5f3b04945ac6ce1f26dedbf4f"'; new = 'false'; failure = 'ordinary actor rejected' },
    @{ name = 'parent'; old = 'source.transform.parent != actor.transform'; new = 'false'; failure = 'nested lookalike rejected' },
    @{ name = 'name'; old = 'source.transform.name != "vfx ring"'; new = 'false'; failure = 'unrelated child rejected' },
    @{ name = 'collection'; old = 'source.Collection.name != "VFX_Enemy_Collection"'; new = 'false'; failure = 'wrong collection rejected' },
    @{ name = 'ambiguous'; old = 'if (result != null && result != source) return null;'; new = ';'; failure = 'ambiguous references rejected' },
    @{ name = 'inactive'; old = 'foreach (tk2dBaseSprite source in actor.GetComponentsInChildren<tk2dBaseSprite>(true))'; new = 'foreach (tk2dBaseSprite source in actor.GetComponentsInChildren<tk2dBaseSprite>(false))'; failure = 'inactive intro child included' },
    @{ name = 'outline'; old = 'source.IsOutlineSprite'; new = 'false'; failure = 'outline rejected' },
    @{ name = 'body'; old = 'source == actor.sprite'; new = 'false'; failure = 'body excluded' },
    @{ name = 'b6-child-omitted'; old = 'new List<tk2dBaseSprite> { ring }'; new = 'new List<tk2dBaseSprite>()'; failure = 'B6 admits only exact countdown child' },
    @{ name = 'b6-identity'; old = 'return "$etgm-mine-flayer/countdown/";'; new = 'return BossChildPath(source.transform, actor.transform);'; failure = 'semantic countdown identity' },
    @{ name = 'b6-tilt'; old = '|| part.path == "$etgm-mine-flayer/countdown/"'; new = '|| false'; failure = 'countdown native tilt preserved' },
    @{ name = 'cannon-left-tilt'; old = '|| part.path == "$etgm-cannonbalrog/left-eye/"'; new = '|| false'; failure = 'Cannonbalrog native tilt preserved $etgm-cannonbalrog/left-eye/' },
    @{ name = 'cannon-right-tilt'; old = '|| part.path == "$etgm-cannonbalrog/right-eye/"'; new = '|| false'; failure = 'Cannonbalrog native tilt preserved $etgm-cannonbalrog/right-eye/' }
)) {
    if ([regex]::Matches($text, [regex]::Escape($mutation.old)).Count -ne 1) {
        throw "Mutation target not unique: $($mutation.name)"
    }
    $cases += @{ name = $mutation.name; text = $text.Replace($mutation.old, $mutation.new); failure = $mutation.failure }
}
$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$results = @(foreach ($case in $cases) {
    $cs = Join-Path $run ($case.name + '.cs')
    $exe = Join-Path $run ($case.name + '.exe')
    [IO.File]::WriteAllText($cs, $case.text)
    & $csc /nologo /langversion:5 "/out:$exe" $cs $fixture
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $($case.name)" }
    $output = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run ($case.name + '.log')), $output)
    if ($null -eq $case.failure) {
        if ($code -ne 0) { throw "Baseline failed: $output" }
        Write-Host $output.Trim()
    } elseif ($code -eq 0 -or -not $output.Contains('FAIL ' + $case.failure)) {
        throw "Mutation not rejected by required assertion: $($case.name): $output"
    } else { Write-Host "MUTATION-REJECTED $($case.name)" }
    [ordered]@{ name = $case.name; exitCode = $code; expectedFailure = $case.failure }
})
@($source, $boss, $fixture, $PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
[ordered]@{
    status = 'PASS'
    nativeUnityExecution = $false
    scope = 'Actual countdown resolver and extracted B6 identity/source/tilt contracts; transport, native rendering and lifecycle require separate verification'
    cases = $results
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "MINE-FLAYER-COUNTDOWN-EVIDENCE $run"
