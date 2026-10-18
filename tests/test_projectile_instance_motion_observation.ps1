#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ReplayTrace,
    [ValidateSet('none', 'legacy-rigid-margin', 'ignore-rigid-jumps', 'widen-script-margin')]
    [string]$Mutation = 'none'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')).TrimEnd('\') + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$source = Join-Path $PSScriptRoot 'RealPlayProjectileInstance.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileInstanceMotionObservationTests.cs'
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parser $_ }
$paths = @($source, $fixture, $PSCommandPath, (Get-Process -Id $PID).Path) + $parsers
if ($ReplayTrace) {
    $ReplayTrace = (Resolve-Path -LiteralPath $ReplayTrace -ErrorAction Stop).Path
    $paths += $ReplayTrace
}
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_; bytes=(Get-Item -LiteralPath $_).Length; sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$null = New-Item -ItemType Directory -Path $Out
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE'; mutation=$Mutation; checks=0; failures=@(); testExit=$null
    boundary='实际观察方法及字段，C#5语法/PS7普通CLR内存执行；向量、Bullet、PhysicsEngine为显式替身，不是Unity或网络验收。'
    powerShell=$PSVersionTable.PSVersion.ToString(); inputsUnchanged=$false
}
$exit = 2
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'RealPlayProbe'
    })
    if ($classes.Count -ne 1) { throw 'Expected one RealPlayProbe declaration.' }
    # g202 (#36): instanceStallFrames / instanceMaximumStep are read by the real observer, so they have to
    # be extracted with it; a paused frame is published as a stall instead of as a jump.
    $fields = @('instanceFlights', 'instanceFirstTick', 'instanceLastTick', 'instancePreviousTick',
        'instancePreviousPosition', 'instancePreviousRigid', 'instanceSpeedSign', 'instanceExcursion',
        'instanceProfileRows', 'instanceProfileMismatch', 'instanceTeleports', 'instanceReverseSegments',
        'instanceStallFrames', 'instanceMaximumStep',
        'instanceMinimumSpeed', 'instanceMaximumSpeed', 'instanceDrySpeeds', 'instanceDryMaximumSpeed', 'instanceFirePoint')
    $spans = [Collections.Generic.List[object]]::new()
    $members = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    $predictionHistory = @($classes[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -contains 'instancePreviousPredicted'
    })
    if ($predictionHistory.Count -gt 1) { throw 'Duplicate prediction history.' }
    if ($predictionHistory.Count -eq 1) { $fields += 'instancePreviousPredicted' }
    foreach ($name in $fields + @('InstanceObserveBulletTick')) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -contains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one actual observer member: $name" }
        $node = $nodes[0]
        if (-not $seen.Add($node.Span.Start)) { continue }
        $member = $text.Substring($node.Span.Start, $node.Span.Length)
        $spans.Add([ordered]@{member=$name; start=$node.Span.Start; length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        if ($name -ceq 'InstanceObserveBulletTick' -and $Mutation -ne 'none') {
            if ($Mutation -in @('ignore-rigid-jumps', 'legacy-rigid-margin')) {
                $targets = @($node.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
                    $_.Left.ToString() -ceq 'rigidJump'
                } | ForEach-Object { $_.Right })
                $replacement = if ($Mutation -eq 'ignore-rigid-jumps') {
                    'false'
                } else { 'Vector2.Distance(rigid, instancePreviousRigid[index]) > scriptBound' }
            } else {
                $targets = @($node.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
                    $_.Identifier.ValueText -ceq 'scriptBound'
                } | ForEach-Object { $_.Initializer.Value })
                $replacement = 'travelBound + 0.08848835f'
            }
            if ($targets.Count -ne 1) { throw "Mutation must touch one live AST expression: $Mutation" }
            $target = $targets[0]
            $offset = $target.Span.Start - $node.Span.Start
            $member = $member.Remove($offset, $target.Span.Length).Insert($offset, $replacement)
            $result.mutationSite = [ordered]@{line=$target.GetLocation().GetLineSpan().StartLinePosition.Line + 1
                before=$target.ToString(); after=$replacement}
        }
        $members.Add($member)
    }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $fixtureText = [IO.File]::ReadAllText($fixture)
    $marker = '/* SOURCE_MEMBERS */'
    if ($fixtureText.IndexOf($marker, [StringComparison]::Ordinal) -lt 0 -or
        $fixtureText.IndexOf($marker, [StringComparison]::Ordinal) -ne $fixtureText.LastIndexOf($marker, [StringComparison]::Ordinal)) {
        throw 'Expected one fixture insertion point.'
    }
    $generated = $fixtureText.Replace($marker, [string]::Join("`n", $members))
    if ($predictionHistory.Count -eq 1) { $generated = "#define OBSERVER_PREDICTION_HISTORY`n" + $generated }
    $result.extractedSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($generated)))
    Add-Type -TypeDefinition $generated -CompilerOptions @('/langversion:5', '/warn:0')
    $actual = [ProjectileInstanceMotionFixture.RealPlayProbe]::Run()
    $result.checks = $actual.checks
    $result.failures = @($actual.failures)
    $result.passed = @($actual.passed)
    if ($ReplayTrace) {
        $trace = @(Import-Csv -LiteralPath $ReplayTrace -Delimiter "`t")
        if ($trace.Count -lt 4) { throw 'Replay has insufficient rows.' }
        $replay = [ProjectileInstanceMotionFixture.RealPlayProbe]::CreateReplay()
        foreach ($row in $trace) {
            if ($row.role -cne 'A' -or $row.stage -cne 'native' -or $row.ordinal -notin @('0', '1') -or
                $row.destroyed -cne '0') { throw 'Replay accepts only live source WaveBullet rows.' }
            $values = @('speed', 'bulletX', 'bulletY', 'predictedX', 'predictedY', 'rigidX', 'rigidY') |
                ForEach-Object {
                    $value = [float]::Parse($row.$_, [Globalization.CultureInfo]::InvariantCulture)
                    if (-not [float]::IsFinite($value)) { throw 'Non-finite replay value.' }
                    $value
                }
            $replay.Replay([int]$row.ordinal, [int]$row.tick, $values[0], $values[1], $values[2],
                $values[3], $values[4], $values[5], $values[6])
        }
        $candidates = @(0, 1 | ForEach-Object { $replay.ReplayTeleports($_) })
        $result.replay = [ordered]@{rows=$trace.Count; candidates=$candidates
            boundary='仅重放已记录的源端位置/预测/刚体观察；不重跑游戏，不验证速度profile、客机轨迹或性能。'}
        foreach ($index in 0, 1) {
            $result.checks++
            $label = "retained-source-trace-$index-no-motion-candidates"
            if ($candidates[$index] -eq 0) { $result.passed += $label } else { $result.failures += $label }
        }
    }
    if ($actual.checks -lt 1) { throw 'Observer suite did not execute.' }
    $exit = if ($result.failures.Count -eq 0) { 0 } else { 1 }
    $result.testExit = $exit
    $result.status = if ($exit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_OBSERVER' }
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.ToString()
    $exit = 2
} finally {
    try {
        foreach ($input in $inputs) {
            if ((Get-Item -LiteralPath $input.path).Length -ne $input.bytes -or
                (Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw "Input drift: $($input.path)" }
        }
        $result.inputsUnchanged = $true
    } catch {
        $result.status = 'FAIL_INPUT_DRIFT'
        $result.error = $_.Exception.Message
        $exit = 2
    }
    $bytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
    $result.cleanup = [ordered]@{
        status='NO_DISPOSABLE_OUTPUTS'; beforeBytes=$bytes; afterBytes=$bytes; removed=@()
        retained='仅输入身份、AST跨度和本结果；执行代码及变异仅在内存，无CS/EXE/日志副本。字节数不含本结果回执。'
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
exit $exit
