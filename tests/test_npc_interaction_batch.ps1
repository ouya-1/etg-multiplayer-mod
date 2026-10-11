param([switch]$BuildOnlyAfterTests)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\npc-interaction-batch-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @('src/EtgMultiplayerCrestConversation.cs', 'src/EtgMultiplayerNpcInteraction.cs',
    'tests/NpcInteractionBatchTests.cs') | ForEach-Object { Join-Path $project $_ }
$inputPaths = $sources + @($PSCommandPath, (Join-Path $project 'decompiled/GameUIRoot.cs'),
    (Join-Path $project 'decompiled/CrestDoorController.cs'),
    (Join-Path $project 'src/EtgMultiplayerPickups.cs'), (Join-Path $project 'src/EtgMultiplayerMod.cs'))
$inputs = @($inputPaths | ForEach-Object { [ordered]@{path=$_; sha256=(Get-FileHash -LiteralPath $_).Hash} })
# Exact brace-delimited extraction: these methods contain no brace-bearing strings.
$native = Get-Content -LiteralPath (Join-Path $project 'decompiled/GameUIRoot.cs') -Raw
function Extract([string]$signature) {
    $start = $native.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $native.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "NATIVE_SIGNATURE_NOT_UNIQUE: $signature"
    }
    $open = $native.IndexOf('{', $start)
    $depth = 0
    for ($i=$open; $i -lt $native.Length; $i++) {
        if ($native[$i] -eq '{') { $depth++ }
        if ($native[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $native.Substring($start, $i-$start+1) }
        }
    }
    throw "NATIVE_METHOD_UNTERMINATED: $signature"
}
$display = Extract 'public bool DisplayPlayerConversationOptions(PlayerController interactingPlayer, string[] responses)'
$response = Extract 'public bool GetPlayerConversationResponse(out int responseIndex)'
$display = $display.Replace('DisplayPlayerConversationOptions(', 'NativeDisplay(').
    Replace('targetVisible: false, permanent: false,', 'false, false,')
$native = Get-Content -LiteralPath (Join-Path $project 'decompiled/CrestDoorController.cs') -Raw
$transition = Extract 'private void HandleGoToCathedral(SpeculativeRigidbody specRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)'
$transition = $transition.Replace('targetVisible: false, permanent: false,', 'false, false,')
$generated = Join-Path $out 'NativeConversationFields.cs'
("public partial class GameUIRoot {`n$display`n$response`n}`npublic partial class CrestDoorController {`n$transition`n}") |
    Set-Content -LiteralPath $generated -Encoding utf8
$exe = Join-Path $out 'NpcInteractionBatchTests.exe'
$compile = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" '-nologo' '-utf8output' '-langversion:5' "-out:$exe" @sources $generated 2>&1 | Out-String
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw "NPC_BATCH_COMPILE_FAILED: $out`n$compile" }
$log = & $exe 2>&1 | Out-String
$code = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
$mismatches = @($inputs | Where-Object { (Get-FileHash -LiteralPath $_.path).Hash -ne $_.sha256 })
$pass = $code -eq 0 -and $log.Contains('NPC-BATCH checks=') -and $log.Contains('failures=0') -and $mismatches.Count -eq 0
[ordered]@{passed=$pass; exitCode=$code; inputs=$inputs; inputMismatches=$mismatches; nativeUnityExecution=$false;
    nativeDisplayAndResponseBodies=$true; nativeCrestTransitionBody=$true;
    realHarmonyInstallation=$false; simulatedCoroutineScheduling=$true;
    nativeInventoryAndPersistence=$false} | ConvertTo-Json -Depth 8 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host $log
if (!$pass) { throw "NPC_BATCH_FAILED: $out" }
if ($BuildOnlyAfterTests) {
    Push-Location $project
    try { & (Join-Path $project 'build_and_run.ps1') -BuildOnly } finally { Pop-Location }
}
Write-Host "PASS NPC batch $out"
