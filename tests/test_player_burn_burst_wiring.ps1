param([switch]$SelfTest)
$ErrorActionPreference = 'Stop'
# #639 静态接线测试：只读源码文本。它不是产品/原生验收，也不替代任何双端读数。
$project = Split-Path -Parent $PSScriptRoot
$SourceRoot = Join-Path $project 'src'

function Get-Text([string]$root, [string]$name) {
    return [IO.File]::ReadAllText((Join-Path $root $name))
}

function Invoke-BurnBurstStatics([string]$root) {
    $presentation = Get-Text $root 'EtgMultiplayerPlayerBurnBurst.cs'
    # 注释里可以写"不碰 ApplyDamage"这类说明，所以"没调什么"的断言只看去掉注释后的代码。
    $presentationCode = ($presentation -split "`r?`n" | Where-Object { $_ -notmatch '^\s*//' }) -join "`n"
    $wire = Get-Text $root 'EtgMultiplayerPlayerBurnBurstWire.cs'
    $modText = Get-Text $root 'EtgMultiplayerMod.cs'
    $worldText = Get-Text $root 'EtgMultiplayerWorld.cs'
    $policyText = Get-Text $root 'EtgMultiplayerTransportPolicy.cs'
    $protocolText = Get-Text $root 'EtgMultiplayerProtocol.cs'

    # --- wire 形状 ---
    Assert-Static ($wire.Contains('public const byte Message = 0xD7;')) 'wire declares 0xD7'
    Assert-Static ($wire.Contains('public const int HeaderSize = 8;')) 'wire header is 8 bytes'
    Assert-Static ($wire.Contains('public const int RecordSize = 28;')) 'wire record is 28 bytes'
    Assert-Static ($wire.Contains('WireProtocol.MaxInnerPayload - HeaderSize')) 'max records derives from the datagram budget'
    # 修订号只要求"已经越过 151（0xD7 引入的那一版）"，不钉死具体数字：
    # 后续票继续升版时这条断言不该跟着红。
    $revisionMatch = [regex]::Match($protocolText, 'public const byte Revision = (\d+);')
    Assert-Static ($revisionMatch.Success -and [int]$revisionMatch.Groups[1].Value -ge 152) `
        'protocol revision is at least 152 (0xD7 引入的版本)'

    # --- 生产者捕获：结构钉住，不看 Fire 位/掉血 ---
    Assert-Static ($presentation.Contains('AccessTools.Method(typeof(PlayerController), "LateUpdate"')) 'hooks PlayerController.LateUpdate'
    Assert-Static ($presentation.Contains('"DoRadialParticleBurst"')) 'hooks GlobalSparksDoer.DoRadialParticleBurst'
    Assert-Static ($presentation.Contains('PlayerBurnBurstScopePrefix')) 'late-update scope prefix present'
    Assert-Static ($presentation.Contains('PlayerBurnBurstRadialPrefix')) 'radial prefix present'
    Assert-Static ($presentationCode.Contains('if (player == null) return;')) 'calls outside the PlayerController.LateUpdate scope are ignored'
    Assert-Static (-not $presentationCode.Contains('IsOnFire')) 'capture does not read the Fire bit'
    Assert-Static (-not $presentationCode.Contains('CurrentFireMeterValue')) 'capture does not read the fire meter value'
    Assert-Static (-not $presentationCode.Contains('damageTaken')) 'capture does not read accumulated damage'

    # --- 参数契约：原样常量，不符就丢弃 ---
    Assert-Static ($presentation.Contains('PlayerBurnBurstNum = 12')) 'particle count 12'
    Assert-Static ($presentation.Contains('PlayerBurnBurstAngleVariance = 15f')) 'angle variance 15'
    Assert-Static ($presentation.Contains('PlayerBurnBurstBaseMagnitude = 2.25f')) 'base magnitude 2.25'
    Assert-Static ($presentation.Contains('PlayerBurnBurstMagnitudeVariance = 1f')) 'magnitude variance 1'
    Assert-Static ($presentationCode.Contains('!startColor.HasValue || startColor.Value != Color.red')) 'start color must be Color.red'
    Assert-Static ($presentationCode.Contains('startSize.HasValue || startLifetime.HasValue')) 'start size/lifetime must be unset'
    Assert-Static ($presentationCode.Contains('SPARKS_ADDITIVE_DEFAULT')) 'system type must be the default spark system'
    Assert-Static ($presentationCode.Contains('playerBurnBurstMismatch++')) 'shape mismatch is counted, not replayed'

    # --- 消费者：只调粒子，不碰玩法 ---
    Assert-Static ($presentationCode.Contains('DoRadialParticleBurst(PlayerBurnBurstNum')) 'replay calls the same native producer'
    Assert-Static (-not $presentationCode.Contains('ApplyDamage')) 'replay never repeats ApplyDamage'
    Assert-Static (-not $presentationCode.Contains('IncreaseFire')) 'replay never repeats IncreaseFire'
    Assert-Static (-not $presentationCode.Contains('m_isFalling')) 'replay never touches the falling branch'
    Assert-Static (-not $presentationCode.Contains('IsDodgeRolling')) 'replay never touches the dodge-roll branch'
    Assert-Static (-not $presentationCode.Contains('FIRE_IMMUNITY')) 'replay never touches the immunity branch'
    Assert-Static ($presentationCode.Contains('playerBurnBurstReplayDepth')) 'replay is fenced out of its own capture'

    # --- 接线四点 ---
    Assert-Static ($modText.Contains('type == PlayerBurnBurstWire.Message')) 'call-site: dispatch branch present'
    Assert-Static ($modText.Contains('if (IsClient) HandlePlayerBurnBurst(data);')) 'call-site: dispatch calls the client handler'
    Assert-Static ($modText.Contains('case PlayerBurnBurstWire.Message:')) 'call-site: IsCompletePacket shape case present'
    Assert-Static ($modText.Contains('return PlayerBurnBurstWire.Validate(data, ProtocolRevision);')) 'call-site: shape case delegates to the Unity-free validator'
    Assert-Static ($modText.Contains('InstallPlayerBurnBurstHooks(h)')) 'call-site: harmony hook install called'
    Assert-Static ($modText.Contains('TickPlayerBurnBurst();')) 'call-site: per-frame send tick called'
    Assert-Static ($worldText.Contains('type == PlayerBurnBurstWire.Message')) 'call-site: IsWorldPayload whitelist entry present'
    Assert-Static ($worldText.Contains('HandlePlayerBurnBurstUplink(packet, connection);')) 'call-site: client uplink handled on the host'
    Assert-Static ($policyText.Contains('Row(0xD7, ChannelId.State, DeliveryKind.UnreliableNoDelay')) 'call-site: TransportPolicy row 0xD7 present'

    # --- dispatch 分支必须落在客户端方向的链里，不能落进主机链 ---
    $branchAt = $modText.IndexOf('type == PlayerBurnBurstWire.Message')
    $hostChainAt = $modText.LastIndexOf('private void HandleWorldPacket', $branchAt)
    $clientChainAt = $modText.IndexOf('private void HandleClientWorldPacket')
    Assert-Static ($branchAt -gt 0 -and $hostChainAt -gt 0 -and $hostChainAt -lt $branchAt) 'dispatch branch lives inside HandleWorldPacket'
    Assert-Static ($clientChainAt -lt 0 -or $branchAt -lt $clientChainAt) 'dispatch branch is on the host-to-client chain'
}

$statics = 0
function Assert-Static([bool]$condition, [string]$name) {
    $script:statics++
    if (-not $condition) { throw "STATIC ASSERT FAILED: $name" }
}

Invoke-BurnBurstStatics $SourceRoot
Write-Host "PASS player burn burst statics: $statics checks"

# --- 负控：逐个删掉接线点，同一套断言必须变红。只在临时副本上改，不写仓库源码。 ---
if ($SelfTest) {
    $mutations = @(
        @{ File = 'EtgMultiplayerPlayerBurnBurstWire.cs'; Remove = 'public const byte Message = 0xD7;' }
        @{ File = 'EtgMultiplayerPlayerBurnBurstWire.cs'; Remove = 'public const int RecordSize = 28;' }
        @{ File = 'EtgMultiplayerProtocol.cs'; Remove = 'public const byte Revision = 152;' }
        @{ File = 'EtgMultiplayerPlayerBurnBurst.cs'; Remove = 'PlayerBurnBurstNum = 12' }
        @{ File = 'EtgMultiplayerPlayerBurnBurst.cs'; Remove = 'PlayerBurnBurstAngleVariance = 15f' }
        @{ File = 'EtgMultiplayerPlayerBurnBurst.cs'; Remove = 'PlayerBurnBurstBaseMagnitude = 2.25f' }
        @{ File = 'EtgMultiplayerPlayerBurnBurst.cs'; Remove = 'playerBurnBurstReplayDepth' }
        @{ File = 'EtgMultiplayerPlayerBurnBurst.cs'; Remove = 'PlayerBurnBurstScopePrefix' }
        @{ File = 'EtgMultiplayerMod.cs'; Remove = 'InstallPlayerBurnBurstHooks(h);' }
        @{ File = 'EtgMultiplayerMod.cs'; Remove = 'TickPlayerBurnBurst();' }
        @{ File = 'EtgMultiplayerWorld.cs'; Remove = '|| type == PlayerBurnBurstWire.Message' }
        @{ File = 'EtgMultiplayerWorld.cs'; Remove = 'HandlePlayerBurnBurstUplink(packet, connection);' }
        @{ File = 'EtgMultiplayerTransportPolicy.cs'; Remove = 'Row(0xD7, ChannelId.State' }
    )
    $caught = 0
    foreach ($mutation in $mutations) {
        $scratch = Join-Path ([IO.Path]::GetTempPath()) ('etgm-639-selftest-' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $scratch | Out-Null
        try {
            foreach ($name in @('EtgMultiplayerPlayerBurnBurst.cs', 'EtgMultiplayerPlayerBurnBurstWire.cs',
                'EtgMultiplayerMod.cs', 'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs',
                'EtgMultiplayerProtocol.cs')) {
                [IO.File]::WriteAllText((Join-Path $scratch $name), (Get-Text $SourceRoot $name))
            }
            $target = Join-Path $scratch $mutation.File
            $text = [IO.File]::ReadAllText($target)
            if (-not $text.Contains($mutation.Remove)) {
                throw ('selftest mutation target missing in ' + $mutation.File + ': ' + $mutation.Remove)
            }
            [IO.File]::WriteAllText($target, $text.Replace($mutation.Remove, ''))
            $script:statics = 0
            $red = $false
            try { Invoke-BurnBurstStatics $scratch } catch { $red = $true }
            if ($red) { $caught++ }
            else { throw ('WIRING MUTATION SURVIVED: ' + $mutation.File + ' - ' + $mutation.Remove) }
        }
        finally {
            Remove-Item -LiteralPath $scratch -Recurse -Force
        }
    }
    Write-Host ("PASS player burn burst wiring self-test: caught=" + $caught + "/" + $mutations.Count)
}
