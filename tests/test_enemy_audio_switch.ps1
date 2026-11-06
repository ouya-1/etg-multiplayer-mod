param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = 'ce9c45f6a15b16d4e55b6f4bf19d9c108860db76',
    [ValidateSet('Candidate', 'Baseline', 'WrongGroup')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression,
    [switch]$PrepareOnly,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-enemy-audio-switch-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_UNDER_TEMP' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_ALREADY_EXISTS' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols([string[]]@('AUTHORED_AUDIO_JOURNAL', 'AUTHORED_AUDIO_TRANSPORT', 'AUTHORED_AUDIO_PLAYBACK'))
$source = if ($Variant -eq 'Baseline') { (@(& git -C $root show ($Baseline + ':src/EtgMultiplayerAuthoredAudioPlayback.cs'))) -join "`n" } else { [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerAuthoredAudioPlayback.cs')) }
if ($Variant -eq 'Baseline' -and $LASTEXITCODE -ne 0) { throw 'BASELINE_UNREADABLE' }
if ($Variant -eq 'WrongGroup') {
    if (-not $source.Contains('SetSwitch("CHR_Enemy", template.EnemySwitchState, emitter.gameObject)')) { throw 'SWITCH_MUTATION_TARGET_MISSING' }
    $source = $source.Replace('SetSwitch("CHR_Enemy", template.EnemySwitchState, emitter.gameObject)', 'SetSwitch("WPN_Guns", template.EnemySwitchState, emitter.gameObject)')
}
function Parse([string]$text) {
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    if (@($syntax.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' }).Count) { throw 'SOURCE_SYNTAX_ERROR' }
    return $syntax
}
$tree = Parse $source
function Method($syntax, [string]$name) {
    $found = @($syntax.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw ('METHOD_NOT_UNIQUE_' + $name) }
    return $found[0]
}
$playback = Method $tree 'ApplyAuthoredAudioPlaybackFrame'
$uplink = Method $tree 'ApplyAuthoredAudioUplinkHead'
$gates = @($playback.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Statement.ToString().Contains('EnemyDatabase.GetOrLoadByGuid') })
$gate = if ($gates.Count -eq 1) { $gates[0] } else { $null }
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $playback.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
$condition = if ($null -ne $gate) { $gate.Condition.ToString() } else { '' }
$body = if ($null -ne $gate) { $gate.Statement.ToString() } else { '' }
Check 'only-enemy-event-scope' ($condition.Contains('frame.Kind == AuthoredAudioDeliveryWire.Event && frame.Site <= 4'))
Check 'exact-hurt-death-case-insensitive' ($condition.Contains('string.Equals(frame.Name, "Play_ENM_hurt", StringComparison.OrdinalIgnoreCase)') -and $condition.Contains('string.Equals(frame.Name, "Play_ENM_death", StringComparison.OrdinalIgnoreCase)') -and !$condition.Contains('StartsWith'))
Check 'lookup-uses-delivered-guid' ($body.Contains('AIActor template = EnemyDatabase.GetOrLoadByGuid(frame.Guid);'))
Check 'switch-uses-enemy-group-state-and-same-emitter' ($body.Contains('AkSoundEngine.SetSwitch("CHR_Enemy", template.EnemySwitchState, emitter.gameObject)'))
Check 'optional-prefab-state-keeps-original-post-path' ($body.Contains('template != null && !string.IsNullOrEmpty(template.EnemySwitchState)') -and !$body.Contains('catch') -and !$body.Contains('PostEvent'))
$calls = @($playback.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
$position = @($calls | Where-Object { $_.Expression.ToString() -ceq 'AkSoundEngine.SetObjectPosition' })
$post = @($calls | Where-Object { $_.Expression.ToString() -ceq 'AuthoredAudioPlaybackPostEvent' -and $_.ArgumentList.Arguments[1].ToString() -ceq 'emitter.gameObject' })
$consumers = @($playback.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!ConsumeAuthoredAudioPlayback(stream, frame, held)' })
Check 'switch-after-position-before-consume-and-post' ($null -ne $gate -and $position.Count -eq 1 -and $post.Count -eq 1 -and $consumers.Count -eq 1 -and $position[0].SpanStart -lt $gate.SpanStart -and $gate.Span.End -lt $consumers[0].SpanStart -and $consumers[0].Span.End -lt $post[0].SpanStart)
Check 'switch-refusal-uses-existing-recovery' ($body.Contains('!= AKRESULT.AK_Success)') -and $body.Contains('return RecoverAuthoredAudioPlayback(stream, frame, packet, held);'))
Check 'original-post-consumer-is-single' ($post.Count -eq 1 -and $consumers.Count -eq 1 -and $playback.Body.ToString().Contains('if (frame.Kind == AuthoredAudioDeliveryWire.Position) return true;'))
Check 'gun-duck-uplink-is-not-expanded' (!$uplink.Body.ToString().Contains('EnemyDatabase') -and !$uplink.Body.ToString().Contains('CHR_Enemy'))
$fixture = Parse ([IO.File]::ReadAllText((Join-Path $root 'tests/AuthoredAudioPlaybackTests.cs')))
$cases = Method $fixture 'RunPlaybackCases'
$factory = Method $fixture 'EnemySwitchPacket'
Check 'fixture-exercises-real-wire-feed-and-pump' ($factory.Body.ToString().Contains('AuthoredAudioDeliveryWire.TryRead') -and $factory.Body.ToString().Contains('AuthoredAudioDeliveryWire.Encode') -and $cases.Body.ToString().Contains('playback-enemy-switch-refusal-keeps-head-unposted') -and $cases.Body.ToString().Contains('Feed(client, packet); Pump(client, 2);') -and $cases.Body.ToString().Contains('object.ReferenceEquals(AkSoundEngine.switches[0], AkSoundEngine.lastEmitter)'))
$preparedPaths = @('src/EtgMultiplayerAuthoredAudioCapture.cs', 'src/EtgMultiplayerAuthoredAudioEmitterLease.cs', 'src/EtgMultiplayerAuthoredAudioJournal.cs', 'src/EtgMultiplayerDragunThunderAudio.cs', 'src/EtgMultiplayerEnemyScriptAudio.cs', 'src/EtgMultiplayerAuthoredAudioDelivery.cs', 'src/EtgMultiplayerAuthoredAudioTransport.cs', 'src/EtgMultiplayerAuthoredAudioPlayback.cs', 'tests/AuthoredAudioCaptureTests.cs', 'tests/AuthoredAudioEmitterTests.cs', 'tests/AuthoredAudioQuarantineTests.cs', 'tests/AuthoredAudioListenerTests.cs', 'tests/AuthoredAudioOrderTests.cs', 'tests/AuthoredAudioJournalTests.cs', 'tests/AuthoredAudioTransportTests.cs', 'tests/AuthoredAudioPlaybackNativeFixture.cs', 'tests/AuthoredAudioPlaybackTests.cs', 'tests/AuthoredAudioLifecycleTests.cs', 'tests/AuthoredAudioRecoveryTests.cs', 'tests/AuthoredAudioResidualTests.cs')
foreach ($path in $preparedPaths) { $null = Parse $(if ($path -ceq 'src/EtgMultiplayerAuthoredAudioPlayback.cs') { $source } else { [IO.File]::ReadAllText((Join-Path $root $path)) }) }
$mod = Parse ([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs')))
$hook = (Method $mod 'EnemyEnableHook').ToString().Replace('inst.ObserveOldKingActor(__instance);', 'inst.OnOldKingEnemyEnabled(__instance);')
$null = Parse ("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $hook + "`n} }")
$protocol = Parse ([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProtocol.cs')))
$revision = @($protocol.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'WireProtocol' -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'Revision' })
if ($revision.Count -ne 1) { throw 'PROTOCOL_REVISION_NOT_UNIQUE' }
$null = Parse ("namespace EtgMultiplayer { internal static class AudioFixtureProtocol {`n" + $revision[0].ToString() + "`n} }")
$failed = @($rows | Where-Object { $_.status -ceq 'FAIL' })
$expected = if ($Variant -ceq 'Baseline') { @($rows | Select-Object -First 7 | ForEach-Object { $_.name }) } else { @('switch-uses-enemy-group-state-and-same-emitter') }
$accepted = if ($ExpectRegression) { $Variant -cne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
$null = New-Item -ItemType Directory -Path $output
if ($PrepareOnly) { [IO.File]::WriteAllText((Join-Path $output 'PreparedSource.cs'), $source) }
[ordered]@{
    issue = 601; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted
    expectRegression = [bool]$ExpectRegression; preparedOnly = [bool]$PrepareOnly; preparedSyntaxUnits = 22; preparedFixtureCases = 17
    compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('AST and CSharp5 syntax only; no type binding, Emit or CLR product execution.', 'Eight full audio product units and twelve full fixture units parsed with the three audio test defines, plus real hook/revision slices.', 'EnemyEnableHook unrelated Old King observer is routed through the existing fixture seam; no production hook is changed.', 'EnemyDatabase, Unity and Wwise are explicit fixture models; no real bank selection, voice, audio output or dual-peer timing is executed.')
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if (-not $accepted) { throw 'ENEMY_AUDIO_SWITCH_STATIC_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant + ' output=' + $output)
