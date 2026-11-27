using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 枪管 / 枪口火光的基准位置记录器。
///
/// 背景：<c>ConfigureSpawnedItem</c> 会在三个时机被调用——
///   1) 世界生成 / 控制台 spawn（从原始预制体 Instantiate）
///   2) CUCoreLib 模板注入（<c>WeaponCUCoreLibMode.TryInjectTemplate</c>）
///   3) 读档恢复（<c>WeaponItemSaveProvider.Restore</c>）
/// 旧实现用 <c>barrel.localPosition += offset</c>，在 2)、3) 之后会二次累加：
/// 模板已经偏移过的实例在读档时再加一次，导致弹道起点与枪口火光飘出贴图
/// （可隔墙命中、火光悬空）。
///
/// 现在统一改为「首次记录原始 localPosition，之后始终写 原始值 + 偏移」，
/// 因此重复调用是幂等的。<c>GunBarrelOffset</c> 是 MonoBehaviour，
/// 会随模板 Instantiate 一起复制，所以模板上记录的原始值（未偏移）也会传给实例。
/// </summary>
public sealed class GunBarrelOffset : MonoBehaviour
{
    public Vector3 barrelOriginal;
    public Vector3 muzzleOriginal;
    public bool barrelCaptured;
    public bool muzzleCaptured;

    /// <summary>
    /// 应用枪管 / 枪口火光的固定偏移（幂等）。
    /// </summary>
    /// <param name="item">枪械物品（Marker 宿主）</param>
    /// <param name="gun">GunScript</param>
    /// <param name="barrelOffset">枪管偏移；<c>Vector3.zero</c> 表示不调整</param>
    /// <param name="muzzleOffset">枪口火光偏移；<c>Vector3.zero</c> 表示不调整</param>
    public static void Apply(Item? item, GunScript? gun, Vector3 barrelOffset, Vector3 muzzleOffset)
    {
        if (item == null || gun == null) return;

        var marker = item.GetComponent<GunBarrelOffset>();
        if (marker == null)
            marker = item.gameObject.AddComponent<GunBarrelOffset>();

        if (gun.barrel != null && barrelOffset != Vector3.zero)
        {
            if (!marker.barrelCaptured)
            {
                marker.barrelOriginal = gun.barrel.localPosition;
                marker.barrelCaptured = true;
            }
            gun.barrel.localPosition = marker.barrelOriginal + barrelOffset;
        }

        if (gun.muzzleParticle != null && muzzleOffset != Vector3.zero)
        {
            var muzzle = gun.muzzleParticle.transform;
            if (!marker.muzzleCaptured)
            {
                marker.muzzleOriginal = muzzle.localPosition;
                marker.muzzleCaptured = true;
            }
            muzzle.localPosition = marker.muzzleOriginal + muzzleOffset;
        }
    }
}
