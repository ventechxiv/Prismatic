namespace Prismatic.Core;

/// <summary>
/// Prismatic material signature, stored in colour-table pair 15 (rows 30 and 31 = 64 half floats).
///
/// Why there: a Dawntrail colour table has 16 row pairs and the id map picks one per texel. A material whose id map
/// never selects pair 15 never samples rows 30/31, so they can hold data without changing how anything renders
/// (the builder verifies the id map before writing). The rows are part of the .mtrl bytes, so any sync service
/// that copies files byte for byte (Mare / Lightless: content-hash addressed) carries the signature with them.
///
/// Encoding: one byte per half (integers 0-255 are exact in half precision), so nothing is lost to rounding.
///   0-3   'P','R','S','M'
///   4     format version (1)
///   5     flags: bit0 = reference a built-in profile by id (embedded values are the fallback)
///   6-7   profile id (big endian)
///   8     first paint pair, 9 pair count
///   10    colour count n, 11 interpolation, 12 bit0 reverse
///   13-30 colours (6 x RGB), 31-36 weights x10
///   37-38 period x10 seconds (big endian), 39 cycles-across x25, 40 saturation x100, 41 brightness x100
///   42    iridescence x100, 43-45 grazing tint RGB
///   46-61 reserved (0), 62-63 CRC-16/CCITT over bytes 0-61
/// </summary>
public static class Signature
{
    public const int SignaturePair = 15;
    public const int RowStart = SignaturePair * 2;      // row 30
    public const int Length = 64;                        // halves (2 rows x 32)
    public const byte FormatVersion = 1;
    private static readonly byte[] Magic = "PRSM"u8.ToArray();

    public static byte[] EncodeBytes(AnimationProfile p, bool referenceBuiltIn)
    {
        p.Validate();
        var b = new byte[Length];
        Magic.CopyTo(b, 0);
        b[4] = FormatVersion;
        b[5] = (byte)(referenceBuiltIn ? 1 : 0);
        b[6] = (byte)(p.Id >> 8); b[7] = (byte)p.Id;
        b[8] = p.FirstPair; b[9] = p.PairCount;
        b[10] = (byte)p.Colors.Length; b[11] = (byte)p.Interpolation; b[12] = (byte)(p.Reverse ? 1 : 0);
        for (int i = 0; i < p.Colors.Length; i++) { b[13 + i * 3] = p.Colors[i].R; b[14 + i * 3] = p.Colors[i].G; b[15 + i * 3] = p.Colors[i].B; }
        for (int i = 0; i < p.Weights.Length; i++) b[31 + i] = Q(p.Weights[i] * 10);
        int period = Math.Clamp((int)MathF.Round(p.PeriodSeconds * 10), 10, 6000);
        b[37] = (byte)(period >> 8); b[38] = (byte)period;
        b[39] = Q(p.CyclesAcross * 25); b[40] = Q(p.Saturation * 100); b[41] = Q(p.Brightness * 100); b[42] = Q(p.Iridescence * 100);
        b[43] = p.GrazingTint.R; b[44] = p.GrazingTint.G; b[45] = p.GrazingTint.B;
        var crc = Crc16(b.AsSpan(0, 62)); b[62] = (byte)(crc >> 8); b[63] = (byte)crc;
        return b;

        static byte Q(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
    }

    /// <summary>Writes the signature into a full 32x32-half colour table (1024 halves).</summary>
    public static void Write(Span<Half> table, AnimationProfile p, bool referenceBuiltIn)
    {
        var b = EncodeBytes(p, referenceBuiltIn);
        for (int i = 0; i < Length; i++) table[RowStart * 32 + i] = (Half)b[i];
    }

    /// <summary>
    /// Reads a signature from a full colour table. Returns false (with a reason) for anything that is not a complete,
    /// checksummed, valid Prismatic signature: unrelated materials are simply ignored.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<Half> table, out SignatureInfo info, out string reason)
    {
        info = default; reason = "";
        if (table.Length < (RowStart + 2) * 32) { reason = "colour table too small"; return false; }
        var b = new byte[Length];
        for (int i = 0; i < Length; i++)
        {
            var f = (float)table[RowStart * 32 + i];
            if (!float.IsFinite(f) || f < 0 || f > 255 || f != MathF.Floor(f)) { reason = "not a signature (non-byte value)"; return false; }
            b[i] = (byte)f;
        }
        if (!b.AsSpan(0, 4).SequenceEqual(Magic)) { reason = "no PRSM magic"; return false; }
        if (b[4] != FormatVersion) { reason = $"unsupported signature version {b[4]}"; return false; }
        var crc = Crc16(b.AsSpan(0, 62));
        if (b[62] != (byte)(crc >> 8) || b[63] != (byte)crc) { reason = "checksum mismatch"; return false; }
        int n = b[10];
        if (n is < 1 or > AnimationProfile.MaxColors) { reason = "bad colour count"; return false; }
        var p = new AnimationProfile
        {
            Id = (ushort)(b[6] << 8 | b[7]),
            Name = "Embedded profile",
            FirstPair = b[8], PairCount = b[9],
            Interpolation = (Interpolation)b[11], Reverse = (b[12] & 1) != 0,
            Colors = Enumerable.Range(0, n).Select(i => new Rgb(b[13 + i * 3], b[14 + i * 3], b[15 + i * 3])).ToArray(),
            Weights = Enumerable.Range(0, n).Select(i => b[31 + i] / 10f).ToArray(),
            PeriodSeconds = (b[37] << 8 | b[38]) / 10f,
            CyclesAcross = b[39] / 25f, Saturation = b[40] / 100f, Brightness = b[41] / 100f, Iridescence = b[42] / 100f,
            GrazingTint = new Rgb(b[43], b[44], b[45]),
        };
        try { p.Validate(); }
        catch (InvalidDataException e) { reason = e.Message; return false; }
        info = new SignatureInfo(p, (b[5] & 1) != 0, crc);
        return true;
    }

    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var x in data)
        {
            crc ^= (ushort)(x << 8);
            for (int k = 0; k < 8; k++) crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc;
    }
}

/// <summary>A decoded signature: the embedded profile, whether it asks for a built-in by id, and its checksum (stable key).</summary>
public readonly record struct SignatureInfo(AnimationProfile Embedded, bool ReferencesBuiltIn, ushort Checksum)
{
    /// <summary>The profile to animate with: the built-in if referenced and known to this client, else the embedded one.</summary>
    public AnimationProfile Resolve() =>
        ReferencesBuiltIn && BuiltInProfiles.Get(Embedded.Id) is { } b ? b : Embedded;
}
