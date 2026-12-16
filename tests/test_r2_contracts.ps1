param([string]$OutputDirectory = '', [string]$CandidateManifest = '')

$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; contracts run in a separate .NET Framework executable.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r2-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# ---- candidate identity: versioned input, not a hard-coded hash -----------
$frozenManifest = Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv'
$frozenHash = '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$buildHash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$deployedHash = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
$candidateId = $buildHash.Substring(0, 12)
$protocol = 'unknown'; $recovery = 'unknown'; $provenance = ''
if ($CandidateManifest) {
    $profile = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json
    if ($profile.productSha256 -and $profile.productSha256.ToUpper() -ne $buildHash) {
        throw "Candidate profile does not describe the built product: $CandidateManifest"
    }
    $protocol = [string]$profile.protocol
    $recovery = [string]$profile.recovery
    $candidateId = [string]$profile.candidateId
    $provenance = 'profile:' + (Split-Path -Leaf $CandidateManifest)
    foreach ($entry in @($profile.inputs)) {
        $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
        if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Profile path escapes workspace: $($entry.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Profile input missing: $($entry.path)" }
        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($actual -ne $entry.sha256.ToUpper()) { throw "Profile input differs: $($entry.path)" }
    }
} elseif ($buildHash -eq $frozenHash) {
    # The legacy entry stays strict: the frozen baseline is still verified
    # against the frozen manifest, and nothing else may claim to be it.
    $protocol = '17'; $recovery = '2'; $provenance = 'frozen-baseline'
    if ($deployedHash -ne $frozenHash) { throw 'Frozen baseline build is not deployed; refusing to mix.' }
    $baseline = @(Import-Csv -LiteralPath $frozenManifest)
    foreach ($entry in @($baseline | Where-Object Kind -eq 'product-source')) {
        if ((Get-FileHash -LiteralPath (Join-Path $game $entry.RelativePath)).Hash -ne $entry.SHA256) {
            throw "Protected product source differs from frozen manifest: $($entry.RelativePath)"
        }
    }
} else {
    throw "Unknown candidate ${candidateId}: supply -CandidateManifest for a non-frozen product (the frozen baseline is still verified by its own manifest)."
}

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerRecoveryReadiness.cs'),
    (Join-Path $PSScriptRoot 'R2LegacyV17Reference.cs'),
    (Join-Path $PSScriptRoot 'R2ContractTests.cs'),
    (Join-Path $PSScriptRoot 'R2ContractMain.cs')
)
$inputs = @($sources) + @($PSCommandPath)
if ($CandidateManifest) { $inputs += $CandidateManifest }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

$exe = Join-Path $out 'R2Contracts.exe'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$exe" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "R2 contract compile failed: $out`n$compileLog" }
& $exe $out 2>&1 | Tee-Object -FilePath (Join-Path $out 'contracts.log') | Write-Host
$failures = $LASTEXITCODE
if ($failures -lt 0) { $failures = 1 }

# ---- scope-registry drift guard against the actual product ---------------
$drift = @()
try {
    # The product assembly derives from BepInEx/Unity types, so the probe needs
    # a resolver for the game's managed folder before the type can be loaded.
    if (-not ('EtgmR2AssemblyResolver' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
public static class EtgmR2AssemblyResolver
{
    public static string[] Directories;
    [ThreadStatic] private static bool resolving;
    public static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        if (resolving) return null;
        string name = new AssemblyName(args.Name).Name;
        if (name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
        resolving = true;
        try
        {
            foreach (string directory in Directories)
            {
                string path = Path.Combine(directory, name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        }
        finally { resolving = false; }
    }
}
'@
    }
    [EtgmR2AssemblyResolver]::Directories = @(
        (Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))
    $resolve = [ResolveEventHandler][EtgmR2AssemblyResolver]::Resolve
    [AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
    $assembly = [Reflection.Assembly]::LoadFrom($product)
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $isWorld = $plugin.GetMethod('IsWorldPayload', [Reflection.BindingFlags]'Static,NonPublic')
    $isRun = $plugin.GetMethod('IsRunPayload', [Reflection.BindingFlags]'Static,NonPublic')
    $protocolType = $assembly.GetType('EtgMultiplayer.WireProtocol')
    $scopeOf = $protocolType.GetMethod('ScopeOf', [Reflection.BindingFlags]'Static,Public')
    for ($type = 0; $type -le 255; $type++) {
        $b = [byte]$type
        $world = [bool]$isWorld.Invoke($null, @($b))
        $run = [bool]$isRun.Invoke($null, @($b))
        $scope = [byte]$scopeOf.Invoke($null, @($b))
        $expected = if (-not $world) { 255 } elseif ($run) { 1 } else { 2 }
        # P0-2 遗留③（两条真正的不变式，取代原先"两份手写名单互相比对"）：
        #   a) run 作用域的消息**必须**在世界载荷白名单内，否则 `IsCompleteWorldEnvelope` 会
        #      整包丢掉它，而作用域表却以为它是合法通道 —— 静默失踪的那一类缺陷；
        #   b) 世界载荷的作用域只能是 floor 或 run（control/unknown 都会被通道合法性门拒收）。
        $runNeedsWorld = -not ($scope -eq 1 -and -not $world)
        $ok = ($expected -eq 255 -or $expected -eq $scope) -and $runNeedsWorld
        if (-not $ok) { $drift += [pscustomobject]@{messageType=('0x{0:X2}' -f $type); isWorld=$world; isRun=$run; registryScope=$scope} }
    }
} catch {
    $drift += [pscustomobject]@{messageType='load-error'; isWorld=$false; isRun=$false; registryScope=$_.Exception.Message}
} finally {
    if ($resolve) { [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve) }
}
$drift | Export-Csv -LiteralPath (Join-Path $out 'registry-drift.csv') -NoTypeInformation -Encoding UTF8
if ($drift.Count -gt 0 -and $drift[0].messageType -eq 'load-error') { $failures++ }
elseif ($drift.Count -gt 0) { $failures++ }

[pscustomobject]@{schema=1; batch='R2'; candidateId=$candidateId; protocol=$protocol; recovery=$recovery
    productSha256=$buildHash; deployedSha256=$deployedHash; provenance=$provenance
    infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    gameLaunched=$false; failures=$failures; registryDrift=$drift.Count; output=$out} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8
Get-Content -LiteralPath (Join-Path $out 'contracts.tsv') | Select-Object -Last 3
Get-Content -LiteralPath (Join-Path $out 'registry-drift.csv') | Select-Object -First 3
Write-Output "R2_CONTRACTS $candidateId protocol=$protocol recovery=$recovery failures=$failures $out"
if ($failures) { exit 1 }
