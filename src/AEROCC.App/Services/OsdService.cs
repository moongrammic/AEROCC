using System.Windows.Media;
using AEROCC.App.Views;
using AEROCC.Core.Models;
using Wpf.Ui.Controls;

namespace AEROCC.App.Services;

public class OsdService
{
    private static OsdService? _instance;
    public static OsdService Instance => _instance ??= new OsdService();

    private OsdWindow? _window;

    public void Initialize()
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;

        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.Invoke(Initialize);
            return;
        }

        if (_window == null)
        {
            _window = new OsdWindow();
        }
    }

    private void PostNotification(string title, string message, SymbolRegular symbol, Color accentColor)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;

        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.BeginInvoke(() => PostNotification(title, message, symbol, accentColor));
            return;
        }

        if (_window == null)
        {
            _window = new OsdWindow();
        }

        _window.ShowNotification(title, message, symbol, accentColor);
    }

    public void ShowWinLock(bool locked)
    {
        if (locked)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_WinKey"),
                LocalizationService.Get("Str_Osd_WinLocked"),
                SymbolRegular.LockClosed24,
                Color.FromRgb(255, 170, 0));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_WinKey"),
                LocalizationService.Get("Str_Osd_WinUnlocked"),
                SymbolRegular.LockOpen24,
                Color.FromRgb(46, 229, 157));
        }
    }

    public void ShowFnLock(bool locked)
    {
        if (locked)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_FnMode"),
                LocalizationService.Get("Str_Osd_FnMedia"),
                SymbolRegular.Speaker224,
                Color.FromRgb(0, 210, 255));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_FnMode"),
                LocalizationService.Get("Str_Osd_FnStandard"),
                SymbolRegular.Keyboard24,
                Color.FromRgb(46, 229, 157));
        }
    }

    public void ShowFanProfile(FanProfile profile)
    {
        var (name, color, symbol) = profile switch
        {
            FanProfile.Eco => (LocalizationService.Get("Str_Osd_FanEco"), Color.FromRgb(46, 229, 157), SymbolRegular.LeafOne24),
            FanProfile.Normal => (LocalizationService.Get("Str_Osd_FanNormal"), Color.FromRgb(0, 180, 255), SymbolRegular.CheckmarkCircle24),
            FanProfile.Game => (LocalizationService.Get("Str_Osd_FanGame"), Color.FromRgb(255, 150, 0), SymbolRegular.Games24),
            FanProfile.Turbo => (LocalizationService.Get("Str_Osd_FanTurbo"), Color.FromRgb(255, 60, 60), SymbolRegular.WeatherBlowingSnow24),
            _ => (profile.ToString(), Color.FromRgb(200, 200, 200), SymbolRegular.Settings24)
        };

        PostNotification(LocalizationService.Get("Str_Osd_FanTitle"), name, symbol, color);
    }

    public void ShowRefreshRate(int hz)
    {
        Color col = hz >= 120 ? Color.FromRgb(180, 100, 255) : Color.FromRgb(0, 200, 255);
        PostNotification(
            LocalizationService.Get("Str_Osd_RefreshTitle"),
            LocalizationService.Format("Str_Osd_RefreshFmt", hz),
            SymbolRegular.Desktop24,
            col);
    }

    public void ShowBatteryLimit(int percent)
    {
        PostNotification(
            LocalizationService.Get("Str_Osd_BatteryTitle"),
            $"{percent}%",
            SymbolRegular.BatteryCharge24,
            Color.FromRgb(46, 229, 157));
    }

    public void ShowGpuMode(AEROCC.Core.Gpu.GpuPowerMode mode)
    {
        string title = LocalizationService.Get("Str_Osd_GpuTitle");
        var (desc, color, symbol) = mode switch
        {
            AEROCC.Core.Gpu.GpuPowerMode.Dynamic => (LocalizationService.Get("Str_Osd_GpuAuto"), Color.FromRgb(0, 180, 255), SymbolRegular.ArrowSync24),
            AEROCC.Core.Gpu.GpuPowerMode.Performance => (LocalizationService.Get("Str_Osd_GpuHybrid"), Color.FromRgb(255, 120, 0), SymbolRegular.Flash24),
            AEROCC.Core.Gpu.GpuPowerMode.Eco => (LocalizationService.Get("Str_Osd_GpuEco"), Color.FromRgb(46, 229, 157), SymbolRegular.LeafOne24),
            _ => (mode.ToString(), Color.FromRgb(200, 200, 200), SymbolRegular.DeviceEq24)
        };

        PostNotification(title, desc, symbol, color);
    }

    public void ShowGpuAutoSwitch(bool rtxEnabled)
    {
        if (rtxEnabled)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_GpuAutoAcTitle"),
                LocalizationService.Get("Str_Osd_GpuAutoAcDesc"),
                SymbolRegular.Flash24,
                Color.FromRgb(0, 180, 255));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_GpuAutoBatTitle"),
                LocalizationService.Get("Str_Osd_GpuAutoBatDesc"),
                SymbolRegular.LeafOne24,
                Color.FromRgb(46, 229, 157));
        }
    }

    public void ShowTouchpad(bool enabled)
    {
        if (enabled)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_TouchpadTitle"),
                LocalizationService.Get("Str_Osd_TouchpadOn"),
                SymbolRegular.Cursor24,
                Color.FromRgb(46, 229, 157));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_TouchpadTitle"),
                LocalizationService.Get("Str_Osd_TouchpadOff"),
                SymbolRegular.LockClosed24,
                Color.FromRgb(255, 170, 0));
        }
    }

    public void ShowAirplaneMode(bool enabled)
    {
        if (enabled)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_AirplaneTitle"),
                LocalizationService.Get("Str_Osd_AirplaneOn"),
                SymbolRegular.Airplane24,
                Color.FromRgb(255, 170, 0));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_AirplaneTitle"),
                LocalizationService.Get("Str_Osd_AirplaneOff"),
                SymbolRegular.AirplaneTakeOff24,
                Color.FromRgb(46, 229, 157));
        }
    }

    public void ShowMicrophone(bool muted)
    {
        if (muted)
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_MicTitle"),
                LocalizationService.Get("Str_Osd_MicMuted"),
                SymbolRegular.MicOff24,
                Color.FromRgb(255, 70, 70));
        }
        else
        {
            PostNotification(
                LocalizationService.Get("Str_Osd_MicTitle"),
                LocalizationService.Get("Str_Osd_MicActive"),
                SymbolRegular.Mic24,
                Color.FromRgb(46, 229, 157));
        }
    }

    public void ShowBacklight(int percent)
    {
        PostNotification(
            LocalizationService.Get("Str_Osd_BacklightTitle"),
            percent > 0 ? $"{percent}%" : LocalizationService.Get("Str_Osd_BacklightOff"),
            SymbolRegular.WeatherSunny24,
            Color.FromRgb(0, 210, 255));
    }
}
