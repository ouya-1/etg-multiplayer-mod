# Native Test Policy

The user's message m00326 and `user-policy-stop-isolation-20261011-101424.json`
supersede the old save-isolation prerequisite. Isolation research remains stopped.

The supported real-play runner now accepts `-SaveProtectionWaived`. A live run
also requires `-LaunchGame -UserAuthorizedLive`; compile-only use needs no live
authorization. The waiver skips full save backup, save-tree audits, and native
storage/platform isolation acceptance checks. Root Slot inputs still seed the
gameplay fixture. No save restoration or baseline rewriting is introduced.

Process ownership, candidate/installed plugin identity, formal non-save files,
window/runtime checks, fault finalization, and gameplay verdicts remain required.
Receipts explicitly report allowed save changes and unverified native isolation.
The success text is now `PASS real play`; coverage analysis accepts the old text
only for historical compatibility.

Offline checks, no game launched:

- `build/authorized-live-test-20261011-113312-439`: explicit waiver accepted;
  missing live authorization rejected; default protection retained; waived save
  audit does not execute.
- `build/native-storage-launch-block-20261011-113312-403`: 17 checks, zero
  failures, three compiled-script mutations rejected.
- `build/fullrun-coverage-test-20261011-113312-450`: 89 checks passed.

This is a test-policy update, not native acceptance or a published checkpoint.
