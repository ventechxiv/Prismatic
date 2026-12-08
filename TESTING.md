# Prismatic proof-of-concept test plan

Record results under **Results** below, keeping them separate from what is only expected. Use a Prismatic-ready mod and disable every other mod for the same mount.

## Setup

1. Build Prismatic (`dotnet build src/Prismatic/Prismatic.csproj -c Release`) and add `src/Prismatic/bin/Release` to Dalamud → Settings → Experimental → Dev Plugin Locations, then enable it.
2. Install your Prismatic-ready mod in Penumbra, enable it, then `/penumbra reload` and resummon.

## Steps

| # | Test | Pass when |
|---|---|---|
| 1 | Base colour | With the plugin off (`/prismatic off`), the paint shows pastel prismatic bands (static fallback), not navy. Try all three **Paint surface** options and note which looks right. |
| 2 | Lit local animation | `/prismatic on`: colours flow front to rear, with one full cycle at a point in about 16 s. Reflections, shadows and the lavender edge shift remain. Check day, night and indoors. |
| 3 | Identification | `/prismatic` → Diagnostics lists your mount: slot/material, the profile name with its id and "built-in", state "animating". |
| 4 | Sync transfer | A second client (alt or friend) paired through Lightless or Mare sees the modded mount. Penumbra on that client shows the synced files. |
| 5 | Remote detection | Second client with Prismatic and "Animate other players' Prismatic mounts" on: Diagnostics lists the first player's mount. |
| 6 | Remote animation | Second client sees the colours flowing, roughly in step with the first client (compare on a call or with screenshots taken at the same moment). |
| 7 | Isolation | A vanilla Regalia Type-G (another player, or yours without the mod) next to it does not change. With "animate others" off, remote mounts show static bands. |
| 8 | Day and night | Repeat 2 and 6 at in-game day and night: lit paint, no neon glow. |
| 9 | No server | Steps 4–6 work with no Prismatic server, using built-in profile #1 only. |
| 10 | Scenario C | A synced observer **without** Prismatic sees static prismatic bands (no animation, no errors). |
| 11 | Safety | `/prismatic off` restores the static colours. Disabling or unloading the plugin restores them too, with no crash. Dismount and remount, zone change, and `/penumbra redraw` all keep working. |
| 12 | Cost | Diagnostics "Update cost" stays well under 1 ms with one or two mounts. |

## Navy investigation

If the paint still looks dark or off: **Diagnostics → Paint surface test**. Enable the override and move specular (DT standard 1), roughness and metalness live, then note the values that look right. If you had opened Prismatic before 0.1.0 rebuilt, reset specular to 1 (the old default was 0.04).

## Results

### 2026-12-07, reference mod v0.4.0 (own client, daylight)
- Step 1: all three surfaces were dark (Mirror colourful only through reflections, Pearl navy, Satin black). Cause: the mod rows had half 11 = 0, which switches off lit diffuse in the DT composite pass. Fixed in v0.4.1. Retest step 1 with v0.4.1.
- Not yet reported: whether the colours move with the plugin on (step 2), the Diagnostics listing (step 3), and the two-client steps.


### 2026-12-07, reference mod v0.4.1 (own client, night; Gloss clear coat and Pearl metallic screenshots)
- Step 1 (partial): **fixed.** The paint is now lit, not black or navy. Several colours show at once along the body (lavender, blue, pink at the front; pearl and pale blue at the doors; yellow at the rear) and blend smoothly. Nothing glows: the paint follows the night lighting.
- Observed: the scene has a strong green/teal night cast (possibly a ReShade preset), which turns yellow olive and white pale blue. Colour accuracy can't be judged until there are daylight shots without post-processing.
- Observed: a black area at the lower front wheel arch in both shots. Unknown whether it is vanilla trim or paint. Check with `/prismatic off`.
- Satin (night): also lit, with softer highlights. The band positions differ between the three shots taken minutes apart, which suggests the colours are moving. This is not yet confirmed as continuous flow.
- Still to report: continuous movement and cycle time with the plugin on (step 2), the Diagnostics listing (step 3), daylight without post-processing, and what the lower front arch looks like with `/prismatic off`.
### 2026-12-07, v0.4.1 follow-up (own client, ReShade off, day and night)
- Step 1: **pass.** Lit pastel prismatic paint by day and night: yellow, pearl, lavender and blue at once, and gold trims stay dark. The lower front arch is vanilla trim, not paint.
- Step 2: **pass.** The user confirms a continuous flow.
- Step 3: **pass.** Diagnostics: own mount, slot 0/mat 0, built-in profile, "animating".
- Step 8 (own client): **pass.** Lit, no glow, in day and night.
- Step 12: **pass.** 0.20 ms CPU per update at 30 Hz (about 6 ms per second, roughly 0.6% of one core).
- Observed: the colours read quite soft or whitish in daylight, and rose is barely visible. This is a tuning question for the user (My paint → saturation and brightness).
- **The user approved the paint as it is (default profile, Gloss clear coat).**
- Still to do: steps 4–7 and 9–11 (second client through sync, isolation, Scenario C, safety).
