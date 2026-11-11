#requires -Version 7.0
# #19 维护者核心；仅点加载声明，无凭据读取、网络或文件写入副作用。
Set-StrictMode -Version Latest

function Get-DiagnosticHash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function ConvertFrom-DiagnosticId([string]$Id) {
    # 前缀携运行时接纳兼容整数；旧 byte 范围的 ID 仍可解析。非法语法仍拒绝；
    # 角色字母大小写不限，规范化为大写后再与载荷核对；仅内容不一致时告警。
    $m = [regex]::Match($Id, '\A(?:(?<role>[HhCcSs])(?<protocol>0|[1-9][0-9]{0,9})-(?<tag>[0-9a-fA-F]{8})-)?(?<message>om_[A-Za-z0-9_-]{1,128})\z')
    if (!$m.Success) { throw 'DIAG_INVALID_ID' }
    $protocol = $null
    if ($m.Groups['role'].Success) {
        $parsed = 0
        if (-not [int]::TryParse($m.Groups['protocol'].Value, [ref]$parsed)) { throw 'DIAG_INVALID_ID' }
        $protocol = $parsed
    }
    [pscustomobject]@{ MessageId=$m.Groups['message'].Value; Role=$m.Groups['role'].Value.ToUpperInvariant(); Protocol=$protocol; Tag=$m.Groups['tag'].Value.ToLowerInvariant() }
}

function Assert-DiagnosticBodyContentShape($Content) {
    # 上行 body.content 只允许恰好两个已知键的平面对象；嵌套对象/数组/额外键一律拒绝。
    if ($Content -isnot [Collections.IDictionary] -or $Content.Count -ne 2) { return $false }
    foreach ($k in $Content.Keys) { if (@('file_key','file_name') -cnotcontains $k) { return $false } }
    return $true
}

function Assert-DiagnosticPath([string]$Path) {
    # 使用者须选择自己独占的输出根。逐祖先拒绝 reparse，不接受 UNC/设备路径/ADS。
    if ($Path -match '^\\\\|^//|[\x00-\x1f]' -or $Path.Substring([IO.Path]::GetPathRoot($Path).Length).Contains(':')) { throw 'DIAG_UNSAFE_PATH' }
    # 驱动器根别名：'C:' 与 'C:.' 相对当前目录、'C:\' 是根，三者不可互换。
    # 一律拒绝以 ':' 结尾或含 ':.' 的形式，强迫使用者写完整的 'C:\...'，避免写出解析到
    # 意外目录（例如当前工作目录）的路径。
    if ($Path -match ':\z|:\\?\.' ) { throw 'DIAG_UNSAFE_PATH' }
    # Windows 会把尾随点/空格规范化掉，'foo.' 与 'foo' 指向同一目录；不规范化就等于
    # 允许用别名绕过存在性/reparse 检查。任何路径段以点或空格结尾都拒绝。
    foreach ($segment in ($Path -split '[\\/]')) {
        if ($segment.Length -gt 0 -and ($segment.EndsWith('.') -or $segment.EndsWith(' '))) { throw 'DIAG_UNSAFE_PATH' }
    }
    $current = $Path
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force -ErrorAction Stop
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'DIAG_REPARSE_PATH' }
        } else {
            # Get-Item 也能发现断开的链接；不能把它当普通不存在路径。
            $item = Get-Item -LiteralPath $current -Force -ErrorAction SilentlyContinue
            if ($null -ne $item) { throw 'DIAG_UNSAFE_PATH' }
        }
        $next = [IO.Path]::GetDirectoryName($current)
        if ($next -eq $current) { break }; $current = $next
    }
}

function Get-DiagnosticDestination([string]$OutputRoot, [string]$OutDir) {
    # 先对原始输入做别名/相对路径检查，再规范化：GetFullPath 会把 'C:' / 'C:.' / 尾随点
    # 静默解析成当前工作目录或另一条路径，若先规范化，别名检查就永远看不到用户真正写的东西。
    if ([string]::IsNullOrWhiteSpace($OutputRoot)) { throw 'DIAG_UNSAFE_PATH' }
    if (![IO.Path]::IsPathFullyQualified($OutputRoot)) { throw 'DIAG_UNSAFE_PATH' }
    Assert-DiagnosticPath $OutputRoot
    $root = [IO.Path]::GetFullPath($OutputRoot)
    if ($root.Length -gt [IO.Path]::GetPathRoot($root).Length) { $root=$root.TrimEnd([IO.Path]::DirectorySeparatorChar) }
    $prefix=$root.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    Assert-DiagnosticPath $root
    if (!(Test-Path -LiteralPath $root -PathType Container)) { throw 'DIAG_OUTPUT_ROOT_MUST_EXIST' }
    if ($OutDir) {
        # OutDir 同样先检查原文再规范化。
        if (![IO.Path]::IsPathFullyQualified($OutDir)) { throw 'DIAG_UNSAFE_PATH' }
        Assert-DiagnosticPath $OutDir
    }
    if (!$OutDir) { $OutDir = Join-Path $root ('diag-' + [Guid]::NewGuid().ToString('N')) }
    $dest = [IO.Path]::GetFullPath($OutDir)
    if (!$dest.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'DIAG_OUTSIDE_ROOT' }
    Assert-DiagnosticPath $dest
    if (Test-Path -LiteralPath $dest) { throw 'DIAG_OUTPUT_EXISTS' }
    # 不创建任意层级；父目录须已存在且经过检查。
    if (!(Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($dest)) -PathType Container)) { throw 'DIAG_OUTPUT_PARENT_MISSING' }
    return $dest
}

function Initialize-DiagnosticDecoder {
    if ('EtgmDiagnostic.SafePayload' -as [type]) { return }
    # 编译在内存；没有生成源文件/程序集。PS7 自带 System.Text.Json，不依赖游戏。
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
namespace EtgmDiagnostic {
    // 单成员 gzip 证明：逐字节受控输入流 + 标准 DeflateStream（零外部依赖）。
    // 判据三条同时成立才接受（均由本类强制，不依赖调用方）：
    //   (A) DeflateStream 无异常解完；
    //   (B) 它从受控流实际消费到的字节数恰好等于 deflate 段长度（不多不少）；
    //   (C) 整个过程中受控流没有被读到过 0 字节（EOF）。
    //
    // 依据（逐字节受控流上实测，非推理）：受控流每次 Read 只交付 1 字节，故"消费到的偏移"
    // 是真实精确消费量，不是 MemoryStream.Position 那种整块预读的假象。
    //   * 合法单成员：消费 == 段长、EOF=0（实测 48/48、2561/2561）；
    //   * 段内拼接多成员：首成员结束后即停，消费 < 段长（实测 48/2609，只解出首成员）；
    //   * deflate 段被截断：DeflateStream 静默返回成功且吐出不完整内容，但过程中会出现
    //     一次 0 字节读（实测 EOF=1）。这是截断流唯一可靠的识别信号——只看消费量会误收。
    internal sealed class SegmentReader : Stream {
        readonly byte[] data; readonly int start; readonly int end;
        readonly CancellationToken token; readonly Stopwatch clock;
        int pos; int requests; int eofReads;
        public int Consumed { get { return pos-start; } }
        public int EofReads { get { return eofReads; } }
        public SegmentReader(byte[] d, int s, int e, CancellationToken t) {
            data=d; start=s; end=e; pos=s; token=t; clock=Stopwatch.StartNew();
        }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return end-start; } }
        public override long Position { get { return pos-start; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long off, SeekOrigin o) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) {
            if (buffer==null) throw new ArgumentNullException("buffer");
            if (offset<0 || count<0 || offset+count>buffer.Length) throw new ArgumentOutOfRangeException("count");
            // Stream 合同：count==0 时必须立刻返回 0，且不消费任何字节。
            // 这不是 EOF——若把它计入 eofReads，合法流会被判据 (C) 误杀。
            if (count==0) return 0;
            if ((++requests & 1023)==0) {
                if (token.IsCancellationRequested) throw new InvalidDataException("DIAG_DECODE_CANCELLED");
                if (clock.Elapsed.TotalSeconds>30) throw new InvalidDataException("DIAG_DECODE_TIMEOUT");
            }
            int avail=end-pos;
            if (avail<=0) { eofReads++; return 0; }
            // 每次最多交付 1 字节：让"消费量"逐字节精确，并让截断流必然暴露一次 0 字节读。
            Array.Copy(data, pos, buffer, offset, 1);
            pos++;
            return 1;
        }
    }
    public static class SafePayload {
        static void Keys(JsonElement e, int maxKeys, int maxArray) {
            if (e.ValueKind == JsonValueKind.Object) {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in e.EnumerateObject()) {
                    if (seen.Count >= maxKeys || p.Name.Length > 64) throw new InvalidDataException("DIAG_JSON_STRUCTURE_LIMIT");
                    if (!seen.Add(p.Name)) throw new InvalidDataException("DIAG_DUPLICATE_JSON_KEY");
                    Keys(p.Value, maxKeys, maxArray);
                }
            } else if (e.ValueKind == JsonValueKind.Array) {
                if(e.GetArrayLength()>maxArray) throw new InvalidDataException("DIAG_JSON_STRUCTURE_LIMIT");
                foreach(var v in e.EnumerateArray()) Keys(v, maxKeys, maxArray);
            }
        }
        // trusted=true 时放宽结构上限：只用于平台 API 响应（结构由平台定义，玩家只能影响字符串内容）。
        // 候选载荷（上传者可控）始终走严格上限。两者都保持有界。
        public static void ValidateJson(byte[] bytes, bool trusted) {
            // 深度上限与 PowerShell 侧 ConvertFrom-Json 的 -Depth 必须取更严格的一侧（两者都是 24）。
            // 曾出现 C# 允许 32 而 PS 只解析 24 的交叠区：深度 25-32 的合法 JSON 会先通过这里的
            // 结构校验，再在 ConvertFrom-Json 处抛错并被降级成传输失败，错误类别具有误导性。
            // 收紧到 24 与 PS 对齐，交叠区归零。
            using(var d=JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth= trusted?24:16 }))
                Keys(d.RootElement, trusted?256:64, trusted?256:16);
        }
        // 手工解析 FLG=0 的 gzip 成员：10 字节固定头 + 原始 deflate 流 + 8 字节 trailer。
        // 必须用 DeflateStream 而不是 GZipStream：.NET 的 GZipStream 会连续解出拼接的多个成员，
        // 于是 "空成员 + 正常成员" 会让首个成员被静默跳过、校验只覆盖末成员（曾据此绕过单成员合同）。
        // DeflateStream 在第一个 deflate 流结束时即停，配合"消费位置必须精确落在 trailer 起点"
        // 才能证明全文只含一个成员。既不扫魔数，也不依赖 MemoryStream 尾位置。
        public static byte[] Gunzip(byte[] input, int maxOutput, CancellationToken token) {
            var clock=Stopwatch.StartNew();
            // 候选合同只收单成员、FLG=0（无名称/注释/EXTRA/HCRC 等可选字段）的 gzip；
            // zip/tar/裸 deflate 拒绝，不自动解包。
            if(input.Length<18 || input[0]!=31 || input[1]!=139 || input[2]!=8 || input[3]!=0)
                throw new InvalidDataException("DIAG_GZIP_FORMAT");
            int dataStart=10;
            int dataEnd=input.Length-8;
            if(dataEnd<=dataStart) throw new InvalidDataException("DIAG_GZIP_INTEGRITY");
            // gzip trailer 是明文、未经认证，可被伪造成"末成员 trailer == 首成员内容 CRC/ISIZE"，
            // 故只看末 8 字节的校验不足以证明单成员（曾实测接受 57B 双成员包）。
            // 单成员证明：逐字节受控流 + DeflateStream，判据见 SegmentReader 注释。
            using(var seg=new SegmentReader(input,dataStart,dataEnd,token))
            using(var ds=new DeflateStream(seg,CompressionMode.Decompress))
            using(var dst=new MemoryStream()) {
                byte[] b=new byte[8192]; int n;
                while((n=ds.Read(b,0,b.Length))>0) {
                    token.ThrowIfCancellationRequested();
                    if(clock.Elapsed.TotalSeconds>30) throw new InvalidDataException("DIAG_DECODE_TIMEOUT");
                    if(dst.Length+n>maxOutput) throw new InvalidDataException("DIAG_EXPANDED_LIMIT");
                    dst.Write(b,0,n);
                }
                // 判据 (B)：必须精确消费到段尾。少消费 = 段内有第二个成员或尾部多余字节。
                if(seg.Consumed!=dataEnd-dataStart) throw new InvalidDataException("DIAG_GZIP_INTEGRITY");
                // 判据 (C)：过程中不得出现 0 字节读。截断流会让 DeflateStream 静默返回成功，
                // 此时消费量可能恰好等于（缩短后的）段长，唯一可靠信号就是这次 EOF。
                if(seg.EofReads!=0) throw new InvalidDataException("DIAG_GZIP_INTEGRITY");
                byte[] output=dst.ToArray();
                uint crc=0xffffffff;
                int count=0;
                foreach(byte v in output) {
                    if((++count & 8191)==0) {
                        token.ThrowIfCancellationRequested();
                        if(clock.Elapsed.TotalSeconds>30) throw new InvalidDataException("DIAG_DECODE_TIMEOUT");
                    }
                    crc^=v;
                    for(int j=0;j<8;j++) crc=(crc>>1)^((crc&1)==0?0u:0xedb88320u);
                }
                crc^=0xffffffff;
                if(output.Length==0 || BitConverter.ToUInt32(input,input.Length-4)!=(uint)output.Length ||
                   BitConverter.ToUInt32(input,input.Length-8)!=crc)
                    throw new InvalidDataException("DIAG_GZIP_INTEGRITY");
                return output;
            }
        }
    }
}
'@ -ErrorAction Stop
}

function ConvertFrom-DiagnosticJson([byte[]]$Bytes, [switch]$TrustedPlatformResponse) {
    Initialize-DiagnosticDecoder
    [EtgmDiagnostic.SafePayload]::ValidateJson($Bytes, [bool]$TrustedPlatformResponse)
    $text = [Text.UTF8Encoding]::new($false, $true).GetString($Bytes)
    return ConvertFrom-Json -InputObject $text -AsHashtable -Depth $(if ($TrustedPlatformResponse) { 24 } else { 16 }) -ErrorAction Stop
}

function Assert-DiagnosticKeys($Object, [string[]]$Keys) {
    if ($Object -isnot [Collections.IDictionary] -or $Object.Count -ne $Keys.Count) { throw 'DIAG_SCHEMA' }
    foreach ($k in $Object.Keys) { if ($Keys -cnotcontains $k) { throw 'DIAG_SCHEMA' } }
}

function Assert-DiagnosticTransportResponse($Response, [string]$Operation) {
    # Transport 是安全边界：返回 null、非对象或缺少必需字段都属于传输契约破坏，
    # 绝不能落进调用方的通用 catch 里退化成 DIAG_OPERATION_FAILED（那样会把
    # “传输返回了垃圾”误报成“载荷解码失败”，掩盖真实原因且允许错误分类重试）。
    # null、空字符串、数组/标量、以及 PSObject 之外的裸对象都不算合法响应。
    if ($null -eq $Response -or $Response -is [string] -or $Response -is [ValueType] -or $Response -is [Collections.IEnumerable]) { throw 'DIAG_TRANSPORT_RESPONSE' }
    # 不用 PSObject.Properties.Name：StrictMode Latest 下空对象会抛“找不到属性 Name”，
    # 那样反而会退化成通用失败码，正是本函数要消除的歧义。
    $properties=@()
    foreach ($property in $Response.PSObject.Properties) { $properties += $property.Name }
    if ($properties.Count -eq 0) { throw 'DIAG_TRANSPORT_RESPONSE' }
    if ($properties -cnotcontains 'Http') { throw 'DIAG_TRANSPORT_RESPONSE' }
    if ($Response.Http -isnot [int] -and $Response.Http -isnot [long]) { throw 'DIAG_TRANSPORT_RESPONSE' }
    if ($Operation -eq 'Authenticate') {
        # Authenticate 必须显式携带 Code。注意真实语义：缺字段时若不放行，后续按 $r.Code 判定会在
        # Set-StrictMode -Version Latest 下抛 PropertyNotFoundException，被调用方通用 catch 归成
        # DIAG_OPERATION_FAILED——仍然是失败，并不存在“缺 Code 就会被当成已认证”的路径；
        # 这里显式抛 DIAG_TRANSPORT_RESPONSE，是为了让“传输契约破坏”不被伪装成“操作失败”而丢失稳定分类。
        if ($properties -cnotcontains 'Code') { throw 'DIAG_TRANSPORT_RESPONSE' }
    } elseif ($Operation -eq 'Message') {
        if ($properties -cnotcontains 'Code' -or $properties -cnotcontains 'Data') { throw 'DIAG_TRANSPORT_RESPONSE' }
    } elseif ($Operation -eq 'Download') {
        # Bytes 允许为 $null（传输层可用空体表达失败），由调用方按上限/长度判定；
        # 但 Bytes 存在时必须是 byte[]，不接受字符串/数组冒充。
        if ($properties -cnotcontains 'Bytes' -or ($null -ne $Response.Bytes -and $Response.Bytes -isnot [byte[]])) { throw 'DIAG_TRANSPORT_RESPONSE' }
    } elseif ($Operation -eq 'Recall') {
        if ($properties -cnotcontains 'Code') { throw 'DIAG_TRANSPORT_RESPONSE' }
    }
    return $Response
}

$script:DiagnosticAllowedCodes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($code in @(
    'DIAG_API_SCHEMA','DIAG_AUTH_FAILED','DIAG_AUTH_SCHEMA','DIAG_BODY_CONTENT',
    'DIAG_CHOOSE_OFFLINE_OR_NETWORK','DIAG_CREDENTIAL_TIMEOUT','DIAG_CREDENTIAL_UNAVAILABLE',
    'DIAG_DECODE_CANCELLED','DIAG_DECODE_TIMEOUT','DIAG_DOWNLOAD_FAILED_OR_LIMIT','DIAG_DOWNLOAD_LIMIT',
    'DIAG_DUPLICATE_JSON_KEY','DIAG_ENVELOPE','DIAG_EXPANDED_LIMIT','DIAG_FILE_KEY',
    'DIAG_FILE_NAME','DIAG_GZIP_FORMAT','DIAG_GZIP_INTEGRITY','DIAG_ID_FORMAT',
    'DIAG_ID_PREFIX','DIAG_INVALID_ID','DIAG_JSON_PARSE','DIAG_JSON_STRUCTURE_LIMIT',
    'DIAG_LIMIT_CONFIGURATION','DIAG_MESSAGE_COUNT','DIAG_MESSAGE_FAILED','DIAG_MESSAGE_ID',
    'DIAG_MESSAGE_SOURCE','DIAG_NETWORK_NOT_AUTHORIZED_USE_EXPLICIT_ALLOWNETWORK',
    'DIAG_OPERATION_FAILED','DIAG_OUTPUT_EXISTS','DIAG_OUTPUT_PARENT_MISSING',
    'DIAG_OUTPUT_ROOT_MUST_EXIST','DIAG_OUTSIDE_ROOT','DIAG_PACKAGE_DECODE_FAILED',
    'DIAG_PAYLOAD_INTEGRITY','DIAG_RANGE','DIAG_READBACK_HASH','DIAG_READBACK_LENGTH',
    'DIAG_RECALL_FAILED','DIAG_REPARSE_PATH','DIAG_RESPONSE_LIMIT','DIAG_RESPONSE_TRUNCATED',
    'DIAG_SCHEMA','DIAG_TRANSPORT_ARGUMENT','DIAG_TRANSPORT_DISPOSED','DIAG_TRANSPORT_FAILED',
    'DIAG_TRANSPORT_OPERATION','DIAG_TRANSPORT_RESPONSE','DIAG_UNPROVEN_RANGE',
    'DIAG_UNSAFE_PATH','DIAG_UTF8_INVALID'
)) { $script:DiagnosticAllowedCodes.Add($code) | Out-Null }

function ConvertFrom-DiagnosticPackage([byte[]]$Bytes, [int]$MaxExpandedBytes, [Threading.CancellationToken]$Token) {
    Initialize-DiagnosticDecoder
    [byte[]]$json=$null
    try { $json=[EtgmDiagnostic.SafePayload]::Gunzip($Bytes, $MaxExpandedBytes, $Token) }
    catch {
        # 解压失败只接受穷举白名单内的码；不接受"长得像 DIAG_* 就放行"的正则自封，
        # 否则任意内部异常把消息拼成 DIAG_XXX 形式就能直达调用者。未知一律泛化。
        $code=$null; $exception=$_.Exception
        while ($null -ne $exception) {
            if ($script:DiagnosticAllowedCodes.Contains([string]$exception.Message)) { $code=$exception.Message; break }
            $exception=$exception.InnerException
        }
        throw ($(if ($code) { $code } else { 'DIAG_PACKAGE_DECODE_FAILED' }))
    }
    $p = ConvertFrom-DiagnosticJson $json
    Assert-DiagnosticKeys $p @('schema','role','protocol','tag','scope','range','log','log_bytes','log_sha256')
    foreach ($key in @('schema','role','tag','scope','log','log_sha256')) {
        if ($p[$key] -isnot [string]) { throw 'DIAG_SCHEMA' }
    }
    if ($p.schema -cne 'etgm-diagnostic/1' -or $p.role -cnotmatch '\A[HCS]\z' -or
        $p.protocol -isnot [long] -and $p.protocol -isnot [int] -or $p.protocol -lt 0 -or $p.protocol -gt [int]::MaxValue -or
        $p.tag -cnotmatch '\A[0-9a-f]{8}\z' -or $p.scope -cne 'current-session' -or
        $p.log -isnot [string] -or [string]::IsNullOrWhiteSpace($p.log) -or $p.log.Contains([char]0)) { throw 'DIAG_SCHEMA' }
    Assert-DiagnosticKeys $p.range @('basis','start','end','original_bytes','truncated')
    if ($p.range.basis -isnot [string] -or $p.range.basis -cne 'explicit-boundary' -or $p.range.truncated -isnot [bool]) { throw 'DIAG_UNPROVEN_RANGE' }
    foreach ($k in @('start','end','original_bytes')) {
        if (($p.range[$k] -isnot [long] -and $p.range[$k] -isnot [int]) -or $p.range[$k] -lt 0) { throw 'DIAG_RANGE' }
    }
    [byte[]]$log = [Text.UTF8Encoding]::new($false, $true).GetBytes($p.log)
    if (($p.log_bytes -isnot [long] -and $p.log_bytes -isnot [int]) -or $p.log_bytes -ne $log.Length -or
        $p.log_sha256 -cnotmatch '\A[0-9a-f]{64}\z' -or (Get-DiagnosticHash $log) -cne $p.log_sha256 -or
        $p.range.end - $p.range.start -ne $log.Length -or $p.range.original_bytes -lt $log.Length -or
        $p.range.truncated -ne ($p.range.original_bytes -gt $log.Length)) { throw 'DIAG_PAYLOAD_INTEGRITY' }
    # 已知 scope/边界声明不是上传者真实性证明，也不能验证原进程是否确实只选当前会话。
    [pscustomobject]@{ Metadata=$p; Json=$json; Log=$log }
}

function Invoke-DiagnosticFetch {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Id,
        [Parameter(Mandatory)][string]$OutputRoot,
        [string]$OutDir,
        [switch]$Keep,
        [Parameter(Mandatory)][scriptblock]$Transport,
        [int]$MaxDownloadBytes=31457280,
        [int]$MaxExpandedBytes=134217728,
        [Threading.CancellationToken]$CancellationToken=[Threading.CancellationToken]::None,
        # 仅供离线失败注入，不来自附件或网络；不改变校验/撤回门。
        [scriptblock]$Checkpoint
    )
    $ErrorActionPreference='Stop'
    $stage='validate-id'; $dest=$null; $verified=$false; $recallAttempted=$false
    $warnings=[Collections.Generic.List[string]]::new(); $files=[Collections.Generic.List[object]]::new()
    $locks=[Collections.Generic.List[IDisposable]]::new()
    $result=[ordered]@{ Success=$false; Stage=$stage; Error=$null; Files=@(); Metadata=$null; Warnings=@(); Recall='not-attempted'; RemoteResidual='message-not-recalled'; RecallHttp=$null; RecallCode=$null; Http=$null; ApiCode=$null; OutputDirectory=$null }
    try {
        $stage='limits'
        if ($MaxDownloadBytes -lt 1 -or $MaxDownloadBytes -gt 31457280 -or $MaxExpandedBytes -lt 1 -or $MaxExpandedBytes -gt 134217728) { throw 'DIAG_LIMIT_CONFIGURATION' }
        $stage='validate-id'
        $parsed=ConvertFrom-DiagnosticId $Id
        $stage='validate-path'; $dest=Get-DiagnosticDestination $OutputRoot $OutDir
        $CancellationToken.ThrowIfCancellationRequested()
        $stage='authenticate'; $r=& $Transport 'Authenticate' @{} $CancellationToken
        $r=Assert-DiagnosticTransportResponse $r 'Authenticate'
        $result.Http=[int]$r.Http; $result.ApiCode=$r.Code
        if ($r.Http -ne 200 -or $r.Code -ne 0) { throw 'DIAG_AUTH_FAILED' }
        $CancellationToken.ThrowIfCancellationRequested()
        $stage='message'; $r=& $Transport 'Message' @{Id=$parsed.MessageId} $CancellationToken
        $r=Assert-DiagnosticTransportResponse $r 'Message'
        $result.Http=[int]$r.Http; $result.ApiCode=$r.Code
        if ($r.Http -ne 200 -or $r.Code -ne 0) { throw 'DIAG_MESSAGE_FAILED' }
        # 注意 @($null).Count 也是 1：必须显式要求恰好一条字典，缺 items 时不能被绕过。
        if ($r.Data -isnot [Collections.IDictionary] -or !$r.Data.Contains('items')) { throw 'DIAG_MESSAGE_COUNT' }
        $items=@($r.Data['items'])
        if ($items.Count -ne 1 -or $items[0] -isnot [Collections.IDictionary]) { throw 'DIAG_MESSAGE_COUNT' }
        $msg=$items[0]
        if ($msg.message_id -cne $parsed.MessageId -or $msg.msg_type -cne 'file' -or
            $msg.chat_id -cne 'oc_c10b0234f4f88a256819b86c9ee3cb29' -or
            $msg.sender -isnot [Collections.IDictionary] -or
            $msg.sender.sender_type -cne 'app' -or $msg.sender.id -cne 'cli_aa462ed5e2381cc1') { throw 'DIAG_MESSAGE_SOURCE' }
        # 仅信任已知通道和发送应用标识，但公开 App-A 仍可被伪造使用。
        # content 边界用专用码：缺失/非字符串/超长与“后续 JSON 形状非法”可区分，
        # 避免把平台字段类型异常误报成文件键问题。
        # 上限按 UTF-8 字节计，与传输层按字节计上限的语义一致：.Length 是 UTF-16 code unit 数，
        # 一个 CJK 字符只记 1 却占 3 字节，按字符计会让实际可接受的字节约为上界 3 倍。
        if ($msg.body -isnot [Collections.IDictionary] -or !$msg.body.Contains('content') -or
            $msg.body['content'] -isnot [string] -or [string]::IsNullOrWhiteSpace($msg.body['content']) -or
            [Text.Encoding]::UTF8.GetByteCount([string]$msg.body['content']) -gt 16384) { throw 'DIAG_BODY_CONTENT' }
        $content=ConvertFrom-DiagnosticJson ([Text.Encoding]::UTF8.GetBytes($msg.body.content))
        # body.content 必须是恰好含 file_key/file_name 的平面对象；数组/嵌套/多余键拒绝，
        # 防止上传者用结构歧义绕过后续键校验。
        if ($content -isnot [Collections.IDictionary] -or
            !(Assert-DiagnosticBodyContentShape $content)) { throw 'DIAG_BODY_CONTENT' }
        if ($content.file_key -isnot [string] -or $content.file_key -cnotmatch '\Afile_[A-Za-z0-9_-]{1,200}\z' -or
            $content.file_name -isnot [string] -or $content.file_name.Length -gt 1024) { throw 'DIAG_FILE_KEY' }
        # 名称只做结构校验，永不作为路径或错误文本输出；恶意名称也不能影响固定安全命名。
        $CancellationToken.ThrowIfCancellationRequested()
        $stage='download'; $result.Http=$null; $result.ApiCode=$null
        $r=& $Transport 'Download' @{Id=$parsed.MessageId; FileKey=$content.file_key; Limit=$MaxDownloadBytes} $CancellationToken
        $r=Assert-DiagnosticTransportResponse $r 'Download'
        $result.Http=[int]$r.Http
        if ($r.Http -ne 200 -or $r.Bytes -isnot [byte[]] -or $r.Bytes.Length -eq 0 -or $r.Bytes.Length -gt $MaxDownloadBytes) { throw 'DIAG_DOWNLOAD_FAILED_OR_LIMIT' }
        $CancellationToken.ThrowIfCancellationRequested()
        $stage='decode'; $package=ConvertFrom-DiagnosticPackage $r.Bytes $MaxExpandedBytes $CancellationToken
        if ($parsed.Role -and ($parsed.Role -cne $package.Metadata.role -or $parsed.Protocol -ne $package.Metadata.protocol -or $parsed.Tag -cne $package.Metadata.tag)) { $warnings.Add('ID_PREFIX_MISMATCH_PAYLOAD_AUTHORITATIVE') }
        if ($package.Metadata.tag -eq '00000000') { $warnings.Add('NO_SESSION_TAG_PAIRING_UNPROVEN') }
        if ($package.Metadata.range.truncated) { $warnings.Add('CURRENT_SESSION_TAIL_TRUNCATED') }
        $warnings.Add('PAYLOAD_DECLARATIONS_NOT_AUTHENTICATED')
        $CancellationToken.ThrowIfCancellationRequested()
        $stage='write'; if ($Checkpoint) { & $Checkpoint 'BeforeWrite' $dest | Out-Null }
        # 网络完成后重新检查，防止长期请求期间替换链接/占用目标。
        $dest=Get-DiagnosticDestination $OutputRoot $dest
        [IO.Directory]::CreateDirectory($dest) | Out-Null
        $result.OutputDirectory=$dest
        foreach ($entry in @(@{Name='diagnostic.log'; Bytes=$package.Log}, @{Name='payload.json'; Bytes=$package.Json})) {
            Assert-DiagnosticPath $dest
            $path=Join-Path $dest $entry.Name
            $stream=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
            try { $stream.Write($entry.Bytes,0,$entry.Bytes.Length); $stream.Flush($true) } finally { $stream.Dispose() }
            $files.Add([pscustomobject]@{Path=$path; Bytes=$entry.Bytes.Length; Sha256=(Get-DiagnosticHash $entry.Bytes)})
        }
        $stage='readback'; if ($Checkpoint) { & $Checkpoint 'BeforeReadback' $dest | Out-Null }
        foreach ($file in $files) {
            Assert-DiagnosticPath $file.Path
            $stream=[IO.File]::Open($file.Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
            $locks.Add($stream) # 持有只读锁直至撤回结束，防止验证后被覆盖/删除。
            if ($stream.Length -ne $file.Bytes) { throw 'DIAG_READBACK_LENGTH' }
            $sha=[Security.Cryptography.SHA256]::Create()
            try { $hash=([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant() } finally { $sha.Dispose() }
            if ($hash -cne $file.Sha256) { throw 'DIAG_READBACK_HASH' }
        }
        $verified=$true; $result.Success=$true; $result.Metadata=$package.Metadata | Select-Object schema,role,protocol,tag,scope,range,log_bytes,log_sha256
        $stage='recall'; if ($Checkpoint) { & $Checkpoint 'BeforeRecall' $dest | Out-Null }
        if ($Keep) { $result.Recall='kept'; $result.RemoteResidual='message-kept-by-request' }
        elseif ($CancellationToken.IsCancellationRequested) { $result.Recall='cancelled-before-recall'; $result.RemoteResidual='message-not-recalled' }
        else {
            $recallAttempted=$true
            $r=& $Transport 'Recall' @{Id=$parsed.MessageId} $CancellationToken
            $r=Assert-DiagnosticTransportResponse $r 'Recall'
            $result.RecallHttp=[int]$r.Http; $result.RecallCode=$r.Code
            if ($r.Http -eq 200 -and $r.Code -eq 0) { $result.Recall='api-accepted'; $result.RemoteResidual='message-recall-accepted-file-retention-unverified' }
            else { $result.Recall='rejected'; $result.RemoteResidual='message-remains-or-unconfirmed' }
        }
        $stage='complete'
    } catch {
        # 外部响应/异常可能含 Secret、Token、路径或原始日志；只向调用者给白名单状态码。
        # 白名单是穷举集合而不是"长得像 DIAG_* 就放行"的正则：后者会让任意内部异常只要把消息
        # 拼成 DIAG_XXX 形式就能自封状态码直达调用者。.NET 静态方法抛出的异常会被 PowerShell
        # 包装成 MethodInvocationException，因此沿 InnerException 链逐层查找，取第一个命中白名单的
        # 消息；任何不在集合内的异常一律归到泛化错误码。
        $result.Error='DIAG_OPERATION_FAILED'
        # 白名单是模块级穷举集合（与包解码共用同一份），不是凭记忆临时列举。
        $allowed=$script:DiagnosticAllowedCodes
        $exception=$_.Exception
        while ($null -ne $exception) {
            if ($allowed.Contains($exception.Message)) { $result.Error=$exception.Message; break }
            $exception=$exception.InnerException
        }
        if ($verified) {
            $result.Success=$true
            $result.Recall=if ($recallAttempted) {'outcome-unknown'} else {'not-attempted-after-local-success'}
            $result.RemoteResidual=if ($recallAttempted) {'recall-response-lost-or-failed-remote-unconfirmed'} else {'message-not-recalled'}
        }
    } finally { foreach ($lock in $locks) { $lock.Dispose() } }
    $result.Stage=$stage; $result.Files=@($files.ToArray()); $result.Warnings=@($warnings.ToArray())
    $result['Summary']=if (!$result.Success) { '取回未完成，未撤回消息；检查失败阶段，已产生的部分本地文件不得当成有效副本。' }
        elseif ($result.Recall -eq 'api-accepted') { '本地已验证；撤回 API 返回成功，平台附件保留情况未验证。' }
        elseif ($result.Recall -eq 'kept') { '本地已验证；按 Keep 保留远端消息，未调用撤回。' }
        else { '本地已验证并保留；消息未确认撤回，群中仍残留或结果未知，请人工处理。' }
    # 失败文件不冒称成功；本工具不自行删除任何文件：local 清理唯一入口是
    # tools/prune_local.ps1 的 schema 3 两段式（PrepareManifest → ApplyPlan + ApprovePlanSha256 + ConfirmQuiescent）。
    [pscustomobject]$result
}
