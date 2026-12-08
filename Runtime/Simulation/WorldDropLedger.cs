using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 本世界内「已经掷过骰」的额外掉落点记录（世界状态的一部分）。
///
/// v2.1 用两个静态 HashSet&lt;int&gt; 按 GameObject 实例 id 记录已处理过的容器 / 医疗箱：
/// 实例 id 只在一次进程内有意义，集合又从不随世界重置，换层或读档后旧 id 一直留在集合里。
/// W5 改为把记录挂到世界生命周期上：
/// - 每张新世界开始生成时换一个世界序号（<see cref="BeginWorld"/>）；
/// - 标记写在掉落点对象自己身上（<see cref="WorldDropMark"/>），序号不同即视为未掷过。
///
/// 记录只在本世界内有效。原版读档会重新随机生成整张世界（新容器、新尸体、新崩溃舱），
/// 额外掉落在新世界里重新掷骰，不继承上一张世界的记录；也不写进存档。
/// </summary>
public static class WorldDropLedger
{
    private static int _worldSerial;

    /// <summary>当前世界序号；每张新世界开始生成时递增。</summary>
    public static int WorldSerial => _worldSerial;

    /// <summary>新世界开始生成：作废上一张世界留下的全部标记。</summary>
    public static void BeginWorld() => _worldSerial++;

    /// <summary>
    /// 标记某个掉落点在本世界内已掷过骰。
    /// 第一次调用返回 true；同一对象在同一张世界里再次调用返回 false（不重复掉落）。
    /// </summary>
    public static bool TryMark(Component site)
    {
        if (site == null) return false;

        var mark = site.GetComponent<WorldDropMark>();
        if (mark == null) mark = site.gameObject.AddComponent<WorldDropMark>();
        if (mark.WorldSerial == _worldSerial) return false;

        mark.WorldSerial = _worldSerial;
        return true;
    }
}

/// <summary>挂在掉落点对象上的世界内标记：记录它是在哪一张世界里掷的骰。</summary>
public sealed class WorldDropMark : MonoBehaviour
{
    /// <summary>写入标记时的世界序号；与当前序号不同即视为未掷过。</summary>
    public int WorldSerial = -1;
}
