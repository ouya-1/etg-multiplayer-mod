# Exact-site dispatch inventory refinement

Offline, .NET 8 / Mono.Cecil metadata tool. This does **not** run or deploy the
product, create an inventory ledger, close synchronization mechanisms, or prove
runtime receiver/return/lookup/callback/resource behavior.

## Build and invoke

Run commands in PowerShell 7 with profiles disabled; on this machine use
`C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`.
From the `multiplayer_mod` directory:

```powershell
$cecil = Join-Path $PWD 'tools\sync_audit\bin\Debug\net8.0\Mono.Cecil.dll'
dotnet build tools/dispatch_resolution/DispatchResolution.csproj "-p:CecilPath=$cecil"
dotnet tools/dispatch_resolution/bin/Debug/net8.0/DispatchResolution.dll `
  --inputs <audit-inputs.json> --unresolved <unresolved.jsonl> --out <fresh-directory>
```

No NuGet/package installation is needed. The project follows the existing
`tools/sync_audit/AuditScan.csproj` .NET 8 / explicit Cecil reference pattern.
The DLL is a tool input, not a fallback source of native target definitions.

`tests/dispatch_resolution/run-tests.ps1` builds both new projects, executes the
actual resolver against Cecil-built synthetic assemblies, and writes command,
exit-code, hash and assertion evidence into a fresh timestamped directory under
`local/sync-implementation-20261009-084000/`. `-EvidenceRoot` can specify a new
nonexistent directory; existing evidence is refused. Failed runs are retained.

`tools/dispatch_resolution/run-offline.ps1` wraps one already-built resolver run.
It requires `-Inputs`, `-Unresolved`, `-ExpectedInputsSha256` and
`-ExpectedUnresolvedSha256`; the wrapper checks both base-ledger identities before
and after invocation and records raw argv, stdout/stderr, exits and hashes.
It does not rebuild the tool or change its outputs to hide a nonzero exit.

## Input and validation

`inputs.json` contains `files` with `path`, `sha256`, `role`. Only
`role="managed_assembly"` entries are candidates; other roles are counted. Paths
can be absolute or relative to the manifest directory. Expected SHA256 values
are mandatory and compared case-insensitively against streams held open with
read-only sharing. The streams are the same ones Cecil reads. Every input and
both ledger files are rehashed before classifications are published; a detected
change downgrades all pending classifications to unresolved.

The UTF8 JSONL stream is read once (optional UTF8 BOM; LF/CRLF accepted). Every
physical line counts toward `inputRows`. Every row with `kind="virtual_dispatch"`
is annotated; other kinds are counted without copying their content. Malformed
lines remain accounted for as invalid and prevent a complete-success receipt.
Duplicate IDs are **not deduplicated**. Duplicate JSON keys are rejected, and a
virtual kind cannot be hidden by another kind key later in the same object.

For each virtual issue the tool verifies:

1. A nonempty original `id` and `subject` and a complete `evidence.site`.
2. The source is explicitly input-listed with a matching current/site SHA256.
3. `site.token` is an actual MethodDef in that exact source module (integer or
   `0x` hexadecimal string), and the historical
   `assembly:<hash>:method:<FullName>` subject agrees with that definition.
4. `site.ilOffset` identifies an actual instruction, and both the evidence and
   instruction opcode are exactly `callvirt`.
5. `evidence.target` is exactly the scanner's declared operand key
   (`AssemblyName::` plus Cecil `MethodReference.FullName`).
6. Cecil resolves the operand, including supported generics and type forwarding,
   using **only explicitly listed, hash-matched assemblies**. The resolver never
   inherits `DefaultAssemblyResolver` or searches the host framework, GAC,
   adjacent DLLs, or arbitrary directories.
7. The selected target is a MethodDef in an allowed module; metadata ambiguity,
   generic arity, calling convention and structural signature mismatches reject
   candidates rather than selecting a nearby/name-similar method.

This is not a full IL verifier or a claim that any call executes successfully.
No native method body or resource is emitted by the tool.

## Outputs and exit semantics

All persistent resolver output files use exclusive-create. The output directory
must not exist; reservation uses a same-parent atomic directory move. A private
scratch spool contains only virtual annotations, is opened exclusive-create, and
is deleted on close after final integrity validation.

`resolutions.jsonl` has one annotation per original virtual occurrence:

- `rawId`: original JSON ID; never regenerated as a semantic/inventory ID.
- `sourceLine`: 1-based physical unresolved-file line, disambiguating duplicates.
- `rawLineSha256`: SHA256 of that decoded line re-encoded as UTF8, excluding BOM
  and line terminator. The original entire unresolved file is also hash-bound.
- `status`, `reason`, original `site`, exact `declaredTarget`.
- `target`: null, or `{path,sha256,token,signature,isVirtual,isFinal,declaringTypeSealed}`
  for the actual resolved definition; token is a numeric Cecil MethodDef token.
- `failureCategory`: null for resolved classifications; otherwise
  `invalid-input`, `resolution-unavailable`, `integrity-failure` or `tool-error`.

Classification is deliberately narrow:

| Definition | Status |
| --- | --- |
| Nonvirtual method | `fixed-declared-target` |
| Final virtual method | `fixed-declared-target` |
| Virtual method declared on a sealed type | `fixed-declared-target` |
| Interface target, even if other flags look fixed | `runtime-dispatch` |
| Otherwise overridable virtual target | `runtime-dispatch` |
| Missing, ambiguous, invalid, unsupported, or outside inputs | `unresolved` |

`result.json` records `schema=1`, command/process identity, actual `exit`, status
and row counts, other-kind counts, `outcome`, `readComplete`, `rowConservation`,
`outputComplete`, unresolved categories/reasons, input/tool/reference DLL hashes,
all managed/native input identities, output hash and bounded error details.
`gameLaunched=false`, `deployed=false`, `productVerification=false` are explicit.

- Exit **0**, `outcome="completed"`: complete enumeration classification without
  unresolved rows or input/tool problems; runtime dispatch may still exist.
- Exit **1**, `outcome="partial-resolution"`: output is complete and hash-valid,
  but some targets are unavailable/unsupported. This is not tool/input failure.
- Exit **1**, `outcome="invalid-input"`: all readable virtual occurrences may be
  present, but invalid callsites, hash failures or other input problems exist.
- Exit **1**, `outcome="failed"`: incomplete/malformed input stream, conservation
  failure or unexpected per-row tool error. Never consume as completed proof.
- Exit **2**: CLI/setup/output/I/O failure. A result receipt may be absent; any
  previously written readable annotations are retained when possible. A missing
  receipt is not success, and existing evidence is never overwritten.

Integration should bind to the ledger `inputs`/`unresolved` identities, verify
`rawLineSha256` at `sourceLine`, and compute its existing canonical enumeration-gap
ID from that original row. These annotations narrow enumeration only; they do
not mark any visible semantic mechanism synchronized or accepted.

## Deliberately unresolved limits

- Every `ModuleReference` scope is conservatively rejected with the reason
  `external-netmodule-unsupported`. This reason labels an unsupported scope;
  it does **not** establish that a missing external file actually exists or is
  required. No netmodule or sibling file is loaded implicitly.
- Some inherited-member references return null from the supplied Cecil resolver.
  They stay `declared-target-not-resolved`; there is no manual traversal or
  neighboring/name-based target inference. Inherited generic signature contexts
  not verified exactly are also explicitly unresolved.
- Duplicate assembly identities, type/forwarder names and full method signatures
  are rejected. Scope-only overloads sharing `FullName` are conservatively
  ambiguous rather than guessed. Host/framework assemblies participate only if
  explicitly included with matching hashes like any other target input.
- Integrity leasing is strongest on Windows; final stream-and-path rehashing is
  also performed. This is an offline inventory tool, not a hostile-filesystem
  sandbox or a proof of runtime loading, receiver types, return values, resource
  reachability, callbacks, lookup outcomes or multiplayer behavior.

The executable suite uses actual CLI invocations and explicitly selected fixture
MethodDefs/flags as expectations, not a copied classifier. It covers the positive
matrix, generic overloads, forwarding, missing/non-input dependencies, hash drift,
invalid sites/signatures/conventions/arity, ambiguous definitions, cycles,
duplicate IDs/JSON keys, row conservation, verdict categories and fresh-output
protection. Its before artifact quotes only the current **scanner tool source**
`AuditScan.cs:128-130`, whose opcode-only branch emits `virtual_dispatch` for every
`callvirt`, including nonvirtual declarations; this is an inventory refinement,
not evidence of a game defect.
