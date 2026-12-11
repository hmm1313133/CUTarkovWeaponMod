# 注册时机审计：把 CUCoreLib 官方注册提前到 Awake、同时保留游戏原版字典注入

> **只读静态分析**，不改任何生产代码。
> 目标仓库：`E:\CUTarkovMedicalMod`（医疗 mod v0.5.0）与 `E:\CUTarkovMedicalMod\CUTarkovWeaponMod`
> （武器 mod，分支 `refactor/v2.1.0-cucorelib1.1`，HEAD `e179381`）。
> 证据来源：`.devtools/api/CUCoreLib.api.txt`（CUCoreLib 1.1.0.0）、
> `.devtools/decompiled/CUCoreLib/`、`.devtools/decompiled/Assembly-CSharp/`（游戏 v1.0.2）、
> 两个 mod 的源码、`docs/REFACTOR_PLAN.md` §3.6、`Release/CHANGELOG_v0.5.0.md`。
>
> **路径约定**：`CUCoreLib/...` = `.devtools/decompiled/CUCoreLib/...`；
> `Assembly-CSharp/...` = `.devtools/decompiled/Assembly-CSharp/...`；
> `医疗/...` = `CUTarkovMedicalMod/...`；`武器/...` = `CUTarkovWeaponMod/...`；
> 其余为仓库根相对路径。所有行号均为本次读取到的反编译/源码行号。
>
> **与并行工作的边界**：本报告**不触碰**
> `武器/Integration/WeaponCUCoreLibMode.cs` 的图标部分与 `武器/Core/WeaponItemSpec.cs`
> （另一个子代理正在改）；主代理下一阶段按本报告结论动刀。

---

## 0. 结论速览

| 项 | 结论 |
|---|---|
| 推荐 | **方案 1（收敛版）**：Awake 一次性走官方 `ItemRegistry.Register`（对齐医疗 v0.5.0），**删除** `WeaponItemRegistryPatch.Postfix` 里 208 次 `EnsureRegisteredInItemTable()`，由 CUCoreLib 自己的 `SetupItems` Postfix 统一注入 `Item.GlobalItems` |
| 最大风险 | `OnItemsSetup` 当前**完全依赖** `Item.GlobalItems` 里由 `EnsureRegisteredInItemTable` 写出的普通 `ItemInfo` 作为数据源（`ContainsKey` 守卫 + 反射拷贝字段 + `category` + `fullName` 直写）；Awake 时 `Item.GlobalItems == null`，这套数据链整体失效，必须改为从 `Core/WeaponItemSpec.cs` 的 219 条 spec 驱动 |
| 必须实机确认 | ①日志里 `Bulk injected N items` 的 N 是否覆盖 219；②`No item icon was found` 是否归零；③读档后枪械 `GunScript`/弹匣状态是否完整；④联机双端（客户端是否跑 `WorldGeneration.Awake`） |
| 静态可确证 | API 签名/重载、owner 语义、`SetTags()` 自动调用、`SetupItems` 内部顺序、`GlobalItems` 每次重建、CUCoreLib 注入 Postfix 的存在与位置、`GetOrCreateTemplate` 对 `RegisteredItems` 的依赖、`AssertNotActive` 的调用点集合 |
| 推测（需日志） | `No item icon was found ×219` 的**精确触发时刻**、两个 `SetupItems` Postfix 的实际执行先后、`ContentReload` 会话与 Awake 是否重叠、联机客户端时序、`LocaleRegistry.Get` 是否覆盖 `I18n.Tr` 名称 |

---

## 1. 必须核对的事实（逐条）

### 1.1 `ItemRegistry` 的签名、owner、`SetTags()`

**API 签名（`CUCoreLib.api.txt:562-616`）** —— `ItemRegistry` 是 `public static` 类，4 个 `Register` 重载：

| # | 签名 | 源码 |
|---|---|---|
| 1 | `void Register(string id, ItemInfo info, Sprite icon, int spawnFrequency = 1)` | `CUCoreLib/CUCoreLib.Registries/ItemRegistry.cs:197-215` |
| 2 | `void Register(string id, ItemInfo info, Sprite icon, float spawnFrequency)` | 同上 `:217-235` |
| 3 | `void Register(string id, CustomItemInfo info, Sprite icon = null)` | 同上 `:295-302` |
| 4 | `void Register(string id, CustomItemInfo info)` | 同上 `:304-397`（核心实现） |

- **重载 2** 正是问题里点名的 `Register(string, ItemInfo, Sprite, float)`：它把
  `info.FractionalSpawnFrequency = DropPoolRegistry.ValidateSpawnFrequency(id, spawnFrequency)`，
  `SpawnFrequency = (int)Math.Floor(...)`，再转调重载 4（`:229-233`）。
  武器 mod 的 `武器/Framework/LootTuning.cs:278-325` 的 `FindRegisterWithFloat()` 用反射找到的
  就是这个重载（`LootTuning.cs:278` 注释、`:288-302` 遍历 `GetMethods`），
  `TryRegisterWithFrequency()` 在 `:316` 反射调用它。
- **重载 3** 即 `Register(string, CustomItemInfo, Sprite)`：`icon != null` 时赋 `info.Icon`，
  然后转调重载 4（`:295-302`）。注意 `api.txt:581` 记的是 3 参版本，源码有默认值 `= null`。

**`BeginOwnerRegistration`（`ItemRegistry.cs:399-402`，`api.txt:583`）**：
```csharp
public static IDisposable BeginOwnerRegistration(string ownerId)
    => ItemOwners.BeginScope(ownerId);
```
- 返回 **`IDisposable`**（不是 void、不是 bool）。实现在
  `CUCoreLib/CUCoreLib.Registries.Infrastructure/RegistrationOwnershipIndex.cs:49-52` →
  `OwnerScope : IDisposable`（`:8-31`）。`Dispose()` 把 `index.activeOwnerId` 恢复为
  `previousOwnerId`（`:23-30`），且有 `disposed` 幂等标志。
- **是否必须成对 `Dispose`**：**技术上是可选、工程上是必需**。
  `Register` 自身在 `:374-377` 会
  `ItemOwners.Assign(id, ContentReloadSession.ResolveAmbientOwnerId())`，
  `ResolveAmbientOwnerId()`（`CUCoreLib/CUCoreLib.ContentReload/ContentReloadSession.cs:64-110`）
  会沿堆栈找调用方程序集 → `Chainloader.PluginInfos` → GUID，所以**不用 scope 注册也能成功**。
  但 `Assign`（`RegistrationOwnershipIndex.cs:54-76`）优先取 `activeOwnerId ?? ambientOwnerId`；
  不 `Dispose` 会让 `activeOwnerId` 永久停留在武器 mod 的 GUID，污染之后所有 mod 的注册归属，
  并破坏 `ClearOwnerEntries` / `RestoreOwnerEntries`（`ItemRegistry.cs:429-472`）的热重载语义。
  医疗 v0.5.0 的做法是 `using (ItemRegistry.BeginOwnerRegistration(Plugin.ModGuid))`
  （`医疗/Core/MedicalRegistrar.cs:41-44`，`医疗/Plugin.cs:47` 在 Awake 调用 `RegisterAll`）。
  CUCoreLib 自己重放内容时也是 `Begin` + `BeginOwnerRegistration` 成套 `using`
  （`CUCoreLib/CUCoreLib.ContentReload/ContentReplayExecutor.cs:93-98`）。

**`Register` 内部会 `Assign` owner 吗？会。**
`ItemRegistry.cs:304-397` 的完整顺序：

1. `info.ID = id`；`tags ??= ""`（`:320-325`）；`NormalizeIcon(info)`（`:326`，无效图标换
   `MissingItem` 占位图）；**`WarnedMissingIconIds.Remove(item)` / `WarnedMissingCustomIconIds.Remove(item)`**
   （`:328-329`）—— 即每次注册都会**清零该 id 的「图标缺失」去重标志**，这解释了为什么
   `No item icon was found` 会在多次 `Register` 之间反复出现。
2. `ApplyMedicalActions`（`:334-337`，`Gun/Bandage/Syringe/Tool` 会覆写 `useAction`、
   自动加 `gun` tag、置 `autoAttack/usable`）、`ApplyDefaultOverrides`
   （`:338-341` → `:1503-1578`，其中 `ApplyWearableDefaults` 在 `wearable && useAction==null`
   时会写入 `body.WearWearable` 的 `useAction`）、`LocaleRegistry.RegisterCraftingQualities`、
   `ValidateLiquidReferences`。
3. **`fullName` → `LocaleRegistry.Get("item", id, info.fullName)`；`description` →
   `LocaleRegistry.Get("item", id+"dsc", info.description)`**（`:350-363`）。
   → 武器 mod 现在在 `OnItemsSetup` 里直接写的 `I18n.Tr` 名称会被这一步再解析一次（见 §3 第 5 条）。
4. `WarnMissingCustomIcon`（`:364-367`）。
5. `replacingExisting = RegisteredItems.ContainsKey(id)`；`RegisteredItems[id] = info`（`:368-369`）；
   若 `replacingExisting` → **`CustomInstantiate.ClearTemplateCache(id)`**（`:370-373`）。
6. **`ItemOwners.Assign(id, ContentReloadSession.ResolveAmbientOwnerId())`**（`:374-377`）—— 是。
7. `DropPoolRegistry.RegisterItem(id, info)`（`:378-381`）。
8. **`if (Item.GlobalItems != null) InjectSingleItem(id, info, replacingExisting)`**（`:382-388`）
   —— 全新进程 Awake 时 `Item.GlobalItems == null`（见 §1.2），这一步被跳过。
9. `if (ItemLootPool.pool != null) ItemLootPoolPatch.EnsureItemInLootPool(...)`（`:389-395`）。
10. `MultiplayerSyncRegistry.QueueHostSnapshotBroadcast()`（`:396`）。
11. **以上 2/3/4/6/7/8/9/10 全部包在 `TryRun(Action)` 里**（`:1353-1362`），
    `TryRun` 是空 `catch {}` —— **注册期异常完全静默**，这是静态审计无法替代实机日志的重要原因。

**`InjectSingleItem` 会自动调 `info.SetTags()` 吗？会。**
`ItemRegistry.cs:1257-1321`：
- 守卫 `if (... || (Item.GlobalItems.ContainsKey(id) && !replaceExisting)) return;`（`:1259`）
  —— **若该 id 已在 `GlobalItems` 且非 replace，注入直接跳过**（这是「双轨」冲突的核心，见 §3 第 15 条）。
- `info.ID = id`；`tags ??= ""`；`NormalizeIcon`；
  **`TryRun((Action)((ItemInfo)info).SetTags)`（`:1266`）** —— 是，每次注入都自动 `SetTags()`。
- `fullName`/`description` 再走一次 `LocaleRegistry.Get`（`:1267-1280`）、
  `decayMinutes > 0` 时重算 `rotSpeed`（`:1281-1284`）、
  `ExtensionData.Set<ItemInfo, CustomItemInfo>`（`:1285-1288`）、
  **`Item.GlobalItems[id] = info`（`:1289`）**、`AssetLoader.CacheSprite`（`:1290-1316`）、
  `WarnMissingCustomIcon`（`:1317-1320`）。

> 附带静态结论：`ItemRegistry.ToCustomItemInfo(ItemInfo)`（`:1331-1351`）用反射拷贝公共实例字段；
> `武器/Integration/WeaponCUCoreLibMode.cs:859-869` 的 `GetPublicInstanceFields` 是它的逐行镜像。
> 即 **Awake 官方注册后不再需要武器 mod 自己反射拷贝字段**。

### 1.2 `Item.SetupItems` 在游戏 v1.0.2 的执行顺序

`Assembly-CSharp/Item.cs`：

| 行 | 动作 |
|---|---|
| `:17` | `public static Dictionary<string, ItemInfo> GlobalItems;` —— **无初始化器，Awake 时为 null** |
| `:251` | `public static void SetupItems()` 开始 |
| **`:253`** | **`GlobalItems = new Dictionary<string, ItemInfo>();`** —— **每次调用都重建/清空原版字典** |
| `:254-7641` | 逐条 `GlobalItems.Add("bandage", new ItemInfo{...})` …（约 200 个原版物品） |
| `:7642-7651` | `foreach (var globalItem in GlobalItems)`：`fullName = Locale.GetItem(key)`、`description = Locale.GetItem(key+"dsc")`、**`globalItem.Value.SetTags()`（`:7646`）**、`decayMinutes>0 → rotSpeed`（`:7647-7650`） |
| **`:7652`** | **`ItemLootPool.InitializePool();`** |
| `:7653` | 方法结束 |

**Harmony Prefix/Postfix 顺序（静态可确证的存在与类型）**：

- CUCoreLib：`CUCoreLib/CUCoreLib.Patches/ItemRegistryPatches.cs:85-108`
  `[HarmonyPatch("SetupItems")] [HarmonyPostfix] InjectItems()` →
  `if (Item.GlobalItems == null) return;`（`:89-92`）→
  `ItemRegistry.ApplyVanillaItemEdits()`（`:93`）→ **`ItemLootPool.InitializePool()` 再调一次**（`:94`）→
  遍历 `ItemRegistry.RegisteredItems.ToArray()` 逐个 `ItemRegistry.InjectSingleItem(key, value)`（`:95-106`）→
  日志 `Bulk injected {N} items.`（`:107`）。
  **CUCoreLib 没有任何 `SetupItems` 的 Prefix**（全库搜索 `SetupItems` 仅命中此 Postfix 与
  `CUCoreLib/CUCoreLib.Patches/KrokMpCompatibilityPatches.cs:25,85,87,137` 里对
  `Together.Item_SetupItems_Listener` 的方法解析）。
- 另有 `CUCoreLib/CUCoreLib.Patches/ItemLootPoolPatch.cs:15-52`：`[HarmonyPatch(typeof(ItemLootPool),"InitializePool")] [HarmonyPostfix]`
  → `DropPoolRegistry.Rebuild()` + 遍历 `ItemRegistry.RegisteredItems` 注入池
  → 日志 `LootPool injected {num} custom items.`。
- 武器 mod：`武器/Framework/WeaponItemRegistration.cs:659-663`
  `[HarmonyPatch(typeof(Item), nameof(Item.SetupItems))] [HarmonyPostfix] WeaponItemRegistryPatch.Postfix()`
  → **208 次** `XxxItemSystem.EnsureRegisteredInItemTable()`（`:665-875`，实测计数 = 208）
  → `Plugin.IntegrationMode?.OnItemsSetup()`（`:881`，包 try/catch，`:876-886`）。
  而 `OnItemsSetup()` 遍历的是 **219** 个 id
  （`武器/Integration/WeaponCUCoreLibMode.cs:105,117` 用 `WeaponItemRegistration.WeaponItemIds`；
  `武器/docs/ITEM_SPEC_AUDIT.md:14` 记录 id 总数 = 219）。
- 两个 Postfix 的**实际先后**静态不可判定（Harmony 默认按 patch 安装顺序 + priority，
  两者都无 `[HarmonyPriority]`；CUCoreLib 由 `[BepInDependency]` 先加载、先安装）。
  这一点必须实机日志确认（见 §6）。

**调用点（关键时序，`Assembly-CSharp/WorldGeneration.cs`）**：
- `WorldGeneration.Awake()`（`:277-302`）：**`:292 Item.SetupItems();`** → **`:293 Recipes.SetUpRecipes();`**
- `WorldGeneration.Start()`（`:390-...`）：**`:404 SaveSystem.TryLoadGame();`**
→ 即：`SetupItems`（含两个 Postfix）→ `SetUpRecipes` →（下一帧/后续）`TryLoadGame`。

**`GlobalItems` 何时初始化/清空**：**只在 `Item.cs:253`，即 `SetupItems` 第一行**。
因此「Awake 里直接写 `Item.GlobalItems`」在下一次 `SetupItems` 时会被整表丢弃；
而 CUCoreLib 的 `InjectItems` Postfix 是**每次 `SetupItems` 都会重放**的官方补偿点
（医疗 CHANGELOG `Release/CHANGELOG_v0.5.0.md:195` 的 `Bulk injected 42 items` 就是它）。

### 1.3 `ContentReloadSession.AssertNotActive` 在 Awake 是否可能 active

`CUCoreLib/CUCoreLib.ContentReload/ContentReloadSession.cs`：
- `:49-50` `[ThreadStatic] private static SessionState current;`；`:55` `IsActive => current != null`。
- `:121-135` `Begin(...)` 是唯一设置 `current` 的入口，返回 `Scope`（`:30-47`），`Dispose` 恢复。
- **全库唯一 `Begin` 调用者**：`CUCoreLib/CUCoreLib.ContentReload/ContentReplayExecutor.cs:93`
  （`CaptureExistingContent` / `ClearExistingContent` 之后，显式内容热重放路径）。
- `:149-159` `AssertNotActive(apiName)`：`current != null` 且 `CurrentMode != 0`（Strict）时抛
  `InvalidOperationException`；Flexible 时仅 `WarnBlocked`。

**`AssertNotActive` 的调用点集合（全库搜索）**：
`MultiplayerApi.cs:633,639,693,729,799,933`、`MultiplayerSyncRegistry.cs:137,270`、
`ConsoleCommandRegistry.cs:16,34`、`LiquidTileRegistry.cs:121`、`ModOptionsRegistry.cs:29`、
`MoodleRegistry.cs:91,108`、`SaveRegistry.cs:83`、`StructureRegistry.cs:650`、`TileRegistry.cs:60,85`。
**`ItemRegistry.Register` / `LiquidRegistry.Register` / `RecipeRegistry.Register` /
`LocaleRegistry.Register` 都不在其中**（`ItemRegistry.cs:304-397` 全文无该调用）。

**为什么医疗 v0.5.0 的 `MedicalRegistrar.RegisterAll` 在 Awake 直接注册是安全的**：
1. 正常启动的 BepInEx `Plugin.Awake`（`医疗/Plugin.cs:31,47`）时没有 `ContentReplayExecutor`
   在跑 → `current == null` → 即便某个 API 调了 `AssertNotActive` 也不会抛。
2. 更强的理由：**CUCoreLib 明确把「物品/液体/配方/本地化注册」设计为在严格重载会话里被允许**——
   `ContentReplayExecutor.cs:93-98` 自己在 `using (ContentReloadSession.Begin(...))` 里
   `using (ItemRegistry.BeginOwnerRegistration(...))` 重放注册；`ContentReloadSession.cs:200-208`
   的报错文案也写明 *"Only item, liquid, recipe, locale/text, and basic building registration are supported."*。
3. 反之 `SaveRegistry.RegisterProvider`（`SaveRegistry.cs:80-83`）**会** `AssertNotActive`，
   这正是 `武器/Integration/WeaponCUCoreLibMode.cs:48-62` 把
   `SaveRegistry.RegisterItemProvider("cutarkovweapon.runtime", ...)` 单独 try/catch 的原因
   （该调用本来就在 `Plugin.Awake` → `IntegrationMode.Initialize`，`武器/Plugin.cs:106-110`）。

→ **把 `ItemRegistry.Register` 提前到 Awake 在 ContentReload 维度是安全的**；
需要 `AssertNotActive` 隔离的只有 Save/MP/控制台/ModOptions/Moodle/Tile 类注册，武器 mod 已隔离。
（"严格热重载会话是否与某次 Awake 重叠"属运行时推测，见 §6。）

### 1.4 `CustomInstantiate.GetOrCreateTemplate` / `ResolvePrefab` 模板注入前提

`CUCoreLib/CUCoreLib.Helpers/CustomInstantiate.cs`：
- `:45` `static Dictionary<string, GameObject> _templateCache`。
- `:49-56` `ClearTemplateCache(id)` —— 被 `ItemRegistry.Register` 在 `replacingExisting` 时调用
  （`ItemRegistry.cs:372`）。**这是武器 mod 坚持「先 Register、后注入模板」的原因**
  （`武器/Integration/WeaponCUCoreLibMode.cs:152-157, 778-782` 的注释与代码完全一致）。
- `ResolvePrefab(id)`（`:98-116`）：`ResourceCache.TryInitialize()` → `BuildingEntityRegistry` →
  `ResourceCache.AllPrefabs` → `Resources.Load<GameObject>(id)` → 否则 `GetOrCreateTemplate(id)`。
- **`GetOrCreateTemplate(id)`（`:163-185`）**：
  `_templateCache` 命中直接返回（`:170-173`）；
  **`if (!ItemRegistry.RegisteredItems.TryGetValue(id, out var value2)) return null;`（`:174-177`）**
  → `CreateTemplate(id, value2)` → 写入 `_templateCache[id]`（`:178-184`）。
- `CreateTemplate`（`:187-239`）：`ChooseTemplateId(info)` → `Resources.Load<GameObject>(text)` →
  `Instantiate` → `SetActive(false)` → `DontDestroyOnLoad` → 按 `info` 挂
  `Container`/`Wearable`/`GunScript`/`WaterContainerItem`/`SpriteRenderer`（用 `ItemRegistry.GetIcon(info)`）。
- **`ChooseTemplateId(CustomItemInfo)`（`:535-566`）**：
  `Gun != null → "pistol"`；`Container != null → "smallpack"`；`Battery != null → "flashlight"`；
  `Light != null → "bandage"`；`capacity>0 || defaultContents.Count>0 → "waterbottle"`；
  `category=="water"/"liquid" → "waterbottle"`；否则 `"bandage"`。

**回答两个前提问题（静态可确证）**：
1. **是否必须等 `Item.SetupItems` 完成？不需要。**
   整条链只读 `ItemRegistry.RegisteredItems` + `Resources.Load`（Unity Resources 在 Awake 可用），
   **不读 `Item.GlobalItems`**。只要 **先 `Register`、后 `GetOrCreateTemplate`** 即可。
   → 把官方注册提前到 Awake **反而更早满足**模板前提。
2. **`CustomItemInfo.TemplateItemId` 是否足够？本反编译版本里根本不存在这个字段。**
   `CUCoreLib/CUCoreLib.Data/CustomItemInfo.cs:9-72` 的字段列表（`Bandage/Battery/Container/
   CustomData/Icon/ID/DropPool/SpawnFrequency/SpriteScale/Syringe/Tool/Gun/...`）中
   **没有 `TemplateItemId`**（全库搜索 `TemplateItemId` 零命中），`ChooseTemplateId` 也不读它。
   → 医疗 `Release/CHANGELOG_v0.5.0.md:21` 的「官方 `CustomItemInfo.TemplateItemId` 已够用」
   与本仓 `.devtools` 的 CUCoreLib 1.1 反编译**不一致**（可能指更新版本或措辞宽松）。
   在本 1.1 上，武器 mod 仍需要 `武器/Framework/WeaponTemplateFactory.cs:10-76` 的
   **Prefix**（`TargetMethods()` 同时挂 `GetOrCreateTemplate` 与 `ResolvePrefab`，`:16-20`），
   它用 `ConsoleSpawnPatch.CustomItemPrefabs`（`武器/Framework/WeaponItemRegistration.cs:57-61`
   在 Awake 的 `Register()` 里填充）+ `VanillaPrefabFallback.Load`（`Resources`）+
   `WeaponItemRegistration.ConfigureWeaponItem` 造 rifle/pistol/shotgun 模板，
   **不依赖 `RegisteredItems`、不依赖 `Item.GlobalItems`、不依赖 `SetupItems`**。
   唯一间接依赖：`武器/Framework/WeaponItemRegistration.cs:198-207` 的
   `Item.GlobalItems.TryGetValue("rifle", ...)`（有 `&&` 短路保护，取不到只是跳过
   `useAction` 拷贝，不致命）。
   → **模板注入可以随注册一起搬到 Awake**，但必须保持「Register 之后」，
   且 `WeaponTemplateFactory.Invalidate()`（`WeaponCUCoreLibMode.cs:89`）要在重注册前调用。

### 1.5 `WeaponItemSaveProvider` 的读档恢复链与注册时机的关系

- 武器 mod 注释 `武器/Integration/WeaponCUCoreLibMode.cs:30-36` 提到
  「`SaveCoordinator.ApplyPendingRestore` → `WeaponItemSaveProvider.Restore`」。
  **CUCoreLib 1.1 里没有 `ApplyPendingRestore` 这个方法**（`api.txt:221-251` 与
  `CUCoreLib/CUCoreLib.Saving/SaveCoordinator.cs` 全文均无）。真实入口是：
  - `SaveCoordinator.PrepareRestoreFromSaveFile()`（`SaveCoordinator.cs:71`，`api.txt:228`）
  - `SaveCoordinator.ApplyRestore(LoadState state)`（`:105-138`，`api.txt:229`），
    末尾 `saveRestoreContext.ExecuteDeferred()`（`:132`）。
  - 由 `CUCoreLib/CUCoreLib.Patches/SaveSystemPatches.cs:20-32` 挂到
    `SaveSystem.TryLoadGame` 的 **Prefix（`:22-25`）/ Postfix（`:27-32`）**，
    并带 `[HarmonyAfter("CasualtiesMP")]`（`:10`）。
  - 同一目标还有 `CUCoreLib/CUCoreLib.Patches/SaveSystemCustomItemLoadPatch.cs` 的
    **Transpiler**（`:182-188, :109-119`）：把 `TryLoadGame` 里的 `Resources.Load` 改成
    `CustomItemSerializationHelpers.LoadSavedItemResource`（`:184`）、
    `Object.Instantiate` 改成 `InstantiateSavedItem`（`:188`）。
    `CUCoreLib/CUCoreLib.Patches/CustomItemSerializationHelpers.cs:13-15`
    → `CustomInstantiate.ResolveSavedResource(id)` →（`CustomInstantiate.cs:118-125`）
    `Resources.Load(id)` 失败时 **`GetOrCreateTemplate(id)`**。
- `武器/Integration/WeaponItemSaveProvider.cs:98-307` `Restore(...)`：
  `IsWeaponItem(item.id)`（`:101`，查 `Core/WeaponItems`，**不读 GlobalItems**）→
  反射调 `ConsoleSpawnPatch.ConfigureCustomItem`（`:120-126`）重配 `GunScript` →
  恢复 condition / `AmmoScript.rounds` / `gun.feedType/magCapacity/hasMag/roundsInMag` /
  `GunAttachmentHolder` / 配件 / 电量（`:133-306`）。
  → 它要求**恢复出来的 `Item` 实例上已经挂着 `GunScript`/`AmmoScript`**，
  这来自模板克隆（`WeaponTemplateFactory`）+ `ConfigureCustomItem`，与注册时机无关。
- **时序结论（静态可确证）**：`SaveSystem.TryLoadGame()` 在
  `Assembly-CSharp/WorldGeneration.cs:404`（`WorldGeneration.Start()`），
  而 `Item.SetupItems()` 在 `WorldGeneration.cs:292`（`WorldGeneration.Awake()`）。
  → **读档恢复发生在 `SetupItems` 之后**。当前 Postfix 注册时机对读档「够用但不宽裕」；
  提前到 Awake 只会更早满足 `GetOrCreateTemplate` 的 `RegisteredItems` 前提。
  风险点是**联机客户端 / 主菜单阶段**：若某端不跑 `WorldGeneration.Awake`
  （例如客户端接收 `Client receiver: SetBlock`），
  或网络快照在 world gen 之前应用，则 219 个 id 尚未进 `RegisteredItems`，
  `GetOrCreateTemplate` 会返回 null —— 但武器 mod 的 `WeaponTemplateFactory` Prefix
  会先短路返回自建模板，遮住了这条路径（`CUCoreLib` 的 `ItemStatsPatch` /
  `InvButton.UpdateGraphic` 图标路径仍需要 `RegisteredItems`）。

---

## 2. 调用链图（时序 + 依赖）

```
【BepInEx 插件加载，主菜单阶段】
医疗 Plugin.Awake  (医疗/Plugin.cs:31,47)
  └─ MedicalRegistrar.RegisterAll()  (医疗/Core/MedicalRegistrar.cs:34-113)
       using ItemRegistry.BeginOwnerRegistration(ModGuid)  (:41-44)
       └─ ItemRegistry.Register(id, info, icon, float freq)  ×42   (:84)
            └─ RegisteredItems[id] = info  (ItemRegistry.cs:369)
               ItemOwners.Assign(...)  (:374-377)
               [Item.GlobalItems == null] → 跳过 InjectSingleItem  (:382-388)  ★安全
武器 Plugin.Awake  (武器/Plugin.cs:52-135)
  ├─ WeaponItemRegistration.Register()  (:93)  → 只填 CustomItemPrefabs / ExternalItemConfigurer
  ├─ PatchAllIsolated(harmony)          (:99)  → 装 WeaponItemRegistryPatch / WeaponTemplateFactory / ...
  └─ WeaponCUCoreLibMode.Initialize()    (:106-110)
       └─ SaveRegistry.RegisterItemProvider(...)  (WeaponCUCoreLibMode.cs:55)
            └─ ContentReloadSession.AssertNotActive  (SaveRegistry.cs:83)  ★已 try/catch
  ★现状：这里【没有】任何 ItemRegistry.Register —— 219 个 id 此时不在 RegisteredItems

【进入世界 / 场景加载】
WorldGeneration.Awake()  (Assembly-CSharp/WorldGeneration.cs:277-302)
  ├─ :292  Item.SetupItems()
  │    ├─ Item.cs:253  GlobalItems = new Dictionary()      ← 每次重建/清空
  │    ├─ Item.cs:254-7641  ~200 条原版 GlobalItems.Add
  │    ├─ Item.cs:7642-7651  fullName/description/SetTags()/rotSpeed
  │    ├─ Item.cs:7652  ItemLootPool.InitializePool()
  │    │    └─ CUCoreLib ItemLootPoolPatch.InjectLoot (Postfix, ItemLootPoolPatch.cs:15-52)
  │    │         └─ 遍历 RegisteredItems → LootPool injected N custom items
  │    │
  │    ╔══ Postfix 区（两者先后静态不可判定，均默认 priority）═══════════════════╗
  │    ║ (A) CUCoreLib ItemRegistryPatches.InjectItems  (ItemRegistryPatches.cs:85-108) ║
  │    ║     ApplyVanillaItemEdits() (:93) → InitializePool() 再调 (:94)            ║
  │    ║     → foreach RegisteredItems: InjectSingleItem(id, info)  (:95-106)        ║
  │    ║     → 日志 "Bulk injected N items."  (:107)                                 ║
  │    ║     ★ 此刻 RegisteredItems 只有医疗 42 项（武器 219 项尚未注册）          ║
  │    ║                                                                            ║
  │    ║ (B) 武器 WeaponItemRegistryPatch.Postfix  (WeaponItemRegistration.cs:659-887) ║
  │    ║     → 208× EnsureRegisteredInItemTable()  (:665-875)                       ║
  │    ║        └─ 例 AKMItemSystem.cs:124-147:                                    ║
  │    ║           Item.GlobalItems.TryGetValue(BaseGameItemId) → CloneItemInfo     ║
  │    ║           → clone.SetTags()  (:172) → Item.GlobalItems[ItemKey] = clone    ║
  │    ║     → Plugin.IntegrationMode?.OnItemsSetup()  (:881)                       ║
  │    ║        (武器/Integration/WeaponCUCoreLibMode.cs:85-853)                    ║
  │    ║         :87   if (Item.GlobalItems == null) return        ★依赖 GlobalItems ║
  │    ║         :89   WeaponTemplateFactory.Invalidate()                          ║
  │    ║         :105-115  lootWeights ← Item.GlobalItems[id].category  ★依赖      ║
  │    ║         :117  foreach 219 ids                                             ║
  │    ║         :121  if (!Item.GlobalItems.ContainsKey(itemId)) continue  ★守卫  ║
  │    ║         :122-131 plainInfo = GlobalItems[itemId] → 反射字段拷贝成 CustomItemInfo ★数据源
  │    ║         :139-150 解析图标（TryLoadIcon / base prefab sprite 兜底）         ║
  │    ║         :760-762  category/frequency ← LootTuning                         ║
  │    ║         :766  LootTuning.TryRegisterWithFrequency(...)                    ║
  │    ║              └─ 反射 ItemRegistry.Register(string,ItemInfo,Sprite,float)  ║
  │    ║                 → Register(string, CustomItemInfo)  (ItemRegistry.cs:304) ║
  │    ║                    → RegisteredItems[id] = info  ★219 项此刻才进表        ║
  │    ║                    → ItemOwners.Assign(...)                              ║
  │    ║                    → [GlobalItems != null] InjectSingleItem(id,info,false)║
  │    ║                       ★守卫 ItemRegistry.cs:1259：GlobalItems 已有该 id    ║
  │    ║                         → 直接 return，GlobalItems 里仍是普通 ItemInfo     ║
  │    ║         :775  兜底 ItemRegistry.Register(id, customInfo, registerIcon)    ║
  │    ║         :781  CustomInstantiate.GetOrCreateTemplate(itemId)               ║
  │    ║              └─ 被 WeaponTemplateFactory.Prefix 短路（WeaponTemplateFactory.cs:29-75）
  │    ║                 → 自建 rifle/pistol 模板（不读 RegisteredItems）           ║
  │    ║         :786  ItemI18nRegistry.CaptureItemInfo(id, customInfo)            ║
  │    ║         :790-801 I18n.Tr 直写 plainInfo/customInfo 的 fullName/description║
  │    ║         :847  WeaponCacheBunker.Register()  （Plugin.Awake 里也调过一次）  ║
  │    ╚════════════════════════════════════════════════════════════════════════╝
  │
  ├─ :293  Recipes.SetUpRecipes()
  │    ├─ 武器 RecipePatch.Postfix  (武器/Framework/RecipePatch.cs:33-37) → 追加配方
  │    ├─ CUCoreLib RecipeRegistryPatches.InjectRecipes (Postfix, :35-41)
  │    │    → LiquidRegistry.InjectRegisteredLiquids / RecipeRegistry.InjectRegisteredRecipes
  │    └─ 之后任意时刻 PlayerCamera.RefreshRecipeList() (PlayerCamera.cs:661-719)
  │         → :703 Recipe.resultSprite getter (Assembly-CSharp/Recipe.cs:22-32)
  │              → CUCoreLib FixRecipeIcon【Prefix】(RecipeRegistryPatches.cs:43-82)
  │                   → :71 AssetLoader.GetCachedSprite(id)
  │                   → :74 ItemRegistry.TryGetIcon(id, out sprite)
  │                        (ItemRegistry.cs:1120-1180)
  │                        ├─ :1128 RegisteredItems.TryGetValue(id) → 命中即返回图标
  │                        ├─ :1141 AssetLoader.GetCachedSprite
  │                        ├─ :1146 BuildingEntityRegistry
  │                        ├─ :1153 CustomInstantiate.GetOrCreateTemplate(id)
  │                        │         └─ :174-177 不在 RegisteredItems → return null
  │                        ├─ :1162 Resources.Load<GameObject>(id)
  │                        └─ :1171-1178 "No item icon was found for '...'."
  │                             （WarnedMissingIconIds 去重；但 Register 会在 :328 Remove）
  │              → 武器 RecipeSpritePatch【Prefix】(武器/Framework/RecipeSpritePatch.cs:20,152-198)
  │                   对自定义弹药/弹匣/护甲直接返回自定义 Sprite
  │
  └─ (WorldGeneration.Start, 稍后) :404 SaveSystem.TryLoadGame()
       ├─ SaveSystemPatches Prefix → SaveCoordinator.PrepareRestoreFromSaveFile()
       ├─ SaveSystemCustomItemLoadPatch Transpiler → CustomItemSerializationHelpers
       │       .LoadSavedItemResource → CustomInstantiate.ResolveSavedResource → GetOrCreateTemplate
       ├─ SaveSystemPatches Postfix → SaveCoordinator.ApplyRestore(state)
       │       → ApplyItemProviders → WeaponItemSaveProvider.Restore
       │           → ConsoleSpawnPatch.ConfigureCustomItem → 恢复 ammo/mag/配件
       └─ Finalizer 吞异常

【依赖要点】
  D1  219 id 进入 RegisteredItems 的【唯一时点】= OnItemsSetup（SetupItems Postfix 内）
  D2  任何在 D1 之前发生的 TryGetIcon(id) → 走 :1176 警告路径（×219 的结构性根因）
  D3  OnItemsSetup 的【数据源】= 同 Postfix 里 208 次 EnsureRegisteredInItemTable 写入的普通 ItemInfo
  D4  EnsureRegisteredInItemTable 自身需要 SetupItems 已完成（克隆原版 BaseGameItemId）
  D5  GlobalItems 在 :253 每次重建 → Awake 直写必被丢弃；CUCoreLib InjectItems Postfix 是官方重放点
```

> **关于「`No item icon was found ×219` 的精确触发时刻」**：
> `Release/CHANGELOG_v0.5.0.md:248` 记录这 219 条全属武器 mod 物品，
> `:284` 记录 `[HasTag]` 警告来自武器 mod keycard 未 `SetTags()`。
> 源码层面**唯一**发出该字符串的是 `ItemRegistry.cs:1176`，**唯一**调用 `TryGetIcon` 的是
> `RecipeRegistryPatches.cs:74`（`FixRecipeIcon`，Prefix 在 `Recipe.resultSprite` getter 上）。
> `resultSprite` 在 `PlayerCamera.cs:703,790` 被读取。
> 但从 `WorldGeneration.cs:292→293→(Start)404` 的源码顺序看，`Recipes.SetUpRecipes`
> 与读档都在 `SetupItems`（含 Postfix）**之后**。因此「查询恰好发生在 SetupItems 期间/之前」
> 只能是**运行时现象**（例如主菜单对上次残留 `Recipes.recipes` 的刷新、控制台补全、
> 客户端网络快照先于 world gen），**静态无法再推导**，必须靠实机日志定位（见 §6）。
> 无论触发点在哪，**修复方向相同**：让 219 个 id 在任何 `TryGetIcon` 之前就进 `RegisteredItems`。

---

## 3. 若提前到 Awake，会失效的依赖清单

按「文件:行号 → 为什么失效 → 需要的补偿」逐条列出。
（`武器/Integration/WeaponCUCoreLibMode.cs` 下文简写 `WCCM`；
`武器/Framework/WeaponItemRegistration.cs` 简写 `WIR`。）

| # | 文件:行号 | 失效原因 | 补偿 |
|---|---|---|---|
| 1 | `WCCM.cs:87` `if (Item.GlobalItems == null) return;` | 全新进程 Awake 时 `Item.GlobalItems` **为 null**（`Assembly-CSharp/Item.cs:17` 无初始化器，只在 `:253` 创建）→ 整个 `OnItemsSetup` 直接返回，219 项一个都不注册 | 删除该守卫；改由 `Core/WeaponItemSpec.cs` 的 `WeaponItems.All`（219 条）驱动循环 |
| 2 | `WCCM.cs:105-115` `lootWeights` 循环读 `Item.GlobalItems.TryGetValue(id, out lootInfo)` / `lootInfo.category` | 同上，null → NRE 或全部 `continue`；且 `category` 目前来自被克隆的原版 `ItemInfo` | 用 spec 里的静态 `category`（或 `LootTuning.ResolveCategory(id, fallbackCategory)`，第二参数给默认值），不再读 GlobalItems |
| 3 | `WCCM.cs:117,121` `foreach (WeaponItemIds)` + **`if (!Item.GlobalItems.ContainsKey(itemId)) continue;`** | **这是最致命的一条**：Awake 时 `GlobalItems` 为 null/不含武器 id → 循环全部 `continue`，注册数 = 0 | 删掉 `ContainsKey` 守卫，改为遍历 `WeaponItems.All`（或 `WeaponItemIds`）无条件注册 |
| 4 | `WCCM.cs:122-131` `plainInfo = Item.GlobalItems[itemId]` + `GetPublicInstanceFields(plainInfo.GetType())` 反射拷贝成 `CustomItemInfo` | **整个 `CustomItemInfo` 的数据源就是 `EnsureRegisteredInItemTable` 刚写进 GlobalItems 的普通 `ItemInfo`**（而它又是从 `AKMItemSystem.cs:131-133` 克隆原版 `BaseGameItemId` 得来）。Awake 没有这个 plainInfo | 按医疗 `MedicalRegistrar.BuildInfo`（`医疗/Core/MedicalRegistrar.cs:125-203`）的模式，从 `Core/WeaponItemSpec.cs` 的 219 条 spec 直接 `new CustomItemInfo { fullName, description, category, weight, value, tags, rec, ... }`。**注意：该文件正被另一子代理修改，主代理需与其对齐字段** |
| 5 | `WCCM.cs:794-801` 直写 `plainInfo.fullName = regName` / `plainInfo.description = regDesc`（`I18n.Tr`） | Awake 没有 `plainInfo`；且即便写到 `customInfo`，`ItemRegistry.Register` 在 `ItemRegistry.cs:350-363` 会用 `LocaleRegistry.Get("item", id, fullName)` **再解析一次**。武器翻译注入的是医疗 `I18n`（`武器/Plugin.cs:80-85`），不是 CUCoreLib `LocaleRegistry` → 名称可能被回落/覆盖 | 注册前把 `I18n.Tr` 结果写进 `customInfo.fullName/description`；**实机确认** UI 名称是否仍正确（必要时改走 CUCoreLib `LocaleRegistry.Register`） |
| 6 | `WIR.cs:659-887` 的 **208 次 `EnsureRegisteredInItemTable()`** | 每个实现都 `Item.GlobalItems.ContainsKey/TryGetValue(BaseGameItemId, ...)`（例 `AKMItemSystem.cs:126,131`）→ Awake 时 `GlobalItems == null` 会抛 `NullReferenceException`（有 try/catch 但全部失败）。**且它们是 #3/#4 的硬前置** | 二选一：①保留在 Postfix（方案 1 保守变体）；②**整体删除**，改由 CUCoreLib `ItemRegistryPatches.InjectItems`（`:85-108`）在每次 SetupItems 自动把 `RegisteredItems` 注入新 `GlobalItems` —— 医疗 v0.5.0 就是这么做的 |
| 7 | `WIR.cs:881` `Plugin.IntegrationMode?.OnItemsSetup()` | 若把 `OnItemsSetup` 搬到 Awake 而 208 次调用仍留在 Postfix，`OnItemsSetup` 的 `ContainsKey` 守卫会看不到任何 id（#3） | 与 #6 同步决定：要么整体搬走，要么整体保留；不可只搬一半 |
| 8 | `WIR.cs:198-207` `Item.GlobalItems.TryGetValue("rifle", out var rifleStats)`（网络物品补 `useAction`） | Awake 里 null → 短路跳过 | 有 `&&` 短路保护，**不致命**；如需保留该兜底，把这段延后到 SetupItems 之后（或改用 `ItemRegistry.TryGetItemInfo`，`ItemRegistry.cs:1087-1118`） |
| 9 | `WCCM.cs:89` `WeaponTemplateFactory.Invalidate()` + `WCCM.cs:95` `CustomSpawnPatch.InTemplateSetup = true` + `:812` 复位 | 这些是「模板预创建」的一次性状态；Awake 里调用本身安全，但顺序要重排 | 保留，且在重注册前调用；`InTemplateSetup` 必须在注册/模板预热结束后复位 |
| 10 | `WCCM.cs:781` `CustomInstantiate.GetOrCreateTemplate(itemId)` 模板注入 | 依赖 `ItemRegistry.RegisteredItems[id]`（`CustomInstantiate.cs:174-177`）；而 `Register` 在 `replacingExisting` 时会 `ClearTemplateCache(id)`（`ItemRegistry.cs:372`） | **保持「先 Register、后 GetOrCreateTemplate」的顺序**（现有 `:152-157, :766-782` 的注释已正确）；Awake 满足前提（§1.4）。另外 `WeaponTemplateFactory` Prefix 本身不读 RegisteredItems，能兜底 |
| 11 | `WCCM.cs:847` `WeaponCacheBunker.Register()` | 无 `SetupItems` 依赖；且 `武器/Plugin.cs:112-117` 在 Awake 已调过一次 | 无需补偿（可去重） |
| 12 | `WCCM.cs:786` `ItemI18nRegistry.CaptureItemInfo(id, customInfo)` | 只捕获 `CustomItemInfo` 引用供语言切换 `RefreshAll()` 用，不读 GlobalItems | 无需补偿；但注释 `:788-789` 说明武器 mod 加载在医疗之后、`RefreshAll()` 不会再跑 → **#5 的直写名称仍必须保留** |
| 13 | `WCCM.cs:766` `LootTuning.TryRegisterWithFrequency` / `:775` `ItemRegistry.Register(id, customInfo, registerIcon)` | 两者在 Awake 均可调用（API 是纯静态，无 GlobalItems 前置）；反射查找 `Register(string,ItemInfo,Sprite,float)` 在 1.1 存在（`api.txt:577`） | 无需补偿；建议去掉反射、直接公开重载调用（医疗 v0.5.0 `MedicalRegistrar.cs:84` 的做法），减少静默失败 |
| 14 | `ItemRegistry.cs:382-388`（`Register` 内）`if (Item.GlobalItems != null) InjectSingleItem(...)` | Awake 时 `GlobalItems == null` → 跳过。这不是「失效」，而是**必须由 CUCoreLib `InjectItems` Postfix 补偿**（`ItemRegistryPatches.cs:85-108`） | 依赖 CUCoreLib 的 Postfix 每次 SetupItems 重放注入；**实机用 `Bulk injected N items` 日志确认 N ≥ 219**（`Release/CHANGELOG_v0.5.0.md:195` 的 42 即此机制） |
| 15 | `ItemRegistry.cs:1259` `InjectSingleItem` 守卫 `GlobalItems.ContainsKey(id) && !replaceExisting → return` + `ItemRegistry.cs:328` `WarnedMissingIconIds.Remove(id)` | **静态观察**：若方案 1 仍保留 208 次 `EnsureRegisteredInItemTable()`（把普通 `ItemInfo` 写进 GlobalItems），且 CUCoreLib `InjectItems` Postfix 在其后运行，则 `InjectSingleItem` 因 `replaceExisting=false` **跳过**，GlobalItems 里留的是普通 `ItemInfo` 而不是 `CustomItemInfo` → `ItemStatsPatch`（`ItemRegistryPatches.cs:36-58`）提前返回、`TryGetCustomInfo(ItemInfo)`（`ItemRegistry.cs:1002-1011`）转型失败。另外 `Register` 每次会清掉图标告警去重标志，使 `No item icon was found` 在多次注册间重现 | **推荐整体删除 208 次手写注入**（见 #6②），让 CUCoreLib 用一个来源（`RegisteredItems`）统一注入；并用实机日志核对 `Item.GlobalItems` 里武器 id 的实际类型 |
| 16 | `ItemLootPool.pool`（`ItemRegistry.cs:389-395`）与 `ItemLootPoolPatch.InjectLoot`（`ItemLootPoolPatch.cs:15-52`） | Awake 时 `pool == null` → `Register` 跳过 `EnsureItemInLootPool`；但 `DropPoolRegistry.RegisterItem` 仍执行，`InitializePool()` 在 `Item.cs:7652` 及 `ItemRegistryPatches.cs:94` 被调时 `InjectLoot` 会从 `RegisteredItems` 重建 | 自愈，无需补偿；**实机确认 `LootPool injected N custom items`**（医疗 CHANGELOG:159-167 记录了小数频率下 N 可能远小于物品总数，属正常） |
| 17 | `ItemRegistry.cs:334-341,1702-1729,1547-1578` `ApplyMedicalActions` / `ApplyWearableDefaults` | Awake 官方注册会**首次**对武器 `CustomItemInfo` 施加 CUCoreLib 默认覆写：若 spec 设置了 `Gun` → 覆写 `useAction`、加 `gun` tag、置 `autoAttack/usable`；若 `wearable && useAction==null` → 写入 `body.WearWearable` 的 `useAction`。当前双轨路径因为 `Register` 发生在 Postfix、`InjectSingleItem` 又被跳过，这些覆写对 GlobalItems 里的普通 ItemInfo 不生效 | 需与 `Core/WeaponItemSpec.cs` 的 `Gun`/`wearable`/`useAction` 字段设计对齐；**实机确认**枪械左键开火与护甲穿戴行为不回归 |
| 18 | `TryRun`（`ItemRegistry.cs:1353-1362`）空 catch | Awake 注册期任何异常（图标、Locale、DropPool、MP 广播）全部静默 | 保留武器 mod 现有的逐项 try/catch + 汇总日志（`WCCM.cs:119-120,805-809,818-837`）；**实机日志是唯一验证手段** |

---

## 4. 候选方案对比

### 方案 1：Awake 一次性官方注册（完整对齐医疗 v0.5.0），Postfix 只保留 `Item.GlobalItems` 注入

- **做法**：在 `Plugin.Awake` 用
  `using (ItemRegistry.BeginOwnerRegistration(Plugin.ModGuid))` 包住 219 次
  `ItemRegistry.Register(id, customInfo, icon, float freq)`；`CustomItemInfo` 从
  `Core/WeaponItemSpec.cs` 构建（不读 GlobalItems）；模板预热/图标/I18n 紧随其后；
  `SetupItems` Postfix 里 **只保留**（或按收敛版**删除**）208 次 GlobalItems 注入。
- **改动文件清单**：
  | 文件:行号 | 改动 |
  |---|---|
  | `武器/Core/WeaponItemSpec.cs`（全文件） | 补 `category/tags/weight/value/recognition/IconFile/spawnFrequency/fullName/description/Gun/wearable` 等字段，作为 `CustomItemInfo` 唯一数据源 ⚠️**另一子代理正在改，需对齐** |
  | 新增 `武器/Core/WeaponRegistrar.cs`（或扩展 `武器/Framework/WeaponItemRegistration.cs:51-74` 的 `Register()`） | `BuildInfo(spec)`、图标解析、`SpriteScale=1f`、逐项 try/catch、`BeginOwnerRegistration` |
  | `武器/Plugin.cs:93` | `WeaponItemRegistration.Register()` 之后追加注册阶段；若模板预热需要 `WeaponTemplateFactory` Prefix，须在 `武器/Plugin.cs:99 PatchAllIsolated` **之后**（`Run` 顺序） |
  | `武器/Integration/WeaponCUCoreLibMode.cs:85-853` | 删除/重写 `OnItemsSetup` 的 GlobalItems 依赖段（#1~#5、#7）；`Initialize()`（`:46-83`）保留不动；图标/模板/I18n 段改为 spec 驱动 |
  | `武器/Framework/WeaponItemRegistration.cs:659-887` | 收敛版：**删除整个 Postfix**（依赖 `ItemRegistryPatches.cs:85-108`）；保守版：保留 208 次 `EnsureRegisteredInItemTable()`、删 `:881` 的 `OnItemsSetup()` 调用 |
  | `武器/Framework/LootTuning.cs:278-325` | 可选：反射改直接调用公开 `float` 重载 |
  | `武器/Framework/WeaponTemplateFactory.cs:22-27,29-75` | 保留 Prefix；把 `Invalidate()` 与预热挪到注册之后 |
  | `武器/Framework/RecipeSpritePatch.cs` / `RecipePatch.cs` | 不动 |
- **风险分级**：**中高**。风险集中在「219 条 spec 的数值迁移」「图标解析」「I18n 名称」「护甲/枪械默认覆写」「多 run 的 GlobalItems 重建」；不是时机本身的风险，而是**数据源替换**的风险。
- **静态可验证程度**：**高**。API 签名、`SetupItems` 顺序、`GlobalItems` 重建、`InjectItems` Postfix 存在、`InjectSingleItem` 自动 `SetTags()`、`BeginOwnerRegistration` 语义、`AssertNotActive` 调用点集合全部源码可确证；`dotnet build` 可验证编译。
- **是否需要实机日志**：**是**。①`Bulk injected N items` 的 N；②`No item icon was found` 是否归零；③读档恢复；④联机双端；⑤UI 名称/图标/枪械行为。

### 方案 2：保留 Postfix 时机，但在更早的 Patch 点（Prefix / `SetupItems` 之前）注入 CUCoreLib 注册

三个变体：
- **2a** `[HarmonyPrefix]` on `Item.SetupItems`：注册发生在 `Item.cs:253` **之前**，`GlobalItems` 仍为 null（或上一 run 的旧表）。`OnItemsSetup` 的 GlobalItems 数据源**同样失效**（§3 #1~#5 全中），仍需 spec 驱动，只是把「提前」从 Awake 挪到 Prefix。
- **2b** `[HarmonyPrefix]` on `WorldGeneration.Awake`（`Assembly-CSharp/WorldGeneration.cs:277`）：紧贴 `Item.SetupItems()`（`:292`）之前，效果等价于 2a，但 patch 目标更稳定、不与原版 SetupItems 的 IL 争抢。
- **2c** `[HarmonyPrefix]` on `Recipes.SetUpRecipes`：`WorldGeneration.cs:293`，**太晚**（SetupItems 已完成），只能修配方图标，修不了更早的查询。

- **改动文件清单**：
  | 文件:行号 | 改动 |
  |---|---|
  | `武器/Framework/WeaponItemRegistration.cs:659` 附近 | 新增 Prefix patch 类（2a）或 `武器/Plugin.cs:99` 手动 `harmony.Patch(AccessTools.Method(typeof(WorldGeneration),"Awake"), prefix:...)`（2b） |
  | `武器/Integration/WeaponCUCoreLibMode.cs:85-853` | 同方案 1，去掉 GlobalItems 数据源依赖；`OnItemsSetup` 改名为 `OnBeforeItemsSetup` 由 Prefix 调 |
  | `武器/Core/WeaponItemSpec.cs` | 同方案 1（spec 驱动） |
  | `武器/Framework/WeaponItemRegistration.cs:665-875` | 208 次注入可保留（Postfix 里），但 `Register` 在 Prefix 已做 → 需处理 `replacingExisting`/`ClearTemplateCache` 重入 |
- **风险分级**：**中**。新增 Prefix 与 CUCoreLib `InjectItems` Postfix / 原版 `GlobalItems = new` 的相对顺序更脆弱；`Register` 在 Prefix 里若看到**上一 run 残留的非 null GlobalItems**（`ItemRegistry.cs:382-388`）会触发 `InjectSingleItem(replaceExisting=true)`，随后 `:253` 又被整表清空，语义绕；且**修不了主菜单/客户端在 world gen 之前的图标查询**。
- **静态可验证程度**：**高**（patch 目标签名与 `WorldGeneration.cs:277/292` 顺序可查）；运行时先后 **中**。
- **是否需要实机日志**：**是**（Prefix/Postfix 实际顺序、图标查询时刻、多 run 行为）。

### 方案 3（补充）：用 `ItemRegistry` 的 owner scope 做幂等重放

- **做法**：Awake 里 `using (ItemRegistry.BeginOwnerRegistration(Plugin.ModGuid))` 注册一次；
  `SetupItems` Postfix **不再重新构建 `CustomItemInfo`**，而是用公开
  `ItemRegistry.GetRegisteredItemIds()`（`api.txt:584`）做差集，仅对缺失/被
  `ClearOwnerEntries`（`ItemRegistry.cs:453-472`）清掉的 id 重放注册
  （CUCoreLib 内部 `CaptureOwnerEntries`/`RestoreOwnerEntries`/`ClearOwnerEntries`
  `:429-472` 本就是为内容热重载的重放设计的，`ContentReplayExecutor.cs:95-98` 使用成套 scope）。
  这样「提前」与「Postfix 兜底」共存，且不改写 219 条玩法数值。
- **改动文件清单**：
  | 文件:行号 | 改动 |
  |---|---|
  | 新增 `武器/Core/WeaponRegistrar.cs` | Awake 注册 + owner scope + 每段 try/catch |
  | `武器/Plugin.cs:93` / `:106-110` | 调用顺序（注册在 `PatchAllIsolated` 之前，模板预热在其后） |
  | `武器/Integration/WeaponCUCoreLibMode.cs:117-123,766-782` | 把「构建 + 注册」改为「差集 + 重放」；删除 `ContainsKey` 守卫与反射字段拷贝 |
  | `武器/Framework/WeaponItemRegistration.cs:659-887` | Postfix 保留为轻量一致性检查/重放触发器；删 208 次注入或保留为兜底 |
  | `武器/Framework/WeaponTemplateFactory.cs:22-27` | 重放时 `replacingExisting=true` → 会 `ClearTemplateCache(id)`（`ItemRegistry.cs:372`），**每次重放后必须重新预热模板** |
- **风险分级**：**低-中**。改动面最小、不迁移玩法数值；风险是重放的幂等性与模板缓存被清。
- **静态可验证程度**：**高**（`GetRegisteredItemIds` / `ClearOwnerEntries` / `ClearTemplateCache` 语义可读）。
- **是否需要实机日志**：**是**（ContentReload/热重载是否真的触发重放、多 run 幂等、模板是否丢）。

### 对比表

| 维度 | 方案 1（Awake 官方注册） | 方案 2（Prefix 前移） | 方案 3（owner scope 幂等重放） |
|---|---|---|---|
| 219 id 进入 `RegisteredItems` 的时点 | **最早**（BepInEx Awake，主菜单前） | 世界场景 `Awake` 内、SetupItems 前 | Awake（+Postfix 兜底重放） |
| 能否覆盖主菜单/客户端早于 world gen 的查询 | ✅ 能 | ❌ 不能 | ✅ 能 |
| 是否需替换 `CustomItemInfo` 数据源 | ✅ 必须（spec 驱动） | ✅ 必须 | ⚠️ 可保留现有构建逻辑（改动最小） |
| 与 `Item.cs:253` GlobalItems 重建的冲突 | 无（靠 CUCoreLib Postfix 重放） | 有（Prefix 里可能看到旧表） | 无 |
| 改动文件数 | 多（6~8） | 中（4~5） | 少（4~5） |
| 风险 | 中高（数据迁移） | 中（patch 顺序 + Prefix 语义） | 低-中（重放幂等/模板） |
| 静态可验证 | 高 | 高 | 高 |
| 实机日志必需 | 是 | 是 | 是 |
| 与医疗 v0.5.0 对齐度 | **完全一致** | 部分 | 部分（多一层重放） |

---

## 5. 推荐方案与理由

**推荐：方案 1 的收敛版** ——
> Awake 一次性官方注册（对齐 `医疗/Core/MedicalRegistrar.cs` / `docs/REFACTOR_PLAN.md §3.6`），
> **删除** `WeaponItemRegistryPatch.Postfix` 的 208 次 `EnsureRegisteredInItemTable()`，
> 由 CUCoreLib 自己的 `ItemRegistryPatches.InjectItems`（`ItemRegistryPatches.cs:85-108`）
> 在每次 `Item.SetupItems` 统一把 `RegisteredItems` 注入 `Item.GlobalItems`。

理由（全部静态可确证）：

1. **`Item.GlobalItems` 无法在 Awake 保留**：`Item.cs:253` 每次 `SetupItems` 都
   `GlobalItems = new Dictionary(...)`，任何 Awake 直写都会被丢弃。CUCoreLib 的
   `InjectItems` Postfix 是**官方且每次重放**的注入点（`:93-107`）——
   医疗 v0.5.0 正是靠它（`Release/CHANGELOG_v0.5.0.md:195` `Bulk injected 42 items`），
   且它同时补做 `ApplyVanillaItemEdits()`、`ItemLootPool.InitializePool()`。
   保留 208 次手写注入反而制造 §3 #15 的「普通 `ItemInfo` 占位、`InjectSingleItem` 跳过」双轨冲突。
2. **Awake 注册在 ContentReload 维度安全**：`ItemRegistry.Register` 不调
   `ContentReloadSession.AssertNotActive`（§1.3），CUCoreLib 自己在
   `ContentReplayExecutor.cs:93-98` 就是「`Begin` + `BeginOwnerRegistration` + 注册」的组合。
   唯一会抛的是 `SaveRegistry.RegisterItemProvider`（`SaveRegistry.cs:83`），
   武器 mod 已在 `WCCM.cs:48-62` 隔离，且本来就在 Awake。
3. **`InjectSingleItem` 自动 `SetTags()`**（`ItemRegistry.cs:1266`）：顺带修掉
   `Release/CHANGELOG_v0.5.0.md:284` 记录的武器 keycard `[HasTag] actualTags is null` 警告，
   无需再逐文件补 `SetTags()`。
4. **直接消除图标 miss 路径**：219 个 id 在任何 `ItemRegistry.TryGetIcon`
   （`RecipeRegistryPatches.cs:74` → `ItemRegistry.cs:1128`）之前就进 `RegisteredItems`，
   `:1176` 的 `No item icon was found` 不再触发；`Register` 里 `NormalizeIcon`
   （`:326`）与 `WarnMissingCustomIcon` 也能在最早时点给出占位图诊断。
5. **模板/读档只会更早满足前提**：`GetOrCreateTemplate` 只依赖
   `RegisteredItems[id]` + `Resources.Load`（§1.4），
   读档 `SaveSystem.TryLoadGame` 在 `WorldGeneration.cs:404`（`Start`），
   晚于 `SetupItems`（`:292`，`Awake`）；Awake 注册严格更早。
6. **保留 `WeaponTemplateFactory` Prefix**（`WeaponTemplateFactory.cs:10-76`）：
   本 CUCoreLib 1.1 **没有 `TemplateItemId`**（§1.4），`ChooseTemplateId` 只认
   pistol/smallpack/flashlight/waterbottle/bandage， rifle/shotgun 模板仍必须靠它；
   只需保证 `Register` 在前、`Invalidate()`/预热在后（`ClearTemplateCache` 语义，
   `ItemRegistry.cs:372` / `WCCM.cs:152-157`）。

**同时建议（不改生产代码，仅给主代理的落地约束）**：
- 每个 `Register` 逐项 try/catch + 汇总日志（沿用 `WCCM.cs:97-100,805-809,818-837`），
  因为 CUCoreLib 的 `TryRun`（`ItemRegistry.cs:1353-1362`）会吞掉注册期异常。
- `using (ItemRegistry.BeginOwnerRegistration(Plugin.ModGuid))` **必须 `Dispose`**（§1.1），
  否则 `activeOwnerId` 污染其它 mod 的归属。
- `SpriteScale = 1f`（医疗 `MedicalRegistrar.cs:71-77` 的教训：`Release/CHANGELOG_v0.5.0.md:146-157`
  记录写成 2.5~3.25 会把物品整体放大）。
- 小数频率走公开 `Register(string, ItemInfo, Sprite, float)` 重载
  （医疗 `MedicalRegistrar.cs:79-84` 与 `CHANGELOG_v0.5.0.md:159-167` 的 `fractional-api` 修复）。

### 回退判据（一条主判据 + 三条辅判据）

> **主判据**：若实机日志出现
> **`Bulk injected 219 items`（或等价：注入计数覆盖 219）且 `No item icon was found` 归零
> 且物品/背包图标正常** → 方案 1 成立，保持。
>
> **若实机日志显示 X = 「`Bulk injected N items` 中 N 远小于 219，或武器 id 在
> `Item.GlobalItems` 里仍是普通 `ItemInfo`（表现为枪械 `Stats.useAction`/`tags` 丢失、
> `[HasTag] actualTags is null` 复现、`No item info was found for '...'`）」**
> → **回退到 Y = 方案 1 的保守变体**：保留 Postfix 的 208 次
> `EnsureRegisteredInItemTable()` 作为 `GlobalItems` 兜底，把 CUCoreLib 注册改挂
> `[HarmonyPrefix]` on `WorldGeneration.Awake`（方案 2b），即「只前移图标查询时序、
> 不删双轨」，等下一轮日志再收敛。

辅判据：
- 若出现 `Strict content reload ... does not allow ...` / `SaveRegistry.RegisterItemProvider`
  抛异常 → 回退到**方案 3**：注册整体包进 `BeginOwnerRegistration` 的 `using`，
  每个注册阶段分段 try/catch，Postfix 做 `GetRegisteredItemIds()` 差集幂等重放。
- 若读档后枪械丢 `GunScript`（`[WeaponSave] ConfigureCustomItem failed` /
  `CRITICAL: injected templates are missing`，`WCCM.cs:829-837`）→ 把模板注入段
  单独留在 `SetupItems` Postfix（保留现有 `OnItemsSetup` 的模板部分），只前移 `Register`。
- 若 `LootPool injected N custom items` 远小于预期且伴随 `pooled loot disabled`
  （`WCCM.cs:772`）→ 检查是否误用了 `int` 重载；回退到
  `Register(string, ItemInfo, Sprite, float)` 直接调用（去掉 `LootTuning` 反射）。

---

## 6. 明确边界：静态可确证 vs 推测

### ✅ 静态可确证（源码/API 签名级）

- `ItemRegistry` 4 个 `Register` 重载、`BeginOwnerRegistration → IDisposable`、
  `OwnerScope.Dispose` 恢复 `previousOwnerId`、`Register` 内部 `ItemOwners.Assign`、
  `InjectSingleItem` 自动 `SetTags()`、`TryRun` 空 catch、`Register` 会
  `WarnedMissingIconIds.Remove(id)`、`replacingExisting → ClearTemplateCache(id)`
  （`CUCoreLib.api.txt:562-616`；`ItemRegistry.cs:197-397,1257-1362,1503-1578`）；
  `CustomItemInfo` **无 `TemplateItemId`** 字段（`CustomItemInfo.cs:9-72`）。
- `Item.SetupItems` 全部顺序：`:253` 重建 `GlobalItems`、`:7642-7651` `SetTags()`、
  `:7652` `InitializePool()`；`GlobalItems` 无静态初始化器（`Assembly-CSharp/Item.cs`）。
- CUCoreLib `SetupItems` **Postfix** 的存在与内容（`ItemRegistryPatches.cs:85-108`）、
  `ItemLootPool.InitializePool` Postfix（`ItemLootPoolPatch.cs:15-52`）、
  **无** `SetupItems` Prefix（全库搜索）。
- `WorldGeneration.Awake`（`:292 SetupItems` / `:293 SetUpRecipes`）与
  `WorldGeneration.Start`（`:404 TryLoadGame`）的先后（`Assembly-CSharp/WorldGeneration.cs`）。
- `Recipe.resultSprite` getter（`Assembly-CSharp/Recipe.cs:22-32`）、
  `PlayerCamera.RefreshRecipeList`（`:661-719`，`:703` 读 `resultSprite`）、
  `FixRecipeIcon` Prefix 调 `TryGetIcon`（`RecipeRegistryPatches.cs:43-82`）、
  `TryGetIcon` 的 `RegisteredItems` 优先与 `:1176` 唯一告警串（`ItemRegistry.cs:1120-1180`）。
- `GetOrCreateTemplate` 的 `RegisteredItems` 前置（`CustomInstantiate.cs:174-177`）、
  `ChooseTemplateId` 规则（`:535-566`）、`ClearTemplateCache`（`:49-56`）、
  `ResolveSavedResource → GetOrCreateTemplate`（`:118-125`）。
- `ContentReloadSession`：`[ThreadStatic] current`、唯一 `Begin` 调用者
  `ContentReplayExecutor.cs:93`、`AssertNotActive` 的**全部**调用点集合、
  `ItemRegistry.Register` **不在**其中（`ContentReloadSession.cs:49-159`；
  `SaveRegistry.cs:80-83`；全库搜索）。
- 真实读档入口是 `PrepareRestoreFromSaveFile` / `ApplyRestore`（`SaveSystemPatches.cs:20-32`、
  `SaveCoordinator.cs:71,105-138`），**没有 `ApplyPendingRestore` 方法**（`WCCM.cs:35` 注释措辞不准）。
- 208 次 `EnsureRegisteredInItemTable()`（`WIR.cs:665-875` 实测计数）与
  219 个 `WeaponItemIds`（`武器/docs/ITEM_SPEC_AUDIT.md:14`）；
  `EnsureRegisteredInItemTable` 克隆原版 `BaseGameItemId`（`AKMItemSystem.cs:124-173`）。
- `SaveRegistry.RegisterItemProvider` 是唯一在 `Plugin.Awake` 里可能触发
  `AssertNotActive` 的注册（`WCCM.cs:48-62` 已隔离）。

### ⚠️ 推测 / 必须实机日志确认

1. **`No item icon was found ×219` 的精确触发时刻**：`Release/CHANGELOG_v0.5.0.md:248`
   是运行时日志观察；源码顺序显示 `SetUpRecipes`/`TryLoadGame` 都在 `SetupItems` 之后，
   因此「查询发生在 SetupItems 期间/之前」只能是运行时现象（主菜单残留配方列表刷新、
   控制台补全、客户端快照早于 world gen 等），**静态无法再推导**。
   本报告只确证「`TryGetIcon` 依赖 `RegisteredItems`、武器 id 只在 SetupItems Postfix 进表」
   这一结构性依赖。
2. **两个 `SetupItems` Postfix 的实际执行先后**（CUCoreLib `InjectItems` vs
   `WeaponItemRegistryPatch.Postfix`）：两者都无 `[HarmonyPriority]`，Harmony 默认按安装顺序；
   CUCoreLib 由 `[BepInDependency]` 先加载（`武器/Plugin.cs:17-19`），推测其先执行，
   但**必须实机日志确认**（直接影响 §3 #15 的双轨冲突是否真实发生）。
3. **`ContentReloadSession` 状态与某次 `Plugin.Awake` 是否重叠**：
   `Begin` 只在 `ContentReplayExecutor` 里，正常启动推测 `current == null`；
   热重载重放是否重跑 Awake 属运行时。
4. **联机双端**：客户端是否执行 `WorldGeneration.Awake → Item.SetupItems`、
   网络快照（`ItemRegistry.ApplyNetworkSnapshot`，`ItemRegistry.cs:709-906`）何时应用、
   `MultiplayerSyncRegistry.QueueHostSnapshotBroadcast`（`:396`）在 Awake 是否安全——
   均需双端日志（医疗 CHANGELOG「修订记录 B」的两份日志方法可复用）。
5. **`LocaleRegistry.Get("item", id, fullName)` 是否覆盖武器 `I18n.Tr` 名称**
   （`ItemRegistry.cs:350-363` vs `WCCM.cs:790-801`）：武器翻译注入医疗 `I18n`
   而非 CUCoreLib `LocaleRegistry`，回落行为需 UI 实机确认。
6. **`ApplyDefaultOverrides` / `ApplyMedicalActions` 对武器 `CustomItemInfo` 的实际影响**
   （`ItemRegistry.cs:334-341,1547-1578,1702-1729`）：若 spec 引入 `Gun`/`wearable`，
   `useAction` 会被覆写；枪械左键开火、护甲穿戴需实机回归。
7. **DropPool 注入数量**（`LootPool injected N`、`Bulk injected N`）、小数频率 roll
   （医疗 `CHANGELOG_v0.5.0.md:203-208` 已说明 N 远小于物品数属正常）、
   多次 `SetupItems`（多 run / 返回主菜单再开局）时 `GlobalItems` 重建与模板缓存的一致性。
8. **`Item.GlobalItems` 里武器 id 的实际类型**（当前双轨下首 run 疑为普通 `ItemInfo`、
   后续 run 为 `CustomItemInfo`，§3 #15）—— 静态只能推断，需日志/运行时断言。

---

## 附录：关键证据索引（便于主代理复核）

| 主题 | 位置 |
|---|---|
| 医疗 v0.5.0 契约 | `docs/REFACTOR_PLAN.md:178-191`（§3.6）、`Release/CHANGELOG_v0.5.0.md:43-64`（P2）、`:139-208`（日志热修复）、`:248,284`（×219 / SetTags） |
| 医疗注册实现 | `医疗/Core/MedicalRegistrar.cs:34-113`、`:41-44`（owner scope）、`:71-84`（SpriteScale / float 重载）、`:125-203`（BuildInfo）；`医疗/Plugin.cs:47` |
| CUCoreLib API | `.devtools/api/CUCoreLib.api.txt:562-616`（ItemRegistry）、`:221-251`（SaveCoordinator）、`:4686-4706`（CustomInstantiate） |
| ItemRegistry 核心 | `CUCoreLib/CUCoreLib.Registries/ItemRegistry.cs:197-397`、`:1120-1180`、`:1257-1362` |
| owner 语义 | `CUCoreLib/CUCoreLib.Registries.Infrastructure/RegistrationOwnershipIndex.cs:8-76`；`CUCoreLib/CUCoreLib.ContentReload/ContentReloadSession.cs:49-159`；`ContentReplayExecutor.cs:93-98` |
| CUCoreLib Postfix | `CUCoreLib/CUCoreLib.Patches/ItemRegistryPatches.cs:36-58,85-108,1265-1289`；`ItemLootPoolPatch.cs:15-52`；`RecipeRegistryPatches.cs:19-82`；`SaveSystemPatches.cs:20-32`；`SaveSystemCustomItemLoadPatch.cs:182-188` |
| 游戏 v1.0.2 | `Assembly-CSharp/Item.cs:17,251-253,7642-7653`；`WorldGeneration.cs:277-302,390-404`；`Recipe.cs:22-32`；`PlayerCamera.cs:661-719`；`Recipes.cs:49` |
| 模板 | `CUCoreLib/CUCoreLib.Helpers/CustomInstantiate.cs:45-56,98-125,163-239,535-566`；`CUCoreLib/CUCoreLib.Data/CustomItemInfo.cs:9-72` |
| 武器 mod | `武器/Plugin.cs:52-135`；`武器/Framework/WeaponItemRegistration.cs:25-74,198-207,659-887`；`武器/Framework/AKMItemSystem.cs:124-173`；`武器/Integration/WeaponCUCoreLibMode.cs:46-83,85-853`；`武器/Integration/WeaponItemSaveProvider.cs:98-307`；`武器/Framework/WeaponTemplateFactory.cs:10-76`；`武器/Framework/LootTuning.cs:278-325`；`武器/Framework/RecipeSpritePatch.cs:20,152-198`；`武器/docs/ITEM_SPEC_AUDIT.md:14` |

---

## §7 实机验证结论（2026-11-29）：方案 3 的 `Item.GlobalItems` 污染

用户实机日志（`LogOutput.log` / `weapondiag_all` / `weapontest_all`）证实本报告
§3 #15 / §5 担心的数据源风险以另一种形式发生：

| 步骤 | 证据 |
|---|---|
| Awake `WeaponRegistrar.RegisterAll()` 注册 219 个最小 `CustomItemInfo` | `武器/Core/WeaponRegistrar.cs:70` |
| CUCoreLib `ItemRegistryPatches.InjectItems`（`SetupItems` Postfix）把 `RegisteredItems` 全量注入 `Item.GlobalItems` | `CUCoreLib.Patches/ItemRegistryPatches.cs:85-107` → `ItemRegistry.cs:1257-1289`（`:1289 Item.GlobalItems[id] = info`） |
| 日志实证 | `Bulk injected 261 items.`（42 医疗 + 219 武器） |
| `WeaponItemRegistryPatch.Postfix` 的 219 个 `EnsureRegisteredInItemTable()` 因 `ContainsKey` 早退全部空转 | `AKMItemSystem.cs:127`（其余 218 个同形） |
| 结果 | `Item.Stats => GetItem(id)`（`Item.cs:82`）返回空壳 ItemInfo：无 `useAction`、无 `gun` tag、`usableWithLMB=false`、`category=nospawn` → 枪被当普通物品 |

**修复（最小改动，保留方案 3）**：`WeaponItemRegistryPatch.Postfix` 在 219 个
`EnsureRegistered*` 之前先 `foreach (var id in WeaponItems.Ids) Item.GlobalItems.Remove(id)`
清掉 CUCoreLib 注入的空壳；重建完整 ItemInfo 后，同 Postfix 末尾的 `OnItemsSetup()`
因 `RegisteredItems` 已有 id 而走 `replaceExisting=true`，把完整 `CustomItemInfo`
写回 `GlobalItems`。这同时保留了「SetupItems 期间图标可查」与
「`TryGetCustomInfo(ItemInfo)` 的 `as CustomItemInfo` 语义」。

**曾评估但否决**：直接删掉 Awake 的 `WeaponRegistrar`。那样 `GlobalItems[id]` 会变成
普通 `ItemInfo`、`RegisteredItems` 在 `InjectItems` 时为空，虽能避免污染，但改变了
CUCoreLib 运行时路径依赖的实例类型，静态无法确认无回归，且会失去 SetupItems 期间的
图标命中。故采用「保留 + 强制刷新」。

**回退判据更新**：若实机再出现 `weapondiag items` 的
`globalItems.withUseAction < 219` 或 `sample.akm.useAction=NULL`，说明刷新未生效，
优先检查两个 `SetupItems` Postfix 的执行顺序（CUCoreLib `InjectItems` 与
`WeaponItemRegistryPatch.Postfix`）；不要改回「差集跳过」实现。
