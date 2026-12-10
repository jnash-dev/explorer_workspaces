using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace ExplorerWorkspaces;

public partial class ColorPickerDialog : Window
{
    private double _hue;
    private double _sat = 1;
    private double _val = 1;
    private bool _updating;

    public string SelectedHex { get; private set; } = "#4F8EF7";

    public ColorPickerDialog(string initialHex, string? subtitle = null)
    {
        InitializeComponent();
        SubtitleText.Text = subtitle ?? "Pick a color for this workspace or folder.";
        SetFromHex(initialHex);
        Loaded += (_, _) => UpdateUiFromHsv();
    }

    private void SetFromHex(string? hex)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(hex)) hex = "#4F8EF7";
            var c = (MediaColor)MediaColorConverter.ConvertFromString(hex);
            RgbToHsv(c.R, c.G, c.B, out _hue, out _sat, out _val);
            SelectedHex = ToHex(c);
        }
        catch
        {
            var c = (MediaColor)MediaColorConverter.ConvertFromString("#4F8EF7");
            RgbToHsv(c.R, c.G, c.B, out _hue, out _sat, out _val);
            SelectedHex = ToHex(c);
        }
    }

    private void UpdateUiFromHsv()
    {
        _updating = true;
        try
        {
            var hueColor = HsvToColor(_hue, 1, 1);
            HueBaseRect.Fill = new SolidColorBrush(hueColor);

            var c = HsvToColor(_hue, _sat, _val);
            SelectedHex = ToHex(c);
            PreviewSwatch.Background = new SolidColorBrush(c);
            HexBox.Text = SelectedHex;

            var svW = Math.Max(1, SvArea.ActualWidth);
            var svH = Math.Max(1, SvArea.ActualHeight);
            var x = _sat * svW;
            var y = (1 - _val) * svH;
            Canvas.SetLeft(SvThumb, x - SvThumb.Width / 2);
            Canvas.SetTop(SvThumb, y - SvThumb.Height / 2);

            var hueH = Math.Max(1, HueArea.ActualHeight);
            var hy = (_hue / 360.0) * hueH;
            Canvas.SetLeft(HueThumb, 0);
            Canvas.SetTop(HueThumb, hy - HueThumb.Height / 2);
        }
        finally { _updating = false; }
    }

    private void SvArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { SvArea.CaptureMouse(); UpdateSvFromPoint(e.GetPosition(SvArea)); }
    private void SvArea_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !SvArea.IsMouseCaptured) return;
        UpdateSvFromPoint(e.GetPosition(SvArea));
    }
    private void SvArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) { if (SvArea.IsMouseCaptured) SvArea.ReleaseMouseCapture(); }
    private void SvArea_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e) { }

    private void UpdateSvFromPoint(System.Windows.Point p)
    {
        var w = Math.Max(1, SvArea.ActualWidth);
        var h = Math.Max(1, SvArea.ActualHeight);
        _sat = Clamp(p.X / w, 0, 1);
        _val = Clamp(1 - (p.Y / h), 0, 1);
        UpdateUiFromHsv();
    }

    private void HueArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { HueArea.CaptureMouse(); UpdateHueFromPoint(e.GetPosition(HueArea)); }
    private void HueArea_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !HueArea.IsMouseCaptured) return;
        UpdateHueFromPoint(e.GetPosition(HueArea));
    }
    private void HueArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) { if (HueArea.IsMouseCaptured) HueArea.ReleaseMouseCapture(); }
    private void HueArea_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e) { }

    private void UpdateHueFromPoint(System.Windows.Point p)
    {
        var h = Math.Max(1, HueArea.ActualHeight);
        _hue = Clamp(p.Y / h, 0, 1) * 360.0;
        UpdateUiFromHsv();
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        var text = HexBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!text.StartsWith("#")) text = "#" + text;
        try
        {
            var c = (MediaColor)MediaColorConverter.ConvertFromString(text);
            RgbToHsv(c.R, c.G, c.B, out _hue, out _sat, out _val);
            SelectedHex = ToHex(c);
            _updating = true;
            try
            {
                PreviewSwatch.Background = new SolidColorBrush(c);
                HueBaseRect.Fill = new SolidColorBrush(HsvToColor(_hue, 1, 1));
                PositionThumbs();
            }
            finally { _updating = false; }
        }
        catch { }
    }

    private void PositionThumbs()
    {
        var svW = Math.Max(1, SvArea.ActualWidth);
        var svH = Math.Max(1, SvArea.ActualHeight);
        Canvas.SetLeft(SvThumb, (_sat * svW) - SvThumb.Width / 2);
        Canvas.SetTop(SvThumb, ((1 - _val) * svH) - SvThumb.Height / 2);
        var hueH = Math.Max(1, HueArea.ActualHeight);
        Canvas.SetLeft(HueThumb, 0);
        Canvas.SetTop(HueThumb, ((_hue / 360.0) * hueH) - HueThumb.Height / 2);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var c = (MediaColor)MediaColorConverter.ConvertFromString(HexBox.Text?.Trim() ?? SelectedHex);
            SelectedHex = ToHex(c);
        }
        catch { }
        DialogResult = true;
        Close();
    }

    private static string ToHex(MediaColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);

    private static MediaColor HsvToColor(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs(((h / 60.0) % 2) - 1));
        double m = v - c;
        double r1, g1, b1;
        if (h < 60) { r1 = c; g1 = x; b1 = 0; }
        else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
        else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
        else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
        else { r1 = c; g1 = 0; b1 = x; }
        return MediaColor.FromRgb((byte)Math.Round((r1 + m) * 255), (byte)Math.Round((g1 + m) * 255), (byte)Math.Round((b1 + m) * 255));
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rd = r / 255.0, gd = g / 255.0, bd = b / 255.0;
        double max = Math.Max(rd, Math.Max(gd, bd));
        double min = Math.Min(rd, Math.Min(gd, bd));
        double delta = max - min;
        h = 0;
        if (delta > 0)
        {
            if (max == rd) h = 60 * (((gd - bd) / delta) % 6);
            else if (max == gd) h = 60 * (((bd - rd) / delta) + 2);
            else h = 60 * (((rd - gd) / delta) + 4);
        }
        if (h < 0) h += 360;
        s = max == 0 ? 0 : delta / max;
        v = max;
    }
}


