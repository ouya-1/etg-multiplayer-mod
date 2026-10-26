$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\projectile-descriptor-terminal-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'csc.exe is missing.' }
$source = Join-Path $project 'src\EtgMultiplayerProjectileDescriptor.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileDescriptorTerminalTests.cs'
foreach ($file in @($source, $fixture)) { if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw ("Missing input: " + $file) } }
$exe = Join-Path $run 'ProjectileDescriptorTerminalTests.exe'
& $csc -nologo -noconfig -codepage:65001 -langversion:5 -target:exe -r:System.dll -r:System.Core.dll "-out:$exe" $source $fixture
if ($LASTEXITCODE -ne 0) { throw 'Descriptor terminal compilation failed.' }
$output = & $exe 2>&1 | Out-String
[IO.File]::WriteAllText((Join-Path $run 'positive.log'), $output)
Write-Output $output.Trim()
if ($LASTEXITCODE -ne 0) { throw 'Descriptor terminal suite exited nonzero.' }
if (-not $output.Contains('PROJECTILE_DESCRIPTOR_TERMINAL PASS')) { throw 'Descriptor terminal suite did not PASS.' }
# Mutations: each removes one admission the fixture asserts, and must be caught by name.
$mutations = @(
    @{ Name = 'accept-kind-4'; Before = 'if (entry.kind > 3) { error = CatalogError.EntryRange; return false; }';
        After = 'if (entry.kind > 4) { error = CatalogError.EntryRange; return false; }';
        Expected = 'FAIL kind 4 rejected' },
    @{ Name = 'override-source-ignored'; Before = 'Source = kind == 0 || kind == 3 ? (source ?? string.Empty) : string.Empty;';
        After = 'Source = kind == 0 ? (source ?? string.Empty) : string.Empty;';
        Expected = 'FAIL same gun id on another owner cannot share override resource' },
    @{ Name = 'drop-guid-length'; Before = 'packet[offset + 5] = (byte)guid.Length;';
        After = 'packet[offset + 5] = 0;';
        Expected = 'FAIL kind 3 descriptor round trip' }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($source)
    if (-not $original.Contains($mutation.Before)) { throw ('Mutation target missing: ' + $mutation.Name) }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -noconfig -codepage:65001 -langversion:5 -target:exe -r:System.dll -r:System.Core.dll "-out:$mutantExe" $mutant $fixture
    if ($LASTEXITCODE -ne 0) { throw ('Mutation compilation failed: ' + $mutation.Name) }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $mutantOutput = @(& $mutantExe 2>&1)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $previous
    $text = $mutantOutput -join "`n"
    [IO.File]::WriteAllText((Join-Path $run ($mutation.Name + '.log')), $text)
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw ('Mutation not detected: ' + $mutation.Name) }
    Write-Output ('MUTATION-REJECTED ' + $mutation.Name)
}
@($source, $fixture, $PSCommandPath, $exe) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output ('PROJECTILE-DESCRIPTOR-TERMINAL-EVIDENCE ' + $run)
