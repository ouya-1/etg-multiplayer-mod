# Native Recovery Probe Startup Failure

The first controlled recovery attempt is retained at
`../../build/real-play-20261011-115224-473`. It launched host A, PID 23752,
which exited before the native menu or any recovery scenario. No client was
launched. This is a failed run, not recovery or native acceptance.

Runner failure:
`EARLY_EXIT_OR_INCOMPLETE A exit=-1073741819 WINDOWS_APPLICATION_FAULT`.
`fault-61071.xml` records `KERNELBASE.dll`, exception `c0000005`, offset
`00000000000c41ca`, at `2026-10-11T03:52:30.3891243Z`.
The last probe line was the existing music observer installation.
The product had completed its normal plugin initialization.

All raw logs, Windows fault evidence, frozen product, probe sources, launch
and finalization receipts remain unchanged. Additional startup stage logging
is being added only to the probe to determine whether recovery observers are
reached. The failure is not attributed to the product transaction without
further evidence.
