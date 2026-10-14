#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProjectileId,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$inventoryPath = Join-Path $project 'docs/current/projectile-inventory.json'
$inventory = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
$selected = @($inventory.instances | Where-Object projectile_id -CEQ $ProjectileId)
if ($selected.Count -ne 1) { throw 'Select one confirmed instance ID, not a classification or synthetic diagnostic.' }
$selected = $selected[0]
$casePath = [IO.Path]::GetFullPath((Join-Path $project $selected.test_case))
if (-not $casePath.StartsWith($PSScriptRoot + '\projectile-instances\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Case escaped the instance test directory.'
}
$case = Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
if ($case.projectile_id -cne $ProjectileId -or $case.issue_id -ne $selected.issue_id -or
    $selected.issue_id -lt 1 -or $case.schema -ne 1) { throw 'Instance/Issue binding mismatch.' }
$outRoot = [IO.Path]::GetFullPath($Out)
if (-not $outRoot.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $outRoot)) { throw 'Use a fresh build child.' }
$ancestor = [IO.DirectoryInfo]::new($outRoot)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output path.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $outRoot
$checks = [Collections.Generic.List[object]]::new()
$result = [ordered]@{schema=1;projectile_id=$ProjectileId;issue_id=$selected.issue_id;stage='source'
    status='INCOMPLETE';issueClosureEligible=$false;nativeExecuted=$false;checks=$checks
    boundary='Original source identity and syntax only; no original Prefab assembly, native motion, damage, VFX or performance acceptance.'}
function Check([bool]$Passed, [string]$Name) {
    $checks.Add([pscustomobject]@{name=$Name;passed=$Passed})
}
try {
    $inputs = @($inventoryPath, $casePath, $PSCommandPath)
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) {
        $path = Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$name"
        $inputs += $path
        Add-Type -Path $path
    }
    $evidence = @($selected.evidence | Where-Object kind -CEQ original_source)
    if ($evidence.Count -ne 1 -or -not $evidence[0].path.StartsWith('decompiled/')) { throw 'One original source identity is required.' }
    $source = [IO.Path]::GetFullPath((Join-Path $project $evidence[0].path))
    if (-not $source.StartsWith((Join-Path $project 'decompiled') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Source escaped the local decompiled directory.'
    }
    $inputs += $source
    $result.inputs = @($inputs | ForEach-Object {
        [ordered]@{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash;bytes=(Get-Item -LiteralPath $_).Length}
    })
    Check ((Get-FileHash -LiteralPath $source).Hash -ceq $evidence[0].sha256) 'original source SHA256'
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($source))
    $root = $tree.GetRoot()
    $nodes = @($root.DescendantNodes())
    $strings = @($nodes | Where-Object { $_.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::StringLiteralExpression } |
        ForEach-Object { $_.Token.ValueText })
    foreach ($text in $case.source_strings) { Check ($strings -ccontains $text) "original string: $text" }
    foreach ($member in $case.source_members) {
        $methods = @($nodes | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $member.method -and $_.Parent.Identifier.ValueText -ceq $member.class
        })
        Check ($methods.Count -eq 1) "one member: $($member.class).$($member.method)"
        if ($methods.Count -ne 1) { continue }
        $body = @($methods[0].DescendantNodes())
        $calls = @($body | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] } |
            ForEach-Object {
                if ($_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) {
                    $_.Expression.Name.Identifier.ValueText
                } else { $_.Expression.Identifier.ValueText }
            })
        foreach ($call in $member.calls) { Check ($calls -ccontains $call) "$($member.class): call $call" }
        $numbers = @($body | Where-Object {
            $_.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::NumericLiteralExpression
        } | ForEach-Object {
            $value = [double]$_.Token.Value
            if ($_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -and
                $_.Parent.OperatorToken.ValueText -ceq '-') { $value = -$value }
            $value
        })
        foreach ($number in $member.numbers) {
            Check (@($numbers | Where-Object { [math]::Abs($_-[double]$number) -le 1e-6 }).Count -gt 0) "$($member.class): numeric parameter $number"
        }
        $loops = @($body | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] }).Count
        Check ($loops -eq $member.for_loops) "$($member.class): loop shape"
    }
    foreach ($creation in $case.source_creations) {
        $matched = @($nodes | Where-Object {
            if ($_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ObjectCreationExpressionSyntax] -or
                $_.Type.ToString() -cne $creation.type) { return $false }
            return @($_.ArgumentList.Arguments | Where-Object {
                $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and
                $_.Expression.Token.ValueText -ceq $creation.string_argument
            }).Count -gt 0
        })
        Check ($matched.Count -eq $creation.count) "bank-specific creation: $($creation.string_argument)"
    }
    foreach ($input in $result.inputs) {
        Check ((Get-FileHash -LiteralPath $input.path).Hash -ceq $input.sha256) "input unchanged: $([IO.Path]::GetFileName($input.path))"
    }
    $result.status = if (@($checks | Where-Object passed -EQ $false).Count) { 'FAIL_SOURCE' } else { 'PASS_SOURCE_ONLY' }
} catch {
    $result.status = 'FAIL_EXECUTION'
    $result.error = $_.Exception.Message
} finally {
    $result.checked = $checks.Count
    $result.failed = @($checks | Where-Object passed -EQ $false).Count
    $result.cleanup = @{status='NO_DISPOSABLE_OUTPUTS';generatedSourceCopies=0;executables=0
        purpose='Only this lightweight result is written; original source is never copied into build or Git.'}
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $outRoot 'result.json') -Encoding utf8NoBOM
}
[pscustomobject]$result | Select-Object projectile_id,issue_id,status,checked,failed,issueClosureEligible,error | ConvertTo-Json
if ($result.status -cne 'PASS_SOURCE_ONLY') { exit 1 }
