# P1 横向链路迁移状态核对（验收依据）

**分支**：`refactor/v2.1.0-cucorelib1.1`
**方法**：源码引用统计 + CUCoreLib 1.1 反编译签名核对（`.devtools/decompiled/CUCoreLib/`）
+ 真实程序集集成测试（`tests/CUTarkovWeaponMod.Integration/`）。
**目的**：逐条核对 objective 里「注册 / 图标 / 本地化 / 配方 / 键位 / 多人 / 存档横向链路
迁移到 CUCoreLib 1.1 官方 API」的实际完成度，纠正此前文档中的不准确表述。

---

## 结论速览

| 链路 | 官方 API | 状态 | 关键证据 |
|---|---|---|---|
| 注册 | `ItemRegistry.Register` + `BeginOwnerRegistration` | ✅ 已完成 | `Core/WeaponRegistrar.cs:70`、`Integration/WeaponCUCoreLibMode.cs` 的 `OnItemsSetup` |
| 图标 | `AssetLoader.LoadSpriteFromPluginFolder` | ✅ 已完成 | `Core/WeaponAssets.cs:34`、`WeaponCUCoreLibMode.ResolveIcon` 优先路径 |
| 本地化 | `LocaleRegistry.Register` | ✅ 已完成 | `Core/WeaponLocalization.cs`、`WeaponCUCoreLibMode.cs:813` `RegisterSafe` |
| 键位 | `ModOptionsRegistry.Register` + `ModOptionDefinition.Keybind` | ✅ 已完成 | `Framework/ModOptionKeybindHelper.cs:26-27`、`Core/WeaponConfig.cs` |
| 配置 | `ModOptionsRegistry.Register` | ✅ 已完成 | `Core/WeaponConfig.cs`（6 项，逐项 try/catch 隔离） |
| 战利池 | `ItemRegistry.Register(..., float)` / `DropPoolRegistry` | ✅ 已完成 | `Framework/LootTuning.cs:312` `TryRegisterWithFrequency` |
| 存档 | `SaveRegistry.RegisterItemProvider` / `IItemSaveProvider` | ✅ 已完成 | `Integration/WeaponCUCoreLibMode.cs:49`、`Integration/WeaponItemSaveProvider.cs` |
| 配方 | `RecipeRegistry.Register` | ✅ 已完成 | `Framework/RecipePatch.cs` 的 `RegisterOfficial`（4 个 add 路径）+ `Core/WeaponConfig.cs` 回退开关 |
| 多人 | `MultiplayerApi` / 单一 `SyncEnvelope` | ⚠️ 部分 | `Framework/WeaponMpSync.cs` 用 `MultiplayerApi.RegisterServerHandler`，但 `TogetherMpTransport` 反射 Together 私有类型；`Core/WeaponSync.cs` 基础设施 0 调用点 |

> **重要纠正**：此前 `CHANGELOG.md` 曾写「配方 / 键位 / 多人 / 存档横向链路迁到官方 Registry 尚未做」。
> 核对后确认 **键位与存档早已在官方 API 上**（`ModOptionKeybindHelper` 的「方式1 + 方式2」与
> 医疗 v0.5.0 `NightmareSettings` 同机制；`SaveRegistry.RegisterItemProvider` 在 `Initialize()` 里）。
> P1 真正剩下过的是 **配方** 与 **多人**；配方已于 goal round 4 增量接入官方
> `RecipeRegistry`，**当前只剩多人这一条链路**（需实机双端日志）。

---

## 逐条明细

### 注册 ✅
- `Core/WeaponRegistrar.cs:70`：`using (ItemRegistry.BeginOwnerRegistration(WeaponIds.OwnerGuid))`，
  Awake 把 219 个 id 提前放进 `RegisteredItems`，`Register(string, ItemInfo, Sprite, float)` 公开重载，
  `SpriteScale` 依赖 `CustomItemInfo` 默认 `1f`，频率传 `0f` 中性占位（推断值不进运行时）。
- `Integration/WeaponCUCoreLibMode.cs` 的 `OnItemsSetup()`：`LootTuning.TryRegisterWithFrequency`
  用 `Item.GlobalItems` 的真实玩法数值重新注册，随后 `CustomInstantiate.GetOrCreateTemplate` 预热模板。
- **实机回归修复（2026-11-29，详见 `docs/GAMEPLAY_AUDIT.md` 第 51 条 / `CHANGELOG.md`）**：
  CUCoreLib `ItemRegistryPatches.InjectItems`（`SetupItems` Postfix）会把 Awake 注册的
  219 个最小 `CustomItemInfo` 写进 `Item.GlobalItems`，使 `EnsureRegisteredInItemTable()`
  的 `ContainsKey` 守卫全部空转，枪械拿到空壳 ItemInfo（不能装弹匣、按钮消失）。
  现由 `WeaponItemRegistryPatch.Postfix` 先 `Item.GlobalItems.Remove(武器 id)` 强制刷新，
  再由 `OnItemsSetup` 以 `replaceExisting=true` 写回完整 `CustomItemInfo`。
  `weapondiag items` 已增加 `withUseAction` / `withGunTag` / `sample.akm.*` 内容校验。
- 方案 3 的取舍与回退判据见 `docs/REGISTRATION_TIMING_AUDIT.md`。

### 图标 ✅
- `Core/WeaponAssets.cs:34`：`AssetLoader.LoadSpriteFromPluginFolder` + 缓存；
  `ResolveIconPpu` 调 `WeaponIconSizing.ResolvePpu` 按 PNG IHDR 反算 PPU。
- `Integration/WeaponCUCoreLibMode.ResolveIcon` 优先走 `WeaponAssets.GetIcon(spec.IconFile)`，
  保留 115 段旧反射白名单与 `TryLoadBasePrefabSprite` 作安全网（2 个插板图标仍为空）。

### 本地化 ✅
- `Core/WeaponLocalization.cs`：`Register` / `Refresh` / `Reload` / `Tr` / `RegisterSafe`，
  走官方 `LocaleRegistry.Register`；163 个文件 / 401 处 `I18n.Tr` 已收敛为 `WeaponLocalization.Tr`。
- `Integration/WeaponCUCoreLibMode.cs:813` 在 I18n 直写名称之后增量调 `RegisterSafe`，
  保留 `ItemI18nRegistry.CaptureItemInfo` 兜底。
- `Translator` 过渡期仍注入医疗 `I18n.Tr`（行为零变化），P2 可切自带 `Lang/` 实现。

### 键位 ✅（此前误判为未完成）
- `Framework/ModOptionKeybindHelper.cs:26-27`：
  `ModOptionDefinition.Keybind(...)` → `ModOptionsRegistry.Register(option)`（方式 1，官方负责
  设置菜单显示 / 本地化 / 联机快照），再手动 `Settings.settings.Add(new SettingKeybind(...)`
  （方式 2，保证 `SaveSettings()` 序列化，避免改键丢失）——与医疗 v0.5.0 `NightmareSettings` 同一机制。
- 5 个 `SettingName` 已收敛到 `Core/WeaponIds.cs` 常量（单一事实来源）。
- `Core/WeaponConfig.cs` 的 6 个 `ModOptionsRegistry.Register` 改为 `TryRegister` 逐项 try/catch 隔离：
  已核对 `ModOptionsRegistry.Register` 首行是 `ContentReloadSession.AssertNotActive`
  （反编译 `ModOptionsRegistry.cs:27-29`），逐项隔离避免整个 Config 构造失败导致 `Settings=null`。
- 上一轮玩法审查修掉的「键位未就绪被永久标记已注册 / 改键不持久化」是这条链路上的 bug，
  不是「未使用官方 API」。

### 配置 ✅
- `Core/WeaponConfig.cs`：`Config.Bind` 单一来源 + `ModOptionsRegistry.Register` 双写，
  6 项（EnableMod / DebugLogging / WorldLootEnabled / SpawnFrequencyMultiplier /
  VerboseLootLog）。goal round 5 已移除 `Advanced.EnableOfficialRegistration` 回退开关。

### 战利池 ✅
- `Framework/LootTuning.cs:312` `TryRegisterWithFrequency` 走公开
  `ItemRegistry.Register(string, ItemInfo, Sprite, float)` 重载，保留小数频率；
  旧版 int 回退已改为概率 roll（玩法审查 L11）。
- `WeaponLootMath.ResolveSpawnFrequency` 处理 NaN/Inf 收敛为 0。

### 存档 ✅（此前误判为未完成）
- `Integration/WeaponCUCoreLibMode.cs`：`SaveRegistry.RegisterItemProvider("cutarkovweapon.item.v3", ...)`（W5 起旧 key `cutarkovweapon.runtime` 不再注册）。
- `Integration/WeaponItemSaveProvider.cs` 实现官方 `IItemSaveProvider`（`Capture`/`Restore`/`GetVersion`）。
- schema 版本策略已随 W5 关闭：换新 key 后旧档不再读取，payload 改为全量写入、读档整体覆盖。

### 配方 ✅ 已接入（goal round 4：增量 + 兜底 + 可回退）
- `Framework/RecipePatch.cs` 的 4 个 add 路径（`AddRecipe` / `AddArmorRecipe` /
  `AddRepairRecipe` / `sugarwater` 直写）在 `recipes.Add(recipe)` 之后统一调
  `RegisterOfficial(recipe, resultId)` → `RecipeRegistry.Register(recipe)`。
- **保留旧路径**：原 `recipe.index = recipes.Count; recipes.Add(recipe);` 与 `LogInfo`
  完全保留，`_recipesAdded` 重入守卫不变。已核对增量接入安全：
  - `RecipeRegistry.Register`（反编译 `RecipeRegistry.cs:34-66`）**无** `AssertNotActive`，
    按 `BuildRecipeKey` 用 `RegisteredRecipeKeys` 去重，`RecipeOwners.Assign` 记 owner 归属；
  - `InjectSingleRecipe`（`:100-129`）先查 `InjectedRecipeKeys`，再查
    `Recipes.recipes.Any(existing => same key)` → 我们已手工 add 的配方会被**跳过**，不会重复注入；
  - `NormalizeRecipeIngredients`（`:226-245`）只做 `items ??= new List`、修剪 `result.id` /
    `specificId` 并置 `specific=true`，对已正确构造的配方无副作用。
- **未使用 `BeginOwnerRegistration`**：`Register` 内部 owner 取自
  `ContentReloadSession.ResolveAmbientOwnerId()`（`RecipeRegistry.cs:61`），不读
  `ActiveOwnerId` scope，因此包 scope 对配方归属无效，避免误导。
- **逐项隔离**：`RegisterOfficial` 每次调用单独 try/catch，单次失败只记 Warning，
  不影响其余约 50 条配方。
- **旧路径已移除**：goal round 5 按「不用保留旧路径」删除了 `EnableOfficialRecipes` 开关，
  `RecipeRegistry.Register` 为唯一官方注册路径；`recipes.Add` 作为**确定生效的配方数据源**保留
  （官方 `InjectSingleRecipe` 的 `ValidateRecipeReferences(..., deferVanillaValidation: false)`
  对自定义 result/ingredient id 有严格校验，静态无法确认全部通过，删除会让约 50 条配方有消失风险）。
- 仍未静态确认：`ValidateRecipeReferences` 对自定义 ingredient id 的判定。若官方拒绝，
  会打 LogError 并静默跳过官方注册，但原 Postfix 路径仍生效、玩法不变，可用开关关闭。

### 多人 ⚠️ 部分（需实机双端日志）
- `Framework/WeaponMpSync.cs` 用 `MultiplayerApi.RegisterServerHandler/RegisterClientHandler` 注册
  legacy 通道，但 `Framework/TogetherMpTransport.cs` 仍反射 Together 私有类型
  （`Together.Multiplayer` / `Net` / `ServerMain` / `ScavPlayer` / `MyLiteNetLibExtensions`），
  且 `WeaponMpSync.Register()` 在 Awake 一次性判定 `IsTogetherInstalled` 二选一。
- `Core/WeaponSync.cs`（`SyncEnvelope v3` 单通道 + 主机权威 + 版本丢弃）基础设施已就绪但
  **运行时 0 调用点**。
- 玩法审查 `R1/R2/R3/R5/R6/R7/R23/R24` 共 8 条属于这条链路，全部登记为
  「需实机双端日志」，`docs/GAMEPLAY_AUDIT.md` 有完整清单。
  **在没有双端日志前不猜改联机语义**（医疗 v0.5.0 AUDIT 第三节对同类问题也是同样处理）。

---

## 依赖收敛现状（objective 的「收敛对 MedicalMod 的依赖」）

`Core/` 17 个文件**零依赖** `CUTarkovMedicalMod`（静态规则锁定）。
goal round 5 按「不用保留旧路径」把权威判定门面**全量直接替换**为自带
`Core/WeaponExecution`（24 文件 / 97 处），不保留医疗门面调用或兼容双轨。
生产代码中仍保留的兼容扩展点（与医疗 v0.5.0 自身保留 `I18n` 一致）：

| 符号 | 文件数 | 说明 |
|---|---|---|
| `using CUTarkovMedicalMod.Framework` | 198 | 主要是 `MedicalGrantRequest` |
| `MedicalGrantRequest` | 182 | 所有 `ConfigureSpawnedItem(Item, MedicalGrantRequest)` 签名 |
| `KrokMpHelper.*` | 0 | ✅ 已全量收敛到 `Core/WeaponExecution`（语义逐方法对齐） |
| `ConsoleSpawnPatch.*` | 9 | `CustomItemPrefabs` / `ExternalItemConfigurer` / `ConfigureCustomItem` |
| `ItemI18nRegistry.*` | 1 | 本地化兜底 |
| `HoverDescriptionHelper.*` | 1 | 悬停描述 |
| `I18n.RegisterExternalLangDir` / `I18n.Count` | 1（`Plugin.cs`） | 武器 `Lang/` 目录注入与启动汇总计数 |

**为何未彻底移除**：`ConsoleSpawnPatch.ExternalItemConfigurer` 是医疗侧的 internal 字段，
类型固定为 `Func<Item, MedicalGrantRequest, bool>`；在「MedicalMod 保持不动」的约束下，
要把 182 个 `MedicalGrantRequest` 换掉必须同时改医疗侧类型，或让 WeaponMod 完全另建配置回调链
并自行 patch 控制台生成。这属于 P2 的解耦工程，且涉及运行时行为，需实机日志后再动。
当前状态是**显著收敛**（Core 完全自带、219 条物品表/图标/注册/本地化/配置/键位/存档均已自带或走官方），
而非零依赖。

---

## 验证

| 项 | 结果 |
|---|---|
| `dotnet build CUTarkovWeaponMod.csproj -c Release` | 0 Error / 284 Warning（既有 nullable） |
| `tests/CUTarkovWeaponMod.Tests` | 39 passed / 0 failed |
| `tests/CUTarkovWeaponMod.Integration` | 16 passed / 0 failed / 1 skipped（真实 DLL 契约校验，含 `ConsoleCommandRegistry` / `Command.Action` / `SaveRestoreContext` 构造签名） |
| `git diff --check` | clean |

**边界**：以上均为静态 + 编译 + 程序集契约校验。Harmony 补丁实际安装/执行顺序、
`Item.SetupItems` 两个 Postfix 的先后、ContentReload 时序、联机双端往返、UI 观感与掉落 roll
仍需实机日志，见 `CHANGELOG.md` v2.1.0「必须实机确认」清单与
`docs/REGISTRATION_TIMING_AUDIT.md` §5 回退判据。
