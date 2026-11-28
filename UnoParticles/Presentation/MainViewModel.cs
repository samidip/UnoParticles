using System.Collections.ObjectModel;
using UnoParticles.Models;

namespace UnoParticles.Presentation;

public partial class MainViewModel : ObservableObject
{
    public const int MaxWells = 8;

    public MainViewModel()
    {
        SelectedParticleCount = ParticleCounts[2];
        SelectedForceLaw = ForceLaws[0];
        SelectedPalette = Palettes[0];
        Wells = [];
        Wells.CollectionChanged += (_, _) =>
        {
            AddWellCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(WellCount));
        };
        ApplyDefaults();
    }

    public IReadOnlyList<ParticleCountOption> ParticleCounts { get; } =
    [
        new(16_384, "16K"),
        new(65_536, "65K"),
        new(262_144, "262K"),
        new(524_288, "524K"),
        new(1_048_576, "1M"),
        new(2_097_152, "2M"),
    ];

    public IReadOnlyList<ForceLawOption> ForceLaws { get; } =
    [
        new(0, "Newtonian", "a ∝ 1/r²"),
        new(1, "Cosmic string", "a ∝ 1/r"),
        new(2, "Spring", "a ∝ r"),
    ];

    public IReadOnlyList<ParticlePalette> Palettes { get; } = ParticlePalette.All;

    public ObservableCollection<GravityWell> Wells { get; }

    public int WellCount => Wells.Count;

    [ObservableProperty]
    public partial ParticleCountOption SelectedParticleCount { get; set; }

    [ObservableProperty]
    public partial ForceLawOption SelectedForceLaw { get; set; }

    [ObservableProperty]
    public partial ParticlePalette SelectedPalette { get; set; }

    [ObservableProperty]
    public partial double Gravity { get; set; }

    [ObservableProperty]
    public partial double Swirl { get; set; }

    [ObservableProperty]
    public partial double Damping { get; set; }

    [ObservableProperty]
    public partial double Trail { get; set; }

    [ObservableProperty]
    public partial double PointSize { get; set; }

    [ObservableProperty]
    public partial double Brightness { get; set; }

    [ObservableProperty]
    public partial double TimeScale { get; set; }

    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    [ObservableProperty]
    public partial int SeedVersion { get; set; }

    [RelayCommand]
    private void Reseed() => SeedVersion++;

    [RelayCommand(CanExecute = nameof(CanAddWell))]
    private void AddWell() => AddWellAt(0.2 + Random.Shared.NextDouble() * 0.6, 0.2 + Random.Shared.NextDouble() * 0.6);

    private bool CanAddWell() => Wells.Count < MaxWells;

    [RelayCommand]
    private void InvertWells()
    {
        foreach (var well in Wells)
        {
            well.Mass = -well.Mass;
        }
    }

    [RelayCommand]
    private void ResetScene()
    {
        ApplyDefaults();
        Reseed();
    }

    public void AddWellAt(double x, double y)
    {
        if (CanAddWell())
        {
            Wells.Add(new GravityWell(x, y));
        }
    }

    public void RemoveWell(GravityWell well)
    {
        if (Wells.Count > 1)
        {
            Wells.Remove(well);
        }
    }

    private void ApplyDefaults()
    {
        Gravity = 1.0;
        Swirl = 0.25;
        Damping = 0.99;
        Trail = 0.85;
        PointSize = 1.5;
        Brightness = 0.12;
        TimeScale = 1.0;
        IsPaused = false;

        Wells.Clear();
        Wells.Add(new GravityWell(0.35, 0.5));
        Wells.Add(new GravityWell(0.65, 0.5));
    }
}
