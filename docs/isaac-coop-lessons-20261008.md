# Isaac Co-op Lessons For The Current Mod

Scope corrected by the user on 2026-10-08: look for useful lessons from Isaac
online co-op for the existing mode, not an architecture replacement.
Keep host-authoritative gameplay and client-only presentation. No lockstep,
rollback, streaming mode, implementation experiment or new dependency is
authorized by this research.

## Public Evidence And Applicable Lessons

| Publicly documented Isaac behavior | Current ETG counterpart | Useful lesson, not an implementation claim |
| --- | --- | --- |
| Repentance+ v1.9.7.9 adds manual online input-delay adjustment. | Existing local response, received-state histories and remote presentation. | Treat responsiveness and remote smoothness as separate measurements. Investigate bounded presentation buffering and host-sample timestamps for bursty arrivals without automatically delaying local input. Isaac's buffering algorithm is not public evidence. |
| The official online announcements request version, seed, participant count, join timing and desync logs for reports. | Frozen product/fixture identities, native logs, frame records and terminal audits already exist. | Add enough correlated evidence to distinguish sampling, arrival, application and display. For current stutter, a frame/entity/sequence trace is more useful than another average-FPS summary. This extends existing diagnostics, not a new logging system or proof of a cause. |
| The 2024 release requires mods disabled and the game restarted for online play. | Protocol, resource admission and session-version checks already exist. | Preserve strict compatibility checks and make gameplay-affecting build/resource/mod mismatches explicit at entry. Do not adopt an indiscriminate ban on all mods without a separate requirement. |
| Official releases explicitly describe join-in-progress, unlock eligibility and return to the lobby after completed online runs. | Existing room/floor admission, recovery, transaction ledgers and ending flows. | Make each participant's joining, readiness, recovery and settlement state unambiguous and auditable. Keep the current independent progression and reward requirements; do not copy Isaac's unlock restrictions, catch-up items or reward rules. |

The highest-value connection to the user's current complaint is the first two
rows: separate input responsiveness from replicated-motion smoothness, then
measure where their timing diverges. Public input-delay controls do not prove
that Isaac uses lockstep or rollback, and do not prove that extra input delay
would help this mod.

## What The Evidence Does Not Say

- Official online play and Steam Remote Play are distinct. Streaming does not
  explain how Isaac's native online simulation synchronizes.
- The inspected primary sources do not establish Isaac's internal topology,
  determinism, snapshot format, rollback or interpolation implementation.
- A shared resource/lifecycle/pure-renderer layer is an ETG-specific reuse idea
  from the separate modding-guide/source review, not a discovered Isaac design.
- Current client hitches, motion-clock hypotheses and native visual failures
  remain open. No performance gain or full-goal acceptance follows from this
  comparison.

## Sources And Research Record

- Nicalis, [Repentance Online Beta announcement, 2023-11-29](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/5395937983658786676).
- Nicalis, [REPENTANCE+ Is Here, 2024-11-19 UTC](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1783238125358311).
- Nicalis, [Repentance+ Beta v1.9.7.9, 2025-02-12](https://steamstore-a.akamaihd.net/news/externalpost/steam_community_announcements/1791482680848177).
- Valve, [Steam Remote Play](https://store.steampowered.com/remoteplay?l=english)
  and [Steamworks Remote Play](https://partner.steamgames.com/doc/features/remoteplay).
- Coordinator independently fetched all three Nicalis announcements through
  the official Steam news API. Text and provenance are preserved under
  `build/real-play-20261008-191941-864/review/isaac-official-news.json`.
- Pi task `task_deb4beee8b74`, dispatch `ctx_455d6301a4e3`, delivered six
  numbered reports and an accepted successful settlement; its terminal was
  released. All 12 messages are preserved in that run's
  `review/pi-postrun-wave/ctx_455d6301a4e3.messages.json`,
  SHA256 `7EE13B65958D3DBC0D27F6C62EA4F0702CD8CFA033B5AC8BA46172DAD60C21EE`.
  The broader architecture comparisons in those messages are historical
  research, not the current task or a migration plan.

See [the native postrun findings](protocol115-native-postrun-20261008.md) for
the independently reproduced paired-frame evidence and unresolved failures,
and [the modding-guide review](modding-guide-reuse-20261008.md) for ETG-specific
reuse ideas. The full 83 requirements, 16 closed and 67 open, are unchanged.
