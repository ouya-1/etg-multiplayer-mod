# Offline audio inventory verification

These tests execute `tools/audio_inventory/inventory.py` as a real subprocess.
All banks, source snippets, JSONL and XML created by this test suite are synthetic;
none is a copy of installed game audio, IL, source or resources.

## Run

Use PowerShell 7 with profiles disabled and Python 3.13 (`python` on this machine
otherwise resolves to a different, old 32-bit interpreter). Build the source
extractor first using the local Roslyn references in
`tools/audio_inventory/SourceRefs.csproj`; the package-source configuration is
empty so the build does not download dependencies.

```powershell
# Run from multiplayer_mod, in the required pwsh.exe -NoProfile session.
$evidence = 'local/sync-implementation-20261009-084000/audio-inventory-' + (Get-Date -Format 'yyyyMMdd-HHmmss-ffff')
if (Test-Path -LiteralPath $evidence) { throw 'Evidence directory already exists' }
New-Item -ItemType Directory -Path $evidence -ErrorAction Stop | Out-Null
dotnet build tools/audio_inventory/SourceRefs.csproj `
  --configfile tools/audio_inventory/NuGet.Config `
  -p:BaseIntermediateOutputPath="$((Resolve-Path $evidence).Path)/source-build/obj/" `
  -o "$evidence/source-build/bin" --nologo
py -3.13 -B tests/audio_inventory/test_inventory.py `
  --out "$evidence/tests" `
  --source-tool "$evidence/source-build/bin/AudioSourceRefs.dll"
```

The `--out` directory must not exist. Generic pytest/unittest discovery skips these
CLI-only fixtures rather than guessing an evidence directory or source-tool path;
the documented CLI invocation must execute all cases with zero skips.
Test directories have short deterministic
case IDs to remain usable on Windows installations without long-path support.
`test-result.json` maps case names to exact subprocess argument vectors, exit
codes, log hashes, and the test/source-tool hashes. Every CLI output contains its
own independently hash-indexed metadata chunks and result manifest.

## Fixture coverage

- Valid bank/event envelopes, XML/table declarations, exact name/ID proof, source
  UTF-16 spans, native object offsets, immutable inputs, and repeatable item and
  occurrence hashes.
- Multiple banks containing the same numeric event ID remain separate bank
  identities; exact duplicate bank bytes share identities but keep all input
  occurrences.
- Duplicate HIRC IDs *within one bank*, truncated banks, inconsistent action
  vectors, malformed XML, forbidden XML DTD/entities and malformed JSONL fail
  closed, with no supported name/ID mapping emitted.
- Multi-byte action counts are validated and consumed exactly.
- Unknown bank versions, XML schemas, packed formats and table sections are
  explicit gaps, not implicit support or empty success.
- Unknown/similar/differently-cased names do not map; conflicting exact
  declarations are ambiguous; a text table does not bind by neighboring filename.
- Dynamic C# string concatenation becomes an unbound reference, not a partially
  accepted prefix; comments and malformed syntax do not become event references.
- Switch/state identifiers remain distinct from numeric event references.
- Missing required audit identities and linked-input hash drift fail closed;
  absent XML-declared banks remain explicitly unresolved dependencies.
- Renamed loose banks inside audio directories are discovered by their signature.
- Native metadata beyond Windows' legacy 260-character path limit remains
  discoverable and exactly joined; extended IO spelling never becomes a second
  input identity. The fixture does not change machine long-path policy.
- Repeated literals retain separate source spans and occurrences.
- JSONL exceeding 20 MiB overall is streamed; a single over-16-MiB physical record
  is explicitly rejected without loading the entire stream.
- Reusing an output directory is refused without changing the previous manifest.
- Every candidate remains `synchronization_required=true`, `terminal=false`,
  `product_verification=false`, `network_independent_exclusion=false`, and
  `runtime_ownership=unresolved` regardless of parser success.

## Interpreting success

A test-suite exit of zero means these offline assertions passed. It does **not**
validate game/audio playback, runtime ownership, network coverage, synchronization
policy, product integration, or acceptance. Installed metadata is inventoried
only after a passing synthetic suite; retained failures and later fixes must use
separate fresh evidence directories rather than overwriting the counterexample.
