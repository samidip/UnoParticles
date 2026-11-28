using Windows.UI;

namespace UnoParticles.Models;

/// <summary>Two-stop particle gradient: <see cref="Slow"/> at rest, <see cref="Fast"/> at full speed.</summary>
public sealed record ParticlePalette(string Name, Color Slow, Color Fast)
{
    public static IReadOnlyList<ParticlePalette> All { get; } =
    [
        new("Nebula", Color.FromArgb(255, 70, 60, 255), Color.FromArgb(255, 255, 90, 200)),
        new("Ember", Color.FromArgb(255, 255, 60, 20), Color.FromArgb(255, 255, 220, 120)),
        new("Aurora", Color.FromArgb(255, 20, 200, 140), Color.FromArgb(255, 120, 160, 255)),
        new("Ice", Color.FromArgb(255, 40, 110, 255), Color.FromArgb(255, 220, 250, 255)),
        new("Toxic", Color.FromArgb(255, 60, 255, 40), Color.FromArgb(255, 255, 255, 60)),
    ];
}

public sealed record ParticleCountOption(int Count, string Label);

public sealed record ForceLawOption(int Id, string Name, string Formula);
