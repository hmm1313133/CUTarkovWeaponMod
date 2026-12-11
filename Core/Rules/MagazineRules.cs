using System;
using System.Collections.Generic;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Core.Rules;

/// <summary>
/// W4：装匣规则（纯逻辑）。
///
/// 旧实现把"枪 → 允许的弹匣"表放在 Framework/GunMagPatch 里，只在 GunScript.LoadMag 生效；
/// Together 接管 Body.CombineItems 之后 GunScript.LoadMag 根本不执行，装匣完全没有校验。
/// 现在装匣 / 卸匣 / Body.CombineItems 补丁共用这一份表与校验，避免两处再次分叉。
/// </summary>
public static class MagazineRules
{
    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        { "axmc", new[] { "axmc_mag" } },
        { "dvl10", new[] { "dvl10_mag" } },
        { "akm", new[] { "akm_mag", "x47mag" } },
        { "deagle", new[] { "deagle_mag" } },
        { "glock17", new[] { "glock17_mag", "bigstick_mag", "g50_mag" } },
        { "m4a1", new[] { "m4a1_mag", "mag560" } },
        { "p90", new[] { "p90_mag" } },
        { "ump45", new[] { "ump45_mag" } },
        { "rpd", new[] { "rpd_mag" } },
        { "usp", new[] { "usp_mag" } },
        { "vss", new[] { "vss_mag" } },
        { "aa12", new[] { "aa12_mag" } },
        { "sks", new[] { "sks_a5_mag" } },
    };

    /// <summary>是否为本 mod 的弹匣供弹枪械。</summary>
    public static bool IsKnownGun(string? gunId)
        => !string.IsNullOrEmpty(gunId) && Allowed.ContainsKey(gunId!);

    /// <summary>该枪允许的弹匣 id 列表（未登记返回空）。</summary>
    public static IReadOnlyList<string> AllowedMagazines(string? gunId)
        => IsKnownGun(gunId) ? Allowed[gunId!] : Array.Empty<string>();

    /// <summary>该枪的默认弹匣 id（列表第一项）；未登记返回 null。</summary>
    public static string? DefaultMagazine(string? gunId)
        => IsKnownGun(gunId) && Allowed[gunId!].Length > 0 ? Allowed[gunId!][0] : null;

    /// <summary>该弹匣是否允许装进该枪。</summary>
    public static bool IsAllowedMagazine(string? gunId, string? magId)
    {
        if (!IsKnownGun(gunId) || string.IsNullOrEmpty(magId)) return false;
        foreach (var allowed in Allowed[gunId!])
            if (string.Equals(allowed, magId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>装匣校验结果。</summary>
    public readonly struct Decision
    {
        public Decision(bool allowed, string reason)
        {
            Allowed = allowed;
            Reason = reason;
        }

        public bool Allowed { get; }
        public string Reason { get; }
    }

    /// <summary>
    /// 校验"把 magId 装进 gunId"。
    /// 非本 mod 的枪一律放行（原版 / Together 自己的规则不归我们管）。
    /// </summary>
    public static Decision ValidateLoad(string? gunId, string? magId, bool integralMagInstalled, bool hasMagAlready)
    {
        if (!IsKnownGun(gunId)) return new Decision(true, "not a custom gun");
        if (string.IsNullOrEmpty(magId)) return new Decision(false, "magazine id missing");
        if (AmmoBoxLookup.IsAmmoBox(magId!)) return new Decision(false, "ammo box cannot be inserted into a gun");
        if (!IsAllowedMagazine(gunId, magId)) return new Decision(false, $"magazine '{magId}' is not allowed for '{gunId}'");
        if (hasMagAlready) return new Decision(false, "magazine already loaded");
        // SKS 仍装着 10 发弹仓改件时禁止装 SKS-A5 弹匣：必须先卸下弹仓改件。
        if (string.Equals(gunId, "sks", StringComparison.OrdinalIgnoreCase) && integralMagInstalled)
            return new Decision(false, "SKS integral magazine still installed");
        return new Decision(true, "ok");
    }
}
