using System.Collections.Specialized;
using System.ComponentModel;
using Uno.WinUI.Graphics3DWebGpu;
using UnoParticles.Controls;
using UnoParticles.Models;
using UnoParticles.Presentation;
using UnoParticles.Rendering;
using Microsoft.UI.Xaml.Automation;
using Windows.Foundation;

namespace UnoParticles;

public sealed partial class MainPage : Page
{
    private const double HitRadius = WellMarker.Size / 2 + 8;

    private readonly Dictionary<GravityWell, WellMarker> _markers = [];
    private WellMarker? _dragged;
    private uint? _dragPointer;

    public MainPage()
    {
        ViewModel = new MainViewModel();
        this.InitializeComponent();

        ViewModel.Wells.CollectionChanged += OnWellsChanged;
        SyncMarkers();

        Simulation.RegisterPropertyChangedCallback(WebGpuCanvasElement.IsWebGpuInitializedProperty, (_, _) =>
            UnavailableBanner.Visibility = Simulation.IsWebGpuInitialized == false ? Visibility.Visible : Visibility.Collapsed);
    }

    public MainViewModel ViewModel { get; }

    public string ComputeShaderSource => ParticleShaders.Compute;

    #region Well overlay (view-only interaction)

    private void OnWellsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncMarkers();

    private void SyncMarkers()
    {
        foreach (var gone in _markers.Keys.Except(ViewModel.Wells).ToList())
        {
            gone.PropertyChanged -= OnWellMoved;
            WellLayer.Children.Remove(_markers[gone]);
            _markers.Remove(gone);
        }

        foreach (var well in ViewModel.Wells.Where(w => !_markers.ContainsKey(w)))
        {
            var marker = new WellMarker(well);
            AutomationProperties.SetAutomationId(marker, $"Well{ViewModel.Wells.IndexOf(well)}");
            _markers[well] = marker;
            WellLayer.Children.Add(marker);
            well.PropertyChanged += OnWellMoved;
            Place(marker);
        }
    }

    private void OnWellMoved(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is GravityWell well && _markers.TryGetValue(well, out var marker))
        {
            Place(marker);
        }
    }

    private void OnWellLayerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        foreach (var marker in _markers.Values)
        {
            Place(marker);
        }
    }

    private void Place(WellMarker marker)
    {
        Canvas.SetLeft(marker, marker.Well.X * WellLayer.ActualWidth - WellMarker.Size / 2);
        Canvas.SetTop(marker, marker.Well.Y * WellLayer.ActualHeight - WellMarker.Size / 2);
    }

    private WellMarker? HitTest(Point p)
        => _markers.Values
            .Select(m => (Marker: m, Distance: Distance(p, m.Well)))
            .Where(x => x.Distance <= HitRadius)
            .OrderBy(x => x.Distance)
            .Select(x => x.Marker)
            .FirstOrDefault();

    private double Distance(Point p, GravityWell well)
    {
        var dx = p.X - well.X * WellLayer.ActualWidth;
        var dy = p.Y - well.Y * WellLayer.ActualHeight;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private void OnWellLayerPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(WellLayer);
        if (point.Properties.IsRightButtonPressed || HitTest(point.Position) is not { } marker)
        {
            return;
        }

        _dragged = marker;
        _dragPointer = e.Pointer.PointerId;
        marker.IsDragging = true;
        WellLayer.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    // Right-click with a mouse, press-and-hold with touch
    private void OnWellLayerRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (HitTest(e.GetPosition(WellLayer)) is { } marker)
        {
            marker.Well.Mass = -marker.Well.Mass;
            e.Handled = true;
        }
    }

    private void OnWellLayerPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragged is null || e.Pointer.PointerId != _dragPointer)
        {
            return;
        }

        var point = e.GetCurrentPoint(WellLayer);
        if (!point.IsInContact)
        {
            // Released somewhere we didn't hear about (e.g. outside the window)
            OnWellLayerPointerReleased(sender, e);
            return;
        }

        var p = point.Position;
        _dragged.Well.X = Math.Clamp(p.X / WellLayer.ActualWidth, 0, 1);
        _dragged.Well.Y = Math.Clamp(p.Y / WellLayer.ActualHeight, 0, 1);
        e.Handled = true;
    }

    private void OnWellLayerPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragged is null || e.Pointer.PointerId != _dragPointer)
        {
            return;
        }

        _dragged.IsDragging = false;
        _dragged = null;
        _dragPointer = null;
        WellLayer.ReleasePointerCapture(e.Pointer);
    }

    private void OnWellLayerDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var p = e.GetPosition(WellLayer);
        if (HitTest(p) is { } marker)
        {
            ViewModel.RemoveWell(marker.Well);
        }
        else
        {
            ViewModel.AddWellAt(p.X / WellLayer.ActualWidth, p.Y / WellLayer.ActualHeight);
        }
    }

    #endregion
}
