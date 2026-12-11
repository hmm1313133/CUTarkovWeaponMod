using System;
using CUTarkovWeaponMod.Core;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// 直接调用生产源码（通过 csproj 的 Compile Link）的纯逻辑测试。
/// WeaponIconSizing / WeaponLootMath 刻意只 using System，不引用 Unity/CUCoreLib/游戏程序集，
/// 因此同一份文件同时被主项目（net48）与本测试项目（net8.0）编译：测的是真实实现，不是副本。
/// </summary>
internal static class PureLogicTests
{
    public static void Register(TestRunner runner)
    {
        // ------------------------------------------------------------ PNG IHDR 解析
        runner.Add("PNG IHDR: 解析标准 16x16 头", () =>
        {
            Check.True(WeaponIconSizing.TryReadPngSize(PngHeader(16, 16), out var w, out var h), "valid PNG");
            Check.Equal(16, w);
            Check.Equal(16, h);
        });

        runner.Add("PNG IHDR: 解析多种异形图标尺寸", () =>
        {
            foreach (var (w, h) in new[] { (64, 64), (59, 22), (32, 16), (16, 28) })
            {
                Check.True(WeaponIconSizing.TryReadPngSize(PngHeader(w, h), out var gotW, out var gotH), $"{w}x{h}");
                Check.Equal(w, gotW);
                Check.Equal(h, gotH);
            }
        });

        runner.Add("PNG IHDR: 非 PNG / 短头 / 错误标记 / 零尺寸均回退", () =>
        {
            var bad = new byte[24];
            Check.False(WeaponIconSizing.TryReadPngSize(bad, out _, out _), "all-zero header");
            Check.False(WeaponIconSizing.TryReadPngSize(new byte[10], out _, out _), "short header");
            Check.False(WeaponIconSizing.TryReadPngSize(null, out _, out _), "null header");

            var wrongMagic = PngHeader(16, 16);
            wrongMagic[12] = (byte)'J';
            Check.False(WeaponIconSizing.TryReadPngSize(wrongMagic, out _, out _), "bad IHDR marker");
            Check.False(WeaponIconSizing.TryReadPngSize(PngHeader(0, 16), out _, out _), "zero width");
            Check.False(WeaponIconSizing.TryReadPngSize(PngHeader(16, -1), out _, out _), "negative height");
        });

        // ------------------------------------------------------------ PPU 归一化
        runner.Add("图标 PPU: 16x16→8、64x64→32、异形尺寸按最大边归一", () =>
        {
            Check.Close(8f, WeaponIconSizing.ComputePpu(16, 16), 0.001f, "16x16");
            Check.Close(32f, WeaponIconSizing.ComputePpu(64, 64), 0.001f, "64x64");
            Check.Close(29.5f, WeaponIconSizing.ComputePpu(59, 22), 0.001f, "59x22");
            Check.Close(16f, WeaponIconSizing.ComputePpu(32, 16), 0.001f, "32x16");
        });

        runner.Add("图标 PPU: 不同像素尺寸归一到同一世界尺寸（2 单位）", () =>
        {
            foreach (var (w, h) in new[] { (16, 16), (64, 64), (59, 22), (32, 16), (16, 28) })
            {
                float ppu = WeaponIconSizing.ResolvePpu(PngHeader(w, h));
                float worldSize = Math.Max(w, h) / ppu;
                Check.Close(2f, worldSize, 0.001f, $"world size for {w}x{h}");
            }
        });

        runner.Add("图标 PPU: 非法尺寸与非 PNG 回退到官方 8 PPU", () =>
        {
            Check.Close(8f, WeaponIconSizing.ComputePpu(0, 0), 0.001f);
            Check.Close(8f, WeaponIconSizing.ComputePpu(-5, -5), 0.001f);
            Check.Close(8f, WeaponIconSizing.ResolvePpu(null), 0.001f);
            Check.Close(8f, WeaponIconSizing.ResolvePpu(new byte[24]), 0.001f);
        });

        // ------------------------------------------------------------ 掉落频率
        runner.Add("掉落频率: 小数必须保留，不能被 Round 成 0", () =>
        {
            foreach (float f in new[] { 0.35f, 0.5f, 0.6f, 1f })
            {
                float resolved = WeaponLootMath.ResolveSpawnFrequency(f, 1f);
                Check.Close(f, resolved, 0.0001f, $"base={f}");
                Check.True(resolved > 0f, "fractional frequency must survive");
            }
        });

        runner.Add("掉落频率: 倍率生效且负值被 clamp 到 0", () =>
        {
            Check.Close(0.7f, WeaponLootMath.ResolveSpawnFrequency(0.35f, 2f), 0.0001f);
            Check.Close(1.2f, WeaponLootMath.ResolveSpawnFrequency(0.6f, 2f), 0.0001f);
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(-1f, 1f), 0.0001f);
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(0.35f, -1f), 0.0001f);
        });

        runner.Add("掉落频率: NaN/Infinity 收敛为 0（官方 ValidateSpawnFrequency 拒绝非有限值）", () =>
        {
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(float.NaN, 1f), 0f);
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(float.PositiveInfinity, 1f), 0f);
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(1f, float.NaN), 0f);
            Check.Close(0f, WeaponLootMath.ResolveSpawnFrequency(1f, float.NegativeInfinity), 0f);
        });

        runner.Add("掉落频率: 任意输入下结果始终有限且非负", () =>
        {
            foreach (float a in new[] { 0f, 0.35f, 1f, 100f, -3f, float.NaN, float.PositiveInfinity })
            foreach (float b in new[] { 0f, 1f, 2f, -1f, float.NaN, float.NegativeInfinity })
            {
                float v = WeaponLootMath.ResolveSpawnFrequency(a, b);
                Check.False(float.IsNaN(v) || float.IsInfinity(v), $"non-finite for ({a}, {b})");
                Check.True(v >= 0f, $"negative for ({a}, {b})");
            }
        });
    }

    private static byte[] PngHeader(int width, int height)
    {
        var b = new byte[24];
        b[0] = 0x89; b[1] = 0x50; b[2] = 0x4E; b[3] = 0x47;
        b[4] = 0x0D; b[5] = 0x0A; b[6] = 0x1A; b[7] = 0x0A;
        b[11] = 13; // IHDR chunk length
        b[12] = (byte)'I'; b[13] = (byte)'H'; b[14] = (byte)'D'; b[15] = (byte)'R';
        b[16] = (byte)(width >> 24); b[17] = (byte)(width >> 16);
        b[18] = (byte)(width >> 8); b[19] = (byte)width;
        b[20] = (byte)(height >> 24); b[21] = (byte)(height >> 16);
        b[22] = (byte)(height >> 8); b[23] = (byte)height;
        return b;
    }
}
