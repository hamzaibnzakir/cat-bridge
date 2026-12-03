using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace DynamicIsland;

/// <summary>
/// The island's resting mark: a small light in the accent colour that breathes slowly while idle and brightens
/// when you reach for the island. Replaces the cat face for a cleaner, more premium look.
/// </summary>
public sealed class IslandOrb : Grid
{
    readonly Ellipse _glow = new() { IsHitTestVisible = false };
    readonly Ellipse _core = new() { IsHitTestVisible = false };
    readonly Ellipse _shine = new() { IsHitTestVisible = false };
    readonly ScaleTransform _breath = new(1, 1);
    bool _active;

    public IslandOrb()
    {
        IsHitTestVisible = false;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = _breath;
        _glow.Effect = new BlurEffect { Radius = 8, KernelType = KernelType.Gaussian };
        _glow.Margin = new Thickness(-3);
        _shine.Margin = new Thickness(2.2, 1.6, 4.4, 5);
        _shine.Fill = new RadialGradientBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { GradientOrigin = new Point(0.35, 0.3) };
        Children.Add(_glow);
        Children.Add(_core);
        Children.Add(_shine);
        Loaded += (_, _) => { Paint(); Breathe(); };
        SizeChanged += (_, _) => Paint();
    }

    /// The accent colour of the light.
    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color), typeof(IslandOrb),
        new PropertyMetadata(Color.FromRgb(0xFF, 0xB3, 0x7A), (d, _) => ((IslandOrb)d).Paint()));

    /// Brighter and still while you reach for the island; dimmer and breathing at rest.
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            var to = value ? 1.0 : 0.55;
            _glow.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase() });
            _core.BeginAnimation(OpacityProperty, new DoubleAnimation(value ? 1.0 : 0.8, TimeSpan.FromMilliseconds(260)));
        }
    }

    void Paint()
    {
        var c = Color;
        var light = Color.FromRgb((byte)Math.Min(255, c.R + 70), (byte)Math.Min(255, c.G + 70), (byte)Math.Min(255, c.B + 70));
        var dark = Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55));
        _core.Fill = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(light, 0), new GradientStop(c, 0.55), new GradientStop(dark, 1),
        }) { GradientOrigin = new Point(0.4, 0.35) };
        _glow.Fill = new SolidColorBrush(Color.FromArgb(0xA0, c.R, c.G, c.B));
        _glow.Opacity = _active ? 1 : 0.55;
    }

    void Breathe()
    {
        var a = new DoubleAnimation(1, 0.82, TimeSpan.FromSeconds(2.4))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        _breath.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        _breath.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
