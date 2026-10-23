# bullet-king presentation fixtures (#77)

- Instance id: `boss-presentation-bulletking` (`tests/projectile-instances/boss-presentation-bulletking.json`).
- Driver: `tests/RealPlayBossPresentationBulletKing.cs` (partial `RealPlayProbe`).
- Wrapper: `tests/test_boss_presentation_bulletking_native.ps1` (`-ValidateOnly` offline; launch path is only for prometheus).
- Analyzer: `tests/analyze_boss_presentation_bulletking.py` (`--offline` / `--receipts <dir>`).
- Cases: `intro`, `toadie`, `death`; `-ProjectileCount` is the repeat count (default 3) and every (case, repeat) publishes its own receipt.

Boundaries:

- The driver never constructs or replays a native show; it triggers the original components and reads their own state.
- The player health goes through the unique fixture-health entry only (`RequestFixtureHealth`: maximum 100, no refill). The driver never raises or refills player health, and the death-show VFX carry no damage.
- No product source is modified. Known cross-ticket product gaps are recorded as `UNCOVERED(product-gap:<slug>)` with file:line in the instance record and in `docs/current/issue77-boss-presentation-plan-20261024.md`.
- The offline gate does not launch the game; native execution is prometheus-only.
