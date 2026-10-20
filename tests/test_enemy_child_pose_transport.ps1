$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/enemy-child-pose-transport-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$paths = @('src/EtgMultiplayerEnemyChildPoseWire.cs', 'tests/EnemyChildPoseTransportTests.cs',
    'tests/test_enemy_child_pose_transport.ps1')
foreach ($path in $paths) { Copy-Item -LiteralPath (Join-Path $root $path) -Destination $out }
$inputs = @(Get-ChildItem -LiteralPath $out -File)
$inputs | Get-FileHash | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$wire = Join-Path $out 'EtgMultiplayerEnemyChildPoseWire.cs'
$tests = Join-Path $out 'EnemyChildPoseTransportTests.cs'
$exe = Join-Path $out 'test.exe'
& $csc -nologo -langversion:5 "-out:$exe" $wire $tests
if ($LASTEXITCODE -ne 0) { throw 'enemy-child-pose transport compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'enemy-child-pose transport regression failed' }
$original = [IO.File]::ReadAllText($wire)
$mutations = @(
    @{ Name='count-cap'; From='if (count <= 0 || count > MaxRecords) return false;'; To='if (count <= 0) return false;' },
    @{ Name='strict-length'; From='if (data.Length != HeaderSize + RecordSize * count) return false;'; To='' },
    @{ Name='flag-mask'; From='if ((data[off + FlagsOffset] & ~KnownFlags) != 0) return false;'; To='' },
    @{ Name='seq-zero'; From='if (BitConverter.ToUInt32(data, off + SeqOffset) == 0) return false;'; To='' },
    @{ Name='header-reserved'; From='if (data[ReservedOffset] != 0) return false;'; To='' },
    @{ Name='unknown-child'; From='if (!TryGetChildName(BitConverter.ToUInt32(data, off + ChildHashOffset), out ignored)) return false;'; To='' },
    @{ Name='record-pad'; From='if (data[off + PadOffset] != 0) return false;'; To='' }
)
foreach ($mutation in $mutations) {
    if (-not $original.Contains($mutation.From)) { throw "Missing enemy-child-pose mutation: $($mutation.Name)" }
    $file = Join-Path $out ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($file, $original.Replace($mutation.From, $mutation.To))
    $program = Join-Path $out ($mutation.Name + '.exe')
    & $csc -nologo -langversion:5 "-out:$program" $file $tests
    if ($LASTEXITCODE -ne 0) { throw "enemy-child-pose mutation did not compile: $($mutation.Name)" }
    $start = [Diagnostics.ProcessStartInfo]::new($program)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    $text = $process.StandardOutput.ReadToEnd() + $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $code = $process.ExitCode
    $process.Dispose()
    $text | Set-Content -LiteralPath (Join-Path $out ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains('FAIL ')) { throw "enemy-child-pose mutation survived: $($mutation.Name)" }
}
function Count-Of([string]$text, [string]$needle) {
    $n = 0; $i = 0
    while (($i = $text.IndexOf($needle, $i, [StringComparison]::Ordinal)) -ge 0) { $n++; $i += $needle.Length }
    return $n
}
$mod = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerTransportPolicy.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayProbe.cs'))
$runner = [IO.File]::ReadAllText((Join-Path $root 'tests/run_real_play_probe.ps1'))
$arena = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayProjectileInstanceArena.cs'))
$opcode = [IO.File]::ReadAllText((Join-Path $root 'tests/test_opcode_reachability.ps1'))
$wiring = @(
    @('mod-broadcast', (Count-Of $mod 'BroadcastEnemyChildPose(alive);'), 1),
    @('mod-dispatch', (Count-Of $mod 'else if (type == EnemyChildPoseWire.Message) { if (IsClient) HandleEnemyChildPose(data); }'), 1),
    @('mod-case', (Count-Of $mod 'case EnemyChildPoseWire.Message:'), 1),
    @('mod-validate', (Count-Of $mod 'return EnemyChildPoseWire.Validate(data, ProtocolRevision);'), 1),
    @('mod-budget', (Count-Of $mod '|| type == EnemyChildPoseWire.Message;'), 1),
    @('world-envelope', (Count-Of $world '|| type == EnemyChildPoseWire.Message'), 1),
    @('policy-row', (Count-Of $policy 'Row(0xC6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyChildPose")'), 1),
    @('probe-install', (Count-Of $probe 'InstallDynamitePartsPoseDiagnostics(observation);'), 1),
    @('probe-observe', (Count-Of $probe 'if (DynamitePartsPoseMode) ObserveDynamitePartsPoseFrame();'), 1),
    @('probe-checks', (Count-Of $probe 'else if (DynamitePartsPoseMode) yield return DynamitePartsPoseChecks();'), 1),
    @('runner-instance-id', (Count-Of $runner "'dynamite-parts-pose'"), 3),
    @('runner-source', (Count-Of $runner "'DynamitePartsPoseInstance.cs'"), 2),
    @('arena-const', (Count-Of $arena 'public const string DynamitePartsPoseInstanceId = "dynamite-parts-pose";'), 1),
    @('arena-admission', (Count-Of $arena 'new Admission(DynamitePartsPoseInstanceId, Default),'), 1),
    @('opcode-delta', (Count-Of $opcode "0xC6 = 'State'"), 1)
)
foreach ($check in $wiring) {
    if ($check[1] -ne $check[2]) { throw "Missing or duplicated #193 wiring: $($check[0]) got=$($check[1]) want=$($check[2])" }
}
[ordered]@{passed=$true; mutationsCaught=$mutations.Count; wiringChecks=$wiring.Count;
    nativeNetworkExecution=$false; clientRenderingImplemented=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
Write-Output "ENEMY-CHILD-POSE-TRANSPORT PASS out=$out mutations=$($mutations.Count) wiring=$($wiring.Count)"
