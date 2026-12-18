# Current checkout only. Never translate a historical rev:path with this map.
. (Join-Path $PSScriptRoot '../../../offline/Session/session_authority_projection.ps1')
$lifeSources = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($unit in Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../../src')) {
    if (!$lifeSources.TryAdd($unit.Name, $unit.FullName)) {
        throw "Duplicate src leaf $($unit.Name): $($lifeSources[$unit.Name]), $($unit.FullName)"
    }
}
function Get-LifePath([string]$Part) {
    $leaf = "EtgMultiplayer$Part.cs"
    if (!$lifeSources.ContainsKey($leaf)) { throw "Missing src leaf $leaf" }
    $lifeSources[$leaf]
}
function Get-LifeAuthority {
    $directory = Split-Path -Parent (Get-LifePath SessionAuthorityCore)
    if ($directory -ne (Split-Path -Parent (Get-LifePath SessionAuthorityAccess))) {
        throw 'SessionAuthorityCore and Access must share the projection directory'
    }
    Get-SessionAuthorityProjection $directory
}
function Get-LifeRecoveryGate {
    # Same nested core as test_v8_r3_client_recovery_gate -ProjectionOnly.
    $source = [IO.File]::ReadAllText((Get-LifePath ClientRecoveryGateCore))
    $core = $source.Substring($source.IndexOf('private sealed class ClientRecoveryGateCore'))
    $core.Substring(0, $core.LastIndexOf('    }'))
}
