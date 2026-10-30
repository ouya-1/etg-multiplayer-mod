param(
    [string]$OutputDirectory = '',
    [string]$GameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon',
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project 'build\goal-20261030\issue318-treadnaught\offline' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $run.StartsWith($build + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be an owned directory below this candidate build directory'
}
if (Test-Path -LiteralPath $run) { throw 'OutputDirectory already exists; use a fresh output directory, never overwrite evidence' }
if (-not (Test-Path -LiteralPath $project -PathType Container)) { throw 'Candidate root absent' }
[void](New-Item -ItemType Directory -Path $run -Force)
$inputs = Join-Path $run 'inputs'
[void](New-Item -ItemType Directory -Path $inputs)
Write-Output "TREADNAUGHT OUTPUT $run"
$names = @('src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerTreadnaughtPresentationWire.cs',
    'src/EtgMultiplayerTreadnaughtPresentation.cs', 'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerWorld.cs',
    'src/EtgMultiplayerTransportPolicy.cs', 'tests/TreadnaughtPresentationWireTests.cs',
    'tests/TreadnaughtPresentationTests.cs', 'tests/test_opcode_reachability.ps1', 'tests/test_treadnaught_presentation.ps1')
$manifest = foreach ($name in $names) {
    $path = Join-Path $project $name
    $snapshot = Join-Path $inputs (Split-Path -Leaf $name)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$protocol = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
$magic = [regex]::Match($protocol, 'public const uint Magic = (0x[0-9A-Fa-f]+)')
if (-not $revision.Success -or -not $magic.Success) { throw 'Protocol constants not found' }
[IO.File]::WriteAllText((Join-Path $inputs 'Protocol.generated.cs'),
    ('namespace EtgMultiplayer { public static class WireProtocol { public const byte Revision = ' +
    $revision.Groups[1].Value + '; public const uint Magic = ' + $magic.Groups[1].Value + '; } }'))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wire = 'EtgMultiplayerTreadnaughtPresentationWire.cs'
$runtime = 'EtgMultiplayerTreadnaughtPresentation.cs'
$generated = 'Protocol.generated.cs'
$test = 'TreadnaughtPresentationTests.cs'
$wireTest = 'TreadnaughtPresentationWireTests.cs'
$generatedFiles = [Collections.Generic.List[string]]::new()
$receipts = [Collections.Generic.List[object]]::new()
function Compile-Suite([string]$label, [string]$replaceName = '', [string]$replacePath = '') {
    $exe = Join-Path $run "$label.exe"
    $sources = @($wire, $runtime, $generated, $test, $wireTest) | ForEach-Object {
        if ($_ -eq $replaceName) { $replacePath } else { Join-Path $inputs $_ }
    }
    $generatedFiles.Add($exe)
    $log = Join-Path $run "$label-compile.log"
    & $csc -noconfig -nologo -utf8output -codepage:65001 -langversion:5 -r:System.Core.dll -r:System.dll "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath $log | Out-Host
    $exitCode = $LASTEXITCODE
    $receipts.Add([pscustomobject]@{check="compile-$label"; exit=$exitCode; log=$log})
    if ($exitCode -ne 0) { throw "Compilation failed (NOT a killed mutation): $label" }
    return $exe
}
function Execute-Suite([string]$label, [string]$exe) {
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $log = Join-Path $run "$label.log"
    $output | Set-Content -LiteralPath $log -Encoding utf8
    $matches = @($output | Where-Object { $_ -match '^Treadnaught presentation: \d+ checks, \d+ failures\.$' })
    if ($matches.Count -ne 1 -or @($output | Where-Object { $_.StartsWith('UNEXPECTED ') }).Count) {
        throw "Suite incomplete/unexpected exception (NOT a killed mutation): $label"
    }
    $counts = [regex]::Match($matches[0], '^Treadnaught presentation: (\d+) checks, (\d+) failures\.$')
    $result = [pscustomobject]@{check=$label; exit=$exitCode; checks=[int]$counts.Groups[1].Value;
        failures=[int]$counts.Groups[2].Value; log=$log; output=$output}
    $receipts.Add($result)
    return $result
}
function Wiring([hashtable]$texts) {
    $main = $texts.Mod; $world = $texts.World; $policy = $texts.Policy
    $rules = @(
        $main.Contains('InstallTreadnaughtPresentationHooks(h);'),
        $main.Contains('TickTreadnaughtPresentation(dt);'),
        $main.Contains('DropTreadnaughtPresentation(id);'),
        $main.Contains('ClearTreadnaughtPresentation();'),
        $main.Contains('else if (type == TreadnaughtPresentationWire.Message) { if (IsClient) HandleTreadnaughtPresentation(data); }'),
        [regex]::IsMatch($main, 'case TreadnaughtPresentationWire.Message:\s*return TreadnaughtPresentationWire.Valid\(data, ProtocolRevision\);'),
        [regex]::IsMatch($main, 'return type == MsgPlayerState \|\| type == MsgEnemySnap \|\| type == MsgProjectileSnapshot[\s\S]{0,700}\|\| type == TreadnaughtPresentationWire.Message'),
        $world.Contains('|| type == TreadnaughtPresentationWire.Message'),
        $policy.Contains('Row(0xD5, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgTreadnaughtPresentation")'),
        $texts.Protocol.Contains('public const byte Revision = 150;'),
        $main.Contains('public const string PluginVersion = "0.150.0";'),
        $texts.Reach.Contains("0xD5 = 'State'")
    )
    return @($rules | Where-Object { -not $_ }).Count -eq 0
}
$passed = $false
$execution = 'blocked'
$apiPassed = $false
$wiringPassed = $false
$negativeResults = @()
try {
    $baselineExe = Compile-Suite 'baseline'
    $managed = Join-Path $GameDirectory 'EtG_Data/Managed'
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
        'UnityEngine.ParticleSystemModule.dll', 'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
        ForEach-Object { Join-Path $managed $_ }
    $references += Join-Path $GameDirectory 'BepInEx/core/0Harmony.dll'
    $apiManifest = @($references | ForEach-Object { [pscustomobject]@{source=$_; sha256=(Get-FileHash -LiteralPath $_).Hash} })
    $apiManifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'api-manifest.json') -Encoding utf8
    $dll = Join-Path $run 'real-api.dll'; $generatedFiles.Add($dll)
    $apiSources = @($wire, $runtime, $generated, $test) | ForEach-Object { Join-Path $inputs $_ }
    $apiArgs = @($references | ForEach-Object { '-r:' + $_ })
    $apiLog = Join-Path $run 'real-api-compile.log'
    & $csc -noconfig -nologo -utf8output -codepage:65001 -nostdlib+ -langversion:5 -target:library `
        -define:TREADNAUGHT_REAL_API "-out:$dll" @apiArgs @apiSources 2>&1 | Tee-Object -FilePath $apiLog | Out-Host
    $receipts.Add([pscustomobject]@{check='real-api-compile'; exit=$LASTEXITCODE; log=$apiLog})
    if ($LASTEXITCODE -ne 0) { throw 'Real engine API compilation failed' }
    $apiPassed = $true
    if (-not $CompileOnly) {
        $baseline = Execute-Suite 'baseline' $baselineExe
        if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -lt 1) { $execution = 'failed'; throw 'Baseline tests failed' }
        $execution = 'passed'
        $mutations = @(
            @{Name='duplicate-refresh'; File=$wire; Before='frame.Sequence - prior.Frame.Sequence)) <= 0'; After='frame.Sequence - prior.Frame.Sequence)) < 0'; Expected='FAIL replay duplicate no lifetime refresh'},
            @{Name='stale'; File=$wire; Before=' && now - at <= StaleAfter'; After=''; Expected='FAIL replay stale'},
            @{Name='reserved'; File=$wire; Before=' || data[15] != 0'; After=''; Expected='FAIL wire header/reserved 15'},
            @{Name='particle-off'; File=$runtime; Before='emission.enabled = active && (part.Flags & TreadnaughtPresentationWire.Emission) != 0;'; After='emission.enabled = false;'; Expected='FAIL runtime particle positive'},
            @{Name='particle-on'; File=$runtime; Before='emission.enabled = active && (part.Flags & TreadnaughtPresentationWire.Emission) != 0;'; After='emission.enabled = true;'; Expected='FAIL runtime particle negative'},
            @{Name='sprite-layer'; File=$runtime; Before='|| (sprites[0].gameObject.layer != part.Layer && (part.Kind != TreadnaughtPresentationWire.Pop || part.Layer != 22))'; After='|| false'; Expected='FAIL runtime same collection/frame wrong layer rejected'},
            @{Name='native-pop-layer'; File=$runtime; Before='part.Kind != TreadnaughtPresentationWire.Pop || part.Layer != 22'; After='true'; Expected='FAIL runtime native pop layer differs from asset'},
            @{Name='declared-clip'; File=$runtime; Before='animator.DefaultClip;'; After='animator.Library.clips[animator.Library.clips.Length - 1];'; Expected='FAIL runtime declared clip survives shared library capacity'},
            @{Name='clip-capacity'; File=$runtime; Before='if (++count > 512) return false;'; After='if (false) return false;'; Expected='FAIL runtime declared clip frame capacity rejected'},
            @{Name='hidden-emission'; File=$runtime; Before='if (!particleAlive) item.part.Flags = 0;'; After='if (!alive) item.part.Flags = 0;'; Expected='FAIL runtime hidden living actor preserves actual exhaust flags'},
            @{Name='end-sticky'; File=$runtime; Before='if (!sources.ContainsKey(key))'; After='if (false)'; Expected='FAIL runtime native end removes replay'},
            @{Name='stale-emission'; File=$runtime; Before='ParticleSystem.EmissionModule emission = system.emission; emission.enabled = false;'; After='ParticleSystem.EmissionModule emission = system.emission; emission.enabled = true;'; Expected='FAIL runtime stale stops owned emission and views'},
            @{Name='first-map-emission'; File=$runtime; Before='if (view.actor != null && view.actor.GetComponent<TankTreaderController>() != null)'; After='if (false)'; Expected='FAIL runtime first failed map halts local default emission'},
            @{Name='capture-early'; File=$runtime; Before='owner.sources.Add(new TreadnaughtSource { id = id, kind = kind, sprite = sprites[0], instance = instance });'; After='owner.sources.Add(new TreadnaughtSource { id = id, kind = kind, sprite = sprites[0], instance = instance }); SampleTreadnaught(owner);'; Expected='FAIL runtime capture waits for native final pose'}
        )
        $negativeResults = foreach ($mutation in $mutations) {
            $original = [IO.File]::ReadAllText((Join-Path $inputs $mutation.File))
            if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation target not unique: $($mutation.Name)" }
            $path = Join-Path $run ($mutation.Name + '.cs'); $generatedFiles.Add($path)
            [IO.File]::WriteAllText($path, $original.Replace($mutation.Before, $mutation.After))
            $exe = Compile-Suite $mutation.Name $mutation.File $path
            $negative = Execute-Suite $mutation.Name $exe
            if ($negative.exit -ne 1 -or $negative.checks -ne $baseline.checks -or $negative.failures -lt 1 `
                -or $negative.output -notcontains $mutation.Expected) { throw "Mutation survived/incomplete: $($mutation.Name)" }
            [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; killed=$true; expected=$mutation.Expected}
        }
        $texts = @{}
        foreach ($pair in @(@('Mod','EtgMultiplayerMod.cs'), @('World','EtgMultiplayerWorld.cs'),
            @('Policy','EtgMultiplayerTransportPolicy.cs'), @('Protocol','EtgMultiplayerProtocol.cs'), @('Reach','test_opcode_reachability.ps1'))) {
            $texts[$pair[0]] = [IO.File]::ReadAllText((Join-Path $inputs $pair[1]))
        }
        if (-not (Wiring $texts)) { throw 'Treadnaught wiring disconnected' }
        $wiringPassed = $true
        # 每个接线入口的删除都是独立负控；只在内存/OutputDirectory 副本修改。
        foreach ($target in @('InstallTreadnaughtPresentationHooks(h);', 'TickTreadnaughtPresentation(dt);',
            'DropTreadnaughtPresentation(id);', 'ClearTreadnaughtPresentation();',
            'else if (type == TreadnaughtPresentationWire.Message) { if (IsClient) HandleTreadnaughtPresentation(data); }',
            'case TreadnaughtPresentationWire.Message:', '|| type == TreadnaughtPresentationWire.Message',
            'public const string PluginVersion = "0.150.0";')) {
            $changed = $texts.Clone(); $changed.Mod = $changed.Mod.Replace($target, '')
            if (Wiring $changed) { throw "Wiring mutation survived: $target" }
        }
        foreach ($pair in @(@('World','|| type == TreadnaughtPresentationWire.Message'), @('Policy','Row(0xD5,'),
            @('Protocol','public const byte Revision = 150;'), @('Reach',"0xD5 = 'State'"))) {
            $changed = $texts.Clone(); $changed[$pair[0]] = $changed[$pair[0]].Replace($pair[1], '')
            if (Wiring $changed) { throw "Wiring mutation survived: $($pair[0])" }
        }
    }
    foreach ($entry in $manifest) {
        if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256 -or
            (Get-FileHash -LiteralPath $entry.snapshot).Hash -ne $entry.sha256) { throw "Candidate changed: $($entry.source)" }
    }
    foreach ($entry in $apiManifest) {
        if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) { throw "API changed: $($entry.source)" }
    }
    if (-not $CompileOnly) { $passed = $true }
} finally {
    # 仅移除本轮拥有的输出；不碰 local、游戏、其他测试输出或输入。
    $beforeBytes = (Get-ChildItem -LiteralPath $run -File -Recurse | Measure-Object Length -Sum).Sum
    $processes = @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and
        $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
    $reparse = @(Get-ChildItem -LiteralPath $run -Force -Recurse | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
    $cleanup = 'blocked'
    if ($processes.Count -eq 0 -and $reparse.Count -eq 0) {
        foreach ($path in $generatedFiles) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        Remove-Item -LiteralPath $inputs -Recurse -Force -Confirm:$false
        $cleanup = 'passed'
    }
    $afterBytes = (Get-ChildItem -LiteralPath $run -File -Recurse | Measure-Object Length -Sum).Sum
    [pscustomobject]@{pass=$passed; compileOnly=[bool]$CompileOnly; execution=$execution; apiCompile=$apiPassed;
        wiring=$wiringPassed; wiringNegativeControls=$(if ($wiringPassed) { 12 } else { 0 }); mutations=@($negativeResults); receipts=@($receipts);
        nativeExecution=$false; cleanup=$cleanup; beforeBytes=$beforeBytes; afterBytes=$afterBytes;
        reclaimedBytes=($beforeBytes-$afterBytes); retained='轻量日志、结果、源码/API 身份；二进制与重复输入已退役（仅 cleanup=passed 时）'} |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
    Write-Output "TREADNAUGHT cleanup=$cleanup before=$beforeBytes after=$afterBytes"
}
if ($CompileOnly) { Write-Output 'TREADNAUGHT COMPILE-ONLY PASS tests=NOT-RUN nativeExecution=False' }
else { Write-Output "TREADNAUGHT OFFLINE PASS $run" }
