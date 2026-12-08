# Prismatic

A Dalamud plugin that animates **Prismatic-ready materials**: mods whose material carries a small Prismatic signature in an unused part of its colour table. The paint colours flow continuously while the game still lights them normally (sun, night, shadows, reflections, view-angle colour shift).

- **Own mount:** animates automatically.
- **Other players (opt-in):** if your sync service (Mare-style, Lightless, …) already shows you their modded mount, Prismatic finds the signature in the synced material and animates it too. Prismatic sends and receives nothing itself.
- **Without Prismatic:** people see the same colours standing still (the static fallback written into the mod).

Status: **0.1.0, testing build.** Your own mount is verified in game; other players' mounts through sync are built but not yet tested with a second client. See [ARCHITECTURE.md](ARCHITECTURE.md) for the design and what is tested vs. theory, and [TESTING.md](TESTING.md) for the in-game test plan.

## Install

In Dalamud, open Settings → Experimental → Custom Plugin Repositories and add
`https://raw.githubusercontent.com/ventechxiv/Prismatic/main/repo.json`
(or the combined `https://raw.githubusercontent.com/ventechxiv/DalamudPlugins/main/repo.json`), then install Prismatic from the plugin installer.

To animate other players' mounts, turn on **Animate others** in `/prismatic` → Settings. It only affects your screen.

## Commands

- `/prismatic`: open the window (Settings, My paint, Diagnostics)
- `/prismatic on` / `/prismatic off`: master switch (off restores the static colours)

## Build

```
dotnet build src/Prismatic/Prismatic.csproj -c Release
```

Output: `src/Prismatic/bin/Release/Prismatic.dll`, plus `src/Prismatic/bin/Release/Prismatic/latest.zip` for releases. For testing, add the dll to Dalamud's dev plugin locations.

`src/Prismatic.Core` is plain C# with no game types (profiles, signature codec, animator). The plugin and the mod builder that writes signatures both compile these same files.

## Making a mod Prismatic-ready

1. Use a Dawntrail colour table (32 rows) on a shader with the view-angle row blend (`characterscroll.shpk` is verified).
2. Paint bands use row pairs `FirstPair … FirstPair+PairCount-1` (max pair 14). The id map must **never** select pair 15.
3. Every row needs half 11 = 1 (the DT composite multiplies the lit diffuse by it; 0 = black) and specular around 1 (a multiplier on reflectance).
4. Write the signature into rows 30/31 (pair 15) with `Signature.Write`, and the static fallback colours with `Animator.Apply(profile, 0, table)`.
5. Check the result with `Signature.TryRead` on the bytes you ship.

## Licence

[MIT](LICENSE).
