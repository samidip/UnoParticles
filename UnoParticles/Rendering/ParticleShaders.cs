namespace UnoParticles.Rendering;

/// <summary>
/// WGSL sources for the gravity-well particle simulation.
/// The <c>Params</c> struct is shared by both modules and mirrors <see cref="SimulationParams"/> byte for byte.
/// </summary>
public static class ParticleShaders
{
    private const string ParamsStruct = """
        struct Params {
            wells      : array<vec4f, 8>, // xy = position (world), z = mass (< 0 repels)
            colorA     : vec4f,           // slow particles
            colorB     : vec4f,           // fast particles
            background : vec4f,
            dt         : f32,
            gravity    : f32,
            damping    : f32,
            softening  : f32,
            aspect     : f32,
            count      : u32,
            wellCount  : u32,
            time       : f32,
            pointSize  : f32,
            resX       : f32,
            resY       : f32,
            swirl      : f32,
            fade       : f32,
            brightness : f32,
            forceLaw   : u32,
            maxSpeed   : f32,
        };

        @group(0) @binding(0) var<uniform> P : Params;
        """;

    /// <summary>Compute pass: integrates every particle against every gravity well.</summary>
    public const string Compute = ParamsStruct + """


        struct Particle {
            pos : vec2f,
            vel : vec2f,
        };

        @group(0) @binding(1) var<storage, read_write> particles : array<Particle>;

        // Acceleration towards a well at offset d, for the force law picked in XAML.
        fn pull(d : vec2f, mass : f32) -> vec2f {
            let r2   = dot(d, d) + P.softening;
            let invR = inverseSqrt(r2);
            var k : f32;
            switch P.forceLaw {
                case 1u:  { k = 1.0 * invR * invR; }        // 1/r      (cosmic string)
                case 2u:  { k = 2.0; }                      // r        (spring)
                default:  { k = 0.5 * invR * invR * invR; } // 1/r²     (Newton)
            }
            return d * (k * mass * P.gravity);
        }

        // PCG hash -> uniform float in [0, 1)
        fn pcg(v : u32) -> u32 {
            let s = v * 747796405u + 2891336453u;
            let w = ((s >> ((s >> 28u) + 4u)) ^ s) * 277803737u;
            return (w >> 22u) ^ w;
        }
        fn rand(seed : u32) -> f32 { return f32(pcg(seed) >> 8u) / 16777216.0; }

        @compute @workgroup_size(256)
        fn simulate(@builtin(global_invocation_id) gid : vec3u) {
            let i = gid.x;
            if (i >= P.count) { return; }

            var p = particles[i];
            var acc = vec2f(0.0);
            for (var w = 0u; w < P.wellCount; w++) {
                let well = P.wells[w];
                let a = pull(well.xy - p.pos, well.z);
                acc += a + vec2f(-a.y, a.x) * P.swirl; // tangential kick -> spiral arms
            }

            p.vel = (p.vel + acc * P.dt) * pow(P.damping, P.dt * 60.0);
            let speed = length(p.vel);
            if (speed > P.maxSpeed) { p.vel *= P.maxSpeed / speed; }
            p.pos += p.vel * P.dt;

            // Particles flung out of view respawn somewhere random, so the field never runs dry.
            let bounds = vec2f(P.aspect, 1.0);
            if (any(abs(p.pos) > bounds)) {
                let seed = pcg(i ^ bitcast<u32>(P.time));
                p.pos = (vec2f(rand(seed), rand(seed + 1u)) * 2.0 - 1.0) * bounds;
                p.vel = vec2f(0.0);
            }

            particles[i] = p;
        }
        """;

    /// <summary>Render passes: a full-screen fade (motion trails) and additive instanced particle sprites.</summary>
    public const string Render = ParamsStruct + """


        struct VsOut {
            @builtin(position) position : vec4f,
            @location(0)       uv       : vec2f,
            @location(1)       color    : vec3f,
        };

        @vertex
        fn vs_particle(@builtin(vertex_index) vi : u32, @location(0) particle : vec4f) -> VsOut {
            var quad = array<vec2f, 6>(
                vec2f(-1.0, -1.0), vec2f(1.0, -1.0), vec2f(-1.0, 1.0),
                vec2f(-1.0,  1.0), vec2f(1.0, -1.0), vec2f( 1.0, 1.0));
            let corner = quad[vi];

            let center = vec2f(particle.x / P.aspect, particle.y);
            let offset = corner * P.pointSize / vec2f(P.resX, P.resY);
            let heat   = smoothstep(0.0, 1.0, length(particle.zw) / (P.maxSpeed * 0.5));

            var out : VsOut;
            out.position = vec4f(center + offset, 0.0, 1.0);
            out.uv       = corner;
            out.color    = mix(P.colorA.rgb, P.colorB.rgb, heat);
            return out;
        }

        @fragment
        fn fs_particle(in : VsOut) -> @location(0) vec4f {
            let d2 = dot(in.uv, in.uv);
            if (d2 > 1.0) { discard; }
            let falloff = (1.0 - d2) * (1.0 - d2);
            return vec4f(in.color * falloff * P.brightness, 0.0); // additive, keeps alpha
        }

        @vertex
        fn vs_fade(@builtin(vertex_index) vi : u32) -> @builtin(position) vec4f {
            var tri = array<vec2f, 3>(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
            return vec4f(tri[vi], 0.0, 1.0);
        }

        @fragment
        fn fs_fade() -> @location(0) vec4f {
            // Premultiplied "over": dst = background * fade + dst * (1 - fade)
            return vec4f(P.background.rgb * P.fade, P.fade);
        }
        """;
}
