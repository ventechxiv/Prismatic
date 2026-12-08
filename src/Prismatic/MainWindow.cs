using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Interface.Utility.Raii;
using Prismatic.Core;

namespace Prismatic;

public sealed class MainWindow : Window
{
    private readonly Plugin plugin;
    private Configuration C => plugin.Config;

    public MainWindow(Plugin plugin) : base("Prismatic###PrismaticMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(460, 360), MaximumSize = new Vector2(1400, 1200) };
    }

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs) return;
        Tab("Settings", DrawSettings);
        Tab("My paint", DrawOwn);
        Tab("Diagnostics", DrawDiagnostics);
    }

    private static void Tab(string name, Action draw)
    {
        using var t = ImRaii.TabItem(name);
        if (t) draw();
    }

    private void DrawSettings()
    {
        bool changed = false;
        var enabled = C.Enabled;
        if (ImGui.Checkbox("Enable Prismatic", ref enabled)) { C.Enabled = enabled; changed = true; }
        ImGui.TextDisabled("Off restores every material to the static colours stored in its file.");
        ImGui.Separator();

        var own = C.AnimateOwn;
        if (ImGui.Checkbox("Animate my own mount", ref own)) { C.AnimateOwn = own; changed = true; }
        var others = C.AnimateOthers;
        if (ImGui.Checkbox("Animate other players' Prismatic mounts", ref others)) { C.AnimateOthers = others; changed = true; }
        ImGui.TextWrapped("Other players' mounts only animate if your sync service already shows you their modded "
            + "mount and its material carries a Prismatic signature. Nothing is downloaded or sent by Prismatic; only "
            + "colour values are read, never code.");
        ImGui.Separator();

        int hz = C.UpdatesPerSecond;
        ImGui.SetNextItemWidth(200);
        if (ImGui.SliderInt("Updates per second", ref hz, 5, 60)) { C.UpdatesPerSecond = hz; changed = true; }
        var skip = C.SkipInvisible;
        if (ImGui.Checkbox("Pause mounts that are not visible", ref skip)) { C.SkipInvisible = skip; changed = true; }

        if (changed) C.Save();
    }

    private void DrawOwn()
    {
        bool changed = false;
        ImGui.TextWrapped("Live adjustments for your own mount. They only affect what you see; other players see the "
            + "profile built into the mod.");
        var ov = C.OverrideOwn;
        if (ImGui.Checkbox("Use my adjustments", ref ov)) { C.OverrideOwn = ov; changed = true; }
        using (ImRaii.Disabled(!C.OverrideOwn))
        {
            changed |= Slider("Seconds per colour cycle", C.OwnPeriodSeconds, 4, 60, v => C.OwnPeriodSeconds = v, "%.1f");
            int cyc = C.OwnCyclesAcross; ImGui.SetNextItemWidth(220);
            if (ImGui.SliderInt("Colour cycles across the body", ref cyc, 1, 3)) { C.OwnCyclesAcross = cyc; changed = true; }
            changed |= Slider("Saturation", C.OwnSaturation, 0, 1.5f, v => C.OwnSaturation = v, "%.2f");
            changed |= Slider("Brightness", C.OwnBrightness, 0.1f, 1.5f, v => C.OwnBrightness = v, "%.2f");
            changed |= Slider("Lavender angle shift", C.OwnIridescence, 0, 1, v => C.OwnIridescence = v, "%.2f");
            var rev = C.OwnReverse;
            if (ImGui.Checkbox("Reverse flow direction", ref rev)) { C.OwnReverse = rev; changed = true; }
            if (ImGui.Button("Reset to Aurora defaults"))
            {
                var d = BuiltInProfiles.Aurora();
                C.OwnPeriodSeconds = d.PeriodSeconds; C.OwnCyclesAcross = (int)d.CyclesAcross; C.OwnSaturation = d.Saturation;
                C.OwnBrightness = d.Brightness; C.OwnIridescence = d.Iridescence; C.OwnReverse = d.Reverse;
                changed = true;
            }
        }
        if (changed) C.Save();
    }

    private void DrawDiagnostics()
    {
        var tr = plugin.Tracker;
        ImGui.TextUnformatted($"CPU time per update: {tr.LastTickMs:0.00} ms (performance only) · server clock correction: {tr.Clock.OffsetSeconds} s");
        {
            double now = tr.Clock.Now, h = Animator.EorzeaHour(now); var v2 = BuiltInProfiles.AuroraOrnate();
            ImGui.TextUnformatted($"Eorzea time {(int)h:00}:{(int)(h % 1 * 60):00} · daylight {Animator.Daylight(now):0.00} · glow channels {Animator.GlowAt(v2, now):0.00} (night {v2.GlowNight}, day {v2.GlowDay}) · headlights {(v2.DayNightRows.Length > 0 ? Animator.StrengthAt(v2.DayNightRows[0].Night, v2.DayNightRows[0].Day, now) : 0):0.00}");
        }
        if (tr.LastError.Length > 0) ImGui.TextColored(new Vector4(1, 0.5f, 0.5f, 1), $"Last error: {tr.LastError}");
        if (tr.Instances.Count == 0) ImGui.TextDisabled("No Prismatic materials found on any nearby mount.");
        else
        {
            using var table = ImRaii.Table("inst", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable);
            if (table)
            {
                foreach (var h in new[] { "Owner", "Slot/mat", "Profile", "State", "Material" }) ImGui.TableSetupColumn(h);
                ImGui.TableHeadersRow();
                foreach (var i in tr.Instances)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(i.Own ? $"{i.Owner} (you)" : i.Owner);
                    ImGui.TableNextColumn(); ImGui.TextUnformatted($"{i.Slot}/{i.Material}");
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(i.Profile);
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(i.State);
                    ImGui.TableNextColumn(); ImGui.TextUnformatted(i.MaterialPath);
                }
            }
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Paint surface test (your own mount only)");
        ImGui.TextWrapped("Overrides the paint rows' specular, roughness and metalness live, to tune the finish "
            + "in game. Note the values that look right and report them.");
        bool changed = false;
        var dbg = C.DebugSurface;
        if (ImGui.Checkbox("Override paint surface", ref dbg)) { C.DebugSurface = dbg; changed = true; }
        using (ImRaii.Disabled(!C.DebugSurface))
        {
            changed |= Slider("Specular (x reflectance)", C.DebugSpecular, 0, 2, v => C.DebugSpecular = v, "%.3f");
            changed |= Slider("Roughness", C.DebugRoughness, 0, 1, v => C.DebugRoughness = v, "%.3f");
            changed |= Slider("Metalness", C.DebugMetalness, 0, 1, v => C.DebugMetalness = v, "%.3f");
        }
        if (changed) C.Save();
    }

    private static bool Slider(string label, float value, float min, float max, Action<float> set, string fmt)
    {
        ImGui.SetNextItemWidth(220);
        if (!ImGui.SliderFloat(label, ref value, min, max, fmt)) return false;
        set(value);
        return true;
    }
}
