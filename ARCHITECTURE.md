# Prismatic architecture

## Problem

The game's only built-in time animation for character materials is the `characterscroll` emissive scroll. Emissive is added light, so it can't look right in both day and night (auto-exposure makes it invisible in sun and neon at night). Lit, reflective, angle-shifting paint that also changes colour over time needs the **lit diffuse colour** to change, and that lives in the colour table. Nothing in the game animates that, so a plugin has to.

## Serverless multiplayer design

| Need | Solution |
|---|---|
| Recognise a Prismatic material on any client | A **signature** in colour-table pair 15 (rows 30/31) of the material itself |
| Get it to other players | Sync services already copy mod files byte-for-byte (content-hash addressed), so the signature travels inside the `.mtrl` |
| Animate the same way everywhere | Deterministic animator + shared time (local UTC corrected to the game server clock) |
| Players without the plugin | The file's own colours are the animator at t = 0: a static prismatic paint |
| No leakage | Only this draw object's colour-table texture slot is replaced, never the shared material resource |

### Why pair 15

Each texel's id map picks one of 16 row pairs. If a material's id map never picks pair 15, rows 30/31 are never sampled, so they can hold data with **no rendering effect**. The mod builder verifies this on the id map it ships. Other identification candidates were rejected:

- File names and paths: sync services re-address files by hash, and paths are not guaranteed to survive.
- Unused shader constants or keys: these change shader permutations or other passes. The user asked that shader params not be touched for identification.
- Custom data channels: Mare-style IPC exposes only handled addresses and MCDF loading, and Lightless exposes nothing generic. There is no way to send profile data.

### Signature format (v1, 64 bytes, one byte per half float)

`PRSM` magic, version, flags (bit 0 = use built-in profile by id), profile id, paint pairs, colours (up to 6), weights, period, cycles across, saturation, brightness, iridescence, grazing tint, reserved, CRC-16/CCITT. Integers 0–255 are exact in half precision. Anything that fails magic, version, integer check, CRC or validation is ignored. Profiles are data only and never executed.

Built-in profiles (ids 1–999) ship with the plugin. A material can reference one by id, with its embedded values used as the fallback for unknown ids. Custom profiles (1000+) are fully embedded in the signature, so they travel with the mod with no local files needed.

### Animation

`Animator.Apply(profile, t, table)` writes only halves 0–2 (diffuse) of the paint rows. Row A (grazing) is tinted toward the grazing colour (lavender) and row B (facing) is the palette colour. The game's view-angle blend (half 19 on row A) shades between them per pixel. Specular, roughness, sheen and metalness stay as authored, so lighting and reflections are unchanged.

Band k's colour is `palette(k/PairCount × CyclesAcross − t/Period)`. With `CyclesAcross` = 1 and an id map that wraps bands by flow position, colours travel continuously across the body.

### Runtime (MaterialTracker)

Each update runs at 30 Hz by default (5–60 configurable), on the framework thread:

1. Walk players in the object table, then `Character.Mount.MountObject`, its draw object, models and materials.
2. Read the material resource's colour table, then `Signature.TryRead`. Unsigned materials are skipped.
3. Skip if disabled for own/others, or if the draw object isn't visible.
4. Copy the file table, apply the animator (and own-mount overrides or debug surface), upload a new 8×32 RGBA16F immutable texture, swap it into `CharacterBase.ColorTableTextures[slot*MaterialsPerSlot+mat]`, and DecRef the old one. This is the same technique Penumbra uses for live colour-table preview.

Nothing is cached between ticks except plain numbers, so despawns and redraws can't leave dangling writes. Disabling or unloading re-walks and uploads the file table back.

## Tested vs. theory

**Tested (offline, production Core code, the reference mod builder's selftest):** 28/28 checks pass:
- the signature survives half precision, and built-in, custom and unknown-id fallback all resolve;
- every corrupted byte probed is rejected, as are non-integer values and an empty table;
- 20,000 random tables give 0 false positives, and the 3 vanilla Regalia materials give 0 false positives;
- the animator writes only paint diffuse and never the signature, and is deterministic, periodic and seamless at the band wrap;
- validation rejects hostile values.

The reference mod's built materials are read back through `Signature.TryRead`, and their static rows equal `Animator(t = 0)`.

**Tested (build):** the plugin compiles against the current Dalamud SDK 15 and ClientStructs with warnings treated as errors.

**Not yet tested in game (theory until the PoC runs; see TESTING.md):**
- that the colour-table texture swap shows on a Monster (mount) draw object;
- that the game doesn't rewrite the slot every frame;
- that `MaterialResourceHandle.ColorTableSpan` holds the file table on remote clients;
- that sync services deliver the `.mtrl` bytes unchanged;
- that unrelated Regalias stay untouched;
- the performance cost.

## Known limitations

- Bands are discrete (8 per colour cycle in the reference mod), with ordered-dither edges. The view-angle blend replaces the id map's in-pair blend, so smooth gradients inside a band aren't available.
- At the band wrap (pair 14 → 7), texture filtering can produce a one-texel line of intermediate bands.
- UV regions reused by distant parts (about 1% of the reference mod's paint, mostly wheel discs) get one flow position.
- Mounts only, for now. The framework (profiles, signature, animator) is target-agnostic; walking Human, Weapon and Demihuman draw objects is the next step for clothing, weapons and hair.
- Shared time is accurate to about a second between clients: invisible in a 16 s cycle, but not frame-exact.
