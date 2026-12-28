using System;
using System.Security.Cryptography;

namespace MhwSave.Core;

/// <summary>Iceborne 存档中的一个 AES 加密区间。</summary>
public readonly record struct AesRegion(int Offset, int Length, int Slot)
{
    public int ChecksumOffset => Offset + Length;
    public string Name => $"slot{Slot}";
}

/// <summary>
/// 内层保护：AES-128-ECB，32 把密钥按区间分段使用，密钥由校验块 CRC32 推导，并与 0x200 字节 salt 交错异或。
/// 同时提供校验块（0x200）的生成与验证。
/// </summary>
public static class AesRegions
{
    public const uint CrcInit = 0xA37A55D7;

    /// <summary>Iceborne 版本的四个加密区间。</summary>
    public static readonly AesRegion[] IceborneRegions =
    {
        new(0x70,     0x0DA50, 3),
        new(0x3010D8, 0x2098C0, 0),
        new(0x50AB98, 0x2098C0, 1),
        new(0x714658, 0x2098C0, 2),
    };

    public static byte[] GenerateSalt(int keySalt)
    {
        var salt = new byte[0x200];
        uint c = unchecked((uint)keySalt) ^ 0x4BF0CF23u;
        uint offset = 0x5D7;
        // 注意：Java 此处为 >>> （无符号右移）。keySalt 为负时若用有符号右移，offsetChange 会算错，salt 全废。
        uint saltU = unchecked((uint)keySalt);
        uint offsetChange = ((saltU >> 24) + ((saltU >> 16) & 0xFF) + ((saltU >> 8) & 0xFF) + (saltU & 0xFF)) + 1;

        for (int i = 0; i < 0x200; i += 4)
        {
            uint saltInt = unchecked((uint)Tables.IntConstants[(int)(offset & 0xFFF)]) ^ c;
            if ((saltInt & 0x7) == 1)
                saltInt ^= 0x0BD75F29u;

            salt[i] = (byte)saltInt;
            salt[i + 1] = (byte)(saltInt >> 8);
            salt[i + 2] = (byte)(saltInt >> 16);
            salt[i + 3] = (byte)(saltInt >> 24);

            offset += offsetChange;
        }
        return salt;
    }

    public static byte[][] GenerateKeys(int keySalt, byte[] salt)
    {
        var keys = new byte[0x20][];
        uint c1 = 0x5A8B79A9u ^ (uint)keySalt;
        uint c2 = 0x34616F90u ^ (uint)keySalt;
        uint c3 = 0xC4C638DFu ^ (uint)keySalt;
        uint c4 = 0x94FB64E8u ^ (uint)keySalt;

        for (int i = 0; i < 0x20; i++)
        {
            uint encoded = (uint)(salt[i << 2] | (salt[(i << 2) + 1] << 8) | (salt[(i << 2) + 2] << 16) | (salt[(i << 2) + 3] << 24));
            var key = new byte[0x10];

            uint k = encoded ^ c1;
            key[0] = (byte)k; key[1] = (byte)(k >> 8); key[2] = (byte)(k >> 16); key[3] = (byte)(k >> 24);
            k = encoded ^ c2;
            key[4] = (byte)k; key[5] = (byte)(k >> 8); key[6] = (byte)(k >> 16); key[7] = (byte)(k >> 24);
            k = encoded ^ c3;
            key[8] = (byte)k; key[9] = (byte)(k >> 8); key[10] = (byte)(k >> 16); key[11] = (byte)(k >> 24);
            k = encoded ^ c4;
            key[12] = (byte)k; key[13] = (byte)(k >> 8); key[14] = (byte)(k >> 16); key[15] = (byte)(k >> 24);

            keys[i] = key;
        }
        return keys;
    }

    public static int[] GenerateKeyLength(int keySalt, int length)
    {
        var keyLength = new int[0x20];
        int averageLengthInt = length >> 5;
        float averageLengthFloat = averageLengthInt;
        int expectedLength = averageLengthInt;

        for (int i = 0; i < 31; i++)
        {
            int idx = Tables.IntConstants[((keySalt + i) & 0xFFF) ^ 0x5D7] & 0xFFF;
            float variation = Tables.FloatConstants[idx ^ 0x885];
            keyLength[i] = ((int)((variation - 0.5f) * averageLengthFloat) + expectedLength + 0xF) & unchecked((int)0xFFFFFFF0);
            expectedLength += averageLengthInt;
        }
        keyLength[31] = length;
        return keyLength;
    }

    /// <summary>解密单个区间（就地修改 <paramref name="save"/>）。</summary>
    public static void DecryptRegion(byte[] save, AesRegion region)
    {
        int keySalt = unchecked((int)SaveCrypto.Crc32(CrcInit, save, region.ChecksumOffset, 0x200));
        byte[] salt = GenerateSalt(keySalt);
        byte[][] keys = GenerateKeys(keySalt, salt);
        int[] keyLength = GenerateKeyLength(keySalt, region.Length);

        int offset = region.Offset;
        int saveOffset = offset;
        var blockIn = new byte[16];
        var blockOut = new byte[16];

        using var aes = Aes.Create();
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.None;

        for (int i = 0; i < 0x20; i++)
        {
            int saltOffset = 0;
            using var decryptor = aes.CreateDecryptor(keys[i], null);
            while (saveOffset < keyLength[i] + offset)
            {
                int branch = (salt[saltOffset & 0x1FF] & 1) == 0 ? 4 : 0;

                for (int k = 0; k < 4; k++)
                    save[saveOffset - branch + 4 + k] ^= salt[(saltOffset + 8 + k) & 0x1FF];
                for (int k = 0; k < 4; k++)
                    save[saveOffset - branch + 12 + k] ^= salt[(saltOffset + 12 + k) & 0x1FF];

                Buffer.BlockCopy(save, saveOffset, blockIn, 0, 16);
                decryptor.TransformBlock(blockIn, 0, 16, blockOut, 0);
                Buffer.BlockCopy(blockOut, 0, save, saveOffset, 16);

                for (int k = 0; k < 4; k++)
                    save[saveOffset + branch + k] ^= salt[(saltOffset + k) & 0x1FF];
                for (int k = 0; k < 4; k++)
                    save[saveOffset + branch + 8 + k] ^= salt[(saltOffset + 4 + k) & 0x1FF];

                saltOffset += 4;
                saveOffset += 16;
            }
        }
    }

    /// <summary>按明文区间计算 0x200 校验块。</summary>
    public static byte[] GenerateChecksum(byte[] save, int offset, int length, int saveSlot)
    {
        var checksum = new byte[0x200];
        int[] constants = { 0x55012174, 0x09FA3690, 0x4F5AE762, unchecked((int)0xA37A55D7) };
        int[] generators =
        {
            0x2EA10CEB, 0x204DE35E, 0x4BF0CF23, 0x72B401FD,
            0x5CDD1F19, 0x681BA6CF, 0x0626B4CA, 0x7C8B3AF0
        };

        int lengthInt = length >> 3;
        var hashLookup = new int[8];
        var partialCrcs = new int[8];
        var crcLengths = new int[8];
        var slotConstants = new int[8];

        for (int i = 0; i < 8; i++)
            slotConstants[i] = generators[i] ^ constants[(-saveSlot - i - 1) & 3];

        for (int i = 0; i < 7; i++)
        {
            float variation = Tables.FloatConstants[(slotConstants[i] + Tables.IntConstants[slotConstants[i] & 0xFFF]) & 0xFFF];
            crcLengths[i] = (int)((variation - 0.5f) * lengthInt) + (i + 1) * lengthInt;
        }
        crcLengths[7] = length;

        uint crcInit = unchecked((uint)slotConstants[0]);
        int cursor = offset;
        int currentLength = crcLengths[0];

        for (int i = 0; i < 8; i++)
        {
            partialCrcs[i] = unchecked((int)SaveCrypto.Crc32(crcInit, save, cursor, currentLength));
            if (i < 7)
            {
                cursor += currentLength;
                currentLength = crcLengths[i + 1] - crcLengths[i];
                crcInit = unchecked((uint)(partialCrcs[i] ^ slotConstants[i + 1]));
            }
        }

        for (int i = 0; i < 7; i++)
            hashLookup[i] = slotConstants[i] ^ partialCrcs[i] ^ partialCrcs[7];
        hashLookup[7] = slotConstants[7] ^ partialCrcs[7];

        uint nextIndex = SaveCrypto.Crc32(
            SaveCrypto.Crc32(unchecked((uint)(0xA37A55D7 ^ constants[3 - saveSlot])), slotConstants, 0, 8),
            partialCrcs, 0, 8);

        int jump = (int)((nextIndex >> 24) + ((nextIndex >> 16) & 0xFF) + ((nextIndex >> 8) & 0xFF) + (nextIndex & 0xFF));

        for (int i = 0; i < 0x200; i += 4)
        {
            int currentIndex = (int)(nextIndex & 0xFFF);
            nextIndex = (uint)(((int)nextIndex + jump + 1) & 0xFFF);

            uint checksumInt = unchecked((uint)Tables.IntConstants[currentIndex]) ^ unchecked((uint)hashLookup[(Tables.IntConstants[currentIndex] + saveSlot) & 7]);
            if ((Tables.IntConstants[currentIndex] & 0x7) == 1)
                checksumInt ^= 0x0BD75F29u;

            checksum[i] = (byte)checksumInt;
            checksum[i + 1] = (byte)(checksumInt >> 8);
            checksum[i + 2] = (byte)(checksumInt >> 16);
            checksum[i + 3] = (byte)(checksumInt >> 24);
        }

        return checksum;
    }

    /// <summary>用解密后的区间内容重算校验块，并与文件里存的比对。</summary>
    public static bool VerifyChecksum(byte[] save, AesRegion region)
    {
        var computed = GenerateChecksum(save, region.Offset, region.Length, region.Slot);
        for (int i = 0; i < 0x200; i++)
        {
            if (save[region.ChecksumOffset + i] != computed[i])
                return false;
        }
        return true;
    }
}
