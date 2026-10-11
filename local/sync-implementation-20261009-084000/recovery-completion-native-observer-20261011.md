# Native Recovery Observer Adjustment

The diagnostic run at `../../build/real-play-20261011-120034-876`
failed before any menu/recovery scenario with the same native access
violation as `../../build/real-play-20261011-115224-473`.
Its flushed startup log reached `RECOVERY startup inventory-observer`
after successfully installing the handshake and journal observers, but
never reached `RECOVERY startup observers-installed`. The failure therefore
occurs while patching `ApplyRecoveryInventory`, not while running recovery.
Both failures, their frozen sources and Windows fault records are retained.

The probe now observes the real `GunInventory.DestroyAllGuns` call on the
current player's inventory only while the product's
`clientJournalRestoreActive` flag is true. The existing exactly-once-per-cycle
inventory assertion is unchanged. Receipts explicitly identify this native
observation point, and the launcher rejects missing/different boundaries.
No product method was modified. Actual execution of unpatched recovery still
needs to be tested; startup success alone will not establish it.

The separate `../../build/real-play-20261011-115600-986` startup stall
occurred before plugin initialization. The retained mini-dump and CDB logs
show `UnityPlayer+0xa702dc` waiting in `user32!DialogBoxParamA`, dialog
resource 9, from the native screen-selector path. The selector gate checks
Shift/Ctrl/Alt via key codes `0x10`, `0x11`, `0x12`. No engine resource,
registry preference, key state or original failure receipt was changed.
