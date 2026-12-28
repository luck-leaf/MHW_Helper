using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MhwSave.App.ViewModels;

/// <summary>
/// 只发一次 Reset 通知的集合。
///
/// 数据库页每切一次 Tab / 每改一次搜索词，都要把筛选排序后的整批行换进列表。
/// 用 ObservableCollection 逐条 Add 的话，3124 行的表就是 3124 次 CollectionChanged，
/// 每个绑定到这个集合的 ItemsControl 都要处理一遍并让布局失效（实测一次切换能到 1.4 s）。
/// 这里在内部直接改 Items，最后只发一次 Reset，ListView 只重新生成可视区的那十几个容器。
/// </summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();

        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        // Reset 通知里 WPF 只认「集合整个换了」，Count / Item[] 要自己补上，
        // 否则绑定到 Count 的标题行会显示旧值。
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
