using System.Windows;
using AgentHere.Core.Config;
using Microsoft.Win32;

namespace AgentHere.Desktop.UI;

internal sealed class ThemeManager : IDisposable
{
    private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";

    private static readonly Uri DarkThemeUri = new("pack://application:,,,/AgentHere.Desktop;component/Themes/OpenCodeDark.xaml", UriKind.Absolute);
    private static readonly Uri LightThemeUri = new("pack://application:,,,/AgentHere.Desktop;component/Themes/OpenCodeLight.xaml", UriKind.Absolute);

    private string _configuredMode = AppThemeModes.System;
    private bool _isDark = true;
    private bool _hasAppliedTheme;
    private bool _disposed;
    private ResourceDictionary? _darkDictionary;
    private ResourceDictionary? _lightDictionary;

    public bool IsDark => _isDark;
    public string ConfiguredMode => _configuredMode;

    public event Action<bool>? ThemeChanged;

    public ThemeManager()
    {
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void ApplyMode(string? themeMode)
    {
        _configuredMode = AppThemeModes.Normalize(themeMode);
        ApplyResolvedTheme(ResolveIsDark(_configuredMode), force: !_hasAppliedTheme);
    }

    public static bool IsWindowsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath);
            if (key?.GetValue(AppsUseLightThemeValue) is int value)
            {
                return value == 0;
            }
        }
        catch
        {
            // Fall back to dark if registry access fails.
        }

        return true;
    }

    private static bool ResolveIsDark(string mode) => mode switch
    {
        AppThemeModes.Dark => true,
        AppThemeModes.Light => false,
        _ => IsWindowsSystemDark(),
    };

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_disposed || !string.Equals(_configuredMode, AppThemeModes.System, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle))
        {
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && string.Equals(_configuredMode, AppThemeModes.System, StringComparison.OrdinalIgnoreCase))
            {
                ApplyResolvedTheme(IsWindowsSystemDark(), force: false);
            }
        });
    }

    private void ApplyResolvedTheme(bool isDark, bool force)
    {
        if (!force && _hasAppliedTheme && _isDark == isDark)
        {
            return;
        }

        _isDark = isDark;
        _hasAppliedTheme = true;

        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            var newDictionary = isDark
                ? (_darkDictionary ??= new ResourceDictionary { Source = DarkThemeUri })
                : (_lightDictionary ??= new ResourceDictionary { Source = LightThemeUri });

            var existingIndex = -1;
            for (var i = 0; i < merged.Count; i++)
            {
                var source = merged[i].Source?.OriginalString;
                if (source is not null &&
                    (source.EndsWith("OpenCodeDark.xaml", StringComparison.OrdinalIgnoreCase) ||
                     source.EndsWith("OpenCodeLight.xaml", StringComparison.OrdinalIgnoreCase)))
                {
                    existingIndex = i;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                if (!ReferenceEquals(merged[existingIndex], newDictionary))
                {
                    merged[existingIndex] = newDictionary;
                }
            }
            else
            {
                merged.Insert(0, newDictionary);
            }
        }

        ThemeChanged?.Invoke(isDark);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
