using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using MhwSave.Core;

// 两种模式：
//   map  <path> <stepHex>                       按块统计零字节占比，用于定位"哪些区域仍是密文"
//   scan <path> <offsetHex> <lenStartHex> <lenEndHex> <slot>   扫描区间长度找可用参数
// 加 --decrypt 参数表示先按表解密 slot0..slot3 再出图。

Console.OutputEncoding = Encoding.UTF8;
if (args.Length < 2)
{
    Console.WriteLine("用法: probe map <path> <stepHex> [--decrypt]");
    Console.WriteLine("      probe scan <path> <offsetHex> <lenStartHex> <lenEndHex> <slot>");
    return 1;
}

string mode = args[0];
string path = args[1];
byte[] raw = File.ReadAllBytes(path);
byte[] data = SaveCrypto.IsDecrypted(raw) ? (byte[])raw.Clone() : SaveCrypto.DecryptOuter(raw);
Console.WriteLine($"外层解密: {data.Length:N0} 字节, magic=0x{SaveCrypto.ReadUInt32(data, 0):x8}, sha1={(SaveCrypto.VerifyBodyHash(data) ? "ok" : "bad")}");

if (mode == "map")
{
    int step = Convert.ToInt32(args[2], 16);
    bool doDecrypt = args.Length > 3 && args[3] == "--decrypt";
    if (doDecrypt)
    {
        foreach (var r in AesRegions.IceborneRegions)
            AesRegions.DecryptRegion(data, r);
        Console.WriteLine("已按硬编码表解密 4 个区间");
    }

    Console.WriteLine("offset      zero%   前16字节");
    for (int off = 0; off + step <= data.Length; off += step)
    {
        int zero = 0;
        for (int i = off; i < off + step; i++) if (data[i] == 0) zero++;
        var hex = new StringBuilder();
        for (int i = 0; i < 16 && off + i < data.Length; i++) hex.Append(data[off + i].ToString("x2"));
        Console.WriteLine($"0x{off:x8}  {100.0 * zero / step,6:N2}%  {hex}");
    }
    return 0;
}

if (mode == "diag")
{
    // 判定 slot1 校验块与 slot2 起点是否重叠：分别按布局 A / B 试解，看谁自洽
    string Hex(byte[] d, int off, int n) => Convert.ToHexString(d, off, n);
    double Zero(byte[] d, int off, int n)
    {
        int z = 0;
        for (int i = off; i < off + n; i++) if (d[i] == 0) z++;
        return 100.0 * z / n;
    }

    Console.WriteLine("原始 0x714658 (16B): " + Hex(data, 0x714658, 16));
    Console.WriteLine("原始 0x91DF18 (16B): " + Hex(data, 0x91DF18, 16));
    Console.WriteLine("原始 0x91E118 (16B): " + Hex(data, 0x91E118, 16));

    // 布局 A: slot1=(0x50AB98,0x2098C0) slot2=(0x714658,0x2098C0)
    var a = (byte[])data.Clone();
    var r1a = new AesRegion(0x50AB98, 0x2098C0, 1);
    AesRegions.DecryptRegion(a, r1a);
    Console.WriteLine($"[A] slot1 解密后校验={AesRegions.VerifyChecksum(a, r1a)}  零字节={Zero(a, 0x50AB98, 0x2098C0):N2}%");
    var sumsA = AesRegions.GenerateChecksum(a, 0x50AB98, 0x2098C0, 1);
    Console.WriteLine($"[A] slot1 重算校验块 = {Convert.ToHexString(sumsA, 0, 16)}");
    Console.WriteLine($"[A] 文件内 0x714658  = {Hex(a, 0x714658, 16)}");

    var r2a = new AesRegion(0x714658, 0x2098C0, 2);
    AesRegions.DecryptRegion(a, r2a);
    Console.WriteLine($"[A] slot2 解密后校验={AesRegions.VerifyChecksum(a, r2a)} 零字节={Zero(a, 0x714658, 0x2098C0):N2}%");
    Console.WriteLine($"[A] 前0x200零字节={Zero(a, 0x714658, 0x200):N2}%  0x714658={Hex(a, 0x714658, 32)}");
    Console.WriteLine($"[A] 0x714858={Hex(a, 0x714858, 32)}");

    // 布局 B: slot1=(0x50AB98,0x2096C0) slot2=(0x714858,0x2096C0)
    var b = (byte[])data.Clone();
    var r2b = new AesRegion(0x714858, 0x2096C0, 2);
    AesRegions.DecryptRegion(b, r2b);
    Console.WriteLine($"[B] slot2 解密后校验={AesRegions.VerifyChecksum(b, r2b)} 零字节={Zero(b, 0x714858, 0x2096C0):N2}%");
    Console.WriteLine($"[B] 0x714858={Hex(b, 0x714858, 32)}");
    var sb2 = new StringBuilder();
    int cnt = 0;
    for (int i = 0x714858; i < 0x714858 + 0x8000 && cnt < 10; i++)
    {
        byte c = b[i];
        if (c >= 0x20 && c < 0x7F) sb2.Append((char)c);
        else { if (sb2.Length >= 4) { Console.WriteLine($"    [B] 0x{i:x6} {sb2}"); cnt++; } sb2.Clear(); }
    }
    return 0;
}

if (mode == "items")
{
    // 在解密后的角色槽里定位 itemBox：由 4 段 8 字节记录组成（道具/弹药/素材/装饰品）
    // base: 200+200+800+200=1400 条；Iceborne: 200+200+1250+500=2150 条
    // 判据：窗口内记录要么是 (id!=0, qty 合理)，要么是全零；再校验其后紧跟装备数组（每条 126B，+4 为类型 0..4）
    foreach (var r in AesRegions.IceborneRegions)
        AesRegions.DecryptRegion(data, r);

    int[] counts = { 2150, 1400 };
    foreach (var r in AesRegions.IceborneRegions)
    {
        if (r.Slot > 2) continue;
        Console.WriteLine($"\n===== slot{r.Slot}  0x{r.Offset:x} =====");

        int start = r.Offset, end = r.Offset + r.Length;
        int n = (end - start) / 8;
        var ok = new bool[n];
        for (int i = 0; i < n; i++)
        {
            int p = start + i * 8;
            uint id = SaveCrypto.ReadUInt32(data, p);
            uint qty = SaveCrypto.ReadUInt32(data, p + 4);
            ok[i] = (id == 0 && qty == 0) || (id >= 1 && id <= 4000 && qty >= 1 && qty <= 9999);
        }
        var prefix = new int[n + 1];
        for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + (ok[i] ? 1 : 0);

        foreach (int cnt in counts)
        {
            var hits = new List<(double score, int idx, int eqScore)>();
            for (int i = 0; i + cnt <= n; i++)
            {
                int s = prefix[i + cnt] - prefix[i];
                double score = (double)s / cnt;
                if (score < 0.95) continue;

                // 校验后面 2500 条装备记录（126B/条，+4 处为类型）
                int eqPos = start + (i + cnt) * 8;
                int plausible = 0, total = 0;
                for (int j = 0; j < 2500 && eqPos + j * 126 + 126 <= end; j++, total++)
                {
                    uint t = SaveCrypto.ReadUInt32(data, eqPos + j * 126 + 4);
                    if (t <= 4) plausible++;
                }
                int eqScore = total == 0 ? -1 : (int)(100.0 * plausible / total);
                hits.Add((score, i, eqScore));
            }

            var best = hits.OrderByDescending(h => h.eqScore).ThenByDescending(h => h.score).Take(3).ToList();
            if (best.Count == 0) { Console.WriteLine($"  记录数 {cnt}: 无命中"); continue; }
            foreach (var h in best)
                Console.WriteLine($"  记录数 {cnt}: 偏移=0x{start + h.idx * 8:x} 记录吻合={h.score:P1} 装备数组类型合理={h.eqScore}%");

            var top = best[0];
            int boxPos = start + top.idx * 8;
            Console.WriteLine($"  → 取 0x{boxPos:x}，道具段前 8 条 / 装饰品段(最后 {cnt - 1650} 条)非空项：");
            for (int k = 0; k < 8; k++)
            {
                uint id = SaveCrypto.ReadUInt32(data, boxPos + k * 8);
                uint qty = SaveCrypto.ReadUInt32(data, boxPos + k * 8 + 4);
                if (id != 0) Console.Write($"[{id}x{qty}] ");
            }
            Console.WriteLine();
            int decoStart = boxPos + (cnt - (cnt == 2150 ? 500 : 200)) * 8;
            var deco = new List<string>();
            for (int k = 0; k < (cnt == 2150 ? 500 : 200); k++)
            {
                uint id = SaveCrypto.ReadUInt32(data, decoStart + k * 8);
                uint qty = SaveCrypto.ReadUInt32(data, decoStart + k * 8 + 4);
                if (id != 0) deco.Add($"{id}x{qty}");
            }
            Console.WriteLine($"    装饰品 {deco.Count} 种: {string.Join(" ", deco.Take(24))}{(deco.Count > 24 ? " ..." : "")}");
        }
    }
    return 0;
}

if (mode == "box")
{
    // 用「三槽相对偏移一致」锁定 itemBox = 槽首 + 0x1160C0，装备数组紧随其后
    foreach (var r in AesRegions.IceborneRegions)
        AesRegions.DecryptRegion(data, r);

    const int BoxRel = 0x1160C0;
    const int Items = 200, Ammo = 200, Materials = 1250, Decos = 500;
    int[] segStart = { 0, Items, Items + Ammo, Items + Ammo + Materials };
    int[] segLen = { Items, Ammo, Materials, Decos };
    string[] segName = { "道具", "弹药", "素材", "装饰品" };

    foreach (var r in AesRegions.IceborneRegions)
    {
        if (r.Slot > 2) continue;
        int box = r.Offset + BoxRel;
        Console.WriteLine($"\n===== slot{r.Slot}  itemBox=0x{box:x} =====");

        for (int s = 0; s < 4; s++)
        {
            int nonZero = 0;
            var sample = new List<string>();
            for (int k = 0; k < segLen[s]; k++)
            {
                int p = box + (segStart[s] + k) * 8;
                uint id = SaveCrypto.ReadUInt32(data, p);
                uint qty = SaveCrypto.ReadUInt32(data, p + 4);
                if (id == 0) continue;
                nonZero++;
                if (sample.Count < 6) sample.Add($"{id}x{qty}");
            }
            Console.WriteLine($"  [{segName[s]}] 非空 {nonZero}/{segLen[s]}  例: {string.Join(" ", sample)}");
        }

        int eq = box + (Items + Ammo + Materials + Decos) * 8;
        Console.WriteLine($"  装备数组=0x{eq:x} (槽首+0x{eq - r.Offset:x})  前 16 条:");
        var line = new StringBuilder();
        for (int j = 0; j < 16; j++)
        {
            int p = eq + j * 126;
            uint si = SaveCrypto.ReadUInt32(data, p);
            uint ty = SaveCrypto.ReadUInt32(data, p + 4);
            uint ci = SaveCrypto.ReadUInt32(data, p + 8);
            uint d1 = SaveCrypto.ReadUInt32(data, p + 20);
            line.Append($"[si={si},t={ty},id={ci},d1={(d1 == uint.MaxValue ? -1 : d1)}] ");
        }
        Console.WriteLine("    " + line);

        int types = 0, nonZeroRec = 0;
        for (int j = 0; j < 2500; j++)
        {
            int p = eq + j * 126;
            if (p + 126 > r.Offset + r.Length) break;
            uint ty = SaveCrypto.ReadUInt32(data, p + 4);
            uint si = SaveCrypto.ReadUInt32(data, p);
            if (si != 0 || ty != 0) { nonZeroRec++; if (ty <= 4) types++; }
        }
        Console.WriteLine($"  2500 条中非空 {nonZeroRec} 条，类型合法 {types} 条");

        // 类型直方图 + 首批真实条目（Type != 0）
        var hist = new int[6];
        var reals = new List<string>();
        for (int j = 0; j < 2500; j++)
        {
            int p = eq + j * 126;
            if (p + 126 > r.Offset + r.Length) break;
            uint ty = SaveCrypto.ReadUInt32(data, p + 4);
            uint ci = SaveCrypto.ReadUInt32(data, p + 8);
            uint si = SaveCrypto.ReadUInt32(data, p);
            if (ty <= 5) hist[ty]++;
            if (ty >= 1 && ci != 0 && reals.Count < 8)
                reals.Add($"#{j}(si={(si == uint.MaxValue ? -1 : si)},t={ty},id={ci})");
        }
        Console.WriteLine($"  类型直方图: None={hist[0]} 防具={hist[1]} 武器={hist[2]} 护石={hist[3]} 猎虫={hist[4]} 其它={hist[5]}");
        Console.WriteLine($"  首批真实条目: {string.Join(" ", reals)}");

        // 在整槽范围内找「真实条目最密集」的 126B 步进起点，确认真正的数组位置
        int bestReal = -1, bestPos = -1;
        for (int p = r.Offset; p + 200 * 126 <= r.Offset + r.Length; p += 4)
        {
            int cnt = 0;
            for (int j = 0; j < 60; j++)
            {
                uint t = SaveCrypto.ReadUInt32(data, p + j * 126 + 4);
                uint c = SaveCrypto.ReadUInt32(data, p + j * 126 + 8);
                if (t >= 1 && t <= 4 && c > 0 && c < 4000) cnt++;
            }
            if (cnt > bestReal) { bestReal = cnt; bestPos = p; }
        }
        Console.WriteLine($"  真实条目最密集窗口: 0x{bestPos:x} (槽首+0x{bestPos - r.Offset:x}) 60 条中 {bestReal} 条像装备");
    }
    return 0;
}

if (mode == "deco")
{
    var save = MhwSaveFile.Load(args[1]);
    foreach (var slot in save.Slots)
    {
        if (slot.IsEmpty) continue;
        Console.WriteLine($"\n===== slot{slot.SlotNumber} {slot.DisplayName} 珠子 {slot.Box.Decorations.Count} 种 =====");
        int mapped = 0;
        foreach (var d in slot.Box.DecorationsByQuantity().Take(40))
        {
            var info = DecorationCatalog.Lookup(d.ItemId);
            if (info != null) mapped++;
            string skills = info == null ? "?" : string.Join(" / ", info.Skills.Select(s => $"{s.Name} Lv{s.Level}"));
            Console.WriteLine($"  id={d.ItemId,5} x{d.Quantity,-4} slot{info?.Slot.ToString() ?? "-"}  {(info?.NameCn ?? "（未收录）"),-18} {skills}");
        }
        int allMapped = slot.Box.Decorations.Count(d => DecorationCatalog.Lookup(d.ItemId) != null);
        Console.WriteLine($"  映射命中 {allMapped}/{slot.Box.Decorations.Count} 种");
    }
    return 0;
}

if (mode == "eq")
{
    // 精确定位装备数组起点：2500 条 × 126 字节，+0=SortIndex, +4=Type(0..4), +8=ClassId(<4000)
    foreach (var r in AesRegions.IceborneRegions)
        AesRegions.DecryptRegion(data, r);

    const int RecSize = 126, MaxRecords = 2500;
    foreach (var r in AesRegions.IceborneRegions)
    {
        if (r.Slot > 2) continue;
        Console.WriteLine($"\n===== slot{r.Slot} =====");
        int start = r.Offset, end = r.Offset + r.Length;
        int bestPos = -1, bestHits = -1;

        for (int p = start; p + 6 * RecSize + 4 <= end; p += 4)
        {
            int quick = 0;
            for (int j = 0; j < 6; j++)
            {
                uint t = SaveCrypto.ReadUInt32(data, p + j * RecSize + 4);
                uint c = SaveCrypto.ReadUInt32(data, p + j * RecSize + 8);
                if (t <= 4 && c < 4000) quick++;
            }
            if (quick < 6) continue;

            int hits = 0;
            for (int j = 0; j < MaxRecords && p + j * RecSize + 8 <= end; j++)
            {
                uint t = SaveCrypto.ReadUInt32(data, p + j * RecSize + 4);
                uint c = SaveCrypto.ReadUInt32(data, p + j * RecSize + 8);
                if (t <= 4 && c < 4000) hits++;
            }
            if (hits > bestHits) { bestHits = hits; bestPos = p; }
        }

        if (bestPos < 0) { Console.WriteLine("  未找到装备数组"); continue; }
        Console.WriteLine($"  装备数组起点=0x{bestPos:x}  合理记录 {bestHits}/2500  (距槽首 0x{bestPos - start:x})");

        int boxStart = bestPos - 2150 * 8;
        Console.WriteLine($"  反推 itemBox 起点=0x{boxStart:x}  装饰品段=0x{boxStart + 1650 * 8:x}");

        // 校验装饰品段：ID 应主要落在 700-900 / 2000-2400 两簇
        int decoNonZero = 0, inCluster = 0;
        for (int k = 0; k < 500; k++)
        {
            uint id = SaveCrypto.ReadUInt32(data, boxStart + 1650 * 8 + k * 8);
            uint qty = SaveCrypto.ReadUInt32(data, boxStart + 1650 * 8 + k * 8 + 4);
            if (id == 0) continue;
            decoNonZero++;
            if ((id >= 700 && id <= 950) || (id >= 2000 && id <= 2400)) inCluster++;
            if (qty == 0) { Console.WriteLine($"    异常：id={id} 数量为 0"); }
        }
        Console.WriteLine($"  装饰品非空 {decoNonZero} 条，其中落在 ID 特征簇 {inCluster} 条 ({(decoNonZero == 0 ? 0 : 100.0 * inCluster / decoNonZero):N1}%)");

        // 打印前 12 条装备
        Console.Write("  装备前 12 条 (SortIndex,Type,ClassId,Deco1..3): ");
        for (int j = 0; j < 12; j++)
        {
            int p = bestPos + j * RecSize;
            uint si = SaveCrypto.ReadUInt32(data, p);
            uint ty = SaveCrypto.ReadUInt32(data, p + 4);
            uint ci = SaveCrypto.ReadUInt32(data, p + 8);
            Console.Write($"[{si},{ty},{ci}] ");
        }
        Console.WriteLine();
    }
    return 0;
}

if (mode == "slots")
{
    // 四个区间解密后，按 16 字节一行 dump 各槽前 0x60 字节，用来看槽头字段
    foreach (var r in AesRegions.IceborneRegions)
        AesRegions.DecryptRegion(data, r);

    string HexDump(int baseOff, int len)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < len; i += 16)
        {
            sb.Append($"  0x{baseOff + i:x6}  ");
            var ascii = new StringBuilder();
            for (int j = 0; j < 16; j++)
            {
                byte c = data[baseOff + i + j];
                sb.Append(c.ToString("x2")).Append(' ');
                ascii.Append(c >= 0x20 && c < 0x7F ? (char)c : '.');
            }
            sb.Append(" |").Append(ascii).Append('|').AppendLine();
        }
        return sb.ToString();
    }

    foreach (var r in AesRegions.IceborneRegions)
    {
        Console.WriteLine($"[{r.Name}] 0x{r.Offset:x} 槽头 64 字节:");
        Console.Write(HexDump(r.Offset, 64));

        int nameLen = 0;
        while (nameLen < 64 && data[r.Offset + 4 + nameLen] != 0) nameLen++;
        string name = Encoding.UTF8.GetString(data, r.Offset + 4, Math.Min(nameLen, 64));
        Console.WriteLine($"    名字(+4, 64B UTF8) = \"{name}\"");
        Console.WriteLine($"    +0x44 HR={SaveCrypto.ReadUInt32(data, r.Offset + 0x44)}  " +
                          $"MR={SaveCrypto.ReadUInt32(data, r.Offset + 0x48)}  " +
                          $"zeni={SaveCrypto.ReadUInt32(data, r.Offset + 0x4c)}  " +
                          $"RP={SaveCrypto.ReadUInt32(data, r.Offset + 0x50)}  " +
                          $"playtime={SaveCrypto.ReadUInt32(data, r.Offset + 0x5c)}");
    }
    return 0;
}

if (mode == "raw")
{
    // probe raw <path> <offsetHex> <lenHex>：不做 AES，直接看外层解密后的区间内容
    int off2 = Convert.ToInt32(args[2], 16);
    int len2 = Convert.ToInt32(args[3], 16);
    int zero = 0;
    for (int i = off2; i < off2 + len2; i++) if (data[i] == 0) zero++;
    Console.WriteLine($"区间 0x{off2:x}..0x{off2 + len2:x} 零字节={100.0 * zero / len2:N2}%");

    var sb = new StringBuilder();
    int startPos = off2, count = 0;
    for (int i = off2; i < off2 + len2 && count < 40; i++)
    {
        byte b = data[i];
        if (b >= 0x20 && b < 0x7F) { if (sb.Length == 0) startPos = i; sb.Append((char)b); }
        else
        {
            if (sb.Length >= 4) { Console.WriteLine($"  0x{startPos:x6}  {sb}"); count++; }
            sb.Clear();
        }
    }
    Console.WriteLine("前 64 字节: " + Convert.ToHexString(data, off2, 64));
    return 0;
}

if (mode == "scan")
{
    int offset = Convert.ToInt32(args[2], 16);
    int lenStart = Convert.ToInt32(args[3], 16);
    int lenEnd = Convert.ToInt32(args[4], 16);
    int slot = int.Parse(args[5], CultureInfo.InvariantCulture);

    var sw = Stopwatch.StartNew();
    int attempts = 0;
    var work = new byte[data.Length];
    for (int len = lenStart; len <= lenEnd; len += 16)
    {
        if ((long)offset + len + 0x200 > data.Length) continue;
        Buffer.BlockCopy(data, 0, work, 0, data.Length);
        var region = new AesRegion(offset, len, slot);
        AesRegions.DecryptRegion(work, region);
        attempts++;
        if (AesRegions.VerifyChecksum(work, region))
        {
            double zero = 0;
            for (int i = offset; i < offset + len; i++) if (work[i] == 0) zero++;
            Console.WriteLine($"PASS offset=0x{offset:x} len=0x{len:x} slot={slot} 零字节={zero / len:P1} {sw.Elapsed.TotalSeconds:N1}s");
        }
    }
    Console.WriteLine($"扫描 {attempts} 个长度，用时 {sw.Elapsed.TotalSeconds:N1}s");
    return 0;
}

Console.WriteLine("未知模式");
return 1;
