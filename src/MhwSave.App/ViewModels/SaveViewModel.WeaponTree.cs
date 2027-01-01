using System;
using System.Collections.Generic;
using System.Linq;

namespace MhwSave.App.ViewModels;

/// <summary>
/// 百科「武器」页的派生树部分：当前选中武器类型 + 该类型的树画布。
/// 数据与布局都在 <see cref="WeaponTreeVm"/>，这里只负责给界面一个可绑定的入口，
/// 类型切换 / 窗口档位变化 / 筛选变化时丢掉旧画布按需重建（只建当前类型，一次约两百个节点）。
/// </summary>
public sealed partial class SaveViewModel
{
    private WeaponTreeBoard? _dbWeaponBoard;
    private string? _dbWeaponBoardType;
    private int _dbWeaponTypeIndex = 1;   // 默认「太刀」，游戏里大多数人也是从太刀看起
    private double _dbWeaponScale = 1.0;
    private HashSet<string>? _dbWeaponVisible;

    /// <summary>左栏衍生名列固定宽度（不含底色，只放文字）。</summary>
    public const double DbWeaponNavWidth = 138;

    /// <summary>顶部类型切换的选中下标（0-13，对应 WeaponTreeVm.TypeOrder）。</summary>
    public int DbWeaponTypeIndex
    {
        get => _dbWeaponTypeIndex;
        set
        {
            var max = WeaponTreeVm.TypeOrder.Length - 1;
            if (value < 0 || value > max) return;
            if (_dbWeaponTypeIndex == value && _dbWeaponBoard != null) return;
            _dbWeaponTypeIndex = value;
            ResetWeaponBoard();
        }
    }

    /// <summary>画布缩放档位（1.0 为基准，窗口越大档位越高，节点与行高一起放大）。</summary>
    public double DbWeaponScale
    {
        get => _dbWeaponScale;
        set
        {
            if (Math.Abs(value - _dbWeaponScale) < 0.004) return;
            _dbWeaponScale = value;
            ResetWeaponBoard();
        }
    }

    /// <summary>
    /// 派生树显示哪一类武器：直接跟百科上方「武器种类」下拉走。
    /// 选「全部」时沿用上一次看过的那一类（默认太刀），因为官方树是按类型分开的，没法合成一张。
    /// </summary>
    private string ResolveWeaponType()
    {
        try
        {
            if (ActiveFilterValue("type") is string s && !string.IsNullOrWhiteSpace(s) && s != "全部")
            {
                for (int i = 0; i < WeaponTreeVm.TypeOrder.Length; i++)
                {
                    if (WeaponTreeVm.TypeOrder[i].Cn != s) continue;
                    _dbWeaponTypeIndex = i;
                    return s;
                }
            }
        }
        catch
        {
            // 筛选还没建好时直接用默认类型
        }
        var idx = Math.Clamp(_dbWeaponTypeIndex, 0, WeaponTreeVm.TypeOrder.Length - 1);
        return WeaponTreeVm.TypeOrder[idx].Cn;
    }

    /// <summary>当前类型的派生树（首次读取时构建）。</summary>
    public WeaponTreeBoard DbWeaponBoard
    {
        get
        {
            if (_dbWeaponBoard == null)
            {
                var cn = ResolveWeaponType();
                _dbWeaponBoardType = cn;
                _dbWeaponBoard = WeaponTreeVm.Build(cn, _dbWeaponScale,
                    _dbWeaponVisible == null ? null : new List<string>(_dbWeaponVisible));
            }
            return _dbWeaponBoard;
        }
    }

    /// <summary>右侧网格画布宽（不含左栏）。</summary>
    public double DbWeaponTreeWidth => DbWeaponBoard.Width;

    /// <summary>画布总高 = 行数 × 行高。</summary>
    public double DbWeaponTreeHeight => DbWeaponBoard.Height;

    /// <summary>当前显示（命中筛选）的件数 / 总件数。</summary>
    public string DbWeaponFilterText
    {
        get
        {
            var b = DbWeaponBoard;
            if (_dbWeaponVisible == null) return b.CountText;
            var hit = b.Nodes.Count(n => n.Matched);
            return "命中 " + hit + " / " + b.Nodes.Count + " 件 · " + b.RowLabels.Count + " 个衍生";
        }
    }

    private void ResetWeaponBoard()
    {
        _dbWeaponBoard = null;
        _dbWeaponBoardType = null;
        OnPropertyChanged(nameof(DbWeaponBoard));
        OnPropertyChanged(nameof(DbWeaponTreeWidth));
        OnPropertyChanged(nameof(DbWeaponTreeHeight));
        OnPropertyChanged(nameof(DbWeaponFilterText));
    }

    /// <summary>
    /// 把百科当前筛选命中的武器名送进派生树：命中的节点正常亮度，没命中的压暗。
    /// names 为 null 表示没有筛选（全部正常）。
    /// </summary>
    public void ApplyWeaponFilter(IEnumerable<string>? names)
    {
        string? cn = ResolveWeaponType();
        var next = names == null ? null : new HashSet<string>(names, StringComparer.Ordinal);
        bool sameVisible = (_dbWeaponVisible == null && next == null)
            || (_dbWeaponVisible != null && next != null && _dbWeaponVisible.SetEquals(next));
        _dbWeaponVisible = next;
        // 筛选结果和当前画布类型都没变时保留已建好的派生树，来回切页签不必每次重建两百多个节点
        bool sameBoard = sameVisible && _dbWeaponBoard != null && _dbWeaponBoardType == cn;
        if (!sameBoard) ResetWeaponBoard();
    }
}
