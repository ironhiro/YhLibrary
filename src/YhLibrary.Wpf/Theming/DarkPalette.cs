using System.Windows;

namespace YhLibrary.Wpf.Theming;

public enum DarkPaletteKind
{
    MintBlack,
    Mono,
}

/// <summary>
/// 어두운 화면용 색 묶음. 화면에서는 <c>DynamicResource</c>로 키를 쓰고, 실행 중에는 <see cref="Apply"/>로 통째로 바꾼다.
/// <para>키: Yh.Surface, Yh.SurfaceRaised, Yh.Line, Yh.Track, Yh.Ink, Yh.InkMuted, Yh.Accent, Yh.AccentSoft, Yh.Alert, Yh.AlertSoft.</para>
/// </summary>
public static class DarkPalette
{
    public static Uri GetUri(DarkPaletteKind kind) =>
        new($"pack://application:,,,/YhLibrary.Wpf;component/Theming/Palettes/{kind}.xaml", UriKind.Absolute);

    /// <summary>앞서 넣은 팔레트를 빼고 새 팔레트를 넣는다(팔레트가 없었으면 추가).</summary>
    public static void Apply(ResourceDictionary resources, DarkPaletteKind kind)
    {
        var merged = resources.MergedDictionaries;
        var next = new ResourceDictionary { Source = GetUri(kind) };
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i].Source?.OriginalString.Contains("/Theming/Palettes/", StringComparison.OrdinalIgnoreCase) != true) continue;
            merged[i] = next;
            return;
        }
        merged.Insert(0, next);
    }
}
