using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MhwSave.Core.Costume;

public sealed class CostumeReadResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int SlotIndex { get; init; }
    public uint[] Ids { get; init; } = Array.Empty<uint>();
    public int GameBuild { get; init; }
}

public sealed class CostumeWriteResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public int SlotIndex { get; init; }
    public uint[] VerifiedIds { get; init; } = Array.Empty<uint>();
}

/// <summary>
/// 装备幻化：读写运行中的《怪物猎人：世界》角色外观数据（每个角色 5 个 uint：头/胸/腕/腰/腿）。
/// 实现参考 MHW Costume Armor：按游戏内存中的 4 字节特征码定位角色数据区，
/// 再按版本对应的角色槽间距读写 20 字节。只改游戏进程内存，不直接写 SAVEDATA1000。
/// </summary>
public sealed class CostumeArmorService : IDisposable
{
    private const int PROCESS_VM_OPERATION = 0x0008;
    private const int PROCESS_VM_READ = 0x0010;
    private const int PROCESS_VM_WRITE = 0x0020;
    private const int PROCESS_QUERY_INFORMATION = 0x0400;
    private const int PROCESS_ALL_ACCESS = 0x1FFFFF;

    private const uint MEM_COMMIT = 0x1000;
    private const uint PAGE_READWRITE = 0x04;
    private const uint PAGE_EXECUTE_READWRITE = 0x40;

    private const string ProcessName = "MonsterHunterWorld";
    private const int PatternToDataOffset = 29;
    private const int ChunkSize = 4 << 20; // 4 MB，按页对齐
    private const uint MEM_PRIVATE = 0x20000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation64
    {
        public ulong BaseAddress;
        public ulong AllocationBase;
        public uint AllocationProtect;
        public uint Alignment1;
        public ulong RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
        public uint Alignment2;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out int lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int nSize, out IntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MemoryBasicInformation64 lpBuffer, IntPtr dwLength);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);

    private sealed record VersionPattern(int Build, uint Pattern, uint LastBits, int SlotDistance);

    private static uint P(byte a, byte b, byte c, byte d) =>
        (uint)(a | (b << 8) | (c << 16) | (d << 24));

    private static readonly Dictionary<int, VersionPattern> Versions = new()
    {
        [163956] = new(163956, P(231, 188, 66, 1), 0x68C + 29, 1285888),
        [165889] = new(165889, P(174, 190, 66, 1), 0x68C + 29, 1285888),
        [166849] = new(166849, P(47, 192, 66, 1), 0x68C + 29, 1285888),
        [167353] = new(167353, P(55, 193, 66, 1), 0x68C + 29, 1285888),
        [167541] = new(167541, P(214, 199, 66, 1), 0x6AC + 29, 1285920),
        [167796] = new(167796, P(87, 200, 66, 1), 0x6AC + 29, 1285920),
        [167898] = new(167898, P(103, 200, 66, 1), 0x6AC + 29, 1285920),
        [168030] = new(168030, P(119, 200, 66, 1), 0x6AC + 29, 1285920),
        [400974] = new(400974, P(32, 246, 66, 1), 0x4B4 + 29, 2615792),
        [401727] = new(401727, P(224, 241, 66, 1), 0x4B4 + 29, 2615792),
        [402862] = new(402862, P(100, 0, 67, 1), 0x4B4 + 29, 2615792),
        [404549] = new(404549, P(148, 0, 67, 1), 0x4B4 + 29, 2615792),
        [406510] = new(406510, P(188, 11, 67, 1), 0x4B4 + 29, 2615792),
        [408899] = new(408899, P(204, 11, 67, 1), 0x4B4 + 29, 2615792),
        [410013] = new(410013, P(232, 16, 67, 1), 0x4B4 + 29, 2615792),
        [410014] = new(410014, P(250, 18, 67, 1), 0x4B4 + 29, 2615792),
        [410918] = new(410918, P(234, 18, 67, 1), 0x4B4 + 29, 2615792),
        [413161] = new(413161, P(119, 24, 67, 1), 0x4B4 + 29, 2615792),
        [419914] = new(419914, P(75, 34, 67, 1), 0x4B4 + 29, 2615792),
        [421409] = new(421409, P(210, 34, 67, 1), 0x4B4 + 29, 2615792),
        [421631] = new(421631, P(46, 29, 67, 1), 0x4B4 + 29, 2542592),
        [421810] = new(421810, P(80, 29, 67, 1), 0x4B4 + 29, 2542592),
    };

    private static readonly VersionPattern Latest = Versions[421810];
    private static readonly Regex TitleBuild = new(@"\((\d+)\)\s*$", RegexOptions.Compiled);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IntPtr _handle;
    private int _pid;
    private long _dataPtr;
    private VersionPattern _pattern = Latest;
    private int _gameBuild;

    public async Task<CostumeReadResult> ReadCurrentAsync(int slotIndex, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => ReadCurrentCore(slotIndex, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CostumeWriteResult> ApplyAsync(int slotIndex, uint[] ids, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => ApplyCore(slotIndex, ids, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private CostumeReadResult ReadCurrentCore(int slotIndex, CancellationToken ct)
    {
        if (slotIndex is < 0 or > 2)
            return new CostumeReadResult { Success = false, Message = "角色槽编号无效（应为 1~3）。" };

        string? err = EnsureLocated(ct);
        if (err != null)
            return new CostumeReadResult { Success = false, Message = err, SlotIndex = slotIndex, GameBuild = _gameBuild };

        if (!TryReadIds(_dataPtr, slotIndex, out uint[] ids))
        {
            // 可能游戏重启过或指针已失效：断开后重试一次
            ResetAttachment();
            err = EnsureLocated(ct);
            if (err != null || !TryReadIds(_dataPtr, slotIndex, out ids))
                return new CostumeReadResult
                {
                    Success = false,
                    Message = "读取游戏内当前外观失败，请确认已进入存档并稍后重试。",
                    SlotIndex = slotIndex,
                    GameBuild = _gameBuild,
                };
        }

        return new CostumeReadResult
        {
            Success = true,
            Message = "已读取游戏内当前外观。",
            SlotIndex = slotIndex,
            Ids = ids,
            GameBuild = _gameBuild,
        };
    }

    private CostumeWriteResult ApplyCore(int slotIndex, uint[] ids, CancellationToken ct)
    {
        if (slotIndex is < 0 or > 2)
            return new CostumeWriteResult { Success = false, Message = "角色槽编号无效（应为 1~3）。" };
        if (ids.Length != 5)
            return new CostumeWriteResult { Success = false, Message = "外观数据必须包含 5 个部位。" };

        for (int i = 0; i < 5; i++)
        {
            if (ids[i] == CostumeArmorCatalog.NothingId) continue;
            if (!CostumeArmorCatalog.IsKnownId(ids[i]))
                return new CostumeWriteResult { Success = false, Message = $"第 {i + 1} 个部位的外观 ID 无效：{ids[i]}" };
        }

        string? err = EnsureLocated(ct);
        if (err != null)
            return new CostumeWriteResult { Success = false, Message = err, SlotIndex = slotIndex };

        if (!WriteIds(slotIndex, ids, out string writeErr))
        {
            ResetAttachment();
            err = EnsureLocated(ct);
            if (err != null || !WriteIds(slotIndex, ids, out writeErr))
                return new CostumeWriteResult
                {
                    Success = false,
                    Message = writeErr.Length > 0 ? writeErr : "写入游戏内存失败，请确认已进入游戏存档。",
                    SlotIndex = slotIndex,
                };
        }

        if (!TryReadIds(_dataPtr, slotIndex, out uint[] verified))
            return new CostumeWriteResult { Success = false, Message = "写入后校验失败，请重新读取游戏当前外观。", SlotIndex = slotIndex };

        for (int i = 0; i < 5; i++)
        {
            if (verified[i] != ids[i])
                return new CostumeWriteResult
                {
                    Success = false,
                    Message = "写入后校验不一致，游戏可能已覆盖外观数据，请稍后重试。",
                    SlotIndex = slotIndex,
                };
        }

        return new CostumeWriteResult
        {
            Success = true,
            Message = "已写入游戏：5 个部位外观已更新。",
            SlotIndex = slotIndex,
            VerifiedIds = verified,
        };
    }

    private string? EnsureLocated(CancellationToken ct)
    {
        Process? proc = FindGameProcess();
        if (proc == null)
        {
            ResetAttachment();
            return "未检测到游戏进程，请先启动《怪物猎人：世界》并进入存档。";
        }

        if (_handle == IntPtr.Zero || _pid != proc.Id)
        {
            if (!Attach(proc, out string openErr)) return openErr;
        }
        else if (_dataPtr != 0)
        {
            return null;
        }

        _dataPtr = Locate(out string locateErr, ct);
        if (_dataPtr == 0)
        {
            return locateErr.Length > 0 ? locateErr : "未在游戏内存中找到角色外观数据。";
        }
        return null;
    }

    private bool Attach(Process proc, out string error)
    {
        error = "";
        ResetAttachment();

        int rights = PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_VM_OPERATION | PROCESS_QUERY_INFORMATION;
        IntPtr h = OpenProcess(rights, false, proc.Id);
        if (h == IntPtr.Zero) h = OpenProcess(PROCESS_ALL_ACCESS, false, proc.Id);
        if (h == IntPtr.Zero)
        {
            int code = Marshal.GetLastWin32Error();
            error = code == 5
                ? "无法访问游戏进程（权限不足）：请以管理员身份运行本助手后再试。"
                : $"无法打开游戏进程：{new Win32Exception(code).Message}";
            return false;
        }

        string title = "";
        try { title = proc.MainWindowTitle ?? ""; } catch { }
        int build = 0;
        var m = TitleBuild.Match(title);
        if (m.Success) int.TryParse(m.Groups[1].Value, out build);
        _gameBuild = build;
        _pattern = Versions.TryGetValue(build, out var p) ? p : Latest;

        _handle = h;
        _pid = proc.Id;
        _dataPtr = 0;
        return true;
    }

    private long Locate(out string error, CancellationToken ct)
    {
        error = "";
        if (_handle == IntPtr.Zero) return 0;

        // 枚举候选内存块：角色数据在游戏堆里属于 MEM_PRIVATE 且可读写；
        // 跳过 MEM_MAPPED 的游戏资源映射能少读一半以上内存。
        var chunks = new List<(ulong Addr, int Len)>();
        const ulong maxAddress = 0x7FFFFFFF0000UL;
        ulong addr = 0;
        int mbiSize = Marshal.SizeOf<MemoryBasicInformation64>();
        while (addr < maxAddress)
        {
            ct.ThrowIfCancellationRequested();
            if (VirtualQueryEx(_handle, new IntPtr((long)addr), out var mbi, new IntPtr(mbiSize)) == IntPtr.Zero)
                break;

            ulong baseAddr = mbi.BaseAddress;
            ulong regionSize = mbi.RegionSize;
            if (regionSize == 0)
            {
                if (addr > ulong.MaxValue - 0x1000) break;
                addr += 0x1000;
                continue;
            }

            ulong next = baseAddr + regionSize;
            if (next <= baseAddr) break;
            addr = next;

            if (mbi.State != MEM_COMMIT) continue;
            if (mbi.Type != MEM_PRIVATE) continue;
            if (mbi.AllocationProtect != PAGE_READWRITE && mbi.AllocationProtect != PAGE_EXECUTE_READWRITE) continue;
            if (mbi.Protect == 0 || mbi.Protect == 0x01) continue; // NOACCESS

            ulong regionEnd = baseAddr + regionSize;
            for (ulong c = baseAddr; c < regionEnd; c += ChunkSize)
            {
                int len = (int)Math.Min((ulong)ChunkSize, regionEnd - c);
                if (len >= 4) chunks.Add((c, len));
            }
        }

        long found = 0;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var ctsToken = cts.Token;
        try
        {
            Parallel.ForEach(chunks,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
                    CancellationToken = ctsToken,
                },
                () => new byte[ChunkSize],
                (chunk, state, buf) =>
                {
                    if (Volatile.Read(ref found) != 0)
                    {
                        state.Stop();
                        return buf;
                    }

                    long chunkBase = (long)chunk.Addr;
                    int start = (int)((_pattern.LastBits - (chunk.Addr & 0xFFF)) & 0xFFF);
                    if (ReadProcessMemory(_handle, new IntPtr(chunkBase), buf, chunk.Len, out int read) && read >= 4)
                    {
                        for (int pos = start; pos + 4 <= read; pos += 0x1000)
                        {
                            if (BitConverter.ToUInt32(buf, pos) != _pattern.Pattern) continue;
                            long candidate = chunkBase + pos - PatternToDataOffset;
                            if (ValidateCandidate(candidate) &&
                                Interlocked.CompareExchange(ref found, candidate, 0) == 0)
                            {
                                cts.Cancel();
                                return buf;
                            }
                        }
                    }
                    else
                    {
                        // 整块读失败时退化为按页只读 4 字节
                        byte[] four = new byte[4];
                        for (int pos = start; pos + 4 <= chunk.Len; pos += 0x1000)
                        {
                            if (!ReadProcessMemory(_handle, new IntPtr(chunkBase + pos), four, 4, out int r) || r < 4) continue;
                            if (BitConverter.ToUInt32(four, 0) != _pattern.Pattern) continue;
                            long candidate = chunkBase + pos - PatternToDataOffset;
                            if (ValidateCandidate(candidate) &&
                                Interlocked.CompareExchange(ref found, candidate, 0) == 0)
                            {
                                cts.Cancel();
                                return buf;
                            }
                        }
                    }
                    return buf;
                },
                _ => { });
        }
        catch (OperationCanceledException)
        {
            if (ct.IsCancellationRequested) throw;
        }

        if (found != 0) return found;
        error = $"未在游戏内存中找到角色外观数据（游戏版本 {(_gameBuild > 0 ? _gameBuild.ToString() : "未知")}）。请确认已进入存档；如果游戏刚更新，请反馈游戏版本号。";
        return 0;
    }

    private bool ValidateCandidate(long dataPtr)
    {
        if (dataPtr <= 0) return false;
        for (int slot = 0; slot < 3; slot++)
        {
            if (!TryReadIds(dataPtr, slot, out uint[] ids)) continue;
            int known = 0;
            foreach (uint v in ids)
                if (v == CostumeArmorCatalog.NothingId || CostumeArmorCatalog.IsKnownId(v))
                    known++;
            if (known >= 4) return true;
        }
        return false;
    }

    private bool TryReadIds(long dataPtr, int slot, out uint[] ids)
    {
        ids = new uint[5];
        if (_handle == IntPtr.Zero || dataPtr <= 0 || slot is < 0 or > 2) return false;
        long addr = dataPtr + (long)_pattern.SlotDistance * slot;
        byte[] buf = new byte[20];
        if (!ReadProcessMemory(_handle, new IntPtr(addr), buf, 20, out int read) || read < 20) return false;
        for (int i = 0; i < 5; i++) ids[i] = BitConverter.ToUInt32(buf, i * 4);
        return true;
    }

    private bool WriteIds(int slot, uint[] ids, out string error)
    {
        error = "";
        byte[] buf = new byte[20];
        for (int i = 0; i < 5; i++) BitConverter.GetBytes(ids[i]).CopyTo(buf, i * 4);
        long addr = _dataPtr + (long)_pattern.SlotDistance * slot;
        if (!WriteProcessMemory(_handle, new IntPtr(addr), buf, 20, out _))
        {
            int code = Marshal.GetLastWin32Error();
            error = $"写入游戏内存失败：{new Win32Exception(code).Message}";
            return false;
        }
        return true;
    }

    private static Process? FindGameProcess()
    {
        Process[] list;
        try { list = Process.GetProcessesByName(ProcessName); }
        catch { return null; }
        if (list.Length == 0) return null;
        Process? pick = list.FirstOrDefault(p =>
        {
            try { return p.MainWindowHandle != IntPtr.Zero; }
            catch { return false; }
        });
        if (pick == null) pick = list[0];
        foreach (var p in list)
            if (!ReferenceEquals(p, pick)) { try { p.Dispose(); } catch { } }
        return pick;
    }

    private void ResetAttachment()
    {
        if (_handle != IntPtr.Zero)
        {
            try { CloseHandle(_handle); } catch { }
        }
        _handle = IntPtr.Zero;
        _pid = 0;
        _dataPtr = 0;
    }

    public void Dispose()
    {
        ResetAttachment();
        _gate.Dispose();
    }
}
