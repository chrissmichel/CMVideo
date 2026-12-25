using SkiaSharp;

namespace CMVideo.App.Visuals;

/// <summary>
/// The visualizations: small programs (SkSL shaders) that run on the graphics card and compute
/// the color of every pixel. To add one, write its "main" and list it in All.
/// </summary>
public sealed class Effect(string name, string code)
{
    private const string Header = """
        uniform float2 size;
        uniform float time;
        uniform float bass;
        uniform float middle;
        uniform float treble;
        uniform float3 accent;
        uniform shader spectrum;  // 64 bands wide; row 0 = level, row 1 = falling peak

        const float PI = 3.14159265;
        float level(float x) { return spectrum.eval(float2(clamp(x, 0.0, 1.0) * 63.0 + 0.5, 0.5)).r; }
        float peak(float x)  { return spectrum.eval(float2(clamp(x, 0.0, 1.0) * 63.0 + 0.5, 1.5)).r; }
        float3 hue(float h)  { return clamp(abs(fract(h + float3(0.0, 0.667, 0.333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0); }
        float2 turn(float2 p, float a) { float c = cos(a); float s = sin(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }
        """;

    private readonly Lazy<SKRuntimeEffect> _program = new(() =>
        SKRuntimeEffect.CreateShader(Header + code, out string errors)
        ?? throw new InvalidOperationException($"The '{name}' visualization has an error: {errors}"));

    public string Name => name;
    public SKRuntimeEffect Program => _program.Value;
    public override string ToString() => name;

    public static readonly IReadOnlyList<Effect> All =
    [
        new("Alchemy", """
            half4 main(float2 at) {
                float2 p = (at - 0.5 * size) / size.y;
                float r = length(p);
                p = turn(p, time * 0.07 + sin(time * 0.11) * r * 2.5);

                // Fold space onto itself so shapes bloom symmetrically from the middle.
                float a = atan(p.y, p.x);
                a = abs(mod(a, PI / 3.0) - PI / 6.0);
                float2 q = r * float2(cos(a), sin(a));

                float3 color = float3(0.0);
                for (int i = 0; i < 6; i++) {
                    float n = float(i);
                    q = abs(q) - (0.17 + 0.09 * bass);
                    q = turn(q, 0.55 + time * 0.045 + n * 0.31);
                    q *= 1.24;
                    float ribbon = abs(q.y + 0.09 * sin(q.x * 5.0 + time * 1.3 + n));
                    float glow = (0.0045 + 0.011 * level(n / 6.0)) / (ribbon + 0.006);
                    color += glow * (0.35 + 0.65 * hue(0.55 + n * 0.085 + time * 0.018 + r * 0.45)) * (0.28 + bass * 0.8);
                }
                color += accent * 0.05 / (r + 0.12) * bass;
                color *= smoothstep(1.25, 0.15, r);
                return half4(half3(1.0 - exp(-color * 1.25)), 1.0);
            }
            """),

        new("Battery", """
            half4 main(float2 at) {
                float2 p = (at - 0.5 * size) / size.y;
                float2 center = 0.13 * float2(sin(time * 0.31), cos(time * 0.23));
                p -= center;
                float r = length(p) + 0.0001;
                float a = atan(p.y, p.x);

                // A tunnel: depth grows toward the center, and bass pulls you through it.
                float depth = 0.32 / r + time * 0.55;
                float twist = a / PI + 0.35 * sin(depth * 0.45 + time * 0.2);
                float around = abs(fract(twist * 1.5) * 2.0 - 1.0);
                float energy = level(around * 0.85);

                float rings = pow(0.5 + 0.5 * sin(depth * 6.0 + energy * 5.0), 3.0);
                float spokes = pow(0.5 + 0.5 * cos(twist * PI * 12.0 + sin(depth * 1.7) * 2.0), 6.0);
                float3 color = hue(depth * 0.055 + around * 0.18 + time * 0.02) * (rings * (0.22 + 0.95 * energy) + spokes * (0.12 + 0.75 * treble));
                color *= smoothstep(0.02, 0.42, r);
                color += (0.35 * accent + 0.65) * (0.012 + 0.055 * bass) / (r * r * 7.0 + 0.035);
                return half4(half3(1.0 - exp(-color * 1.4)), 1.0);
            }
            """),

        new("Bars and Waves", """
            half4 main(float2 at) {
                float2 uv = at / size;
                float3 color = mix(accent * 0.05, accent * 0.20, uv.y);
                float floorY = 0.80;

                float count = clamp(floor(size.x / 22.0), 24.0, 64.0);
                float slot = floor(uv.x * count);
                float x = (slot + 0.5) / count;
                float inside = abs(fract(uv.x * count) - 0.5);
                float bar = smoothstep(0.42, 0.37, inside);
                float shine = 1.0 - smoothstep(0.0, 0.42, abs(fract(uv.x * count) - 0.32));

                bool mirrored = uv.y > floorY;
                float h = mirrored ? (uv.y - floorY) * 2.4 : floorY - uv.y;
                float height = level(x) * 0.70;
                float3 paint = mix(accent, float3(1.0), 0.15 + 0.35 * h / 0.7) * (0.55 + 0.65 * shine);
                float lit = bar * smoothstep(0.004, -0.004, h - height);
                float cap = bar * smoothstep(0.006, 0.003, abs(h - peak(x) * 0.70 - 0.012));
                float strength = mirrored ? 0.30 * (1.0 - h / 0.48) : 1.0;
                color += (paint * lit + float3(0.95) * cap) * max(strength, 0.0);

                float wave = 0.16 + 0.05 * sin(uv.x * 9.0 + time * 1.7) * (0.3 + middle) + 0.06 * (level(abs(uv.x * 2.0 - 1.0)) - 0.4);
                color += mix(accent, float3(1.0), 0.5) * 0.0022 / (abs(uv.y - wave) + 0.0022) * (0.35 + middle);
                return half4(half3(min(color, 1.0)), 1.0);
            }
            """),
    ];
}
