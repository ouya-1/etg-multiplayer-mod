# Resource owner/variant inventory — phase zero

Standard-library Python 3.10+ (verified with 64-bit Python 3.13). This is an **enumerator**, not mechanism acceptance, runtime coverage, or a replacement Goal/acceptance ledger. It neither launches the game nor reads product source, native source, IL bodies, saved games, installed plugins, or the CodeGraph database. Resource containers and matched managed assemblies are read only to verify SHA-256 identities; no fresh native payload extraction is performed.

## Run

From `multiplayer_mod`, inside PowerShell 7 with profiles disabled:

```powershell
py -3.13 -B tools/variant_inventory/cli.py `
  --audit local/sync-audit-20261009-000500 `
  --out local/sync-implementation-20261009-084000/variant-inventory-<fresh-timestamp> `
  --project . --max-tree-nodes 5000000
```

`--project` is optional. Output must be disjoint from the audit, and is exclusive-created: an existing output is refused without opening or changing anything inside it. The exact audit inputs are `inputs.json`, `inventory.jsonl`, `relations.jsonl`, `resource-details.jsonl`, and `enemy-boss-index.jsonl`.

`run-audited.ps1` supplies a fresh timestamped directory **under the original implementation run**, saves stdout/stderr and a command/exit receipt, and can run this single offline subprocess with `-Background`. It does not create a Goal, ledger, agent, or terminal. Do not confuse its launcher receipt with evidence that enumeration has completed; inspect the new `console.log` and final `runner-result.json`.

Exit codes:

- `0`: input enumeration completed, with explicitly reported unresolved/semantic gaps; **not** a complete global denominator.
- `2`: invalid input/hash identity, malformed records, unexpected tool failure, or an explicit traversal bound made the result incomplete. Retained evidence must not be promoted into completion.
- `3`: refused output/path/runtime; existing evidence is preserved.

## Row and identity contract

All domain rows carry schema `etg.resource-variant-inventory/1` and these initial states:

```json
{"syncRequired":true,"terminal":false,"currentProductRegression":"pending","localIndependent":"unconfirmed"}
```

`items` contains one row for each original resource inventory occurrence, additionally observed configured resource/typed record/owner binding occurrence, and enemy-index occurrence. Malformed rows have explicit unresolved items/gaps. The `nature` values distinguish:

- `structural_object`: serialized file or object identity, not evidence of a visible mechanism;
- `declared_configuration`: configuration/registration whose semantic execution is unproven;
- `concrete_configured_variant`: an actual typed configuration or admitted owner binding, still not acceptance or runtime proof.

The stable original ID remains in `originalInputId`. The versioned `id` is an occurrence identity incorporating the exact input source, owner, field and extraction kind; repeated input rows have distinct occurrence identities even when their original IDs match. Source coordinates include JSONL input name, 1-based line, byte offset/length, and SHA-256 of the original row bytes. Cross-stream observation and ambiguous-candidate relationships also retain the original relation's complete `relationSource` or `bindingSource` coordinates, not merely a line number. New detail observations also retain a precise escaped JSON pointer plus the original scanner-style field path. Embedded FullInspector JSON retains the containing string's source coordinate and decoded field path. Configuration payloads are fingerprinted, not reproduced in output.

Names and class strings are **discovery metadata only**, never an identity key or proof of inheritance/coverage. Different owners and different slots/configurations do not collapse. Original variants matching an exact owner/legacy field are linked to detail observations with `configuration_evidence_alias` relationships, rather than counted again just because two audit streams saw them. Duplicated original evidence remains explicit. Conflicting original object identities are ambiguous and invalidate the input enumeration.

Record-array configuration entries and explicit typed behavior/bullet selectors are enumerated; ordinary scalar fields, numeric arrays and vector/color value structures are not separate mechanisms. These are candidate **configuration/evidence occurrence totals**, not a count of accepted distinct visible mechanisms. Domain hints cover enemy/boss, projectile/bullet, item/passive/synergy, companion, NPC/service, room/floor/environment, player presentation and material/mesh/trail/particle/VFX; unknown types remain `unclassified_resource`.

## Typed references and reachability

Local PPtrs use the full serialized-file identity plus pathID; a pathID alone, object name, class name or file basename is never joined. Every typed pointer occurrence is emitted, including null, malformed, missing, ambiguous and unresolved references. Ambiguous external bindings preserve every candidate binding occurrence separately. Referenced objects are checked against their container hash and original identity evidence.

**Important inherited limitation:** `tools/sync_audit/resources.py` selected external-file candidates by basename. Its full-ID relationships are retained as **unverified candidates**, never promoted into the exact graph. External candidate rows therefore remain `unverified_external_binding` (or a more specific missing/ambiguous state) until an authorized hash-matched native external-table/full-file-identity validation is supplied. No neighbor/name fallback occurs. This is intentionally conservative and can leave substantial denominator gaps.

Declared database/asset-export and enemy-index roots are not proven runtime entry points. The deterministic traversal computes a **union** over admitted exact local identity edges and original declared identity relationships, with one first shortest witness per vertex. It is not the Cartesian set of every root/owner path and does not imply every reference is resolved. Duplicate root rows, relationship occurrences and cyclic/revisited edges survive in their corresponding collections; visited-vertex suppression prevents infinite recursion, not evidence loss. Every depth/node/edge frontier is retained and prevents a complete-for-admitted-edges claim.

FullInspector object-reference PPtrs are retained, but integers inside embedded behavior JSON are not guessed to be object indices: serializer field-type binding remains an explicit gap. Native classes, neighboring classes, and subclass ancestry never establish runtime coverage. Every item witness states whether its exact `subject` or merely its `owner` is witnessed, and records `witnessVertexId`; `configurationOccurrenceReachabilityProven` and `runtimeReachabilityProven` remain false in both cases.

## Bounded output and resource usage

- `items/part-*.jsonl`: owner/configuration/variant occurrences.
- `dependencies/part-*.jsonl`: every retained relationship/reference/provenance occurrence, including unresolved candidates.
- `reconciliation/part-*.jsonl`: one accounting row per original raw inventory row. Nonresource native symbols/methods/fields are accounted for but do not become resource mechanisms.
- `roots`, `reachability`, optional `frontier`: root occurrences, union witnesses and explicit boundaries.
- `gaps`: actionable unresolved/input/semantic records with exact source coordinates.
- `statistics`: exact raw-kind, resource-type, domain-by-nature and item witness-role counts, streamed instead of expanded into an unbounded summary.
- `input_identities`: before/after audit/container/managed/tool identities and historical scanner identity metadata.
- `chunks.jsonl`: streamed chunk index with exact rows, bytes and SHA-256 per file.
- `summary.json`, `index.json`, `command.json`, `report.md`: bounded counts, states, scope, command/exit receipt and remaining work.
- `tool-snapshot`: exact own Python sources used for this run; no native source/payload is copied.

Default chunk bounds are 2,000 rows / 8 MiB; a single metadata row is never split. JSONL is streamed with a default 64 MiB individual-row guard; oversized physical rows are drained/hash-recorded, not silently skipped. Detail traversal defaults to 1,000,000 nodes and depth 256 per tree. Reference traversal defaults to 1,000,000 vertices, 10,000,000 edge occurrences and depth 128. All bounds are CLI flags. A disposable, output-local SQLite index uses a bounded page cache and file-backed temporary storage; it is unrelated to CodeGraph and removed after export. No complete GB JSON file is loaded into memory.

Audit output hashes are freshly captured and rechecked before/after consumption. The old `inputs.json` did not attest to subsequently generated audit JSONL output hashes; this historical-authenticity boundary is explicit rather than invented. Current container/managed hashes must match the original manifest. Summary claims always include `globalDenominatorFinal:false`, `acceptedMechanisms:0`, and `terminalItems:0`.

### Audited count basis and measured bounds

The coordinator confirmed that **644,550** is the combined implementation-ledger evidence basis across source, audit, resource and gap kinds, not the original `inventory.jsonl` line count. This tool independently accounts for all **377,469** raw inventory rows, plus **1,345,937** relation rows, **83,889** detail rows and **262** enemy-index rows; coordinator-owned ledger integration is separate. Never substitute an item occurrence total or a raw-audit line total for that combined ledger denominator.

The preserved first full attempt under `local/sync-implementation-20261009-084000/variant-full-20261009-194111-352` correctly exited `2` with eight explicit 1,000,000-node detail frontiers. `tests/variant_inventory/profile_frontiers.py` hash-verified precisely those source rows and measured a maximum **3,762,996** JSON-shape nodes and depth **6**, without displaying payloads. The documented full-audit command therefore opts into an explicit **5,000,000**-node bound; default safety limits remain unchanged, and neither attempt overwrites the other. Bound exhaustion always remains a failure, never a claim of completed enumeration.

## Executable verification

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' `
  -NoProfile -File tests/variant_inventory/run-tests.ps1
```

The runner exclusive-creates timestamped evidence under the original implementation run. Tests invoke the **actual CLI subprocess**, never import or copy its classifier/resolver, and use only synthetic resource identity bytes. They check same-name owner/configuration variants, cross-file identical pathIDs, missing/ambiguous targets and candidates, null pointers, cycles, duplicate roots and repeated relationship occurrences, source-byte provenance, chunk counts/hashes, deterministic output, malformed detail/typed references, deleted inputs/targets, hash drift, bounded closure and detail trees, raw-audit-only provenance, explicit subject/owner witnesses, FullInspector gaps, and byte-for-byte preservation of existing output. Each subprocess command and exit code is retained with the test results. Failed attempts remain separate evidence rather than overwritten.

`tests/variant_inventory/verify_output.py` is an independent **all-row**, metadata-only verifier: it checks every chunk hash/count, every original audit-row reconciliation, occurrence-ID uniqueness, each item original-ID/source-byte binding, source references including alias/candidate coordinates, all typed unresolved-pointer gaps, raw relationship preservation and summary counts. Resource relationship preservation is checked against the input's resource identity namespace by **original source line plus stable original ID**, independently of the output totals; repeated original IDs therefore cannot hide a dropped relationship occurrence. It imports no enumerator code, reconstructs no classifier, keeps its own disposable local SQLite index, and emits a fresh checks report. Executable tests verify a valid output, reject independently modified sources, and reject a dropped original relationship in a separately corrupted copy while preserving the original valid output.

```powershell
& 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' `
  -NoProfile -File tests/variant_inventory/run-verify.ps1 `
  -Inventory '<completed-fresh-output-directory>/inventory' -Background
```

The verification runner snapshots its own checker, records the exact command/hash/exit code, and creates another timestamped directory under the original implementation run. Verification does not modify enumeration evidence and does not convert a structural owner witness into variant/runtime coverage.
