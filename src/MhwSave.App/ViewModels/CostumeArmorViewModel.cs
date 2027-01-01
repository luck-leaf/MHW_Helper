using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using MhwSave.Core.Costume;

namespace MhwSave.App.ViewModels;

/// <summary>幻化页左侧的一个装备部位（头/胸/腕/腰/腿）。</summary>
public sealed class CostumePartVm : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public int Index { get; init; }
    public string ShortLabel { get; init; } = "";
    public string FullName { get; init; } = "";

    private uint _id = CostumeArmorCatalog.NothingId;
    public uint Id
    {
        get => _id;
        set
        {
            if (_id == value) return;
            _id = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Id)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsNothing)));
        }
    }

    public string Name => CostumeArmorCatalog.NameOf(Id);
    public bool IsNothing => Id == CostumeArmorCatalog.NothingId;
}

public sealed class CostumePresetVm
{
    public string Name { get; init; } = "";
    public uint[] Ids { get; init; } = Array.Empty<uint>();
    public string Summary { get; init; } = "";
}

/// <summary>装备幻化页：选择五个部位的外观，写入运行中的游戏内存。</summary>
public sealed class CostumeArmorViewModel : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private sealed class PresetFileDto
    {
        public List<PresetDto> Presets { get; set; } = new();
    }

    private sealed class PresetDto
    {
        public string Name { get; set; } = "";
        public uint[] Ids { get; set; } = Array.Empty<uint>();
    }

    private readonly CostumeArmorService _service = new();

    public ObservableCollection<CostumePartVm> Parts { get; } = new();
    public ObservableCollection<CostumePresetVm> Presets { get; } = new();

    private CostumePartVm? _activePart;
    public CostumePartVm? ActivePart
    {
        get => _activePart;
        set
        {
            if (ReferenceEquals(_activePart, value)) return;
            _activePart = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActivePartTitle));
            RefreshOptions();
        }
    }

    public string ActivePartTitle => ActivePart == null ? "" : $"正在编辑：{ActivePart.FullName}";

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value ?? "";
            OnPropertyChanged();
            RefreshOptions();
        }
    }

    private bool _onlyFullSets;
    public bool OnlyFullSets
    {
        get => _onlyFullSets;
        set
        {
            if (_onlyFullSets == value) return;
            _onlyFullSets = value;
            OnPropertyChanged();
            RefreshOptions();
        }
    }

    private IReadOnlyList<CostumeOption> _options = Array.Empty<CostumeOption>();
    public IReadOnlyList<CostumeOption> Options
    {
        get => _options;
        private set
        {
            _options = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasNoOptions));
            OnPropertyChanged(nameof(OptionsCountText));
        }
    }

    public bool HasNoOptions => Options.Count == 0;
    public string OptionsCountText => $"共 {Options.Count} 项";

    private int _slotIndex;
    private string _slotName = "";
    public int SlotIndex => _slotIndex;
    public string SlotSummary => string.IsNullOrWhiteSpace(_slotName)
        ? $"当前目标存档：角色槽 {_slotIndex + 1}"
        : $"当前目标存档：角色槽 {_slotIndex + 1} · {_slotName}";

    private string _statusText = "选择部位和外观后，点击右下角「应用到游戏」。";
    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (_statusText == value) return;
            _statusText = value;
            OnPropertyChanged();
        }
    }

    private int _statusKind;
    /// <summary>0 普通、1 进行中、2 成功、3 错误。</summary>
    public int StatusKind
    {
        get => _statusKind;
        private set
        {
            if (_statusKind == value) return;
            _statusKind = value;
            OnPropertyChanged();
        }
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(ReadButtonText));
        }
    }

    public bool CanInteract => !IsBusy;
    public string ReadButtonText => IsBusy ? "正在处理…" : "读取游戏当前外观";

    private CostumePresetVm? _selectedPreset;
    public CostumePresetVm? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (ReferenceEquals(_selectedPreset, value)) return;
            _selectedPreset = value;
            OnPropertyChanged();
        }
    }

    public bool HasPresets => Presets.Count > 0;
    public bool HasNoPresets => Presets.Count == 0;

    public CostumeArmorViewModel()
    {
        for (int i = 0; i < 5; i++)
        {
            Parts.Add(new CostumePartVm
            {
                Index = i,
                ShortLabel = CostumeArmorCatalog.PartShortNames[i],
                FullName = CostumeArmorCatalog.PartFullNames[i],
            });
        }
        _activePart = Parts[0];
        LoadPresets();
        RefreshOptions();
    }

    /// <summary>跟随主界面“当前目标存档”的角色槽（0 基）。</summary>
    public void SetCharacter(int slotIndex, string name)
    {
        slotIndex = Math.Clamp(slotIndex, 0, 2);
        bool changed = slotIndex != _slotIndex;
        _slotIndex = slotIndex;
        _slotName = name ?? "";
        OnPropertyChanged(nameof(SlotIndex));
        OnPropertyChanged(nameof(SlotSummary));
        if (changed)
        {
            StatusText = $"已切换到角色槽 {_slotIndex + 1}，点击「读取游戏当前外观」可获取该角色当前幻化。";
            StatusKind = 0;
        }
    }

    public void ApplyOptionToActive(CostumeOption option)
    {
        if (IsBusy || ActivePart == null) return;
        if (!option.Supports(ActivePart.Index))
        {
            SetStatus($"「{option.Name}」不能用于{ActivePart.FullName}。", 3);
            return;
        }
        ActivePart.Id = (uint)option.Id;
        SetStatus($"已把「{option.Name}」放到{ActivePart.FullName}（尚未写入游戏）。", 0);
    }

    public void ApplyFullSet(CostumeOption option)
    {
        if (IsBusy || !option.IsFullSet) return;
        foreach (var p in Parts) p.Id = (uint)option.Id;
        SetStatus($"已把全身设为「{option.Name}」（尚未写入游戏）。", 0);
    }

    public void SetAllNothing()
    {
        if (IsBusy) return;
        foreach (var p in Parts) p.Id = CostumeArmorCatalog.NothingId;
        SetStatus("已把五个部位都设为实际装备（尚未写入游戏）。", 0);
    }

    public async Task ReadCurrentAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        SetStatus("正在连接游戏并扫描角色外观数据（首次约需 1~5 秒）…", 1);
        try
        {
            var res = await _service.ReadCurrentAsync(_slotIndex);
            if (!res.Success)
            {
                SetStatus(res.Message, 3);
                return;
            }
            for (int i = 0; i < 5; i++) Parts[i].Id = res.Ids[i];
            string names = string.Join(" / ", res.Ids.Select(id => CostumeArmorCatalog.NameOf(id)));
            SetStatus($"已读取角色槽 {_slotIndex + 1} 当前外观：{names}", 2);
        }
        catch (Exception ex)
        {
            SetStatus("读取游戏外观失败：" + ex.Message, 3);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ApplyToGameAsync(string? savePath)
    {
        if (IsBusy) return;
        IsBusy = true;
        SetStatus("正在写入游戏…", 1);
        try
        {
            uint[] ids = Parts.Select(p => p.Id).ToArray();
            string backupNote = "";
            string? backup = await Task.Run(() => TryBackupSave(savePath));
            if (!string.IsNullOrEmpty(backup))
            {
                string rel = Path.GetRelativePath(AppContext.BaseDirectory, backup);
                backupNote = $"（已自动备份存档到 {rel}）";
            }

            var res = await _service.ApplyAsync(_slotIndex, ids);
            if (!res.Success)
            {
                SetStatus(res.Message, 3);
                return;
            }
            for (int i = 0; i < 5; i++) Parts[i].Id = res.VerifiedIds[i];
            SetStatus($"已写入游戏：5 个部位外观已更新{backupNote}", 2);
        }
        catch (Exception ex)
        {
            SetStatus("写入游戏失败：" + ex.Message, 3);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SaveCurrentPreset()
    {
        if (IsBusy) return;
        uint[] ids = Parts.Select(p => p.Id).ToArray();
        string name = NextPresetName();
        var vm = new CostumePresetVm
        {
            Name = name,
            Ids = ids,
            Summary = string.Join(" / ", ids.Select(CostumeArmorCatalog.NameOf)),
        };
        Presets.Insert(0, vm);
        SelectedPreset = vm;
        SavePresets();
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(HasNoPresets));
        SetStatus($"已保存搭配「{name}」。", 2);
    }

    public void LoadSelectedPreset()
    {
        if (IsBusy || SelectedPreset == null) return;
        var preset = SelectedPreset;
        if (preset.Ids.Length != 5)
        {
            SetStatus("这条搭配数据不完整，无法载入。", 3);
            return;
        }
        for (int i = 0; i < 5; i++)
        {
            uint id = preset.Ids[i];
            Parts[i].Id = id == CostumeArmorCatalog.NothingId || CostumeArmorCatalog.IsKnownId(id)
                ? id
                : CostumeArmorCatalog.NothingId;
        }
        SetStatus($"已载入搭配「{preset.Name}」到编辑区，点击「应用到游戏」生效。", 0);
    }

    public void DeletePreset(CostumePresetVm? preset)
    {
        if (IsBusy || preset == null) return;
        if (!Presets.Remove(preset)) return;
        if (ReferenceEquals(SelectedPreset, preset)) SelectedPreset = Presets.FirstOrDefault();
        SavePresets();
        OnPropertyChanged(nameof(HasPresets));
        OnPropertyChanged(nameof(HasNoPresets));
        SetStatus($"已删除搭配「{preset.Name}」。", 0);
    }

    private void RefreshOptions()
    {
        if (ActivePart == null)
        {
            Options = Array.Empty<CostumeOption>();
            return;
        }
        int part = ActivePart.Index;
        string query = SearchText.Trim();
        var list = CostumeArmorCatalog.DisplayOptions
            .Where(o => o.Supports(part))
            .Where(o => !OnlyFullSets || o.IsFullSet)
            .Where(o => query.Length == 0 || o.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(o => o.IsFullSet)
            .ThenBy(o => o.Id)
            .ToList();
        Options = list;
    }

    private void SetStatus(string text, int kind)
    {
        StatusText = text;
        StatusKind = kind;
    }

    private string NextPresetName()
    {
        int n = 1;
        while (Presets.Any(p => string.Equals(p.Name, $"幻化搭配{n}", StringComparison.Ordinal))) n++;
        return $"幻化搭配{n}";
    }

    private static string PresetPath => Path.Combine(AppContext.BaseDirectory, "costumes.json");

    private void LoadPresets()
    {
        try
        {
            if (!File.Exists(PresetPath)) return;
            var dto = JsonSerializer.Deserialize<PresetFileDto>(File.ReadAllText(PresetPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (dto?.Presets == null) return;
            foreach (var p in dto.Presets)
            {
                if (string.IsNullOrWhiteSpace(p.Name) || p.Ids.Length != 5) continue;
                Presets.Add(new CostumePresetVm
                {
                    Name = p.Name,
                    Ids = p.Ids,
                    Summary = string.Join(" / ", p.Ids.Select(CostumeArmorCatalog.NameOf)),
                });
            }
        }
        catch
        {
            // 配置损坏时不阻塞页面，忽略即可
        }
    }

    private void SavePresets()
    {
        try
        {
            var dto = new PresetFileDto
            {
                Presets = Presets.Select(p => new PresetDto { Name = p.Name, Ids = p.Ids }).ToList(),
            };
            File.WriteAllText(PresetPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 保存失败不影响本次编辑
        }
    }

    private static string? TryBackupSave(string? savePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(savePath) || !File.Exists(savePath)) return null;
            string dir = Path.Combine(AppContext.BaseDirectory, "Backups");
            Directory.CreateDirectory(dir);
            string baseName = $"SAVEDATA1000_{DateTime.Now:yyyyMMdd_HHmmss}";
            string dest = Path.Combine(dir, baseName + ".bak");
            int i = 1;
            while (File.Exists(dest)) dest = Path.Combine(dir, $"{baseName}_{i++}.bak");
            File.Copy(savePath, dest, false);
            return dest;
        }
        catch
        {
            return null;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void Dispose()
    {
        _service.Dispose();
    }
}
