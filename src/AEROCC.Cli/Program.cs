using System.Runtime.InteropServices;
using System.Text;
using AEROCC.Core.Audio;
using AEROCC.Core.Display;
using AEROCC.Core.Gpu;
using AEROCC.Core.Hid;
using AEROCC.Core.Hotkeys;
using AEROCC.Core.Models;
using AEROCC.Core.Radio;
using AEROCC.Core.Touchpad;
using AEROCC.Core.Wmi;

Console.OutputEncoding = Encoding.UTF8;
Console.Title = "AEROCC - Hardware Control PoC (Aero 16 1VH)";

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("============================================================");
Console.WriteLine("    AEROCC - Control Center Proof-of-Concept CLI");
Console.WriteLine("    Platform: Gigabyte Aero 16 (1VH) / AMD Ryzen AI + RTX");
Console.WriteLine("============================================================");
Console.ResetColor();

bool isAdmin = GigabyteWmiClient.IsAdministrator();
if (!isAdmin)
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("[!] Внимание: Консоль запущена БЕЗ прав Администратора.");
    Console.WriteLine("    Прямой доступ к root\\WMI (GB_WMIACPI_*) требует прав Администратора.");
    Console.WriteLine("    Пожалуйста, запустите эту утилиту от имени Администратора!");
    Console.ResetColor();
    Console.WriteLine();
}
else
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("[✓] Права Администратора подтверждены. Доступ к root\\WMI разрешен.");
    Console.ResetColor();
    Console.WriteLine();
}

if (!GigabyteWmiMofRegistrar.EnsureRegistered())
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("[!] ACPI WMI классы (GB_WMIACPI_*) не зарегистрированы в root\\WMI.");
    Console.ResetColor();
}

var client = new GigabyteWmiClient();
var ipcClient = new AEROCC.Core.Ipc.AeroccIpcClient();

// Check IPC connection to background service
var serviceCheck = await ipcClient.SendCommandAsync(new AEROCC.Core.Ipc.IpcMessage { Command = AEROCC.Core.Ipc.IpcConstants.CmdPing }, timeoutMs: 500);
if (serviceCheck.Success)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("[✓] Подключено к фоновой службе AEROCCService по каналу IPC (Named Pipes)!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine("[-] Фоновая служба AEROCCService не запущена (используется прямой доступ).");
    Console.ResetColor();
}

// Initialize USB HID keyboard for Aero 16
bool hidFound = client.Keyboard.Initialize();
if (hidFound)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("[✓] Обнаружен контроллер клавиатуры Aero 16 по шине USB HID (VID: 0x0414)");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.DarkYellow;
    Console.WriteLine("[-] Контроллер клавиатуры USB HID пока не подключен (используется WMI)");
    Console.ResetColor();
}

if (args.Any(a => a.Equals("--probe-fans", StringComparison.OrdinalIgnoreCase)))
{
    await RunFanControlProbeAsync(client);
    return;
}

if (args.Any(a => a.Equals("--test-apu", StringComparison.OrdinalIgnoreCase)))
{
    await RunApuPowerProbeAsync(client);
    return;
}

if (args.Any(a => a.Equals("--status", StringComparison.OrdinalIgnoreCase)))
{
    PowerManager.GetEnergyTelemetry();
    await Task.Delay(350);
    await DisplayCurrentStatusAsync(client, ipcClient);
    return;
}

while (true)
{
    PrintMenu();
    Console.Write("\nВыберите действие [0-13]: ");
    var key = Console.ReadLine()?.Trim();

    try
    {
        switch (key)
        {
            case "1":
                await DisplayCurrentStatusAsync(client, ipcClient);
                break;

            case "2":
                await TestBatteryLimitAsync(client, ipcClient);
                break;

            case "3":
                await TestFanProfileAsync(client, ipcClient);
                break;

            case "4":
                await TestWinKeyLockAsync(client, ipcClient);
                break;

            case "5":
                await TestFnKeyLockAsync(client, ipcClient);
                break;

            case "6":
                RunLiveMonitor(client);
                break;

            case "7":
                RunWmiDiagnostics(client);
                break;

            case "8":
                RunHidDiagnostics(client);
                break;

            case "9":
                await TestIpcServiceAsync(ipcClient);
                break;

            case "10":
                await TestDisplayRefreshRateAsync(ipcClient);
                break;

            case "11":
                await TestKeyboardBacklightAsync(client, ipcClient);
                break;

            case "12":
                await TestGpuControlAsync(client, ipcClient);
                break;

            case "13":
                await TestHotKeySnifferAsync(client, ipcClient);
                break;

            case "0":
            case "exit":
            case "q":
                Console.WriteLine("Выход...");
                return;

            default:
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("Неизвестная команда. Попробуйте снова.");
                Console.ResetColor();
                break;
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"\n[Ошибка выполнения]: {ex.Message}");
        Console.ResetColor();
    }
}

static void PrintMenu()
{
    Console.ForegroundColor = ConsoleColor.DarkCyan;
    Console.WriteLine("\n------------------- МЕНЮ УПРАВЛЕНИЯ -------------------");
    Console.ResetColor();
    Console.WriteLine(" 1. Считать текущее состояние (CPU Temp, Fan RPM, Батарея, Экран, Подсветка)");
    Console.WriteLine(" 2. Установить порог заряда батареи (60% / 80% / 100%)");
    Console.WriteLine(" 3. Переключить профиль вентиляторов (Eco / Normal / Game / Turbo)");
    Console.WriteLine(" 4. Управление блокировкой WinKey (Заблокировать / Разблокировать)");
    Console.WriteLine(" 5. Управление блокировкой FnKey (Заблокировать / Разблокировать)");
    Console.WriteLine(" 6. Запустить живой аппаратный монитор (обновление раз в секунду)");
    Console.WriteLine(" 7. Полная диагностика WMI (опрос всех доступных методов ядра)");
    Console.WriteLine(" 8. Диагностика USB HID клавиатуры");
    Console.WriteLine(" 9. Тест IPC канала к службе AEROCCService (Named Pipes)");
    Console.WriteLine("10. Частота обновления экрана (60 Гц / 165 Гц)");
    Console.WriteLine("11. Управление подсветкой клавиатуры (Яркость, Цвета, RGB, Эффекты)");
    Console.WriteLine("12. Управление видеокартами (GPU / PowerGear: Dynamic / Performance / Eco)");
    Console.WriteLine("13. Интерактивный монитор горячих клавиш и WMI (Sniffer: Fn+F7, GiMATE, Fn+Space, Fn+F4, Fn+F9, Fn+F10)");
    Console.WriteLine(" 0. Выход");
}

static async Task DisplayCurrentStatusAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\n[Опрос оборудования...]");
    HardwareStatus? status = null;
    var ipcResp = await ipc.GetStatusAsync();
    if (ipcResp.Success && ipcResp.Status != null)
    {
        status = ipcResp.Status;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  (Канал: IPC от фоновой службы AEROCCService)");
        Console.ResetColor();
    }
    else
    {
        status = client.GetHardwareStatus();
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine("  (Канал: Прямой доступ к WMI/HID/Display)");
        Console.ResetColor();
    }

    Console.ForegroundColor = ConsoleColor.White;
    Console.WriteLine($"  - Температура CPU:          {FormatReading(status.CpuTemperature, "°C")}");
    Console.WriteLine($"  - Мощность CPU (PKG RAPL):  {status.CpuPowerWatts?.ToString("F1") ?? "Н/Д"} Вт");
    Console.WriteLine($"  - Вентилятор 1 (CPU):       {FormatReading(status.Fan1Rpm, "RPM")}");
    Console.WriteLine($"  - Вентилятор 2 (GPU):       {FormatReading(status.Fan2Rpm, "RPM")}");
    Console.WriteLine($"  - Питание / Батарея:        {(status.IsAcOnline ? "AC" : "DC")}" +
        (status.BatteryDischargeWatts is > 0 ? $" | Разряд: -{status.BatteryDischargeWatts.Value:F1} Вт" :
         status.BatteryChargeWatts is > 0 ? $" | Заряд: +{status.BatteryChargeWatts.Value:F1} Вт" : ""));
    Console.WriteLine($"  - Порог заряда аккумулятора:{status.BatteryChargeLimit}% (Policy: {status.BatteryPolicy})");
    Console.WriteLine($"  - Энергосбережение Windows:  {(status.IsEnergySaverEnabled ? "Вкл" : "Выкл")}");
    Console.WriteLine($"  - WinKey заблокирована:     {FormatBool(status.WinKeyLocked)}");
    Console.WriteLine($"  - FnKey заблокирована:      {FormatBool(status.FnKeyLocked)}");

    if (status.DisplayRefreshRate > 0)
    {
        string supported = status.AvailableRefreshRates.Count > 0
            ? string.Join(", ", status.AvailableRefreshRates.Select(f => $"{f}Hz"))
            : "Н/Д";
        Console.WriteLine($"  - Экран (IPS):              {status.DisplayResolution} @ {status.DisplayRefreshRate} Гц [Доступно: {supported}]");
    }

    if (!string.IsNullOrEmpty(status.BacklightEffect))
    {
        Console.WriteLine($"  - Подсветка клавиатуры:     Яркость {status.BacklightBrightness}%, Цвет: {status.BacklightColor}, Режим: {status.BacklightEffect}");
    }

    if (status.Gpu != null)
    {
        Console.WriteLine($"  - Видеокарта (dGPU):        {status.Gpu.Name}");
        Console.WriteLine($"  - Состояние dGPU:           {status.Gpu.PowerState} (Режим питания: {status.Gpu.PowerMode})");
        if (status.Gpu.PowerState == GpuPowerState.Active)
        {
            Console.WriteLine($"  - Температура GPU:          {status.Gpu.Temperature?.ToString() ?? "Н/Д"} °C");
            Console.WriteLine($"  - Загрузка / Частота ядра:  {status.Gpu.CoreUsage?.ToString() ?? "Н/Д"}% @ {status.Gpu.CoreClockMhz?.ToString() ?? "Н/Д"} МГц");
            Console.WriteLine($"  - Память VRAM:              {status.Gpu.MemoryUsedMb} / {status.Gpu.MemoryTotalMb} МБ");
            Console.WriteLine($"  - Энергопотребление dGPU:   {status.Gpu.PowerWatts?.ToString("F1") ?? "Н/Д"} Вт");
        }
    }

    Console.ResetColor();
}

static string FormatReading(int? value, string unit) =>
    value.HasValue ? $"{value.Value} {unit}" : "Нет данных";

static string FormatBool(bool? val) => val switch
{
    true => "Да (Заблокирована)",
    false => "Нет (Разблокирована)",
    null => "Н/Д"
};

static async Task TestBatteryLimitAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\nВыберите порог заряда аккумулятора:");
    Console.WriteLine(" 1. 60%");
    Console.WriteLine(" 2. 80% (рекомендуемый для сохранения ресурса)");
    Console.WriteLine(" 3. 100% (полный заряд)");
    Console.Write("Выбор: ");
    var input = Console.ReadLine()?.Trim();
    int target = input switch
    {
        "1" => 60,
        "2" => 80,
        "3" => 100,
        _ => 0
    };

    if (target == 0)
    {
        Console.WriteLine("Отмена.");
        return;
    }

    Console.WriteLine($"Установка порога заряда {target}%...");
    var ipcResp = await ipc.SetBatteryLimitAsync(target);
    if (ipcResp.Success)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Порог {target}% успешно установлен через фоновую службу!");
        Console.ResetColor();
    }
    else
    {
        bool ok = client.SetBatteryChargeLimit(target);
        if (ok)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[✓] Порог {target}% установлен напрямую через WMI!");
            Console.ResetColor();
        }
    }

    Thread.Sleep(500);
    int current = client.GetBatteryChargeLimit();
    Console.WriteLine($"Текущий считанный порог из WMI: {current}%");
}

static async Task TestFanProfileAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\nВыберите профиль вентиляторов:");
    Console.WriteLine(" 1. Eco (Тихий / энергосберегающий)");
    Console.WriteLine(" 2. Normal (Сбалансированный)");
    Console.WriteLine(" 3. Game (Игровой / повышенные обороты)");
    Console.WriteLine(" 4. Turbo (Максимальный обдув 100%)");
    Console.Write("Выбор: ");
    var input = Console.ReadLine()?.Trim();
    FanProfile? profile = input switch
    {
        "1" => FanProfile.Eco,
        "2" => FanProfile.Normal,
        "3" => FanProfile.Game,
        "4" => FanProfile.Turbo,
        _ => null
    };

    if (profile == null)
    {
        Console.WriteLine("Отмена.");
        return;
    }

    Console.WriteLine($"Активация профиля {profile.Value}...");
    bool useService = ipc.IsServiceAvailable;
    var response = useService ? await ipc.SetFanProfileAsync(profile.Value) : null;
    bool ok = response?.Success ?? client.SetFanProfile(profile.Value);
    if (!ok)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[!] Не удалось записать профиль {profile.Value}. Состояние EC неизвестно.");
        if (response?.ErrorMessage is { } error)
            Console.WriteLine(error);
        Console.ResetColor();
        return;
    }

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"[✓] WMI принял запись профиля {profile.Value} ({(useService ? "через службу" : "прямой доступ")}).");
    Console.ResetColor();

    // Read the controller after the write, rather than reusing the service's cached status.
    await Task.Delay(500);
    int? ReadFanByte(string method) =>
        int.TryParse(client.InvokeGetMethod(method)?.ToString(), out int val) && val is >= 0 and <= 255 ? val : null;

    int? autoFan = ReadFanByte("GetAutoFanStatus");
    int? fixedFan = ReadFanByte("GetFixedFanStatus");
    int? stepFan = ReadFanByte("GetStepFanStatus");
    int? nvThermal = ReadFanByte("getNvThermalTarget");
    int? fixedSpeed = ReadFanByte("GetFixedFanSpeed");

    Console.WriteLine($"  EC: AutoFan={autoFan?.ToString() ?? "Н/Д"}, FixedFan={fixedFan?.ToString() ?? "Н/Д"}, StepFan={stepFan?.ToString() ?? "Н/Д"}, NvThermal={nvThermal?.ToString() ?? "Н/Д"}, FixedSpeed={fixedSpeed?.ToString() ?? "Н/Д"}%");

    (int Auto, int Fixed, int Step, int? NvThermal, int? FixedSpeed)? expected = profile switch
    {
        FanProfile.Eco => (0, 0, 0, 1, null),
        FanProfile.Normal => (0, 0, 0, 0, null),
        FanProfile.Game => (1, 0, 0, 0, null),
        FanProfile.Turbo => (0, 1, 1, null, 100),
        _ => null
    };

    if (expected is { } exp)
    {
        if (autoFan is null || fixedFan is null || stepFan is null)
        {
            Console.WriteLine($"  Проверка флагов {profile}: часть показаний недоступна.");
        }
        else
        {
            bool match = autoFan == exp.Auto && fixedFan == exp.Fixed && stepFan == exp.Step;
            if (exp.NvThermal.HasValue && nvThermal.HasValue && nvThermal != exp.NvThermal) match = false;
            if (exp.FixedSpeed.HasValue && fixedSpeed.HasValue && fixedSpeed != exp.FixedSpeed) match = false;

            if (match)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  [✓] Флаги EC совпали с ожидаемыми для {profile} (Auto={exp.Auto}, Fixed={exp.Fixed}, Step={exp.Step}).");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"  [!] Флаги EC отличаются от ожидаемых для {profile}: факт {autoFan}/{fixedFan}/{stepFan} (Nv={nvThermal}, Speed={fixedSpeed}), ожидалось {exp.Auto}/{exp.Fixed}/{exp.Step}.");
                Console.ResetColor();
            }
        }
    }

    Console.WriteLine($"  CPU: {FormatReading(client.GetCpuTemperature(), "°C")} | Fan 1: {FormatReading(client.GetFanRpm(1), "RPM")} | Fan 2: {FormatReading(client.GetFanRpm(2), "RPM")}");
}

static async Task TestWinKeyLockAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    bool? current = client.GetWinKeyLock();
    Console.WriteLine($"\n--- УПРАВЛЕНИЕ КЛАВИШЕЙ WIN (WinKey Lock) ---");
    Console.WriteLine($"Текущее состояние: {FormatBool(current)}");
    Console.WriteLine(" 1. Заблокировать (WinKey Lock ON - клавиша Win НЕ нажимается)");
    Console.WriteLine(" 2. Разблокировать (WinKey Lock OFF - клавиша Win активна)");
    Console.WriteLine(" 3. Переключить (Toggle)");
    Console.Write("Выбор [1-3]: ");
    var opt = Console.ReadLine()?.Trim();
    bool? target = opt switch
    {
        "1" => true,
        "2" => false,
        "3" => !(current ?? false),
        _ => null
    };

    if (target == null)
    {
        Console.WriteLine("Отмена.");
        return;
    }

    Console.WriteLine($"Установка WinKey в: {(target.Value ? "Заблокировано" : "Разблокировано")}...");
    var ipcResp = await ipc.SetWinLockAsync(target.Value);
    if (!ipcResp.Success)
    {
        client.SetWinKeyLock(target.Value);
    }

    Thread.Sleep(300);
    bool? verify = client.GetWinKeyLock();
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"[✓] Готово! Состояние после команды: {FormatBool(verify)}");
    Console.ResetColor();
}

static async Task TestFnKeyLockAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    bool? current = client.GetFnKeyLock();
    Console.WriteLine($"\n--- РЕЖИМ FN-КЛАВИШ (Fn Lock / Хоткей Fn + Esc) ---");
    Console.WriteLine($"Текущее состояние: {(current == true ? "Мультимедиа (Fn Lock ON)" : "Стандартные F1-F12 (Fn Lock OFF)")}");
    Console.WriteLine(" 1. Включить Fn Lock (Fn Lock ON - клавиши работают как мультимедиа: громкость, яркость)");
    Console.WriteLine(" 2. Выключить Fn Lock (Fn Lock OFF - клавиши работают как стандартные F1-F12)");
    Console.WriteLine(" 3. Переключить (Toggle)");
    Console.Write("Выбор [1-3]: ");
    var opt = Console.ReadLine()?.Trim();
    bool? target = opt switch
    {
        "1" => true,
        "2" => false,
        "3" => !(current ?? false),
        _ => null
    };

    if (target == null)
    {
        Console.WriteLine("Отмена.");
        return;
    }

    Console.WriteLine($"Установка Fn Lock в: {(target.Value ? "Включен (Lock ON)" : "Выключен (Lock OFF)")}...");
    var ipcResp = await ipc.SetFnLockAsync(target.Value);
    if (!ipcResp.Success)
    {
        client.SetFnKeyLock(target.Value);
    }

    Thread.Sleep(300);
    bool? verify = client.GetFnKeyLock();
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"[✓] Готово! Состояние после команды: {FormatBool(verify)}");
    Console.ResetColor();
}

static async Task TestDisplayRefreshRateAsync(AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\n=== УПРАВЛЕНИЕ ЧАСТОТОЙ ОБНОВЛЕНИЯ ЭКРАНА ===");
    var primary = DisplayManager.GetPrimaryDisplay();
    if (primary == null)
    {
        Console.WriteLine("[x] Не удалось обнаружить основной дисплей.");
        return;
    }

    Console.WriteLine($"  Дисплей:            {primary.DeviceName} ({primary.DeviceString})");
    Console.WriteLine($"  Разрешение:         {primary.CurrentWidth}x{primary.CurrentHeight}");
    Console.WriteLine($"  Текущая частота:    {primary.CurrentFrequency} Гц");
    Console.WriteLine($"  Доступные частоты:  {string.Join(", ", primary.AvailableFrequencies)} Гц");

    Console.WriteLine("\nВыберите режим:");
    Console.WriteLine(" 1. 60 Гц (Энергосбережение / Автономность от батареи)");
    Console.WriteLine(" 2. 165 Гц (Максимальная плавность / Gaming)");
    Console.WriteLine(" 3. Ввести вручную");
    Console.Write("Выбор: ");
    var opt = Console.ReadLine()?.Trim();

    int targetHz = opt switch
    {
        "1" => 60,
        "2" => 165,
        "3" => PromptHz(),
        _ => 0
    };

    static int PromptHz()
    {
        Console.Write("Введите желаемую частоту (Гц): ");
        return int.TryParse(Console.ReadLine(), out int val) ? val : 0;
    }

    if (targetHz <= 0)
    {
        Console.WriteLine("Отмена.");
        return;
    }

    Console.WriteLine($"Переключение экрана на {targetHz} Гц...");

    // Try via IPC first, then fallback to direct DisplayManager
    var ipcResp = await ipc.SetRefreshRateAsync(targetHz);
    bool ok = ipcResp.Success || DisplayManager.SetRefreshRate(targetHz);

    if (ok)
    {
        Thread.Sleep(200);
        var updated = DisplayManager.GetPrimaryDisplay();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Частота экрана успешно изменена! Текущая: {updated?.CurrentFrequency} Гц");
        Console.ResetColor();
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[x] Не удалось переключить экран на {targetHz} Гц.");
        Console.ResetColor();
    }
}

static async Task TestKeyboardBacklightAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\n=== УПРАВЛЕНИЕ ПОДСВЕТКОЙ КЛАВИАТУРЫ ===");
    var status = client.Keyboard.GetBacklightStatus();
    if (status != null)
    {
        Console.WriteLine($"  Текущий режим:  {status.Effect}");
        Console.WriteLine($"  Яркость:        {status.Brightness}%");
        Console.WriteLine($"  Цвет:           {status.Color}");
        Console.WriteLine($"  Скорость:       {status.Speed}");
    }
    else
    {
        Console.WriteLine("  [-] Статус подсветки пока не считан.");
    }

    Console.WriteLine("\nВыберите действие:");
    Console.WriteLine(" 1. Выключить подсветку (0%)");
    Console.WriteLine(" 2. Яркость 25%");
    Console.WriteLine(" 3. Яркость 50%");
    Console.WriteLine(" 4. Яркость 75%");
    Console.WriteLine(" 5. Яркость 100%");
    Console.WriteLine(" 6. Статический цвет: Белый (White)");
    Console.WriteLine(" 7. Статический цвет: Синий (Blue)");
    Console.WriteLine(" 8. Статический цвет: Оранжевый (AERO Orange)");
    Console.WriteLine(" 9. Статический цвет: Красный (Red)");
    Console.WriteLine("10. Эффект: Дыхание (Breathing)");
    Console.WriteLine("11. Эффект: Бегущая радужная волна (Wave Rainbow)");
    Console.WriteLine("12. Эффект: Радужный перелив (Neon Rainbow)");
    Console.WriteLine("13. Пользовательский цвет RGB (например, Бирюзовый / Фиолетовый)");
    Console.Write("Выбор: ");
    var opt = Console.ReadLine()?.Trim();

    switch (opt)
    {
        case "1":
            await SetBrightness(0);
            break;
        case "2":
            await SetBrightness(25);
            break;
        case "3":
            await SetBrightness(50);
            break;
        case "4":
            await SetBrightness(75);
            break;
        case "5":
            await SetBrightness(100);
            break;
        case "6":
            await SetColor(KeyboardColor.White);
            break;
        case "7":
            await SetColor(KeyboardColor.Blue);
            break;
        case "8":
            await SetColor(KeyboardColor.Orange);
            break;
        case "9":
            await SetColor(KeyboardColor.Red);
            break;
        case "10":
            await SetEffect(KeyboardEffect.Breathing);
            break;
        case "11":
            await SetRainbow(KeyboardEffect.Wave);
            break;
        case "12":
            await SetRainbow(KeyboardEffect.Neon);
            break;
        case "13":
            Console.Write("Введите Red (0-255): ");
            byte r = byte.TryParse(Console.ReadLine(), out var rv) ? rv : (byte)0;
            Console.Write("Введите Green (0-255): ");
            byte g = byte.TryParse(Console.ReadLine(), out var gv) ? gv : (byte)255;
            Console.Write("Введите Blue (0-255): ");
            byte b = byte.TryParse(Console.ReadLine(), out var bv) ? bv : (byte)255;
            Console.WriteLine($"Установка RGB: ({r}, {g}, {b})...");
            var rgbResp = await ipc.SetCustomRgbAsync(r, g, b);
            if (!rgbResp.Success) client.Keyboard.SetCustomColor(r, g, b);
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[✓] Пользовательский цвет RGB применен!");
            Console.ResetColor();
            break;
        default:
            Console.WriteLine("Отмена.");
            break;
    }

    async Task SetBrightness(byte percent)
    {
        Console.WriteLine($"Установка яркости {percent}%...");
        var resp = await ipc.SetBacklightBrightnessAsync(percent);
        if (!resp.Success) client.Keyboard.SetBrightness(percent);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Яркость {percent}% установлена!");
        Console.ResetColor();
    }

    async Task SetColor(KeyboardColor color)
    {
        Console.WriteLine($"Установка цвета {color}...");
        var resp = await ipc.SetBacklightColorAsync(color);
        if (!resp.Success) client.Keyboard.SetBacklight(KeyboardEffect.Static, 100, color);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Цвет {color} применен!");
        Console.ResetColor();
    }

    async Task SetEffect(KeyboardEffect effect)
    {
        Console.WriteLine($"Активация эффекта {effect}...");
        var resp = await ipc.SetBacklightEffectAsync(effect);
        if (!resp.Success) client.Keyboard.SetBacklight(effect, 100);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Эффект {effect} включен!");
        Console.ResetColor();
    }

    async Task SetRainbow(KeyboardEffect effect)
    {
        string name = effect == KeyboardEffect.Wave ? "Бегущая радужная волна" : "Радужный перелив (Неон)";
        Console.WriteLine($"Активация радуги: {name}...");
        var resp = await ipc.SetBacklightFullAsync(effect, 100, KeyboardColor.Random, 5, 1);
        if (!resp.Success) client.Keyboard.SetBacklight(effect, 100, KeyboardColor.Random, 5, 1);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] {name} успешно включена!");
        Console.ResetColor();
    }
}

static void RunLiveMonitor(GigabyteWmiClient client)
{
    Console.Clear();
    Console.WriteLine("=== ЖИВОЙ МОНИТОРИНГ ЖЕЛЕЗА (Нажмите любую клавишу для выхода) ===\n");
    while (!Console.KeyAvailable)
    {
        try
        {
            var cpuTemp = client.GetCpuTemperature();
            var fan1 = client.GetFanRpm(1);
            var fan2 = client.GetFanRpm(2);
            int battLimit = client.GetBatteryChargeLimit();
            var gpu = client.Gpu.GetTelemetry();

            string gpuStr = gpu.PowerState == GpuPowerState.Active
                ? $"GPU: {gpu.Temperature,2} °C ({gpu.CoreUsage,2}% | {gpu.PowerWatts,4:F1}W)"
                : $"GPU: {gpu.PowerState}";

            Console.SetCursorPosition(0, 2);
            Console.WriteLine($"[ {DateTime.Now:HH:mm:ss} ] CPU: {FormatReading(cpuTemp, "°C"),-10} | {gpuStr,-25} | Fan 1: {FormatReading(fan1, "RPM"),-10} | Fan 2: {FormatReading(fan2, "RPM"),-10} | Bat: {battLimit,3}%   ");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Ошибка монитора]: {ex.Message}");
            break;
        }

        Thread.Sleep(1000);
    }
    Console.ReadKey(true);
    Console.Clear();
}

static void RunWmiDiagnostics(GigabyteWmiClient client)
{
    Console.WriteLine("\n=== ДИАГНОСТИКА WMI (Пространство root\\WMI) ===");
    var diag = client.RunDiagnostics();
    foreach (var (method, val) in diag)
    {
        if (val != null && !val.ToString()!.StartsWith("Error"))
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  [OK] {method,-25} => {val}");
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"  [--] {method,-25} => {val ?? "null"}");
        }
    }
    Console.ResetColor();
}

static void RunHidDiagnostics(GigabyteWmiClient client)
{
    Console.WriteLine("\n=== ДИАГНОСТИКА USB HID КЛАВИАТУРЫ ===");
    bool connected = client.Keyboard.IsConnected;
    Console.WriteLine($"Статус подключения USB HID: {(connected ? "Подключено" : "Не подключено")}");
    if (!connected)
    {
        connected = client.Keyboard.Initialize();
        Console.WriteLine($"Повторная инициализация: {(connected ? "Успешно" : "Не найдено устройств")}");
    }

    if (connected)
    {
        var fnLock = client.Keyboard.GetFnLock();
        var winLock = client.Keyboard.GetWinLock();
        var blStatus = client.Keyboard.GetBacklightStatus();
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  - HID FnLock:   {FormatBool(fnLock)}");
        Console.WriteLine($"  - HID WinLock:  {FormatBool(winLock)}");
        if (blStatus != null)
        {
            Console.WriteLine($"  - HID Подсветка: {blStatus}");
        }
        Console.ResetColor();
    }
}

static async Task TestIpcServiceAsync(AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\n=== ТЕСТ IPC КАНАЛА (AEROCC.Service) ===");
    Console.WriteLine("Отправка запроса GetStatus через Named Pipe...");
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var resp = await ipc.GetStatusAsync();
    sw.Stop();

    if (resp.Success && resp.Status != null)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[✓] Ответ получен за {sw.ElapsedMilliseconds} мс!");
        Console.ResetColor();
        Console.WriteLine($"  - CPU Temp:     {FormatReading(resp.Status.CpuTemperature, "°C")}");
        Console.WriteLine($"  - Fan 1 (CPU):  {FormatReading(resp.Status.Fan1Rpm, "RPM")}");
        Console.WriteLine($"  - Fan 2 (GPU):  {FormatReading(resp.Status.Fan2Rpm, "RPM")}");
        Console.WriteLine($"  - Battery Limit:{resp.Status.BatteryChargeLimit}%");
        Console.WriteLine($"  - WinKey Lock:  {FormatBool(resp.Status.WinKeyLocked)}");
        Console.WriteLine($"  - FnKey Lock:   {FormatBool(resp.Status.FnKeyLocked)}");
        if (resp.Status.DisplayRefreshRate > 0)
        {
            Console.WriteLine($"  - Display:      {resp.Status.DisplayResolution} @ {resp.Status.DisplayRefreshRate} Гц");
        }
        if (!string.IsNullOrEmpty(resp.Status.BacklightEffect))
        {
            Console.WriteLine($"  - Подсветка:    Яркость {resp.Status.BacklightBrightness}%, Режим: {resp.Status.BacklightEffect}");
        }
        if (resp.Status.Gpu != null)
        {
            Console.WriteLine($"  - GPU:          {resp.Status.Gpu.Name} [{resp.Status.Gpu.PowerState}]");
            if (resp.Status.Gpu.PowerState == GpuPowerState.Active)
            {
                Console.WriteLine($"  - GPU Telemetry:{resp.Status.Gpu.Temperature} °C, {resp.Status.Gpu.CoreUsage}%, {resp.Status.Gpu.PowerWatts:F1}W, {resp.Status.Gpu.MemoryUsedMb}MB VRAM");
            }
        }
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[x] Ошибка IPC: {resp.ErrorMessage ?? "Нет данных"}");
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("    Подсказка: запустите службу в отдельном окне: AEROCC.Service.exe");
        Console.ResetColor();
    }
}

static async Task TestGpuControlAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.WriteLine("\n=== УПРАВЛЕНИЕ ВИДЕОКАРТАМИ (GPU & POWERGEAR) ===");
    var gpu = client.Gpu.GetTelemetry();
    Console.WriteLine($"  Дискретная GPU:     {gpu.Name}");
    Console.WriteLine($"  Встроенная GPU:     {gpu.IntegratedName}");
    Console.WriteLine($"  Текущий статус:     {gpu.PowerState} (Режим: {gpu.PowerMode})");
    if (gpu.PowerState == GpuPowerState.Active)
    {
        Console.WriteLine($"  Температура GPU:    {gpu.Temperature} °C");
        Console.WriteLine($"  Загрузка ядра:      {gpu.CoreUsage}% @ {gpu.CoreClockMhz} МГц");
        Console.WriteLine($"  Память VRAM:        {gpu.MemoryUsedMb} / {gpu.MemoryTotalMb} МБ");
        Console.WriteLine($"  Потребление dGPU:   {gpu.PowerWatts:F1} Вт");
    }

    // Query ACPI PowerGear capability
    int cap = client.GetAiPowerCtlCapability();
    int dispMode = client.GetDisplayMode();
    byte opStatus = client.GetNvPowerOperationStatus();
    Console.WriteLine($"  [WMI ACPI] getAiPowerCtlCapability:        {cap} ({(cap == 1 ? "Поддерживается" : cap == 2 ? "Поддерживается с Boot" : "0 / Не поддерживается")})");
    Console.WriteLine($"  [WMI ACPI] GetPEG2orSG2 (Display MUX):      {dispMode} ({(dispMode == 1 ? "Discrete" : dispMode == 2 ? "MsHybrid" : "Dynamic")})");
    Console.WriteLine($"  [WMI ACPI] GetNvPowerConfigOperationStatus: 0x{opStatus:X2}");

    Console.WriteLine("\nВыберите действие:");
    Console.WriteLine(" 1. Режим Auto (Eco от батареи / Hybrid Optimus от сети [Рекомендуется])");
    Console.WriteLine(" 2. Режим Hybrid (NVIDIA Optimus — RTX всегда доступна)");
    Console.WriteLine(" 3. Режим Eco (Отключить dGPU через ACPI для максимальной экономии батареи)");
    Console.WriteLine(" 4. Тест WMI: Включить dGPU (SetNvPowerConfig Data=4)");
    Console.WriteLine(" 5. Тест WMI: Выключить dGPU (SetNvPowerConfig Data=3)");
    Console.WriteLine(" 6. Принудительный опрос PnP устройств (pnputil /scan-devices)");
    Console.Write("Выбор: ");
    var opt = Console.ReadLine()?.Trim();

    switch (opt)
    {
        case "1":
            await ApplyMode(GpuPowerMode.Dynamic);
            break;
        case "2":
            await ApplyMode(GpuPowerMode.Performance);
            break;
        case "3":
            await ApplyMode(GpuPowerMode.Eco);
            break;
        case "4":
            Console.WriteLine("Отправка WMI SetNvPowerConfig(Data = 4)...");
            bool r4 = client.SetNvPower(true);
            Console.WriteLine($"Результат: {r4}. Запуск сканирования устройств...");
            GpuManager.TriggerPnpRescan();
            break;
        case "5":
            Console.WriteLine("Отправка WMI SetNvPowerConfig(Data = 3)...");
            bool r3 = client.SetNvPower(false);
            Console.WriteLine($"Результат: {r3}. Запуск сканирования устройств...");
            GpuManager.TriggerPnpRescan();
            break;
        case "6":
            Console.WriteLine("Запуск pnputil /scan-devices...");
            GpuManager.TriggerPnpRescan();
            Console.WriteLine("[✓] Запрос отправлен!");
            break;
        default:
            Console.WriteLine("Отмена.");
            break;
    }

    async Task ApplyMode(GpuPowerMode targetMode)
    {
        Console.WriteLine($"Применение режима {targetMode}...");
        var ipcResp = await ipc.SetGpuPowerModeAsync(targetMode);
        if (ipcResp.Success)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[✓] Режим {targetMode} успешно применен через службу!");
            Console.ResetColor();
        }
        else
        {
            bool ok = client.SetGpuPowerMode(targetMode);
            Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
            Console.WriteLine($"[{(ok ? "✓" : "x")}] Режим {targetMode} применен напрямую: {ok}");
            Console.ResetColor();
        }
    }
}

static async Task TestHotKeySnifferAsync(GigabyteWmiClient client, AEROCC.Core.Ipc.AeroccIpcClient ipc)
{
    Console.Clear();
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("================================================================================");
    Console.WriteLine("    ИНТЕРАКТИВНЫЙ МОНИТОР ГОРЯЧИХ КЛАВИШ И СОБЫТИЙ WMI (Aero 16 1VH)");
    Console.WriteLine("================================================================================");
    Console.ResetColor();

    bool fnLock = client.GetFnKeyLock() ?? false;
    bool winLock = client.GetWinKeyLock() ?? false;
    bool touchpad = TouchpadManager.Instance.IsTouchpadEnabled();
    bool airplane = AirplaneModeManager.Instance.IsAirplaneModeActive();
    bool micMute = MicrophoneManager.Instance.GetMute();

    Console.WriteLine("--- ТЕКУЩИЕ СОСТОЯНИЯ ОБОРУДОВАНИЯ ---");
    Console.WriteLine($"  [FnLock]:       {(fnLock ? "ВКЛЮЧЕН (Мультимедиа F1-F12)" : "ВЫКЛЮЧЕН (Стандартные F1-F12)")}");
    Console.WriteLine($"  [WinLock]:      {(winLock ? "Заблокирована (Игровой режим)" : "Разблокирована")}");
    Console.WriteLine($"  [Тачпад]:       {(touchpad ? "Включен" : "Заблокирован")}");
    Console.WriteLine($"  [Режим полета]: {(airplane ? "Включен (Радиосвязь откл.)" : "Выключен")}");
    Console.WriteLine($"  [Микрофон]:     {(micMute ? "ВЫКЛЮЧЕН (Muted)" : "ВКЛЮЧЕН (Active)")}");
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("ИНСТРУКЦИЯ: Нажимайте клавиши на ноутбуке:");
    Console.WriteLine("  * Fn + F7 (или F7 при FnLock) - переключение производительности вентиляторов");
    Console.WriteLine("  * Кнопка GiMATE (Copilot / F23) - открытие AEROCC");
    Console.WriteLine("  * Fn + Space - переключение яркости подсветки");
    Console.WriteLine("  * Fn + F9 - блокировка / разблокировка тачпада");
    Console.WriteLine("  * Fn + F10 - режим полета");
    Console.WriteLine("  * Fn + F4 - выключение микрофона");
    Console.WriteLine("  * Fn + Esc - переключение FnLock");
    Console.WriteLine();
    Console.WriteLine("Для выхода в меню нажмите 'q' или 'Esc'...");
    Console.ResetColor();
    Console.WriteLine("--------------------------------------------------------------------------------");

    var mgr = HotkeyManager.Instance;
    mgr.IsFnLockActive = fnLock;

    void OnKeyIntercepted(object? sender, HotkeyEventArgs e)
    {
        string dir = e.IsKeyDown ? "DOWN" : "UP  ";
        string mods = $"{(e.AltPressed ? "Alt " : "")}{(e.CtrlPressed ? "Ctrl " : "")}{(e.ShiftPressed ? "Shift " : "")}{(e.WinPressed ? "Win " : "")}".Trim();
        if (string.IsNullOrEmpty(mods)) mods = "None";

        string keyDesc = e.VkCode switch
        {
            GlobalHotkeyHook.VK_F23 => "GiMATE / Copilot (VK_F23)",
            GlobalHotkeyHook.VK_F24 => "Touchpad Toggle (VK_F24)",
            GlobalHotkeyHook.VK_FN => "Fn Key (VK_FN 0x83 / Scan=0x6B)",
            GlobalHotkeyHook.VK_F21 => "Airplane Mode (VK_F21 / 0x84)",
            GlobalHotkeyHook.VK_F4 => "F4 (Microphone)",
            GlobalHotkeyHook.VK_F7 => "F7 (Performance)",
            GlobalHotkeyHook.VK_F9 => "F9 (Touchpad)",
            GlobalHotkeyHook.VK_F10 => "F10 (Airplane)",
            GlobalHotkeyHook.VK_SPACE => "Space (Backlight)",
            _ => $"VK=0x{e.VkCode:X2}"
        };

        if (e.IsKeyDown)
        {
            string msg = $"[KEY {dir}] {keyDesc} | Vk=0x{e.VkCode:X2} ({e.VkCode}), Scan=0x{e.ScanCode:X2}, Mods=[{mods}]";
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine(msg);
            Console.ResetColor();
            ThreadPool.QueueUserWorkItem(_ => { try { File.AppendAllText("hotkeys_debug.log", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch {} });
        }
    }

    void OnVendorHid(byte[] bytes)
    {
        string desc = "";
        if (bytes.Length >= 4 && bytes[0] == 4 && bytes[1] == 0)
        {
            desc = bytes[3] switch
            {
                145 => " -> GiMATE Hardware Button (0x91)",
                146 => " -> F4: Microphone Mute (0x92)",
                132 => " -> F7: Fan Profile / Performance (0x84)",
                129 => " -> F9: Touchpad Toggle (0x81)",
                148 => " -> WinLock Toggle (0x94)",
                149 => " -> FnLock Toggle (0x95)",
                150 or 154 => " -> Space: Backlight Cycle (0x9A/0x96)",
                130 or 133 or 138 => " -> F10: Airplane Mode (0x82/0x85)",
                _ => $" -> Vendor Code {bytes[3]} (0x{bytes[3]:X2})"
            };
        }

        string msg = $"[RAW HID ITE] Hex: {BitConverter.ToString(bytes)} | Ints: [{string.Join(", ", bytes)}]{desc}";
        Console.ForegroundColor = ConsoleColor.DarkYellow;
        Console.WriteLine(msg);
        Console.ResetColor();
        ThreadPool.QueueUserWorkItem(_ => { try { File.AppendAllText("hotkeys_debug.log", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch {} });
    }

    void OnWmiRaw(byte[] bytes)
    {
        string msg = $"[WMI ACPI EVENT] Code: {bytes[0]} | Raw Bytes: {BitConverter.ToString(bytes)}";
        Console.ForegroundColor = ConsoleColor.Magenta;
        Console.WriteLine(msg);
        Console.ResetColor();
        ThreadPool.QueueUserWorkItem(_ => { try { File.AppendAllText("hotkeys_debug.log", $"{DateTime.Now:HH:mm:ss.fff} {msg}\n"); } catch {} });
    }

    void OnGimate()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  >> [ДЕЙСТВИЕ] Кнопка GiMATE обнаружена! (Запуск AEROCC)");
        Console.ResetColor();
    }

    void OnPerf()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  >> [ДЕЙСТВИЕ] Переключение профиля производительности (Fn + F7)!");
        Console.ResetColor();
    }

    void OnMic(bool isMuted)
    {
        Console.ForegroundColor = isMuted ? ConsoleColor.Red : ConsoleColor.Green;
        Console.WriteLine($"  >> [ДЕЙСТВИЕ] Микрофон переключен: {(isMuted ? "ВЫКЛЮЧЕН" : "ВКЛЮЧЕН")} (Fn + F4)!");
        Console.ResetColor();
    }

    void OnTouchpad(bool isEnabled)
    {
        Console.ForegroundColor = isEnabled ? ConsoleColor.Green : ConsoleColor.Yellow;
        Console.WriteLine($"  >> [ДЕЙСТВИЕ] Тачпад переключен: {(isEnabled ? "ВКЛЮЧЕН" : "ЗАБЛОКИРОВАН")} (Fn + F9)!");
        Console.ResetColor();
    }

    void OnAirplane(bool isActive)
    {
        Console.ForegroundColor = isActive ? ConsoleColor.Yellow : ConsoleColor.Green;
        Console.WriteLine($"  >> [ДЕЙСТВИЕ] Режим полета переключен: {(isActive ? "ВКЛЮЧЕН" : "ВЫКЛЮЧЕН")} (Fn + F10)!");
        Console.ResetColor();
    }

    void OnBacklight()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  >> [ДЕЙСТВИЕ] Переключение яркости подсветки (Fn + Space)!");
        Console.ResetColor();
    }

    void OnFnLockChanged(bool locked)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  >> [WMI СОБЫТИЕ 201] FnLock изменен: {(locked ? "ВКЛ (Мультимедиа)" : "ВЫКЛ (Стандартные F1-F12)")}");
        Console.ResetColor();
    }

    void OnWinLockChanged(bool locked)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"  >> [WMI СОБЫТИЕ 203] WinLock изменен: {(locked ? "ЗАБЛОКИРОВАНА" : "РАЗБЛОКИРОВАНА")}");
        Console.ResetColor();
    }

    mgr.Hook.SnifferMode = true;
    mgr.Hook.KeyIntercepted += OnKeyIntercepted;
    mgr.RawInput.VendorHidReportReceived += OnVendorHid;
    mgr.WmiListener.RawEventArrived += OnWmiRaw;
    mgr.WmiListener.FnLockChanged += OnFnLockChanged;
    mgr.WmiListener.WinLockChanged += OnWinLockChanged;
    mgr.GimateTriggered += OnGimate;
    mgr.PerformanceCycleTriggered += OnPerf;
    mgr.MicMuteTriggered += OnMic;
    mgr.TouchpadTriggered += OnTouchpad;
    mgr.AirplaneModeTriggered += OnAirplane;
    mgr.BacklightCycleTriggered += OnBacklight;

    mgr.Start();

    try
    {
        while (true)
        {
            while (NativeMsgPump.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1) != 0)
            {
                NativeMsgPump.TranslateMessage(ref msg);
                NativeMsgPump.DispatchMessage(ref msg);
            }

            if (Console.KeyAvailable)
            {
                var k = Console.ReadKey(intercept: true);
                if (k.Key == ConsoleKey.Q || k.Key == ConsoleKey.Escape)
                {
                    break;
                }
            }

            await Task.Delay(10);
        }
    }
    finally
    {
        mgr.Hook.SnifferMode = false;
        mgr.Hook.KeyIntercepted -= OnKeyIntercepted;
        mgr.RawInput.VendorHidReportReceived -= OnVendorHid;
        mgr.WmiListener.RawEventArrived -= OnWmiRaw;
        mgr.WmiListener.FnLockChanged -= OnFnLockChanged;
        mgr.WmiListener.WinLockChanged -= OnWinLockChanged;
        mgr.GimateTriggered -= OnGimate;
        mgr.PerformanceCycleTriggered -= OnPerf;
        mgr.MicMuteTriggered -= OnMic;
        mgr.TouchpadTriggered -= OnTouchpad;
        mgr.AirplaneModeTriggered -= OnAirplane;
        mgr.BacklightCycleTriggered -= OnBacklight;
        mgr.Stop();
        Console.WriteLine("\nСниффер остановлен.");
    }
}

static async Task RunApuPowerProbeAsync(GigabyteWmiClient client)
{
    string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "apu_probe_result.txt");
    var sb = new StringBuilder();

    void Log(string line)
    {
        string tsLine = $"[{DateTime.Now:HH:mm:ss.fff}] {line}";
        Console.WriteLine(tsLine);
        sb.AppendLine(tsLine);
    }

    var initialTemp = client.GetCpuTemperature();
    if (initialTemp is null || client.GetFanRpm(1) is null || client.GetFanRpm(2) is null)
    {
        Log("[!] SAFETY ABORT: CPU temperature or fan RPM unavailable.");
        return;
    }

    PowerManager.GetEnergyTelemetry();
    await Task.Delay(350);
    var initTelemetry = PowerManager.GetEnergyTelemetry();
    bool initialEnergySaver = PowerManager.GetEnergySaverEnabled();
    if (initialEnergySaver)
    {
        PowerManager.SetEnergySaverEnabled(false);
        await Task.Delay(250);
    }
    Log($"=== AEROCC APU POWER LIMIT PROBE START === AC={initTelemetry.IsAcOnline}, InitialES={initialEnergySaver}, ProbeES={PowerManager.GetEnergySaverEnabled()}, Temp={initialTemp}C, IdlePKG={initTelemetry.CpuPackageWatts?.ToString("F1") ?? "n/a"}W");

    using var loadCts = new CancellationTokenSource();
    var loadThreads = new List<Thread>();
    int threads = Math.Max(1, Environment.ProcessorCount);

    void StartCpuLoad()
    {
        for (int i = 0; i < threads; i++)
        {
            int threadIndex = i;
            var worker = new Thread(() =>
            {
                double x = 1.000123 + threadIndex;
                while (!loadCts.Token.IsCancellationRequested)
                {
                    for (int k = 0; k < 50000; k++)
                    {
                        x = Math.Sqrt(x * x + 1.234567) * 0.9999991 + 0.00001;
                        if (x > 1e6) x = 1.0001;
                    }
                }
            })
            {
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
                Name = $"ApuProbeLoad_{threadIndex}"
            };
            worker.Start();
            loadThreads.Add(worker);
        }
    }

    async Task RunPhaseAsync(string name, Func<(bool Ok, string Details)> applyFn, int seconds)
    {
        var (ok, details) = applyFn();
        Log($"--- PHASE {name} ({details}) ---");
        if (!ok)
        {
            Log($"[!] SAFETY ABORT in {name}: WMI write failed.");
            loadCts.Cancel();
            return;
        }

        var samples = new List<double>();
        int hotCount = 0;

        for (int sec = 1; sec <= seconds; sec++)
        {
            await Task.Delay(1000);
            var tel = PowerManager.GetEnergyTelemetry();
            var temp = client.GetCpuTemperature();
            var f1 = client.GetFanRpm(1);
            var f2 = client.GetFanRpm(2);
            if (temp is null || f1 is null || f2 is null)
            {
                Log($"[!] SAFETY ABORT in {name}: CPU temperature or fan RPM unavailable.");
                loadCts.Cancel();
                break;
            }

            double? pkg = tel.CpuPackageWatts;
            if (pkg.HasValue) samples.Add(pkg.Value);

            Log($"  [{name} t={sec:00}s] PKG={pkg?.ToString("F1") ?? "n/a"}W | Temp={temp}C | F1={f1} | F2={f2}");

            if (temp >= 92) hotCount++;
            else hotCount = 0;

            if (hotCount >= 2)
            {
                Log($"[!] SAFETY ABORT in {name}: CPU Temp >= 92C for 2 samples!");
                loadCts.Cancel();
                break;
            }
        }

        if (samples.Count >= 4)
        {
            var burst = samples.Take(Math.Min(4, samples.Count)).ToList();
            var steady = samples.Skip(samples.Count / 2).ToList();
            Log($"  => SUMMARY {name}: BurstMax={burst.Max():F1}W | SteadyAvg={steady.Average():F1}W (Min={steady.Min():F1}W, Max={steady.Max():F1}W)");
        }
    }

    try
    {
        // Pre-spin fans before starting full multi-core load so the heatsink stays cool on AC
        if (!client.SetFanProfile(FanProfile.Turbo))
        {
            Log("[!] SAFETY ABORT: Turbo fan profile write failed.");
            return;
        }
        Log("Pre-spinning Turbo fans (3s) before starting load...");
        await Task.Delay(3000);

        if (client.GetCpuTemperature() is not (< 92)
            || client.GetFanRpm(1) is not (> 0) || client.GetFanRpm(2) is not (> 0))
        {
            Log("[!] SAFETY ABORT: Fresh temperature and both running fans are required before starting load.");
            return;
        }

        StartCpuLoad();
        Log($"Started {threads} BelowNormal dedicated CPU load threads.");

        await RunPhaseAsync("P1_BASELINE_TURBO", () =>
        {
            bool ok = client.SetFanProfile(FanProfile.Turbo);
            return (ok, $"SetFanProfile(Turbo)={ok}");
        }, 10);

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P2_DOUBLE_18_18_18", () =>
            {
                bool ok = client.SetApuPower(18, 18, 18);
                return (ok, $"SetApuPower(18,18,18 double)={ok}");
            }, 10);
        }

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P3_UINT_P1_22_P2_45_P3_65", () =>
            {
                bool r1 = client.InvokeSetMethod("SetApuParameter1", ("Data", 22000u));
                bool r2 = client.InvokeSetMethod("SetApuParameter2", ("Data", 45000u));
                bool r3 = client.InvokeSetMethod("SetApuParameter3", ("Data", 65000u));
                return (r1 && r2 && r3, $"P1=22u:{r1}, P2=45u:{r2}, P3=65u:{r3}");
            }, 12);
        }

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P4_UINT_P1_65_P2_45_P3_22", () =>
            {
                bool r1 = client.InvokeSetMethod("SetApuParameter1", ("Data", 65000u));
                bool r2 = client.InvokeSetMethod("SetApuParameter2", ("Data", 45000u));
                bool r3 = client.InvokeSetMethod("SetApuParameter3", ("Data", 22000u));
                return (r1 && r2 && r3, $"P1=65u:{r1}, P2=45u:{r2}, P3=22u:{r3}");
            }, 12);
        }

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P5_UINT_45_55_65", () =>
            {
                bool r1 = client.InvokeSetMethod("SetApuParameter1", ("Data", 45000u));
                bool r2 = client.InvokeSetMethod("SetApuParameter2", ("Data", 55000u));
                bool r3 = client.InvokeSetMethod("SetApuParameter3", ("Data", 65000u));
                return (r1 && r2 && r3, $"P1=45u:{r1}, P2=55u:{r2}, P3=65u:{r3}");
            }, 10);
        }

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P6A_PRE_OVERWRITE_18W", () =>
            {
                bool ok = client.SetApuPower(18, 18, 18);
                return (ok, $"SetApuPower(18,18,18)={ok}");
            }, 6);
        }

        if (!loadCts.IsCancellationRequested)
        {
            await RunPhaseAsync("P6B_OVERWRITE_BY_FAN_TURBO", () =>
            {
                bool ok = client.SetFanProfile(FanProfile.Turbo);
                return (ok, $"SetFanProfile(Turbo)={ok}");
            }, 8);
        }
    }
    finally
    {
        loadCts.Cancel();
        foreach (var t in loadThreads)
        {
            try { t.Join(500); } catch { }
        }

        // Clear test APU limits from persistence and restore standard OEM operating power
        client.ClearCustomApuLimits();
        client.InvokeSetMethod("SetApuParameter1", ("Data", 65000u));
        client.InvokeSetMethod("SetApuParameter2", ("Data", 54000u));
        client.InvokeSetMethod("SetApuParameter3", ("Data", 45000u));

        bool restored = client.SetFanProfile(FanProfile.Normal);
        if (initialEnergySaver) PowerManager.SetEnergySaverEnabled(true);
        await Task.Delay(1000);
        Log($"--- SetFanProfile(Normal)={restored}, CustomLimitsCleared=true, ES={PowerManager.GetEnergySaverEnabled()}, Temp={client.GetCpuTemperature()}C ---");
        File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8);
        Log($"Probe log saved to: {logPath}");
    }
}

static async Task RunFanControlProbeAsync(GigabyteWmiClient client)
{
    string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fan_probe_result.txt");
    var sb = new StringBuilder();

    void Log(string msg)
    {
        string line = $"[{DateTime.Now:HH:mm:ss.fff}] {msg}";
        Console.WriteLine(line);
        sb.AppendLine(line);
    }

    void DumpState(string tag)
    {
        var cpuT = client.GetCpuTemperature();
        var r1 = client.GetFanRpm(1);
        var r2 = client.GetFanRpm(2);
        var cpuDuty = client.InvokeGetMethod("GetCPUFanDuty");
        var gpuDuty = client.InvokeGetMethod("GetGPUFanDuty");
        var autoSt = client.InvokeGetMethod("GetAutoFanStatus");
        var fixSt = client.InvokeGetMethod("GetFixedFanStatus");
        var fixSpd = client.InvokeGetMethod("GetFixedFanSpeed");
        var stepSt = client.InvokeGetMethod("GetStepFanStatus");
        var adjSt = client.InvokeGetMethod("GetFanAdjustStatus");
        var nvTgt = client.InvokeGetMethod("getNvThermalTarget");
        var nvOp = client.InvokeGetMethod("GetNvPowerConfigOperationStatus");
        var peg = client.InvokeGetMethod("GetPEG2orSG2");
        Log($"[{tag}] T={cpuT}C RPM=({r1},{r2}) Duty=({cpuDuty},{gpuDuty}) Auto={autoSt} Fixed={fixSt} FixSpd={fixSpd} Step={stepSt} Adj={adjSt} NvTgt={nvTgt} NvOp={nvOp} PEG={peg}");
    }

    int? ToInt(object? val) => val == null ? null : Convert.ToInt32(val);

    bool WatchdogTripped(string tag, int r1, int r2, int? cd, int? gd, int maxDuty = 65, int maxRpm = 3900)
    {
        if (r1 > maxRpm || r2 > maxRpm || (cd.HasValue && cd.Value > maxDuty) || (gd.HasValue && gd.Value > maxDuty))
        {
            Log($"  [WATCHDOG ABORT @ {tag}] r=({r1},{r2}) d=({cd},{gd}) > limit(d={maxDuty}, rpm={maxRpm}) -> restoring Normal!");
            client.SetFanFixedStatus(false);
            client.SetStepFanStatus(false);
            client.SetFanAdjustStatus(0);
            client.SetFanProfile(FanProfile.Normal);
            return true;
        }
        return false;
    }

    async Task<bool> SampleFastAsync(string stepName, int samples, int delayMs = 400, int maxDuty = 65, int maxRpm = 3900)
    {
        for (int i = 0; i < samples; i++)
        {
            await Task.Delay(delayMs);
            var r1 = client.GetFanRpm(1);
            var r2 = client.GetFanRpm(2);
            int? cd = ToInt(client.InvokeGetMethod("GetCPUFanDuty"));
            int? gd = ToInt(client.InvokeGetMethod("GetGPUFanDuty"));
            var cpuT = client.GetCpuTemperature();
            Log($"  +{(i + 1) * delayMs}ms [{stepName}] T={cpuT}C RPM=({r1},{r2}) Duty=({cd},{gd})");
            if (cpuT is null || r1 is null || r2 is null)
            {
                Log($"[!] SAFETY ABORT in {stepName}: CPU temperature or fan RPM unavailable.");
                return false;
            }
            if (WatchdogTripped(stepName, r1.Value, r2.Value, cd, gd, maxDuty, maxRpm))
                return false;
        }
        return true;
    }

    Log("=== AEROCC EG61VH Fan & GPU EC Probe Round 3 (Fast Watchdog) Started ===");
    Log($"IsAdmin={GigabyteWmiClient.IsAdministrator()}");

    if (client.GetCpuTemperature() is null || client.GetFanRpm(1) is null || client.GetFanRpm(2) is null)
    {
        Log("[!] SAFETY ABORT: CPU temperature or fan RPM unavailable.");
        return;
    }

    try
    {
        DumpState("INITIAL");

        // Test E1: Step=1 + SetCurrentFanStep(5) (never tested together before)
        Log("--- Test E1: Notify(5), Fixed=0, Step=1, Auto=0, SetCurrentFanStep(5) ---");
        client.SendPfmNotify(5);
        client.SetFanFixedStatus(false);
        client.SetStepFanStatus(true);
        client.SetAutoFanStatus(false);
        client.SetCurrentFanStep(5);
        if (!await SampleFastAsync("StepLvl5", 4, 350, maxDuty: 65, maxRpm: 3900))
            return;
        DumpState("AFTER_StepLvl5");

        // Test E2: Step=1 + Fixed=1 (SetFanMax sequence) with 45% preloaded and Notify(5)
        Log("--- Test E2: Notify(5) + Auto=0 + FixedSpeed=45, Cpu=45, Gpu=45 + Step=1 + Fixed=1 ---");
        client.SetAutoFanStatus(false);
        client.SetNvThermalTarget(0);
        client.SetFixedFanSpeed(45);
        client.SetCpuFanDuty(45);
        client.SetGpuFanDuty(45);
        client.SetStepFanStatus(true);
        client.SetFanFixedStatus(true);
        bool e2Safe = await SampleFastAsync("Step1Fixed45_N5", 10, 200, maxDuty: 62, maxRpm: 3600);
        DumpState("AFTER_E2");

        // Test E3: Exact SetFanMax Notify(3) + Step=1 + Fixed=1, but with 45% preloaded instead of 100%!
        if (e2Safe)
        {
            Log("--- Test E3: Notify(3) + Auto=0 + FixedSpeed=45, Cpu=45, Gpu=45 + Step=1 + Fixed=1 ---");
            client.SendPfmNotify(3);
            client.SetAutoFanStatus(false);
            client.SetNvThermalTarget(0);
            client.SetFixedFanSpeed(45);
            client.SetCpuFanDuty(45);
            client.SetGpuFanDuty(45);
            client.SetStepFanStatus(true);
            client.SetFanFixedStatus(true);
            await SampleFastAsync("Step1Fixed45_N3", 10, 200, maxDuty: 62, maxRpm: 3600);
            DumpState("AFTER_E3");
        }
    }
    finally
    {
        Log("--- Restoring Normal/Auto Fan Control ---");
        client.SetFanFixedStatus(false);
        client.SetStepFanStatus(false);
        client.SetFixedFanSpeed(100);
        client.SetCpuFanDuty(0);
        client.SetGpuFanDuty(0);
        bool restored = client.SetFanProfile(FanProfile.Normal);
        await Task.Delay(1200);
        DumpState(restored ? "NORMAL_WRITE_OK" : "NORMAL_WRITE_FAILED");
        File.WriteAllText(logPath, sb.ToString(), Encoding.UTF8);
        Log($"Probe log saved to: {logPath}");
    }
}

[StructLayout(LayoutKind.Sequential)]
struct NativeMsg
{
    public IntPtr hwnd;
    public uint message;
    public UIntPtr wParam;
    public IntPtr lParam;
    public uint time;
    public int pt_x;
    public int pt_y;
}

static class NativeMsgPump
{
    [DllImport("user32.dll")]
    public static extern int PeekMessage(out NativeMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    public static extern bool TranslateMessage([In] ref NativeMsg lpMsg);

    [DllImport("user32.dll")]
    public static extern IntPtr DispatchMessage([In] ref NativeMsg lpMsg);
}
