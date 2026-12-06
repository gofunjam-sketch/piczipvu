using System;
using System.Linq;
using System.Windows;

namespace PicZipVu;

/// <summary>응용 프로그램 테마 리소스(Modern Light/Dark)를 동적으로 적용합니다.</summary>
public static class AppThemeResources
{
    /// <summary>지정된 테마를 응용 프로그램 리소스 사전에 적용합니다.</summary>
    /// <param name="theme">"light" 또는 "dark" 테마 문자열입니다. null이거나 다른 값이면 dark로 처리됩니다.</param>
    public static void Apply(string? theme)
    {
        var resolved = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        var themeUri = new Uri(
            $"pack://application:,,,/PicZipVu;component/Themes/Modern.{resolved}.xaml",
            UriKind.Absolute);

        var app = Application.Current;
        if (app == null)
        {
            return;
        }

        var dictionaries = app.Resources.MergedDictionaries;

        for (int i = dictionaries.Count - 1; i >= 0; i--)
        {
            var source = dictionaries[i].Source?.ToString() ?? string.Empty;
            if (source.Contains("/Themes/Modern.", StringComparison.OrdinalIgnoreCase))
            {
                dictionaries.RemoveAt(i);
            }
        }

        if (!dictionaries.Any(d => UriEquals(d.Source, themeUri)))
        {
            dictionaries.Add(new ResourceDictionary { Source = themeUri });
        }
    }

    /// <summary>두 URI가 동일한지 대소문자를 무시하고 비교합니다.</summary>
    /// <param name="a">비교할 첫 번째 URI입니다. null일 수 있습니다.</param>
    /// <param name="b">비교할 두 번째 URI입니다.</param>
    /// <returns>두 URI가 같으면 true입니다.</returns>
    private static bool UriEquals(Uri? a, Uri b)
    {
        if (a is null) return false;
        return string.Equals(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}


