using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MhwSave.Core;

/// <summary>一个 AES 区间的校验结论。</summary>
public sealed record RegionStatus(AesRegion Region, bool ChecksumValid, double ZeroRatio, List<string> SampleStrings);

/// <summary>
/// 怪物猎人：世界（Iceborne）存档容器。
/// 职责：读文件 → 解外层 Blowfish → 读头部 → 解内层 AES 区间 → 报告结构。
/// 全程只读，不提供任何写回方法。
/// </summary>
public sealed class MhwSaveFile
{
    public string FilePath { get; }
    public byte[] Data { get; }
    public bool WasEncrypted { get; }

    public uint Magic { get; }
    public uint VersionA { get; }
    public uint VersionB { get; }
    public ulong DataSize { get; }
    public ulong SteamId { get; }
    public ulong AccountId { get; }
    public bool HashValid { get; }
    public long[] SectionTable { get; }
    public IReadOnlyList<RegionStatus> Regions { get; }

    /// <summary>角色槽 0..2（slot3 是系统区，不是角色）。</summary>
    public IReadOnlyList<CharacterSlot> Slots { get; }

    private MhwSaveFile(string path, byte[] data, bool wasEncrypted, bool decryptRegions)
    {
        FilePath = path;
        Data = data;
        WasEncrypted = wasEncrypted;

        Magic = SaveCrypto.ReadUInt32(data, 0x00);
        VersionA = SaveCrypto.ReadUInt32(data, 0x04);
        VersionB = SaveCrypto.ReadUInt32(data, 0x08);
        DataSize = SaveCrypto.ReadUInt64(data, 0x20);
        SteamId = SaveCrypto.ReadUInt64(data, 0x28);
        AccountId = SaveCrypto.ToAccountId(SteamId);
        HashValid = SaveCrypto.VerifyBodyHash(data);

        SectionTable = new long[4];
        for (int i = 0; i < 4; i++)
            SectionTable[i] = (long)SaveCrypto.ReadUInt64(data, 0x40 + i * 8);

        var list = new List<RegionStatus>();
        var slots = new List<CharacterSlot>();
        if (decryptRegions)
        {
            foreach (var region in AesRegions.IceborneRegions)
            {
                if (region.ChecksumOffset + 0x200 > data.Length)
                    continue;

                AesRegions.DecryptRegion(data, region);
                list.Add(new RegionStatus(
                    region,
                    AesRegions.VerifyChecksum(data, region),
                    ZeroRatio(data, region.Offset, region.Length),
                    SampleStrings(data, region.Offset, region.Length)));
            }

            foreach (var region in AesRegions.IceborneRegions)
            {
                if (region.Slot <= 2 && region.ChecksumOffset + 0x200 <= data.Length)
                    slots.Add(CharacterSlot.Read(data, region));
            }
            slots.Sort((a, b) => a.SlotNumber.CompareTo(b.SlotNumber));
        }
        Regions = list;
        Slots = slots;
    }

    public static MhwSaveFile Load(string path, bool decryptRegions = true)
    {
        byte[] raw = File.ReadAllBytes(path);
        bool alreadyDecrypted = SaveCrypto.IsDecrypted(raw);
        byte[] data = alreadyDecrypted ? (byte[])raw.Clone() : SaveCrypto.DecryptOuter(raw);

        if (!SaveCrypto.IsDecrypted(data))
            throw new InvalidDataException("解密后 magic 不正确，可能不是 Iceborne 存档或版本不匹配");

        return new MhwSaveFile(path, data, !alreadyDecrypted, decryptRegions);
    }

    private static double ZeroRatio(byte[] data, int offset, int length)
    {
        int hit = 0;
        for (int i = offset; i < offset + length; i++)
            if (data[i] == 0) hit++;
        return (double)hit / length;
    }

    private static List<string> SampleStrings(byte[] data, int offset, int length)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        int start = offset;
        for (int i = offset; i < offset + length; i++)
        {
            byte b = data[i];
            if (b >= 0x20 && b < 0x7F)
            {
                if (sb.Length == 0) start = i;
                sb.Append((char)b);
            }
            else
            {
                if (sb.Length >= 5)
                {
                    result.Add($"0x{start:x6}  {sb}");
                    if (result.Count >= 12) return result;
                }
                sb.Clear();
            }
        }
        return result;
    }

    public string DescribeHeader()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"文件          : {FilePath}");
        sb.AppendLine($"大小          : {Data.Length:N0} 字节");
        sb.AppendLine($"原始加密      : {WasEncrypted}");
        sb.AppendLine($"magic         : 0x{Magic:x8}（文件内字节序 01 00 00 00）");
        sb.AppendLine($"头部 0x04     : 0x{VersionA:x8}（{VersionA}）");
        sb.AppendLine($"头部 0x08     : 0x{VersionB:x8}（{VersionB}）");
        sb.AppendLine($"data_size     : {DataSize:N0}（文件长-0x40 = {Data.Length - 0x40:N0}）");
        sb.AppendLine($"steam_id      : {SteamId}  → 账号 {AccountId}");
        sb.AppendLine($"body SHA-1    : {(HashValid ? "通过" : "不匹配")}");
        var st = new StringBuilder();
        for (int i = 0; i < SectionTable.Length; i++)
            st.Append($"#{i}=0x{SectionTable[i]:x}  ");
        sb.AppendLine($"段表 0x40     : {st}");
        return sb.ToString();
    }

    public string DescribeSlots()
    {
        var sb = new StringBuilder();
        foreach (var s in Slots)
            sb.AppendLine(s.Describe());
        return sb.ToString();
    }

    public string DescribeRegions()
    {
        var sb = new StringBuilder();
        foreach (var r in Regions)
        {
            string label = r.Region.Slot == 3 ? "系统区" : r.Region.Name;
            sb.AppendLine($"[{label}] offset=0x{r.Region.Offset:x} len=0x{r.Region.Length:x} " +
                          $"校验={(r.ChecksumValid ? "通过" : "失败")}  零字节={r.ZeroRatio:P1}");
            foreach (var s in r.SampleStrings)
                sb.AppendLine("    " + s);
        }
        return sb.ToString();
    }
}
