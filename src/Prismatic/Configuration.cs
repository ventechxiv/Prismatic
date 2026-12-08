using Dalamud.Configuration;

namespace Prismatic;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Master switch: off restores every animated material to its file colours.</summary>
    public bool Enabled { get; set; } = true;
    public bool AnimateOwn { get; set; } = true;
    /// <summary>Opt-in: animate Prismatic materials on other players' mounts (assets your sync service already shows you).</summary>
    public bool AnimateOthers { get; set; }
    public bool AskedAboutOthers { get; set; }

    /// <summary>Colour-table updates per second (5-60).</summary>
    public int UpdatesPerSecond { get; set; } = 30;
    /// <summary>Skip instances whose draw object is not visible.</summary>
    public bool SkipInvisible { get; set; } = true;

    // ---- your own mount: live overrides of the profile (not shared with others) ----
    public bool OverrideOwn { get; set; }
    public float OwnPeriodSeconds { get; set; } = 16;
    public int OwnCyclesAcross { get; set; } = 1; // whole numbers keep the band wrap seamless
    public float OwnSaturation { get; set; } = 1;
    public float OwnBrightness { get; set; } = 0.62f;
    public float OwnIridescence { get; set; } = 0.55f;
    public bool OwnReverse { get; set; }

    // ---- diagnostics: live paint-row surface values on your own mount (navy-base investigation) ----
    public bool DebugSurface { get; set; }
    public float DebugSpecular { get; set; } = 1f;     // DT: multiplier on F0 (gear uses 1)
    public float DebugRoughness { get; set; } = 0.2f;
    public float DebugMetalness { get; set; }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
