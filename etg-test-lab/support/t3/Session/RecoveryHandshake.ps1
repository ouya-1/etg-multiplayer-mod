# Intentionally retain all trivia inside the K6 handshake snapshots, including
# the indentation of the next declaration. The live intervals also feed R26A.
function Get-SessionInterval($Type, [string]$Start, [string]$Before) {
    Get-T3Span (Get-T3Node $Type $Start) (Get-T3Node $Type $Before) -BeforeLast
}
$handshakeLayout = @(
    @{ Start='ReconnectBits'; Live='ReconnectBits'; Before='RecoveryInput' }
    @{ Start='clientRecoveryHandshake'; Live='pendingRecoveryHandshakePacket'; Before='ClientRecoveryBlocked' }
)
$recoveryGate = Get-T3Members ClientRecoveryGateCore 'ClientRecoveryGateCore clientRecoveryGate
    clientRecoveryRequired pendingClientJournal clientRecoveryHandshake'
