using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AEROCC.App.Services;
using AEROCC.Core.Gpu;
using AEROCC.Core.Models;

namespace AEROCC.App.Views;

public partial class ThermalMonitorWindow : Window
{
    private readonly HardwareMonitor _monitor = HardwareMonitor.Instance;
    private const int MaxHistorySamples = 45;

    private readonly struct TelemetrySample
    {
        public readonly DateTimeOffset Timestamp;
        public readonly int? CpuTemp;
        public readonly int? GpuTemp;
        public readonly double? GpuWatts;
        public readonly double? TotalWatts;

        public TelemetrySample(DateTimeOffset timestamp, int? cpuTemp, int? gpuTemp, double? gpuWatts, double? totalWatts)
        {
            Timestamp = timestamp;
            CpuTemp = cpuTemp;
            GpuTemp = gpuTemp;
            GpuWatts = gpuWatts;
            TotalWatts = totalWatts;
        }
    }

    private readonly List<TelemetrySample> _history = new();

    private int _minCpu = int.MaxValue;
    private int _maxCpu = int.MinValue;
    private bool _isLoaded = false;
    private bool _isInitializing = true;

    public ThermalMonitorWindow()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        _monitor.StatusUpdated += OnStatusUpdated;
        LocalizationService.LanguageChanged += OnLanguageChanged;
        Closed += OnClosed;
    }

    private void OnLanguageChanged(string lang)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isLoaded) return;
            RestoreActiveApuUi();
            UpdateMetrics(_monitor.LatestStatus);
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        RestoreActiveApuUi();
        _isInitializing = false;

        _isLoaded = true;
        UpdateMetrics(_monitor.LatestStatus);
    }

    private void RestoreActiveApuUi()
    {
        var limits = _monitor.CustomApuLimits;
        if (limits is null &&
            _monitor.LatestStatus.CustomApuFPptWatts is double fp &&
            _monitor.LatestStatus.CustomApuSPptWatts is double sp &&
            _monitor.LatestStatus.CustomApuSplWatts is double sl)
        {
            limits = (fp, sp, sl);
        }

        string wUnit = LocalizationService.Get("Str_Thermal_WattUnit");
        if (limits is { } active)
        {
            double spl = Math.Clamp(Math.Round(active.SplWatts), SplSlider.Minimum, SplSlider.Maximum);
            SplSlider.Value = spl;
            if (SplValText != null) SplValText.Text = $"{spl} {wUnit}";

            if (Math.Abs(active.SplWatts - 28) < 0.5 && Math.Abs(active.FPptWatts - 45) < 0.5)
                SetActivePresetButton(BtnApuEco);
            else if (Math.Abs(active.SplWatts - 45) < 0.5 && Math.Abs(active.FPptWatts - 65) < 0.5)
                SetActivePresetButton(BtnApuBalanced);
            else if (Math.Abs(active.SplWatts - 65) < 0.5 && Math.Abs(active.FPptWatts - 85) < 0.5)
                SetActivePresetButton(BtnApuTurbo);
            else
                SetActivePresetButton(null);

            if (ApuStatusHintText != null)
            {
                ApuStatusHintText.Text = LocalizationService.Format("Str_Thermal_HintActiveFmt", active.SplWatts, active.SPptWatts, active.FPptWatts);
            }
        }
        else
        {
            if (SplValText != null) SplValText.Text = $"{Math.Round(SplSlider.Value)} {wUnit}";
            SetActivePresetButton(null);
            if (ApuStatusHintText != null)
            {
                ApuStatusHintText.Text = LocalizationService.Get("Str_Thermal_HintAuto");
            }
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _monitor.StatusUpdated -= OnStatusUpdated;
        LocalizationService.LanguageChanged -= OnLanguageChanged;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = e.NewSize.Width;
        if (w > 0)
        {
            if (GridLine0 != null) GridLine0.X2 = w;
            if (GridLine1 != null) GridLine1.X2 = w;
            if (GridLine2 != null) GridLine2.X2 = w;
            if (GridLine3 != null) GridLine3.X2 = w;
            if (GridLine4 != null) GridLine4.X2 = w;
            RedrawChart();
        }
    }

    private void OnStatusUpdated(HardwareStatus status)
    {
        Dispatcher.Invoke(() =>
        {
            if (!_isLoaded) return;
            UpdateMetrics(status);
        });
    }

    private void UpdateMetrics(HardwareStatus status)
    {
        string wUnit = LocalizationService.Get("Str_Thermal_WattUnit");

        // 1. CPU
        if (status.CpuTemperature is int cpuTemp)
        {
            _minCpu = Math.Min(_minCpu, cpuTemp);
            _maxCpu = Math.Max(_maxCpu, cpuTemp);

            if (CpuTempBig != null) CpuTempBig.Text = $"{cpuTemp} °C";
            if (CpuMinMaxText != null) CpuMinMaxText.Text = LocalizationService.Format("Str_Thermal_MinMaxFmt", _minCpu, _maxCpu);
        }
        else if (CpuTempBig != null)
        {
            CpuTempBig.Text = LocalizationService.Get("Str_NoData");
        }

        // 2. GPU
        int? gpuTemp = null;
        bool gpuActive = status.Gpu?.PowerState == GpuPowerState.Active;
        double? gpuWatts = null;
        string gpuState = LocalizationService.Get("Str_Thermal_GpuSleep");

        if (status.Gpu != null)
        {
            if (gpuActive)
            {
                gpuTemp = status.Gpu.Temperature;
                gpuWatts = status.Gpu.PowerWatts;
                gpuState = gpuWatts.HasValue
                    ? LocalizationService.Format("Str_Thermal_GpuActiveWFmt", gpuWatts.Value)
                    : LocalizationService.Get("Str_Gpu_Active");
                if (GpuTempBig != null)
                {
                    GpuTempBig.Text = gpuTemp.HasValue ? $"{gpuTemp.Value} °C" : LocalizationService.Get("Str_Gpu_Active");
                    GpuTempBig.Foreground = new SolidColorBrush(Color.FromRgb(0, 230, 118));
                }
            }
            else if (status.Gpu.PowerState == GpuPowerState.Sleeping)
            {
                gpuWatts = 0.0;
                gpuState = LocalizationService.Get("Str_Thermal_GpuSleep");
                if (GpuTempBig != null)
                {
                    GpuTempBig.Text = LocalizationService.Get("Str_Gpu_Sleeping");
                    GpuTempBig.Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));
                }
            }
            else
            {
                gpuState = LocalizationService.Get("Str_Thermal_GpuEcoOff");
                if (GpuTempBig != null)
                {
                    GpuTempBig.Text = LocalizationService.Get("Str_Gpu_Off");
                    GpuTempBig.Foreground = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
                }
            }

            if (GpuStateText != null) GpuStateText.Text = gpuState;
            if (GpuClockText != null) GpuClockText.Text = gpuActive && status.Gpu.CoreClockMhz > 0 ? $"{status.Gpu.CoreClockMhz} MHz" : "--";
            if (GpuVramText != null) GpuVramText.Text = gpuActive && status.Gpu.MemoryTotalMb > 0 ? $"{status.Gpu.MemoryUsedMb ?? 0} / {status.Gpu.MemoryTotalMb} MB" : "--";
            if (GpuUsageText != null) GpuUsageText.Text = gpuActive && status.Gpu.CoreUsage.HasValue ? $"{status.Gpu.CoreUsage.Value}%" : "--";
        }

        // 2b. System Power Breakdown
        double? cpuWatts = status.CpuPowerWatts;
        double? totalComponentWatts = null;
        if (cpuWatts.HasValue || (gpuWatts.HasValue && gpuActive))
        {
            totalComponentWatts = Math.Round((cpuWatts ?? 0) + (gpuWatts ?? 0), 1);
        }

        if (CpuWattsText != null)
            CpuWattsText.Text = cpuWatts.HasValue ? $"{cpuWatts.Value:F1} {wUnit}" : "--";

        if (GpuWattsText != null)
            GpuWattsText.Text = gpuActive && gpuWatts.HasValue ? $"{gpuWatts.Value:F1} {wUnit}" : (status.Gpu?.PowerState == GpuPowerState.Sleeping ? $"0.0 {wUnit}" : "--");

        if (BatteryPowerText != null)
        {
            if (status.BatteryDischargeWatts is > 0)
            {
                BatteryPowerText.Text = $"-{status.BatteryDischargeWatts.Value:F1} {wUnit}";
                BatteryPowerText.Foreground = new SolidColorBrush(Color.FromRgb(255, 171, 64));
            }
            else if (status.BatteryChargeWatts is > 0)
            {
                BatteryPowerText.Text = $"+{status.BatteryChargeWatts.Value:F1} {wUnit}";
                BatteryPowerText.Foreground = new SolidColorBrush(Color.FromRgb(0, 230, 118));
            }
            else
            {
                BatteryPowerText.Text = status.IsAcOnline
                    ? LocalizationService.Get("Str_Thermal_OnAc")
                    : LocalizationService.Get("Str_Thermal_OnBattery");
                BatteryPowerText.Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));
            }
        }

        double? chartTotalWatts = null;
        if (TotalPowerLabel != null && TotalPowerText != null)
        {
            if (status.BatteryDischargeWatts is > 0)
            {
                TotalPowerLabel.Text = LocalizationService.Get("Str_Thermal_TotalBattery");
                TotalPowerText.Text = $"{status.BatteryDischargeWatts.Value:F1} {wUnit}";
                chartTotalWatts = status.BatteryDischargeWatts.Value;
            }
            else
            {
                TotalPowerLabel.Text = "CPU + GPU";
                TotalPowerText.Text = totalComponentWatts.HasValue
                    ? $"{totalComponentWatts.Value:F1} {wUnit}"
                    : "--";
                chartTotalWatts = totalComponentWatts;
            }
        }

        // 3. Fans
        string noData = LocalizationService.Get("Str_NoData");
        if (Fan1RpmBig != null) Fan1RpmBig.Text = status.Fan1Rpm?.ToString() ?? noData;
        if (Fan2RpmBig != null) Fan2RpmBig.Text = status.Fan2Rpm?.ToString() ?? noData;

        // 4. Record History & Redraw Chart
        var sampleTime = status.ThermalSampledAtUtc ?? DateTimeOffset.UtcNow;
        RecordHistory(sampleTime, status.CpuTemperature, gpuTemp, gpuWatts, chartTotalWatts);
        RedrawChart();
    }

    private void RecordHistory(DateTimeOffset timestamp, int? cpu, int? gpu, double? gpuWatts, double? totalWatts)
    {
        // Deduplicate repeated GUI polls of the same underlying service sample timestamp
        if (_history.Count > 0 && _history[^1].Timestamp == timestamp)
        {
            return;
        }

        _history.Add(new TelemetrySample(timestamp, cpu, gpu, gpuWatts, totalWatts));
        if (_history.Count > MaxHistorySamples) _history.RemoveAt(0);
    }

    private void RedrawChart()
    {
        if (ChartCanvas == null || ChartCanvas.ActualWidth <= 0) return;

        double w = ChartCanvas.ActualWidth;
        double h = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 140;

        int count = _history.Count;
        if (count < 2) return;

        if (GridLine0 != null && Math.Abs(GridLine0.X2 - w) > 1)
        {
            GridLine0.X2 = w;
            if (GridLine1 != null) GridLine1.X2 = w;
            if (GridLine2 != null) GridLine2.X2 = w;
            if (GridLine3 != null) GridLine3.X2 = w;
            if (GridLine4 != null) GridLine4.X2 = w;
        }

        double stepX = w / (MaxHistorySamples - 1);
        double startX = w - ((count - 1) * stepX);

        // Update time axis and title from actual timestamps
        TimeSpan span = _history[^1].Timestamp - _history[0].Timestamp;
        int spanSec = (int)Math.Max(1, Math.Round(span.TotalSeconds));

        if (ChartHeaderTitle != null)
        {
            ChartHeaderTitle.Text = LocalizationService.Format("Str_Thermal_ChartTitleFmt", count, spanSec);
        }
        if (TimeStartLabel != null) TimeStartLabel.Text = LocalizationService.Format("Str_Thermal_TimeFmt", spanSec);
        if (TimeMidLabel != null) TimeMidLabel.Text = LocalizationService.Format("Str_Thermal_TimeFmt", Math.Max(1, spanSec / 2));
        if (TimeEndLabel != null) TimeEndLabel.Text = LocalizationService.Get("Str_Thermal_Now");

        // Build Paths for °C (0 - 100°C) and Watts (0 - 160W) with clean null gaps
        const double MaxTempScale = 100.0;
        const double MaxWattsScale = 160.0;

        if (CpuLine != null)
            CpuLine.Data = BuildPathGeometry(_history, s => s.CpuTemp, MaxTempScale, startX, stepX, h);

        if (GpuLine != null)
            GpuLine.Data = BuildPathGeometry(_history, s => s.GpuTemp, MaxTempScale, startX, stepX, h);

        if (PowerLine != null)
            PowerLine.Data = BuildPathGeometry(_history, s => s.GpuWatts, MaxWattsScale, startX, stepX, h);

        if (TotalPowerLine != null)
            TotalPowerLine.Data = BuildPathGeometry(_history, s => s.TotalWatts, MaxWattsScale, startX, stepX, h);
    }

    private static PathGeometry BuildPathGeometry(
        IReadOnlyList<TelemetrySample> history,
        Func<TelemetrySample, double?> valueSelector,
        double maxScale,
        double startX,
        double stepX,
        double h)
    {
        var geometry = new PathGeometry();
        PathFigure? currentSegment = null;

        for (int i = 0; i < history.Count; i++)
        {
            double x = startX + (i * stepX);
            double? val = valueSelector(history[i]);

            if (val.HasValue)
            {
                double clamped = Math.Clamp(val.Value, 0, maxScale);
                double y = (1.0 - clamped / maxScale) * h;
                var point = new Point(x, y);

                if (currentSegment == null)
                {
                    currentSegment = new PathFigure { StartPoint = point, IsFilled = false };
                    geometry.Figures.Add(currentSegment);
                }
                else
                {
                    currentSegment.Segments.Add(new LineSegment(point, isStroked: true));
                }
            }
            else
            {
                currentSegment = null;
            }
        }

        return geometry;
    }

    private void SplSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SplValText != null)
        {
            double spl = Math.Round(SplSlider.Value);
            SplValText.Text = $"{spl} {LocalizationService.Get("Str_Thermal_WattUnit")}";

            if (!_isInitializing && ApuStatusHintText != null)
            {
                double sppt = spl + 10;
                double fppt = spl + 20;
                ApuStatusHintText.Text = LocalizationService.Format("Str_Thermal_HintCalcFmt", spl, sppt, fppt);
            }
        }
    }

    private async void ApplySpl_Click(object sender, RoutedEventArgs e)
    {
        double spl = Math.Round(SplSlider.Value);
        double sppt = spl + 10;
        double fppt = spl + 20;

        bool ok = await _monitor.SetApuPowerAsync(fppt, sppt, spl);
        if (ok) SetActivePresetButton(null);
        if (ApuStatusHintText != null)
        {
            ApuStatusHintText.Text = ok
                ? LocalizationService.Format("Str_Thermal_HintAppliedFmt", spl, sppt, fppt)
                : LocalizationService.Get("Str_Thermal_HintWmiErr");
        }
    }

    private async void ResetApu_Click(object sender, RoutedEventArgs e)
    {
        bool ok = await _monitor.ClearApuPowerAsync();
        if (ok)
        {
            SetActivePresetButton(null);
            _isInitializing = true;
            SplSlider.Value = 45;
            if (SplValText != null) SplValText.Text = $"45 {LocalizationService.Get("Str_Thermal_WattUnit")}";
            _isInitializing = false;
        }

        if (ApuStatusHintText != null)
        {
            ApuStatusHintText.Text = ok
                ? LocalizationService.Get("Str_Thermal_HintResetOk")
                : LocalizationService.Get("Str_Thermal_HintResetErr");
        }
    }

    private async void BtnApuEco_Click(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        SplSlider.Value = 28;
        if (SplValText != null) SplValText.Text = $"28 {LocalizationService.Get("Str_Thermal_WattUnit")}";
        _isInitializing = false;

        bool ok = await _monitor.SetApuPowerAsync(45, 35, 28);
        if (ok) SetActivePresetButton(BtnApuEco);
        if (ApuStatusHintText != null)
        {
            ApuStatusHintText.Text = ok
                ? LocalizationService.Format("Str_Thermal_HintPresetFmt", "Eco APU", 28, 35, 45)
                : LocalizationService.Get("Str_Thermal_HintAcpiErr");
        }
    }

    private async void BtnApuBalanced_Click(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        SplSlider.Value = 45;
        if (SplValText != null) SplValText.Text = $"45 {LocalizationService.Get("Str_Thermal_WattUnit")}";
        _isInitializing = false;

        bool ok = await _monitor.SetApuPowerAsync(65, 54, 45);
        if (ok) SetActivePresetButton(BtnApuBalanced);
        if (ApuStatusHintText != null)
        {
            ApuStatusHintText.Text = ok
                ? LocalizationService.Format("Str_Thermal_HintPresetFmt", LocalizationService.IsEnglish ? "Balanced APU" : "Баланс APU", 45, 54, 65)
                : LocalizationService.Get("Str_Thermal_HintAcpiErr");
        }
    }

    private async void BtnApuTurbo_Click(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        SplSlider.Value = 65;
        if (SplValText != null) SplValText.Text = $"65 {LocalizationService.Get("Str_Thermal_WattUnit")}";
        _isInitializing = false;

        bool ok = await _monitor.SetApuPowerAsync(85, 75, 65);
        if (ok) SetActivePresetButton(BtnApuTurbo);
        if (ApuStatusHintText != null)
        {
            ApuStatusHintText.Text = ok
                ? LocalizationService.Format("Str_Thermal_HintPresetFmt", LocalizationService.IsEnglish ? "Turbo APU" : "Турбо APU", 65, 75, 85)
                : LocalizationService.Get("Str_Thermal_HintAcpiErr");
        }
    }

    private void SetActivePresetButton(Button? btn)
    {
        if (BtnApuEco != null) BtnApuEco.Tag = btn == BtnApuEco ? "Active" : null;
        if (BtnApuBalanced != null) BtnApuBalanced.Tag = btn == BtnApuBalanced ? "Active" : null;
        if (BtnApuTurbo != null) BtnApuTurbo.Tag = btn == BtnApuTurbo ? "Active" : null;
    }
}
