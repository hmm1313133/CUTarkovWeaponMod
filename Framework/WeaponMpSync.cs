using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using CUCoreLib.Networking;
using CUTarkovMedicalMod.Framework;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 武器模组多人同步通道（基于 CUCoreLib MultiplayerApi JSON 消息）。
///
/// 架构：客户端本地预测 + 上报服务器权威执行。
/// - 客户端操作（退弹/刷卡/开锁/配件安装卸下）先本地执行（即时反馈），
///   再通过 SendToServer 上报；服务器 handler 在服务器端镜像上执行相同操作，
///   KrokMP 自身的周期状态同步（物品 rounds/condition、建筑 health/backgroundified）
///   会把权威状态传播到所有客户端。
/// - 物品创建（退弹子弹/卸下配件/地堡掉落）仅服务器端 Utils.Create
///   （自动 KrokMP 网络同步），客户端不本地创建，避免重复物品。
/// - 建筑操作（地堡门/武器箱）服务器处理后 Broadcast，其他客户端本地应用。
///
/// 消息协议（JSON，字段名缩短减小带宽）：
/// 客户端→服务器：
///   {"t":"ur","sid":弹匣syncId,"r":新rounds,"am":弹药id,"x":..,"y":..}     退弹
///   {"t":"kc","sid":钥匙卡syncId,"c":新condition,"dx":门x,"dy":门y}       刷卡开门
///   {"t":"bb","x":箱x,"y":箱y}                                            开锁武器箱
///   {"t":"ai","gs":枪syncId,"a":配件id,"is":配件物品syncId}               安装配件
///   {"t":"ad","gs":枪syncId,"a":配件id,"c":电量,"hb":有无电池,
///    "ft":feedType,"mc":magCapacity,"rm":roundsInMag}                     卸下配件（级联逐个上报）
/// 服务器→客户端广播：
///   {"t":"bd","x":门x,"y":门y}                                            门变背景
///   {"t":"bb","x":箱x,"y":箱y}                                            箱销毁
///   {"t":"ai","gs":枪syncId,"a":配件id,"ft":feedType,"mc":magCapacity,
///    "rm":roundsInMag}                                                    安装配件状态
///   {"t":"ad","gs":枪syncId,"a":配件id,"ft":feedType,"mc":magCapacity,
///    "rm":roundsInMag}                                                    卸下配件状态
/// </summary>
public static class WeaponMpSync
{
    private const string Channel = "cutarkovweapon.sync";

    // === KrokMP NetObjectRegistry 反射（CUCoreLib 未封装 syncId API） ===
    // 目标签名（KrokMP 4.0.1 反编译验证）：
    //   public class SyncInfo { public knetid syncId; public GameObject go; public Item item {get;} ... }
    //   public struct knetid  { public ushort id; public knetid(ushort id); }
    //   NetObjectRegistry.TryGetSyncInfo(Component obj, out SyncInfo si)
    //   NetObjectRegistry.TryGetSyncInfo(GameObject obj, out SyncInfo si)
    //   NetObjectRegistry.TryGetSyncInfo(knetid syncid, out SyncInfo si)
    //   ItemSync.TryGetItemSyncInfo(Item item, out SyncInfo si)  // 也可用，但 CUCoreLib
    //                                                            // 未封装 ItemSync，仍走反射
    private static MethodInfo _tryGetByItem;
    private static MethodInfo _getSyncInfoByItem;
    private static MethodInfo _tryGetById;
    private static PropertyInfo _syncIdProperty;
    private static FieldInfo _syncIdField;
    private static FieldInfo _knetidIdField;
    private static PropertyInfo _itemProperty;
    private static Type _knetidType;
    private static Type _itemSyncType;
    private static FieldInfo _clientLastInventoryStateField;
    private static bool _reflectionResolved;
    private static bool _reflectionAttempted;
    private static int _reflectionAttempts;
    private static float _nextReflectionTryTime;

    // === 直连 KrokMP 原始消息通道（不依赖 CUCoreLib MultiplayerBridge） ===
    // CUCoreLib 的 MultiplayerBridge 与当前 KrokMP 4.0.1 反射不兼容时，
    // MultiplayerApi.SendToServer/Broadcast 会返回 false。这里直接在武器模组内
    // 注册/发送 KrokMP 原始消息，避免改动 CUCoreLib。
    private static float _lastFullSyncTime = -999f;
    private const float FullSyncInterval = 30f;

    private static void ResolveReflection()
    {
        if (_reflectionResolved) return;

        // 失败后不永久放弃：KrokMP 可能比本模组晚加载（Awake 时类型还找不到）。
        // 但也不能在"没有 KrokMP 的单机"里每次调用都重试+刷日志，
        // 因此只在多人会话中、且未超过重试上限时重新尝试。
        if (_reflectionAttempted)
        {
            if (!WeaponExecution.IsMultiplayer || _reflectionAttempts >= 6) return;
            if (Time.unscaledTime < _nextReflectionTryTime) return;
        }
        _reflectionAttempted = true;
        _reflectionAttempts++;
        _nextReflectionTryTime = Time.unscaledTime + 3f;

        try
        {
            // 新版事实：Together-CasualtiesMP 5.5.5 只有 "Together" 命名空间，
            // 旧版 KrokMP 命名空间程序集已不存在（医疗 CHANGELOG_v0.5.0.md:32 判定该 fallback 为死分支）。
            var rootNamespace = "Together";
            var registryType = AccessTools.TypeByName(rootNamespace + ".NetObjectRegistry");
            var syncInfoType = AccessTools.TypeByName(rootNamespace + ".SyncInfo");
            _itemSyncType = AccessTools.TypeByName(rootNamespace + ".ItemSync");
            _knetidType = AccessTools.TypeByName(rootNamespace + ".knetid");
            if (registryType == null || syncInfoType == null || _knetidType == null)
            {
                // 解析失败必须带目标名，不允许静默禁用 MP 同步（医疗 AUDIT 禁止静默失败）。
                Plugin.Log.LogWarning(
                    $"[WeaponMpSync] MP registry resolve failed for target namespace '{rootNamespace}' " +
                    "(NetObjectRegistry/SyncInfo/ItemSync/knetid): " +
                    $"NetObjectRegistry={registryType?.FullName ?? "<missing>"}, " +
                    $"SyncInfo={syncInfoType?.FullName ?? "<missing>"}, " +
                    $"ItemSync={_itemSyncType?.FullName ?? "<missing>"}, " +
                    $"knetid={_knetidType?.FullName ?? "<missing>"}. MP sync disabled.");
                return;
            }

            _knetidIdField = AccessTools.Field(_knetidType, "id");
            _syncIdProperty = AccessTools.Property(syncInfoType, "syncId");
            _syncIdField = AccessTools.Field(syncInfoType, "syncId");
            _itemProperty = AccessTools.Property(syncInfoType, "item");

            // 实际 KrokMP 的 NetObjectRegistry.TryGetSyncInfo 接受 Component/GameObject，
            // 没有以 Item 为参数的重载。Item 继承自 MonoBehaviour(Component)，这里反射
            // Component 重载即可，调用时传入 Item 实例。
            // 同时兼容 ItemSync.TryGetItemSyncInfo(Item/knetid)，多版本下提高解析成功率。
            // 优先使用直接返回 SyncInfo 的 GetSyncInfo(Component)，
            // 少一层 out/ref 反射调用，兼容性更好。
            _getSyncInfoByItem = AccessTools.Method(registryType, "GetSyncInfo",
                new[] { typeof(Component) });

            _tryGetByItem = AccessTools.Method(registryType, "TryGetSyncInfo",
                new[] { typeof(Component), syncInfoType.MakeByRefType() });
            if (_tryGetByItem == null && _itemSyncType != null)
                _tryGetByItem = AccessTools.Method(_itemSyncType, "TryGetItemSyncInfo",
                    new[] { typeof(Item), syncInfoType.MakeByRefType() });

            _tryGetById = AccessTools.Method(registryType, "TryGetSyncInfo",
                new[] { _knetidType, syncInfoType.MakeByRefType() });
            if (_tryGetById == null && _itemSyncType != null)
                _tryGetById = AccessTools.Method(_itemSyncType, "TryGetItemSyncInfo",
                    new[] { _knetidType, syncInfoType.MakeByRefType() });

            if ((_tryGetByItem == null && _getSyncInfoByItem == null) || _tryGetById == null
                || (_syncIdProperty == null && _syncIdField == null) || _knetidIdField == null || _itemProperty == null)
            {
                Plugin.Log.LogWarning("[WeaponMpSync] Multiplayer sync API signature mismatch. MP sync disabled.");
                _tryGetByItem = null;
                _tryGetById = null;
                // 签名不匹配属于"同一个 DLL"的稳定状态，重试无意义：直接视为已解析（不再重试）。
                _reflectionResolved = true;
                return;
            }

            _reflectionResolved = true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Reflection resolve failed: {ex.Message}");
        }
    }

    /// <summary>获取物品的网络 syncId（客户端/服务器通用）。未注册网络对象时返回 null。</summary>
    public static ushort? GetSyncId(Item item)
    {
        if (item == null) return null;
        ResolveReflection();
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

            // Together 5.x 使用属性，旧版 KrokMP 使用同名字段。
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
        ResolveReflection();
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


    // === 直连 KrokMP 原始消息实现 ===

    // === 注册（插件初始化时调用） ===

    public static void Register()
    {
        if (WeaponExecution.IsAvailable)
        {
            TogetherMpTransport.Register(HandleServerMessage, HandleClientBroadcast);
            return;
        }

        try
        {
            MultiplayerApi.RegisterServerHandler(Channel, HandleServerMessage);
            MultiplayerApi.RegisterClientHandler(Channel, HandleClientBroadcast);
            Plugin.Log.LogInfo("[WeaponMpSync] Registered legacy MP sync channel.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Register failed: {ex.Message}");
        }

    }

    /// <summary>主机/服务器端周期广播全量枪械自定义状态，用于重连/后加入客户端补状态。</summary>
    public static void Tick()
    {
        TogetherMpTransport.Tick();
        if (!WeaponExecution.IsMultiplayer)
        {
            PendingEntityState.Clear();
            GunRevisions.Clear();
            LastVisualSignature.Clear();
            LastFullStateJson.Clear();
            LastFullStateSent.Clear();
            FullStateBroadcasted.Clear();
            return;
        }
        if (PendingEntityState.Count > 0 && Time.unscaledTime >= _nextPendingRetry)
        {
            _nextPendingRetry = Time.unscaledTime + 0.25f;
            foreach (var id in PendingEntityState.Keys.ToArray())
                if (FindItemBySyncId(id) != null)
                {
                    var pending = PendingEntityState[id];
                    PendingEntityState.Remove(id);
                    HandleClientBroadcast(pending);
                }
        }

        // 专用服务器 is_server=true 但 is_host=false，不能只判断 IsHost。
        // 旧写法只认 IsHost 会导致专用服务器永不广播，晚加入/重连的客户端拿不到配件/弹匣状态。
        if (!WeaponExecution.IsMultiplayer || !(WeaponExecution.IsHost || WeaponExecution.IsServer)) return;

        if (Time.time - _lastFullSyncTime < FullSyncInterval) return;
        _lastFullSyncTime = Time.time;
        try
        {
            BroadcastFullState();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Full state broadcast failed: {ex.Message}");
        }
    }

    /// <summary>已广播过全量状态的枪（用于"状态回到默认值时补发一次"）。</summary>
    private static readonly HashSet<ushort> FullStateBroadcasted = new();
    private static readonly Dictionary<ushort, string> LastFullStateJson = new();
    private static readonly Dictionary<ushort, JObject> PendingEntityState = new();
    private static float _nextPendingRetry;
    private static readonly Dictionary<ushort, long> GunRevisions = new();
    private static readonly Dictionary<ushort, float> LastFullStateSent = new();
    private static readonly Dictionary<ushort, string> LastVisualSignature = new();
    private const float FullStateResendInterval = 20f;

    /// <summary>是否有任意战术设备处于开启/非关闭档位。</summary>
    private static void RefreshVisualIfChanged(Item gun)
    {
        if (gun == null) return;
        var holder = gun.GetComponent<GunAttachmentHolder>();
        var gs = gun.GetComponent<GunScript>();
        var signature = string.Join("|", holder?.attachmentIds ?? new List<string>()) + ":" +
                        (holder?.currentMagId ?? "") + ":" + (gs?.feedType.ToString() ?? "") + ":" + (gs?.hasMag == true ? "1" : "0");
        if (LastVisualSignature.TryGetValue(GetSyncId(gun) ?? 0, out var old) && old == signature) return;
        LastVisualSignature[GetSyncId(gun) ?? 0] = signature;
        try { SuppressorSystem.UpdateSuppressorVisual(gun); }
        catch (Exception ex) { Plugin.Log.LogWarning($"[WeaponMpSync] Refresh visual failed: {ex.Message}"); }
    }

    private static bool IsAnyTacticalOn(Item gun)
    {
        try
        {
            var las = gun.GetComponent<LasTac2Controller>();
            if (las != null && las.NetworkState != 0) return true;
            var k2 = gun.GetComponent<Klesch2UController>();
            if (k2 != null && k2.NetworkState != 0) return true;
            var baldr = gun.GetComponent<BaldrProController>();
            if (baldr != null && baldr.NetworkState != 0) return true;
            var tbl = gun.GetComponent<TblController>();
            if (tbl != null && tbl.NetworkState != 0) return true;
        }
        catch (Exception ex)
        {
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[WeaponMpSync] IsAnyTacticalOn ignored: {ex.Message}");
        }
        return false;
    }

    private static void BroadcastFullState(Item onlyGun = null)
    {
        var holderForGun = onlyGun != null ? onlyGun.GetComponent<GunAttachmentHolder>() : null;
        var holders = onlyGun != null ? new[] { holderForGun } : UnityEngine.Object.FindObjectsOfType<GunAttachmentHolder>();
        foreach (var holder in holders)
        {
            if (holder == null) continue;
            var item = holder.GetComponent<Item>();
            if (item == null) continue;
            var gs = item.GetComponent<GunScript>();
            if (gs == null) continue;
            var gsid = GetSyncId(item);
            if (gsid == null) continue;

            var msg = new JObject
            {
                ["t"] = "fs",
                ["gs"] = gsid.Value,
                ["att"] = new JArray(holder.attachmentIds ?? new List<string>()),
                ["mag"] = holder.currentMagId ?? "",
                ["ft"] = (int)gs.feedType,
                ["mc"] = gs.magCapacity,
                // 全字段下发（不再只在非默认值时发送）：
                // 否则电量充满、noBattery 清空、配件全卸之后，远端会永远保留旧状态。
                ["nb"] = new JArray(holder.noBatteryAttachments ?? new HashSet<string>()),
                ["lc"] = holder.lasTacCharge,
                ["kc"] = holder.kleschCharge,
                ["bc"] = holder.baldrCharge,
                ["tc"] = holder.tblCharge,
            };

            // 战术设备开关/档位：随全量状态一起下发，后加入的客户端才能看到灯是开着的。
            var tl = new JArray();
            var lasCtrl = item.GetComponent<LasTac2Controller>();
            if (lasCtrl != null) tl.Add(new JObject { ["a"] = LasTac2ItemSystem.ItemKey, ["m"] = lasCtrl.NetworkState });
            var k2Ctrl = item.GetComponent<Klesch2UController>();
            if (k2Ctrl != null) tl.Add(new JObject { ["a"] = Klesch2UItemSystem.ItemKey, ["m"] = k2Ctrl.NetworkState });
            var baldrCtrl = item.GetComponent<BaldrProController>();
            if (baldrCtrl != null) tl.Add(new JObject { ["a"] = BaldrProItemSystem.ItemKey, ["m"] = baldrCtrl.NetworkState });
            var tblCtrl = item.GetComponent<TblController>();
            if (tblCtrl != null) tl.Add(new JObject { ["a"] = TblItemSystem.ItemKey, ["m"] = tblCtrl.NetworkState });
            if (tl.Count > 0) msg["tl"] = tl;

            bool hasState = (holder.attachmentIds != null && holder.attachmentIds.Count > 0)
                || !string.IsNullOrEmpty(holder.currentMagId)
                || gs.hasMag
                || holder.noBatteryAttachments.Count > 0
                || holder.lasTacCharge < 1f
                || holder.kleschCharge < 1f
                || holder.baldrCharge < 1f
                || holder.tblCharge < 1f
                || IsAnyTacticalOn(item);

            // 曾经广播过、现在回到默认状态的枪要补发一次，远端才会清空。
            bool wasBroadcasted = FullStateBroadcasted.Contains(gsid.Value);
            if (hasState || wasBroadcasted)
            {
                Broadcast(msg);
                if (hasState) FullStateBroadcasted.Add(gsid.Value);
                else FullStateBroadcasted.Remove(gsid.Value);
            }
        }
    }

    // === 上报方法（客户端调用；主机无需上报，本地即权威） ===

    /// <summary>退弹上报：服务器更新弹匣 rounds 并创建子弹物品（同步回来）。返回是否上报成功。</summary>
    public static bool ReportUnloadRound(Item mag, int newRounds, string ammoId, Vector2 pos)
    {
        var sid = GetSyncId(mag);
        if (sid == null) return false;
        return SendToServer(new JObject
        {
            ["t"] = "ur",
            ["sid"] = sid.Value,
            ["r"] = newRounds,
            ["am"] = ammoId,
            ["x"] = pos.x,
            ["y"] = pos.y,
        });
    }

    /// <summary>刷卡开门上报：服务器扣钥匙卡耐久 + 开门 + 广播</summary>
    public static bool ReportKeycardUse(Item card, float newCondition, Vector2 doorPos)
    {
        var sid = GetSyncId(card);
        if (sid == null) return false;
        return SendToServer(new JObject
        {
            ["t"] = "kc",
            ["sid"] = sid.Value,
            ["c"] = newCondition,
            ["dx"] = doorPos.x,
            ["dy"] = doorPos.y,
        });
    }

    /// <summary>
    /// 武器箱开锁上报：服务器销毁箱子+掉落 + 广播其他客户端。
    /// buildingId 为触发掉落的箱子 ID（小箱/大箱/可选箱三种）；缺省时服务器端会逐个尝试三种 ID。
    /// </summary>
    public static void ReportBunkerBox(Vector2 boxPos, string? buildingId = null)
    {
        // 去重：客户端本地销毁 OnDestroy 会触发上报；随后服务器广播回到本客户端时，
        // 若箱子仍在销毁流程中会再次触发 OnDestroy → 再次上报 → 无限循环。
        // 用（箱子ID+位置）+时间窗抑制重复上报（5 秒内的同一箱子只上报一次）。
        var key = BoxKey(boxPos, buildingId);
        var now = Time.time;
        if (_boxReportTimes.TryGetValue(key, out var last) && now - last < BoxDedupWindow) return;
        if (_boxReportTimes.Count > 512) _boxReportTimes.Clear(); // 有界，避免长局无限增长
        _boxReportTimes[key] = now;

        var msg = new JObject
        {
            ["t"] = "bb",
            ["x"] = boxPos.x,
            ["y"] = boxPos.y,
        };
        if (!string.IsNullOrEmpty(buildingId)) msg["bid"] = buildingId;
        SendToServer(msg);
    }

    /// <summary>物品能否被多人同步定位（有网络 syncId）。用于判断是否走"上报服务器"路径。</summary>
    public static bool CanSync(Item item) => GetSyncId(item).HasValue;

    /// <summary>
    /// 客户端本地消耗/销毁一个还在背包槽里的网络物品前调用，用来清除 KrokMP
    /// ItemSync 的本地槽位快照。否则 KrokMP 会发现“槽位从有物品变成空”，
    /// 并把服务器上的镜像物品当作“丢到地上”处理，产生多余的地上复制品。
    /// </summary>
    public static void SuppressLocalInventoryDrop(Item item)
    {
        if (WeaponExecution.IsAvailable) return;
        if (item == null || !WeaponExecution.IsMultiplayer || WeaponExecution.IsHost) return;

        var syncId = GetSyncId(item);
        if (syncId == null) return;

        try
        {
            if (_itemSyncType == null)
            {
                // 新版事实：统一 "Together" 命名空间，删除已不存在的旧 KrokMP 命名空间死分支。
                var rootNamespace = "Together";
                _itemSyncType = AccessTools.TypeByName(rootNamespace + ".ItemSync");
            }
            if (_itemSyncType == null)
            {
                // 解析失败带目标名，不再静默 return（医疗 AUDIT 禁止静默失败）。
                Plugin.Log.LogWarning("[WeaponMpSync] ItemSync resolve failed for target 'Together.ItemSync' in SuppressLocalInventoryDrop.");
                return;
            }
            if (_clientLastInventoryStateField == null)
                _clientLastInventoryStateField = AccessTools.Field(_itemSyncType, "Client_last_inventory_state");
            if (_clientLastInventoryStateField == null) return;

            var arr = _clientLastInventoryStateField.GetValue(null) as Array;
            if (arr == null) return;
            for (var i = 0; i < arr.Length; i++)
            {
                var syncInfo = arr.GetValue(i);
                if (syncInfo == null) continue;
                var knetidObj = _syncIdProperty != null
                    ? _syncIdProperty.GetValue(syncInfo, null)
                    : _syncIdField.GetValue(syncInfo);
                if (knetidObj == null) continue;
                var idObj = _knetidIdField.GetValue(knetidObj);
                if (idObj != null && Convert.ToUInt16(idObj) == syncId.Value)
                {
                    arr.SetValue(null, i);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] SuppressLocalInventoryDrop failed: {ex.Message}");
        }
    }

    private static string BoxKey(Vector2 pos, string? buildingId = null)
        => (string.IsNullOrEmpty(buildingId) ? "?" : buildingId) + ":" + $"{pos.x:0.0},{pos.y:0.0}";
    private const float BoxDedupWindow = 5f;
    private static readonly Dictionary<string, float> _boxReportTimes = new(StringComparer.Ordinal);

    /// <summary>标记某位置的箱子已由远程广播处理（抑制本地再次上报）</summary>
    private static void MarkBoxHandled(Vector2 pos, string? buildingId = null)
        => _boxReportTimes[BoxKey(pos, buildingId)] = Time.time;

    /// <summary>配件安装上报：服务器端枪 attachmentIds.Add + 销毁配件镜像</summary>
    public static bool ReportAttachInstall(Item gun, string attachmentId, Item attachmentItem,
        int feedType, int magCapacity, int roundsInMag)
    {
        var gsid = GetSyncId(gun);
        if (gsid == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ReportAttachInstall: gun '{gun?.id}' has no network syncId.");
            return false;
        }
        var isid = GetSyncId(attachmentItem);
        if (isid == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ReportAttachInstall: attachment '{attachmentItem?.id}' has no network syncId.");
            return false;
        }
        var ok = SendToServer(new JObject
        {
            ["t"] = "ai",
            ["gs"] = gsid.Value,
            ["a"] = attachmentId,
            ["is"] = isid.Value,
            ["ft"] = feedType,
            ["mc"] = magCapacity,
            ["rm"] = roundsInMag,
        });
        Plugin.Log.LogInfo($"[WeaponMpSync] Client reported attach '{attachmentId}' to gun syncId={gsid.Value}, ok={ok}.");
        return ok;
    }

    /// <summary>配件卸下上报（级联卸下逐个上报）：服务器端移除 attachmentIds、创建配件物品、应用供弹状态</summary>
    public static bool ReportAttachDetach(Item gun, string detachedId, float charge, bool hadBattery,
        int feedType, int magCapacity, int roundsInMag, Vector2 spawnPos)
    {
        var gsid = GetSyncId(gun);
        if (gsid == null) return false;
        var msg = new JObject
        {
            ["t"] = "ad",
            ["gs"] = gsid.Value,
            ["a"] = detachedId,
            ["c"] = charge,
            ["ft"] = feedType,
            ["mc"] = magCapacity,
            ["rm"] = roundsInMag,
            ["x"] = spawnPos.x,
            ["y"] = spawnPos.y,
        };
        if (hadBattery) msg["hb"] = 1;
        return SendToServer(msg);
    }

    /// <summary>同步枪械当前弹匣/供弹状态（currentMagId 等自定义字段）。</summary>
    public static void SyncMagState(Item gun)
    {
        if (gun == null) return;
        var holder = gun.GetComponent<GunAttachmentHolder>();
        var gs = gun.GetComponent<GunScript>();
        var gsid = GetSyncId(gun);
        if (gsid == null) return;
        var msg = new JObject
        {
            ["t"] = "mg",
            ["gs"] = gsid.Value,
            ["mag"] = holder != null ? holder.currentMagId : "",
            ["hm"] = gs != null && gs.hasMag,
            ["rm"] = gs != null ? gs.roundsInMag : 0,
            ["ft"] = gs != null ? (int)gs.feedType : 0,
            ["mc"] = gs != null ? gs.magCapacity : 0,
        };

        if (WeaponExecution.IsMultiplayer && (WeaponExecution.IsHost || WeaponExecution.IsServer))
            Broadcast(msg);
    }

    internal static bool RequestLoadMagazine(Item gun, Item magazine)
    {
        var gunId = GetSyncId(gun);
        var magazineId = GetSyncId(magazine);
        return gunId != null && magazineId != null && SendToServer(new JObject
        {
            ["t"] = "lm", ["gs"] = gunId.Value, ["is"] = magazineId.Value
        });
    }

    private static void ServerLoadMagazine(JObject msg)
    {
        var item = FindItemBySyncId(msg.Value<ushort>("gs"));
        var magazine = FindItemBySyncId(msg.Value<ushort>("is"));
        var gun = item != null ? item.GetComponent<GunScript>() : null;
        var ammo = magazine != null ? magazine.GetComponent<AmmoScript>() : null;
        if (gun == null || ammo == null || gun.hasMag || ammo.itemType != AmmoScript.AmmoItemType.Magazine) return;
        if (!GunLoadMagPatch.GunToMagMap.TryGetValue(item.id, out var allowed) || !allowed.Contains(magazine.id)) return;
        gun.LoadMag(ammo);
    }

    internal static bool RequestEjectMagazine(Item gun)
    {
        var sid = GetSyncId(gun);
        return sid != null && SendToServer(new JObject { ["t"] = "em", ["gs"] = sid.Value });
    }

    private static void ServerEjectMagazine(JObject msg)
    {
        var item = FindItemBySyncId(msg.Value<ushort>("gs"));
        var gun = item != null ? item.GetComponent<GunScript>() : null;
        if (gun == null || !gun.hasMag || gun.feedType != GunScript.FeedType.Mag ||
            !GunLoadMagPatch.GunToMagMap.ContainsKey(item!.id)) return;
        gun.UnloadMag();
    }

    /// <summary>同步战术设备（手电/激光）档位状态。</summary>
    public static void SyncTacticalState(Item gun, string attachmentId, int state)
    {
        if (gun == null || string.IsNullOrEmpty(attachmentId)) return;
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost)
        {
            var gsid = GetSyncId(gun);
            if (gsid == null) return;
            SendToServer(new JObject
            {
                ["t"] = "tl",
                ["gs"] = gsid.Value,
                ["a"] = attachmentId,
                ["m"] = state,
            });
        }
        else if (WeaponExecution.IsMultiplayer && WeaponExecution.IsHost)
        {
            BroadcastTacticalState(gun, attachmentId, state);
        }
    }

    /// <summary>
    /// 主机端安装配件后，把配件状态广播给所有非主机客户端。
    /// 客户端不需要销毁/创建物品；物品增删由 KrokMP 服务器权威同步处理，
    /// 这里只同步 KrokMP 不认识的 GunAttachmentHolder.attachmentIds 等自定义状态。
    /// </summary>
    public static void BroadcastAttachInstall(Item gun, string attachmentId,
        int feedType, int magCapacity, int roundsInMag)
    {
        var gsid = GetSyncId(gun);
        if (gsid == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] BroadcastAttachInstall: gun '{gun?.id}' has no network syncId.");
            return;
        }
        Broadcast(new JObject
        {
            ["t"] = "ai",
            ["gs"] = gsid.Value,
            ["a"] = attachmentId,
            ["ft"] = feedType,
            ["mc"] = magCapacity,
            ["rm"] = roundsInMag,
        });
        BroadcastFullState(gun);
        Plugin.Log.LogInfo($"[WeaponMpSync] Broadcasted attach '{attachmentId}' for gun syncId={gsid.Value}.");
    }

    private static void BroadcastTacticalState(Item gun, string attachmentId, int state)
    {
        var gsid = GetSyncId(gun);
        if (gsid == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] BroadcastTacticalState: gun '{gun?.id}' has no network syncId.");
            return;
        }
        Broadcast(new JObject
        {
            ["t"] = "tl",
            ["gs"] = gsid.Value,
            ["a"] = attachmentId,
            ["m"] = state,
        });
    }

    /// <summary>主机端卸下配件后，把配件状态广播给所有非主机客户端。</summary>
    public static void BroadcastAttachDetach(Item gun, string detachedId,
        int feedType, int magCapacity, int roundsInMag)
    {
        var gsid = GetSyncId(gun);
        if (gsid == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] BroadcastAttachDetach: gun '{gun?.id}' has no network syncId.");
            return;
        }
        Broadcast(new JObject
        {
            ["t"] = "ad",
            ["gs"] = gsid.Value,
            ["a"] = detachedId,
            ["ft"] = feedType,
            ["mc"] = magCapacity,
            ["rm"] = roundsInMag,
        });
        Plugin.Log.LogInfo($"[WeaponMpSync] Broadcasted detach '{detachedId}' for gun syncId={gsid.Value}.");
    }

    /// <summary>发送消息到服务器。返回是否成功（失败时调用方应退回本地行为，避免物品丢失）。</summary>
    private static bool SendToServer(JObject msg)
    {
        if (WeaponExecution.IsAvailable)
        {
            if (msg["gs"] != null)
            {
                GunRevisions.TryGetValue(msg.Value<ushort>("gs"), out var revision);
                msg["expectedRevision"] = revision;
            }
            return TogetherMpTransport.SendToServer(msg);
        }

        try
        {
            if (MultiplayerApi.SendToServer(Channel, msg)) return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] SendToServer failed: {ex.Message}");
        }

        return false;
    }

    // === 服务器 handler（处理客户端上报） ===

    private static bool CanOperateItem(Body sender, Item item)
    {
        var owner = item.GetComponentInParent<Body>();
        if (owner != null) return owner == sender;
        var ownerLimb = item.GetComponentInParent<Limb>();
        if (ownerLimb != null) return sender.limbs != null && sender.limbs.Contains(ownerLimb);
        return Vector2.Distance(sender.transform.position, item.transform.position) <= 3f;
    }

    private static JToken HandleServerMessage(JToken payload)
    {
        try
        {
            if (payload is not JObject msg) return null;
            var type = msg.Value<string>("t");
            if (WeaponExecution.IsAvailable)
            {
                var sender = TogetherMpTransport.CurrentSenderBody;
                if (sender == null || !sender.conscious) return null;
                foreach (var field in new[] { "gs", "sid", "is" })
                {
                    if (msg[field] == null) continue;
                    var target = FindItemBySyncId(msg.Value<ushort>(field));
                    if (target == null || !CanOperateItem(sender, target)) return null;
                }
            }
            if (WeaponExecution.IsAvailable && msg["gs"] != null)
            {
                var id = msg.Value<ushort>("gs");
                GunRevisions.TryGetValue(id, out var current);
                if (msg.Value<long>("expectedRevision") != current)
                {
                    var staleGun = FindItemBySyncId(id);
                    if (staleGun != null) BroadcastFullState(staleGun);
                    return new JObject { ["accepted"] = false, ["reason"] = "stale gun revision" };
                }
                GunRevisions[id] = current + 1;
            }
            var transactionGun = msg["gs"] != null ? FindItemBySyncId(msg.Value<ushort>("gs")) : null;
            var transactionAmmo = msg["sid"] != null ? FindItemBySyncId(msg.Value<ushort>("sid"))?.GetComponent<AmmoScript>() : null;
            int beforeRounds = transactionAmmo != null ? transactionAmmo.rounds : -1;
            switch (type)
            {
                case "ur": ServerUnloadRound(msg); break;
                case "kc": ServerKeycardUse(msg); break;
                case "bb": ServerBunkerBox(msg); break;
                case "ai": ServerAttachInstall(msg); break;
                case "ad": ServerAttachDetach(msg); break;
                case "tl": ServerTacticalState(msg); break;
                case "em": ServerEjectMagazine(msg); break;
                case "lm": ServerLoadMagazine(msg); break;
            }
            bool accepted = type switch
            {
                "lm" => transactionGun != null && transactionGun.GetComponent<GunScript>()?.hasMag == true,
                "em" => transactionGun != null && transactionGun.GetComponent<GunScript>()?.hasMag == false,
                "ai" => transactionGun != null && transactionGun.GetComponent<GunAttachmentHolder>()?.attachmentIds.Contains(msg.Value<string>("a")) == true,
                "ad" => transactionGun != null && transactionGun.GetComponent<GunAttachmentHolder>()?.attachmentIds.Contains(msg.Value<string>("a")) == false,
                "ur" => transactionAmmo != null && transactionAmmo.rounds == beforeRounds - 1,
                "tl" => transactionGun != null,
                _ => false
            };
            return new JObject { ["accepted"] = accepted, ["reason"] = accepted ? "committed" : "validation failed or unsupported transaction" };
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Server handler error: {ex.Message}");
        }
        return null;
    }

    /// <summary>服务器端退弹：更新弹匣 rounds + 创建子弹（Utils.Create 自动同步）</summary>
    private static void ServerUnloadRound(JObject msg)
    {
        var mag = FindItemBySyncId(msg.Value<ushort>("sid"));
        var ammoId = msg.Value<string>("am");
        var newRounds = msg.Value<int>("r");
        var pos = new Vector2(msg.Value<float>("x"), msg.Value<float>("y"));

        if (mag == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerUnloadRound: mag not found (sid={msg.Value<ushort>("sid")}).");
            return;
        }

        var ammo = mag.GetComponent<AmmoScript>();
        if (ammo == null || ammo.maxRounds <= 0)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerUnloadRound rejected: mag '{mag.id}' has no AmmoScript capacity.");
            return;
        }

        // 口径/弹种校验：只允许该弹匣"应该装"的子弹，杜绝客户端用任意物品 id 造物。
        var expectedAmmoId = CaliberRegistry.GetAmmoForMag(mag.id)
                             ?? AmmoScript.AmmoTypeToItem(ammo.ammoType);
        if (string.IsNullOrEmpty(ammoId) || !string.Equals(ammoId, expectedAmmoId, StringComparison.OrdinalIgnoreCase))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerUnloadRound rejected ammo '{ammoId}' for mag '{mag.id}' (expected '{expectedAmmoId}').");
            return;
        }

        // 回放防护：必须是"比服务器镜像更少"的一次真实退弹。
        // - newRounds < 0 或 > maxRounds：非法；
        // - 镜像已有数据且 newRounds >= 当前 rounds：重复投递/回放，直接拒绝。
        if (newRounds < 0 || newRounds > ammo.maxRounds)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerUnloadRound rejected rounds={newRounds}/{ammo.maxRounds} for mag '{mag.id}'.");
            return;
        }
        if (ammo.rounds <= 0 || newRounds != ammo.rounds - 1)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerUnloadRound rejected: rounds={newRounds}, mirror={ammo.rounds}, mag '{mag.id}'.");
            return;
        }

        ammo.rounds = newRounds;

        pos = mag.transform.position;

        var go = Utils.Create(ammoId, pos, 0f);
        if (go != null)
        {
            go.AddComponent<FreshItemDrop>();
            Plugin.Log.LogInfo($"[WeaponMpSync] Server spawned round '{ammoId}' for client unload (rounds={newRounds}/{ammo.maxRounds}).");
        }
        else
        {
            ammo.rounds++;
            Plugin.Log.LogWarning($"[WeaponMpSync] Round creation failed; ammo restored for '{mag.id}'.");
        }
    }

    /// <summary>服务器端刷卡：扣钥匙卡耐久 + 开门 + 广播其他客户端</summary>
    private static void ServerKeycardUse(JObject msg)
    {
        var card = FindItemBySyncId(msg.Value<ushort>("sid"));
        var cond = msg.Value<float>("c");
        var doorPos = new Vector2(msg.Value<float>("dx"), msg.Value<float>("dy"));

        if (card != null)
            card.SetCondition(Mathf.Clamp(cond, 0f, 1f));

        BackgroundifyDoorAt(doorPos);
        Broadcast(new JObject { ["t"] = "bd", ["x"] = doorPos.x, ["y"] = doorPos.y });
    }

    /// <summary>服务器端武器箱开锁：销毁箱子（触发主机端掉落）+ 广播其他客户端</summary>
    private static void ServerBunkerBox(JObject msg)
    {
        var boxPos = new Vector2(msg.Value<float>("x"), msg.Value<float>("y"));
        var buildingId = msg.Value<string>("bid"); // 旧版本客户端可能不带该字段
        DestroyBoxAt(boxPos, buildingId);
        var echo = new JObject { ["t"] = "bb", ["x"] = boxPos.x, ["y"] = boxPos.y };
        if (!string.IsNullOrEmpty(buildingId)) echo["bid"] = buildingId;
        Broadcast(echo);
    }

    /// <summary>服务器端配件安装：枪镜像 attachmentIds.Add + 销毁配件镜像</summary>
    private static void ServerAttachInstall(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        var attachmentId = msg.Value<string>("a");
        var attachmentItem = FindItemBySyncId(msg.Value<ushort>("is"));
        if (gun == null || attachmentItem == null || !IsKnownAttachmentId(attachmentId))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachInstall rejected: gun={(gun == null ? "null" : gun.id)}, attachment={attachmentId ?? "null"} (not a known attachment).");
            return;
        }

        // 服务器镜像枪可能还没有 GunAttachmentHolder（只有客户端本地在安装时才会
        // AddComponent）。如果不在这里补建，服务端就永远无法记录客户端安装的配件。
        // 注意：以下校验必须放在修改 holder / 销毁镜像之前，避免拒绝后留下半完成状态。
        var holder = gun.GetComponent<GunAttachmentHolder>();

        // 霰弹枪（MP133/MP153/AA12）：暂时不支持安装任何配件。
        // 客户端本地已被 SuppressorSystem.AttachToGun 拦截，这里再挡一次，
        // 防止旧版本客户端 / 异常请求把配件写到主机镜像上。
        if (SuppressorSystem.IsShotgun(gun))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Rejected attachment '{attachmentId}' on shotgun '{gun.id}' (attachments not supported yet).");
            return;
        }

        // 待安装的配件镜像必须与上报 id 一致、且确实在枪附近（防止凭 syncId 销毁他人物品）。
        if (attachmentItem != null)
        {
            if (!string.Equals(attachmentItem.id, attachmentId, StringComparison.OrdinalIgnoreCase))
            {
                Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachInstall rejected: mirror id '{attachmentItem.id}' != '{attachmentId}'.");
                return;
            }
            if (!IsNearGun(attachmentItem, gun))
            {
                Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachInstall rejected: attachment '{attachmentId}' too far from gun '{gun.id}'.");
                return;
            }
        }

        if (WeaponExecution.IsAvailable)
        {
            SuppressorSystem.AttachToGun(gun, attachmentItem);
            return;
        }
        if (holder == null)
            holder = gun.gameObject.AddComponent<GunAttachmentHolder>();
        if (!holder.attachmentIds.Contains(attachmentId))
            holder.attachmentIds.Add(attachmentId);
        if (attachmentItem != null && IsTacticalLightId(attachmentId))
        {
            float charge = attachmentItem.battery == null ? 0f : Mathf.Clamp01(attachmentItem.condition);
            if (attachmentItem.battery == null) holder.noBatteryAttachments.Add(attachmentId);
            else holder.noBatteryAttachments.Remove(attachmentId);
            if (attachmentId == LasTac2ItemSystem.ItemKey) holder.lasTacCharge = charge;
            else if (attachmentId == Klesch2UItemSystem.ItemKey) holder.kleschCharge = charge;
            else if (attachmentId == BaldrProItemSystem.ItemKey) holder.baldrCharge = charge;
            else if (attachmentId == TblItemSystem.ItemKey) holder.tblCharge = charge;
        }

        // 镜像客户端本地安装时的 SKS 供弹方式切换，保证主机上的 SKS 也是正确的
        // Direct/Mag 状态（否则主机后续开枪/装弹会按旧模式处理）。
        var gunScript = gun.GetComponent<GunScript>();
        if (gunScript != null)
        {
            if (string.Equals(attachmentId, SksA5MagItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                gunScript.feedType = GunScript.FeedType.Mag;
                gunScript.magCapacity = SksA5MagItemSystem.MaxRounds;
                gunScript.roundsInMag = 0;
            }
            else if (string.Equals(attachmentId, SksIntegralMagItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                gunScript.feedType = GunScript.FeedType.Direct;
                gunScript.magCapacity = SKSItemSystem.MagCapacity;
                gunScript.roundsInMag = 0;
            }
        }

        // 刷新主机端枪械合成贴图，让主机上看到的枪也有配件外观。
        RefreshVisualIfChanged(gun);

        if (attachmentItem != null)
        {
            try { UnityEngine.Object.Destroy(attachmentItem.gameObject); }
            catch (Exception ex) { Plugin.Log.LogWarning($"[WeaponMpSync] Destroy attachment mirror failed: {ex.Message}"); }
        }

        // 客户端上报安装后，把状态再广播给其他非主机客户端。
        try
        {
            BroadcastAttachInstall(gun, attachmentId,
                gunScript != null ? (int)gunScript.feedType : 0,
                gunScript != null ? gunScript.magCapacity : 0,
                gunScript != null ? gunScript.roundsInMag : 0);
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[WeaponMpSync] Broadcast attach failed: {ex.Message}"); }

        Plugin.Log.LogInfo($"[WeaponMpSync] Server applied attach '{attachmentId}'.");
    }

    /// <summary>服务器端配件卸下：移除 attachmentIds + 创建配件物品（同步回来）+ 应用供弹状态</summary>
    private static void ServerAttachDetach(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachDetach: gun not found for syncId={msg.Value<ushort>("gs")}.");
            return;
        }

        var id = msg.Value<string>("a");
        if (!IsKnownAttachmentId(id))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachDetach rejected: '{id ?? "null"}' is not a known attachment.");
            return;
        }

        var holder = gun.GetComponent<GunAttachmentHolder>();
        if (holder == null)
            holder = gun.gameObject.AddComponent<GunAttachmentHolder>();

        if (WeaponExecution.IsAvailable)
        {
            SuppressorSystem.DetachCascade(gun, id);
            return;
        }

        // 只有服务器镜像里确实装着这个配件才允许卸下并造物：
        // Remove 返回 false 说明是重复投递/伪造请求（旧实现忽略返回值 → 可无限刷配件）。
        if (!holder.attachmentIds.Remove(id!))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerAttachDetach ignored: '{id}' not attached to gun '{gun.id}' (replay?).");
            return;
        }

        // SKS 卸下 SKS-A5 弹匣：恢复默认 10 发弹仓改件（与客户端本地逻辑一致）
        if (string.Equals(id, SksA5MagItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            && !holder.attachmentIds.Contains(SksIntegralMagItemSystem.ItemKey))
        {
            holder.attachmentIds.Add(SksIntegralMagItemSystem.ItemKey);
        }

        // 服务器端创建卸下的配件物品（Utils.Create 自动同步到所有客户端，包括发起客户端）
        // 位置必须使用客户端上报的位置，而不是主机 PlayerCamera 的位置；
        // NaN / 超远坐标（> MaxAttachmentSpawnDistance）回落到枪的位置，避免把物品扔到地图外。
        var spawnPos = ResolveAttachmentSpawnPos(msg, gun);
        var spawned = Utils.Create(id!, spawnPos, 0f);
        if (spawned != null && IsTacticalLightId(id))
        {
            // 战术手电电量写回（延迟写回，Utils.Create 内部流程会覆盖 condition）。
            // 只有战术灯才挂 TacticalLightDetachedCharge；普通配件挂这个会把耐久改成 1%。
            var charge = msg.Value<float>("c");
            var setter = spawned.AddComponent<TacticalLightDetachedCharge>();
            setter.lightId = id;
            setter.charge = Mathf.Max(charge, 0.01f);
            setter.hadBattery = msg["hb"] != null;
        }

        // 应用枪械供弹状态（SKS 弹匣切换等）。
        // 这些字段来自客户端，必须夹取到合法范围：否则可把主机镜像枪的
        // magCapacity 改成任意值（旧实现直接赋值）。
        var gunScript = gun.GetComponent<GunScript>();
        if (gunScript != null)
        {
            int feedType = msg.Value<int>("ft");
            int magCapacity = Mathf.Clamp(msg.Value<int>("mc"), 0, MaxAllowedMagCapacity);
            int roundsInMag = Mathf.Clamp(msg.Value<int>("rm"), 0, magCapacity);

            gunScript.feedType = feedType == (int)GunScript.FeedType.Direct
                ? GunScript.FeedType.Direct
                : GunScript.FeedType.Mag;
            gunScript.magCapacity = magCapacity;
            gunScript.roundsInMag = roundsInMag;
        }

        // 刷新主机端枪械合成贴图，让主机端显示的卸下状态与客户端一致。
        RefreshVisualIfChanged(gun);

        // 客户端上报卸下后，把状态广播给其他非主机客户端。
        try
        {
            BroadcastAttachDetach(gun, id,
                gunScript != null ? (int)gunScript.feedType : 0,
                gunScript != null ? gunScript.magCapacity : 0,
                gunScript != null ? gunScript.roundsInMag : 0);
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[WeaponMpSync] Broadcast detach failed: {ex.Message}"); }

        Plugin.Log.LogInfo($"[WeaponMpSync] Server applied detach '{id}'.");
    }

    private static bool IsTacticalLightId(string id)
    {
        return string.Equals(id, LasTac2ItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, Klesch2UItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, BaldrProItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, TblItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>配件/被卸下物品允许距离枪械的最大距离（世界单位）。</summary>
    private const float MaxAttachmentSpawnDistance = 12f;

    /// <summary>客户端上报的弹匣容量上限（RPD 100 发 / X-47 50 发，留余量）。</summary>
    private const int MaxAllowedMagCapacity = 150;

    /// <summary>
    /// 是否为"已知的可安装配件 id"。
    ///
    /// 目的：客户端上报的 `a` 字段是任意字符串，旧实现直接 `Utils.Create(id)`，
    /// 等于允许客户端生成任意已注册物品（枪、护甲、食物……）。
    /// 这里用两层白名单收口：
    ///   1) `WeaponCacheBunker.WeaponPartIds`（配件掉落池，显式列表）；
    ///   2) `GunAttachmentSlots.GetSlotType` 能识别出具体槽位的 id。
    /// 工具类（多功能钳/维修套件）虽在掉落池里，但不是配件，单独排除。
    /// 枪械/护甲/食物等会落到 None / Other，被拒绝。
    /// </summary>
    private static bool IsKnownAttachmentId(string? id)
    {
        if (string.IsNullOrEmpty(id)) return false;

        // 工具不是配件：不允许通过"卸下配件"消息生成
        if (string.Equals(id, LeathermanItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, WeaponRepairKitItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            return false;

        foreach (var partId in WeaponCacheBunker.WeaponPartIds)
            if (string.Equals(partId, id, StringComparison.OrdinalIgnoreCase))
                return true;

        return GunAttachmentSlots.GetSlotType(id) switch
        {
            AttachmentSlotType.None => false,
            AttachmentSlotType.Other => false,
            _ => true,
        };
    }

    /// <summary>物品是否在枪械附近（用于拦截"凭 syncId 销毁他人物品"）。</summary>
    private static bool IsNearGun(Item? item, Item? gun)
    {
        if (item == null || gun == null) return false;
        try
        {
            return Vector2.Distance(item.transform.position, gun.transform.position) <= MaxAttachmentSpawnDistance;
        }
        catch { return false; }
    }

    /// <summary>
    /// 解析客户端上报的掉落位置；NaN/Infinity/超远坐标回落到枪的位置，
    /// 避免把物品生成到地图外或跨图生成。
    /// </summary>
    private static Vector2 ResolveAttachmentSpawnPos(JObject msg, Item gun)
    {
        var pos = new Vector2(msg.Value<float>("x"), msg.Value<float>("y"));
        if (float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsInfinity(pos.x) || float.IsInfinity(pos.y))
            return gun.transform.position;

        try
        {
            if (Vector2.Distance(pos, gun.transform.position) > MaxAttachmentSpawnDistance)
                return gun.transform.position;
        }
        catch { return gun.transform.position; }

        return pos;
    }

    /// <summary>客机装弹匣后请求服务器销毁该弹匣镜像，避免背包/地上多出重复弹匣。</summary>
    public static void ReportConsumeItem(Item item)
    {
        if (!WeaponExecution.IsMultiplayer || WeaponExecution.IsHost || WeaponExecution.IsServer) return;
        var sid = GetSyncId(item);
        if (sid == null) return;
        SendToServer(new JObject { ["t"] = "ci", ["sid"] = sid.Value });
    }

    private static void ServerConsumeItem(JObject msg)
    {
        var item = FindItemBySyncId(msg.Value<ushort>("sid"));
        if (item == null)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ServerConsumeItem: item not found (sid={msg.Value<ushort>("sid")}).");
            return;
        }
        Plugin.Log.LogInfo($"[WeaponMpSync] Server consumed item '{item.id}' (sid={msg.Value<ushort>("sid")}).");
        try { UnityEngine.Object.Destroy(item.gameObject); }
        catch (Exception ex) { Plugin.Log.LogWarning($"[WeaponMpSync] ServerConsumeItem destroy failed: {ex.Message}"); }
    }

    private static void ServerMagState(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null) return;
        ApplyMagState(gun, msg);
        Broadcast(msg);
    }

    private static void ClientMagState(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null) return;
        ApplyMagState(gun, msg);
    }

    private static void ClientFullState(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null) return;
        try
        {
            var holder = gun.GetComponent<GunAttachmentHolder>();
            if (holder == null)
                holder = gun.gameObject.AddComponent<GunAttachmentHolder>();
            string oldVisual = string.Join("|", holder.attachmentIds) + ":" + holder.currentMagId;
            if (msg["att"] is JArray arr)
                holder.attachmentIds = arr.OfType<JValue>()
                    .Select(v => v.Value<string>())
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToList();
            holder.currentMagId = msg.Value<string>("mag") ?? "";

            // nb 现在总是下发（可能是空数组）：空数组代表"远端也应清空"。
            if (msg["nb"] is JArray nbArr)
            {
                holder.noBatteryAttachments.Clear();
                foreach (var tok in nbArr.OfType<JValue>())
                {
                    var id = tok.Value<string>();
                    if (!string.IsNullOrEmpty(id)) holder.noBatteryAttachments.Add(id);
                }
            }

            // 电量也总是下发，并夹取到 0~1（旧实现只在非默认值时发，充满电后远端永远是旧值）。
            // 注意：字段缺失时保持原值，兼容"旧版主机 + 新版客户端"的混装场景。
            if (msg["lc"] != null) holder.lasTacCharge = Mathf.Clamp(msg.Value<float>("lc"), 0f, 1f);
            if (msg["kc"] != null) holder.kleschCharge = Mathf.Clamp(msg.Value<float>("kc"), 0f, 1f);
            if (msg["bc"] != null) holder.baldrCharge = Mathf.Clamp(msg.Value<float>("bc"), 0f, 1f);
            if (msg["tc"] != null) holder.tblCharge = Mathf.Clamp(msg.Value<float>("tc"), 0f, 1f);

            var gs = gun.GetComponent<GunScript>();
            if (gs != null)
            {
                int ft = msg.Value<int>("ft");
                int mc = Mathf.Clamp(msg.Value<int>("mc"), 0, MaxAllowedMagCapacity);
                gs.feedType = ft == (int)GunScript.FeedType.Direct
                    ? GunScript.FeedType.Direct
                    : GunScript.FeedType.Mag;
                gs.magCapacity = mc;
            }

            // 恢复战术灯控制器（Attach 现在会保留已有状态），随后再按消息里的档位覆盖。
            if (holder.attachmentIds != null)
            {
                if (holder.attachmentIds.Contains(LasTac2ItemSystem.ItemKey))
                    LasTac2Controller.Attach(gun, holder.lasTacCharge);
                if (holder.attachmentIds.Contains(Klesch2UItemSystem.ItemKey))
                    Klesch2UController.Attach(gun);
                if (holder.attachmentIds.Contains(BaldrProItemSystem.ItemKey))
                    BaldrProController.Attach(gun);
                if (holder.attachmentIds.Contains(TblItemSystem.ItemKey))
                    TblController.Attach(gun);
            }
            if (msg["tl"] is JArray tlArr)
            {
                foreach (var tok in tlArr.OfType<JObject>())
                {
                    var tid = tok.Value<string>("a");
                    if (!string.IsNullOrEmpty(tid))
                        ApplyTacticalState(gun, tid!, tok.Value<int>("m"));
                }
            }

            string newVisual = string.Join("|", holder.attachmentIds) + ":" + holder.currentMagId;
            RefreshVisualIfChanged(gun);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ClientFullState failed: {ex.Message}");
        }
    }

    private static void ApplyMagState(Item gun, JObject msg)
    {
        var holder = gun.GetComponent<GunAttachmentHolder>();
        if (holder == null)
            holder = gun.gameObject.AddComponent<GunAttachmentHolder>();
        holder.currentMagId = msg.Value<string>("mag") ?? "";
        var gs = gun.GetComponent<GunScript>();
        if (gs != null)
        {
            int ft = msg.Value<int>("ft");
            int mc = Mathf.Clamp(msg.Value<int>("mc"), 0, MaxAllowedMagCapacity);
            gs.hasMag = msg.Value<bool>("hm");
            gs.feedType = ft == (int)GunScript.FeedType.Direct
                ? GunScript.FeedType.Direct
                : GunScript.FeedType.Mag;
            gs.magCapacity = mc;
            gs.roundsInMag = Mathf.Clamp(msg.Value<int>("rm"), 0, mc);
        }
        RefreshVisualIfChanged(gun);
    }

    private static void ServerTacticalState(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null) return;
        var id = msg.Value<string>("a");
        var state = msg.Value<int>("m");
        ApplyTacticalState(gun, id, state);
        BroadcastTacticalState(gun, id, state);
    }

    private static void ClientTacticalState(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        if (gun == null) return;
        ApplyTacticalState(gun, msg.Value<string>("a"), msg.Value<int>("m"));
    }

    private static void ApplyTacticalState(Item gun, string id, int state)
    {
        if (gun == null || string.IsNullOrEmpty(id)) return;
        try
        {
            if (string.Equals(id, LasTac2ItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctrl = gun.GetComponent<LasTac2Controller>();
                if (ctrl == null) ctrl = LasTac2Controller.Attach(gun, 1f);
                ctrl.SetNetworkMode(state);
            }
            else if (string.Equals(id, Klesch2UItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctrl = gun.GetComponent<Klesch2UController>();
                if (ctrl == null) ctrl = Klesch2UController.Attach(gun);
                ctrl.SetNetworkOn(state != 0);
            }
            else if (string.Equals(id, BaldrProItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctrl = gun.GetComponent<BaldrProController>();
                if (ctrl == null) ctrl = BaldrProController.Attach(gun);
                ctrl.SetNetworkMode(state);
            }
            else if (string.Equals(id, TblItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
            {
                var ctrl = gun.GetComponent<TblController>();
                if (ctrl == null) ctrl = TblController.Attach(gun);
                ctrl.SetNetworkOn(state != 0);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ApplyTacticalState failed: {ex.Message}");
        }
    }

    // === 客户端广播应用（服务器把主机/其他客户端的配件状态广播到各客户端） ===

    private static void ClientAttachInstall(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        var id = msg.Value<string>("a");
        if (gun == null || string.IsNullOrEmpty(id))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ClientAttachInstall: cannot find local gun for syncId={msg.Value<ushort>("gs")}.");
            return;
        }

        var holder = gun.GetComponent<GunAttachmentHolder>();
        if (holder == null)
            holder = gun.gameObject.AddComponent<GunAttachmentHolder>();
        if (!holder.attachmentIds.Contains(id))
            holder.attachmentIds.Add(id);

        var gunScript = gun.GetComponent<GunScript>();
        if (gunScript != null)
        {
            gunScript.feedType = (GunScript.FeedType)msg.Value<int>("ft");
            gunScript.magCapacity = msg.Value<int>("mc");
            gunScript.roundsInMag = msg.Value<int>("rm");
        }

        Plugin.Log.LogInfo($"[WeaponMpSync] Client applied broadcast attach '{id}' to gun syncId={msg.Value<ushort>("gs")}.");

        RefreshVisualIfChanged(gun);
    }

    private static void ClientAttachDetach(JObject msg)
    {
        var gun = FindItemBySyncId(msg.Value<ushort>("gs"));
        var id = msg.Value<string>("a");
        if (gun == null || string.IsNullOrEmpty(id))
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] ClientAttachDetach: cannot find local gun for syncId={msg.Value<ushort>("gs")}.");
            return;
        }

        var holder = gun.GetComponent<GunAttachmentHolder>();
        if (holder == null)
            holder = gun.gameObject.AddComponent<GunAttachmentHolder>();
        holder.attachmentIds.Remove(id);

        // 与本地卸下 SKS-A5 的逻辑保持一致：恢复默认 10 发弹仓改件。
        if (string.Equals(id, SksA5MagItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase)
            && !holder.attachmentIds.Contains(SksIntegralMagItemSystem.ItemKey))
        {
            holder.attachmentIds.Add(SksIntegralMagItemSystem.ItemKey);
        }

        var gunScript = gun.GetComponent<GunScript>();
        if (gunScript != null)
        {
            gunScript.feedType = (GunScript.FeedType)msg.Value<int>("ft");
            gunScript.magCapacity = msg.Value<int>("mc");
            gunScript.roundsInMag = msg.Value<int>("rm");
        }

        Plugin.Log.LogInfo($"[WeaponMpSync] Client applied broadcast detach '{id}' from gun syncId={msg.Value<ushort>("gs")}.");

        RefreshVisualIfChanged(gun);
    }

    // === 客户端广播 handler（接收服务器广播的建筑操作） ===

    private static void HandleClientBroadcast(JToken payload)
    {
        try
        {
            // 主机不处理广播：Broadcast 默认 includeHost=false（只发非主机客户端），
            // 且主机端已在服务器 handler 中直接执行过。此检查是冗余安全网。
            if (WeaponExecution.IsHost) return;
            if (payload is not JObject msg) return;
            if (msg["gs"] != null)
            {
                var id = msg.Value<ushort>("gs");
                long revision = msg.Value<long>("gunRevision");
                if (GunRevisions.TryGetValue(id, out var current) && revision < current) return;
                GunRevisions[id] = revision;
                if (FindItemBySyncId(id) == null)
                {
                    if (PendingEntityState.Count < 256 || PendingEntityState.ContainsKey(id))
                        PendingEntityState[id] = (JObject)msg.DeepClone();
                    return;
                }
            }

            switch (msg.Value<string>("t"))
            {
                case "bd":
                    BackgroundifyDoorAt(new Vector2(msg.Value<float>("x"), msg.Value<float>("y")));
                    break;
                case "bb":
                    var boxPos = new Vector2(msg.Value<float>("x"), msg.Value<float>("y"));
                    var boxId = msg.Value<string>("bid");
                    // 先标记已处理：防止本地 OnDestroy 再次上报触发循环
                    MarkBoxHandled(boxPos, boxId);
                    DestroyBoxAt(boxPos, boxId);
                    break;
                case "ai":
                    ClientAttachInstall(msg);
                    break;
                case "ad":
                    ClientAttachDetach(msg);
                    break;
                case "tl":
                    ClientTacticalState(msg);
                    break;
                case "mg":
                    ClientMagState(msg);
                    break;
                case "fs":
                    ClientFullState(msg);
                    break;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Client broadcast handler error: {ex.Message}");
        }
    }

    /// <summary>广播给所有非主机客户端（includeHost=false）。主机端由服务器 handler 直接执行。</summary>
    private static void Broadcast(JObject msg)
    {
        if (msg["gs"] != null)
        {
            GunRevisions.TryGetValue(msg.Value<ushort>("gs"), out var revision);
            msg["gunRevision"] = revision;
        }
        if (WeaponExecution.IsAvailable)
        {
            TogetherMpTransport.Broadcast(msg);
            return;
        }

        try
        {
            if (MultiplayerApi.Broadcast(Channel, msg, includeHost: false)) return;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponMpSync] Broadcast failed: {ex.Message}");
        }


    }

    // === 建筑定位辅助（两端世界种子一致，位置可定位） ===

    private static void BackgroundifyDoorAt(Vector2 pos)
    {
        var door = FindBuildingAt(pos, WeaponCacheBunker.WeaponCacheDoorId);
        if (door != null)
        {
            door.Backgroundify();
            Plugin.Log.LogInfo("[WeaponMpSync] Door backgroundified.");
        }
    }

    /// <summary>
    /// 销毁指定位置的武器箱。
    /// 箱子有三种 ID（小箱 / 大箱 / 可选箱）：旧实现只按小箱 ID 查找，
    /// 于是客户端上报的大箱/可选箱在服务器上永远找不到 → 服务器不销毁、不掉落。
    /// 现在优先用客户端告知的 ID，其次逐个尝试三种 ID；FindBuildingAt 内部只匹配同 ID 建筑，不会误删别的建筑。
    /// </summary>
    private static void DestroyBoxAt(Vector2 pos, string? preferredId = null)
    {
        var tried = new List<string>(4);
        if (!string.IsNullOrEmpty(preferredId)) tried.Add(preferredId!);
        foreach (var id in new[]
                 {
                     WeaponCacheBunker.WeaponCacheBoxId,
                     WeaponCacheBunker.WeaponCacheBoxLargeId,
                     WeaponCacheBunker.WeaponCacheBoxOptionalId,
                 })
        {
            if (!tried.Contains(id)) tried.Add(id);
        }

        foreach (var id in tried)
        {
            var box = FindBuildingAt(pos, id);
            if (box == null) continue;
            box.health = 0f; // 触发原版销毁逻辑（主机端 OnDestroy 掉落，客户端跳过）
            Plugin.Log.LogInfo($"[WeaponMpSync] Box '{id}' destroyed at {pos}.");
            return;
        }
        Plugin.Log.LogWarning($"[WeaponMpSync] DestroyBoxAt: no weapon box found near {pos} (tried {string.Join("/", tried)}).");
    }

    private static BuildingEntity FindBuildingAt(Vector2 pos, string buildingId)
    {
        var hits = Physics2D.OverlapCircleAll(pos, 1.5f);
        foreach (var hit in hits)
        {
            if (hit == null) continue;
            if (!hit.TryGetComponent<BuildingEntity>(out var building)) continue;
            if (building.id != buildingId) continue;
            if ((Vector2)building.transform.position != pos) continue; // 精确位置匹配
            return building;
        }
        // 精确匹配失败时退回最近匹配
        BuildingEntity closest = null;
        var closestDist = float.MaxValue;
        foreach (var hit in hits)
        {
            if (hit == null) continue;
            if (!hit.TryGetComponent<BuildingEntity>(out var building)) continue;
            if (building.id != buildingId) continue;
            var dist = Vector2.Distance(building.transform.position, pos);
            if (dist < closestDist) { closestDist = dist; closest = building; }
        }
        return closest;
    }
}
