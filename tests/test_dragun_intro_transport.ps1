$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build\dragun-intro-transport-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerDragunIntroTransport.cs','src\EtgMultiplayerDragunIntroWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs','tests\DragunIntroTransportTests.cs',
    'src\EtgMultiplayerDragunIntroCapture.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $root $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$integration = foreach ($name in @('EtgMultiplayerMod.cs','EtgMultiplayerWorld.cs','EtgMultiplayerTransportPolicy.cs')) {
    $copy = Join-Path $out $name
    Copy-Item -LiteralPath (Join-Path $root "src/$name") -Destination $copy
    [pscustomobject]@{ name=$name; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$integration | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'integration-inputs.json') -Encoding utf8
$main = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerMod.cs') -Raw
foreach ($contract in @('TickDragunIntroCaptures();','TickDragunIntroStreams();',
    'ClearDragunIntroCaptures();','ClearDragunIntroStreams();',
    '|| type == DragunIntroWire.Message',
    'else if (type == DragunIntroWire.Message) { if (IsClient) HandleDragunIntro(data); }',
    'return DragunIntroWire.Valid(data, ProtocolRevision);')) {
    if (-not $main.Contains($contract)) { throw "Dragun integration missing: $contract" }
}
$world = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerWorld.cs') -Raw
$policy = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerTransportPolicy.cs') -Raw
if (-not $world.Contains('|| type == DragunIntroWire.Message')) { throw 'Dragun world envelope integration missing' }
# The audited row gained an optional message label after this check was written. Keep the stable
# prefix and add explicit assertions for the label and the audited tail, so coverage stays the same
# or stronger than the original whole-literal compare (never weaker).
if (-not ($policy -match 'Row\(0xBB, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited')) {
    throw 'Dragun transport policy integration missing'
}
if (-not ($policy -match 'Row\(0xBB, ChannelId\.State, DeliveryKind\.UnreliableNoDelay, TransportPolicySource\.Audited, "MsgDragunIntro"\)')) {
    throw 'Dragun transport policy message label missing'
}
if (-not ($policy -match 'TransportPolicySource\.Audited[,)]')) {
    throw 'Dragun transport policy audited tail missing'
}
'DRAGUN-INTEGRATION checks=10' | Tee-Object -FilePath (Join-Path $out 'integration.txt')
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro transport compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro transport test failed' }

$transport = (Get-Content -LiteralPath $inputs[0].snapshot -Raw) -replace "`r`n", "`n"
$mutations = @(
    @('transport-refresh-freshness',
        'DragunIntroWire.Frame frame = stream.Assembler.Accept(data, ProtocolRevision);',
        'stream.FreshUntil = Time.unscaledTime + DragunIntroFreshSeconds; DragunIntroWire.Frame frame = stream.Assembler.Accept(data, ProtocolRevision);',
        'cannot refresh freshness'),
    @('transport-drop-tombstone',
        "            if (stream.Closed) return;`n            DragunIntroWire.Frame frame",
        "            DragunIntroWire.Frame frame",
        'closed owner rejects newer packets'),
    @('transport-dispose-on-end',
        "            if (frame.Ended)`n            {`n                stream.Closed = true;`n                DisposeDragunIntroView(stream);`n            }",
        "            if (frame.Ended)`n            {`n                stream.Closed = true;`n            }",
        'FAIL'),
    @('transport-draw-once',
        'if (stream.LastDrawnSequence == stream.Frame.Sequence) return false;',
        'if (false) return false;',
        'drawn only once'),
    @('transport-authoritative-room',
        '!DragunIntroReplicaInRoom(state, gameManager.PrimaryPlayer.CurrentRoom)',
        'false',
        'authoritative room'),
    @('transport-actor-replacement',
        'else if (!object.ReferenceEquals(stream.Actor, actor))',
        'else if (false)',
        'replacement is rejected'),
    @('transport-tombstone', 'if (IsEnemyTombstoned(id)) return;', 'if (false) return;', 'tombstone takes no owner capacity')
)
foreach ($mutation in $mutations) {
    if (!$transport.Contains($mutation[1])) { throw "Mutation target absent: $($mutation[0])" }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    $transport.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $mutant -Encoding utf8
    $mutantExe = Join-Path $out ($mutation[0] + '.exe')
    $others = @($inputs.snapshot | Where-Object { $_ -ne $inputs[0].snapshot })
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$mutantExe" $mutant @($others)
    if ($LASTEXITCODE -ne 0) { throw "Mutant compilation failed: $($mutation[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($mutation[3])) { throw "Mutant not detected as expected: $($mutation[0]): $output" }
}
$capture = Get-Content -LiteralPath $inputs[6].snapshot -Raw
$captureMutations = @(
    @('capture-replacement', 'state.actor != old.actor', 'false', 'capture replacement ends exactly once'),
    @('capture-closed', '&& !capture.closed && CanCreateEnemyDummies()', '&& CanCreateEnemyDummies()', 'closed capture cannot reopen'),
    @('capture-bound', 'if (dragunIntroCaptures.Count >= 32) continue;', 'if (false) continue;', 'capture owner capacity'),
    @('capture-world', 'if (!CanCreateEnemyDummies()) return;', 'if (false) return;', 'unavailable world admits no capture'),
    @('capture-rate', 'now < capture.sendAt', 'false', 'capture sample interval')
)
foreach ($mutation in $captureMutations) {
    if (!$capture.Contains($mutation[1])) { throw "Mutation target absent: $($mutation[0])" }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    $capture.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $mutant -Encoding utf8
    $mutantExe = Join-Path $out ($mutation[0] + '.exe')
    $others = @($inputs.snapshot | Where-Object { $_ -ne $inputs[6].snapshot })
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$mutantExe" $mutant @($others)
    if ($LASTEXITCODE -ne 0) { throw "Mutant compilation failed: $($mutation[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($mutation[3])) { throw "Mutant not detected as expected: $($mutation[0]): $output" }
}
"MUTANTS $($mutations.Count) detected"
"CAPTURE MUTANTS $($captureMutations.Count) detected"
"EVIDENCE $out"
exit 0
