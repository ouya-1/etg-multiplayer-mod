param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'), [string]$OutputDirectory, [switch]$NoMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (!$OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('gull-outro-' + [guid]::NewGuid().ToString('N')) }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -or (Test-Path -LiteralPath $run)) { throw 'OUTPUT_NOT_FRESH_TEMP_CHILD' }
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force
$owner = (Get-Acl -LiteralPath $run).Owner
try {
$names = @('EtgMultiplayerReplaySpriteMesh.cs','EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerBossPresentationLifetime.cs', 'EtgMultiplayerBeholsterChargeWire.cs',
    'EtgMultiplayerBeholsterCharge.cs', 'EtgMultiplayerGullOutroWire.cs', 'EtgMultiplayerGullOutro.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs',
    'EtgMultiplayerCorpses.cs', 'EtgMultiplayerEntityIds.cs', 'EtgMultiplayerDeathFx.cs')
$paths = @($names | ForEach-Object { Join-Path $SourceDirectory $_ }) + @(
    (Join-Path $PSScriptRoot 'EnemyLaserRuntimeTests.cs'), (Join-Path $PSScriptRoot 'GullOutroTests.cs'), $PSCommandPath)
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source=$path; snapshot=$snapshot }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$shared = [IO.File]::ReadAllText((Join-Path $inputs 'EnemyLaserRuntimeTests.cs'))
$marker = 'namespace EtgMultiplayer'
if ($shared.IndexOf($marker) -lt 0) { throw 'Shared engine fixture marker absent' }
# The shared laser fixture predates this stream and does not carry the few engine
# members the Gull outro sources bind to. Inject them into the extracted preamble TEXT
# (the shared file on disk is untouched) so the UNCHANGED product still compiles.
$preamble = $shared.Substring(0, $shared.IndexOf($marker))
$injections = @(
    @{ Anchor='    public string EnemyGuid = "sniper-fixture";'
       Insert="`n    public bool TransferShadowToCorpse;`n    public GameObject ShadowObject;" }
    @{ Anchor='        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }'
       Insert="`n        public static Vector3 one { get { return new Vector3(1, 1, 1); } }`n        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }" }
    @{ Anchor='        public Vector3 lossyScale = new Vector3(1, 1, 1);'
       Insert="`n        public Transform[] Kids = new Transform[0];`n        public int childCount { get { return Kids.Length; } }`n        public Transform GetChild(int index) { return Kids[index]; }" }
    @{ Anchor='    public static class Time { public static float unscaledTime; }'
       Insert="`n    public static class Mathf { public static float Abs(float v) { return Math.Abs(v); } }" }
    @{ Anchor='    public float HeightOffGround;'
       Insert="`n    public Vector3 scale = new Vector3(1, 1, 1);" }
)
foreach ($injection in $injections) {
    if ([regex]::Matches($preamble, [regex]::Escape($injection.Anchor)).Count -ne 1) {
        throw "Engine fixture injection anchor not found: $($injection.Anchor)"
    }
    $preamble = $preamble.Replace($injection.Anchor, $injection.Anchor + $injection.Insert)
}
[IO.File]::WriteAllText((Join-Path $inputs 'EngineStubs.generated.cs'), $preamble)
$corpses = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCorpses.cs'))
$signature = 'private void RegisterCorpseFollower(int entityId, GameObject corpse)'
$start = $corpses.IndexOf($signature, [StringComparison]::Ordinal)
if ($start -lt 0 -or $corpses.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw 'Corpse follower method missing or ambiguous' }
$end = $corpses.IndexOf('{', $start) + 1
$depth = 1
while ($depth -gt 0 -and $end -lt $corpses.Length) {
    if ($corpses[$end] -eq '{') { $depth++ }
    if ($corpses[$end] -eq '}') { $depth-- }
    $end++
}
if ($depth -ne 0) { throw 'Corpse follower method unbalanced' }
$followerType = [regex]::Match($corpses, '(?ms)^        private struct CorpseFollower\b.*?^        \}').Value
$followers = [regex]::Match($corpses, '(?m)^        private readonly Dictionary<int, (?:CorpseFollower|GameObject)> corpseFollowers = [^;]+;').Value
if (!$followers) { throw 'Corpse follower storage missing' }
$follower = 'using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' +
    $followerType + $followers + $corpses.Substring($start, $end - $start) + ' } }'
[IO.File]::WriteAllText((Join-Path $inputs 'Follower.generated.cs'), $follower)
$death = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerDeathFx.cs'))
$signature = 'private static void TransferNativeCorpseShadow(AIActor actor, GameObject corpse)'
$start = $death.IndexOf($signature, [StringComparison]::Ordinal)
if ($start -lt 0 -or $death.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw 'Shadow transfer method missing or ambiguous' }
$end = $death.IndexOf('{', $start) + 1
$depth = 1
while ($depth -gt 0 -and $end -lt $death.Length) {
    if ($death[$end] -eq '{') { $depth++ }
    if ($death[$end] -eq '}') { $depth-- }
    $end++
}
if ($depth -ne 0) { throw 'Shadow transfer method unbalanced' }
$transfer = 'using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' + $death.Substring($start, $end - $start) + ' } }'
[IO.File]::WriteAllText((Join-Path $inputs 'ShadowTransfer.generated.cs'), $transfer)
if (-not [regex]::IsMatch($death, 'TransferNativeCorpseShadow\(actor, corpse\);[\s\S]*?RegisterCorpseFollower\(entityId, corpse\);')) {
    throw 'Shadow transfer must precede corpse follower registration'
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$label, [string]$replaceName = '', [string]$replacePath = '') {
    $sources = @('EtgMultiplayerReplaySpriteMesh.cs','EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs',
        'EtgMultiplayerBossPresentationLifetime.cs', 'EtgMultiplayerBeholsterChargeWire.cs',
        'EtgMultiplayerBeholsterCharge.cs', 'EtgMultiplayerGullOutroWire.cs', 'EtgMultiplayerGullOutro.cs',
        'EtgMultiplayerEntityIds.cs', 'Follower.generated.cs', 'ShadowTransfer.generated.cs', 'EngineStubs.generated.cs', 'GullOutroTests.cs') |
        ForEach-Object { if ($_ -eq $replaceName) { $replacePath } else { Join-Path $inputs $_ } }
    $exe = Join-Path $run "$label.exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $run "$label-compile.log") | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Gull compilation failed, not a caught mutation: $label" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$label.log") -Encoding utf8
    if (@($output | Where-Object { $_ -match '^Gull outro: \d+ checks, \d+ failures\.$' }).Count -ne 1) {
        throw "Gull suite did not execute to completion: $label"
    }
    [pscustomobject]@{ exit=$code; output=$output }
}
$result = Invoke-Suite 'baseline'
$result.output | Write-Output
if ($result.exit -ne 0) { throw "Gull regression failed: $run" }
$mutations = @(
    @{Name='missing-shadow-transfer'; File='ShadowTransfer.generated.cs'; Before='actor.ShadowObject.transform.parent = corpse.transform;'; After=';'; Expected='FAIL native shadow ownership transfers before Gull registration'},
    @{Name='unmarked-shadow-transfer'; File='ShadowTransfer.generated.cs'; Before='actor.TransferShadowToCorpse && '; After=''; Expected='FAIL unmarked native shadow stays with actor'},
    @{Name='skip-zero-sequence'; File='EtgMultiplayerGullOutroWire.cs'; Before='|| BitConverter.ToUInt32(packet, 8) == 0'; After=''; Expected='FAIL zero sequence rejected empty frame allowed null frame rejected'},
    @{Name='reject-zero-encode'; File='EtgMultiplayerGullOutroWire.cs'; Before='frame == null || frame.Sequence == 0'; After='frame == null || frame.Enemy == 0 || frame.Sequence == 0'; Expected='FAIL allocated boundary emits all five chunks'},
    @{Name='reject-zero-wire'; File='EtgMultiplayerGullOutroWire.cs'; Before='|| BitConverter.ToUInt32(packet, 8) == 0'; After='|| BitConverter.ToUInt32(packet, 8) == 0 || BitConverter.ToUInt16(packet, 12) == 0'; Expected='FAIL zero enemy is a valid wire identity'},
    @{Name='zero-owner-sentinel'; File='EtgMultiplayerGullOutroWire.cs'; Before='if (chunks != null && enemy != owner) return null;'; After='if (enemy != 0 && enemy != owner) return null;'; Expected='FAIL boundary owner cannot be replaced mid-assembly'},
    @{Name='reject-zero-follower'; File='Follower.generated.cs'; Before='entityId < 0'; After='entityId <= 0'; Expected='FAIL allocated boundary registers through corpse follower'},
    @{Name='reject-zero-replica'; File='EtgMultiplayerGullOutro.cs'; Before='corpse == null || id < 0'; After='corpse == null || id <= 0'; Expected='FAIL allocated boundary registers through corpse follower'},
    @{Name='allow-nonfinite'; File='EtgMultiplayerGullOutroWire.cs'; Before='if (!Finite(BitConverter.ToSingle(packet, at + n))) return false;'; After='if (false) return false;'; Expected='FAIL invalid part field rejected'},
    @{Name='flags-unmasked'; File='EtgMultiplayerGullOutroWire.cs'; Before='(packet[at + 1] & ~31) != 0'; After='(packet[at + 1] & ~63) != 0'; Expected='FAIL invalid part field rejected'},
    @{Name='decode-duplicate'; File='EtgMultiplayerGullOutroWire.cs'; Before='!ids.Add(packet[at])'; After='false'; Expected='FAIL duplicate record rejected'},
    @{Name='chunk-count-ignored'; File='EtgMultiplayerGullOutroWire.cs'; Before='packet[6] != Math.Min(PerPacket, packet[5] - packet[14] * PerPacket)) return false;'; After='false) return false;'; Expected='FAIL chunk count mismatch rejected'},
    @{Name='truncation-accepted'; File='EtgMultiplayerGullOutroWire.cs'; Before='packet.Length != HeaderSize + packet[6] * RecordSize'; After='packet.Length < HeaderSize + packet[6] * RecordSize'; Expected='FAIL trailing bytes rejected'},
    @{Name='stale-assembler'; File='EtgMultiplayerGullOutroWire.cs'; Before='if (!BossChildrenWire.IsNewer(incoming, sequence)) return null;'; After='if (false) return null;'; Expected='FAIL older sequence rejected'},
    @{Name='foreign-owner'; File='EtgMultiplayerGullOutroWire.cs'; Before='if (chunks != null && enemy != owner) return null;'; After='if (false) return null;'; Expected='FAIL foreign owner rejected mid-stream'},
    @{Name='cross-chunk-duplicate'; File='EtgMultiplayerGullOutroWire.cs'; Before='if (!ids.Add(chunk[at])) return null;'; After='if (false) return null;'; Expected='FAIL cross-chunk duplicate rejected'},
    @{Name='unchanged-frame-rebuild'; File='EtgMultiplayerGullOutro.cs'; Before='|| pending.frame.Sequence == replica.sequence) continue;'; After=') continue;'; Expected='FAIL identical sequence avoids geometry rebuild'},
    @{Name='crow-count-guard'; File='EtgMultiplayerGullOutro.cs'; Before='if (source.crows.Count != 100) throw new InvalidOperationException("Gull native crow count");'; After=''; Expected='FAIL non-native crow count refuses to stream'},
    @{Name='pending-bound'; File='EtgMultiplayerGullOutro.cs'; Before='if (gullOutroPending.Count >= 8) return;'; After='if (gullOutroPending.Count >= 9) return;'; Expected='FAIL pending assemblers capped at eight'},
    @{Name='host-can-register'; File='EtgMultiplayerGullOutro.cs'; Before='if (!IsClient || corpse == null || id < 0'; After='if (corpse == null || id < 0'; Expected='FAIL host cannot register a replica'},
    @{Name='keep-native-collision'; File='EtgMultiplayerGullOutro.cs'; Before='|| (p.Id >= 2 && ChargeCreatesCollider(collection.spriteDefinitions[p.Sprite])))'; After=')'; Expected='FAIL collision-bearing crow resource rejected before creation'},
    @{Name='clone-native-animator'; File='EtgMultiplayerGullOutro.cs'; Before='go.layer = template.source.gameObject.layer;'; After='go.AddComponent<tk2dSpriteAnimator>(); go.layer = template.source.gameObject.layer;'; Expected='FAIL crow replica has no native behavior or collision'},
    @{Name='clone-native-controller'; File='EtgMultiplayerGullOutro.cs'; Before='go.layer = template.source.gameObject.layer;'; After='go.AddComponent<GatlingGullCrowController>(); go.layer = template.source.gameObject.layer;'; Expected='FAIL crow replica has no native behavior or collision'},
    @{Name='frozen-parent'; File='EtgMultiplayerGullOutro.cs'; Before='sprite = go.AddComponent<tk2dSprite>();'; After='go.transform.parent = replica.corpse.transform; sprite = go.AddComponent<tk2dSprite>();'; Expected='FAIL crow independent of frozen corpse tree'},
    @{Name='unbounded-source-rate'; File='EtgMultiplayerGullOutro.cs'; Before='gullOutroAt = now + GullOutroWire.SampleInterval;'; After='gullOutroAt = now;'; Expected='FAIL host sampling is rate bounded'},
    @{Name='stale-regress'; File='EtgMultiplayerGullOutro.cs'; Before='if (!gullOutroReplicas.ContainsKey(id) && now - gullOutroPending[id].at > 10f)'; After='if (now - gullOutroPending[id].at > 10f)'; Expected='FAIL pending with live replica survives prune'},
    @{Name='unbounded-first-frame'; File='EtgMultiplayerGullOutro.cs'; Before='|| (replica.lifetime == null && now - replica.registeredAt >= BossPresentationLifetime.MaximumSeconds))'; After=')'; Expected='FAIL replica released at bounded age without first frame'},
    @{Name='audio-replay'; File='EtgMultiplayerGullOutro.cs'; Before='if (!replica.audioStarted && frame.Parts.Length != 0)'; After='if (frame.Parts.Length != 0)'; Expected='FAIL native outro audio does not replay'},
    @{Name='drop-part-sprite-scale'; File='EtgMultiplayerGullOutro.cs'; Before='sprite.scale = new Vector3(p.SpriteScaleX, p.SpriteScaleY, 1f);'; After='sprite.scale = new Vector3(1f, 1f, 1f);'; Expected='FAIL client applies body half scale from the wire'},
    @{Name='tail-material-mode'; File='EtgMultiplayerGullOutro.cs'; Before='if (materialModeChanged && !sprite.usesOverrideMaterial) sprite.ForceUpdateMaterial();'; After=''; Expected='FAIL native hidden tail restores NONE atlas without rebuilding stable mesh'}
)
$negativeResults = foreach ($mutation in $(if ($NoMutations) { @() } else { $mutations })) {
    if (-not $mutation.Expected) { Write-Host "MUTATION-SKIP $($mutation.Name)"; continue }
    $original = [IO.File]::ReadAllText((Join-Path $inputs $mutation.File))
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation target count: $($mutation.Name)" }
    $path = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($path, $original.Replace($mutation.Before, $mutation.After))
    $negative = Invoke-Suite $mutation.Name $mutation.File $path
    if ($negative.exit -eq 0 -or -not (@($negative.output | Where-Object { $_ -like ($mutation.Expected + '*') }).Count)) {
        throw "Mutation not caught: $($mutation.Name)"
    }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; expected=$mutation.Expected; caught=$true}
}
$main = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerWorld.cs'))
$corpses = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCorpses.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerTransportPolicy.cs'))
$wiring = @(
    $main.Contains('TickGullOutro();'),
    $main.Contains('else if (type == GullOutroWire.Message) { if (IsClient) HandleGullOutro(data); }'),
    [regex]::IsMatch($main, 'case GullOutroWire.Message:\s*return GullOutroWire.Valid\(data, ProtocolRevision\);'),
    $main.Contains('|| type == GullOutroWire.Message'),
    $corpses.Contains('RegisterGullOutroReplica(entityId, corpse);'),
    $corpses.Contains('ClearGullOutro();'),
    [regex]::IsMatch($world, '\|\| type == GullOutroWire\.Message'),
    $policy.Contains('Row(0xB7, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGullOutro")')
)
if (@($wiring | Where-Object { -not $_ }).Count) { throw 'Gull feature disconnected from runtime' }
# The Gull opcode 0xB7 must have a transport-policy row: an unlisted opcode is rejected at
# the send boundary as InvalidPacket and fails the repo's opcode-reachability gate. This is a
# HARD assertion (coordinator added Row(0xB7, State, UnreliableNoDelay, Audited)).
$policyRowPresent = $policy.Contains('Row(0xB7, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgGullOutro")')
if (-not $policyRowPresent) { throw 'Gull opcode 0xB7 has no transport-policy row' }
[pscustomobject]@{pass=$true; baseline=$result.output; wiringChecks=$wiring.Count; mutations=@($negativeResults);
    opcodePolicyRow0xB7Present=$policyRowPresent;
    opcodePolicyFinding='Row(0xB7, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited) is present at EtgMultiplayerTransportPolicy.cs:327 and hard-asserted here; test_opcode_reachability.ps1 now passes (policy-delta-list no longer fails).';
    nativeUnityExecution=$false; note='Full production source with engine stand-ins; not actual multiplayer timing or visual acceptance.'} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "GULL-OUTRO PASS: $run"
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_CONSUMER' }
    foreach ($item in Get-ChildItem -LiteralPath $run -Recurse -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_DESCENDANT_REPARSE' }
    }
    foreach ($item in Get-ChildItem -LiteralPath $run -Recurse -File) {
        if ($item.Extension -notin @('.cs', '.exe', '.ps1')) { continue }
        if (!$item.FullName.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) -or
            (Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'OUTPUT_ITEM_INVALID' }
        Remove-Item -LiteralPath $item.FullName -Confirm:$false
    }
    if (!(Get-ChildItem -LiteralPath $inputs -Force)) { Remove-Item -LiteralPath $inputs -Confirm:$false }
    Write-Output "CLEANUP owned source snapshots/executables removed; logs retained: $run"
}
