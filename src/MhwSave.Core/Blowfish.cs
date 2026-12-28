using System;

namespace MhwSave.Core;

/// <summary>
/// Blowfish（ECB / NoPadding）纯托管实现。
/// 存档外层用它加密整份文件；分组 8 字节，无链式依赖。
/// </summary>
public sealed class Blowfish
{
    private readonly uint[] _p = new uint[18];
    private readonly uint[] _s0 = new uint[256];
    private readonly uint[] _s1 = new uint[256];
    private readonly uint[] _s2 = new uint[256];
    private readonly uint[] _s3 = new uint[256];

    private uint _stateL;
    private uint _stateR;

    public Blowfish(byte[] key)
    {
        if (key is null || key.Length == 0)
            throw new ArgumentException("密钥不能为空", nameof(key));

        Array.Copy(Tables.BlowfishP, _p, 18);
        Array.Copy(Tables.BlowfishS0, _s0, 256);
        Array.Copy(Tables.BlowfishS1, _s1, 256);
        Array.Copy(Tables.BlowfishS2, _s2, 256);
        Array.Copy(Tables.BlowfishS3, _s3, 256);

        // 1) 用密钥扩展 P 盒
        int j = 0;
        for (int i = 0; i < 18; i++)
        {
            uint data = 0;
            for (int k = 0; k < 4; k++)
            {
                data = (data << 8) | key[j];
                j = (j + 1) % key.Length;
            }
            _p[i] ^= data;
        }

        // 2) 用连续的加密结果依次填充 P 盒与 S 盒（状态必须连续传递）
        _stateL = 0;
        _stateR = 0;
        for (int i = 0; i < 18; i += 2)
        {
            Encipher(ref _stateL, ref _stateR);
            _p[i] = _stateL;
            _p[i + 1] = _stateR;
        }
        FillBox(_s0);
        FillBox(_s1);
        FillBox(_s2);
        FillBox(_s3);
    }

    private uint F(uint x)
    {
        return ((_s0[(x >> 24) & 0xFF] + _s1[(x >> 16) & 0xFF]) ^ _s2[(x >> 8) & 0xFF]) + _s3[x & 0xFF];
    }

    private void Encipher(ref uint l, ref uint r)
    {
        uint a = l, b = r, t;
        for (int i = 0; i < 16; i++)
        {
            a ^= _p[i];
            b ^= F(a);
            t = a; a = b; b = t;
        }
        t = a; a = b; b = t;
        b ^= _p[16];
        a ^= _p[17];
        l = a;
        r = b;
    }

    private void FillBox(uint[] box)
    {
        for (int i = 0; i < 256; i += 2)
        {
            Encipher(ref _stateL, ref _stateR);
            box[i] = _stateL;
            box[i + 1] = _stateR;
        }
    }

    public void EncryptBlock(byte[] buffer, int offset)
    {
        uint a = ((uint)buffer[offset] << 24) | ((uint)buffer[offset + 1] << 16) | ((uint)buffer[offset + 2] << 8) | buffer[offset + 3];
        uint b = ((uint)buffer[offset + 4] << 24) | ((uint)buffer[offset + 5] << 16) | ((uint)buffer[offset + 6] << 8) | buffer[offset + 7];
        Encipher(ref a, ref b);
        buffer[offset] = (byte)(a >> 24);
        buffer[offset + 1] = (byte)(a >> 16);
        buffer[offset + 2] = (byte)(a >> 8);
        buffer[offset + 3] = (byte)a;
        buffer[offset + 4] = (byte)(b >> 24);
        buffer[offset + 5] = (byte)(b >> 16);
        buffer[offset + 6] = (byte)(b >> 8);
        buffer[offset + 7] = (byte)b;
    }

    public void DecryptBlock(byte[] buffer, int offset)
    {
        uint a = ((uint)buffer[offset] << 24) | ((uint)buffer[offset + 1] << 16) | ((uint)buffer[offset + 2] << 8) | buffer[offset + 3];
        uint b = ((uint)buffer[offset + 4] << 24) | ((uint)buffer[offset + 5] << 16) | ((uint)buffer[offset + 6] << 8) | buffer[offset + 7];

        uint t;
        for (int i = 17; i >= 2; i--)
        {
            a ^= _p[i];
            b ^= F(a);
            t = a; a = b; b = t;
        }
        t = a; a = b; b = t;
        b ^= _p[1];
        a ^= _p[0];

        buffer[offset] = (byte)(a >> 24);
        buffer[offset + 1] = (byte)(a >> 16);
        buffer[offset + 2] = (byte)(a >> 8);
        buffer[offset + 3] = (byte)a;
        buffer[offset + 4] = (byte)(b >> 24);
        buffer[offset + 5] = (byte)(b >> 16);
        buffer[offset + 6] = (byte)(b >> 8);
        buffer[offset + 7] = (byte)b;
    }
}
