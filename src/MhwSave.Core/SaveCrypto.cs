using System;
using System.Security.Cryptography;
using System.Text;

namespace MhwSave.Core;

/// <summary>
/// 存档外层：字节序翻转 + Blowfish-ECB。以及 CRC32 / SHA-1 等基础工具。
/// </summary>
public static class SaveCrypto
{
    /// <summary>外层 Blowfish 密钥（ASCII，34 字节）。</summary>
    public static readonly byte[] BlowfishKey = Encoding.UTF8.GetBytes("xieZjoe#P2134-3zmaghgpqoe0z8$3azeq");

    public const int HeaderSize = 0x40;

    /// <summary>每 4 字节为一组做字节翻转（整份文件应用两次即可还原）。</summary>
    public static void SwapWord4(byte[] buffer)
    {
        for (int i = 0; i + 3 < buffer.Length; i += 4)
        {
            byte b0 = buffer[i];
            byte b1 = buffer[i + 1];
            buffer[i] = buffer[i + 3];
            buffer[i + 1] = buffer[i + 2];
            buffer[i + 2] = b1;
            buffer[i + 3] = b0;
        }
    }

    /// <summary>解密外层，返回新的字节数组（不修改入参）。</summary>
    public static byte[] DecryptOuter(byte[] encrypted)
    {
        if (encrypted.Length % 8 != 0)
            throw new InvalidOperationException($"文件长度 {encrypted.Length} 不是 8 的倍数，不是有效的存档容器");

        var buffer = (byte[])encrypted.Clone();
        SwapWord4(buffer);

        var blowfish = new Blowfish(BlowfishKey);
        for (int i = 0; i + 8 <= buffer.Length; i += 8)
            blowfish.DecryptBlock(buffer, i);

        SwapWord4(buffer);
        return buffer;
    }

    /// <summary>头部 magic 判定：已解密的文件开头是 01 00 00 00。</summary>
    public static bool IsDecrypted(byte[] data) =>
        data.Length >= 4 && data[0] == 1 && data[1] == 0 && data[2] == 0 && data[3] == 0;

    /// <summary>明文 [0x40..EOF] 的 SHA-1，按 4 字节翻转后与头部 0x0C 处 20 字节比对。</summary>
    public static byte[] ComputeBodyHash(byte[] decrypted)
    {
        using var sha1 = SHA1.Create();
        var digest = sha1.ComputeHash(decrypted, HeaderSize, decrypted.Length - HeaderSize);
        SwapWord4(digest);
        return digest;
    }

    public static bool VerifyBodyHash(byte[] decrypted)
    {
        var expected = ComputeBodyHash(decrypted);
        for (int i = 0; i < 20; i++)
        {
            if (decrypted[0x0C + i] != expected[i])
                return false;
        }
        return true;
    }

    /// <summary>标准 CRC32，可指定初始值（LSFR 初值），不做最终取反。</summary>
    public static uint Crc32(uint initialValue, byte[] data, int offset, int length)
    {
        uint crc = initialValue;
        for (int i = offset; i < offset + length; i++)
        {
            uint temp = (crc ^ data[i]) & 0xFF;
            for (int j = 0; j < 8; j++)
                temp = (temp & 1) != 0 ? (temp >> 1) ^ 0xEDB88320u : temp >> 1;
            crc >>= 8;
            crc ^= temp;
        }
        return crc;
    }

    /// <summary>对 int 数组按小端逐字节做 CRC32。</summary>
    public static uint Crc32(uint initialValue, int[] data, int offset, int length)
    {
        uint crc = initialValue;
        for (int i = offset; i < offset + length; i++)
        {
            uint value = unchecked((uint)data[i]);
            for (int j = 0; j < 4; j++)
            {
                uint temp = (crc ^ (value >> (8 * j))) & 0xFF;
                for (int k = 0; k < 8; k++)
                    temp = (temp & 1) != 0 ? (temp >> 1) ^ 0xEDB88320u : temp >> 1;
                crc >>= 8;
                crc ^= temp;
            }
        }
        return crc;
    }

    public static uint ReadUInt32(byte[] data, int offset) =>
        (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));

    public static ulong ReadUInt64(byte[] data, int offset) =>
        ReadUInt32(data, offset) | ((ulong)ReadUInt32(data, offset + 4) << 32);

    public static int ReadInt32(byte[] data, int offset) => unchecked((int)ReadUInt32(data, offset));

    /// <summary>SteamID64 → 账号 ID（userdata 目录名）。</summary>
    public static ulong ToAccountId(ulong steamId64) => steamId64 >= 76561197960265728UL
        ? steamId64 - 76561197960265728UL
        : 0;
}
