namespace Prismatic.Core;

/// <summary>An sRGB colour, 0-255 per channel.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Hex(string hex)
    {
        var v = Convert.ToInt32(hex.TrimStart('#'), 16);
        return new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>A colour-table row whose emissive (halves 8-10) = linear colour x a strength that follows day and night.</summary>
public readonly record struct DayNightEmissive(byte Row, float R, float G, float B, float Night, float Day);

public enum Interpolation : byte
{
    /// <summary>Each colour holds, then blends with a cosine ease over the last 70% of its step (linear light).</summary>
    HoldCosine = 0,
    /// <summary>Straight linear-light blend across the whole step.</summary>
    Linear = 1,
}

/// <summary>
/// A versioned, data-only description of how a material's paint rows animate. Nothing in a profile is ever executed:
/// it is numbers that <see cref="Animator"/> turns into colour-table rows. Profiles come from the plugin's built-ins,
/// from locally installed JSON, or embedded in a material's signature rows (see <see cref="Signature"/>).
/// </summary>
public sealed class AnimationProfile
{
    public const int MaxColors = 6;

    /// <summary>Stable identifier. 1-999 = built-in profiles shipped with Prismatic; 1000+ = custom.</summary>
    public ushort Id { get; set; }
    public string Name { get; set; } = "";
    public Rgb[] Colors { get; set; } = [];
    /// <summary>Share of the cycle each colour holds (same length as Colors).</summary>
    public float[] Weights { get; set; } = [];
    /// <summary>Seconds for one full colour cycle to pass a point.</summary>
    public float PeriodSeconds { get; set; } = 16;
    /// <summary>How many colour cycles span all paint bands at once. Keep it a whole number when the id map wraps the bands, or the wrap shows a step.</summary>
    public float CyclesAcross { get; set; } = 1f;
    /// <summary>false = colours travel from band 0 toward the last band (front to rear on the Regalia).</summary>
    public bool Reverse { get; set; }
    public float Saturation { get; set; } = 1;
    /// <summary>Linear multiplier on the lit diffuse colour (1 = the palette colour itself).</summary>
    public float Brightness { get; set; } = 0.62f;
    /// <summary>0-1: how far the grazing-angle row moves toward <see cref="GrazingTint"/>.</summary>
    public float Iridescence { get; set; } = 0.55f;
    public Rgb GrazingTint { get; set; } = Rgb.Hex("#C2AAEE");
    public Interpolation Interpolation { get; set; } = Interpolation.HoldCosine;
    /// <summary>First colour-table pair (row pair) used for paint bands, and how many consecutive pairs.</summary>
    public byte FirstPair { get; set; } = 7;
    public byte PairCount { get; set; } = 8;

    /// <summary>Colour-table row whose emissive (halves 8-10) follows the in-game day/night cycle, or -1 for none.
    /// The file keeps its own fixed value for players without the plugin; see <see cref="Animator.ApplyGlow"/>.</summary>
    public sbyte GlowRow { get; set; } = -1;
    /// <summary>Emissive strength at Eorzean night and at full day (blended through dawn and dusk).</summary>
    public float GlowNight { get; set; }
    public float GlowDay { get; set; }
    /// <summary>More rows that follow day and night with their own colour (for example headlights). At most 8.</summary>
    public DayNightEmissive[] DayNightRows { get; set; } = [];

    /// <summary>Throws <see cref="InvalidDataException"/> describing the first problem, so untrusted data never reaches the GPU.</summary>
    public void Validate()
    {
        void Fail(string m) => throw new InvalidDataException($"profile {Id} '{Name}': {m}");
        if (Colors.Length is < 1 or > MaxColors) Fail($"needs 1-{MaxColors} colours");
        if (Weights.Length != Colors.Length) Fail("weights must match colours");
        if (Weights.Any(w => !float.IsFinite(w) || w <= 0 || w > 25)) Fail("weights must be in (0, 25]");
        if (!float.IsFinite(PeriodSeconds) || PeriodSeconds is < 1 or > 600) Fail("period must be 1-600 s");
        if (!float.IsFinite(CyclesAcross) || CyclesAcross is < 0 or > 8) Fail("cycles across must be 0-8");
        if (!float.IsFinite(Saturation) || Saturation is < 0 or > 2) Fail("saturation must be 0-2");
        if (!float.IsFinite(Brightness) || Brightness is < 0 or > 2) Fail("brightness must be 0-2");
        if (!float.IsFinite(Iridescence) || Iridescence is < 0 or > 1) Fail("iridescence must be 0-1");
        if (!Enum.IsDefined(Interpolation)) Fail("unknown interpolation");
        if (PairCount < 1 || FirstPair + PairCount > Signature.SignaturePair) Fail($"paint pairs must lie in 0-{Signature.SignaturePair - 1}");
        if (GlowRow >= 0)
        {
            if (GlowRow >= Signature.SignaturePair * 2) Fail("glow row must not be in the signature pair");
            if (GlowRow / 2 >= FirstPair && GlowRow / 2 < FirstPair + PairCount) Fail("glow row must not be a paint row");
            if (!float.IsFinite(GlowNight) || !float.IsFinite(GlowDay) || GlowNight is < 0 or > 8 || GlowDay is < 0 or > 8) Fail("glow strengths must be 0-8");
        }
        else if (GlowRow != -1) Fail("glow row must be -1 or a row index");
        if (DayNightRows.Length > 8) Fail("at most 8 day/night rows");
        foreach (var e in DayNightRows)
        {
            if (e.Row >= Signature.SignaturePair * 2) Fail("day/night row must not be in the signature pair");
            if (e.Row / 2 >= FirstPair && e.Row / 2 < FirstPair + PairCount) Fail("day/night row must not be a paint row");
            foreach (var v in new[] { e.R, e.G, e.B }) if (!float.IsFinite(v) || v is < 0 or > 4) Fail("day/night colour must be 0-4");
            if (!float.IsFinite(e.Night) || !float.IsFinite(e.Day) || e.Night is < 0 or > 8 || e.Day is < 0 or > 8) Fail("day/night strengths must be 0-8");
        }
    }

    /// <summary>Deep copy (arrays included), used for local live overrides so built-ins are never mutated.</summary>
    public AnimationProfile Clone()
    {
        var c = (AnimationProfile)MemberwiseClone();
        c.Colors = (Rgb[])Colors.Clone();
        c.Weights = (float[])Weights.Clone();
        c.DayNightRows = (DayNightEmissive[])DayNightRows.Clone();
        return c;
    }
}

/// <summary>Profiles shipped inside Prismatic. Ids are permanent: never renumber or reuse one.</summary>
public static class BuiltInProfiles
{
    public const ushort AuroraId = 1;
    /// <summary>Aurora laid out with ornaments: 7 paint bands (pairs 8-14); pair 7 carries fixed gold and glow channels.</summary>
    public const ushort AuroraOrnateId = 2;

    /// <summary>"Aurora": celestial blue, pearl, sunlight, gold, rose and lavender on 8 paint bands (pairs 7-14).</summary>
    public static AnimationProfile Aurora() => new()
    {
        Id = AuroraId,
        Name = "Aurora",
        Colors = [Rgb.Hex("#83D8F5"), Rgb.Hex("#FFF5E9"), Rgb.Hex("#FFE68A"), Rgb.Hex("#DDB66B"), Rgb.Hex("#F3B8D4"), Rgb.Hex("#C2AAEE")],
        Weights = [2.4f, 2.8f, 2.2f, 1.0f, 1.0f, 1.2f],
        PeriodSeconds = 16,
        CyclesAcross = 1f,
        Saturation = 1,
        Brightness = 0.62f,
        Iridescence = 0.55f,
        GrazingTint = Rgb.Hex("#C2AAEE"),
        FirstPair = 7,
        PairCount = 8,
    };

    /// <summary>Same look as profile 1, laid out for v0.5+ materials: 7 bands on pairs 8-14, glow channels on row 15
    /// following day and night.</summary>
    public static AnimationProfile AuroraOrnate()
    {
        var p = Aurora();
        p.Id = AuroraOrnateId;
        p.Name = "Aurora (ornamented)";
        p.FirstPair = 8;
        p.PairCount = 7;
        p.GlowRow = 15;       // pair 7 row B: the ornament energy channels
        p.GlowNight = 0.3f;   // calibrated in game 2026-12-07 (v0.5.3-cal): clean at night, faint by day
        p.GlowDay = 1f;       // clearly visible in daylight, blooms at night
        // headlights: pair 3 row A warm light, row B blue slit at 0.35x; calibrated in game
        // 2026-12-07: 0.5 best at night (v0.6.0 "Soft"), 1 for daylight
        p.DayNightRows =
        [
            new(6, 1f, 0.8348f, 0.5207f, 0.5f, 1f),             // #FFE9B8 linear (sRGB squared)
            new(7, 0.0181f, 0.1293f, 0.2701f, 0.5f, 1f),        // #3A9BE0 linear x 0.35
        ];
        return p;
    }

    public static AnimationProfile? Get(ushort id) => id switch
    {
        AuroraId => Aurora(),
        AuroraOrnateId => AuroraOrnate(),
        _ => null,
    };
}
