param()

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$hash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
if ((Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash -ne $hash) {
    throw 'Build and deployed DLL differ; deploy before recording a candidate.'
}
$protocolText = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerProtocol.cs') -Raw
$recoveryText = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerRecoveryState.cs') -Raw
$protocol = [regex]::Match($protocolText, 'public const byte Revision = (\d+);').Groups[1].Value
$recovery = [regex]::Match($recoveryText, 'private const ushort RecoveryFormat = (\d+);').Groups[1].Value
if (-not $protocol -or -not $recovery) { throw 'Could not read protocol or recovery revision.' }

. (Join-Path $PSScriptRoot 'test_input_index.ps1')
$files = @(
    Get-EtgmSourceFile (Join-Path $project 'src')
    Get-ChildItem -LiteralPath (Join-Path $project 'docs\lobby-v1\assets\sprites') -Filter '*.png' -File
    Get-ChildItem -LiteralPath (Join-Path $project 'docs\lobby-v1\assets\browser-sprites') -Filter '*.png' -File
    Get-Item -LiteralPath (Join-Path $project 'build_and_run.ps1')
)
$inputs = @(
    foreach ($file in $files) {
        [ordered]@{
            path = $file.FullName.Substring($game.Length + 1).Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
    }
)
$id = 'lobby-' + $hash.Substring(0, 12).ToLowerInvariant() + '-p' + $protocol
$output = Join-Path $project ('build\candidates\' + $id + '.json')
if (Test-Path -LiteralPath $output) { throw "Candidate already recorded: $output" }
$profile = [ordered]@{
    schema = 1
    candidateId = $id
    protocol = [int]$protocol
    recovery = [int]$recovery
    productSha256 = $hash
    createdUtc = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    note = 'Lobby v1.3 gaps: visibility switch, create cancel, adaptive panels, reconnect hold, exclusive-work gate'
    inputs = $inputs
}
$profile | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $output -Encoding UTF8
Write-Output $output
