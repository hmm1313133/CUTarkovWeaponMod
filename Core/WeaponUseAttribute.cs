// 移植自 CUTarkovMedicalMod/Core/MedicalUseAttribute.cs（医疗 mod v0.5.0）。
// 改写：特性改名 [WeaponUse(id)] / [WeaponEffect(id)] / [WeaponLiquid(id)]，接口 IWeaponEffectController；
// 保留「一次性扫描程序集 → 绑定委托」的特性驱动发现机制（武器 mod 后续用它取代手工白名单）。
using System;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 标记一个静态方法是某个自定义物品的使用入口。注册器一次性扫描程序集并绑定委托，
/// 取代散落在各 ItemSystem 里的 Delegate.CreateDelegate / 反射。
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class WeaponUseAttribute : Attribute
{
    public string Id { get; }
    public bool OnLimb { get; }

    public WeaponUseAttribute(string id, bool onLimb = false)
    {
        Id = id;
        OnLimb = onLimb;
    }
}

/// <summary>
/// 标记一个 MonoBehaviour 是某个效果的运行时控制器。效果状态本身由状态容器持有；
/// 控制器只是每帧驱动。
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class WeaponEffectAttribute : Attribute
{
    public string Id { get; }
    public WeaponEffectAttribute(string id) => Id = id;
}

/// <summary>
/// 标记一个静态方法返回某个自定义液体的 CUCoreLib CustomLiquidInfo
/// （含 onDrink / onHealthUse / onApplyToLimb / onInject 回调）。
/// 由注册器一次性扫描并交给 LiquidRegistry.Register，避免每次调用重设回调。
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class WeaponLiquidAttribute : Attribute
{
    public string Id { get; }
    public WeaponLiquidAttribute(string id) => Id = id;
}

/// <summary>
/// 所有效果控制器实现此接口，供存档/网络快照统一 Capture / Restore。
/// 具体实现只需返回/接受自身状态的 JObject；字段名由
/// WeaponStateSerializer 反射类型自身字段得出，不存在跨文件白名单。
/// </summary>
public interface IWeaponEffectController
{
    string EffectId { get; }
    void ActivateOrRefresh();
    Newtonsoft.Json.Linq.JObject CaptureState();
    void RestoreState(Newtonsoft.Json.Linq.JObject state);
}
