using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MhwSave.App;

/// <summary>
/// 给列表/卡片里的 Image 用的附加属性：绑定图标键后，如果图标还没解码，先留空让控件完成首帧，
/// 再在后台线程解码，最后在 UI 线程按约 25ms 一批回填（避免每张图完成就触发一次重新布局/渲染）。
/// 已经解码过的图标（冻结位图）直接赋值，不再走后台队列。
/// </summary>
public static class AsyncIcon
{
    private readonly record struct Pending(Image Image, string Key, BitmapSource? Bitmap);

    private static readonly ConcurrentQueue<Pending> PendingAssignments = new();
    private static DispatcherTimer? _timer;
    private static int _outstanding;

    public static readonly DependencyProperty KeyProperty =
        DependencyProperty.RegisterAttached(
            "Key",
            typeof(string),
            typeof(AsyncIcon),
            new PropertyMetadata(null, OnKeyChanged));

    public static string? GetKey(DependencyObject obj) => (string?)obj.GetValue(KeyProperty);

    public static void SetKey(DependencyObject obj, string? value) => obj.SetValue(KeyProperty, value);

    private static void OnKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image) return;
        string key = e.NewValue as string ?? "";
        if (key.Length == 0)
        {
            image.Source = null;
            return;
        }

        // 已经解码过的图标直接复用冻结位图（不先清空，避免列表容器复用时闪烁）
        if (IconProvider.TryGetLoaded(key, out var cached))
        {
            image.Source = cached;
            return;
        }

        // 未解码：先清掉旧图（虚拟化回收容器时不能留着上一张卡片的图标），后台解码后批量回填
        image.Source = null;
        var dispatcher = image.Dispatcher;
        Interlocked.Increment(ref _outstanding);
        StartTimer(dispatcher);
        _ = LoadAndEnqueueAsync(image, key);
    }

    private static async Task LoadAndEnqueueAsync(Image image, string key)
    {
        try
        {
            var bmp = await IconProvider.LoadAsync(key).ConfigureAwait(false);
            PendingAssignments.Enqueue(new Pending(image, key, bmp));
        }
        finally
        {
            Interlocked.Decrement(ref _outstanding);
        }
    }

    private static void StartTimer(Dispatcher dispatcher)
    {
        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => StartTimer(dispatcher)));
            return;
        }
        if (_timer != null) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(25),
        };
        _timer.Tick += (_, _) => Flush();
        _timer.Start();
    }

    private static void Flush()
    {
        while (PendingAssignments.TryDequeue(out var item))
        {
            if (!string.Equals(GetKey(item.Image), item.Key, StringComparison.Ordinal)) continue;
            item.Image.Source = item.Bitmap;
        }
        if (Volatile.Read(ref _outstanding) != 0) return;
        if (!PendingAssignments.IsEmpty) return;
        _timer?.Stop();
        _timer = null;
    }
}
