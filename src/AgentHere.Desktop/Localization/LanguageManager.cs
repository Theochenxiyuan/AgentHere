using System.Collections;
using System.Globalization;
using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Desktop.Localization;

internal static class Loc
{
    private static volatile IReadOnlyDictionary<string, string>? _activeTable;

    internal static void SetActiveTable(IReadOnlyDictionary<string, string> table) =>
        _activeTable = table;

    public static string Get(string key)
    {
        var table = _activeTable;
        if (table is not null && table.TryGetValue(key, out var value))
        {
            return value;
        }

        if (System.Windows.Application.Current?.Dispatcher.CheckAccess() == true &&
            System.Windows.Application.Current.TryFindResource(key) is string resourceValue)
        {
            return resourceValue;
        }

        return key;
    }

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}

internal sealed class LanguageManager
{
    private static readonly Uri ZhCnUri = new("pack://application:,,,/AgentHere.Desktop;component/Localization/Strings.zh-CN.xaml", UriKind.Absolute);
    private static readonly Uri EnUsUri = new("pack://application:,,,/AgentHere.Desktop;component/Localization/Strings.en-US.xaml", UriKind.Absolute);

    private string _configuredMode = AppLanguageModes.System;
    private string _effectiveLanguage = AppLanguageModes.ZhCn;
    private bool _hasApplied;
    private ResourceDictionary? _zhCnDictionary;
    private ResourceDictionary? _enUsDictionary;
    private IReadOnlyDictionary<string, string>? _zhCnTable;
    private IReadOnlyDictionary<string, string>? _enUsTable;

    public string ConfiguredMode => _configuredMode;
    public string EffectiveLanguage => _effectiveLanguage;
    public bool IsChinese => AppLanguageModes.IsChinese(_effectiveLanguage);

    public event Action<string>? LanguageChanged;

    public void ApplyMode(string? languageMode)
    {
        _configuredMode = AppLanguageModes.Normalize(languageMode);
        var resolved = AppLanguageModes.ResolveEffectiveLanguage(_configuredMode);
        ApplyResolvedLanguage(resolved, force: !_hasApplied);
    }

    private void ApplyResolvedLanguage(string effectiveLanguage, bool force)
    {
        if (!force && _hasApplied && string.Equals(_effectiveLanguage, effectiveLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _effectiveLanguage = effectiveLanguage;
        _hasApplied = true;
        CoreStrings.CurrentLanguage = effectiveLanguage;

        var isChinese = AppLanguageModes.IsChinese(effectiveLanguage);
        var newDictionary = isChinese
            ? (_zhCnDictionary ??= new ResourceDictionary { Source = ZhCnUri })
            : (_enUsDictionary ??= new ResourceDictionary { Source = EnUsUri });
        var table = isChinese
            ? (_zhCnTable ??= BuildLookupTable(newDictionary))
            : (_enUsTable ??= BuildLookupTable(newDictionary));

        Loc.SetActiveTable(table);

        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            var existingIndex = -1;
            for (var i = 0; i < merged.Count; i++)
            {
                var source = merged[i].Source?.OriginalString;
                if (source is not null &&
                    (source.EndsWith("Strings.zh-CN.xaml", StringComparison.OrdinalIgnoreCase) ||
                     source.EndsWith("Strings.en-US.xaml", StringComparison.OrdinalIgnoreCase)))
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
                merged.Add(newDictionary);
            }
        }

        LanguageChanged?.Invoke(effectiveLanguage);
    }

    private static Dictionary<string, string> BuildLookupTable(ResourceDictionary dictionary)
    {
        var table = new Dictionary<string, string>(dictionary.Count, StringComparer.Ordinal);
        foreach (DictionaryEntry entry in dictionary)
        {
            if (entry.Key is string key && entry.Value is string value)
            {
                table[key] = value;
            }
        }

        return table;
    }
}
