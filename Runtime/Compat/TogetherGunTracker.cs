using System;
using System.Reflection;
using CUTarkovWeaponMod.Core;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// Together 内部兼容层（唯一允许接触 Together 私有实现的地方，W4 会继续收拢其余反射）。
///
/// 这里处理一个已实机确认的冲突：
/// Together 的 GunScript_Start_MultiplayerPatch 会在 GunScript.Start 时创建
/// TrackerGunScript，其 TrackerAwake 立刻执行
///     shotsPerFire = og.shotsPerFire;  og.shotsPerFire = 0;
/// 即**把原版的发射数搬进自己的缓存并清 0**，开火由 Together 的 Fire Postfix 发射。
///
/// 后果：本 mod 在 Instantiate 之后、Start 之前配置的 shotsPerFire 会被 tracker 搬走；
/// 而 CUCoreLib 模板预创建 / 读档恢复的枪在 Start 之后才被二次配置，
/// 写进 gun.shotsPerFire 的值与 tracker 缓存不一致 —— 表现为原版不发射、
/// 只有 Together 重放那一条弹道，或重装弹匣后突然变成两条。
///
/// 对策：配置枪械时若 tracker 已存在，把它的缓存也同步成定义值，
/// 并保持 og.shotsPerFire = 0（维持 Together 的接管语义，不让原版重复发射）。
/// </summary>
public static class TogetherGunTracker
{
    private static bool _resolved;
    private static Type? _trackerType;
    private static PropertyInfo? _shotsPerFireProp;
    private static MethodInfo? _shotsPerFireSetter;
    private static PropertyInfo? _bodyProp;
    private static float _nextOwnershipLogTime;

    /// <summary>当前进程是否跑在 Together 下（CUCoreLib 已探测到联机程序集）。</summary>
    public static bool Available => Resolve() && _trackerType != null;

    private static bool Resolve()
    {
        if (_resolved) return _trackerType != null;
        _resolved = true;
        try
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "CasualtiesMP") continue;
                _trackerType = assembly.GetType("Together.TrackerGunScript");
                if (_trackerType == null) break;

                _shotsPerFireProp = _trackerType.GetProperty("shotsPerFire",
                    BindingFlags.Public | BindingFlags.Instance);
                // 5.5.6 起是 public int shotsPerFire { get; private set; }：setter 必须取非公开的。
                _shotsPerFireSetter = _shotsPerFireProp?.GetSetMethod(true);
                _bodyProp = _trackerType.GetProperty("body",
                    BindingFlags.Public | BindingFlags.Instance);
                break;
            }
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[TogetherGunTracker] resolve failed: {ex.Message}");
        }

        if (_trackerType == null || _shotsPerFireProp == null || _shotsPerFireSetter == null)
            WeaponLog.Info("[TogetherGunTracker] tracker not found; running without Together gun hand-off.");
        return _trackerType != null;
    }

    /// <summary>
    /// 把枪的 shotsPerFire 交给 Together 的 tracker：缓存写成定义值，原版保持 0。
    /// 没有 Together 时什么都不做（单机由原版 Fire 发射）。
    /// 返回 true 表示已接管（调用方不应再指望 gun.shotsPerFire）。
    /// </summary>
    public static bool HandoffShotsPerFire(GunScript gun, int shotsPerFire)
    {
        if (gun == null) return false;
        if (!Resolve() || _trackerType == null || _shotsPerFireSetter == null) return false;

        try
        {
            var tracker = gun.GetComponent(_trackerType);
            if (tracker == null) return false; // Start 尚未执行，tracker 未建，保持原样即可

            _shotsPerFireSetter.Invoke(tracker, new object[] { shotsPerFire });
            // 维持 Together 的接管：原版不再发射，避免双弹道。
            gun.shotsPerFire = 0;
            return true;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[TogetherGunTracker] handoff failed for '{gun.name}': {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// tracker 创建之后再补一次交接。
    ///
    /// 大多数生成路径里本 mod 的配置发生在 GunScript.Start **之前**
    /// （Instantiate → 配置 → 激活），那时 tracker 还不存在，HandoffShotsPerFire 会返回 false；
    /// 等 Start 触发 TrackerAwake 时，它会把当时 gun.shotsPerFire 的值搬走并清 0。
    /// 只要配置值与 prefab 原值一致就没问题；但 CUCoreLib 模板、读档恢复、网络物品
    /// 这些路径的顺序不固定，所以在这里统一校正一次，保证两端一致。
    /// </summary>
    public static void SyncAfterStart(GunScript gun)
    {
        if (gun == null) return;
        if (!WeaponExecution.IsMultiplayer) return;

        var item = gun.GetComponent<Item>();
        if (item == null || !WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return;

        // 此时 tracker 已由 Together 的 GunScript.Start Postfix 建好（本补丁排在它之后执行）。
        // 把定义值写进 tracker 缓存，并保持 og.shotsPerFire = 0。
        HandoffShotsPerFire(gun, entry.Gun.ShotsPerFire);
    }

    /// <summary>
    /// 读出这把枪当前握在谁手里（Together tracker 的 body）。
    ///
    /// 开火效果补丁不能再用 PlayerCamera.main.body：Together 会把别人的射击在本机重放
    /// （GunScript_Fire_MultiplayerPatch 的 relay 路径），那时「本机玩家」并不是开枪的人。
    /// tracker 的 body 由 Together 在 Fire 前 ScanForBody() 解析，指向真正的持枪 Body。
    /// 没有 tracker、tracker 尚未扫描或读失败时返回 null，由调用方回退。
    /// </summary>
    public static Body? GetHolderBody(GunScript gun)
    {
        if (gun == null) return null;
        if (!Resolve() || _trackerType == null || _bodyProp == null) return null;
        try
        {
            var tracker = gun.GetComponent(_trackerType);
            if (tracker == null) return null;
            return _bodyProp.GetValue(tracker) as Body;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[TogetherGunTracker] holder body read failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 开火前把发射源收敛成一个（实机 2026-12-08：单机主机局 AKM 一开火两条弹道、两条都算伤害）。
    ///
    /// Together 的 TrackerGunScript 创建时把 og.shotsPerFire 搬进自己的缓存并清 0，之后由它的
    /// Fire Postfix 发弹；但 CUCoreLib 的 ApplyGunProperties 在物品运行时应用自定义属性时会把
    /// gun.shotsPerFire 重新写成 Max(1, GunProperties.ShotsPerFire)——本 mod 注册时确实填了这个值——
    /// 于是原版 Fire 与 Together 各打一发。
    ///
    /// 这里在 Fire 之前校正：有 tracker 时 tracker 持有定义值、og 恒为 0。
    /// 只处理本 mod 的枪；原版枪与单机（无 tracker）不受影响。
    /// </summary>
    public static void EnsureSingleFireSource(GunScript gun)
    {
        if (gun == null || !WeaponExecution.IsMultiplayer) return;
        if (!Resolve() || _trackerType == null || _shotsPerFireSetter == null) return;
        try
        {
            var tracker = gun.GetComponent(_trackerType);
            if (tracker == null) return; // Together 尚未接管这把枪：原版自己发

            var item = gun.GetComponent<Item>();
            if (item == null || !WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return;

            int def = entry.Gun.ShotsPerFire;
            int tracked = ReadTrackedShotsPerFire(gun) ?? 0;
            int original = gun.shotsPerFire;
            if (original == 0 && tracked == def) return;

            _shotsPerFireSetter.Invoke(tracker, new object[] { def });
            gun.shotsPerFire = 0;

            if (UnityEngine.Time.unscaledTime >= _nextOwnershipLogTime)
            {
                _nextOwnershipLogTime = UnityEngine.Time.unscaledTime + 5f;
                WeaponLog.Info($"[TogetherGunTracker] fire source unified for '{item.id}': " +
                               $"og.shotsPerFire {original} -> 0, tracker {tracked} -> {def}.");
            }
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[TogetherGunTracker] fire ownership fix failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 诊断用：读出 tracker 缓存的 shotsPerFire；没有 tracker 返回 null。
    /// </summary>
    public static int? ReadTrackedShotsPerFire(GunScript gun)
    {
        if (gun == null || !Resolve() || _trackerType == null || _shotsPerFireProp == null) return null;
        try
        {
            var tracker = gun.GetComponent(_trackerType);
            if (tracker == null) return null;
            return _shotsPerFireProp.GetValue(tracker) as int?;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[TogetherGunTracker] read failed: {ex.Message}");
            return null;
        }
    }
}
