using System;
using System.Collections.Generic;
using Godot;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     Shared Godot 4 spatial shader and lightweight 3D micro-particle library for
///     Match-3 gems, special overlays, and cursed locks. Shaders isolate emissive
///     regions (arcane lightning, molten vents, violet padlock rune, prismatic core)
///     so dark-iron frames and antique-gold bezels stay crisp and rigid.
/// </summary>
public static class TileVfxLibrary
{
    private static Shader? _baseGemShader;
    private static Shader? _lineArcaneShader;
    private static Shader? _bombMoltenShader;
    private static Shader? _colorBombShader;
    private static Shader? _cursedLockShader;

    private static readonly Dictionary<string, ShaderMaterial> _materialCache = new(StringComparer.Ordinal);
    private static QuadMesh? _sparkMeshH;
    private static QuadMesh? _sparkMeshV;
    private static QuadMesh? _emberMesh;
    private static QuadMesh? _wispMesh;

    /// <summary>Releases all statically cached shaders, materials, and particle meshes.</summary>
    public static void ClearCache()
    {
        foreach (var mat in _materialCache.Values)
            if (GodotObject.IsInstanceValid(mat))
                mat.Dispose();
        _materialCache.Clear();

        Release(ref _sparkMeshH);
        Release(ref _sparkMeshV);
        Release(ref _emberMesh);
        Release(ref _wispMesh);
        Release(ref _baseGemShader);
        Release(ref _lineArcaneShader);
        Release(ref _bombMoltenShader);
        Release(ref _colorBombShader);
        Release(ref _cursedLockShader);
    }

    private static void Release<T>(ref T? slot) where T : GodotObject
    {
        if (slot is not null && GodotObject.IsInstanceValid(slot))
            slot.Dispose();
        slot = null;
    }

    private static T GetOrCreate<T>(ref T? slot, Func<T> factory) where T : GodotObject
    {
        if (slot is not null && GodotObject.IsInstanceValid(slot))
            return slot;
        slot = factory();
        return slot;
    }

    /// <summary>
    ///     Returns a cached <see cref="ShaderMaterial" /> for a base gem or Color Bomb.
    ///     Per-tile timing uses <c>instance uniform float tile_seed</c> so one material
    ///     is shared across all tiles of the same texture.
    /// </summary>
    public static ShaderMaterial GetGemShaderMaterial(int colorIndex, SpecialKind special, Texture2D? tex)
    {
        var key = special == SpecialKind.ColorBomb
            ? "gem_colorbomb"
            : $"gem_base_{colorIndex}";
        if (_materialCache.TryGetValue(key, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var mat = new ShaderMaterial
        {
            Shader = special == SpecialKind.ColorBomb ? GetColorBombShader() : GetBaseGemShader()
        };
        if (tex is not null)
            mat.SetShaderParameter("albedo_tex", tex);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>
    ///     Returns a cached <see cref="ShaderMaterial" /> for a special overlay
    ///     (<see cref="SpecialKind.LineH" />, <see cref="SpecialKind.LineV" />, or
    ///     <see cref="SpecialKind.Bomb3x3" />), or null if none applies.
    /// </summary>
    public static ShaderMaterial? GetSpecialShaderMaterial(SpecialKind special, Texture2D? tex)
    {
        if (special is not (SpecialKind.LineH or SpecialKind.LineV or SpecialKind.Bomb3x3))
            return null;

        var key = $"special_{special}";
        if (_materialCache.TryGetValue(key, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var mat = new ShaderMaterial
        {
            Shader = special == SpecialKind.Bomb3x3 ? GetBombMoltenShader() : GetLineArcaneShader()
        };
        if (tex is not null)
            mat.SetShaderParameter("albedo_tex", tex);
        if (special == SpecialKind.LineH)
            mat.SetShaderParameter("horizontal", 1.0f);
        else if (special == SpecialKind.LineV)
            mat.SetShaderParameter("horizontal", 0.0f);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>Returns the cached <see cref="ShaderMaterial" /> for the cursed lock overlay.</summary>
    public static ShaderMaterial GetCursedLockShaderMaterial(Texture2D? tex)
    {
        const string key = "status_cursed_lock";
        if (_materialCache.TryGetValue(key, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var mat = new ShaderMaterial
        {
            Shader = GetCursedLockShader()
        };
        if (tex is not null)
            mat.SetShaderParameter("albedo_tex", tex);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>
    ///     Configures a lightweight <see cref="CpuParticles3D" /> emitter for the given
    ///     special or locked preset. Passing <c>preset == "none"</c> disables emission.
    /// </summary>
    public static void ConfigureMicroParticles(CpuParticles3D particles, string preset, float cellSize)
    {
        ArgumentNullException.ThrowIfNull(particles);

        if (string.Equals(preset, "none", StringComparison.Ordinal))
        {
            particles.Emitting = false;
            particles.Visible = false;
            return;
        }

        var scale = cellSize / Match3Keys.DefaultCellSize;
        particles.Visible = true;
        particles.LocalCoords = true;
        particles.OneShot = false;
        particles.Explosiveness = 0.0f;
        particles.Randomness = 0.35f;
        particles.LifetimeRandomness = 0.3f;
        particles.Gravity = Vector3.Zero;
        particles.Direction = new Vector3(0f, 1f, 0f);
        particles.Spread = 180f;
        particles.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        particles.ScaleAmountMin = 0.65f * scale;
        particles.ScaleAmountMax = 1.15f * scale;
        particles.ScaleAmountCurve = BuildFadeBellCurve();

        switch (preset)
        {
            case "line_h":
                particles.Amount = 6;
                particles.Lifetime = 0.55f;
                particles.Mesh = GetSparkMeshH();
                particles.EmissionBoxExtents = new Vector3(0.06f * scale, 0.025f * scale, 0.01f);
                particles.Direction = new Vector3(1f, 0f, 0f);
                particles.Spread = 180f;
                particles.Flatness = 1.0f;
                particles.InitialVelocityMin = 0.55f * scale;
                particles.InitialVelocityMax = 0.92f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(0.70f, 0.96f, 1.0f, 0.0f),
                    new Color(0.55f, 0.92f, 1.0f, 0.95f),
                    new Color(0.35f, 0.78f, 1.0f, 0.0f));
                break;

            case "line_v":
                particles.Amount = 6;
                particles.Lifetime = 0.55f;
                particles.Mesh = GetSparkMeshV();
                particles.EmissionBoxExtents = new Vector3(0.025f * scale, 0.06f * scale, 0.01f);
                particles.Direction = new Vector3(0f, 1f, 0f);
                particles.Spread = 180f;
                particles.Flatness = 1.0f;
                particles.InitialVelocityMin = 0.55f * scale;
                particles.InitialVelocityMax = 0.92f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(0.70f, 0.96f, 1.0f, 0.0f),
                    new Color(0.55f, 0.92f, 1.0f, 0.95f),
                    new Color(0.35f, 0.78f, 1.0f, 0.0f));
                break;

            case "bomb":
                particles.Amount = 8;
                particles.Lifetime = 0.95f;
                particles.Mesh = GetEmberMesh();
                particles.EmissionBoxExtents = new Vector3(0.34f * scale, 0.34f * scale, 0.02f);
                particles.Direction = new Vector3(0f, 1f, 0.15f);
                particles.Spread = 32f;
                particles.Gravity = new Vector3(0f, 0.22f * scale, 0f);
                particles.InitialVelocityMin = 0.12f * scale;
                particles.InitialVelocityMax = 0.30f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(1.0f, 0.78f, 0.32f, 0.0f),
                    new Color(1.0f, 0.48f, 0.12f, 0.92f),
                    new Color(0.75f, 0.16f, 0.04f, 0.0f));
                break;

            case "color_bomb":
                particles.Amount = 6;
                particles.Lifetime = 1.15f;
                particles.Mesh = GetEmberMesh();
                particles.EmissionShape = CpuParticles3D.EmissionShapeEnum.SphereSurface;
                particles.EmissionSphereRadius = 0.38f * scale;
                particles.Direction = new Vector3(0f, 0f, 1f);
                particles.Spread = 180f;
                particles.InitialVelocityMin = 0.04f * scale;
                particles.InitialVelocityMax = 0.12f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(1.0f, 0.95f, 0.72f, 0.0f),
                    new Color(0.98f, 0.88f, 0.56f, 0.85f),
                    new Color(0.70f, 0.85f, 1.0f, 0.0f));
                break;

            case "cursed_lock":
                particles.Amount = 5;
                particles.Lifetime = 1.20f;
                particles.Mesh = GetWispMesh();
                particles.EmissionBoxExtents = new Vector3(0.18f * scale, 0.12f * scale, 0.02f);
                particles.Direction = new Vector3(0f, 1f, 0.08f);
                particles.Spread = 24f;
                particles.Gravity = new Vector3(0f, 0.16f * scale, 0f);
                particles.InitialVelocityMin = 0.08f * scale;
                particles.InitialVelocityMax = 0.20f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(0.68f, 0.28f, 0.98f, 0.0f),
                    new Color(0.56f, 0.18f, 0.88f, 0.72f),
                    new Color(0.24f, 0.06f, 0.42f, 0.0f));
                break;
        }

        particles.Emitting = true;
    }

    private static Curve BuildFadeBellCurve()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 0.25f));
        c.AddPoint(new Vector2(0.35f, 1.0f));
        c.AddPoint(new Vector2(1f, 0.10f));
        return c;
    }

    private static Gradient BuildColorRamp(Color start, Color mid, Color end)
    {
        var g = new Gradient();
        g.SetOffset(0, 0f);
        g.SetColor(0, start);
        g.SetOffset(1, 1f);
        g.SetColor(1, end);
        g.AddPoint(0.28f, mid);
        return g;
    }

    private static StandardMaterial3D CreateParticleQuadMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
        NoDepthTest = false,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static QuadMesh GetSparkMeshH() => GetOrCreate(ref _sparkMeshH, static () => new QuadMesh
    {
        Size = new Vector2(0.11f, 0.022f),
        Material = CreateParticleQuadMaterial()
    });

    private static QuadMesh GetSparkMeshV() => GetOrCreate(ref _sparkMeshV, static () => new QuadMesh
    {
        Size = new Vector2(0.022f, 0.11f),
        Material = CreateParticleQuadMaterial()
    });

    private static QuadMesh GetEmberMesh() => GetOrCreate(ref _emberMesh, static () => new QuadMesh
    {
        Size = new Vector2(0.036f, 0.036f),
        Material = CreateParticleQuadMaterial()
    });

    private static QuadMesh GetWispMesh() => GetOrCreate(ref _wispMesh, static () => new QuadMesh
    {
        Size = new Vector2(0.055f, 0.055f),
        Material = CreateParticleQuadMaterial()
    });

    private static Shader GetBaseGemShader() => GetOrCreate(ref _baseGemShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

instance uniform float tile_seed = 0.0;
instance uniform float select_boost = 0.0;
instance uniform float clear_flash = 0.0;
instance uniform float lock_darken = 0.0;

void fragment() {
    vec4 tex = texture(albedo_tex, UV);
    if (tex.a < 0.5) {
        discard;
    }

    // Eye-comfortable deep jewel base tone.
    vec3 col = tex.rgb * 0.94;

    // Occasional restrained diagonal candlelight glint sweeping across gem facets.
    float cycle = fract(TIME * 0.16 + tile_seed * 0.37);
    float sweep = cycle * 4.8 - 0.6;
    float diag = UV.x * 0.78 + UV.y * 0.62;
    float band = exp(-pow((diag - sweep) * 14.0, 2.0));
    float luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
    float facet_mask = smoothstep(0.16, 0.52, luma);
    float glint = band * facet_mask * (1.0 - lock_darken * 0.7) * 0.24;

    // Subtle cool desaturation when cursed-locked.
    vec3 locked_col = mix(col, vec3(luma * 0.78) * vec3(0.86, 0.78, 1.05), lock_darken * 0.58);
    col = locked_col;

    // Crisp selection highlight (no rubber scaling needed).
    col *= 1.0 + select_boost * 0.18;
    vec3 emit = vec3(0.95, 0.88, 0.76) * glint + col * (select_boost * 0.16);

    // Clear pop flash.
    col = mix(col, vec3(1.0, 0.96, 0.88), clear_flash * 0.55);
    emit += vec3(1.0, 0.92, 0.76) * (clear_flash * 0.85);

    ALBEDO = col;
    EMISSION = emit;
    ROUGHNESS = 0.34;
    METALLIC = 0.12;
}
"""
    });

    private static Shader GetLineArcaneShader() => GetOrCreate(ref _lineArcaneShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform float horizontal = 0.0;

instance uniform float tile_seed = 0.0;
instance uniform float clear_flash = 0.0;

void fragment() {
    float axis = mix(UV.y, UV.x, horizontal);
    float cross_axis = mix(UV.x, UV.y, horizontal);

    // Pre-sample to detect the ice-blue lightning corridor without distorting spearheads.
    vec4 raw = texture(albedo_tex, UV);
    float is_bolt = smoothstep(0.05, 0.26, raw.b - raw.r * 0.72) * smoothstep(0.42, 0.74, raw.b);
    float mid_corridor = 1.0 - smoothstep(0.32, 0.44, abs(axis - 0.5));
    float bolt_mask = is_bolt * mid_corridor;

    // Localized electric UV crackle ONLY along the central lightning bolt.
    float jitter = (sin(axis * 42.0 + TIME * 24.0 + tile_seed * 9.0) * 0.55
                  + sin(axis * 77.0 - TIME * 31.0 + tile_seed * 4.0) * 0.45) * 0.008 * bolt_mask;
    vec2 warped_uv = UV + mix(vec2(jitter, 0.0), vec2(0.0, jitter), horizontal);
    vec4 tex = texture(albedo_tex, clamp(warped_uv, vec2(0.002), vec2(0.998)));

    if (tex.a < 0.04) {
        discard;
    }

    // Recompute bolt mask on warped sample so spearheads remain 100% rigid antique metal.
    float bolt = smoothstep(0.05, 0.26, tex.b - tex.r * 0.72) * smoothstep(0.42, 0.74, tex.b) * mid_corridor;

    // Bidirectional arcane pulse racing from center outward to both spearheads.
    float dist_center = abs(axis - 0.5) * 2.0;
    float pulse1 = exp(-pow(fract(dist_center * 0.9 - TIME * 1.45 + tile_seed) - 0.5, 2.0) * 26.0);
    float pulse2 = exp(-pow(fract(dist_center * 1.6 - TIME * 2.15 + tile_seed * 1.7) - 0.5, 2.0) * 32.0);
    float surge = 0.95 + (pulse1 * 0.55 + pulse2 * 0.30);

    // Subtle metallic sheen on the ornate spearheads every ~2.6s.
    float sheen_pos = fract(TIME * 0.38 + tile_seed * 0.61) * 2.6 - 0.8;
    float sheen = exp(-pow((axis + cross_axis * 0.4 - sheen_pos) * 10.0, 2.0)) * (1.0 - bolt) * 0.18;

    vec3 metal_col = tex.rgb * (1.0 + sheen);
    vec3 bolt_col = tex.rgb * surge + vec3(0.42, 0.88, 1.0) * (pulse1 * 0.48 * bolt);
    vec3 final_col = mix(metal_col, bolt_col, bolt);
    final_col += vec3(0.75, 0.95, 1.0) * (clear_flash * 0.8);

    ALBEDO = final_col;
    ALPHA = tex.a;
}
"""
    });

    private static Shader GetBombMoltenShader() => GetOrCreate(ref _bombMoltenShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

instance uniform float tile_seed = 0.0;
instance uniform float clear_flash = 0.0;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void fragment() {
    vec4 tex = texture(albedo_tex, UV);
    if (tex.a < 0.04) {
        discard;
    }

    // Isolate ONLY molten-orange fire rune & 4 corner fire vents; dark iron stays dark & rigid.
    float warm_excess = tex.r - tex.b * 1.45;
    float is_lava = smoothstep(0.18, 0.42, warm_excess) * smoothstep(0.44, 0.72, tex.r);

    // Churning radial magma noise + periodic thermal wave from core to 4 corner vents.
    vec2 p = UV - vec2(0.5);
    float r = length(p);
    float n1 = vnoise(UV * 11.0 - normalize(p + vec2(0.0001)) * TIME * 1.35 + vec2(tile_seed * 5.0));
    float n2 = vnoise(UV * 20.0 + vec2(TIME * 0.9, -TIME * 1.1));
    float magma = 0.78 + (n1 * 0.45 + n2 * 0.25);

    float wave_r = fract(TIME * 0.55 + tile_seed * 0.43) * 0.78;
    float heat_wave = exp(-pow((r - wave_r) * 8.5, 2.0));

    vec3 iron_col = tex.rgb * 0.96;
    vec3 lava_col = tex.rgb * (magma + heat_wave * 0.55) + vec3(1.0, 0.42, 0.06) * (heat_wave * 0.42);
    vec3 final_col = mix(iron_col, lava_col, is_lava);
    final_col += vec3(1.0, 0.65, 0.25) * (clear_flash * 0.85);

    ALBEDO = final_col;
    ALPHA = tex.a;
}
"""
    });

    private static Shader GetColorBombShader() => GetOrCreate(ref _colorBombShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

instance uniform float tile_seed = 0.0;
instance uniform float select_boost = 0.0;
instance uniform float clear_flash = 0.0;

vec2 rot2(vec2 p, float a) {
    float s = sin(a);
    float c = cos(a);
    return vec2(p.x * c - p.y * s, p.x * s + p.y * c);
}

void fragment() {
    vec2 p = UV - vec2(0.5);
    float r = length(p);

    // Counter-rotating mechanical astrolabe: outer bronze ring rotates slowly CW,
    // inner prismatic crystal core rotates slowly CCW!
    float outer_mask = smoothstep(0.242, 0.268, r);
    vec2 uv_ring = rot2(p, TIME * 0.18 + tile_seed) + vec2(0.5);
    vec2 uv_core = rot2(p, -TIME * 0.34 - tile_seed) + vec2(0.5);

    vec4 ring_tex = texture(albedo_tex, clamp(uv_ring, vec2(0.002), vec2(0.998)));
    vec4 core_tex = texture(albedo_tex, clamp(uv_core, vec2(0.002), vec2(0.998)));
    vec4 tex = mix(core_tex, ring_tex, outer_mask);

    if (tex.a < 0.05) {
        discard;
    }

    // Subtle diagonal metallic sheen sweeping across the outer antique-gold astrolabe ring.
    float sweep = fract(TIME * 0.34 + tile_seed * 0.5) * 3.2 - 1.1;
    float sheen = exp(-pow((UV.x * 0.75 + UV.y * 0.65 - sweep) * 10.0, 2.0)) * outer_mask * 0.28;

    // Gentle internal prismatic facet shimmer inside the crystal core (no flat HSV wash).
    float ang = atan(p.y, p.x);
    float caustic = (0.5 + 0.5 * sin(ang * 5.0 + TIME * 2.1 + r * 18.0)) * (1.0 - outer_mask);
    vec3 prism = vec3(
        0.5 + 0.5 * sin(ang * 2.0 + TIME * 1.4),
        0.5 + 0.5 * sin(ang * 2.0 + TIME * 1.4 + 2.094),
        0.5 + 0.5 * sin(ang * 2.0 + TIME * 1.4 + 4.188)
    );

    vec3 col = tex.rgb * (0.96 + select_boost * 0.16);
    col += vec3(1.0, 0.90, 0.66) * sheen;
    col += prism * (caustic * 0.14);
    col += vec3(1.0, 0.96, 0.88) * (clear_flash * 0.85);

    ALBEDO = col;
    ALPHA = tex.a;
}
"""
    });

    private static Shader GetCursedLockShader() => GetOrCreate(ref _cursedLockShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

instance uniform float tile_seed = 0.0;
instance uniform float clank_glow = 0.0;

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.23);
    return fract(p.x * p.y);
}

float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x),
        f.y);
}

void fragment() {
    vec4 tex = texture(albedo_tex, UV);
    if (tex.a < 0.04) {
        discard;
    }

    // Isolate ONLY the glowing violet padlock keyhole & tight purple wisps;
    // dark wrought-iron chains stay 100% cold dark iron (zero neon blinking).
    float violet_excess = (tex.b * 0.65 + tex.r * 0.45) - tex.g * 1.05;
    float is_rune = smoothstep(0.06, 0.24, violet_excess) * smoothstep(0.30, 0.60, tex.b);

    // Organic multi-harmonic eerie violet flame flicker.
    float t = TIME + tile_seed * 6.28;
    float flicker = 0.84 + 0.18 * sin(t * 3.1) + 0.12 * sin(t * 7.3) + 0.06 * sin(t * 13.7);

    // Subtle rising shadow-curse mist over the padlock area.
    float mist = vnoise(vec2(UV.x * 7.0, UV.y * 7.0 + TIME * 0.85 + tile_seed * 3.0));
    float lock_region = smoothstep(0.45, 0.72, UV.y) * (1.0 - smoothstep(0.12, 0.34, abs(UV.x - 0.5)));

    vec3 iron_col = tex.rgb * 0.95;
    vec3 rune_col = tex.rgb * (flicker + clank_glow * 0.55)
                  + vec3(0.66, 0.24, 1.0) * (mist * 0.28 * lock_region + clank_glow * 0.35);

    vec3 final_col = mix(iron_col, rune_col, clamp(is_rune + lock_region * mist * 0.14, 0.0, 1.0));
    ALBEDO = final_col;
    ALPHA = tex.a;
}
"""
    });
}
