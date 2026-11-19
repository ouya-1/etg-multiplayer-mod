param([switch]$Mutations, [switch]$ExpectScopeRegression, [switch]$ExpectInventoryRegression)
$ErrorActionPreference = 'Stop'
if ($ExpectScopeRegression -or $ExpectInventoryRegression) {
    throw 'Historical regression switches belong to the frozen pre-1267 fixture. Use -Mutations for current production.'
}
& (Join-Path $PSScriptRoot 'test_crest_offering.ps1') -Mutations:$Mutations
