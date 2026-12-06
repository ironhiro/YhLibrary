using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YhLibrary.Wpf.Animation;

/// <summary>
/// 화면 움직임(iOS처럼 짧고 부드럽게: 200ms, ease-out cubic) 공용 값과 도우미.
/// <para>Windows 설정에서 애니메이션을 끄면(<see cref="SystemParameters.ClientAreaAnimation"/> = false) 모두 즉시 바뀐다.
/// 템플릿 안 Storyboard가 리소스(기본 키 <c>Motion.Duration</c>)의 길이를 쓰면,
/// <see cref="ApplySystemSetting"/>이 앱 시작 때 그 길이를 0으로 바꾼다.</para>
/// </summary>
public static class Motion
{
    public static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(200);

    /// <summary>페이지 전환: 이전 페이지가 사라지는 시간.</summary>
    public static readonly TimeSpan PageOut = TimeSpan.FromMilliseconds(160);

    /// <summary>페이지 전환: 새 페이지가 나타나는 시간(이전 페이지 그림이 위에서 먼저 빠진다).</summary>
    public static readonly TimeSpan PageIn = TimeSpan.FromMilliseconds(300);

    public static IEasingFunction Ease { get; } = CreateEase();

    /// <summary>시스템이 애니메이션을 허용하는지.</summary>
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    /// <summary>앱 시작 때: 애니메이션이 꺼져 있으면 템플릿용 길이 리소스(<paramref name="durationKey"/>)를 0으로.</summary>
    public static void ApplySystemSetting(ResourceDictionary appResources, string durationKey = "Motion.Duration")
    {
        if (!Enabled) appResources[durationKey] = new Duration(TimeSpan.Zero);
    }

    /// <summary>값을 부드럽게 옮긴다(꺼져 있으면 바로).</summary>
    public static void To(IAnimatable target, DependencyProperty dp, double to, bool animate = true)
    {
        if (!animate || !Enabled)
        {
            target.BeginAnimation(dp, null);
            ((DependencyObject)target).SetValue(dp, to);
            return;
        }
        var a = new DoubleAnimation(to, new Duration(Normal)) { EasingFunction = Ease };
        a.Freeze();
        target.BeginAnimation(dp, a, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>나타날 때 살짝 내려오며 흐려졌다 선명해진다(fade + slide).</summary>
    public static void FadeIn(UIElement element, double fromY = 8) => FadeIn(element, fromY, Normal);

    public static void FadeIn(UIElement element, double fromY, TimeSpan duration, Action? completed = null)
    {
        if (!Enabled)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            completed?.Invoke();
            return;
        }
        var tt = element.RenderTransform as TranslateTransform;
        if (tt is null || tt.IsFrozen)
        {
            tt = new TranslateTransform();
            element.RenderTransform = tt;
        }
        var d = new Duration(duration);
        var fade = new DoubleAnimation(0, 1, d) { EasingFunction = Ease };
        if (completed is not null) fade.Completed += (_, _) => completed();
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, d) { EasingFunction = Ease });
    }

    /// <summary>
    /// true면 보이게 될 때마다 <see cref="FadeIn"/>(탭 내용, 펼침 줄 아래 내용).
    /// 높이 애니메이션은 목록이 길 때 비싸서 흐려짐 + 6px 미끄러짐으로 대신한다.
    /// </summary>
    public static readonly DependencyProperty FadeOnShowProperty = DependencyProperty.RegisterAttached(
        "FadeOnShow", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFadeOnShowChanged));

    public static bool GetFadeOnShow(DependencyObject d) => (bool)d.GetValue(FadeOnShowProperty);
    public static void SetFadeOnShow(DependencyObject d, bool value) => d.SetValue(FadeOnShowProperty, value);

    private static void OnFadeOnShowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.IsVisibleChanged -= OnVisibleChanged;
        if (e.NewValue is true) el.IsVisibleChanged += OnVisibleChanged;
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is UIElement el) FadeIn(el, -6);
    }

    private static IEasingFunction CreateEase()
    {
        var e = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.Freeze();
        return e;
    }
}
