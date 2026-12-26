$admissionHistory = [ordered]@{
    '409' = 'f8c5ec0ae7de'
    '410' = 'd8493faa7c6b4450ca73ed84573b043982699157'
    '411' = '83d32649029da3411f43ab8a0eb33fefd4ee0f40'
    '412' = '6ebf78248'
    '413' = 'c056176f6'
    '414' = 'f938c7ca9'
    '415' = '1975ad01e'
}
$admissionSamples = @($admissionHistory.Keys) + 'Current'
$wire = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../src/Networking/EtgMultiplayerProtocol.cs') -Raw
$currentGeneration = [int][regex]::Match($wire, 'public const int CompatibilityRevision = (\d+);').Groups[1].Value
if ($currentGeneration -le [int]($admissionHistory.Keys | Select-Object -Last 1)) { throw 'Candidate must be newer than the historical admission samples' }
