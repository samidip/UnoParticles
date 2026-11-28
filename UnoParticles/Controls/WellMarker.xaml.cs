using System.ComponentModel;
using UnoParticles.Models;

namespace UnoParticles.Controls;

/// <summary>XAML visual for a <see cref="GravityWell"/>, layered over the WebGPU surface.</summary>
public sealed partial class WellMarker : UserControl
{
    public const double Size = 56;

    public WellMarker(GravityWell well)
    {
        this.InitializeComponent();
        Well = well;
        Well.PropertyChanged += OnWellChanged;
        Unloaded += (_, _) => Well.PropertyChanged -= OnWellChanged;
        Loaded += (_, _) => UpdatePolarity();
    }

    public GravityWell Well { get; }

    public bool IsDragging
    {
        set => VisualStateManager.GoToState(this, value ? "Dragging" : "Idle", true);
    }

    private void OnWellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GravityWell.Mass))
        {
            UpdatePolarity();
        }
    }

    private void UpdatePolarity() => VisualStateManager.GoToState(this, Well.IsRepelling ? "Repelling" : "Attracting", true);
}
