param(
    [string]$CandidateRoot = '',
    [string]$BaselineCommit = '6f8d344cea9d9e25156af6abebf403f3185a3958',
    [Parameter(Mandatory)][string]$ParserDirectory,
    [string]$OutputDirectory = '',
    [string]$ChargeControlSource = '',
    [switch]$ChargeOnly,
    [int]$ChildTimeoutMs = 30000
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($ChildTimeoutMs -le 0 -or $ChildTimeoutMs -gt 30000) { throw 'Child timeout must be 1..30000ms' }
$source = if ($CandidateRoot) { (Resolve-Path -LiteralPath $CandidateRoot).Path }
    else { Split-Path -Parent $PSScriptRoot }
$parser = (Resolve-Path -LiteralPath $ParserDirectory).Path
$chargeControl = if ($ChargeControlSource) { (Resolve-Path -LiteralPath $ChargeControlSource).Path } else { '' }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') }
    else { Join-Path $tempRoot ('etgm-primary868-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $PID) }
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $ancestor = $ancestor.Parent
}
Write-Output "PRIMARY868 output=$out (fresh TEMP; raw/result retained, no local/build output)"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[object]]::new()
$receipts = [Collections.Generic.List[object]]::new()
$result = 1
$log = Join-Path $out 'result.log'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler

function Note([string]$text) {
    [IO.File]::AppendAllText($log, $text + [Environment]::NewLine)
    [Console]::WriteLine($text)
}
function Generated([string]$name, [string]$text) {
    $path = Join-Path $out $name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Captured([string]$name, [string]$program, [string[]]$arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $program
    foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    Note "$name command=$program $($arguments -join ' ') timeoutMs=$ChildTimeoutMs"
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $stdout = $stderr = $null
    $timedOut = $false
    $exitCode = $null
    try {
        if (-not $process.Start()) { throw "$name process did not start" }
        $child = [pscustomobject]@{ Id = $process.Id; Terminal = $false }
        $children.Add($child)
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($ChildTimeoutMs)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $exitCode = $process.ExitCode
        $child.Terminal = $process.HasExited
    } finally {
        $outputText = if ($null -ne $stdout) { $stdout.GetAwaiter().GetResult() } else { '' }
        $errorText = if ($null -ne $stderr) { $stderr.GetAwaiter().GetResult() } else { '' }
        [IO.File]::WriteAllText((Join-Path $out "$name.stdout.log"), $outputText)
        [IO.File]::WriteAllText((Join-Path $out "$name.stderr.log"), $errorText)
        $process.Dispose()
    }
    $receipt = [pscustomobject]@{ name = $name; program = $program; arguments = $arguments;
        exitCode = $exitCode; timedOut = $timedOut; stdout = "$name.stdout.log"; stderr = "$name.stderr.log" }
    $receipts.Add($receipt)
    Note "$name exit=$exitCode timedOut=$timedOut"
    return [pscustomobject]@{ ExitCode = $exitCode; TimedOut = $timedOut; Text = $outputText }
}
function Slice([string]$text, [string]$beginMarker, [string]$endMarker) {
    $begin = $text.IndexOf($beginMarker, [StringComparison]::Ordinal)
    if ($begin -lt 0) { throw "Slice start missing: $beginMarker" }
    $end = $text.IndexOf($endMarker, $begin, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Slice end missing: $endMarker" }
    return $text.Substring($begin, $end - $begin)
}

try {
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $parser "$name.dll")
    }
    $git = (Get-Command git).Source
    $head = Captured 'candidate-head' $git @('-C', $source, 'rev-parse', 'HEAD')
    $baseline = Captured 'baseline-head' $git @('-C', $source, 'rev-parse', "$BaselineCommit^{commit}")
    if ($head.TimedOut -or $head.ExitCode -ne 0 -or $baseline.TimedOut -or $baseline.ExitCode -ne 0) {
        throw 'GIT_SOURCE_UNAVAILABLE'
    }
    Note "Candidate actual HEAD=$($head.Text.Trim()); working source=$source; baseline actual commit=$($baseline.Text.Trim())"
    Note 'Boundaries: SDK/room dispatch and damage/fire/VFX effects not executed. Real gate + Footer + Feed + clock/history + Mod selection/placement block + primary Weapons execute. Unity/tk2d/catalog and operation-effect callbacks are existing fixture stand-ins, not native/pixel evidence.'
    # Read only the existing wrapper's literal member table; never run its local/hash wrapper.
    $wrapper = Join-Path $PSScriptRoot 'test_weapon_presentation.ps1'
    $tokens = $parseErrors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($wrapper, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count) { throw 'Existing literal table parse failed' }
    $table = $ast.Find({ param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -eq '$members' }, $true)
    $members = $table.Right.Expression.SafeGetValue()
    $members['EtgMultiplayerSession.cs'] = @('FeedPlayout')
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponPresentationTests.cs'))
    $tickFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponPresentationTickTests.cs'))
    $descriptorFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponDescriptorTests.cs'))
    $primaryFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PrimaryWeaponPlayoutTests.cs'))
    # All suites see the SAME complete current fixtures; only product source changes in negative control.
    $fixtureInputs = @(
        (Generated 'WeaponPresentationTickTests.cs' $tickFixture),
        (Generated 'WeaponDescriptorTests.cs' $descriptorFixture),
        (Generated 'PrimaryWeaponPlayoutTests.cs' $primaryFixture)
    )
    $outcomes = @{}
    $chargeOutcomes = @{}
    $modes = @('candidate', 'baseline')
    if ($chargeControl) { $modes += 'chargecontrol' }
    foreach ($mode in $modes) {
        $texts = @{}
        foreach ($name in @($members.Keys) + @('EtgMultiplayerPlayout.cs', 'EtgMultiplayerSampleHistory.cs',
                'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerStatsWire.cs', 'EtgMultiplayerPastSceneWire.cs')) {
            if ($texts.ContainsKey($name)) { continue }
            if ($mode -eq 'baseline') {
                $read = Captured "$mode-source-$name" $git @('-C', $source, 'show', "$($baseline.Text.Trim()):src/$name")
                # git-show stdout is a regenerable source copy, not a retained test raw log.
                $generated.Add((Join-Path $out "$mode-source-$name.stdout.log"))
                $generated.Add((Join-Path $out "$mode-source-$name.stderr.log"))
                if ($read.TimedOut -or $read.ExitCode -ne 0) { throw "Baseline source missing: $name" }
                $texts[$name] = $read.Text
            } elseif ($mode -eq 'chargecontrol' -and $name -eq 'EtgMultiplayerWeapons.cs') {
                $texts[$name] = [IO.File]::ReadAllText($chargeControl)
            } else { $texts[$name] = [IO.File]::ReadAllText((Join-Path $source "src/$name")) }
        }
        if ($mode -eq 'chargecontrol') {
            Note "Charge negative control overrides only Weapons=$chargeControl; all other product source and complete fixtures are current candidate."
        }
        $revision = [regex]::Match($texts['EtgMultiplayerProtocol.cs'], 'public const byte Revision = (\d+);').Groups[1].Value
        if (-not $revision) { throw 'Protocol revision missing' }
        $declarations = [Collections.Generic.List[string]]::new()
        # Key includes file, avoiding the old extractor's cross-file FullSpan collision.
        $seen = [Collections.Generic.HashSet[string]]::new()
        foreach ($file in ($members.Keys | Sort-Object)) {
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($texts[$file])
            $root = $tree.GetRoot()
            foreach ($requested in $members[$file]) {
                $optional = $requested.StartsWith('?')
                $name = $requested.TrimStart('?')
                $nodes = @($root.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                    (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                     ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                      $_.Declaration.Variables.Identifier.ValueText -ccontains $name)) -and
                    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                    $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
                })
                if ($optional -and $nodes.Count -eq 0) { continue }
                if ($nodes.Count -eq 0) { throw "Product member missing: $mode $file $name" }
                foreach ($node in $nodes) {
                    if ($seen.Add("$file/$($node.FullSpan.Start)/$($node.FullSpan.Length)")) {
                        $declarations.Add($node.ToFullString())
                    }
                }
            }
        }
        $product = Generated "$mode-Product.cs" ("using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Text;`nusing System.Diagnostics;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($declarations -join "`n") + "`n} }`n")
        $bodySelection = Slice $texts['EtgMultiplayerMod.cs'] '                        float interval = 1f / Mathf.Max(cfgSendRateHz.Value, 1f);' '                        // R8.4: the outline is created once per body'
        # The body block is copied verbatim, including actual History.Sample, pres assignment and
        # ghost root placement. Only enclosing engine loop/counters and animator API are fixture shells.
        $draw = Generated "$mode-Draw.cs" ("using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void DrawWeaponPlayout(Peer p, GameObject go, float now) { Time.unscaledTime = now; float dt = .016f; var kv = new System.Collections.Generic.KeyValuePair<int, Peer>(1, p);`n" + $bodySelection + "`nUpdateRemoteGunVisual(p, go); } } }`n")
        $fixturePath = Generated "$mode-Fixture.cs" ($fixture.Replace('/* REVISION */121', $revision))
        $inputs = @($product, $draw, $fixturePath) + $fixtureInputs
        foreach ($name in @('EtgMultiplayerPlayout.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerStatsWire.cs', 'EtgMultiplayerPastSceneWire.cs')) {
            $inputs += Generated "$mode-$name" $texts[$name]
        }
        $exe = Join-Path $out "$mode-primary868.exe"
        $generated.Add($exe)
        $args = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            '-main:EtgMultiplayer.PrimaryWeaponPlayoutEntry', "-out:$exe", "-r:$framework\System.dll",
            "-r:$framework\System.Core.dll") + $inputs
        $compile = Captured "$mode-compile" $compiler $args
        if ($compile.TimedOut -or $compile.ExitCode -ne 0) { throw "$mode COMPILE_FAILED (not a negative product control)" }
        if (-not $ChargeOnly -and $mode -ne 'chargecontrol') {
            $run = Captured "$mode-primary" $exe @()
            $outcomes[$mode] = $run
            if ($mode -eq 'candidate') {
                $legacy = Captured 'candidate-legacy-weapon' $exe @('legacy')
                if ($legacy.TimedOut -or $legacy.ExitCode -ne 0) { throw 'Existing weapon fixture FAILED' }
            }
        }
        $chargeRun = Captured "$mode-charge" $exe @('chargeonly')
        $chargeOutcomes[$mode] = $chargeRun
    }
    if (-not $ChargeOnly) {
        if ($outcomes.candidate.TimedOut -or $outcomes.candidate.ExitCode -ne 0) { throw 'Candidate primary assertions FAILED' }
        if ($outcomes.baseline.TimedOut -or $outcomes.baseline.ExitCode -ne 1 -or
            $outcomes.baseline.Text -match '(?m)^CASE_ERROR ' -or
            $outcomes.baseline.Text -notmatch '(?m)^FAIL 868-A body and primary geometry select A after footer B\r?$' -or
            $outcomes.baseline.Text -notmatch '(?m)^VIEW A .*bodyFlip=False bodyFrame=1 gunX=19\.25 gunY=30\.5 gunAngle=180\.[0-9]+ gunFlip=True footerAngle=32768 phase=1 operation=7\r?$') {
            throw 'Baseline did not show body A with actual gun transform B and assertion exit=1; not a valid negative control'
        }
    }
    foreach ($mode in @('candidate', 'baseline')) {
        $charge = $chargeOutcomes[$mode]
        if ($charge.TimedOut -or $charge.ExitCode -ne 0 -or
            $charge.Text -match '(?m)^CASE_ERROR ' -or
            $charge.Text -notmatch '(?m)^PASS 868-charge latest mirror stays latched at C90 while body remains A0\r?$' -or
            $charge.Text -notmatch '(?m)^CHARGE_VIEW B mirror=True anchorY=-0\.75 C mirror=True anchorY=-0\.75 bodyA=True phase=3 operation=7 errors=0 nativeSpawnCallbacks=NOTRUN\r?$') {
            throw "$mode charge assertion/actual anchor FAILED"
        }
    }
    if ($chargeControl) {
        $charge = $chargeOutcomes.chargecontrol
        if ($charge.TimedOut -or $charge.ExitCode -ne 1 -or
            $charge.Text -match '(?m)^CASE_ERROR ' -or
            $charge.Text -notmatch '(?m)^FAIL 868-charge latest mirror stays latched at C90 while body remains A0\r?$' -or
            $charge.Text -notmatch '(?m)^CHARGE_VIEW B mirror=True anchorY=-0\.75 C mirror=False anchorY=0\.75 bodyA=True phase=3 operation=7 errors=0 nativeSpawnCallbacks=NOTRUN\r?$') {
            throw 'Unfixed Weapons did not produce specific mirror/anchor assertion failure; invalid charge negative control'
        }
    }
    $result = 0
    if ($ChargeOnly) { Note 'PRIMARY868 PASS charge-only candidate + original baseline anchor assertions; no old primary suite rerun.' }
    else { Note 'PRIMARY868 PASS original primary/weapon suites and charge candidate/baseline actual anchors.' }
    if ($chargeControl) { Note 'PRIMARY868 charge negative control: same complete fixture/current other sources; unfixed Weapons actual C90 mirror/anchor assertion FAILED as required.' }
    Note 'Actual charge anchor/flip methods execute; native spawn callbacks, SDK/damage/fire/native/pixels NOTRUN.'
} catch {
    Note "PRIMARY868 FAILED/BLOCKED: $_"
} finally {
    try {
        # Only this run's generated source/exe is disposable. Verify its exact path/ACL/ancestors
        # and terminal owned child processes, then ensure no other live consumer refers to output.
        if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'CLEANUP_NOT_TEMP_CHILD' }
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'CLEANUP_REPARSE_ANCESTOR' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'CLEANUP_OWNER_CHANGED' }
        if (@($children | Where-Object { -not $_.Terminal }).Count) { throw 'OWNED_CHILD_NOT_TERMINAL' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out) { throw 'GENERATED_OUTSIDE_OUTPUT' }
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'GENERATED_OWNER_MISMATCH' }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
        Note 'Cleanup removed owned generated source/exe and regenerable git-show source copies; retained compile/test raw stdout/stderr and result. No local/build/formal resources touched.'
    } catch {
        $result = 1
        Note "Cleanup BLOCKED: $_"
    }
    [ordered]@{ result = $result; candidate = $source; baselineCommit = $BaselineCommit; parser = $parser;
        chargeControlSource = $chargeControl; chargeOnly = [bool]$ChargeOnly;
        childTimeoutMs = $ChildTimeoutMs; commands = @($receipts); nativeUnityExecution = $false;
        boundaries = 'Actual primary/MirrorGun/UpdateRemoteChargeVisual/EnsureRemoteChargeAnchor/FlipRemoteChargeAnchor run in charge entry; UsesVfx=false excludes native spawn callbacks. Complete shared fixtures with Unity/tk2d/catalog and operation-effect stand-ins; full compile, SDK dispatch, damage/shot/native/pixels remain separate NOTRUN boundaries.' } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
}
exit $result
