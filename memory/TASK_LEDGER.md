
## api#282 astronomy — 2026-12-13 (API Developer 3)
- MERGED: #283 a8593ed (7-epoch validation harness), #284 4545c845 (Saturn classification = model limitation), #289 c4508fd0 (per-stage isolation, aberration ABSENT).
- Saturn: verdict (3) inherent model limitation. Excluded (1) via independent Python reimplementation (-1292.0" vs -1292.048"), (2) via JD reference + per-body implied time offset (~0 d). JPL says "nominal", never max/RMS; table 2b belongs to table 2a and degrades table 1.
- Filed: #286 (1900-2100 support vs 1800-2050 fit), #287 (flake: ProfileIdentifiersNeverReachLogsTests order-dependent).
- SPICE numerics: NOT mine. dev4 owns it (PR #285). Do not start.
- Next: none assigned. Awaiting architect direction.
