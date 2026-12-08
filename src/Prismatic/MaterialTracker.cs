using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Interop;
using Prismatic.Core;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using KernelTexture = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture;

namespace Prismatic;

/// <summary>One animated material on one mount instance, as shown in diagnostics.</summary>
public sealed record TrackedInstance(string Owner, bool Own, int Slot, int Material, string MaterialPath, string Profile, bool Visible, string State);

/// <summary>
/// Finds Prismatic-signed materials on players' mounts and animates them.
///
/// Safety model:
///  * Nothing is cached across ticks except plain numbers: every tick re-walks the live objects (player → mount → draw
///    object → model → material) and re-reads the material's own colour table, so a despawned mount, redraw or
///    material swap cannot leave us writing into freed memory.
///  * Only materials whose file colour table carries a valid, checksummed signature are touched.
///  * We never write into a material resource (shared by every instance using that file). We replace this draw
///    object's own colour-table texture slot (the same per-instance mechanism Penumbra and Glamourer use), so an
///    unrelated Regalia — or the same mod on someone else — is unaffected unless it is itself signed and enabled.
///  * Disabling restores every instance it can still find to the file's own table (the static prismatic fallback).
/// </summary>
public sealed unsafe class MaterialTracker : IDisposable
{
    private readonly Configuration config;
    private readonly SharedClock clock = new();
    private readonly Half[] scratch = new Half[Animator.TableHalves];
    private readonly HashSet<(nint Draw, int Index)> applied = [];
    private DateTime nextTick = DateTime.MinValue;
    private bool wasActive;

    public IReadOnlyList<TrackedInstance> Instances { get; private set; } = [];
    public string LastError { get; private set; } = "";
    public double LastTickMs { get; private set; }
    public SharedClock Clock => clock;

    public MaterialTracker(Configuration config)
    {
        this.config = config;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        // Texture swaps must happen on the game thread; Dalamud normally disposes there, but do not assume it.
        if (Plugin.Framework.IsInFrameworkUpdateThread) RestoreAll();
        else Plugin.Framework.RunOnFrameworkThread(RestoreAll);
    }

    private void OnUpdate(Dalamud.Plugin.Services.IFramework _)
    {
        bool active = config.Enabled && (config.AnimateOwn || config.AnimateOthers);
        if (!active)
        {
            if (wasActive) RestoreAll();
            wasActive = false;
            return;
        }
        wasActive = true;

        var now = DateTime.UtcNow;
        if (now < nextTick) return;
        nextTick = now.AddSeconds(1.0 / Math.Clamp(config.UpdatesPerSecond, 5, 60));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { Walk(restore: false); }
        catch (Exception e) { LastError = e.Message; Plugin.Log.Error(e, "Prismatic update failed"); }
        LastTickMs = sw.Elapsed.TotalMilliseconds;
    }

    /// <summary>Writes every signed material it can find back to its file table and forgets what was applied.</summary>
    public void RestoreAll()
    {
        try { Walk(restore: true); }
        catch (Exception e) { Plugin.Log.Error(e, "Prismatic restore failed"); }
        applied.Clear();
    }

    private void Walk(bool restore)
    {
        var list = new List<TrackedInstance>();
        var seen = new HashSet<(nint, int)>();
        double t = clock.Now;
        var local = Plugin.ObjectTable.LocalPlayer;

        foreach (var obj in Plugin.ObjectTable)
        {
            if (obj is not IPlayerCharacter pc) continue;
            bool own = local != null && pc.Address == local.Address;
            bool wanted = !restore && (own ? config.AnimateOwn : config.AnimateOthers);

            var chara = (GameCharacter*)pc.Address;
            var mount = chara->Mount.MountObject;
            if (mount == null) continue;
            var drawObj = mount->GameObject.DrawObject;
            if (drawObj == null || drawObj->Object.GetObjectType() != ObjectType.CharacterBase) continue;
            var cb = (CharacterBase*)drawObj;
            bool visible = cb->IsVisible;

            var textures = cb->ColorTableTexturesSpan;
            int slots = cb->SlotCount;
            for (int s = 0; s < slots; s++)
            {
                var model = cb->Models[s];
                if (model == null) continue;
                int mats = Math.Min(model->MaterialCount, CharacterBase.MaterialsPerSlot);
                for (int m = 0; m < mats; m++)
                {
                    var mat = model->Materials[m];
                    if (mat == null) continue;
                    var handle = mat->MaterialResourceHandle;
                    if (handle == null || !handle->HasColorTable) continue;
                    var full = handle->ColorTableSpan;
                    if (full.Length < Animator.TableHalves) continue; // legacy 16-row tables cannot carry a signature
                    var file = full[..Animator.TableHalves];
                    if (!Signature.TryRead(file, out var sig, out _)) continue;

                    int index = s * CharacterBase.MaterialsPerSlot + m;
                    if (index >= textures.Length) continue;
                    var key = ((nint)cb, index);
                    var profile = sig.Resolve();
                    string path = handle->FileName.ToString();

                    string state;
                    if (!wanted)
                    {
                        if (applied.Contains(key) || restore) { Upload(ref textures[index], file); }
                        state = own ? "own: off" : "remote: opt-in off";
                    }
                    else if (config.SkipInvisible && !visible)
                    {
                        state = "suspended (not visible)";
                        seen.Add(key);
                    }
                    else
                    {
                        if (own && config.OverrideOwn) profile = ApplyOwnOverrides(profile);
                        file.CopyTo(scratch);
                        Animator.Apply(profile, t, scratch);
                        Animator.ApplyGlow(profile, t, scratch);
                        if (own && config.DebugSurface) ApplyDebugSurface(profile, scratch);
                        state = Upload(ref textures[index], scratch) ? "animating" : "texture create failed";
                        seen.Add(key);
                    }
                    if (!restore)
                        list.Add(new TrackedInstance(pc.Name.TextValue, own, s, m, path,
                            $"{profile.Name} (#{profile.Id}{(sig.ReferencesBuiltIn ? ", built-in" : ", embedded")})", visible, state));
                }
            }
        }

        if (!restore)
        {
            applied.Clear();
            applied.UnionWith(seen);
            Instances = list;
        }
    }

    private AnimationProfile ApplyOwnOverrides(AnimationProfile p)
    {
        var c = p.Clone();
        c.PeriodSeconds = Math.Clamp(config.OwnPeriodSeconds, 1, 600);
        c.CyclesAcross = Math.Clamp(config.OwnCyclesAcross, 1, 3);
        c.Saturation = Math.Clamp(config.OwnSaturation, 0, 2);
        c.Brightness = Math.Clamp(config.OwnBrightness, 0, 2);
        c.Iridescence = Math.Clamp(config.OwnIridescence, 0, 1);
        c.Reverse = config.OwnReverse;
        return c;
    }

    /// <summary>Diagnostics only: live specular / roughness / metalness on the paint rows of your own mount.</summary>
    private void ApplyDebugSurface(AnimationProfile p, Span<Half> table)
    {
        for (int k = 0; k < p.PairCount; k++)
            for (int r = 0; r < 2; r++)
            {
                int row = (p.FirstPair + k) * 2 + r;
                if (row >= Signature.RowStart) return;
                int o = row * Animator.RowHalves;
                var spec = (Half)Math.Clamp(config.DebugSpecular, 0, 2);
                table[o + 4] = spec; table[o + 5] = spec; table[o + 6] = spec;
                table[o + 16] = (Half)Math.Clamp(config.DebugRoughness, 0, 1);
                table[o + 18] = (Half)Math.Clamp(config.DebugMetalness, 0, 1);
            }
    }

    /// <summary>
    /// Replaces one colour-table texture slot of this draw object with a new immutable 8x32 RGBA16F texture holding
    /// <paramref name="table"/>, then releases the previous texture. Same technique as Penumbra's live colour-table preview.
    /// </summary>
    private static bool Upload(ref Pointer<KernelTexture> slot, ReadOnlySpan<Half> table)
    {
        var size = stackalloc int[2];
        size[0] = Animator.RowHalves / 4; // 8 RGBA texels per row
        size[1] = Animator.Rows;
        var tex = Device.Instance()->CreateTexture2D(size, 1, TextureFormat.R16G16B16A16_FLOAT,
            TextureFlags.TextureNoSwizzle | TextureFlags.Immutable | TextureFlags.Managed, 7);
        if (tex == null) return false;
        bool ok;
        fixed (Half* data = table) ok = tex->InitializeContents(data);
        if (!ok) { tex->DecRef(); return false; }
        var old = slot.Value;
        slot = tex;
        if (old != null) old->DecRef();
        return true;
    }
}
