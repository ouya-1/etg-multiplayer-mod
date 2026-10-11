# Offline audio-event inventory

This tool inventories metadata candidates. **It is not synchronization coverage,
network verification, audio-playback validation, or product acceptance.** Every
item is emitted with:

```json
{"synchronization_required":true,"terminal":false,"product_verification":false,"network_independent_exclusion":false,"runtime_ownership":"unresolved"}
```

A network-independent exclusion requires separate user confirmation; the tool
has no option that silently grants one.

## Entry point and prerequisites

- Python 3.13 and the standard library (including SQLite and Expat).
- .NET 8-compatible runtime/SDK for the optional source extractor.
- The already-installed Roslyn DLLs under
  `tools/sync_audit/bin/Debug/net8.0/`; no new parser package is downloaded.
- PowerShell 7, profiles disabled. On this machine use
  `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe`.
- Build and test first as described in `tests/audio_inventory/README.md`.

From a PowerShell 7 `-NoProfile` session at `multiplayer_mod`:

```powershell
py -3.13 -B tools/audio_inventory/inventory.py `
  --project . `
  --audit local/sync-audit-20261009-000500 `
  --out local/sync-implementation-20261009-084000/audio-inventory-NEW-TIMESTAMP/inventory `
  --source-tool local/sync-implementation-20261009-084000/audio-inventory-NEW-TIMESTAMP/source-build/bin/AudioSourceRefs.dll
```

Use a fresh timestamp and real source-tool path. `--out` must not exist. Outputs
are never appended to or replaced. `--chunk-rows` defaults to 10,000 and accepts
1–100,000. Additional metadata catalogs can be supplied with repeated `--catalog`.
The original-ledger `catalog-*/current-catalog.jsonl` files are also discovered;
there is no heuristic “newest is authoritative” selection.

A missing source extractor is an explicit counted scope gap. It does not become
an empty successful source inventory. The source extractor is syntax-only: it
never loads/executes the game's assemblies.

## What is actually supported

### Native bank identity

The named game directory is the parent of `--project`. Discovery traverses its
whole tree, including installed and sandbox copies, without following detected
symlink/junction directories. It examines loose-file signatures, recognized bank
metadata extensions, and files in audio/bank directories. Tool/test fixture
folders and this tool's fresh generated evidence folders are excluded and listed
as such. A large lab/research subtree can make this operation slow; a quiet
bounded progress log is not completion evidence. Windows reads use extended
filesystem spelling internally while hashes and references retain one canonical
absolute input path; no machine long-path policy is changed. The legacy
260-character limit is not an accepted native-discovery exclusion; a dedicated
synthetic fixture retains its before/after discovery counterexample.

The binary parser supports little-endian Wwise `BKHD` version **128**, observed
28/32-byte bank-header payloads, HIRC object envelopes, and type-4 Event IDs with
exactly consumed variable-width action-count / uint32-action-ID vectors. Duplicate
HIRC object IDs in a single bank, invalid lengths, trailing HIRC data, malformed
vectors and invalid DIDX/DATA ranges are rejected. Numeric IDs do not imply event
names. DIDX records retain media ID/range metadata, never audio payloads.

Other HIRC payload semantics and unparsed chunk semantics are counted separately.
In particular, this is not a decoder for action routing, switch containers,
state/RTPC effects, mixer behavior, or playable waveform data. Unknown bank
versions, packed formats, unrecognized audio-directory inputs and unsupported XML
schemas are explicit gaps, not silently skipped inputs. Embedded or encrypted
banks inside arbitrary archives/Unity resources are outside the loose-bank
parser and remain a stated boundary.

### Exact name/ID proof

Only `SoundBanksInfo` XML **SchemaVersion 11 / SoundbankVersion 128** can establish
an explicit declaration-to-native identity relation. A proof requires all of:

1. An exact, case-sensitive `Event Name` / uint32 `Id` declaration.
2. The declaration's exact bank path, resolved within its metadata directory.
3. A parsed bank at that path with the same BKHD bank ID.
4. A parsed HIRC Event with the exact numeric ID in that bank.
5. No conflicting exact name/ID or same-bank ID/name declarations.

The XML does not contain a bank content hash; therefore the report does **not**
claim independent co-generation provenance. Both input byte hashes and the exact
join witnesses are retained so this limitation can be reviewed explicitly.

Generated text tables retain exact Event, Switch, State, Group, Game Parameter,
Bus, Plugin, Device and Media declarations with table/line/byte provenance. Text
Event rows may corroborate an exact XML relation but cannot bind a bank merely
because a neighboring filename looks similar. Switch/state IDs never become
event IDs. No FNV/hash generation or inversion, case folding, fuzzy matching,
neighbor inference, or runtime-owner inference is performed.

### Authored and source references

The tool streams the audit's primary `resource-inventory`, `resource-details`,
`derived-inventory`, `code-inventory`, `code-relations` and `resource-unresolved`
JSONL streams, plus current catalogs. It links original resource/assembly/source
identities from `inputs.json` and verifies available hashes. It does not consume
old coverage/disposition results as acceptance, mutate an inventory integration,
or reparse Unity resource variants owned by another tool.

The C# helper uses local Roslyn syntax trees to retain literal and numeric audio
API arguments, switch/state/bank references, audio-field initializers/assignments
and conventional `Play_`/`Stop_`/`Pause_`/`Resume_` candidates. Comments are excluded;
dynamic expressions are unbound references, not partially accepted prefixes.
Source diagnostics are bounded and contain IDs/spans, never source bodies.
Disabled preprocessor text is counted as unscanned scope. This is **not** semantic
callee binding, expression/value-flow evaluation, reflection/delegate resolution,
or runtime ownership proof. Unknown field conventions and dynamic event names
remain open even when all observed native bank IDs have been enumerated.

## Identity and provenance

- Input identities include the exact path and immutable SHA-256; the same bytes
  at two paths remain separate input occurrences.
- A native event identity includes bank SHA-256, bank ID, event ID and object
  offset; a reused numeric ID in a different bank is not merged globally.
- Exact duplicate bank bytes at the same object offset share the event identity
  but retain every input occurrence.
- Named identities use exact string values, with every declaration/reference
  occurrence retained separately.
- Bank provenance contains chunk offsets, object offsets/IDs/types and byte
  lengths. XML/table provenance contains byte offsets and XML paths/table lines.
- Source spans are explicitly **UTF-16 offsets**, with one-based line/column
  coordinates; they are not mislabeled as UTF-8 byte offsets.
- Audit/catalog provenance contains physical JSONL line/byte spans, record hashes,
  JSON pointers, upstream object IDs/evidence, and verified input links when
  available. Serialized source ownership is not runtime ownership.
- Input hashes are checked before/after parsing and again before reconciliation.
  Integrity failures withhold mapping facts rather than accepting a partial join.

## Artifacts

`metadata.sqlite` is a disk-backed **generated metadata** workspace, not a copy of
native banks/resources and not a CodeGraph database. The primary portable outputs
are chunked JSONL:

| Stream | Contents |
| --- | --- |
| `inputs-*.jsonl` | Input identity, SHA-256, size, role, status and expected hashes |
| `items-*.jsonl` | Exact type-separated identities, occurrence counts, default policy |
| `occurrences-*.jsonl` | Per-occurrence provenance, source/input links, parse status |
| `gaps-*.jsonl` | Counted unsupported, missing, malformed, ambiguous and integrity scopes |
| `facts-*.jsonl` | Native chunk/object index, dependency metadata and exact join witnesses |

`index.json` hashes `result.json` and indexes every chunk by file, row count,
byte size and SHA-256. `result.json` includes exact argument vectors, subprocess
exit codes, tool/dependency hashes, input/occurrence/item/gap counts by type,
discovery counts, elapsed times and explicit scope limitations. Source-extractor
input/output metadata and a bounded log are also retained. No native source body,
IL body, bank byte dump, resource body or waveform copy is emitted.

JSONL is streamed with a 16 MiB physical-record bound and a depth-64 traversal
bound. Over-bound or malformed records are explicit invalid inputs. A large JSONL
file is never read wholesale. Source files are independently bounded at 16 MiB.
Console progress is capped; detailed diagnostics are retained in local JSONL.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Supported inspected scope completed without emitted gaps; not acceptance |
| 2 | Completed with explicit unsupported/unbound/missing-optional scope gaps |
| 3 | Invalid/missing-required/hash-drifted inputs or tool/dependency drift |
| 4 | Existing/unsafe output directory refused without overwrite |
| 1 | Internal failure; inspect the retained manifest/log and do not accept |

An interrupted process is **not** a completed run, even if a database or progress
log exists. Retain that evidence unchanged, verify whether the original process
is still running, then use a fresh output directory for any permitted retry.
Do not confuse a shell's observation timeout with permission to overwrite or
with evidence that the old process has stopped.

## Verification limits

The synthetic suite asserts valid/malformed/duplicate/multiple-bank/unknown-name/
missing/hash-drift/unsupported-version behavior, exact joins, non-joins, streaming,
provenance preservation and exclusive output. Installed metadata runs happen only
after this suite passes. Neither a test pass nor a metadata join proves that the
game played audio, an event has a particular runtime owner, synchronization is
implemented, or a terminal/product-verification gate should become true.
