using AEROCC.Core.Models;
using HidSharp;
using Microsoft.Win32;

namespace AEROCC.Core.Hid;

public class GigabyteKeyboardClient
{
    private const int GigabyteVid = 0x0414;
    private const string LightingRegPath = @"Software\Microsoft\Lighting";
    private const string LightingDevicesRegPath = @"Software\Microsoft\Lighting\Devices";
    private HidDevice? _keyboardDevice;

    private KeyboardEffect _lastEffect = KeyboardEffect.Static;
    private KeyboardColor _lastColor = KeyboardColor.White;
    private byte _lastSpeed = 5;
    private byte _lastDirection = 1;
    private byte _lastBrightness = 100;
    private (byte R, byte G, byte B)? _lastCustomRgb;

    private readonly object _lock = new();

    public bool IsConnected => _keyboardDevice != null;
    public byte LastBrightness => _lastBrightness;
    public KeyboardEffect LastEffect => _lastEffect;
    public KeyboardColor LastColor => _lastColor;
    public (byte R, byte G, byte B)? LastCustomRgb => _lastCustomRgb;

    /// <summary>
    /// Detects whether Windows 11 Dynamic Lighting (HID LampArray on MI_04) is actively
    /// enabled for this Gigabyte keyboard, which overrides vendor HID backlight effects on MI_03.
    /// </summary>
    public static bool IsWindowsDynamicLightingBlocking()
    {
        try
        {
            using var rootKey = Registry.CurrentUser.OpenSubKey(LightingRegPath, writable: false);
            if (rootKey == null) return false;

            int globalEnabled = Convert.ToInt32(rootKey.GetValue("AmbientLightingEnabled", 0));
            if (globalEnabled == 0) return false;

            using var devicesKey = Registry.CurrentUser.OpenSubKey(LightingDevicesRegPath, writable: false);
            if (devicesKey == null) return false;

            foreach (string subName in devicesKey.GetSubKeyNames())
            {
                if (!subName.Contains("VID_0414", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var devKey = devicesKey.OpenSubKey(subName, writable: false);
                if (devKey != null)
                {
                    int devEnabled = Convert.ToInt32(devKey.GetValue("AmbientLightingEnabled", 1));
                    if (devEnabled != 0)
                        return true;
                }
            }
        }
        catch
        {
            // Registry check is best-effort (e.g. returns false in Session 0)
        }

        return false;
    }

    /// <summary>
    /// Disables Windows 11 Dynamic Lighting for the Gigabyte keyboard device in HKCU
    /// and attempts to switch its HID LampArray interface back to AutonomousMode = 1.
    /// </summary>
    public static bool DisableWindowsDynamicLightingForKeyboard()
    {
        bool changed = false;
        try
        {
            using var devicesKey = Registry.CurrentUser.OpenSubKey(LightingDevicesRegPath, writable: true);
            if (devicesKey != null)
            {
                foreach (string subName in devicesKey.GetSubKeyNames())
                {
                    if (!subName.Contains("VID_0414", StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var devKey = devicesKey.OpenSubKey(subName, writable: true);
                    if (devKey != null)
                    {
                        devKey.SetValue("AmbientLightingEnabled", 0, RegistryValueKind.DWord);
                        changed = true;
                    }
                }
            }

            if (!changed)
            {
                using var rootKey = Registry.CurrentUser.OpenSubKey(LightingRegPath, writable: true);
                if (rootKey != null)
                {
                    rootKey.SetValue("AmbientLightingEnabled", 0, RegistryValueKind.DWord);
                    changed = true;
                }
            }
        }
        catch
        {
            // Ignore registry permission errors
        }

        bool autonomousOk = TrySetLampArrayAutonomousMode(true);
        return changed || autonomousOk;
    }

    /// <summary>
    /// Best-effort HID LampArray Control Report (UsagePage 0x0059, Report ID 0x06) to restore
    /// keyboard firmware autonomous control when Windows Dynamic Lighting is disabled.
    /// </summary>
    public static bool TrySetLampArrayAutonomousMode(bool autonomous = true)
    {
        try
        {
            var devices = DeviceList.Local.GetHidDevices(GigabyteVid);
            foreach (var dev in devices)
            {
                try
                {
                    if (!dev.DevicePath.Contains("mi_04", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (dev.TryOpen(out var stream))
                    {
                        using (stream)
                        {
                            // Standard HID LampArray Control Report: Report ID = 0x06, AutonomousMode = 0/1
                            byte[] report = [0x06, (byte)(autonomous ? 1 : 0)];
                            stream.SetFeature(report);
                            return true;
                        }
                    }
                }
                catch
                {
                    // Device may be exclusively held by Windows LampArray service while enabled
                }
            }
        }
        catch
        {
            // Ignore enumeration errors
        }

        return false;
    }

    public bool Initialize()
    {
        lock (_lock)
        {
            try
            {
                var devices = DeviceList.Local.GetHidDevices(GigabyteVid);
                foreach (var dev in devices)
                {
                    try
                    {
                        // Aero 16 keyboard controller feature report is exactly 9 bytes (mi_03)
                        if (dev.GetMaxFeatureReportLength() == 9)
                        {
                            if (TestKeyboardDevice(dev))
                            {
                                _keyboardDevice = dev;
                                return true;
                            }
                        }
                    }
                    catch
                    {
                        // Ignore and try next device
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HID Error] Failed to enumerate HID devices: {ex.Message}");
            }

            return false;
        }
    }

    private bool TryOpenStream(out HidStream? stream)
    {
        stream = null;
        if (_keyboardDevice != null && _keyboardDevice.TryOpen(out stream))
        {
            return true;
        }

        // Previous device handle invalid (e.g. sleep/reconnect), re-initialize
        _keyboardDevice = null;
        if (Initialize() && _keyboardDevice != null && _keyboardDevice.TryOpen(out stream))
        {
            return true;
        }

        return false;
    }

    private static bool TestKeyboardDevice(HidDevice dev)
    {
        if (!dev.TryOpen(out var stream)) return false;
        using (stream)
        {
            try
            {
                byte[] report = new byte[9];
                report[0] = 0;
                report[1] = 128; // 0x80 ping command
                byte sum = 0;
                for (int i = 1; i <= 7; i++) sum += report[i];
                report[8] = (byte)(255 - sum);

                stream.SetFeature(report);
                Thread.Sleep(20);

                byte[] response = new byte[9];
                response[0] = 0;
                stream.GetFeature(response);
                return response[1] == 128;
            }
            catch
            {
                return false;
            }
        }
    }

    // Read addresses have high bit set: 142 (0x8E) for FnLock, 143 (0x8F) for WinLock
    // Write addresses: 14 (0x0E) for FnLock, 15 (0x0F) for WinLock
    public bool? GetFnLock() => QueryStatus(142);
    public bool SetFnLock(bool locked) => SendCommand(14, locked);

    public bool? GetWinLock() => QueryStatus(143);
    public bool SetWinLock(bool locked) => SendCommand(15, locked);

    public KeyboardBacklightStatus? GetBacklightStatus()
    {
        lock (_lock)
        {
            if (!TryOpenStream(out var stream) || stream == null) return null;

            using (stream)
            {
                try
                {
                    byte[] report = new byte[9];
                    report[0] = 0;
                    report[1] = 136; // 0x88 query light effect zone RGB
                    report[2] = 2;
                    byte sum = 0;
                    for (int i = 1; i <= 7; i++) sum += report[i];
                    report[8] = (byte)(255 - sum);

                    stream.SetFeature(report);
                    Thread.Sleep(25);

                    byte[] response = new byte[9];
                    response[0] = 0;
                    stream.GetFeature(response);

                    byte br = (byte)Math.Clamp(response[5] * 2, 0, 100);
                    byte uiSpeed = (byte)Math.Clamp(11 - response[4], 1, 10);
                    _lastBrightness = br;
                    _lastEffect = (KeyboardEffect)response[3];
                    _lastSpeed = uiSpeed;
                    _lastColor = (KeyboardColor)response[6];
                    _lastDirection = response[7];

                    return new KeyboardBacklightStatus
                    {
                        Effect = _lastEffect,
                        Speed = _lastSpeed,
                        Brightness = br,
                        Color = _lastColor,
                        Direction = _lastDirection
                    };
                }
                catch (Exception ex)
                {
                    _keyboardDevice = null;
                    Console.WriteLine($"[HID Backlight Query Error]: {ex.Message}");
                    return null;
                }
            }
        }
    }

    public bool SetBacklight(KeyboardEffect effect, byte brightnessPercent, KeyboardColor color = KeyboardColor.White, byte speed = 5, byte direction = 1)
    {
        lock (_lock)
        {
            // PID_8104 (IT8298) firmware supports patterns 1..5 (Static, Breathing, Wave/ColorCycle, Neon/RgbPulse, Sunset/CyclePulse).
            KeyboardEffect hwEffect = effect is KeyboardEffect.Static or KeyboardEffect.Breathing or KeyboardEffect.Wave or KeyboardEffect.Neon or KeyboardEffect.Sunset
                ? effect
                : KeyboardEffect.Static;
            byte clampedSpeed = (byte)Math.Clamp((int)speed, 1, 10);
            byte hwSpeed = (byte)Math.Clamp(11 - clampedSpeed, 1, 10);

            _lastEffect = hwEffect;
            _lastBrightness = brightnessPercent;
            _lastColor = color;
            _lastSpeed = clampedSpeed;
            _lastDirection = direction;

            if (!TryOpenStream(out var stream) || stream == null) return false;

            using (stream)
            {
                try
                {
                    byte hwBrightness = (byte)Math.Clamp(brightnessPercent / 2, 0, 50);

                    byte[] report = new byte[9];
                    report[0] = 0;
                    report[1] = 8; // 0x08 command: set light effect
                    report[2] = 0; // sync
                    report[3] = (byte)hwEffect;
                    report[4] = hwSpeed;
                    report[5] = hwBrightness;
                    report[6] = (byte)color;
                    report[7] = direction;

                    byte sum = 0;
                    for (int i = 1; i <= 7; i++) sum += report[i];
                    report[8] = (byte)(255 - sum);

                    stream.SetFeature(report);
                    Thread.Sleep(20);
                    return true;
                }
                catch (Exception ex)
                {
                    _keyboardDevice = null;
                    Console.WriteLine($"[HID SetBacklight Error]: {ex.Message}");
                    return false;
                }
            }
        }
    }

    public bool SetBrightness(byte brightnessPercent)
    {
        if (_lastColor == KeyboardColor.Custom && _lastCustomRgb is { } rgb)
        {
            return SetCustomColor(rgb.R, rgb.G, rgb.B, brightnessPercent, _lastEffect, _lastSpeed, _lastDirection);
        }

        return SetBacklight(_lastEffect, brightnessPercent, _lastColor, _lastSpeed, _lastDirection);
    }

    public bool SetCustomColor(
        byte r,
        byte g,
        byte b,
        byte brightnessPercent = 100,
        KeyboardEffect effect = KeyboardEffect.Static,
        byte speed = 5,
        byte direction = 1)
    {
        lock (_lock)
        {
            KeyboardEffect hwEffect = effect is KeyboardEffect.Static or KeyboardEffect.Breathing or KeyboardEffect.Wave or KeyboardEffect.Neon or KeyboardEffect.Sunset
                ? effect
                : KeyboardEffect.Static;
            byte clampedSpeed = (byte)Math.Clamp((int)speed, 1, 10);
            byte hwSpeed = (byte)Math.Clamp(11 - clampedSpeed, 1, 10);

            _lastBrightness = brightnessPercent;
            _lastEffect = hwEffect;
            _lastColor = KeyboardColor.Custom;
            _lastSpeed = clampedSpeed;
            _lastDirection = direction;
            _lastCustomRgb = (r, g, b);

            if (!TryOpenStream(out var stream) || stream == null) return false;

            using (stream)
            {
                try
                {
                    // 1. Write custom RGB color into slot 1 via command 0x14 (20)
                    // Official Gigabyte RgbLaptop protocol for VID_0414 PID_8104: byte[3] = 1, [4]=R, [5]=G, [6]=B
                    byte[] report = new byte[9];
                    report[0] = 0;
                    report[1] = 20; // 0x14
                    report[2] = 0;
                    report[3] = 1;  // Custom color slot 1
                    report[4] = r;
                    report[5] = g;
                    report[6] = b;
                    report[7] = 0;

                    byte sum = 0;
                    for (int i = 1; i <= 7; i++) sum += report[i];
                    report[8] = (byte)(255 - sum);

                    stream.SetFeature(report);
                    Thread.Sleep(25);

                    // 2. Apply effect (1..5) with clr_idx = 9 (Custom RGB slot) via command 0x08
                    byte hwBrightness = (byte)Math.Clamp(brightnessPercent / 2, 0, 50);
                    byte[] effReport = new byte[9];
                    effReport[0] = 0;
                    effReport[1] = 8;
                    effReport[2] = 0;
                    effReport[3] = (byte)hwEffect;
                    effReport[4] = hwSpeed;
                    effReport[5] = hwBrightness;
                    effReport[6] = (byte)KeyboardColor.Custom; // 9 = Custom RGB
                    effReport[7] = direction;

                    byte effSum = 0;
                    for (int i = 1; i <= 7; i++) effSum += effReport[i];
                    effReport[8] = (byte)(255 - effSum);

                    stream.SetFeature(effReport);
                    Thread.Sleep(25);
                    return true;
                }
                catch (Exception ex)
                {
                    _keyboardDevice = null;
                    Console.WriteLine($"[HID SetCustomColor Error]: {ex.Message}");
                    return false;
                }
            }
        }
    }

    private bool? QueryStatus(byte address)
    {
        lock (_lock)
        {
            if (!TryOpenStream(out var stream) || stream == null) return null;

            using (stream)
            {
                try
                {
                    byte[] report = new byte[9];
                    report[0] = 0;
                    report[1] = address;
                    byte sum = 0;
                    for (int i = 1; i <= 7; i++) sum += report[i];
                    report[8] = (byte)(255 - sum);

                    stream.SetFeature(report);
                    Thread.Sleep(20);

                    byte[] response = new byte[9];
                    response[0] = 0;
                    stream.GetFeature(response);
                    return response[2] != 0;
                }
                catch (Exception ex)
                {
                    _keyboardDevice = null;
                    Console.WriteLine($"[HID Query Error] Address {address}: {ex.Message}");
                    return null;
                }
            }
        }
    }

    private bool SendCommand(byte address, bool value)
    {
        lock (_lock)
        {
            if (!TryOpenStream(out var stream) || stream == null) return false;

            using (stream)
            {
                try
                {
                    byte[] report = new byte[9];
                    report[0] = 0;
                    report[1] = address;
                    report[2] = (byte)(value ? 1 : 0);
                    byte sum = 0;
                    for (int i = 1; i <= 7; i++) sum += report[i];
                    report[8] = (byte)(255 - sum);

                    stream.SetFeature(report);
                    Thread.Sleep(50);
                    return true;
                }
                catch (Exception ex)
                {
                    _keyboardDevice = null;
                    Console.WriteLine($"[HID Send Error] Address {address}: {ex.Message}");
                    return false;
                }
            }
        }
    }
}
