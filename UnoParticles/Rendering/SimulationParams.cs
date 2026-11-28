using System.Numerics;
using System.Runtime.InteropServices;

namespace UnoParticles.Rendering;

/// <summary>CPU mirror of the WGSL <c>Params</c> uniform (240 bytes, std140-compatible).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SimulationParams
{
    public const int MaxWells = 8;

    public fixed float Wells[MaxWells * 4];
    public Vector4 ColorA;
    public Vector4 ColorB;
    public Vector4 Background;
    public float Dt;
    public float Gravity;
    public float Damping;
    public float Softening;
    public float Aspect;
    public uint Count;
    public uint WellCount;
    public float Time;
    public float PointSize;
    public float ResX;
    public float ResY;
    public float Swirl;
    public float Fade;
    public float Brightness;
    public uint ForceLaw;
    public float MaxSpeed;
}
