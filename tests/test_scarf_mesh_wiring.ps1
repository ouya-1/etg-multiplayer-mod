#requires -Version 7.0
# #643 接线/范围断言（源码级，不编译产品、不启动游戏、不跑原生）。
#
# 钉住本票最容易做错的几件事，每一条都只看**代码行**（整行注释先剥掉），
# 避免把说明文字里的 API 名当真实调用：
#   A. 通道是否真的接上：dispatch / IsCompletePacket / IsWorldPayload / policy / tick，
#      以及 host 上行分支。
#   B. 生产端读的是**原生实例**（BlinkPassiveItem.m_scarf → ScarfAttachmentDoer.m_mesh/m_mr），
#      不是重新 Instantiate / 重新跑 ScarfAttachmentDoer.Initialize。
#   C. 接收端只用模板材质与固定拓扑；不 new Material、不写原生 mesh。
#   D. 显隐取源 renderer（enabled/activeInHierarchy）并乘 ghost 的呈现可见门。
#   E. 缺席包是真的清理，不是一次性 end；退会/换人清 seq 记忆。
#   F. 生命周期接入既有清理（ClearGhosts / ReleasePresentation），不开新通道。
#
# 支持 -SourceDirectory（默认本 candidate 的 src），负控可指向给定副本；本脚本只读源。
param(
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$run = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $project 'build/scarf-mesh-wiring' }
$run = [IO.Path]::GetFullPath($run)
[void](New-Item -ItemType Directory -Force -Path $run)

function Read-Src([string]$name) { [IO.File]::ReadAllText((Join-Path $source $name)) }
# 只看代码行：整行注释剥掉，行尾注释不影响"是否出现某调用"的判断。
function Code-Only([string]$text) {
    @($text -split "`r?`n" | ForEach-Object {
        $t = $_.TrimStart()
        if ($t.StartsWith('//')) { '' } else { $_ }
    }) -join "`n"
}

$scarf = Read-Src 'EtgMultiplayerScarfMesh.cs'
$wire = Read-Src 'EtgMultiplayerScarfMeshWire.cs'
$mod = Read-Src 'EtgMultiplayerMod.cs'
$world = Read-Src 'EtgMultiplayerWorld.cs'
$policy = Read-Src 'EtgMultiplayerTransportPolicy.cs'
$protocol = Read-Src 'EtgMultiplayerProtocol.cs'
$presentation = Read-Src 'EtgMultiplayerPlayerPresentation.cs'
$session = Read-Src 'EtgMultiplayerSession.cs'

$scarfCode = Code-Only $scarf
$wireCode = Code-Only $wire

$failures = New-Object 'System.Collections.Generic.List[string]'
function Assert-True([bool]$condition, [string]$label) {
    if (-not $condition) { $failures.Add($label) }
}

# ---- A. 通道接线 ----
Assert-True ($wireCode.Contains('public const byte Message = 0xDB;')) 'wire declares 0xDB'
Assert-True ($wireCode.Contains('public const int HeaderSize = 16;')) 'wire header is 16 bytes'
Assert-True ($wireCode.Contains('public const int VertexSize = 12;')) 'wire vertex is 12 bytes'
Assert-True ($wireCode.Contains('public const int VertexCount = 20;')) 'wire pins the native vertex count'
Assert-True ($wireCode.Contains('public const int ItemId = 436;')) 'wire pins the native item id'
Assert-True ($mod.Contains('else if (type == ScarfMeshWire.Message) { if (IsClient) HandleScarfMesh(data); }')) `
    'dispatch case present'
Assert-True ($mod.Contains('case ScarfMeshWire.Message:') -and
    $mod.Contains('return ScarfMeshWire.Validate(data, ProtocolRevision);')) 'IsCompletePacket case present'
Assert-True ($mod.Contains('TickScarfMesh();')) 'tick called from the mod tick'
Assert-True ($world.Contains('|| type == ScarfMeshWire.Message')) 'world payload whitelisted'
Assert-True ($world.Contains('if (packet[4] == ScarfMeshWire.Message)') -and
    $world.Contains('HandleScarfMeshUplink(packet, connection); return;')) 'host uplink branch present'
Assert-True ($policy.Contains('Row(0xDB, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "ScarfMeshWire.Message")')) `
    'policy row present on 0xDB as State/UnreliableNoDelay'
Assert-True (-not $wireCode.Contains('0xD8') -and -not $wireCode.Contains('0xD9') -and
    -not $wireCode.Contains('0xDA')) 'channel does not reuse 0xD8/0xD9/0xDA'
$wireVersion = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
$compatibility = [regex]::Match($protocol, 'public const int CompatibilityRevision = (\d+);')
$pluginVersion = [regex]::Match($mod, 'public const string PluginVersion = "0\.(\d+)\.\d+";')
Assert-True ($wireVersion.Success -and $wireVersion.Groups[1].Value -eq '255') 'wire revision remains 255'
Assert-True ($pluginVersion.Success -and $compatibility.Success -and
    $pluginVersion.Groups[1].Value -eq $compatibility.Groups[1].Value) 'version badge generation follows compatibility revision'

# ---- B. 生产端读原生实例，不重建原生行为 ----
Assert-True ($scarfCode.Contains('typeof(BlinkPassiveItem).GetField("m_scarf"')) 'reads the native private m_scarf'
Assert-True ($scarfCode.Contains('typeof(ScarfAttachmentDoer).GetField("m_mesh"')) 'reads the native private m_mesh'
Assert-True ($scarfCode.Contains('typeof(ScarfAttachmentDoer).GetField("m_mr"')) 'reads the native private m_mr'
Assert-True ($scarfCode.Contains('player.passiveItems')) 'scans the local player passive items'
Assert-True ($scarfCode.Contains('as BlinkPassiveItem')) 'identifies the item by native type'
Assert-True (-not $scarfCode.Contains('GetId(')) 'never validates through PickupObjectDatabase.GetId (IndexOf on a clone)'
foreach ($forbidden in @('Instantiate(', 'ScarfAttachmentDoer.Initialize', 'Initialize(player',
    '.Pickup(', 'AcquirePassiveItem', 'Blinkpoof', 'AkSoundEngine', 'OnBlinkShadowCreated')) {
    Assert-True (-not $scarfCode.Contains($forbidden)) ('producer does not re-run native behaviour: ' + $forbidden)
}
Assert-True (-not $scarfCode.Contains('InstallScarfMesh') -and -not $mod.Contains('InstallScarfMesh')) `
    'no Harmony hook is installed for this channel'
Assert-True ($scarfCode.Contains('renderer.enabled && renderer.gameObject.activeInHierarchy')) `
    'capture prefers the native renderer state (enabled + active)'

# ---- C. 接收端：模板材质 + 固定拓扑 + 零 UV，不碰原生 ----
Assert-True ($scarfCode.Contains('blink.ScarfPrefab.ScarfMaterial')) 'material resolved from ScarfPrefab template'
Assert-True (-not $scarfCode.Contains('itemSideScarf') -and
    -not (Code-Only $scarf).Contains('GetComponent<ScarfAttachmentDoer>')) 'material never taken from the item game object'
Assert-True (-not $scarfCode.Contains('new Material')) 'receiver never clones a material'
Assert-True ($scarfCode.Contains('view.renderer.sharedMaterial = material;')) 'receiver uses the shared template material'
Assert-True ($scarfCode.Contains('array[segment * 6 + 1] = index + 2;') -and
    $scarfCode.Contains('array[segment * 6 + 4] = index + 3;') -and
    $scarfCode.Contains('ScarfMeshTriangleCount = 54')) 'native 54-index strip formula is reproduced'
Assert-True ($scarfCode.Contains('view.mesh.uv = new Vector2[ScarfMeshWire.VertexCount];')) 'zero UV array is rebuilt locally'
Assert-True ($scarfCode.Contains('view.mesh.RecalculateBounds();') -and
    $scarfCode.Contains('view.mesh.RecalculateNormals();')) 'receiver recalculates bounds and normals'
Assert-True (-not $scarfCode.Contains('.triangles = ') -or
    $scarfCode.Contains('view.mesh.triangles = (int[])scarfMeshTriangles.Clone();')) 'only the local view mesh gets triangles'
Assert-True (-not $scarfCode.Contains('.SetValue(')) 'native object fields are only read, never written'

# ---- D. 显隐与层 ----
Assert-True ($scarfCode.Contains('view.sourceVisible = (flags & ScarfMeshWire.FlagVisible) != 0;') -and
    $scarfCode.Contains('bool visible = view.sourceVisible && presentationVisible;')) `
    'source visible AND ghost presentation visible'
Assert-True ($scarfCode.Contains('remotePresentations.TryGetValue(ownerSlot, out presentation) && presentation.visible')) `
    'uses the existing remotePresentations.visible gate'
Assert-True ($scarfCode.Contains('ghosts.ContainsKey(ownerSlot)')) 'uses the existing ghost existence gate'
Assert-True ($scarfCode.Contains('if (view.renderer.enabled != visible) view.renderer.enabled = visible;')) `
    'visibility flips the rebuilt renderer'
Assert-True ($scarfCode.Contains('if (view.root.layer != layer) view.root.layer = layer;')) `
    'source layer applied to the rebuilt root'
Assert-True (-not $scarfCode.Contains('SetParent') -and -not $scarfCode.Contains('.parent =')) `
    'world-space mesh is not parented to the ghost (no double translation)'

# ---- E. 缺席 / 周期重报 / seq 记忆 ----
Assert-True ($scarfCode.Contains('int count = vertices == null ? ScarfMeshWire.AbsentCount : ScarfMeshWire.VertexCount;')) `
    'a missing source produces the absent count'
Assert-True ($scarfCode.Contains('DestroyScarfMeshView(ownerSlot);') -and
    $scarfCode.Contains('scarfMeshAbsentApplied++;')) 'absent packet really destroys the rebuilt view'
Assert-True ($scarfCode.Contains('unchecked((int)(seq - highest)) <= 0')) 'per-slot seq rejects duplicates/reordering'
Assert-True ($scarfCode.Contains('scarfMeshSeen.Remove(ownerSlot);')) 'release clears the per-slot seq memory'
Assert-True ($scarfCode.Contains('private void ReleaseAllScarfMesh()') -and
    $scarfCode.Contains('slots.Count; i++) ReleaseScarfMesh(slots[i]);')) 'session cleanup releases every slot'
Assert-True ($scarfCode.Contains('if (ownerSlot == 0 || ownerSlot != connection.assignedSlot)')) `
    'uplink slot is taken from the connection, not the packet'
Assert-True ($scarfCode.Contains('if (!BroadcastWorldPacket(data)) scarfMeshSendNotConnected++;')) `
    'host relays the uplink packet as-is'

# ---- F. 生命周期接入既有清理 ----
Assert-True ($mod.Contains('ReleaseAllScarfMesh();')) 'ClearGhosts releases the scarf copies'
Assert-True ($presentation.Contains('ReleaseScarfMesh(slot);')) 'ReleasePresentation retires the slot copy'
$removePeer = [regex]::Match((Code-Only $session), '(?s)private void RemoveRemotePlayer\(.*?\n        \}').Value
$applyPresentation = [regex]::Match((Code-Only $presentation), '(?s)private void ApplyPresentation\(.*?\n        \}').Value
Assert-True ($removePeer.Contains('ReleasePresentation(slot);')) 'peer removal reaches presentation retirement'
Assert-True ($applyPresentation.Contains('ApplyScarfVisibility(peer.assignedSlot, visible);')) `
    'each presentation frame updates scarf visibility without a packet'
Assert-True (-not $scarfCode.Contains('ScarfMeshWire.TryRead(') -and
    ([regex]::Matches($scarfCode, 'ScarfMeshWire.ReadValidated\(')).Count -eq 2) `
    'handlers decode validated packets without validating the payload again'

# ---- #572/#642/#640 仍各自持有自己的号 ----
Assert-True ($policy.Contains('Row(0xDA, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "KickableKickAudioWire.Message")')) `
    '0xDA keeps its #642 row'
Assert-True ($policy.Contains('Row(0xD8, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "PlayerItemPoofWire.Message")')) `
    '0xD8 keeps its #640/#647 row'

$passed = $failures.Count -eq 0
[ordered]@{
    passed = $passed
    source = $source
    failures = @($failures)
    nativeUnityExecution = $false
    scope = 'wire + wiring/scope only; no product build, no game launch'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if (-not $passed) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
    throw ('SCARF-MESH-WIRING FAILED: ' + $failures.Count + ' checks')
}
Write-Output ('SCARF-MESH-WIRING PASS output=' + $run)
