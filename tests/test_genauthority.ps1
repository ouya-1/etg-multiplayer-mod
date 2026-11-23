$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\genauthority-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerGenerationAuthority.cs'
$barrierSource = Join-Path $project 'src\EtgMultiplayerLayoutBarrier.cs'
$body = [IO.File]::ReadAllText($source)
$barrierBody = [IO.File]::ReadAllText($barrierSource)
$pieces = New-Object 'System.Collections.Generic.List[string]'
$pieces.Add('using System; using System.Collections.Generic; using System.Text; public partial class Product {')
foreach ($name in @('EncodeGenAuthoritySnapshot','DecodeGenAuthoritySnapshot','ComputeGenAuthSha256')) {
    $mm = [regex]::Matches($body, '(?ms)^        private static [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($mm.Count -ne 1) { throw "Method extraction mismatch: $name (found $($mm.Count))" }
    # 提取的是 private 方法体；fixture 跨类调用需可见性，故把首行 private 提升为 public（仅测试副本）。
    [string]$raw = $mm[0].Value
    $methodText = [regex]::Replace($raw, '(?m)^        private static', '        public static')
    $pieces.Add($methodText)
}
foreach ($name in @('ClientHasGenAuthorityForCurrentFloor','GenAuthorityTryOverride')) {
    $mm = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($mm.Count -ne 1) { throw "Method extraction mismatch: $name (found $($mm.Count))" }
    [string]$raw = $mm[0].Value
    $methodText = [regex]::Replace($raw, '(?m)^        private ', '        public ')
    $pieces.Add($methodText)
}
$diagMatch = [regex]::Matches($barrierBody, '(?ms)^        private static void GenDiagRecord\([^\r\n]*\).*?^        \}')
if ($diagMatch.Count -ne 1) { throw "Method extraction mismatch: GenDiagRecord (found $($diagMatch.Count))" }
$pieces.Add([regex]::Replace($diagMatch[0].Value, '(?m)^        private static', '        public static'))
$pieces.Add('}')
$extracted = Join-Path $run 'GenAuthProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'GenAuthorityTests.cs'
$exe = Join-Path $run 'GenAuthorityTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'GenAuthority test compilation failed.' }
@($source,$fixture,$PSCommandPath,$extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding UTF8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "GenAuthority regression failed: $run" }
Write-Output "GENAUTHORITY_EVIDENCE $run"
