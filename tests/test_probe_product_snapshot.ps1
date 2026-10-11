$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\probe-product-snapshot-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$text = [IO.File]::ReadAllText($source)
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($source, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'Product runner parse failed' }
$selection = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
    $node.Left.Extent.Text -eq '$product' -and $node.Right.Extent.Text.Contains('$ProductPath')
}, $true))
if ($selection.Count -ne 1) { throw 'Candidate product selection is not unique' }
$select = [scriptblock]::Create($selection[0].Extent.Text)
$ProductPath = ''
. $select
if ($product -ne (Join-Path $project 'build\EtgMultiplayerMod.dll')) { throw 'Default product path changed' }
$ProductPath = Join-Path $run 'candidate [127].dll'
[IO.File]::WriteAllBytes($ProductPath, [byte[]](7,8,9))
. $select
if ($product -ne (Resolve-Path -LiteralPath $ProductPath).Path) { throw 'Explicit candidate not selected literally' }
$ProductPath = Join-Path $run 'missing.dll'
$rejected = $false
try { . $select } catch { $rejected = $true }
if (-not $rejected) { throw 'Missing explicit candidate accepted' }
$matches = [regex]::Matches($text, '(?ms)^    # One frozen product.*?^    \$refs \+= "-r:\$product"')
if ($matches.Count -ne 1) { throw 'Product snapshot extraction mismatch' }
$code = $matches[0].Value
function Test-Snapshot([string]$Name, [string]$Code) {
    $folder = Join-Path $run $Name
    $inputs = Join-Path $folder 'inputs'
    $null = New-Item -ItemType Directory -Path $inputs
    $product = Join-Path $folder 'EtgMultiplayerMod.dll'
    $shared = $product
    [IO.File]::WriteAllBytes($shared, [byte[]](1,2,3,4,5))
    $expected = (Get-FileHash -LiteralPath $shared).Hash
    $sourceHashes = [ordered]@{}
    $refs = @()
    . ([scriptblock]::Create($Code))
    if ($product -ne (Join-Path $inputs 'EtgMultiplayerMod.dll')) { throw 'Product not rebound to frozen input' }
    if ($refs.Count -ne 1 -or $refs[0] -ne "-r:$product") { throw 'Compilation does not use frozen product' }
    [IO.File]::WriteAllBytes($shared, [byte[]](9,8,7,6,5))
    if ((Get-FileHash -LiteralPath $product).Hash -ne $expected -or $sourceHashes['EtgMultiplayerMod.dll'] -ne $expected) {
        throw 'Later shared build changed frozen identity'
    }
    foreach ($role in @('A','B')) {
        $deploy = Join-Path $folder $role
        $null = New-Item -ItemType Directory -Path $deploy
        Copy-Item -LiteralPath $product -Destination $deploy
        if ((Get-FileHash -LiteralPath (Join-Path $deploy 'EtgMultiplayerMod.dll')).Hash -ne $expected) {
            throw 'Role deployment does not match snapshot'
        }
    }
}
Test-Snapshot 'baseline' $code
$failure = ''
try { Test-Snapshot 'shared-path-mutant' $code.Replace("`$product = Join-Path `$inputs 'EtgMultiplayerMod.dll'", '') }
catch { $failure = $_.Exception.Message }
if ($failure -ne 'Product not rebound to frozen input') { throw 'Shared-build identity mutation escaped detection' }
foreach ($required in @('Copy-Item -LiteralPath $product,$fixture -Destination "$bep\plugins"',
    'productHash=(Get-FileHash -LiteralPath $product).Hash;',
    'throw "Deployed product differs from frozen input: $role"')) {
    if (-not $text.Contains($required)) { throw "Frozen product integration missing: $required" }
}
@($source, $PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
"PROBE_PRODUCT_SNAPSHOT PASS shared rebuild isolated; compilation and A/B deployment bound; mutation rejected" |
    Tee-Object -FilePath (Join-Path $run 'result.log')
Write-Output "PROBE-PRODUCT-SNAPSHOT-EVIDENCE $run"
