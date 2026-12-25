using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AEROCC.App.Services;
using AEROCC.Core.Models;

namespace AEROCC.App.Views;

public partial class FanCurveWindow : Window
{
    private readonly HardwareMonitor _monitor = HardwareMonitor.Instance;
    private readonly List<(byte Temp, byte Duty)> _points = new();
    private readonly List<Border> _thumbNodes = new();
    private int _draggedPointIndex = -1;
    private bool _isLoaded = false;
    private string? _pendingPresetKey;

    public FanCurveWindow()
    {
        InitializeComponent();

        // Restore currently active curve points if set, or load default balanced curve matching EC hardware bins
        if (_monitor.ActiveCurvePoints.Count == 8)
        {
            _points.AddRange(_monitor.ActiveCurvePoints);
        }
        else
        {
            _points.AddRange(new (byte Temp, byte Duty)[]
            {
                (30, 20),
                (40, 28),
                (50, 35),
                (60, 45),
                (70, 60),
                (80, 70),
                (90, 80),
                (95, 90)
            });
        }

        _pendingPresetKey = _monitor.ActiveCurvePresetName;

        Loaded += OnLoaded;
        _monitor.StatusUpdated += OnStatusUpdated;
        _monitor.FanProfileChanged += OnFanProfileChanged;
        _monitor.EffectiveEcTierChanged += OnEffectiveEcTierChanged;
        LocalizationService.LanguageChanged += OnLanguageChanged;
        Closed += OnClosed;
    }

    private void OnLanguageChanged(string lang)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isLoaded) return;
            UpdateLiveStatus(_monitor.LatestStatus);
            UpdateProfileStatusUI(_monitor.CurrentFanProfile);
            RedrawCurve();
            if (ApplyCurveBtnText != null && ApplyCurveBtn?.IsEnabled == true)
            {
                ApplyCurveBtnText.Text = LocalizationService.Get("Str_FanCurve_Apply");
            }
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        RebuildThumbs();
        RedrawGridAndAxes();
        RedrawCurve();
        UpdateChips();
        UpdateLiveStatus(_monitor.LatestStatus);
        UpdateProfileStatusUI(_monitor.CurrentFanProfile);
        RestoreActivePresetHighlight();
    }

    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isLoaded) return;
        RedrawGridAndAxes();
        RedrawCurve();
        UpdateLiveStatus(_monitor.LatestStatus);
    }

    private void RedrawGridAndAxes()
    {
        if (ChartCanvas == null || ChartCanvas.ActualWidth <= 0) return;

        double w = ChartCanvas.ActualWidth;
        double h = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 200;

        Line?[] hLines = { HGrid0, HGrid1, HGrid2, HGrid3, HGrid4 };
        for (int i = 0; i < hLines.Length; i++)
        {
            if (hLines[i] != null)
            {
                hLines[i]!.X1 = 0;
                hLines[i]!.X2 = w;
                double y = i * (h / 4.0);
                hLines[i]!.Y1 = y;
                hLines[i]!.Y2 = y;
            }
        }

        Line?[] vLines = { VGrid1, VGrid2, VGrid3, VGrid4, VGrid5, VGrid6 };
        for (int i = 0; i < vLines.Length; i++)
        {
            if (vLines[i] != null)
            {
                double x = (i + 1) * (w / 7.0);
                vLines[i]!.X1 = x;
                vLines[i]!.X2 = x;
                vLines[i]!.Y1 = 0;
                vLines[i]!.Y2 = h;
            }
        }

        if (XAxisCanvas == null) return;
        XAxisCanvas.Children.Clear();

        for (int temp = 30; temp <= 100; temp += 10)
        {
            var tb = new TextBlock
            {
                Text = $"{temp}°C",
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromArgb(112, 255, 255, 255))
            };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double labelW = tb.DesiredSize.Width;

            double x = (temp - 30.0) / 70.0 * w;
            double left = temp switch
            {
                30 => 0,
                100 => Math.Max(0, w - labelW),
                _ => Math.Clamp(x - labelW / 2.0, 0, Math.Max(0, w - labelW))
            };

            Canvas.SetLeft(tb, left);
            Canvas.SetTop(tb, 0);
            XAxisCanvas.Children.Add(tb);
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _monitor.StatusUpdated -= OnStatusUpdated;
        _monitor.FanProfileChanged -= OnFanProfileChanged;
        _monitor.EffectiveEcTierChanged -= OnEffectiveEcTierChanged;
        LocalizationService.LanguageChanged -= OnLanguageChanged;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnStatusUpdated(HardwareStatus status)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isLoaded) return;
            UpdateLiveStatus(status);
        });
    }

    private void UpdateLiveStatus(HardwareStatus status)
    {
        if (CurrentTempText != null)
        {
            CurrentTempText.Text = status.CpuTemperature is int temp ? $"CPU: {temp} °C" : $"CPU: {LocalizationService.Get("Str_NoData")}";
        }
        if (CurrentRpmText != null)
        {
            CurrentRpmText.Text = $"Fan: {status.Fan1Rpm?.ToString() ?? "—"} / {status.Fan2Rpm?.ToString() ?? "—"} RPM";
        }

        // Position live marker on the chart canvas
        if (LiveTempMarker == null) return;
        LiveTempMarker.Visibility = Visibility.Collapsed;
        if (ChartCanvas != null && ChartCanvas.ActualWidth >= 10 && status.CpuTemperature is int cpuTemp)
        {
            double w = ChartCanvas.ActualWidth;
            double h = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 200;

            double clampedTemp = Math.Clamp(cpuTemp, 30, 100);
            double x = (clampedTemp - 30.0) / 70.0 * w;

            // Interpolate duty for this temp
            double duty = GetInterpolatedDuty(clampedTemp);
            double y = (1.0 - duty / 100.0) * h;

            Canvas.SetLeft(LiveTempMarker, Math.Clamp(x - 5, 0, w - 10));
            Canvas.SetTop(LiveTempMarker, Math.Clamp(y - 5, 0, Math.Max(0, h - 10)));
            LiveTempMarker.ToolTip = LocalizationService.Format(
                "Str_FanCurve_LiveTipFmt",
                cpuTemp,
                Math.Round(duty),
                _monitor.ActiveEffectiveEcTier?.ToString() ?? "—",
                status.Fan1Rpm?.ToString() ?? "—",
                status.Fan2Rpm?.ToString() ?? "—");
            LiveTempMarker.Visibility = Visibility.Visible;
        }
    }

    private double GetInterpolatedDuty(double temp) =>
        AEROCC.Core.Wmi.GigabyteWmiClient.InterpolateCurveDuty(_points, temp);

    private void RebuildThumbs()
    {
        // Clear previous thumbs
        foreach (var thumb in _thumbNodes)
        {
            ChartCanvas.Children.Remove(thumb);
        }
        _thumbNodes.Clear();

        for (int i = 0; i < _points.Count; i++)
        {
            int index = i;
            var thumb = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(0, 230, 118)),
                BorderBrush = new SolidColorBrush(Colors.White),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.SizeNS,
                Tag = index,
                ToolTip = LocalizationService.Format("Str_FanCurve_PointTipFmt", index + 1, _points[index].Temp, _points[index].Duty)
            };

            thumb.MouseLeftButtonDown += (s, e) =>
            {
                _draggedPointIndex = index;
                thumb.CaptureMouse();
                e.Handled = true;
            };

            _thumbNodes.Add(thumb);
            ChartCanvas.Children.Add(thumb);
        }
    }

    private void RedrawCurve()
    {
        if (ChartCanvas == null || ChartCanvas.ActualWidth <= 0) return;

        double w = ChartCanvas.ActualWidth;
        double h = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 200;

        var points = new PointCollection();
        var polyPoints = new PointCollection();

        // Start from (30°C, duty of point 0)
        double startY = (1.0 - _points[0].Duty / 100.0) * h;
        polyPoints.Add(new Point(0, h)); // bottom-left
        polyPoints.Add(new Point(0, startY));
        points.Add(new Point(0, startY));

        for (int i = 0; i < _points.Count; i++)
        {
            double x = (_points[i].Temp - 30.0) / 70.0 * w;
            double y = (1.0 - _points[i].Duty / 100.0) * h;

            points.Add(new Point(x, y));
            polyPoints.Add(new Point(x, y));

            if (i < _thumbNodes.Count)
            {
                Canvas.SetLeft(_thumbNodes[i], x - 8);
                Canvas.SetTop(_thumbNodes[i], y - 8);
                _thumbNodes[i].ToolTip = LocalizationService.Format("Str_FanCurve_PointTipFmt", i + 1, _points[i].Temp, _points[i].Duty);
            }
        }

        // End at (100°C, duty of last point)
        double endY = (1.0 - _points[^1].Duty / 100.0) * h;
        points.Add(new Point(w, endY));
        polyPoints.Add(new Point(w, endY));
        polyPoints.Add(new Point(w, h)); // bottom-right

        CurvePolyline.Points = points;
        CurveAreaPolygon.Points = polyPoints;
    }

    private void OnFanProfileChanged(FanProfile profile)
    {
        Dispatcher.Invoke(() =>
        {
            UpdateProfileStatusUI(profile);
        });
    }

    private void OnEffectiveEcTierChanged(FanProfile? tier)
    {
        Dispatcher.Invoke(() =>
        {
            UpdateProfileStatusUI(_monitor.CurrentFanProfile);
        });
    }

    private void RestoreActivePresetHighlight()
    {
        if (_monitor.CurrentFanProfile != FanProfile.Manual || !_monitor.IsDynamicCurveActive)
        {
            ClearPresetHighlight();
            return;
        }

        var btn = _monitor.ActiveCurvePresetName switch
        {
            "Silent" => BtnPresetSilent,
            "Balanced" => BtnPresetBalanced,
            "Aggressive" => BtnPresetAggressive,
            "Max" => BtnPresetMax,
            _ => null
        };
        HighlightPresetButton(btn);
    }

    private void UpdateProfileStatusUI(FanProfile profile)
    {
        if (ProfileStatusBadge == null) return;

        if (_monitor.ActiveEffectiveEcTier is null)
        {
            bool failed = _monitor.FanProfileWriteFailed;
            ProfileStatusBadge.Text = failed
                ? LocalizationService.Get("Str_FanCurve_EcErr")
                : LocalizationService.Get("Str_FanCurve_EcUnknown");
            ProfileStatusBadge.Foreground = failed ? Brushes.LightCoral : Brushes.LightGray;
            if (ProfileBadgeBorder != null) ProfileBadgeBorder.Background = Brushes.Transparent;
            ClearPresetHighlight();
        }
        else if (profile == FanProfile.Manual)
        {
            ProfileStatusBadge.Text = _monitor.GetManualStatusLabel(useArrowForFixed: true);

            ProfileStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(0, 230, 118));
            if (ProfileBadgeBorder != null) ProfileBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(40, 0, 230, 118));
        }
        else
        {
            ProfileStatusBadge.Text = $"EC: {profile}";
            ProfileStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(80, 200, 255));
            if (ProfileBadgeBorder != null) ProfileBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(30, 0, 150, 255));
            ClearPresetHighlight();
        }
    }

    private void HighlightPresetButton(Button? btn)
    {
        if (BtnPresetSilent != null) BtnPresetSilent.Tag = null;
        if (BtnPresetBalanced != null) BtnPresetBalanced.Tag = null;
        if (BtnPresetAggressive != null) BtnPresetAggressive.Tag = null;
        if (BtnPresetMax != null) BtnPresetMax.Tag = null;
        if (btn != null) btn.Tag = "Active";
    }

    private void ClearPresetHighlight()
    {
        if (BtnPresetSilent != null) BtnPresetSilent.Tag = null;
        if (BtnPresetBalanced != null) BtnPresetBalanced.Tag = null;
        if (BtnPresetAggressive != null) BtnPresetAggressive.Tag = null;
        if (BtnPresetMax != null) BtnPresetMax.Tag = null;
    }

    private void ChartCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedPointIndex < 0 || _draggedPointIndex >= _points.Count) return;

        double h = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 200;
        Point pos = e.GetPosition(ChartCanvas);

        // Clamp Duty between 0% and 100%
        double dutyFraction = 1.0 - (pos.Y / h);
        byte newDuty = (byte)Math.Clamp(Math.Round(dutyFraction * 100), 0, 100);

        byte currentTemp = _points[_draggedPointIndex].Temp;
        _points[_draggedPointIndex] = (currentTemp, newDuty);

        RedrawCurve();
        UpdateChips();
        ClearPresetHighlight();
        _pendingPresetKey = null;

        if (ProfileStatusBadge != null)
        {
            ProfileStatusBadge.Text = LocalizationService.Get("Str_FanCurve_Modified");
            ProfileStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(255, 200, 80));
            if (ProfileBadgeBorder != null) ProfileBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(40, 255, 200, 80));
        }
    }

    private void ChartCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggedPointIndex >= 0 && _draggedPointIndex < _thumbNodes.Count)
        {
            _thumbNodes[_draggedPointIndex].ReleaseMouseCapture();
            _draggedPointIndex = -1;
        }
    }

    private void UpdateChips()
    {
        if (PointsChipsPanel == null) return;
        PointsChipsPanel.Children.Clear();

        for (int i = 0; i < _points.Count; i++)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(2, 2, 2, 2)
            };

            var tb = new TextBlock
            {
                Text = $"{_points[i].Temp}°C : {_points[i].Duty}%",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(220, 255, 230))
            };

            border.Child = tb;
            PointsChipsPanel.Children.Add(border);
        }
    }

    private async void PresetSilent_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset(new (byte, byte)[]
        {
            (30, 15),
            (40, 18),
            (50, 25),
            (60, 35),
            (70, 50),
            (80, 68),
            (90, 85),
            (95, 95)
        });
        _pendingPresetKey = "Silent";
        await ExecuteApplyCurveAsync("Silent");
    }

    private async void PresetBalanced_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset(new (byte, byte)[]
        {
            (30, 20),
            (40, 28),
            (50, 35),
            (60, 45),
            (70, 60),
            (80, 70),
            (90, 80),
            (95, 90)
        });
        _pendingPresetKey = "Balanced";
        await ExecuteApplyCurveAsync("Balanced");
    }

    private async void PresetAggressive_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset(new (byte, byte)[]
        {
            (30, 30),
            (40, 40),
            (50, 56),
            (60, 68),
            (70, 78),
            (80, 84),
            (90, 89),
            (95, 100)
        });
        _pendingPresetKey = "Aggressive";
        await ExecuteApplyCurveAsync("Aggressive");
    }

    private async void PresetMax_Click(object sender, RoutedEventArgs e)
    {
        ApplyPreset(new (byte, byte)[]
        {
            (30, 100),
            (40, 100),
            (50, 100),
            (60, 100),
            (70, 100),
            (80, 100),
            (90, 100),
            (95, 100)
        });
        _pendingPresetKey = "Max";
        await ExecuteApplyCurveAsync("Max");
    }

    private void ApplyPreset(IList<(byte, byte)> preset)
    {
        _points.Clear();
        _points.AddRange(preset);
        RedrawCurve();
        UpdateChips();
    }

    private async void ApplyCurve_Click(object sender, RoutedEventArgs e)
    {
        await ExecuteApplyCurveAsync(_pendingPresetKey);
    }

    private async Task ExecuteApplyCurveAsync(string? presetName = null)
    {
        if (ApplyCurveBtn != null) ApplyCurveBtn.IsEnabled = false;
        if (ApplyCurveBtnText != null) ApplyCurveBtnText.Text = LocalizationService.Get("Str_FanCurve_Applying");
        if (ProfileStatusBadge != null)
        {
            ProfileStatusBadge.Text = LocalizationService.Get("Str_FanCurve_ApplyingBadge");
            ProfileStatusBadge.Foreground = new SolidColorBrush(Color.FromRgb(255, 180, 0));
        }

        bool ok = await _monitor.ApplyFanCurveAsync(_points, presetName);
        RestoreActivePresetHighlight();

        if (ApplyCurveBtn != null) ApplyCurveBtn.IsEnabled = true;
        if (ApplyCurveBtnText != null) ApplyCurveBtnText.Text = LocalizationService.Get("Str_FanCurve_Apply");

        if (ProfileStatusBadge != null)
        {
            ProfileStatusBadge.Text = ok
                ? _monitor.GetManualStatusLabel()
                : LocalizationService.Get("Str_FanCurve_ApplyErr");
            ProfileStatusBadge.Foreground = ok ? new SolidColorBrush(Color.FromRgb(0, 230, 118)) : new SolidColorBrush(Color.FromRgb(255, 80, 80));
            if (ProfileBadgeBorder != null) ProfileBadgeBorder.Background = new SolidColorBrush(ok ? Color.FromArgb(40, 0, 230, 118) : Color.FromArgb(40, 255, 80, 80));
        }
    }

    private void ResetDefault_Click(object sender, RoutedEventArgs e)
    {
        PresetBalanced_Click(BtnPresetBalanced, e);
    }
}
