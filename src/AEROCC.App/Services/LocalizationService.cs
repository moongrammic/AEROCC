using System.Globalization;
using System.Windows;
using Microsoft.Win32;

namespace AEROCC.App.Services;

public static class LocalizationService
{
    private const string RegSubKey = @"Software\AEROCC";
    private const string RegValueLanguage = "Language";
    private const string DictMarker = "/Resources/Strings.";

    private static string _currentLanguage = "ru";

    public static string CurrentLanguage => _currentLanguage;
    public static bool IsEnglish => string.Equals(_currentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static event Action<string>? LanguageChanged;

    public static void Initialize()
    {
        string saved = LoadSavedLanguage();
        ApplyLanguage(saved, persist: false);
    }

    public static void ToggleLanguage()
    {
        ApplyLanguage(IsEnglish ? "ru" : "en", persist: true);
    }

    public static void SetLanguage(string langCode)
    {
        string normalized = string.Equals(langCode, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
        ApplyLanguage(normalized, persist: true);
    }

    public static string Get(string key, string? fallback = null)
    {
        var app = Application.Current;
        if (app != null && app.TryFindResource(key) is string str)
        {
            return str;
        }
        return fallback ?? key;
    }

    public static string Format(string key, params object[] args)
    {
        string template = Get(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch
        {
            return template;
        }
    }

    private static void ApplyLanguage(string langCode, bool persist)
    {
        _currentLanguage = string.Equals(langCode, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";

        var app = Application.Current;
        if (app != null)
        {
            var dictUri = new Uri($"pack://application:,,,/Resources/Strings.{_currentLanguage}.xaml", UriKind.Absolute);
            var newDict = new ResourceDictionary { Source = dictUri };

            var merged = app.Resources.MergedDictionaries;
            ResourceDictionary? existing = null;
            foreach (var d in merged)
            {
                if (d.Source != null && d.Source.OriginalString.Contains(DictMarker, StringComparison.OrdinalIgnoreCase))
                {
                    existing = d;
                    break;
                }
            }

            if (existing != null)
            {
                int idx = merged.IndexOf(existing);
                merged[idx] = newDict;
            }
            else
            {
                merged.Add(newDict);
            }
        }

        if (persist)
        {
            SaveLanguage(_currentLanguage);
        }

        LanguageChanged?.Invoke(_currentLanguage);
    }

    private static string LoadSavedLanguage()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegSubKey, writable: false);
            if (key?.GetValue(RegValueLanguage) is string lang &&
                (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(lang, "ru", StringComparison.OrdinalIgnoreCase)))
            {
                return lang.ToLowerInvariant();
            }
        }
        catch { }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
            ? "ru"
            : "en";
    }

    private static void SaveLanguage(string langCode)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegSubKey);
            key?.SetValue(RegValueLanguage, langCode, RegistryValueKind.String);
        }
        catch { }
    }
}
