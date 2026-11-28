using System.Globalization;

namespace UnoParticles.Controls;

/// <summary>A slider with a header, the WGSL uniform it feeds, and a live value chip.</summary>
public sealed partial class LabeledSlider : UserControl
{
    private bool _isReady;

    public LabeledSlider()
    {
        this.InitializeComponent();
        Loaded += (_, _) =>
        {
            PartSlider.Value = Value;
            _isReady = true;
        };
        Unloaded += (_, _) => _isReady = false;
    }

    private void OnSliderValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_isReady)
        {
            Value = e.NewValue;
        }
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var self = (LabeledSlider)d;
        if (self._isReady && self.PartSlider.Value != (double)e.NewValue)
        {
            self.PartSlider.Value = (double)e.NewValue;
        }
    }

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(string), typeof(LabeledSlider), new PropertyMetadata(string.Empty));
    public string Header { get => (string)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    public static readonly DependencyProperty UniformProperty = DependencyProperty.Register(
        nameof(Uniform), typeof(string), typeof(LabeledSlider), new PropertyMetadata(string.Empty));
    /// <summary>Name of the WGSL uniform this slider drives, e.g. <c>P.gravity</c>.</summary>
    public string Uniform { get => (string)GetValue(UniformProperty); set => SetValue(UniformProperty, value); }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(LabeledSlider), new PropertyMetadata(0.0, OnValueChanged));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(LabeledSlider), new PropertyMetadata(0.0));
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(LabeledSlider), new PropertyMetadata(1.0));
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public static readonly DependencyProperty StepFrequencyProperty = DependencyProperty.Register(
        nameof(StepFrequency), typeof(double), typeof(LabeledSlider), new PropertyMetadata(0.01));
    public double StepFrequency { get => (double)GetValue(StepFrequencyProperty); set => SetValue(StepFrequencyProperty, value); }

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(LabeledSlider), new PropertyMetadata(2));
    public int Decimals { get => (int)GetValue(DecimalsProperty); set => SetValue(DecimalsProperty, value); }

    public static string Format(double value, int decimals)
        => value.ToString("F" + Math.Clamp(decimals, 0, 6), CultureInfo.InvariantCulture);
}
