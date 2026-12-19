param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1.' }
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project "build\next-round\r1-authoring-$stamp" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $output.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round.' }
if (Test-Path -LiteralPath $output) { throw "Existing authoring evidence preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$compileRun = Join-Path $project "build\four-player\r1-authoring-$stamp"
$infra = 'INVALID'
$reason = ''
$templateResult = 'NOT_RUN'
function Write-NewText([string]$Path, [string]$Text) {
    $file = New-Object IO.FileStream($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($Text)
        $file.Write($bytes, 0, $bytes.Length)
    } finally { $file.Dispose() }
}
try {
    $lines = & "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive `
        -ExecutionPolicy Bypass -File (Join-Path $project 'etg-test-lab\probes\run_r1_dungeon.ps1') `
        -CompileOnly -CaseSet references -OutputDirectory $compileRun 2>&1
    $code = $LASTEXITCODE
    Write-NewText (Join-Path $output 'preflight.log') ($lines -join "`n")
    $lines | Write-Output
    if ($code -ne 0) { throw "Authoring/fixture preflight failed; preserved at $compileRun" }
    $manifest = @(Import-Csv -LiteralPath (Join-Path $compileRun 'inputs\candidate-manifest.csv'))
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.Path).Hash -ne $item.SHA256) { throw "Input changed: $($item.Item)" }
    }
    $sourceList = Join-Path $project 'etg-test-lab\probes\r1-fixture-sources.txt'
    $sources = @(Get-Content -LiteralPath $sourceList | Where-Object { $_ -and -not $_.StartsWith('#') } |
        ForEach-Object { Join-Path $compileRun "inputs\etg-test-lab\probes\$_" })
    $templatePath = Join-Path $compileRun 'inputs\templates\R1Case.cs.template'
    $template = (Get-Content -LiteralPath $templatePath -Raw).Replace('__CASE_ID__','T01-90').Replace('__METHOD__','R1TemplateProof')
    $generated = Join-Path $output 'TemplateProof.cs'
    Write-NewText $generated $template
    $references = @($manifest | Where-Object {
        $_.Item -like 'game\EtG_Data\Managed\*.dll' -or
        $_.Item -in @('product','game\BepInEx\core\BepInEx.dll','game\BepInEx\core\0Harmony.dll')
    } | ForEach-Object { '-r:' + $_.Path })
    $probe = Join-Path $output 'R1TemplateSyntaxProbe.dll'
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $compile = & $compiler -nologo -codepage:65001 -noconfig -nostdlib+ -target:library -langversion:5 `
        "-out:$probe" @sources $generated @references 2>&1
    $code = $LASTEXITCODE
    Write-NewText (Join-Path $output 'template-compile.log') ($compile -join "`n")
    if ($code -ne 0) { throw "Template did not compile against the real fixture: $compile" }
    Copy-Item -LiteralPath (Join-Path $compileRun 'inputs\case-catalog.json') -Destination (Join-Path $output 'case-catalog.json')
    Copy-Item -LiteralPath (Join-Path $compileRun 'inputs\authoring-validation.tsv') -Destination (Join-Path $output 'registrations.tsv')
    Get-FileHash -LiteralPath $PSCommandPath,$sourceList,$templatePath,$generated,$probe -Algorithm SHA256 |
        Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
    $templateResult = 'PASS'
    $infra = 'PASS'
}
catch { $reason = $_.Exception.Message }
finally {
    Write-NewText (Join-Path $output 'result.json') ([pscustomobject]@{
        schema=1; infraResult=$infra; productResult='NOT_RUN'; gameLaunched=$false
        templateSyntax=$templateResult; templateLoaded=$false; preflight=$compileRun; reason=$reason
    } | ConvertTo-Json)
}
Write-Output "R1_AUTHORING $infra template=$templateResult gameLaunched=False $output"
if ($infra -ne 'PASS') { Write-Output $reason; exit 2 }
