namespace UnoParticles.Models;

/// <summary>A draggable gravity well. Position is normalized (0..1) to the simulation surface.</summary>
public partial class GravityWell : ObservableObject
{
    public GravityWell(double x, double y, double mass = 1.0)
    {
        X = x;
        Y = y;
        Mass = mass;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRepelling))]
    public partial double Mass { get; set; }

    [ObservableProperty]
    public partial double X { get; set; }

    [ObservableProperty]
    public partial double Y { get; set; }

    public bool IsRepelling => Mass < 0;
}
