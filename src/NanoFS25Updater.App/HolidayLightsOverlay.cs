using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace NanoFS25Updater.App;

/// <summary>
/// Draws a strand of Christmas lights around the outer edge of the shell.
/// </summary>
public sealed class HolidayLightsOverlay : Canvas
{
    private static readonly Color[] Palette =
    [
        Color.FromRgb(0xC9, 0x3A, 0x3A),
        Color.FromRgb(0x2F, 0x7A, 0x4B),
        Color.FromRgb(0xE8, 0xC3, 0x6A),
        Color.FromRgb(0xF5, 0xF2, 0xE8),
        Color.FromRgb(0x2F, 0x6F, 0x8F)
    ];

    private Size _lastSize;
    private bool _wired;

    public HolidayLightsOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        Loaded += (_, _) =>
        {
            if (_wired) return;
            _wired = true;
            SizeChanged += OnSizeChanged;
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            SizeChanged -= OnSizeChanged;
            Children.Clear();
            _wired = false;
            _lastSize = default;
        };
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        var size = new Size(ActualWidth, ActualHeight);
        if (size.Width < 40 || size.Height < 40) return;
        if (Math.Abs(size.Width - _lastSize.Width) < 1 && Math.Abs(size.Height - _lastSize.Height) < 1
            && Children.Count > 0) return;
        _lastSize = size;
        Children.Clear();

        const double inset = 7;
        const double spacing = 28;
        double left = inset, top = inset, right = size.Width - inset, bottom = size.Height - inset;
        int index = 0;

        void Add(double x, double y)
        {
            var color = Palette[index % Palette.Length];
            var bulb = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(color),
                Stroke = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 0.6,
                Opacity = 0.55,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1)
            };
            SetLeft(bulb, x - 3.5);
            SetTop(bulb, y - 3.5);
            Children.Add(bulb);

            double delay = (index % 7) * 0.18;
            var opacity = new DoubleAnimationUsingKeyFrames
            {
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(delay)
            };
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.55))));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.15))));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.7))));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0.45, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.3))));
            bulb.BeginAnimation(OpacityProperty, opacity);

            var scale = new DoubleAnimationUsingKeyFrames
            {
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(delay + 0.1)
            };
            scale.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            scale.KeyFrames.Add(new LinearDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.7))));
            scale.KeyFrames.Add(new LinearDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.5))));
            scale.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.3))));
            ((ScaleTransform)bulb.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            ((ScaleTransform)bulb.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, scale);
            index++;
        }

        for (double x = left; x <= right; x += spacing) Add(x, top);
        for (double y = top + spacing; y <= bottom - spacing; y += spacing) Add(right, y);
        for (double x = right; x >= left; x -= spacing) Add(x, bottom);
        for (double y = bottom - spacing; y >= top + spacing; y -= spacing) Add(left, y);
    }
}
