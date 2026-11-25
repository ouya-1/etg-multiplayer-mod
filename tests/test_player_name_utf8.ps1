param([string]$SourceDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-player-name-utf8-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; runs = $run.Runs
    boundary = 'Actual name sanitizer and packet builder; local name/role/slot are boundary inputs. No Steam persona lookup or Unity UI.' }
$failure = $null
try {
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerNames.cs'))
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('SanitizePlayerName', 'BuildPlayerNamePacket')) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]+\b' + $name + '\([^\r\n]*\)\r?\n        \{.*?^        \}')
        if ($matches.Count -ne 1) { throw "Product method extraction failed: $name" }
        $members.Add($matches[0].Value)
    }
    foreach ($name in @('PlayerNameMaxBytes', 'MsgPlayerName')) {
        $matches = [regex]::Matches($source, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]*;')
        if ($matches.Count -ne 1) { throw "Product constant extraction failed: $name" }
        $members.Add($matches[0].Value)
    }
    $mod = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerMod.cs'))
    $magic = [regex]::Match($mod, '(?m)^        private const [^\r\n]*\bMagic = [^;]*;')
    $protocol = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerProtocol.cs'))
    $revision = [regex]::Match($protocol, '(?m)^        public const byte Revision = [^;]*;')
    $identity = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerIdentity.cs'))
    $alias = [regex]::Match($identity, '(?m)^        private const byte ProtocolRevision = [^;]*;')
    if (-not $magic.Success -or -not $revision.Success -or -not $alias.Success) { throw 'Product protocol constants missing.' }
    $members.Add($magic.Value)
    $members.Add($alias.Value)
    $slice = Join-Path $run.Scratch 'PlayerNameProduct.cs'
    [IO.File]::WriteAllText($slice, "using System; using System.Text; namespace EtgMultiplayer { public static class WireProtocol {" +
        $revision.Value + "} public partial class EtgMultiplayerPlugin {" + ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'PlayerNameUtf8Tests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), $slice, (Join-Path $PSScriptRoot 'PlayerNameUtf8Tests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw 'Name regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'PLAYER_NAME_UTF8 checks=72 failures=0') { throw 'Name regression failed.' }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
