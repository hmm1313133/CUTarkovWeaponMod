#nullable disable
using CUTarkovWeaponMod.Core;
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// Together 物品网络标识（syncId）解析（v3 W4：从 Framework/WeaponMpSync 收拢到这里）。
///
/// Together 的 NetObjectRegistry 没有公开「按 Item 取 syncId / 按 syncId 取 Item」的稳定 API，
/// 这里用反射访问：
///   NetObjectRegistry.GetSyncInfo(Component) : SyncInfo
///   NetObjectRegistry.TryGetSyncInfo(Component, out SyncInfo) : bool
///   NetObjectRegistry.TryGetSyncInfo(knetid, out SyncInfo) : bool
///   ItemSync.TryGetItemSyncInfo(Item / knetid, out SyncInfo) : bool
///   SyncInfo.syncId (knetid) / SyncInfo.item (Item)
///
/// 解析失败不永久放弃：Together 可能比本 mod 晚加载，只在多人会话里重试且有上限，
/// 避免在单机里每次调用都重试并刷日志。
/// </summary>
public static class TogetherItems
{
    private const string RootNamespace = "Together";
    private const int MaxResolveAttempts = 6;

    private static MethodInfo _tryGetByItem;
    private static MethodInfo _getSyncInfoByItem;
    private static MethodInfo _tryGetById;
    private static PropertyInfo _syncIdProperty;
    private static FieldInfo _syncIdField;
    private static FieldInfo _knetidIdField;
    private static PropertyInfo _itemProperty;
    private static Type _knetidType;
    private static bool _reflectionResolved;
    private static bool _reflectionAttempted;
    private static int _reflectionAttempts;
    private static float _nextReflectionTryTime;

    /// <summary>物品网络标识解析是否可用。</summary>
    public static bool Available => Resolve() && (_tryGetByItem != null || _getSyncInfoByItem != null);

    private static bool Resolve()
    {
        if (_reflectionResolved) return true;

        if (_reflectionAttempted)
        {
            if (!WeaponExecution.IsMultiplayer || _reflectionAttempts >= MaxResolveAttempts) return false;
            if (Time.unscaledTime < _nextReflectionTryTime) return false;
        }
        _reflectionAttempted = true;
        _reflectionAttempts++;
        _nextReflectionTryTime = Time.unscaledTime + 3f;

        try
        {
            var registryType = AccessTools.TypeByName(RootNamespace + ".NetObjectRegistry");
            var syncInfoType = AccessTools.TypeByName(RootNamespace + ".SyncInfo");
            var itemSyncType = AccessTools.TypeByName(RootNamespace + ".ItemSync");
            _knetidType = AccessTools.TypeByName(RootNamespace + ".knetid");
            if (registryType == null || syncInfoType == null || _knetidType == null)
            {
                // 解析失败必须带目标名，不允许静默禁用 MP 同步。
                Plugin.Log.LogWarning(
                    $"[TogetherItems] MP registry resolve failed for target namespace '{RootNamespace}' " +
                    "(NetObjectRegistry/SyncInfo/ItemSync/knetid): " +
                    $"NetObjectRegistry={registryType?.FullName ?? "<missing>"}, " +
                    $"SyncInfo={syncInfoType?.FullName ?? "<missing>"}, " +
                    $"ItemSync={itemSyncType?.FullName ?? "<missing>"}, " +
                    $"knetid={_knetidType?.FullName ?? "<missing>"}. Item syncId lookups disabled.");
                return false;
            }

            _knetidIdField = AccessTools.Field(_knetidType, "id");
            _syncIdProperty = AccessTools.Property(syncInfoType, "syncId");
            // Together 5.5.6 起 syncId 是只读属性（public knetid syncId => Id;），
            // 无条件再查一次字段只会让 HarmonyX 刷一条 "Could not find field" 警告。
            if (_syncIdProperty == null) _syncIdField = AccessTools.Field(syncInfoType, "syncId");
            _itemProperty = AccessTools.Property(syncInfoType, "item");

            // Item 继承自 MonoBehaviour(Component)，没有以 Item 为参数的重载，反射 Component 重载即可。
            // 优先使用直接返回 SyncInfo 的 GetSyncInfo(Component)，少一层 out/ref 反射调用。
            _getSyncInfoByItem = AccessTools.Method(registryType, "GetSyncInfo", new[] { typeof(Component) });

            _tryGetByItem = AccessTools.Method(registryType, "TryGetSyncInfo",
                new[] { typeof(Component), syncInfoType.MakeByRefType() });
            if (_tryGetByItem == null && itemSyncType != null)
                _tryGetByItem = AccessTools.Method(itemSyncType, "TryGetItemSyncInfo",
                    new[] { typeof(Item), syncInfoType.MakeByRefType() });

            _tryGetById = AccessTools.Method(registryType, "TryGetSyncInfo",
                new[] { _knetidType, syncInfoType.MakeByRefType() });
            if (_tryGetById == null && itemSyncType != null)
                _tryGetById = AccessTools.Method(itemSyncType, "TryGetItemSyncInfo",
                    new[] { _knetidType, syncInfoType.MakeByRefType() });

            if ((_tryGetByItem == null && _getSyncInfoByItem == null) || _tryGetById == null
                || (_syncIdProperty == null && _syncIdField == null) || _knetidIdField == null || _itemProperty == null)
            {
                Plugin.Log.LogWarning("[TogetherItems] Item sync API signature mismatch. Item syncId lookups disabled.");
                _tryGetByItem = null;
                _tryGetById = null;
                // 签名不匹配属于「同一个 DLL」的稳定状态，重试无意义：视为已解析（不再重试）。
                _reflectionResolved = true;
                return false;
            }

            _reflectionResolved = true;
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TogetherItems] Reflection resolve failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>获取物品的网络 syncId（客户端/服务器通用）。未注册网络对象时返回 null。</summary>
    public static ushort? GetSyncId(Item item)
    {
        if (item == null) return null;
        Resolve();
        if (_tryGetByItem == null && _getSyncInfoByItem == null) return null;
        try
        {
            object syncInfo = null;
            if (_getSyncInfoByItem != null)
            {
                syncInfo = _getSyncInfoByItem.Invoke(null, new object[] { item });
            }
            else
            {
                var parameters = new object[] { item, null };
                if (!(bool)_tryGetByItem.Invoke(null, parameters) || parameters[1] == null) return null;
                syncInfo = parameters[1];
            }
            if (syncInfo == null) return null;

            var knetidObj = _syncIdProperty != null
                ? _syncIdProperty.GetValue(syncInfo, null)
                : _syncIdField.GetValue(syncInfo);
            if (knetidObj == null) return null;
            var idObj = _knetidIdField.GetValue(knetidObj);
            return idObj != null ? (ushort?)Convert.ToUInt16(idObj) : null;
        }
        catch { return null; }
    }

    /// <summary>通过 syncId 查找本进程的物品镜像（服务器端用）。</summary>
    public static Item FindItemBySyncId(ushort syncId)
    {
        Resolve();
        if (_tryGetById == null || _knetidType == null) return null;
        try
        {
            // knetid 是 struct，需按构造函数 knetid(ushort) 装箱后传入
            var knetidInstance = Activator.CreateInstance(_knetidType, (ushort)syncId);
            var parameters = new object[] { knetidInstance, null };
            if (!(bool)_tryGetById.Invoke(null, parameters) || parameters[1] == null) return null;
            return _itemProperty.GetValue(parameters[1]) as Item;
        }
        catch { return null; }
    }
}
