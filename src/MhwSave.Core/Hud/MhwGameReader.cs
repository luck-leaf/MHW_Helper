using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MhwSave.Core.Hud;

/// <summary>一次轮询里读到的一只地图内大型怪物。</summary>
public sealed class LiveMonsterSnapshot
{
    public MonsterHudInfo Info { get; init; } = null!;
    public long Address { get; init; }
    public float Hp { get; init; }
    public float MaxHp { get; init; }
    /// <summary>当前血量百分比（0~100）。</summary>
    public double HpPercent => MaxHp > 0 ? Math.Clamp(Hp / MaxHp * 100.0, 0, 100) : 0;
    /// <summary>可捕捉边界线（血量百分比）；0 = 该怪不可捕捉（古龙等）。</summary>
    public double CapturePercent => Info.CapturePercent;
    public bool CanCapture => Info.CanCapture;
    /// <summary>当前血量是否已进入可捕捉范围。</summary>
    public bool IsCapturableNow => CanCapture && HpPercent <= CapturePercent;
    /// <summary>是否是玩家当前锁定的目标。</summary>
    public bool IsTarget { get; init; }
    /// <summary>部位血量与破坏计数；只对当前锁定的怪物读取，其他怪物为空。</summary>
    public IReadOnlyList<LiveMonsterPartSnapshot> Parts { get; init; } = Array.Empty<LiveMonsterPartSnapshot>();
    /// <summary>动作资源名（排查用，可能是空串）。</summary>
    public string ActionRef { get; init; } = "";
}

/// <summary>怪物某个部位的实时耐久与破坏计数。</summary>
public sealed class LiveMonsterPartSnapshot
{
    public MonsterPartInfo Def { get; init; } = null!;
    /// <summary>在怪物部位列表里的顺序号，用来稳定复用 UI 行。</summary>
    public int Ordinal { get; init; }
    public string Name => Def.Name;
    public float Hp { get; init; }
    public float MaxHp { get; init; }
    public double HpPercent => MaxHp > 0 ? Math.Clamp(Hp / MaxHp * 100.0, 0, 100) : 0;
    public int BrokenCount { get; init; }
    public int MaxBreakCount => Def.MaxBreakCount;
    public bool CanBreak => Def.CanBreak;
    public bool IsBroken => CanBreak && BrokenCount >= MaxBreakCount;
}

/// <summary>HUD 轮询的显示项；关闭的项目跳过对应内存读取，节省性能。</summary>
public sealed class HudReadOptions
{
    public bool ReadParts { get; init; } = true;
    public bool ReadMechanics { get; init; } = true;
    public bool ReadBuildup { get; init; } = true;
    public bool ReadTeamDamage { get; init; } = true;
}

/// <summary>队伍里一名玩家的伤害快照。</summary>
public sealed class LivePartyMemberSnapshot
{
    public string Name { get; init; } = "";
    public int Damage { get; init; }
    /// <summary>占队伍总伤害的百分比（0~100）。</summary>
    public double Percent { get; init; }
    public bool IsLeader { get; init; }
}

/// <summary>一次轮询的结果。</summary>
public sealed class HudPollResult
{
    public bool GameRunning { get; init; }
    public bool Attached { get; init; }
    /// <summary>游戏窗口标题里的 build 号（没有则 0）。</summary>
    public int GameBuild { get; init; }
    /// <summary>实际采用偏移表的版本号。</summary>
    public int MapVersion { get; init; }
    /// <summary>游戏 build 与偏移表是否精确对上（false = 回退到最新表）。</summary>
    public bool MapMatched { get; init; }
    public string Message { get; init; } = "";
    public IReadOnlyList<LiveMonsterSnapshot> Monsters { get; init; } = Array.Empty<LiveMonsterSnapshot>();
    /// <summary>队伍成员伤害（按伤害从高到低）；关闭队伍伤害显示或未读到数据时为空。</summary>
    public IReadOnlyList<LivePartyMemberSnapshot> Party { get; init; } = Array.Empty<LivePartyMemberSnapshot>();
}

/// <summary>
/// 从 MonsterHunterWorld 进程只读地读取地图内大型怪物的血量 / 可捕捉 / 目标状态。
/// 偏移与读取链路参照 HunterPie（address/MonsterHunterWorld.&lt;build&gt;.map + Monster.cs）：
///   怪物根 = 多级指针(BASE + MONSTER_OFFSET, MonsterOffsets)，3 个槽位（槽 3 = 根，槽 2 / 槽 1 由根往前按固定指针链取）；
///   每只怪物：名字指针(+672) → UTF-8 资源路径末尾 emXXX_YY，GameID(+74368)，
///   血量组件指针(+30320) → 最大血量(+96) / 当前血量(+100)，
///   动作链(+25032) → 判断死亡/被捕捉。
/// 全程只调用 OpenProcess / ReadProcessMemory，不写游戏内存。
/// </summary>
public sealed class MhwGameReader : IDisposable
{
    private const int PROCESS_VM_READ = 0x0010;
    private const int PROCESS_QUERY_INFORMATION = 0x0400;
    private const int PROCESS_ALL_ACCESS = 0x1FFFFF;

    private const string ProcessName = "MonsterHunterWorld";

    // 怪物结构内偏移（HunterPie Offsets.cs / Monster.cs 常量，各版本固定）
    private const int OffsetMonsterNamePtr = 672;
    private const int OffsetMonsterGameId = 74368;
    private const int OffsetMonsterHpComponent = 30320;
    private const int OffsetMonsterAction = 25032;
    // 部位组件（HunterPie Monster.cs GetMonsterPartsInfo）：+0x1D058 指向部位块；
    // 普通部位从 +0x40 起每 0x1F8 一项；可拆部位（尾巴/角等）从 +0x1FC8 起每 0x78 一项。
    private const int OffsetMonsterParts = 0x1D058;
    private const int OffsetNormalParts = 0x40;
    private const int NormalPartStride = 0x1F8;
    private const int OffsetRemovableParts = 0x1FC8;
    private const int RemovablePartStride = 0x78;
    private const int RemovableScanBytes = 0x120 * 32 + 0x40;
    private const int PartMaxHealthOffset = 12;   // sMonsterPartData.MaxHealth (+0x0C)
    private const int PartHealthOffset = 16;      // sMonsterPartData.Health (+0x10)
    private const int PartCounterOffset = 24;     // sMonsterPartData.Counter (+0x18)
    private const int RemovableIndexOffset = 108; // sMonsterRemovablePart.unk3.Index (+0x6C)

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out int lpNumberOfBytesRead);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    private static readonly Regex TitleBuild = new(@"\((\d+)\)\s*$", RegexOptions.Compiled);

    private IntPtr _handle;
    private int _pid;
    private GameMemoryMap? _map;
    private long _base;
    private int _build;
    private bool _mapMatched;
    private DateTime _lastAttachAttempt = DateTime.MinValue;
    private string _attachError = "";

    public bool IsAttached => _handle != IntPtr.Zero && _map != null;

    /// <summary>轮询一次。游戏没开/没进地图/切到据点都会返回空列表并带上状态说明。</summary>
    public HudPollResult Poll(HudReadOptions? options = null)
    {
        options ??= new HudReadOptions();
        Process? proc = FindGameProcess();
        if (proc == null)
        {
            Detach();
            return new HudPollResult { GameRunning = false, Message = "未检测到游戏进程" };
        }

        if (_handle == IntPtr.Zero || proc.Id != _pid)
        {
            if (!TryAttach(proc))
            {
                return new HudPollResult
                {
                    GameRunning = true,
                    Attached = false,
                    Message = _attachError,
                };
            }
        }

        try { proc.Dispose(); } catch { }

        int build = _build;
        var map = _map!;
        int mapVersion = map.Version;
        bool matched = _mapMatched;

        if (!map.HasAddress("MONSTER_OFFSET") || map.GetOffsets("MonsterOffsets").Length == 0)
        {
            return new HudPollResult
            {
                GameRunning = true,
                Attached = true,
                GameBuild = build,
                MapVersion = mapVersion,
                MapMatched = matched,
                Message = "偏移表缺少怪物数据",
            };
        }

        long root = ReadMultiLevelPtr(_base + map.GetAddress("MONSTER_OFFSET"), map.GetOffsets("MonsterOffsets"));
        if (root == 0)
        {
            return new HudPollResult
            {
                GameRunning = true,
                Attached = true,
                GameBuild = build,
                MapVersion = mapVersion,
                MapMatched = matched,
                Message = "已连接游戏，等待进入地图",
            };
        }

        // 与 HunterPie 一致：槽 3 = 根，槽 2 = *(根-48)+64，槽 1 = *(*(根-48)+16)+64
        long p = SafeReadPtr(root - 48);
        long slot2 = p != 0 ? p + 64 : 0;
        long q = p != 0 ? SafeReadPtr(p + 16) : 0;
        long slot1 = q != 0 ? q + 64 : 0;
        long[] slots = { slot1, slot2, root };

        // 当前锁定目标（两次指针，读不到不影响主体）
        long selected = 0;
        if (map.HasAddress("MONSTER_SELECTED_OFFSET"))
        {
            selected = ReadMultiLevelPtr(_base + map.GetAddress("MONSTER_SELECTED_OFFSET"), map.GetOffsets("MonsterSelectedOffsets"));
        }
        long pinned = 0;
        if (map.HasAddress("MONSTER_TARGETED_OFFSET"))
        {
            long t = SafeReadPtr(_base + map.GetAddress("MONSTER_TARGETED_OFFSET"));
            if (t != 0) pinned = SafeReadPtr(t + 328);
        }

        var monsters = new List<LiveMonsterSnapshot>(3);
        foreach (long addr in slots)
        {
            var snap = ReadMonster(addr, selected, pinned, options);
            if (snap != null) monsters.Add(snap);
        }

        var party = options.ReadTeamDamage
            ? ReadParty(map)
            : Array.Empty<LivePartyMemberSnapshot>();

        return new HudPollResult
        {
            GameRunning = true,
            Attached = true,
            GameBuild = build,
            MapVersion = mapVersion,
            MapMatched = matched,
            Message = "已连接游戏",
            Monsters = monsters,
            Party = party,
        };
    }

    /// <summary>读取队伍成员姓名与伤害：偏移与 HunterPie Player.cs GetParty 一致，全程只读。</summary>
    private IReadOnlyList<LivePartyMemberSnapshot> ReadParty(GameMemoryMap map)
    {
        if (!map.HasAddress("PARTY_OFFSET") || !map.HasAddress("DAMAGE_OFFSET")) return Array.Empty<LivePartyMemberSnapshot>();
        try
        {
            long partyContainer = ReadMultiLevelPtr(
                _base + map.GetAddress("PARTY_OFFSET"), map.GetOffsets("PartyOffsets")) - 0x22B7;
            if (partyContainer < 0x10000) return Array.Empty<LivePartyMemberSnapshot>();

            long damageBase = ReadMultiLevelPtr(
                _base + map.GetAddress("DAMAGE_OFFSET"), map.GetOffsets("DamageOffsets"));

            var raw = new List<(int Slot, string Name, int Damage)>(4);
            int total = 0;
            for (int i = 0; i < 4; i++)
            {
                string name = SafeReadString(partyContainer + i * 0x1C0, 32).Trim('\0', ' ', '\t');
                int damage = damageBase != 0 ? SafeReadInt(damageBase + 0x2A0 * i) : 0;
                if (damage < 0) damage = 0;
                if (name.Length == 0 && damage == 0) continue;
                if (name.Length == 0) name = $"玩家 {i + 1}";
                raw.Add((i, name, damage));
                total += damage;
            }
            if (raw.Count == 0) return Array.Empty<LivePartyMemberSnapshot>();

            return raw
                .OrderByDescending(x => x.Damage)
                .ThenBy(x => x.Slot)
                .Select(x => new LivePartyMemberSnapshot
                {
                    Name = x.Name,
                    Damage = x.Damage,
                    Percent = total > 0 ? x.Damage * 100.0 / total : 0,
                    IsLeader = x.Slot == 0,
                })
                .ToList();
        }
        catch
        {
            return Array.Empty<LivePartyMemberSnapshot>();
        }
    }

    public void Dispose()
    {
        Detach();
        GC.SuppressFinalize(this);
    }

    private void Detach()
    {
        if (_handle != IntPtr.Zero)
        {
            try { CloseHandle(_handle); } catch { }
        }
        _handle = IntPtr.Zero;
        _pid = 0;
        _map = null;
        _base = 0;
        _build = 0;
        _mapMatched = false;
    }

    private static Process? FindGameProcess()
    {
        Process[] all;
        try { all = Process.GetProcessesByName(ProcessName); }
        catch { return null; }
        Process? fallback = null;
        foreach (var p in all)
        {
            string title = "";
            try { title = p.MainWindowTitle ?? ""; } catch { }
            if (title.Length > 0 && fallback == null) fallback = p;
            if (title.StartsWith("MONSTER HUNTER: WORLD", StringComparison.OrdinalIgnoreCase))
            {
                if (fallback != null && !ReferenceEquals(fallback, p)) { try { fallback.Dispose(); } catch { } }
                return p;
            }
            if (!ReferenceEquals(fallback, p)) { try { p.Dispose(); } catch { } }
        }
        return fallback;
    }

    private bool TryAttach(Process proc)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastAttachAttempt).TotalMilliseconds < 1000)
        {
            if (_attachError.Length > 0) return false;
            _attachError = "正在连接游戏…";
            return false;
        }
        _lastAttachAttempt = now;

        string title = "";
        try { title = proc.MainWindowTitle ?? ""; } catch { }
        int build = 0;
        var m = TitleBuild.Match(title);
        if (m.Success) int.TryParse(m.Groups[1].Value, out build);

        if (!GameMemoryMaps.TryGet(build, out var map))
        {
            _attachError = "没有可用的游戏偏移表";
            return false;
        }

        IntPtr h = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, proc.Id);
        if (h == IntPtr.Zero) h = OpenProcess(PROCESS_ALL_ACCESS, false, proc.Id);
        if (h == IntPtr.Zero)
        {
            _attachError = "无法读取游戏进程（请试试以管理员身份运行本程序）";
            return false;
        }

        long baseAddr = 0;
        try { baseAddr = proc.MainModule?.BaseAddress.ToInt64() ?? 0; } catch { }
        if (baseAddr == 0) baseAddr = map.Base;

        _handle = h;
        _pid = proc.Id;
        _map = map;
        _base = baseAddr;
        _build = build;
        _mapMatched = map.Version == build;
        _attachError = "";
        return true;
    }

    private LiveMonsterSnapshot? ReadMonster(long addr, long selected, long pinned, HudReadOptions options)
    {
        if (addr < 0x10000) return null;

        long namePtr = SafeReadPtr(addr + OffsetMonsterNamePtr);
        if (namePtr == 0) return null;
        string full = SafeReadString(namePtr + 12, 64);
        if (full.Length == 0) return null;

        var segs = full.Split('\\');
        string em = segs.Length > 0 ? segs[^1] : "";
        if (!em.StartsWith("em", StringComparison.OrdinalIgnoreCase)) return null;
        if (em.StartsWith("ems", StringComparison.OrdinalIgnoreCase)) return null; // 场景模型（如木质桶车）

        int gameId = SafeReadInt(addr + OffsetMonsterGameId);
        if (!MonsterHudCatalog.TryGetByGameId(gameId, out var info))
        {
            if (!MonsterHudCatalog.TryGetByEm(em, out info)) return null;
        }

        long hpPtr = SafeReadPtr(addr + OffsetMonsterHpComponent);
        if (hpPtr == 0) return null;
        float maxHp = SafeReadFloat(hpPtr + 96);
        float hp = SafeReadFloat(hpPtr + 100);
        if (!(maxHp > 0) || !(maxHp < 1_000_000) || !(hp > 0) || hp > maxHp) return null;

        string action = SafeReadActionRef(addr);
        if (action.Length > 0)
        {
            if (DetectDeath(action)) return null;
            if (action.Contains("Capture", StringComparison.OrdinalIgnoreCase)) return null;
        }

        bool isTarget = (selected != 0 && selected == addr) || (pinned != 0 && pinned == addr);
        IReadOnlyList<LiveMonsterPartSnapshot> parts = Array.Empty<LiveMonsterPartSnapshot>();
        if (isTarget && (options.ReadParts || options.ReadMechanics || options.ReadBuildup))
            parts = ReadParts(addr, info, options);

        return new LiveMonsterSnapshot
        {
            Info = info,
            Address = addr,
            Hp = hp,
            MaxHp = maxHp,
            IsTarget = isTarget,
            Parts = parts,
            ActionRef = action,
        };
    }

    /// <summary>读取一只怪物的部位耐久与破坏计数；结构偏移与 HunterPie 一致。关闭的分类直接跳过读取。</summary>
    private IReadOnlyList<LiveMonsterPartSnapshot> ReadParts(long monsterAddr, MonsterHudInfo info, HudReadOptions options)
    {
        if (info.Parts.Count == 0) return Array.Empty<LiveMonsterPartSnapshot>();
        long partsPtr = SafeReadPtr(monsterAddr + OffsetMonsterParts);
        if (partsPtr == 0) return Array.Empty<LiveMonsterPartSnapshot>();

        var list = new List<LiveMonsterPartSnapshot>(info.Parts.Count);
        byte[]? removableBlock = null;
        bool removableLoaded = false;
        int normalIndex = 0;

        for (int ordinal = 0; ordinal < info.Parts.Count; ordinal++)
        {
            var def = info.Parts[ordinal];
            bool enabled = def.Kind switch
            {
                MonsterPartKind.Mechanic => options.ReadMechanics,
                MonsterPartKind.Buildup => options.ReadBuildup,
                _ => options.ReadParts,
            };
            if (!def.IsRemovable) normalIndex++;
            if (!enabled) continue;

            float maxHp = 0, hp = 0;
            int counter = 0;
            bool got = false;

            if (def.IsRemovable)
            {
                if (!removableLoaded)
                {
                    removableLoaded = true;
                    removableBlock = ReadBytes(partsPtr + OffsetRemovableParts, RemovableScanBytes);
                }
                if (removableBlock != null)
                {
                    int pos = 0;
                    int safety = 0;
                    while (pos >= 0 && pos + RemovablePartStride <= removableBlock.Length && safety++ < 512)
                    {
                        // 可拆部位块之间偶尔会多一个 8 字节的小字段（HunterPie 同款跳过规则）
                        if (BitConverter.ToInt64(removableBlock, pos) <= 0xA0) pos += 8;
                        if (pos + RemovablePartStride > removableBlock.Length) break;

                        int idx = BitConverter.ToInt32(removableBlock, pos + RemovableIndexOffset);
                        float m = BitConverter.ToSingle(removableBlock, pos + PartMaxHealthOffset);
                        if (def.Skip || (idx == def.Index && m > 0))
                        {
                            maxHp = m;
                            hp = BitConverter.ToSingle(removableBlock, pos + PartHealthOffset);
                            counter = BitConverter.ToInt32(removableBlock, pos + PartCounterOffset);
                            if (info.GameId == 87 && def.Index == 3)
                                counter = SafeReadInt(monsterAddr + 0x20920); // 冥赤龙头部爆炸计数特例
                            got = true;
                            break;
                        }
                        pos += RemovablePartStride;
                    }
                }
            }
            else
            {
                // normalIndex 已在进入循环时统一递增，这里取当前普通部位对应的地址
                long addr = partsPtr + OffsetNormalParts + (normalIndex - 1) * NormalPartStride;
                var b = ReadBytes(addr, 64);
                if (b != null)
                {
                    maxHp = BitConverter.ToSingle(b, PartMaxHealthOffset);
                    hp = BitConverter.ToSingle(b, PartHealthOffset);
                    counter = BitConverter.ToInt32(b, PartCounterOffset);
                    if (info.GameId == 87 && def.Index == 3)
                        counter = SafeReadInt(monsterAddr + 0x20920);
                    got = true;
                }
            }

            if (!got || !(maxHp > 0) || maxHp > 1_000_000) continue;
            if (float.IsNaN(hp) || float.IsInfinity(hp)) continue;
            hp = Math.Clamp(hp, 0, maxHp);
            list.Add(new LiveMonsterPartSnapshot
            {
                Def = def,
                Ordinal = ordinal,
                Hp = hp,
                MaxHp = maxHp,
                BrokenCount = Math.Max(0, counter),
            });
        }
        return list;
    }

    private string SafeReadActionRef(long addr)
    {
        try
        {
            long num = addr + OffsetMonsterAction;
            int actionId = SafeReadInt(num + 176);
            if (actionId < 0 || actionId > 4096) return "";
            long a = SafeReadPtr(num + 16 + 104);
            if (a == 0) return "";
            long b = SafeReadPtr(a + actionId * 8L);
            if (b == 0) return "";
            long c = SafeReadPtr(b + 32);
            if (c == 0) return "";
            uint strOff = SafeReadUInt(c + 3);
            if (strOff == 0 || strOff > 0x100000) return "";
            long strPtr = SafeReadPtr(c + strOff + 7 + 8);
            if (strPtr == 0) return "";
            return SafeReadString(strPtr, 64);
        }
        catch
        {
            return "";
        }
    }

    internal static bool DetectDeath(string actionRef)
    {
        if (!actionRef.Contains("Die", StringComparison.Ordinal) || actionRef.Contains("DieSleep", StringComparison.Ordinal))
        {
            if (actionRef.Contains("Dead", StringComparison.Ordinal)) return !actionRef.Contains("Deadly", StringComparison.Ordinal);
            return false;
        }
        return true;
    }

    // ───────── 只读内存辅助 ─────────

    private long ReadMultiLevelPtr(long baseAddress, int[] offsets)
    {
        long num = baseAddress;
        foreach (int off in offsets)
        {
            long ptr = SafeReadPtr(num);
            if (ptr == 0) return 0;
            num = ptr + off;
        }
        return num;
    }

    private byte[]? ReadBytes(long addr, int size)
    {
        if (_handle == IntPtr.Zero || addr < 0x10000) return null;
        var buf = new byte[size];
        if (!ReadProcessMemory(_handle, new IntPtr(addr), buf, size, out int read) || read < size) return null;
        return buf;
    }

    private long SafeReadPtr(long addr)
    {
        var b = ReadBytes(addr, 8);
        return b == null ? 0 : BitConverter.ToInt64(b, 0);
    }

    private int SafeReadInt(long addr)
    {
        var b = ReadBytes(addr, 4);
        return b == null ? 0 : BitConverter.ToInt32(b, 0);
    }

    private uint SafeReadUInt(long addr)
    {
        var b = ReadBytes(addr, 4);
        return b == null ? 0 : BitConverter.ToUInt32(b, 0);
    }

    private float SafeReadFloat(long addr)
    {
        var b = ReadBytes(addr, 4);
        return b == null ? 0 : BitConverter.ToSingle(b, 0);
    }

    private string SafeReadString(long addr, int size)
    {
        var b = ReadBytes(addr, size);
        if (b == null) return "";
        int len = Array.IndexOf(b, (byte)0);
        if (len < 0) len = size;
        return Encoding.UTF8.GetString(b, 0, len);
    }
}