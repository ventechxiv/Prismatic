namespace Prismatic.Core;

/// <summary>
/// Turns a profile and a time into colour-table rows. Pure maths, no game types: shared by the plugin (every update)
/// and the mod builder (the static fallback written into the file is the same function at t = 0).
///
/// Band k uses pair FirstPair + k: row 2p (A) is the grazing-angle colour and row 2p+1 (B) the facing colour. Materials
/// built for Prismatic set the Dawntrail view-angle blend on row A, so the game itself shades between them per pixel.
/// Only the diffuse colour (halves 0-2) of those rows is written; every other value stays as authored in the file.
/// </summary>
public static class Animator
{
    public const int RowHalves = 32, Rows = 32, TableHalves = RowHalves * Rows;

    /// <summary>Cycle phase (0-1, wraps) for band k at time t.</summary>
    public static double Phase(AnimationProfile p, double timeSeconds, int band)
    {
        double spatial = p.PairCount <= 1 ? 0 : (double)band / p.PairCount * p.CyclesAcross;
        double temporal = timeSeconds / p.PeriodSeconds;
        double ph = p.Reverse ? spatial + temporal : spatial - temporal;
        return ph - Math.Floor(ph);
    }

    /// <summary>Palette colour (sRGB 0-1) at phase t.</summary>
    public static (float R, float G, float B) Sample(AnimationProfile p, double t)
    {
        float total = p.Weights.Sum();
        float x = (float)((t % 1 + 1) % 1) * total;
        int i = 0;
        while (i < p.Colors.Length - 1 && x > p.Weights[i]) { x -= p.Weights[i]; i++; }
        float u = x / p.Weights[i];
        float k = p.Interpolation == Interpolation.Linear ? u : Ease(u);
        var a = p.Colors[i]; var b = p.Colors[(i + 1) % p.Colors.Length];
        return (Mix(a.R, b.R, k), Mix(a.G, b.G, k), Mix(a.B, b.B, k));

        static float Ease(float u) { var k = Math.Clamp((u - 0.3f) / 0.7f, 0, 1); return 0.5f - 0.5f * MathF.Cos(k * MathF.PI); }
        static float Mix(byte a, byte b, float k) { float la = a / 255f, lb = b / 255f; return MathF.Sqrt(la * la + (lb * lb - la * la) * k); }
    }

    /// <summary>Linear diffuse for the facing (B) and grazing (A) rows of a band.</summary>
    public static ((float, float, float) Facing, (float, float, float) Grazing) BandColors(AnimationProfile p, double timeSeconds, int band)
    {
        var (r, g, b) = Sample(p, Phase(p, timeSeconds, band));
        float lum = 0.2989f * r + 0.5866f * g + 0.1145f * b;
        r = Sat(r); g = Sat(g); b = Sat(b);
        var f = (r * r * p.Brightness, g * g * p.Brightness, b * b * p.Brightness);
        float tr = p.GrazingTint.R / 255f, tg = p.GrazingTint.G / 255f, tb = p.GrazingTint.B / 255f, k = p.Iridescence;
        var gz = (L(f.Item1, tr * tr * p.Brightness), L(f.Item2, tg * tg * p.Brightness), L(f.Item3, tb * tb * p.Brightness));
        return (f, gz);

        float Sat(float c) => Math.Clamp(lum + (c - lum) * p.Saturation, 0, 1);
        float L(float a, float t) => a + (t - a) * k;
    }

    /// <summary>
    /// Writes the animated rows into <paramref name="table"/> (1024 halves), which the caller pre-filled with the
    /// material's original table. Never touches rows outside the profile's pairs, and never the signature pair.
    /// </summary>
    public static void Apply(AnimationProfile p, double timeSeconds, Span<Half> table)
    {
        if (table.Length < TableHalves) throw new ArgumentException("table must hold 32 rows x 32 halves");
        for (int k = 0; k < p.PairCount; k++)
        {
            int pair = p.FirstPair + k;
            if (pair >= Signature.SignaturePair) break;
            var (facing, grazing) = BandColors(p, timeSeconds, k);
            Set(table, pair * 2, grazing);       // row A: grazing
            Set(table, pair * 2 + 1, facing);    // row B: facing
        }

        static void Set(Span<Half> t, int row, (float R, float G, float B) c)
        {
            t[row * RowHalves] = (Half)c.R; t[row * RowHalves + 1] = (Half)c.G; t[row * RowHalves + 2] = (Half)c.B;
        }
    }

    /// <summary>Eorzean hour of day (0-24) for a Unix time in seconds: one Eorzean day is 70 real minutes.</summary>
    public static double EorzeaHour(double unixSeconds)
    {
        double et = unixSeconds * 3600.0 / 175.0;
        double h = et / 3600.0 % 24.0;
        return h < 0 ? h + 24 : h;
    }

    /// <summary>0 at night, 1 by day: sunrise blends over 05:00-07:00 ET, sunset over 17:00-19:00 ET.</summary>
    public static float Daylight(double unixSeconds)
    {
        double h = EorzeaHour(unixSeconds);
        return (float)(Smooth(5, 7, h) * (1 - Smooth(17, 19, h)));
        static double Smooth(double a, double b, double x) { var t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    }

    /// <summary>Glow strength at a time: night to day, interpolated geometrically so each step looks even.</summary>
    public static float GlowAt(AnimationProfile p, double unixSeconds) => StrengthAt(p.GlowNight, p.GlowDay, unixSeconds);

    /// <summary>Night-to-day strength at a time (geometric blend; linear if either end is 0).</summary>
    public static float StrengthAt(float night, float day, double unixSeconds)
    {
        float d = Daylight(unixSeconds);
        if (night <= 0 || day <= 0) return night + (day - night) * d;
        return night * MathF.Pow(day / night, d);
    }

    /// <summary>
    /// Writes the day/night glow strength into the emissive (halves 8-10) of the profile's glow row. Kept apart from
    /// <see cref="Apply"/> so the static fallback in a file (Apply at t = 0) keeps the file's own fixed glow. Uses the
    /// in-game clock only: weather, interiors and instances with a fixed sky are not taken into account.
    /// </summary>
    public static void ApplyGlow(AnimationProfile p, double unixSeconds, Span<Half> table)
    {
        if (table.Length < TableHalves) throw new ArgumentException("table must hold 32 rows x 32 halves");
        if (p.GlowRow >= 0 && p.GlowRow < Signature.SignaturePair * 2)
        {
            var g = (Half)GlowAt(p, unixSeconds);
            int o = p.GlowRow * RowHalves;
            table[o + 8] = g; table[o + 9] = g; table[o + 10] = g;
        }
        // further rows (headlights): emissive = their own linear colour x the day/night strength
        foreach (var e in p.DayNightRows)
        {
            if (e.Row >= Signature.SignaturePair * 2) continue;
            float s = StrengthAt(e.Night, e.Day, unixSeconds);
            int o = e.Row * RowHalves;
            table[o + 8] = (Half)(e.R * s); table[o + 9] = (Half)(e.G * s); table[o + 10] = (Half)(e.B * s);
        }
    }
}
