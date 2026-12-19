using System;
using System.Collections.Generic;
using Godot;
using static Origo.Match3Demo.GodotResourceCache;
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
    private static Shader? _bloodstoneShader;

    private static readonly Dictionary<string, ShaderMaterial> _materialCache = new(StringComparer.Ordinal);
    private static Vector3 _wanderLightPos = new(0f, 0f, 2.5f);
    private static float _wanderLightStrength;
    private static Vector3 _wanderLightColor = new(0.90f, 0.94f, 1.0f);
    private static Vector3 _wanderSpecColor = new(0.94f, 0.97f, 1.0f);
    private static float _boardClipTop = 4.82f;
    private static QuadMesh? _sparkMeshH;
    private static QuadMesh? _sparkMeshV;
    private static QuadMesh? _emberMesh;
    private static QuadMesh? _wispMesh;

    /// <summary>Releases all statically cached shaders, materials, and particle meshes.</summary>
    public static void ClearCache()
    {
        ClearDictionary(_materialCache);

        Release(ref _sparkMeshH);
        Release(ref _sparkMeshV);
        Release(ref _emberMesh);
        Release(ref _wispMesh);
        Release(ref _baseGemShader);
        Release(ref _lineArcaneShader);
        Release(ref _bombMoltenShader);
        Release(ref _colorBombShader);
        Release(ref _cursedLockShader);
        Release(ref _bloodstoneShader);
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

        if (special != SpecialKind.ColorBomb)
        {
            // Harmonize gem palette under warm candlelight: calm Sapphire glare, warm honey Topaz, rich orchid Amethyst!
            var tint = colorIndex switch
            {
                1 => new Vector3(0.92f, 0.96f, 0.90f),
                3 => new Vector3(1.02f, 0.93f, 0.80f),
                4 => new Vector3(1.22f, 0.78f, 1.06f),
                _ => new Vector3(1.0f, 1.0f, 1.0f)
            };
            mat.SetShaderParameter("gem_tint", tint);
        }

        mat.SetShaderParameter("u_wander_pos", _wanderLightPos);
        mat.SetShaderParameter("u_wander_strength", _wanderLightStrength);
        mat.SetShaderParameter("u_wander_color", _wanderLightColor);
        mat.SetShaderParameter("u_wander_spec_color", _wanderSpecColor);
        mat.SetShaderParameter("u_board_clip_top", _boardClipTop);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>
    ///     Updates the world-space Y coordinate of the top gem dispenser chute mouth across all
    ///     gem, special-overlay, and cursed-lock shaders so refill gems emerge cleanly from inside
    ///     the sculpted brass-and-walnut aperture instead of spawning in mid-air above the box.
    /// </summary>
    public static void UpdateBoardClipTop(float clipTopY)
    {
        if (MathF.Abs(_boardClipTop - clipTopY) < 0.0005f)
            return;

        _boardClipTop = clipTopY;
        foreach (var mat in _materialCache.Values)
        {
            if (GodotObject.IsInstanceValid(mat))
                mat.SetShaderParameter("u_board_clip_top", _boardClipTop);
        }
    }

    /// <summary>
    ///     Updates the world-space wandering board glint light parameters shared across all
    ///     base gem and Color Bomb shader materials so facets catch a subtle moving reflection.
    /// </summary>
    public static void UpdateBoardWanderLight(Vector3 worldPos, float strength, Color diffuseColor, Color? specColor = null)
    {
        var sc = specColor ?? diffuseColor;
        _wanderLightPos = worldPos;
        _wanderLightStrength = strength;
        _wanderLightColor = new Vector3(diffuseColor.R, diffuseColor.G, diffuseColor.B);
        _wanderSpecColor = new Vector3(sc.R, sc.G, sc.B);

        foreach (var (key, mat) in _materialCache)
        {
            if (!key.StartsWith("gem_", StringComparison.Ordinal) || !GodotObject.IsInstanceValid(mat))
                continue;

            mat.SetShaderParameter("u_wander_pos", _wanderLightPos);
            mat.SetShaderParameter("u_wander_strength", _wanderLightStrength);
            mat.SetShaderParameter("u_wander_color", _wanderLightColor);
            mat.SetShaderParameter("u_wander_spec_color", _wanderSpecColor);
        }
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
        mat.SetShaderParameter("u_board_clip_top", _boardClipTop);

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
        mat.SetShaderParameter("u_board_clip_top", _boardClipTop);

        _materialCache[key] = mat;
        return mat;
    }

    /// <summary>Returns the cached procedural obsidian-and-blood-vein <see cref="ShaderMaterial" /> for A10 Bloodstones.</summary>
    public static ShaderMaterial GetBloodstoneShaderMaterial(Texture2D? fallbackTex)
    {
        const string key = "gem_bloodstone";
        if (_materialCache.TryGetValue(key, out var cached))
            return cached;

        var mat = new ShaderMaterial
        {
            Shader = GetBloodstoneShader()
        };
        if (fallbackTex is not null)
            mat.SetShaderParameter("albedo_tex", fallbackTex);
        mat.SetShaderParameter("u_board_clip_top", _boardClipTop);
        mat.SetShaderParameter("u_wander_pos", _wanderLightPos);
        mat.SetShaderParameter("u_wander_strength", _wanderLightStrength);
        mat.SetShaderParameter("u_wander_color", _wanderLightColor);
        mat.SetShaderParameter("u_wander_spec_color", _wanderSpecColor);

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

            case "bloodstone":
                particles.Amount = 6;
                particles.Lifetime = 1.05f;
                particles.Mesh = GetEmberMesh();
                particles.EmissionBoxExtents = new Vector3(0.28f * scale, 0.24f * scale, 0.02f);
                particles.Direction = new Vector3(0f, 1f, 0.10f);
                particles.Spread = 36f;
                particles.Gravity = new Vector3(0f, 0.14f * scale, 0f);
                particles.InitialVelocityMin = 0.06f * scale;
                particles.InitialVelocityMax = 0.18f * scale;
                particles.ColorRamp = BuildColorRamp(
                    new Color(1.0f, 0.22f, 0.18f, 0.0f),
                    new Color(0.95f, 0.08f, 0.14f, 0.88f),
                    new Color(0.26f, 0.02f, 0.04f, 0.0f));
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
uniform vec3 gem_tint = vec3(1.0);
uniform vec3 u_wander_pos = vec3(0.0, 0.0, 2.5);
uniform float u_wander_strength = 0.0;
uniform vec3 u_wander_color = vec3(0.90, 0.94, 1.0);
uniform vec3 u_wander_spec_color = vec3(0.94, 0.97, 1.0);
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float select_boost = 0.0;
instance uniform float clear_flash = 0.0;
instance uniform float lock_darken = 0.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }
    vec4 tex = texture(albedo_tex, UV);
    if (tex.a < 0.5) {
        discard;
    }

    // Directional 3D table-cut facet shading aligned with the rear-left cathedral window KeyLight + micro-socket bezel AO!
    float ang = tile_seed * 6.28318;
    vec2 light_dir = normalize(vec2(-0.34 + 0.10 * cos(ang), -0.82 + 0.10 * sin(ang)));
    float facet_grad = dot(UV - vec2(0.5), light_dir);
    float bevel_rim = smoothstep(0.34, 0.50, length(UV - vec2(0.5)));
    vec3 col = tex.rgb * gem_tint * (0.88 + facet_grad * 0.22) * (1.0 - bevel_rim * 0.18);

    // Occasional restrained diagonal candlelight glint sweeping across gem facets.
    float cycle = fract(TIME * 0.16 + tile_seed * 0.37);
    float sweep = cycle * 4.8 - 0.6;
    float diag = UV.x * 0.78 + UV.y * 0.62;
    float band = exp(-pow((diag - sweep) * 14.0, 2.0));
    float luma = dot(col, vec3(0.299, 0.587, 0.114));
    float facet_mask = smoothstep(0.18, 0.54, luma);
    float glint = band * facet_mask * (1.0 - lock_darken * 0.7) * 0.22;

    // Subtle wandering moonlight reflection glittering strictly along carved crystal facet edges & antique-gold bezels (ZERO flat-center milky bleaching!)
    vec3 wander_emit = vec3(0.0);
    if (u_wander_strength > 0.005) {
        vec3 to_light = u_wander_pos - v_world_pos;
        float dist2 = dot(to_light.xy, to_light.xy);
        float wander_pool = exp(-dist2 * 0.26);
        if (wander_pool > 0.01) {
            vec3 l_dir = normalize(to_light);
            vec3 half_v = normalize(l_dir + vec3(0.0, 0.0, 1.0));
            float eps = 0.014;
            float lum_r = dot(texture(albedo_tex, clamp(UV + vec2(eps, 0.0), vec2(0.002), vec2(0.998))).rgb, vec3(0.299, 0.587, 0.114));
            float lum_l = dot(texture(albedo_tex, clamp(UV - vec2(eps, 0.0), vec2(0.002), vec2(0.998))).rgb, vec3(0.299, 0.587, 0.114));
            float lum_d = dot(texture(albedo_tex, clamp(UV + vec2(0.0, eps), vec2(0.002), vec2(0.998))).rgb, vec3(0.299, 0.587, 0.114));
            float lum_u = dot(texture(albedo_tex, clamp(UV - vec2(0.0, eps), vec2(0.002), vec2(0.998))).rgb, vec3(0.299, 0.587, 0.114));
            vec2 grad = vec2(lum_l - lum_r, lum_d - lum_u);
            float edge_slope = clamp(length(grad) * 6.2, 0.0, 1.0);
            vec3 facet_n = normalize(vec3(
                grad.x * 3.6 + (UV.x - 0.5) * 0.65,
                grad.y * 3.6 - (UV.y - 0.5) * 0.65,
                0.85));
            float ndh = max(dot(facet_n, half_v), 0.0);
            float spec_pinpoint = pow(ndh, 38.0);
            float wander_w = wander_pool * u_wander_strength * (1.0 - lock_darken * 0.72);
            // Keep body gem hue saturated: multiply slightly on bevels, add crisp hue-tinted facet sparkle ONLY on carved ridges!
            vec3 jewel_tint = mix(clamp(col / max(luma, 0.22), vec3(0.25), vec3(1.35)), u_wander_spec_color, 0.42);
            col *= 1.0 + wander_w * (0.06 + edge_slope * 0.10);
            wander_emit = jewel_tint * (spec_pinpoint * wander_w * (0.14 + 0.44 * edge_slope));
        }
    }

    // Subtle cool desaturation when cursed-locked.
    vec3 locked_col = mix(col, vec3(luma * 0.78) * vec3(0.86, 0.78, 1.05), lock_darken * 0.58);
    col = locked_col;

    // Crisp selection highlight + subtle crystalline internal radiance so all 64 gems stay vivid & readable across deep chiaroscuro shadows!
    col *= 1.0 + select_boost * 0.20;
    vec3 emit = vec3(0.95, 0.88, 0.76) * glint + wander_emit + col * (0.14 + select_boost * 0.18);

    // Clear pop flash + tight chute-mouth emergence shadow (strictly above settled Row 1 top edge so Row 1 stays 100% uniformly bright!).
    float chute_ao = smoothstep(u_board_clip_top, u_board_clip_top - 0.16, v_world_pos.y);
    col *= mix(0.45, 1.0, chute_ao);
    emit *= mix(0.42, 1.0, chute_ao);
    col = mix(col, vec3(1.0, 0.96, 0.88), clear_flash * 0.55);
    emit += vec3(1.0, 0.92, 0.76) * (clear_flash * 0.85);

    ALBEDO = col;
    EMISSION = emit;
    // Matte-satin quad response eliminates harsh flat specular blowout during angled camera transitions!
    ROUGHNESS = 0.72;
    METALLIC = 0.02;
    SPECULAR = 0.12;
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
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float clear_flash = 0.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }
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

    // Sculpted gilded bronze-gold directional arrowheads + bold luminous sapphire-cyan arcane channel
    // (gives LineH/LineV the same authoritative 3D jewelry weight as Bomb3x3 & ColorBomb in 06!)
    float cross_dist = abs(cross_axis - 0.5);
    float bevel_shade = clamp(1.0 - cross_dist * 3.0, 0.36, 1.0);
    float edge_outline = smoothstep(0.06, 0.28, tex.a) * (1.0 - smoothstep(0.58, 0.88, tex.a));
    float aura_band = exp(-pow(cross_dist * 6.5, 2.0)) * (1.0 - smoothstep(0.24, 0.36, abs(axis - 0.5)));
    float gold_rail = exp(-pow((cross_dist - 0.078) * 26.0, 2.0)) * (1.0 - smoothstep(0.22, 0.36, abs(axis - 0.5)));
    float center_groove = exp(-pow(cross_dist * 20.0, 2.0)) * (1.0 - smoothstep(0.18, 0.30, abs(axis - 0.5)));

    // Sculpted gilded bronze-gold arrow body with crisp dark chased edge & rich antique-gold arrowheads matching Bomb3x3!
    float tex_luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
    vec3 dark_bronze = vec3(0.22, 0.13, 0.04);
    vec3 burnished_gold = vec3(0.95, 0.72, 0.24);
    vec3 highlight_gold = vec3(1.0, 0.88, 0.48);
    float top_light = clamp(0.70 + (0.5 - cross_axis) * 1.4, 0.38, 1.15);
    vec3 gilded_metal = mix(dark_bronze, burnished_gold, clamp(tex_luma * bevel_shade * top_light + 0.16, 0.0, 1.0));
    gilded_metal = mix(gilded_metal, highlight_gold, clamp(sheen * 1.6 + gold_rail * 0.45, 0.0, 0.78));
    gilded_metal = mix(gilded_metal, dark_bronze * 0.48, edge_outline * 0.82);

    // Bold sapphire-cyan arcane lightning channel running cleanly between the two burnished antique-gold spearheads!
    vec3 arcane_core = mix(vec3(0.14, 0.56, 0.98), vec3(0.62, 0.94, 1.0), clamp(pulse1 * 0.85 + 0.25, 0.0, 1.0)) * surge;
    vec3 final_col = mix(gilded_metal, arcane_core, clamp(bolt * 0.58 + center_groove * 0.82, 0.0, 0.92));
    final_col += burnished_gold * gold_rail * 0.32;
    final_col += vec3(0.18, 0.66, 0.98) * aura_band * 0.28;
    final_col += vec3(0.95, 0.88, 0.68) * (clear_flash * 0.8);

    ALBEDO = final_col;
    ALPHA = clamp(max(tex.a, gold_rail * 0.88) + aura_band * 0.28, 0.0, 1.0);
}
"""
    });

    private static Shader GetBombMoltenShader() => GetOrCreate(ref _bombMoltenShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float clear_flash = 0.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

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
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }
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

    // Crisp gilded forged-iron bezel + vivid incandescent molten-gold core & 4 blazing fire vents (pops cleanly even on dark Amethyst!)
    float bezel_edge = smoothstep(0.16, 0.36, tex.a) * (1.0 - smoothstep(0.55, 0.85, tex.a));
    vec3 iron_col = tex.rgb * 1.18 + vec3(0.76, 0.58, 0.26) * (0.28 + bezel_edge * 0.55);
    vec3 lava_col = tex.rgb * (magma * 1.48 + heat_wave * 0.85) + vec3(1.0, 0.72, 0.24) * (0.78 + heat_wave * 0.72);
    vec3 final_col = mix(iron_col, lava_col, is_lava);
    // Crisp glowing molten-gold explosive perimeter rune ring + silver-gold spark glint
    float bomb_halo = exp(-pow((r - 0.39) * 14.0, 2.0)) * (0.72 + 0.28 * sin(TIME * 4.5 + tile_seed * 6.0));
    float inner_ember = exp(-r * r * 32.0) * (0.55 + 0.45 * sin(TIME * 5.2 + tile_seed * 4.0));
    final_col += vec3(1.0, 0.74, 0.28) * bomb_halo * 0.92 + vec3(1.0, 0.88, 0.48) * inner_ember * 0.45;
    final_col += vec3(1.0, 0.65, 0.25) * (clear_flash * 0.85);

    // Open a wider transparent jewel aperture so the amethyst/ruby/emerald facets beneath read effortlessly at a glance!
    float core_window = 1.0 - smoothstep(0.16, 0.34, r);
    float out_alpha = clamp(tex.a * (1.0 - core_window * (1.0 - is_lava) * 0.68) + bomb_halo * 0.56, 0.0, 1.0);

    ALBEDO = final_col;
    ALPHA = out_alpha;
}
"""
    });

    private static Shader GetColorBombShader() => GetOrCreate(ref _colorBombShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform vec3 u_wander_pos = vec3(0.0, 0.0, 2.5);
uniform float u_wander_strength = 0.0;
uniform vec3 u_wander_color = vec3(0.90, 0.94, 1.0);
uniform vec3 u_wander_spec_color = vec3(0.94, 0.97, 1.0);
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float select_boost = 0.0;
instance uniform float clear_flash = 0.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec2 rot2(vec2 p, float a) {
    float s = sin(a);
    float c = cos(a);
    return vec2(p.x * c - p.y * s, p.x * s + p.y * c);
}

void fragment() {
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }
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

    // Authentic Dark-Gothic Faceted Obsidian & Blood-Diamond Arcane Prism inside rotating antique-gold astrolabe!
    // Showcases the genuine sculpted jewel texture (NO casual Photoshop rainbow color-wheel overwrite!)
    float ang = atan(p.y, p.x);
    float facet_glint = pow(max(0.0, abs(cos(ang * 4.0 - TIME * 1.15))), 6.0) * (1.0 - outer_mask);
    float star_glint = pow(0.5 + 0.5 * cos(ang * 6.0 - TIME * 1.8), 7.0) * (1.0 - outer_mask) * smoothstep(0.04, 0.22, r);
    float inner_ring_glow = exp(-pow((r - 0.265) * 24.0, 2.0));

    // Restrained pearlescent champagne-gold / royal-amethyst / ice-sapphire crystalline dispersion ONLY on sharp facet edges!
    float disp_t = ang * 1.5 + TIME * 0.85;
    vec3 crystal_disp = mix(
        mix(vec3(0.45, 0.74, 1.0), vec3(0.96, 0.78, 0.36), 0.5 + 0.5 * sin(disp_t)),
        vec3(0.84, 0.34, 0.72),
        0.35 + 0.35 * cos(disp_t * 1.3));

    // Preserve 84% of the dark faceted obsidian/gem artwork so it belongs 100% to the Gothic jewel board!
    float chute_ao = smoothstep(u_board_clip_top, u_board_clip_top - 0.34, v_world_pos.y);
    vec3 core_dark = tex.rgb * vec3(0.76, 0.72, 0.86) + crystal_disp * (facet_glint * 0.42 + star_glint * 0.34);
    vec3 ring_gold = tex.rgb * 1.04 + vec3(1.0, 0.86, 0.52) * sheen * 1.15;
    vec3 col = mix(core_dark, ring_gold, outer_mask) * (1.02 + select_boost * 0.16);
    if (u_wander_strength > 0.005) {
        vec3 to_light = u_wander_pos - v_world_pos;
        float wander_pool = exp(-dot(to_light.xy, to_light.xy) * 0.17) * u_wander_strength;
        vec3 dome_n = normalize(vec3(p.x * 1.2, -p.y * 1.2, 0.85));
        float spec = pow(max(dot(dome_n, normalize(normalize(to_light) + vec3(0.0, 0.0, 1.0))), 0.0), 12.0);
        col += u_wander_color * (wander_pool * 0.12) + u_wander_spec_color * (wander_pool * spec * 0.42);
    }
    col += vec3(0.96, 0.84, 0.54) * (inner_ring_glow * 0.38);
    col = min(col, vec3(0.96, 0.94, 0.98)) * mix(0.32, 1.0, chute_ao);
    col += vec3(1.0, 0.96, 0.88) * (clear_flash * 0.85);

    ALBEDO = col;
    ALPHA = clamp(tex.a + inner_ring_glow * 0.30, 0.0, 1.0);
}
"""
    });

    private static Shader GetCursedLockShader() => GetOrCreate(ref _cursedLockShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float clank_glow = 0.0;
instance uniform float seal_layers = 1.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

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
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }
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

    // Subtle rising shadow-curse mist over the padlock area + crisp tarnished-silver iron chain specular gleam!
    float mist = vnoise(vec2(UV.x * 7.0, UV.y * 7.0 + TIME * 0.85 + tile_seed * 3.0));
    float lock_region = smoothstep(0.45, 0.72, UV.y) * (1.0 - smoothstep(0.12, 0.34, abs(UV.x - 0.5)));
    float iron_luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
    float chain_spec = smoothstep(0.14, 0.46, iron_luma);

    vec3 iron_col = tex.rgb * 1.48 + vec3(0.44, 0.44, 0.52) * chain_spec;
    vec3 rune_col = tex.rgb * (flicker * 1.32 + clank_glow * 0.55)
                  + vec3(0.86, 0.38, 1.0) * (0.34 + mist * 0.34 * lock_region + clank_glow * 0.35);

    vec3 final_col = mix(iron_col, rune_col, clamp(is_rune + lock_region * mist * 0.18, 0.0, 1.0));

    // Keep the underlying jewel crystal color vividly readable through single-layer chains without weakening the iron silhouette!
    float gem_window = (1.0 - smoothstep(0.14, 0.34, length(UV - vec2(0.5)))) * (1.0 - is_rune) * (1.0 - chain_spec * 0.65);
    float out_alpha = tex.a * (1.0 - gem_window * 0.42);

    // A8 Double-Sealed Curse reinforcement: blazing blood-crimson twin border frame & fierce scarlet-violet core!
    if (seal_layers > 1.5) {
        vec2 p = abs(UV - vec2(0.5));
        float box_d = max(p.x, p.y);
        float double_rim = smoothstep(0.35, 0.43, box_d) * (1.0 - smoothstep(0.45, 0.495, box_d));
        float pulse = 0.82 + 0.20 * sin(TIME * 4.5 + tile_seed * 6.0);
        final_col = mix(final_col, vec3(1.0, 0.20, 0.32) * (1.28 * pulse), clamp(double_rim * 0.90 + is_rune * 0.50, 0.0, 1.0));
        out_alpha = max(out_alpha, double_rim * 0.92);
    }

    ALBEDO = final_col;
    ALPHA = clamp(out_alpha, 0.0, 1.0);
}
"""
    });

    private static Shader GetBloodstoneShader() => GetOrCreate(ref _bloodstoneShader, static () => new Shader
    {
        Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform vec3 u_wander_pos = vec3(0.0, 0.0, 2.5);
uniform float u_wander_strength = 0.0;
uniform vec3 u_wander_color = vec3(0.90, 0.94, 1.0);
uniform vec3 u_wander_spec_color = vec3(0.94, 0.97, 1.0);
uniform float u_board_clip_top = 4.82;

instance uniform float tile_seed = 0.0;
instance uniform float select_boost = 0.0;
instance uniform float clear_flash = 0.0;
instance uniform float lock_darken = 0.0;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.23);
    return fract(p.x * p.y);
}

void fragment() {
    if (v_world_pos.y > u_board_clip_top) {
        discard;
    }

    // Sculpted jagged octagonal obsidian monolith silhouette (distinct from every rounded/faceted gem!)
    vec2 p = UV - vec2(0.5);
    vec2 ap = abs(p);
    float oct_d = max(max(ap.x, ap.y), (ap.x + ap.y) * 0.72);
    float jag = 0.022 * sin(atan(p.y, p.x) * 7.0 + tile_seed * 12.0);
    if (oct_d > 0.455 + jag) {
        discard;
    }

    // Deep jagged volcanic basalt / dark obsidian stone PBR (ZERO chalky pale-pink wash!)
    float rim = smoothstep(0.30, 0.45, oct_d);
    float bevel_light = dot(normalize(p + vec2(0.0001)), normalize(vec2(-0.55, -0.75))) * 0.5 + 0.5;
    float grain = hash21(floor(UV * 38.0)) * 0.045;
    vec3 stone = mix(vec3(0.032, 0.024, 0.038), vec3(0.115, 0.088, 0.110), bevel_light * (1.0 - rim * 0.72)) + grain;

    // Razor-sharp glowing arterial-crimson magma fracture veins splitting the dark volcanic basalt!
    float crack1 = exp(-abs(p.x * 1.4 + p.y * 0.9 + 0.08 * sin(p.y * 18.0 + tile_seed * 8.0)) * 54.0);
    float crack2 = exp(-abs(p.x * 0.7 - p.y * 1.5 + 0.07 * cos(p.x * 16.0 - tile_seed * 5.0)) * 50.0);
    float crack3 = exp(-abs(p.x * 0.4 + p.y * 1.6 - 0.11 + 0.06 * sin(p.x * 22.0 + tile_seed * 4.0)) * 58.0) * step(-0.05, p.x);
    float core = exp(-length(p) * 18.5);
    float veins = clamp(max(max(crack1, crack2), crack3 * 0.85) + core * 0.65, 0.0, 1.0) * (1.0 - smoothstep(0.36, 0.44, oct_d));
    float pulse = 0.82 + 0.18 * sin(TIME * 3.8 + tile_seed * 9.0);

    // Dark hammered iron bezel edge + deep volcanic crimson magma fissures so Bloodstones lock seamlessly into Gothic PBR!
    float clamp_rim = smoothstep(0.37, 0.43, oct_d) * (1.0 - smoothstep(0.445, 0.465, oct_d));
    vec3 col = mix(stone, vec3(0.22, 0.16, 0.18), clamp_rim * 0.88);
    vec3 vein_col = mix(vec3(0.95, 0.06, 0.09), vec3(1.0, 0.36, 0.12), core * 0.62) * pulse;
    col = mix(col, vein_col, clamp(veins * 0.94, 0.0, 1.0));

    float chute_ao = smoothstep(u_board_clip_top, u_board_clip_top - 0.16, v_world_pos.y);
    vec3 emit = vein_col * (veins * 1.25) + vec3(0.24, 0.04, 0.05) * clamp_rim * 0.25 + vec3(1.0, 0.84, 0.42) * (clear_flash * 1.2);
    ALBEDO = col * mix(0.45, 1.0, chute_ao);
    EMISSION = emit * mix(0.42, 1.0, chute_ao);
    ROUGHNESS = 0.84;
    METALLIC = 0.14;
    SPECULAR = 0.18;
}
"""
    });
}
