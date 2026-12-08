# Prismatic audit log

## 0.1.0 proof of concept (2026-12-07)

| # | Severity | Finding | Status |
|---|---|---|---|
| 1 | High (unverified) | The whole runtime path (colour-table texture swap on a Monster draw object, the file table read from `MaterialResourceHandle.ColorTableSpan`, remote resource handles) is untested in game. | Own client verified in game (TESTING.md steps 1–3, 8, 12). Remote mounts through sync (steps 4–7, 9–11) are still untested. |
| 2 | Medium | Restore on unload must run on the framework thread (texture creation). | Fixed: it runs inline when already on the framework thread, otherwise it is queued with `RunOnFrameworkThread`. |
| 3 | Medium | A dangling pointer is possible if a despawned mount's draw object were remembered. | By design nothing is remembered: every tick re-walks player → mount → draw object → material. `applied` holds only addresses, used as keys and never dereferenced. |
| 4 | Medium | Dyed materials: a restore uploads the undyed file table. Mounts have no dye, but clothing and weapons will. | Open before adding non-mount targets: restore by asking the game to rebuild the slot (or apply the dye first). |
| 5 | Low | A new immutable texture is created per animated material per update (30/s). Penumbra's live preview does the same; the cost is measured in Diagnostics. | Open: check step 12. Fallback: lower Hz or use a dynamic texture. |
| 6 | Low | Pre-release: the built-in profiles were named after a private mod. | Fixed for the 0.1.0 release: renamed "Aurora" (#1) and "Aurora (ornamented)" (#2). The ids are unchanged, so signed files keep working. |
| 7 | Info | Untrusted input: signatures are validated (magic, version, integer bytes, CRC, ranges), and profiles are data only. 20,000 random tables and the vanilla Regalia materials give no false positives. | OK (selftest 28/28). |
| 8 | Info | Isolation: only `CharacterBase.ColorTableTextures` of the walked draw object is replaced. Shared material resources are never written. | OK by construction; to be confirmed by TESTING.md step 7. |

## Day/night glow (2026-12-07)
| # | Severity | Finding | Status |
|---|---|---|---|
| 9 | Info | New profile fields `GlowRow`, `GlowNight` and `GlowDay` are validated: the row can't be a paint or signature row, strengths 0–8. `ApplyGlow` writes only halves 8–10 of that row; covered by selftest. | OK |
| 10 | Low | Embedded (non-built-in) signatures don't carry the glow fields, so custom materials get no day/night glow. | Accepted until a custom-profile need appears. |
| 11 | Medium | Day/night follows the Eorzean clock only: weather, interiors and fixed-time duties aren't detected. | Open |
| 12 | Info | `DayNightRows` (at most 8; rows not paint or signature; colour 0–4; strengths 0–8) are validated, and `ApplyGlow` writes only halves 8–10 of those rows; covered by selftest. | OK |
