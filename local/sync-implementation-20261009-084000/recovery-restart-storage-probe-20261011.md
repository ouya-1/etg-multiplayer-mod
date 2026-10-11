# Restart Probe Storage Comparison

The native run `build/real-play-20261011-125327-246` failed while waiting for
the durable journal, before any deliberate process termination. Its frozen
probe compared the entire recovery file with `EncodeClientJournal` output.

`WriteRecoveryFile` wraps that payload using `PackRecoveryFile`: a 44-byte
header contains the magic, format, kind, payload length and SHA256. The
native file was 456 bytes, so the raw file cannot equal its 412-byte payload.
This was a probe comparison error, not evidence that product persistence
failed. The same incorrect comparison also existed in the new-process check.

Both comparisons now call the actual product `ReadRecoveryFile(path, 2)`,
which verifies the envelope and checksum before returning the payload.
The post-termination frozen file remains the full original byte sequence;
neither the original journal nor failed-run evidence is rewritten.

The restart contract adds structured C# checks for both reader call sites,
with missing-reader and wrong-kind counterexamples. A fresh compile-only
and live restart run are still required. The product DLL is unchanged.
