using System;
using System.Collections.Generic;

namespace MhwSave.App.ViewModels;

/// <summary>百科卡片页的一行：外层虚拟化列表按行生成容器，一行里再横向排若干张卡。</summary>
public sealed class DbCardRow<T>
{
    public IReadOnlyList<T> Cards { get; init; } = Array.Empty<T>();
}

/// <summary>把卡片按每行张数切块，交给虚拟化列表渲染（只实例化可视区的行）。</summary>
public static class DbCardRowBuilder
{
    public static List<DbCardRow<T>> Chunk<T>(IReadOnlyList<T> cards, int perRow)
    {
        if (perRow < 1) perRow = 1;
        var rows = new List<DbCardRow<T>>((cards.Count + perRow - 1) / perRow);
        for (int i = 0; i < cards.Count; i += perRow)
        {
            int n = Math.Min(perRow, cards.Count - i);
            var arr = new T[n];
            for (int j = 0; j < n; j++) arr[j] = cards[i + j];
            rows.Add(new DbCardRow<T> { Cards = arr });
        }
        return rows;
    }
}
