using System;
using System.Collections.Generic;
using Godot;

namespace Origo.Match3Demo;

/// <summary>
///     Shared Godot 4 spatial shader and lightweight 3D particle factory for the
///     right-side Blood Moon Gothic Cathedral arena: character rim/hit/frost shaders,
///     swirling crypt portal, scrolling cathedral moonlight mist, arcane crossbow
///     bolts, curse hex orbs, and sacred smite pillars.
/// </summary>
public static class BattleVfxLibrary
{
    private static Shader? _characterShader;
    private static Shader? _backdropShader;
    private static Shader? _cryptPortalShader;
    private static Shader? _holyPillarShader;
    private static Shader? _energyBoltShader;
    private static Shader? _curseOrbShader;

    private static readonly Dictionary<string, ShaderMaterial> _materialCache = new(StringComparer.Ordinal);
    private static QuadMesh? _sparkQuad;
    private static QuadMesh? _emberQuad;
    private static QuadMesh? _mistQuad;
    private static QuadMesh? _flameQuad;

    /// <summary>Releases all statically cached battle shaders, materials, and particle quads.</summary>
    public static void ClearCache()
    {
        foreach (var mat in _materialCache.Values)
            if (GodotObject.IsInstanceValid(mat))
                mat.Dispose();
        _materialCache.Clear();

        Release(ref _sparkQuad);
        Release(ref _emberQuad);
        Release(ref _mistQuad);
        Release(ref _flameQuad);
        Release(ref _characterShader);
        Release(ref _backdropShader);
        Release(ref _cryptPortalShader);
        Release(ref _holyPillarShader);
        Release(ref _energyBoltShader);
        Release(ref _curseOrbShader);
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
    ///     Returns a cached <see cref="ShaderMaterial" /> for an HD-2D character sprite.
    ///     Supports per-instance hit flash, frost sheen, danger rim, and subtle cape/cloth sway
    ///     without any rubber sprite stretching.
    /// </summary>
    public static ShaderMaterial GetCharacterShaderMaterial(string cacheKey, Texture2D? tex)
    {
        var key = $"char_{cacheKey}";
        if (_materialCache.TryGetValue(key, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var mat = new ShaderMaterial { Shader = GetCharacterShader() };
        if (tex is not null)
            mat.SetShaderParameter("albedo_tex", tex);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>Returns the atmospheric Gothic cathedral backdrop shader material.</summary>
    public static ShaderMaterial CreateBackdropShaderMaterial(Texture2D? tex)
    {
        var mat = new ShaderMaterial { Shader = GetBackdropShader() };
        if (tex is not null)
            mat.SetShaderParameter("albedo_tex", tex);
        return mat;
    }

    /// <summary>Returns the swirling crimson crypt portal veil shader material.</summary>
    public static ShaderMaterial CreateCryptPortalMaterial() => new()
    {
        Shader = GetCryptPortalShader()
    };

    /// <summary>Returns a scrolling sacred light-shaft shader material for Holy Smite pillars.</summary>
    public static ShaderMaterial CreateHolyPillarMaterial() => new()
    {
        Shader = GetHolyPillarShader()
    };

    /// <summary>Returns a glowing arcane-silver or radiant-gold shader material for crossbow bolts.</summary>
    public static ShaderMaterial CreateEnergyBoltMaterial(Color coreColor, Color edgeColor)
    {
        var mat = new ShaderMaterial { Shader = GetEnergyBoltShader() };
        mat.SetShaderParameter("core_color", coreColor);
        mat.SetShaderParameter("edge_color", edgeColor);
        return mat;
    }

    /// <summary>Returns a swirling dark-violet shader material for Banshee/Boss curse orbs.</summary>
    public static ShaderMaterial CreateCurseOrbMaterial() => new()
    {
        Shader = GetCurseOrbShader()
    };

    /// <summary>Creates a realistic flickering torch fire + rising ember particle emitter.</summary>
    public static CpuParticles3D CreateTorchFireParticles() => new()
    {
        Name = "TorchFireParticles",
        Amount = 14,
        Lifetime = 0.62f,
        LocalCoords = true,
        Randomness = 0.35f,
        LifetimeRandomness = 0.35f,
        Mesh = GetFlameQuad(),
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
        EmissionSphereRadius = 0.045f,
        Direction = new Vector3(0f, 1f, 0f),
        Spread = 16f,
        Gravity = new Vector3(0f, 0.95f, 0f),
        InitialVelocityMin = 0.18f,
        InitialVelocityMax = 0.42f,
        ScaleAmountMin = 0.65f,
        ScaleAmountMax = 1.25f,
        ScaleAmountCurve = BuildTaperCurve(),
        ColorRamp = BuildColorRamp(
            new Color(1.0f, 0.92f, 0.55f, 0.0f),
            new Color(1.0f, 0.56f, 0.14f, 0.92f),
            new Color(0.65f, 0.12f, 0.04f, 0.0f)),
        Emitting = true
    };

    /// <summary>Creates sparse drifting cathedral ash & crimson moonlight dust motes.</summary>
    public static CpuParticles3D CreateCathedralDustParticles(float span) => new()
    {
        Name = "CathedralDust",
        Amount = 22,
        Lifetime = 4.2f,
        Preprocess = 2.0f,
        LocalCoords = true,
        Randomness = 0.45f,
        LifetimeRandomness = 0.4f,
        Mesh = GetEmberQuad(),
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
        EmissionBoxExtents = new Vector3(span * 0.46f, 1.55f, 0.65f),
        Direction = new Vector3(-0.35f, 0.45f, 0f),
        Spread = 40f,
        Gravity = new Vector3(0f, 0.03f, 0f),
        InitialVelocityMin = 0.06f,
        InitialVelocityMax = 0.18f,
        ScaleAmountMin = 0.45f,
        ScaleAmountMax = 1.05f,
        ScaleAmountCurve = BuildBellCurve(),
        ColorRamp = BuildColorRamp(
            new Color(0.95f, 0.58f, 0.48f, 0.0f),
            new Color(0.95f, 0.72f, 0.52f, 0.42f),
            new Color(0.75f, 0.28f, 0.32f, 0.0f)),
        Emitting = true
    };

    /// <summary>Creates a trailing spark emitter attached to a silver crossbow bolt or curse hex orb.</summary>
    public static CpuParticles3D CreateProjectileTrailParticles(Color startColor, Color endColor, bool isCurse) => new()
    {
        Name = "TrailParticles",
        Amount = isCurse ? 14 : 12,
        Lifetime = isCurse ? 0.34f : 0.20f,
        LocalCoords = false,
        Randomness = 0.3f,
        Mesh = isCurse ? GetMistQuad() : GetSparkQuad(),
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
        EmissionSphereRadius = isCurse ? 0.09f : 0.04f,
        Direction = new Vector3(isCurse ? 1f : -1f, 0.2f, 0f),
        Spread = isCurse ? 38f : 22f,
        Gravity = new Vector3(0f, isCurse ? 0.35f : -0.45f, 0f),
        InitialVelocityMin = 0.15f,
        InitialVelocityMax = 0.65f,
        ScaleAmountMin = 0.55f,
        ScaleAmountMax = 1.15f,
        ScaleAmountCurve = BuildTaperCurve(),
        ColorRamp = BuildColorRamp(
            new Color(startColor.R, startColor.G, startColor.B, 0.92f),
            new Color(endColor.R, endColor.G, endColor.B, 0.65f),
            new Color(endColor.R, endColor.G, endColor.B, 0.0f)),
        Emitting = true
    };

    /// <summary>Creates a one-shot impact spark shower (or muzzle flash) in world space.</summary>
    public static CpuParticles3D CreateOneShotBurstParticles(Color coreColor, Color fadeColor, int amount, float speed) => new()
    {
        Amount = amount,
        Lifetime = 0.36f,
        OneShot = true,
        Explosiveness = 0.92f,
        LocalCoords = true,
        Randomness = 0.45f,
        Mesh = GetSparkQuad(),
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
        EmissionSphereRadius = 0.06f,
        Direction = new Vector3(0f, 0.35f, 0f),
        Spread = 180f,
        Gravity = new Vector3(0f, -4.2f, 0f),
        InitialVelocityMin = speed * 0.45f,
        InitialVelocityMax = speed,
        ScaleAmountMin = 0.6f,
        ScaleAmountMax = 1.35f,
        ScaleAmountCurve = BuildTaperCurve(),
        ColorRamp = BuildColorRamp(
            new Color(1f, 0.98f, 0.92f, 1f),
            new Color(coreColor.R, coreColor.G, coreColor.B, 0.9f),
            new Color(fadeColor.R, fadeColor.G, fadeColor.B, 0f)),
        Emitting = true
    };

    private static Curve BuildBellCurve()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 0.2f));
        c.AddPoint(new Vector2(0.45f, 1.0f));
        c.AddPoint(new Vector2(1f, 0.1f));
        return c;
    }

    private static Curve BuildTaperCurve()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 1.0f));
        c.AddPoint(new Vector2(0.55f, 0.65f));
        c.AddPoint(new Vector2(1f, 0.05f));
        return c;
    }

    private static Gradient BuildColorRamp(Color start, Color mid, Color end)
    {
        var g = new Gradient();
        g.SetOffset(0, 0f);
        g.SetColor(0, start);
        g.SetOffset(1, 1f);
        g.SetColor(1, end);
        g.AddPoint(0.32f, mid);
        return g;
    }

    private static StandardMaterial3D CreateAdditiveQuadMat() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        VertexColorUseAsAlbedo = true,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static QuadMesh GetSparkQuad() => GetOrCreate(ref _sparkQuad, static () => new QuadMesh
    {
        Size = new Vector2(0.065f, 0.065f),
        Material = CreateAdditiveQuadMat()
    });

    private static QuadMesh GetEmberQuad() => GetOrCreate(ref _emberQuad, static () => new QuadMesh
    {
        Size = new Vector2(0.042f, 0.042f),
        Material = CreateAdditiveQuadMat()
    });

    private static QuadMesh GetFlameQuad() => GetOrCreate(ref _flameQuad, static () => new QuadMesh
    {
        Size = new Vector2(0.11f, 0.15f),
        Material = CreateAdditiveQuadMat()
    });

    private static QuadMesh GetMistQuad() => GetOrCreate(ref _mistQuad, static () => new QuadMesh
    {
        Size = new Vector2(0.14f, 0.14f),
        Material = CreateAdditiveQuadMat()
    });

    private static Shader GetCharacterShader() => GetOrCreate(ref _characterShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

instance uniform float char_seed = 0.0;
instance uniform float hit_flash = 0.0;
instance uniform float frost_amount = 0.0;
instance uniform float danger_rim = 0.0;
instance uniform float attack_glow = 0.0;
instance uniform float sway_strength = 0.0;
instance uniform vec3 outline_color = vec3(0.0);
instance uniform float outline_strength = 0.0;

void fragment() {
    // Gentle organic cloth/wing flutter near the lower/outer silhouette (ZERO rubber stretching!).
    float lower = smoothstep(0.35, 0.92, UV.y);
    float wave = sin(TIME * 4.2 + UV.y * 9.0 + char_seed * 6.28) * 0.0065 * lower * sway_strength;
    vec2 uv = clamp(UV + vec2(wave, 0.0), vec2(0.002), vec2(0.998));

    vec4 tex = texture(albedo_tex, uv);
    if (tex.a < 0.45) {
        discard;
    }

    // Crisp 8-direction alpha-edge detection for clean silhouette rim & hero/merc identity outline.
    float px = 0.0135;
    float d = px * 0.707;
    float edge_a = texture(albedo_tex, uv + vec2(px, 0.0)).a
                 * texture(albedo_tex, uv - vec2(px, 0.0)).a
                 * texture(albedo_tex, uv + vec2(0.0, px)).a
                 * texture(albedo_tex, uv - vec2(0.0, px)).a
                 * texture(albedo_tex, uv + vec2(d, d)).a
                 * texture(albedo_tex, uv - vec2(d, d)).a
                 * texture(albedo_tex, uv + vec2(d, -d)).a
                 * texture(albedo_tex, uv - vec2(d, -d)).a;
    float rim = clamp(1.0 - edge_a, 0.0, 1.0);

    vec3 col = tex.rgb * 0.96;
    vec3 emit = vec3(0.0);

    // Hero / Mercenary distinct luminous silhouette rim for instant squad readability!
    if (outline_strength > 0.01) {
        col = mix(col, outline_color, rim * min(0.75, outline_strength * 0.55));
        emit += outline_color * rim * outline_strength * 1.15;
    }

    // Subtle warm candlelight rim from cathedral torches.
    emit += vec3(0.32, 0.18, 0.10) * rim * 0.28;

    // Hero attack muzzle rim-light reflection.
    emit += vec3(0.65, 0.88, 1.0) * (rim * 0.95 + 0.18) * attack_glow;

    // Danger proximity crimson rim aura (keeps body art crisp instead of flashing solid red).
    float d_pulse = 0.65 + 0.35 * sin(TIME * 9.5 + char_seed * 5.0);
    emit += vec3(1.0, 0.20, 0.22) * rim * danger_rim * d_pulse * 1.15;

    // Frozen crystalline frost glaze + sparkling ice rim.
    if (frost_amount > 0.01) {
        float luma = dot(col, vec3(0.299, 0.587, 0.114));
        vec3 ice_col = mix(vec3(luma * 0.72, luma * 0.92, luma * 1.18), vec3(0.68, 0.92, 1.0), rim * 0.65);
        col = mix(col, ice_col, frost_amount * 0.78);
        emit += vec3(0.45, 0.84, 1.0) * rim * frost_amount * 0.75;
    }

    // Crisp silver-white impact flash on hit.
    col = mix(col, vec3(1.0, 0.96, 0.92), hit_flash * 0.72);
    emit += vec3(1.0, 0.90, 0.80) * hit_flash * 0.95;

    ALBEDO = col;
    EMISSION = emit;
    ROUGHNESS = 0.65;
}
"""
    });

    private static Shader GetBackdropShader() => GetOrCreate(ref _backdropShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;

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
    vec3 col = tex.rgb * 0.86;

    // Subtle slow crimson moonlight breath around the rose window + drifting mist near floor.
    float moon_dist = length((UV - vec2(0.5, 0.34)) * vec2(1.5, 1.0));
    float moon_halo = exp(-moon_dist * moon_dist * 5.5) * (0.06 + 0.04 * sin(TIME * 1.1));
    col += vec3(0.75, 0.14, 0.18) * moon_halo;

    // Gentle drifting night mist along the lower cathedral arches.
    float mist_n = vnoise(vec2(UV.x * 4.5 + TIME * 0.08, UV.y * 3.0));
    float lower_band = smoothstep(0.55, 0.98, UV.y);
    col += vec3(0.16, 0.12, 0.22) * mist_n * lower_band * 0.28;

    ALBEDO = col;
}
"""
    });

    private static Shader GetCryptPortalShader() => GetOrCreate(ref _cryptPortalShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

void fragment() {
    vec2 p = UV - vec2(0.5);
    float r = length(p * vec2(1.3, 1.0));
    float ang = atan(p.y, p.x);

    float swirl = 0.5 + 0.5 * sin(ang * 3.0 - TIME * 2.8 + r * 14.0);
    float core = exp(-r * r * 5.0);
    float edge_fade = 1.0 - smoothstep(0.32, 0.52, r);

    vec3 deep_crimson = vec3(0.36, 0.04, 0.12);
    vec3 bright_blood = vec3(0.95, 0.16, 0.28);
    vec3 col = mix(deep_crimson, bright_blood, swirl * 0.65 + core * 0.55);

    ALBEDO = col * 1.25;
    ALPHA = clamp((0.35 + swirl * 0.45 + core * 0.35) * edge_fade, 0.0, 0.88);
}
"""
    });

    private static Shader GetHolyPillarShader() => GetOrCreate(ref _holyPillarShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded;

instance uniform float alpha_fade = 1.0;

void fragment() {
    // Vertical streaming sacred light shafts with soft radial edge falloff.
    float shaft1 = 0.5 + 0.5 * sin(UV.x * 25.13 + TIME * 4.5);
    float shaft2 = 0.5 + 0.5 * sin(UV.x * 50.26 - TIME * 7.2 + UV.y * 4.0);
    float stream = 0.5 + 0.5 * sin(UV.y * 16.0 + TIME * 14.0);
    float v_fade = smoothstep(0.0, 0.12, UV.y) * (1.0 - smoothstep(0.78, 1.0, UV.y));

    vec3 gold = mix(vec3(1.0, 0.68, 0.20), vec3(1.0, 0.96, 0.78), shaft1 * 0.6 + stream * 0.4);
    float intensity = (0.42 + shaft1 * 0.32 + shaft2 * 0.26) * v_fade * alpha_fade;

    ALBEDO = gold * 1.35;
    ALPHA = clamp(intensity, 0.0, 0.92);
}
"""
    });

    private static Shader GetEnergyBoltShader() => GetOrCreate(ref _energyBoltShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded;

uniform vec4 core_color : source_color = vec4(0.85, 0.97, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.35, 0.78, 1.0, 1.0);

void fragment() {
    // Tapered glowing lance energy profile: bright spear tip, fiery/arcane trailing tail.
    float along = UV.y;
    float pulse = 0.85 + 0.25 * sin(along * 18.0 - TIME * 34.0);
    float core = smoothstep(0.0, 0.35, along);
    vec3 col = mix(edge_color.rgb, core_color.rgb, core) * (1.45 * pulse);
    ALBEDO = col;
    ALPHA = clamp(0.45 + core * 0.55, 0.0, 1.0);
}
"""
    });

    private static Shader GetCurseOrbShader() => GetOrCreate(ref _curseOrbShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

void fragment() {
    float swirl = 0.5 + 0.5 * sin(UV.x * 18.84 + TIME * 8.0 + sin(UV.y * 12.56 - TIME * 6.0));
    vec3 col = mix(vec3(0.28, 0.04, 0.48), vec3(0.88, 0.34, 1.0), swirl);
    ALBEDO = col * 1.35;
    ALPHA = 0.92;
}
"""
    });
}
