# Casualties: Unknown - Tarkov-Style Weapon Mod

> `未知伤亡（Casualties: Unknown）：塔科夫武器模组`
>
> **v3.0.0** — 目标环境：游戏 **v1.0.2** / Unity 2022.3.62 / BepInEx 5.4.23.5 /
> CUCoreLib **1.1** / Together-CasualtiesMP **5.5.5** / HarmonyX **2.9**

一个为 **Casualties: Unknown** 开发的 BepInEx 模组，将《逃离塔科夫》中的自定义枪械、弹药、弹匣、近战武器、护甲装备、头盔、背包及完整武器系统引入游戏。

> **依赖：** 本模组只硬依赖 [CUCoreLib](https://github.com/hmm1313133/CUCoreLib)（v1.1）。
> v3.0.0（W1）起已去掉对 [CUTarkovMedicalMod](https://github.com/hmm1313133/CUTarkovMedicalMod) 的硬依赖，两个 mod 可以单独安装；
> 只有蓝区掉落会在检测到医疗 mod 时才掉医疗物品。
> v2.1.0 起按医疗 mod v0.5.0 的 `Core/` 契约做架构对齐（单一物品表、官方 Registry、启动阶段化与自检、静态回归测试库）；
> 详见 `CHANGELOG.md`、`docs/ITEM_SPEC_AUDIT.md`、`docs/REGISTRATION_TIMING_AUDIT.md`、`docs/REWRITE_PLAN_V3.md`。

> **完整数值表：** 枪械、弹药、弹匣、配件、护甲、头盔、背包等详细数值请参阅同目录 `ITEMS.md`。

## 更新日志

### v3.0.0（重写分支 `rewrite/v3`，完整清单见 `CHANGELOG.md` / `docs/REWRITE_PLAN_V3.md`）

- W1 去掉医疗 mod 硬依赖；W2 219 个物品数据化并一次性注册；W3 配件规则表化。
- W4 联机分层：单一 Together 传输、回调角色判定、装卸配件 / 装匣 / 卸弹走主机权威；
  开火发射源收敛（修复单机主机局「两条弹道、两条都算伤害」）。
- W5 存档补齐：存档 key 换成 `cutarkovweapon.item.v3`（旧档只警告不报错），payload 全量写入、读档整体覆盖；
  掉落记录改为世界状态 `Runtime/Simulation/WorldDropLedger`。
- 防弹加强钢减伤改为承受 25% 伤害（审计 L13）；护木前提提示与规则同源（G8）。
- **联机与存档语义尚未做双端实机验证**，验收清单见 `docs/REWRITE_PLAN_V3.md`。

### v2.1.0（架构对齐，完整清单见 `CHANGELOG.md`）

- 新增 `Core/`：`WeaponItemSpec` 219 条单一物品表、官方 `AssetLoader`/`LocaleRegistry`/`ModOptionsRegistry` 门面、
  `SyncEnvelope v3`、`WeaponExecution` 单一权威、`WeaponDiagnostics` 启动自检。
- `Plugin.cs` 改为 `Run(stage, action)` 阶段隔离 + `PatchAllIsolated` 逐类安装。
- 修复 P0 确定性断供（`<Stats>k__BackingField` 反射、`ConfigureCustomItem` 可见性）、
  3 处漏 `SetTags()`、空 catch、`ContentReload` 断言隔离与地堡注册幂等。
- 新增 `tests/` 静态回归测试库（39 条，纯逻辑 Link 生产源码）。
- 物品 id/prefab 清单收敛到 `WeaponItems.All`，图标链路收敛到 `WeaponAssets`（PNG IHDR 反算 PPU）。

### 工作区改动（未发布，基于 v2.0.0.2）

**正确性**
- 修复枪管/枪口火光坐标累加（读档后弹道起点偏移、可隔墙命中）：新增 `GunBarrelOffset`，11 把枪改为幂等赋值。
- 修复直供枪（SKS / MP133 / MP153）世界生成恒 0 发。
- 修复红区子弹箱在换层/退场时自动开启（凭空生成 2 盒满弹）。
- 联机服务端输入校验：配件/弹药 id 白名单、`Remove` 返回值校验、弹种校验、回放防护、距离/NaN 回落、`ft/mc/rm` 夹取。
- 存档：新增 `feedType` / `magCapacity` 并夹取，修复 SKS 装 A5 弹匣读档退回直供、`roundsInMag` 越界。
- `ClientFullState` 不再每 3 秒重置战术灯；`fs` 改为全字段下发，并为"状态归零"的枪补发一次。

**刷率**
- 移除"每个容器 7 次独立判定 + 尸体追加 + 医疗箱额外护甲"的叠加掉落，改为原版战利池注入（份额与权重见"世界生成"章节）。
- 组内权重沿用调整前的表，稀有度手感不变。

**性能**
- 新增 `AudioClipCache` / `MedAudioCache`：WAV 在主菜单阶段预加载，26 处主线程自旋解码改为查表。
- 战利品生成日志改为 `VerboseLootLog` 开关（默认关闭）。
- 移除 `ScopeZoomPatch` 与 MBSS 双槽位补丁的重复挂载；倍镜只在目标值变化时写 `cam.zoomTime`。
- `AimSystem` 缓存改用实例 ID 键；`ItemLootPool.RandomFromPool` 去掉每次调用时的 LINQ 分配。
- 医疗模组的两个 `BuildingEntity.Update` 前缀合并为一个。

**瞄准 / 精度重平衡（玩家反馈：开镜太久、精度太低）**
- 基础开镜时间整体下调：AKM/M4A1 1.6s → **0.55s**，SKS 1.6s → 0.55s，RPD 2.5s → 0.85s，AXMC 2.0s → 0.90s，DVL-10 1.3s → 0.75s，手枪 0.5s → 0.35s。
- 配件开镜影响压缩：正向 ×0.35、负向 ×0.50；最终开镜时间夹紧在 **0.30~1.00s**，不再出现 3~4 秒开镜。
- 标准弹匣（AKM/M4A1 30 发）不再增加开镜时间；只有弹鼓/加长弹匣保留 +0.05~+0.25s 惩罚。
- 开镜满进度新增 **×0.50~×0.70** 的精度倍率（旧版 ×1.0，开镜只取消腰射惩罚）；散布收敛改为 ease-out，前 50% 开镜时间拿到约 75% 精度。
- 腰射散布整体收窄（AKM 0.50→0.24、M4A1 0.45→0.22、RPD 0.66→0.30、AXMC 0.75→0.42）。
- 消音器/制退器不再降低精准度（原 NT-4/SAKER/DTK-4M/DTKP/Hexagon 系列 -1%~-5% 已移除）。
- 准星间距改为使用「当前实际散布」（含配件散布乘算），不再只显示裸枪散布；悬停面板新增「开镜精度」。

**安全**
- 删除自动更新器的下载/解压/覆盖/重启链路，只保留版本检查与"下载页"按钮。

**医疗模组（同批修改）**
- 删除每层在玩家脚边白送 1~4 件医疗物品。
- Grizzly 消毒修正为每整圈 10 秒（原实现每次回调 +20s，即每圈 +360s）。
- M.U.L.E. 意识抑制改为反射 `Body.consciousness`（原字段名错误导致完全失效）。
- `Eff` 存档表补齐 P22 / 3B-TG 控制器并加启动自检；移除无效的 `procoagulant` 条目。


### v2.0.0.2

> **CUCoreLib 1.0.4 / 1.0.5 适配版**，建议所有用户更新（尤其是已经升级 CUCoreLib 的玩家）。

- **贴图修复**：弹匣/子弹背包与世界贴图错误、枪械背包预览错乱（CUCoreLib 1.0.4+ 把空图标当"缺图"写入占位图）；护甲插板、10 种弹药盒、TEP-300 / ProFlex DX5 耳塞贴图补齐。
- **生成物修复**：控制台 / 刷物品终端 / 读档生成的枪械不能开火、弹药盒取不出子弹（CUCoreLib 会清空武器模板，注入顺序已调整）。
- **背包预览跟随配件与弹匣状态**：装弹鼓/护木/消音后图标同步变化；空枪显示**无弹匣**贴图。
- **数值与文案修正**：卡壳率公式方向写反；10 件格洛克物品名显示为乱码 key；AA12 / Glock17 / P90 / RPD 伤害、TEP-300 续航、消音器与 6 件枪口配件效果、格洛克加长弹匣口径、尸体与空投舱掉落概率。
- **本次调整**：霰弹枪（MP133 / MP153 / AA12）暂时不能安装任何配件；全部配件重量统一为 **0.1**；单倍镜瞄准时间 MRS **−0.1s** / 553 **−0.2s** / DP·ACRO P-1 **−0.15s**。
- **联机与性能**：退弹被重复执行、装弹匣后地上多出弹匣、专用服务器不同步等已修；枪械音效不再每次生成都重新解码，读档只重建一次贴图。
- **健壮性**：CUCoreLib 的"严格热重载"会让部分注册 API 抛异常，物品注册与 `Item.SetupItems` 回调均已隔离异常，避免 Harmony 补丁整体失效。

### v2.0.0.1

- **修复 M4 加长枪管未装护木时仍能"打出弹道"**：原先只在 `GunScript.Fire` 拦截，膛内实弹会在拉栓时被当作实弹退出（带初速飞出、可造成撞击伤害）。现改为在 `GunScript.Update` 直接吞掉扳机（无扳机声/火光/弹道/后坐/耗弹），并在枪械 UI 提示「需先安装护木才能开火」；自伤/自杀流程不再被误拦。
- **修复 EXFIL 头盔无法安装夜视仪**：`NightVisionController` 的头盔白名单缺 `exfil`，与三款夜视仪自身的放行规则取交集后被拦下。现白名单集中为「普通夜视仪：6B47/Calman/FAST MT/TK Fast MT/EXFIL」「GPNVG-18 / PVS-31A：Calman/FAST MT/TK Fast MT/EXFIL（不含 6B47）」，三款夜视仪说明文本与 README/ITEMS 同步更新。
- **钥匙卡刷新规则调整**：三种钥匙卡改为**只在尸体旁刷新、各自独立 1%**（原先物资箱 Blue Area 4.5% + 武器室 7%、尸体武器室 2.8%），并新增 **每局开局每位玩家直接获得 3 张钥匙卡**（武器室 / Blue Area / Red Area 各一张；读取存档继续游戏不补发）。
- **武器物资箱掉落调整**：大型武器箱改为 **必掉 1 把随机枪**（原 30%），并新增**同箱去重**（同一次开箱内不会重复掉落同一件物品）。
- **夜视仪续航文本修正**：PVS-14 描述由 6 分钟改为 10 分钟（与代码 `1/600` 一致），GPNVG-18 补上 6 分钟说明。

### v2.0.0.0

- **独立 `vanillablock` 控制台命令**：替代原 `spawn vanilla_on/off`，不再依附于 spawn 命令
  - `vanillablock list`：显示全局开关与每个原版物品的当前拦截状态
  - `vanillablock on` / `vanillablock off`：全局开启/关闭原版物品拦截（清空单独覆盖）
  - `vanillablock [物品名] true/false`：单独强制拦截/放行指定物品（优先于全局开关）
  - 支持 Tab 自动补全（子命令 + 物品ID + true/false）；多人游戏需确保两人的设置一致，否则会存在同步异常。
- **多人配件/弹匣/战术灯同步**：
  - 配件安装/卸下通过 KrokMP 原始消息通道双向同步，不再依赖 CUCoreLib MultiplayerBridge 的兼容性
  - 客户端与主机之间可互相看到改装结果
  - 自定义弹匣 `currentMagId` 同步，主机装弹匣后客户端不再显示默认贴图/空弹匣
  - 战术手电/激光档位状态同步，他人能看到持枪者的灯光/激光
  - 主机每 3 秒广播全量枪械状态，重连/后加入玩家也能恢复改装、弹匣、配件电量
- **存档保存扩展**：存档通过 CUCoreLib 保存配件列表、当前弹匣、弹匣内子弹、战术灯/瞄具电量、无电池标记
- **武器配件地堡/物资区扩展**：Weapon Area、Blue Area、Red Area 三类刷卡地堡，内含武器箱/医疗物资/高级装备/弹药箱
- **快捷键**：拉栓 / 卸弹匣回归原版设计（仅 marksman，原版 `marksmanrack` E / `marksmanunload` G）；本模组只保留「检视弹药」（默认 C，可改键）与瞄具/战术灯切换键
- **配件生态扩展**：Leatherman 工具钳、Magpul MOE AKM 护木、TDI AKM-L 护木、Dynacomp、DTK-1、AKM/M4/SKS/Glock/P90/UMP 多系列配件与视觉叠加
- **大量数值平衡与修复**：配件数值、瞄准速度、弹匣价值、世界生成、多人同步与存档等，详见 `CHANGELOG.md`

### v1.2.1.0

- **新增 Ops-Core FAST 护目罩 / 多重打击防弹面罩**：仅可安装在 FAST MT 系头盔，提供减伤与失明/下颚免疫
- **Rys-T 头部保护机制**：45% 免疫下颚脱位、50% 免疫下颚缺失/毁容、75% 免疫眼部失明
- **卡壳概率公式重做**：多段式线性映射（100%~80% 耐久：0%~0.5% 卡壳率 ~ 20%~0%：30%~60%），潮湿不再影响卡壳率
- **枪械伤害调整**：RPD 生物伤 87→100、AA-12 单弹丸 44→41、P90 45→50、格洛克17 50→32
- **EXFIL 头盔加入夜视仪兼容列表**
- **摘盔掉落面罩**：摘下 FAST MT 系头盔时面罩自动掉落
- **修复食物箱刷煮方便面 / 失明免疫体感低于数值**

### v1.2.0.7

- **新增 AA-12 自动霰弹枪**：MPS Auto Assault-12 Gen 1，12g 口径，全自动，20 发弹鼓，8 弹丸散布
- **枪械价值调整**：批量更新 15 把枪械和 2 把近战武器的价值
- **背包/弹挂衰减改为移动时衰减**：21 件背包/弹挂的衰减条件改为仅穿戴且移动时衰减（NoDecayWhenNotWorn | NoDecayWhenStill）
- **修复食物箱生成煮熟方便面**：食物箱不再错误生成隐藏的合成中间物品
- **修复 AA-12 装填/卸下弹匣问题**：基础预制体从 shotgun 改为 rifle，原生继承 feedType=Mag
- **AA-12 枪口/枪管位置微调**

### v1.2.0.5

- **夜视仪键位可配置**：NVG 开关键从硬编码 N 改为游戏 Settings → Input 可改键
- **弹匣价值差异化**：按容量计价（7发=11 ~ 100发=50），不再统一为 2
- **弹匣默认空弹**：合成产出 0 发，世界生成随机装弹
- **子弹价值调整**：.338 UCW / .50 AE 铜弹 value 1→2
- **AKM 图标 pivot 微调**：手持位置修正
- **MP133/MP153 贴图更新**
- **语言切换修复**：I18nRegistry 改用 CaptureItemInfo 确保翻译正确刷新

### v1.2.0

- **食物系统**：新增 11 种食物（军用饼干、黑麦面包块、士力架能量棒、塔克肉干、Alyonka 巧克力棒、一包糖、Iskra/MRE 单兵口粮、豌豆罐头、方便面、煮熟方便面）+ 糖水液体 + TK Fast MT 头盔仿制品
- **弹挂甲双向锁定**：修复先穿弹挂再穿弹挂甲可同时穿戴的问题
- **头盔减伤调整**：所有头盔减伤 +25 个百分点
- **cangetwet 清理**：移除所有非枪械物品的 cangetwet 标签
- **食物使用原版战利池生成**
- **修复 item.cont/item.battery 绑定缺失**：35 件物品耐久条/电池卸下异常
- **修复 NVG/耳机卸下后拖拽冻结**：添加 WornSprite
- **修复夜视仪换层后增亮/overlay 消失**
- **修复多人模式客户端无法穿戴夜视仪/耳机**
- **修复食物多次使用耐久异常**
- **合成配方翻译注入**：合成界面正确显示自定义物品名称和描述

### v1.1.5

- **战术耳塞系统**：新增 2 件入耳式电子防护耳机（TEP-300 / ProFlex DX5），使用全新 `ear` 槽位，与头盔/夜视仪可同时穿戴。有电时提供听力损伤降低、听距增强、主动降噪；无电时听距缩小、环境音量降低。减轻声波炮视觉/听觉影响。
- **防弹插板世界生成**：物资箱 10% 概率生成插板（70% 普通 / 30% 高级）
- **尸体生成上限提升**：从最多 1 种改为最多 2 种不同类型物品
- **商人售卖自定义物品**：每类型最多 1 件
- **弹挂甲双向锁定**：修复先穿弹挂再穿弹挂甲可同时穿戴的问题
- **cangetwet 清理**：移除所有非枪械物品的 cangetwet 标签
- **近战属性调整**：冰镐 hammering 50、战术剑 cutting 70
- **手枪图标统一**：Glock17/USP 大小和持枪位置与 Deagle 一致
- **合成配方分类**：护甲修复->材料栏、弹匣合成->实用物品栏
- **修复 item.cont 绑定**：30 件容器物品耐久条不随重量变化、衰减时间显示异常
- **修复 item.battery 绑定**：5 件电池物品无法卸下电池
- **修复世界生成链式反应**：自定义物品的 Container.Awake 触发更多物品生成
- **修复 VSS 被原版战利池生成**
- **修复所有自定义物品被原版战利池双重生成**
- **修复原版背包出现在合成列表**

### v1.1.2

- **帧率优化**：注释 71 个空 Harmony Postfix 补丁（ItemHoverDescription），消除每帧 83 次空调用开销
- **夜视仪性能优化**：缓存 NVG 引用和耗电率（每 30 帧刷新），预创建 4 张噪声 Sprite 轮换替代每帧 GetPixels/SetPixels/Apply，消除 GC 数组分配
- **瞄准镜性能优化**：ScopeZoomPatch 先检查手持物品，仅持 AXMC 时才查询穿戴物品
- **护甲耐久性能优化**：ArmorConditionPatch 添加快速路径，耐久归零时跳过 GetLimbWearables 遍历
- **移除耐久百分比显示**：新增 FullNameConditionPatch 拦截 Item.get_fullName，移除游戏原生的 (XX%) 耐久后缀（游戏原生行为，非模组添加）
- **MBSS 世界体积修复**：RegisterWithCUCoreLib 补充 customInfo.Icon 赋值，并设置 SpriteScale=3.75f 补偿 PPU 差异（MBSS PPU=22.5 vs 其他装备 PPU=6）
- **VSS 枪口火光禁用**：整体式消音器不应有枪口火光，禁用 muzzleParticle
- **背包衰减修复**：Pilgrim/SsoAttack2/6SH118 在 EnsureRegisteredInItemTable 中补充 rotSpeed/decayMinutes/decayInfo，修复存档加载后不显示衰减倒计时
- **cangetwet 标签清理**：移除 23 件防弹衣和 2 件近战武器的 cangetwet tag（护甲/近战不应被浸湿损坏）

### v1.1.1

- **夜视仪电池修复**：存档加载后 BatteryItem 组件丢失导致无法开启，现动态补上并用 condition 直接判断电量
- **语言切换修复**：新增 I18nRefreshPatch，悬停时刷新 ItemInfo 本地化文本；移除 18 个文件中缓存的 marker.displayName
- **背包可撕裂属性**：为 11 个背包添加 rippable tag，CraftingQuality amount 匹配各背包的 WearableHitDurabilityLossMultiplier（5~10）
- **背包衰减修复**：设置 decayMinutes 修复 UI 剩余时间显示错误；在 ConfigureSpawnedItem 中重新设置 rotSpeed/decayInfo/decayMinutes
- **背包 Container 修复**：在 ConfigureSpawnedItem 中确保 Container 组件正确配置，耐久条长度显示容量、颜色显示耐久
- **贴图修复**：12 项文件名不匹配/缺失（mysteryranch2day、daypack、ssoattack2、6b47、lk3f、partizan、pilgrim、readypack、trigger.wav 等）
- **重量调整**：M-2 战术剑 1.3u->0.8u，Red Rebel 冰镐 1.1u->1.0u
- **SFMP 背包容量**：14u->10u
- **6B516 down 贴图**：改为透明占位（6B516 非头盔）
- **Bug 修复**：夜视仪噪声纹理损坏、USP 弹匣 tags、7 个弹匣悬停补丁、维修套件耐久归零销毁、退弹日志、路径回退、RecipePatch 日志

### v1.1.0

- **夜视仪系统**：新增 3 件塔科夫风格夜视仪
  - GPNVG-18 四目全景夜视仪、PVS-14 单目夜视仪、PVS-31A 双目夜视仪
  - 需佩戴兼容头盔（FAST MT / Galvion Calman / 6B47）后按 N 键开关
  - GPNVG-18 / PVS-31A 不兼容 6B47 头盔，PVS-14 兼容全部三款
  - 开关音效、暗角遮挡修复（sortingOrder=-1）、噪声纹理独立工作副本
  - 世界生成：物资箱 10%、空投胶囊 10%、空投舱 8%（PVS-14 权重 70% / GPNVG-18 30%）
- **VSS "绞丝机" 特种狙击步枪**：新增 9x39 全自动消音狙击步枪
  - 整体式消音器（响度 0.32）、30 发弹匣、动物伤害 105、结构伤害 88
  - 专用 VSS 弹匣（30 发，配方同 AKM 弹匣）+ 9x39mm SP-5 特种弹药
  - 枪械/弹匣/子弹不在世界生成，仅可通过合成或控制台获取
- **武器维修套件**：新增消耗型修理工具
  - 可使用 4 次，每次将手持枪械耐久回满，消耗 1/4 套件耐久
  - 重量 8.5u（随耐久消耗减少），价值 52
  - 世界生成：物资箱 7%、空投胶囊 12%、尸体 3%、崩溃舱 1%
- **枪械耐久消耗调整**：所有 15 把枪械耐久消耗提高 0.2
- **SFMP 背包容量调整**：6LBT-2670 容量从 14u 调整为 10u
- **贴图修复**：修复 12 个贴图文件名不匹配/缺失问题
  - mysteryranch2day、daypack、ssoattack2、6b47、lk3f、partizan、pilgrim、readypack
  - 6b516_down（改为透明占位）、deagle/glock/usp magout、trigger.wav 音效文件
- **Bug 修复**：
  - 夜视仪噪声纹理原地修改损坏问题
  - USP 弹匣 tags 错误（cangetwet -> belttool）
  - 7 种弹匣缺少悬停描述补丁
  - 维修套件耐久归零不销毁问题
  - 退弹日志显示 0 发问题
  - 夜视仪路径回退值为空字符串

- **背包系统**：新增 11 件塔科夫风格背包
  - 小型背包（LK 3F、Ready Pack、Scav 背包、Day Pack、Berkut、Mystery Ranch 2日）
  - 中型背包（Partizan、Pilgrim、SSO Attack 2）
  - 大型背包（6SH118 突击背包、6LBT-2670 SFMP 医物包）
  - CUCoreLib 集成：WornSprite 穿戴外观 + Container 容器属性 + 重量减免
  - 6LBT-2670 SFMP：从原版 medkit 复制 tagRestriction，仅允许医疗物品放入
  - 6SH118/6LBT-2670：约7小时时间衰减损坏
  - 世界生成：物资箱 13%(1~2个)、空投胶囊 16%、空投舱 6%、尸体 3%
  - 加权随机（低价值=高权重）
- **头盔系统**：新增 6 件塔科夫风格防弹头盔
  - SSh-68 钢盔、6B47 Ratnik-BSh、Galvion 凯门鳄、Team Wendy EXFIL、Highcom ULACH IIIA、Rys-T
  - CUCoreLib 集成：WornSprite 穿戴外观（hat 槽位）
  - 世界生成：物资箱 17%、空投舱 20%、空投胶囊 17%(1~2个)、尸体 5%
  - 加权随机（低价值=高权重）
- **护甲/装备系统**：新增 30+ 件塔科夫风格护甲与胸挂装备
  - 防弹背心（PACA、MF-UN、DRD、THOR、Trooper、6B13、HPC、Gzhel-K、Redut-T5、Slick、HGrid、6B43）
  - 插板胸挂（MBSS、TV-115、TV-110、SP PC V2、MK4A、Siege-R、6B5-16、TT SK、AVS TE、LV-119、6B45）
  - 战术胸挂（IDEA、Bank Robber、Type 56、WT chest rig、LBCR、Commando、Umka、BlackRock）
  - 防弹插板（普通插板、高级插板），用于护甲修复
  - 护甲耐久系统：减伤公式 `1/(1+wearableArmor)`，耐久归零后不再提供减伤（ArmorConditionPatch 修复）
  - 多部位防护：Redut-T5 覆盖胸腔/背部/手臂/大腿（MultiWornSprites）
  - 双槽位锁定：插板胸挂同时占用 outertorso + bandolier 槽位（11 件支持）
  - 时间衰减：购物袋胸挂（IDEA）穿戴约4小时后损坏
  - 合成系统：7 件护甲可合成 + 23 件护甲可用插板修复
  - CUCoreLib 集成：WornSprite 穿戴外观 + Container 容器属性 + ItemRegistry 注册
  - 中/英双语翻译
- **枪械重量调整**：所有 13 把枪械重量降低约15%，最重 RPD 限制在 6.0u
- **世界生成概率调整**：
  - 物资箱护甲/弹挂 32% → 17%
  - 空投舱弹挂 24% → 25%
  - 尸体新增：7% 护甲/弹挂 + 5% 头盔 + 3% 背包
- **医疗背包过滤**：6LBT-2670 SFMP 从原版 medkit 预制体复制 tagRestriction，与原生医疗箱使用相同物品过滤逻辑
- **近战武器资产迁移**：近战武器图标从 `Framework/Assets/` 迁移到 `Framework/Assets/knife/` 子目录

### v1.0.3

- **CUCoreLib 硬依赖**：CUCoreLib 从软依赖升级为硬依赖，移除 Legacy 模式和工厂模式，简化集成层架构
- **KrokMP 多人联机兼容**：
  - 世界生成（物资箱/尸体/空投舱）仅主机执行，客户端通过 KrokMP 同步接收物品
  - 多人模式下卸弹/卸弹匣改为世界掉落（FreshItemDrop），避免物品进入主机背包
  - KrokMP 同步的枪械/弹匣/弹药正确显示自定义贴图（模板预创建时调用 ConfigureCustomItem）
  - 背包缩略图正确显示有/无弹匣差分（不传 icon 给 ItemRegistry，回退到 sr.sprite）
- **控制台补全修复**：`Command.argAutofill` 类型修正为 `Dictionary<int, List<string>>`，Legacy 模式下自定义物品出现在 spawn 补全
- **近战武器词条**：
  - Red Rebel 冰镐：切割 12 / 捶打 18 / backflip（背上竖立）/ cangetwet / tool
  - M-2 战术剑：切割 30 / 捶打 12 / backflip / cangetwet / tool
  - 悬停描述修复：不再覆盖游戏原生详细页面
- **弹匣调整**：所有弹匣价值统一为 2；UMP45 弹匣图标分辨率修正（48x120 -> 13x32）
- **移除空间音效同步**：因 KrokMP 同步机制限制，效果不理想，已移除

### v1.0.1

- 初始发布版本

## 功能概览

| 功能 | 说明 |
|------|------|
| 15 把自定义枪械 | 栓动狙击/半自动卡宾/全自动步枪/泵动霰弹枪/自动霰弹枪/手枪/冲锋枪/轻机枪/消音狙击 |
| 2 把近战武器 | Red Rebel 冰镐（攀爬+切割+捶打）、M-2 战术剑（切割+捶打），附带挥砍音效 |
| 3 件夜视仪 | GPNVG-18/PVS-14/PVS-31A，需兼容头盔，N键开关，开关音效 |
| 2 件战术耳机 | TEP-300 / ProFlex DX5，ear 槽位，听力保护、听距增强与主动降噪 |
| 2 件 FAST 面罩 | Ops-Core 护目罩/多重打击防弹面罩，眼部防护与失明/下颚免疫 |
| 枪械配件系统 | 护木/制退器/激光/手电等配件，工具钳安装校验与配件前提机制，局部叠加视觉 |
| 武器维修套件 | 可用4次，修理手持枪械至满耐久，重量随耐久减少 |
| 12 件防弹背心 | PACA~6B43，含减伤系统、耐久修复、多部位防护 |
| 11 件插板胸挂 | MBSS~6B45，双槽位锁定（outertorso+bandolier），减伤+储物 |
| 8 件战术胸挂 | IDEA~BlackRock，仅储物，部分有时间衰减 |
| 6 件防弹头盔 | SSh-68~Rys-T，hat 槽位，减伤防护 |
| 11 件背包 | LK 3F~6SH118，back 槽位，容量 4.4~14.2u，重量减免 |
| 11 种食物 | 军用饼干~煮熟方便面，使用原版战利池生成 |
| 2 种防弹插板 | 普通/高级，用于护甲修复 |
| 10 种自定义弹药 | 每把枪对应专属口径弹药，通过口径系统强制隔离 |
| 17 个自定义弹匣/弹鼓 | 弹匣供弹枪械的专属弹匣/弹鼓，可合成、世界生成 |
| 口径隔离系统 | 三层 Harmony 补丁防止跨口径装弹 |
| 战利池注入 | 按固定份额进入原版战利池，组内沿用调整前权重（手枪多于 AXMC、PACA 多于 6B43） |
| 近战战利池 | 占 utility 分类的一部分（Red Rebel 40% / M-2 60%） |
| 加权装备生成 | 护甲/胸挂/头盔/背包按价值反比加权随机，低价值=高权重 |
| 武器配件地堡 | 实验室风格地堡（Weapon Area / Blue Area / Red Area），门禁刷卡进入，武器箱/医疗/高级装备/弹药箱 |
| 枪械音效 | 每把枪有独立的开火/拉栓/闭栓/装弹匣/卸弹匣音效 |
| 合成系统 | 弹药 + 弹匣可通过合成配方制作；7 件护甲可合成，23 件护甲可用插板修复 |
| 原版武器替换 | 封禁原版武器/弹药/弹匣，替换为自定义武器系统；`vanillablock` 命令支持全局开关与单物品覆盖 |
| AXMC 瞄准镜 | AXMC 狙击步枪装备时扩展视野范围 |
| UMP45 消音器 | UMP45 内置消音器，噪音仅 0.2，禁用枪口火光 |
| 控制台 Spawn | 控制台 `spawn` 命令支持所有自定义物品 ID |
| 原版物品开关 | `vanillablock` 独立命令切换原版武器生成/合成/交易（支持单物品覆盖） |
| 多语言支持 | 中/英双语，通过医疗模组的 I18n 系统加载 |
| KrokMP 多人兼容 | 世界生成仅主机执行，卸弹/卸弹匣世界掉落；全量状态同步（配件/弹匣/电量/战术灯档位） |

## 控制台命令

| 命令 | 说明 |
|------|------|
| `spawn [itemKey]` | 生成指定物品（支持 Tab 自动补全原生物品） |
| `vanillablock list` | 显示全局开关与每个原版物品的当前拦截状态 |
| `vanillablock on` / `vanillablock off` | 全局启用/禁用原版武器/弹药/弹匣拦截（清空单独覆盖） |
| `vanillablock [物品名] true/false` | 单独强制拦截/放行指定物品（优先于全局开关） |
| `weapondiag [组]` | 实机自检：只读触发注册/图标/配方/键位/翻译/多人/存档/地堡/启动检查，输出日志并落盘报告（详见下方） |
| `weapontest [用例]` | 交互触发（**有副作用**）：生成物品、发测试同步消息、装配件链、存档 Capture/Restore、键位重试、地堡二次注册（详见下方） |

### 实机自检：`weapondiag`

静态验证（编译 / 静态回归 / 真实程序集契约）覆盖不到运行时事实。开始游戏、进入世界后，
在游戏内控制台输入：

```
weapondiag                 # 跑全部 9 组（也可写 weapondiag all）
weapondiag icons           # 只跑某一组
weapondiag help            # 列出全部组
```

**输出**：

- BepInEx 日志每行 `[WeaponDiag] [组] key=value`，在 `LogOutput.log` 里直接 grep `WeaponDiag`；
- 游戏内控制台只显示摘要 + 报告文件绝对路径，不刷 219 条明细；
- 每次运行会在**插件 DLL 同目录**写一份 `weapondiag_<组>_<yyyyMMdd_HHmmss>.txt`，
  把这个文件发回来即可做实机核对。

**子命令与对应待验证项**：

| 组 | 触发的真实代码 | 对应之前登记为「需实机日志」的检查 |
|---|---|---|
| `items` | `ItemRegistry.GetRegisteredItemIds / TryGetItemInfo / TryGetCustomInfo` + `Item.GlobalItems` 内容校验 | 219 个 id 是否都进 `RegisteredItems`；`globalItems.withUseAction` / `withGunTag` / `sample.akm.useAction` / `tags` 是否完整（实机回归第 51 条 Critical 的复验点） |
| `icons` | `WeaponAssets.GetIcon`（AssetLoader + PPU）+ `ItemRegistry.TryGetIcon` | `No item icon was found` 是否归零；2 个插板图标是否仍为空；图标尺寸 |
| `recipes` | 扫 `Recipes.recipes` + 反射 `RecipeRegistry.RegisteredRecipes` | 二次进入 `SetUpRecipes` 是否翻倍；官方注册是否拒绝自定义材料 |
| `keybinds` | 5 个 `CurrentKey` getter + `Settings.settings` + `ModOptionsRegistry` | 改键重启是否保留；`Settings` 未就绪后能否重试注册 |
| `localize` | 219 条 `WeaponLocalization.Tr` + `LocaleRegistry` | EN↔中文切换文案是否即时刷新 |
| `multiplayer` | `WeaponExecution` / `MultiplayerApi` 各标志 + `WeaponMpSync`/`TogetherMpTransport` 静态状态 | 专用服务器权威判定；`IsTogetherInstalled` 晚加载；通道注册重试 |
| `save` | `SaveRegistry` provider 字典 | 读档 provider 是否注册；`ConfigureCustomItem` 找不到时的 warning |
| `bunkers` | 三个地堡的注册标志 | 双次 `Register()` 是否重复注册；防弹钢贴图缺失后能否重试 |
| `startup` | `WeaponDiagnostics.Issues` + `WeaponRegistrar` 状态 | 启动汇总 issues、Harmony 补丁安装数 |

**只读保证**：所有检查只调用 getter / 查询 / 图标加载（AssetLoader 带缓存），不生成物品、
不修改设置、不发联机消息、不改动地堡；静态回归规则锁定了这一点。

**注意**：`ConsoleCommandRegistry.Register` 在严格内容热重载会话期会抛
`ContentReloadSession.AssertNotActive`，注册失败时日志会有
`[WeaponCUCoreLib] WeaponDiagCommand.Register() failed`。若输入指令提示未知命令，
重启游戏（不要热重载）后再试。

### 交互触发：`weapontest`（有副作用）

`weapondiag` 只读，只能看状态；`weapontest` 会**主动跑到那些必须靠玩家动作才会执行的代码**。

> ⚠️ 请在**测试世界 / 测试存档**里使用。副作用：地面会多出 1~20 个自定义物品；
> 向服务器发 1 条 `t=bb` 测试消息（`bid=weapontest`）；二次调用三个地堡 `Register()`；
> `Restore` 会改刚生成那个 Item 的运行时字段（不改存档文件）。

```
weapontest help                  # 列出全部用例与副作用
weapontest spawn [id]            # 生成 1 个自定义物品（默认 akm）
weapontest spawnall [n]          # 批量生成前 n 个（1..20，默认 10）
weapontest sync                  # WeaponMpSync.Tick + 发 1 条测试消息
weapontest attach                # 生成枪+弹匣，触发 SuppressLocalInventoryDrop / ReportAttachInstall
weapontest ammo                  # 生成枪 + 预装满的弹匣 + 2 种子弹物品（验证上弹/开枪）
weapontest gun                   # 只读：导出场上自定义枪的 GunScript 状态
weapontest save                  # SaveProvider Capture + Restore
weapontest keybinds              # 5 个键位 Tick() 重试
weapontest bunkers               # 三个地堡二次 Register() 验证幂等
weapontest all                   # 以上除 spawnall 外全部（含 gun 只读检查）
```

| 用例 | 触发的真实代码 | 对应之前「需双端实际操作」的登记项 |
|---|---|---|
| `spawn` / `spawnall` | `ConsoleSpawnPatch.TrySpawnCustomItem` → `ConfigureCustomItem` → `WeaponItemRegistration.ConfigureWeaponItem` | 219 条配置器分支、`tags`/`useAction`/图标注入 |
| `sync` | `WeaponMpSync.Tick` + `ReportBunkerBox`（`SendToServer`） | R5 `IsTogetherInstalled` 晚加载、R23 通道注册重试、R1/R3 消息可达性 |
| `attach` | `CanSync` / `SuppressLocalInventoryDrop` / `ReportAttachInstall` | R2/R3 客户端装配件后地上多一个物品、`ci`/`mg` 死链 |
| `ammo` | 生成枪 + 弹匣（**预装满**）+ `55645fmj` / `76239sp` 子弹物品 | 上弹 / 开枪链路；解决「控制台生成的弹匣是空的」导致的误判 |
| `gun` | 只读扫描 `GunScript`：`hasMag` / `roundsInMag` / `feedType` / `ammoType` / `racked` / `normalSprite*` / `SpriteRenderer` | 装弹匣后状态与图标切换复验 |
| `save` | `WeaponItemSaveProvider.Capture` + `Restore` | R20/R22 存档 schema 与增量字段残留 |
| `keybinds` | 5 个 `Tick()` → `ModOptionKeybindHelper.RegisterKeybind` | R11 键位重试、`Settings` 未就绪后能否补注册 |
| `bunkers` | 三个 `Register()` 二次调用 | L1 幂等整体复位导致重复注册 |

**日志与报告**：BepInEx 每行 `[WeaponTest] [用例] key=value`；游戏控制台显示摘要；
每次落盘 `weapontest_<用例>_<时间戳>.txt` 到插件 DLL 同目录。
批量生成硬上限 20（`MaxBatchSpawn`），静态回归规则锁定；每组独立 try/catch。
`SaveRestoreContext` 的构造函数是 `internal(Body, PlayerCamera, WorldGeneration)`，
用反射按真实签名构造（集成测试已在真实 CUCoreLib DLL 里核对）。

**推荐流程**：进世界 → `weapondiag` 取基线 → `weapontest all` → 再 `weapondiag` 取差异 →
两个报告 + `LogOutput.log` 一起发回来。

**两个实机现象的说明（2026-11-29 第二轮日志）**：

- **装弹匣后「无法上弹开枪」不是 bug**：各 `*MagItemSystem.ConfigureSpawnedItem`
  把控制台生成的弹匣设为空（`ammo.rounds = 0`，注释明确「世界生成时由
  `SpawnCustomItemAt` 随机装弹」）。`weapontest` 走控制台生成，装上去后
  `roundsInMag=0`，日志 `[HHS-1] Check mag: 空.` / `Unloaded ... rounds=0`
  正是这个设计。要开枪需要子弹物品（如 `55645fmj`，走 `AmmoScript.LoadRound()`），
  而旧的 `weapontest all` 没生成子弹。现已补 `ammo` 用例：生成枪 +
  **预装满的弹匣** + 2 种子弹，并新增只读 `gun` 用例导出 `GunScript` 状态。
- **物品栏图标不变也是设计**：确实有 `akm_magout.png`（无弹匣）与 `akm.png`（有弹匣），
  `AKMItemSystem` 分别设到 `gun.normalSpriteNoMag` / `normalSprite`；原版
  `GunScript.cs:268` 按 `hasMag` 切换的是**世界/手上**的 `SpriteRenderer.sprite`。
  物品栏槽位图标来自 `ItemRegistry` 注册的静态 icon，不随弹匣状态变化，所以不变是正常的。
  用 `weapontest gun` 可看到 `normalSprite` / `normalSpriteNoMag` / `spriteRenderer` 三个值。

**复验开枪流程**：进世界 → `weapontest ammo`（生成枪 + 满弹匣 + 子弹）→
把弹匣拖到枪上 → `weapontest gun` 确认 `hasMag=True`、`roundsInMag>0` → 左键开枪；
若仍不行，把 `weapontest gun` 的报告和日志发回来。

**本地化复验流程（依赖收敛后）**：重新构建部署后进世界 → `weapondiag localize` →
期望 `lang.loadedCount > 0`、`sample.akm.nameIsRawKey=False`、
`sample.akm.descIsRawKey=False`、`name.untranslated=0`、`desc.untranslated=0`、
`aliasKeyHits=10`、`meta failures=0`。
再在游戏里看一眼物品名/描述是否仍正常显示；英文界面切过去再跑一次同样指令。
若 `lang.loadedCount=0`，多半是 `Lang/` 目录没随 DLL 一起部署，
把 `weapondiag_localize_*.txt` 和 `LogOutput.log` 一起发回来。

**联机复验流程（客机进世界）**：重新构建并部署**双端**后进世界，客机日志
`CLIENT: Finished worldgen, sending message to server.` 之后应**不再出现**
`BodyTeleportPacket NB`；双端 `LootPool injected` 都应回到 `4`；
客机 `[WeaponCUCoreLib] Registered 219 items` 只出现 1 次。
若仍卡住，把双端 `LogOutput.log` 一起发回来。根因与修复见 `CHANGELOG.md`
的「客机无法进入世界」段落。

## 15 把枪械一览

| # | 枪械 | ItemKey | 口径 | 射击模式 | 供弹 | 弹匣 | 重量 | 生物伤 | 方块伤 | 噪音 | 特殊功能 |
|---|------|---------|------|---------|------|------|------|--------|--------|------|---------|
| 1 | **AXMC** | `axmc` | .338 LM | 栓动 | 弹匣 | 10 | 2.52 | 310 | 299 | 6.0 | 瞄准镜视野扩展 |
| 2 | **DVL-10** | `dvl10` | 7.62x51 | 栓动 | 弹匣 | 10 | 2.22 | 205 | 180 | 4.5 | - |
| 3 | **SKS** | `sks` | 7.62x39 | 半自动 | 直供 | 10 | 2.04 | 150 | 100 | 2.9 | - |
| 4 | **AKM** | `akm` | 7.62x39 | 全自动 | 弹匣 | 30 | 2.1 | 120 | 90 | 3.0 | - |
| 5 | **Desert Eagle** | `deagle` | .50 AE | 半自动 | 弹匣 | 7 | 1.02 | 110 | 60 | 5.5 | - |
| 6 | **M4A1** | `m4a1` | 5.56x45 | 全自动 | 弹匣 | 30 | 2.04 | 90 | 70 | 2.7 | - |
| 7 | **RPD** | `rpd` | 7.62x39 | 全自动 | 弹匣 | 100 | 3.6 | 100 | 70 | 3.0 | 弹链供弹 |
| 8 | **Glock 17** | `glock17` | 9x19 | 半自动 | 弹匣 | 17 | 0.78 | 32 | 20 | 2.0 | - |
| 9 | **P90** | `p90` | 5.7x28 | 全自动 | 弹匣 | 50 | 1.8 | 50 | 35 | 1.9 | - |
| 10 | **UMP 45** | `ump45` | .45 ACP | 全自动 | 弹匣 | 25 | 1.26 | 44 | 27 | 2.2 | 可装 UMP OEM 消音器 |
| 11 | **MP-153** | `mp153` | 12g | 半自动 | 直供 | 8 | 2.34 | 41 | 30 | 4.0 | 8弹丸 |
| 12 | **MP-133** | `mp133` | 12g | 泵动 | 直供 | 4 | 2.28 | 40 | 30 | 4.0 | 8弹丸 |
| 13 | **USP** | `usp` | .45 ACP | 半自动 | 弹匣 | 12 | 0.72 | 40 | 42 | 2.2 | - |
| 14 | **VSS** | `vss` | 9x39 | 全自动 | 弹匣 | 30 | 1.8 | 105 | 88 | 0.32 | 整体式消音器 |
| 15 | **AA-12** | `aa12` | 12g | 全自动 | 弹匣 | 20 | 2.5 | 41 | 30 | 3.3 | 8弹丸 |

## 2 把近战武器一览

| # | 武器 | ItemKey | 生物伤 | 方块伤 | 攻击距离 | 击退 | 智力 | 切割 | 捶打 | 特殊功能 |
|---|------|---------|--------|--------|---------|------|------|------|------|---------|
| 1 | **Red Rebel 冰镐** | `redrebel` | 37 | 35 | 4 | 270 | 5 | 12 | 18 | 攀爬效果、backflip |
| 2 | **M-2 战术剑** | `m2sword` | 87 | 31 | 7 | 320 | 5 | 30 | 12 | backflip |

## 10 种弹药一览

| # | 弹药 | ItemKey | 口径 | 对应枪械 |
|---|------|---------|------|---------|
| 1 | .338 LM UCW | `338ucw` | 338lm | AXMC |
| 2 | 7.62x51 BPZ | `76251bpz` | 762x51 | DVL-10 |
| 3 | 7.62x39 SP | `76239sp` | 762x39 | SKS / AKM / RPD |
| 4 | 12/70 8.5mm | `12g85` | 12g | MP-133 / MP-153 / AA-12 |
| 5 | .50 AE 铜弹 | `50copper` | 50ae | Desert Eagle |
| 6 | .45 ACP FMJ | `45fmj` | 45acp | UMP 45 / USP |
| 7 | 9x19 PSO | `919pso` | 9x19 | Glock 17 |
| 8 | 5.56x45 FMJ | `55645fmj` | 556x45 | M4A1 |
| 9 | 5.7x28 SB193 | `5728sb193` | 5728 | P90 |
| 10 | 9x39 SP-5 | `939sp5` | 9x39 | VSS |

## 17 个弹匣/弹鼓一览

| # | 弹匣/弹鼓 | ItemKey | 对应枪械 | 对应弹药 | 容量 | 价值 |
|---|------|---------|---------|---------|------|------|
| 1 | AXMC 弹匣 | `axmc_mag` | AXMC | 338ucw | 10 | 20 |
| 2 | DVL-10 弹匣 | `dvl10_mag` | DVL-10 | 76251bpz | 10 | 17 |
| 3 | AKM 弹匣 | `akm_mag` | AKM | 76239sp | 30 | 32 |
| 4 | X-47 50发弹鼓 | `x47mag` | AKM | 76239sp | 50 | 55 |
| 5 | 沙漠之鹰弹匣 | `deagle_mag` | Desert Eagle | 50copper | 7 | 14 |
| 6 | Glock 17 弹匣 | `glock17_mag` | Glock 17 | 919pso | 17 | 17 |
| 7 | Glock Big Stick 弹匣 | `bigstick_mag` | Glock 17 | 919pso | 33 | 33 |
| 8 | Glock 50发弹鼓 | `g50_mag` | Glock 17 | 919pso | 50 | 50 |
| 9 | M4A1 弹匣 | `m4a1_mag` | M4A1 | 55645fmj | 30 | 32 |
| 10 | M4A1 60发弹匣 | `mag560` | M4A1 | 55645fmj | 60 | 68 |
| 11 | P90 弹匣 | `p90_mag` | P90 | 5728sb193 | 50 | 55 |
| 12 | UMP 45 弹匣 | `ump45_mag` | UMP 45 | 45fmj | 25 | 26 |
| 13 | USP 弹匣 | `usp_mag` | USP | 45fmj | 12 | 12 |
| 14 | RPD 弹链盒 | `rpd_mag` | RPD | 76239sp | 100 | 110 |
| 15 | VSS 弹匣 | `vss_mag` | VSS | 939sp5 | 30 | 33 |
| 16 | AA-12 弹鼓 | `aa12_mag` | AA-12 | 12g85 | 20 | 25 |
| 17 | SKS-A5 弹匣 | `sks_a5_mag` | SKS | 76239sp | 20 | 35 |

## 护甲装备一览

### 防弹背心（outertorso 槽位）

提供减伤防护，不提供容器。减伤公式：`实际伤害 = 原始伤害 / (1 + wearableArmor)`。

| # | 护甲 | ItemKey | 减伤 | 重量 | 价值 | 智力 | 特殊 |
|---|------|---------|------|------|------|------|------|
| 1 | PACA 软质背心 | `paca` | 30% | 1.3 | 17 | 4 | 衰减型 |
| 2 | MF-UNTAR | `mfun` | 30% | 1.3 | 17 | 4 | 衰减型 |
| 3 | DRD | `drd` | 30% | 1.3 | 17 | 4 | 衰减型 |
| 4 | THOR CRV | `thor` | 52.1% | 2.7 | 36 | 4 | - |
| 5 | Trooper | `trooper` | 54.5% | 3.6 | 44 | 4 | - |
| 6 | 6B13 突击甲 | `6b13` | 54.5% | 3.6 | 44 | 4 | - |
| 7 | HPC 插板背心 | `hpc` | 56.2% | 4.5 | 55 | 5 | - |
| 8 | Gzhel-K | `gzhel_k` | 58.7% | 5.2 | 58 | 5 | - |
| 9 | Redut-T5 | `redut_t5` | 56.2% | 6.9 | 67 | 5 | 多部位防护（胸/背/臂/腿） |
| 10 | Slick | `slick` | 65.1% | 4.0 | 66 | 5 | - |
| 11 | HGrid | `hgrid` | 65.1% | 3.5 | 62 | 5 | 极低耐久 |
| 12 | 6B43 屏障-Sh | `6b43` | 70.0% | 8.0 | 75 | 5 | 多部位防护（胸/背/臂） |

### 插板胸挂（outertorso + bandolier 双槽位）

同时提供减伤防护和容器储物功能，双槽位锁定防止与单独的弹挂叠加。

| # | 胸挂 | ItemKey | 减伤 | 重量 | 价值 | 智力 | 容量 | 特殊 |
|---|------|---------|------|------|------|------|------|------|
| 1 | MBSS | `mbss` | 40.7% | 1.5 | 35 | 5 | 2u | - |
| 2 | TV-115 | `tv115` | 40.7% | 1.5 | 35 | 5 | 2u | - |
| 3 | TV-110 | `tv110` | 45.0% | 2.0 | 40 | 5 | 2u | - |
| 4 | SP PC V2 | `sppcv2` | 45.0% | 2.0 | 40 | 5 | 2u | - |
| 5 | 6B5-16 | `6b516` | 45.0% | 2.5 | 42 | 5 | 2u | - |
| 6 | MK4A 突击型 | `mk4a` | 50.0% | 3.0 | 48 | 6 | 2u | - |
| 7 | Siege-R | `sieger` | 52.1% | 4.0 | 52 | 7 | 3u | - |
| 8 | TT SK | `ttsk` | 52.1% | 3.5 | 50 | 5 | 3u | - |
| 9 | AVS TE | `avste` | 52.1% | 3.5 | 50 | 5 | 3u | - |
| 10 | LV-119 | `lv119` | 52.1% | 3.5 | 50 | 5 | 3u | - |
| 11 | 6B45 医疗型 | `6b45` | 54.5% | 4.0 | 55 | 5 | 3u | - |

### 战术胸挂（bandolier 槽位）

不提供减伤防护，仅提供容器储物功能。部分型号有时间衰减。

| # | 胸挂 | ItemKey | 重量 | 价值 | 智力 | 容量 | 特殊 |
|---|------|---------|------|------|------|------|------|
| 1 | IDEA DIY | `idea` | 0.2 | 16 | 3 | 2u | 约4小时衰减损坏 |
| 2 | Bank Robber | `bankrobber` | 0.3 | 20 | 3 | 2u | 衰减型 |
| 3 | Type 56 | `type56` | 0.3 | 20 | 3 | 2u | 衰减型 |
| 4 | WT chest rig | `wtchestrig` | 0.4 | 24 | 3 | 2u | 衰减型 |
| 5 | LBCR | `lbcr` | 0.4 | 24 | 3 | 2u | 衰减型 |
| 6 | Commando | `commando` | 0.4 | 24 | 3 | 2u | 衰减型 |
| 7 | Umka | `umka` | 0.5 | 28 | 3 | 2u | 衰减型 |
| 8 | BlackRock | `blackrock` | 0.5 | 28 | 3 | 2u | 衰减型 |

### 防弹头盔（hat 槽位）

提供头部减伤防护。减伤公式同防弹背心。

| # | 头盔 | ItemKey | 减伤 | 重量 | 价值 | 智力 | 特殊 |
|---|------|---------|------|------|------|------|------|
| 1 | SSh-68 钢盔 | `ssh68` | 33.0% | 0.6 | 36 | 7 | - |
| 2 | 6B47 Ratnik-BSh | `6b47` | 35.0% | 0.4 | 38 | 7 | - |
| 3 | Galvion 凯门鳄 | `calman` | 35.0% | 0.35 | 40 | 7 | - |
| 4 | Team Wendy EXFIL | `exfil` | 40.0% | 0.65 | 46 | 7 | - |
| 5 | Highcom ULACH IIIA | `ulach` | 45.0% | 0.55 | 48 | 7 | - |
| 6 | Rys-T | `ryst` | 60.0% | 1.2 | 55 | 7 | 防弹面罩 |

### 背包（back 槽位）

提供容器储物功能，部分型号有重量减免和时间衰减。

| # | 背包 | ItemKey | 重量 | 价值 | 容量 | 重量减免 | 特殊 |
|---|------|---------|------|------|------|---------|------|
| 1 | LK 3F Transfer | `lk3f` | 0.6 | 15 | 4.4u | - | - |
| 2 | Vertx Ready Pack | `readypack` | 0.6 | 20 | 4.8u | - | - |
| 3 | Scav 背包 | `scavpack` | 0.9 | 25 | 4.8u | - | - |
| 4 | LBT-8005A Day Pack | `daypack` | 0.5 | 30 | 5.5u | - | - |
| 5 | Berkut BB-102 | `berkut` | 0.6 | 30 | 5.0u | - | - |
| 6 | Mystery Ranch 2日 | `mysteryranch2day` | 0.8 | 35 | 5.0u | - | - |
| 7 | Partizan | `partizan` | 0.4 | 35 | 5.5u | - | - |
| 8 | Pilgrim 旅行包 | `pilgrim` | 1.6 | 40 | 7.0u | - | - |
| 9 | SSO Attack 2 | `ssoattack2` | 1.5 | 42 | 7.2u | - | - |
| 10 | 6LBT-2670 SFMP | `6lbt2670` | 2.5 | 45 | 10.0u | 60% | 医疗专用、约7小时衰减 |
| 11 | 6SH118 突击背包 | `6sh118` | 3.0 | 50 | 14.2u | - | 约7小时衰减 |

### 防弹插板（utility 物品）

用于在合成台中修复防弹衣耐久，不可穿戴。

| # | 插板 | ItemKey | 重量 | 价值 | 智力 | 用途 |
|---|------|---------|------|------|------|------|
| 1 | 普通插板 | `cheapplate` | 0.5 | 10 | 2 | 修复低级护甲 |
| 2 | 高级插板 | `advancedplate` | 0.3 | 22 | 2 | 修复高级护甲 |

### 夜视仪（hat 槽位，需兼容头盔）

需先佩戴兼容头盔（FAST MT / TK Fast MT / Galvion Calman / 6B47 / Team Wendy EXFIL），装备夜视仪后按 N 键开关。GPNVG-18 / PVS-31A 不兼容 6B47。

| # | 夜视仪 | ItemKey | 重量 | 价值 | 智力 | 兼容头盔 | 特殊 |
|---|------|---------|------|------|------|---------|------|
| 1 | GPNVG-18 四目全景 | `gpnvg18` | 0.9 | 60 | 8 | FAST MT / TK Fast MT / Calman / EXFIL | 全景视野，续航 6 分钟 |
| 2 | PVS-14 单目 | `pvs14` | 0.7 | 40 | 6 | FAST MT / TK Fast MT / Calman / 6B47 / EXFIL | 单目视野，续航 10 分钟 |
| 3 | PVS-31A 双目 | `pvs31a` | 0.8 | 50 | 7 | FAST MT / TK Fast MT / Calman / EXFIL | 双目视野，续航 16 分钟 |

> 续航为中型电池满电时长（PVS-14 = `1/600`／GPNVG-18 = `1/360`／PVS-31A = `1/960` 每秒耗电）。

### 武器维修套件（消耗品）

可使用 4 次的手持枪械修理工具。手持需要修理的枪械，右键使用维修套件即可将枪械耐久回满，每次消耗 1/4 套件耐久。重量随耐久消耗线性减少。

| # | 物品 | ItemKey | 重量 | 价值 | 使用次数 | 特殊 |
|---|------|---------|------|------|---------|------|
| 1 | 武器维修套件 | `weaponrepairkit` | 4.5u | 52 | 4 次 | 重量随耐久减少 |

### 护甲修复配方

| 护甲等级 | 修复材料 | 示例护甲 |
|---------|---------|---------|
| 低级 | 2x 普通插板 | PACA、MF-UN、DRD、TV-115、MBSS |
| 中级 | 1x 普通 + 1x 高级 | MK4A、Thor、6B13 |
| 高级 | 2x 高级 | SPPCV2、6B45、TV-110、Trooper、Siege-R |
| 顶级 | 3x 高级 + 2x 普通 | AVS TE、TT SK、LV-119、Slick、HGrid |
| 最强 | 5x 高级 | 6B43 |
| 混合 | 4x 普通 + 2x 高级 | Redut-T5 |
| 混合 | 2x 高级 + 1x 普通 | Gzhel-K、HPC |

### 战术耳机（ear 槽位）

入耳式电子防护耳机，与头盔/夜视仪可同时穿戴。有电时提供听力损伤降低、听距增强、主动降噪；无电时听距缩小、环境音量降低。可减轻声波炮视觉/听觉影响。

| # | 耳机 | ItemKey | 特殊 |
|---|------|---------|------|
| 1 | TEP-300 | `tep300` | 电子防护耳机 |
| 2 | ProFlex DX5 | `proflextac` | 电子防护耳机 |

### FAST 面罩（hat 槽位，仅 FAST MT / TK Fast MT 头盔）

| # | 面罩 | ItemKey | 重量 | 价值 | 智力 | 减伤 | 免疫 |
|---|------|---------|------|------|------|------|------|
| 1 | Ops-Core FAST 护目罩 | `fastvisor` | 0.2u | 20 | 8 | 5% | 30% 眼部失明 |
| 2 | Ops-Core FAST 多重打击防弹面罩 | `fastvisor2` | 0.35u | 32 | 8 | 6% | 40% 眼部失明 + 25% 下颚缺失 |

摘下 FAST MT 系头盔时，眼睛槽位的护目罩/面罩自动掉落到地上。

### 食物（utility 物品，原版战利池生成）

| # | 食物 | ItemKey | 腐坏 | 效果 |
|---|------|---------|------|------|
| 1 | 军用饼干 | `crackers` | 不腐坏 | +3 饱食 / -1 水分 / +0.5 心情 |
| 2 | 黑麦面包块 | `croutons` | 不腐坏 | +6 饱食 / -3 水分 / +1 心情 |
| 3 | 士力架能量棒 | `slickers` | 4小时 | +7 饱食 / -3 水分 / +2 心情 / +22 患病 |
| 4 | 塔克肉干 | `tarker` | 不腐坏 | +6 饱食 / -2 水分 / +1.3 心情 |
| 5 | Alyonka 巧克力棒 | `alyonka` | 2.5小时 | +5 饱食 / -3 水分 / +1.8 心情 / +19 患病 |
| 6 | 一包糖 / Iskra / MRE 单兵口粮 / 豌豆罐头 / 方便面 / 煮熟方便面 | - | - | 详见游戏内物品介绍 |

### 枪械改装配件总览

> 下表列出当前所有枪械改装槽位与对应配件 ItemKey。详细数值（后坐力倍率、瞄准速度、耐久损耗、电量等）请参阅同目录 `ITEMS.md` 与游戏内改枪面板悬停预览。

#### 工具 / 通用

| 配件 | ItemKey | 说明 |
|------|---------|------|
| Leatherman 多功能工具钳 | `leatherman` | 部分配件安装前置工具，可合成 |

#### 护木 / 套件（互斥）

| ItemKey | 适用 | 说明 |
|---------|------|------|
| `moeakm` | AKM | Magpul MOE AKM，后坐力 -1%，需工具钳 |
| `hexagonak_hg` | AKM | Hexagon AK 管状护木 |
| `b10mb19` | AKM | B-10M + B-19 导轨护木 |
| `wasr` | AKM | WASR 护木（不可装战术设备/前握把） |
| `akml` | AKM | TDI AKM-L，瞄准速度 -0.35s，需工具钳 |
| `moesl` / `viper` / `kacris` | M4A1 | MOE SL / Viper / KAC RIS 普通护木 |
| `smrmk16` / `adarwood` / `lvoa` | M4A1（加长枪管） | 长枪管专属护木 |
| `uas_sks` | SKS | UAS 套件 |
| `tapco_intrafuse` | SKS | Tapco INTRAFUSE 套件 |

#### 后托 / 枪托（互斥）

| ItemKey | 适用 | 说明 |
|---------|------|------|
| `opforaa47` / `kocherga` / `zhukovs` | AKM | AKM 后托 |
| `cqr47` | AKM | CQR47 一体式枪托（含后握把） |
| `sks_mc` | SKS | ATI Monte Carlo 枪托 |
| `vipermod1` / `ctr` / `ds150fde` / `acs` / `moefg` / `moefde` / `moesg` | M4A1 | M4 系列后托 |

#### 后握把（互斥）

| ItemKey | 适用 |
|---------|------|
| `rk3` / `mg47` / `ags74` | AKM |
| `td120001` / `starkarrg` / `miad` / `f1st2pc` / `ergo` | M4A1 |
| `axmc_grip` | AXMC |

#### 枪口 / 消音器 / 制退器（互斥）

| ItemKey | 适用 | 说明 |
|---------|------|------|
| `hexagonakm` | AKM | 消音器 |
| `rotor43762` | AKM | 消音器 |
| `dynacomp` | AKM | 制退器，后坐力 -8% |
| `dtk1` | AKM | 制退器，后坐力 -12%、无火光 |
| `srvvakm` / `dtk4m` / `dtkp` | AKM | SRVV / DTK-4M / DTKP |
| `rotor43` / `nt4` / `sakerasr556` | M4A1 | M4 消音器 |
| `kx3` | M4A1 | 消焰器 |
| `vp09` | M4A1 | 制退器 |
| `hexagon_sks` | SKS | 声音抑制器 |
| `wt0032_1` | SKS | 螺纹转换器 |
| `ac858` | AXMC | 制退器 |
| `hekate_dt338` / `tmb338lm` / `tsm338lm` | AXMC | 消音/制退/抑制器 |
| `dvl10_silenced` | DVL-10 | 消音枪管组合 |
| `g3port` / `lw9` / `osprey9` / `srd9` | Glock | 枪口补偿/抑制器 |
| `p90attenuator` | P90 | P90 Attenuator 消音器 |
| `ump_oem` | UMP45 | B&T OEM 消音器 |

#### 枪管 / 套筒 / 基座 / 防尘盖（互斥）

| ItemKey | 适用 | 槽位 |
|---------|------|------|
| `m4longbarrel` | M4A1 | 加长枪管（**必须先安装护木才能开火**：普通护木 MOE SL / Viper / KAC RIS，或长枪管专属护木 SMR Mk.16 / 2-15木制 / LVOA-S） |
| `awlw` | Glock | AW 螺纹枪管（解锁枪口配件） |
| `vipercut` / `ps9` | Glock | 改装套筒 |
| `um3` | Glock | 瞄具基座 |
| `pdc` | AKM | 导轨防尘盖 |
| `mtu017` | SKS | UTG PRO MTU017 机匣基座 |

#### 瞄准镜 / 红点 / 倍镜（互斥）

| ItemKey | 类型 | 说明 |
|---------|------|------|
| `mrs` | 反射式 | MRS |
| `eotech553` | 全息 | EOTech 553 |
| `hhs1` | 倍镜 | EOTech HHS-1 |
| `specterdr` | 倍镜 | ELCAN SpecterDR |
| `monstr2x32` | 倍镜 | Monstrum 2x32 |
| `ta01nsn` | 倍镜 | TA01NSN 4x |
| `razorhd` | 倍镜 | Razor HD |
| `pm2` | 倍镜 | PM II |
| `dp` | 红点 | Leupold DeltaPoint |
| `acrop1` | 红点 | Aimpoint ACRO P-1 |

#### 战术设备（每把枪同时只能装一个）

| ItemKey | 说明 |
|---------|------|
| `lastac2` | LAS/TAC 2 战术手电 |
| `klesch2u` | Klesch-2U 战术手电 |
| `baldrpro` | Baldr Pro 手电/激光组合 |
| `tbl` | TBL 蓝色激光 |

#### 前握把（互斥）

`shift`、`se5`、`rk0`、`rk2`、`b25ur1`、`cobra`、`p2`、`afg`

#### SKS 供弹改件

| ItemKey | 说明 |
|---------|------|
| `sks_integral_mag` | SKS 10 发弹仓（默认 Direct 模式） |
| `sks_a5_mag` | SKS-A5 20 发弹匣（Mag 模式） |

### 武器配件地堡（世界生成建筑）

| 地堡 | 进入方式 | 内部物资 |
|------|---------|---------|
| Weapon Area | 门禁刷卡（`weaponroom_keycard`，每次损耗 2%） | 每房间 2~3 个小武器箱 + 1 个大型武器箱（小箱 1~2 配件；大箱 2~4 配件 + 必掉 1 把枪；同箱不重复掉落） |
| Blue Area | Blue Area 钥匙卡 | SMU06 医疗包、食物箱、自动医疗系统 |
| Red Area | Red Area 钥匙卡 | 大型武器箱、装备物资箱、子弹箱 |

35x12 实验室风格地堡，双层防弹加强钢墙体（挖掘/近战仅 10% 伤害）。按层生成数量（第 1~12 层）：
武器区 `0/1/3/3/2/3/4/4/3/0/0/0`、蓝区 `1/2/2/2/2/3/3/2/0/0/0/0`、红区 `0/1/2/2/1/2/3/2/2/0/0/0`。

## 瞄准 / 配件属性机制

- **开镜时间**由枪械基础值 + 已装配件 / 当前弹匣共同决定，最终夹在 **0.30s ~ 1.00s**：
  - 基础值：手枪 0.35s、冲锋枪 0.40~0.45s、步枪 0.55s、霰弹枪 0.60s、DVL-10 0.75s、RPD 0.85s、AXMC 0.90s
  - 弹匣通过 `GunAttachmentHolder.currentMagId` 参与修正：标准弹匣 0s；X-47 +0.15s、MAG5-60 +0.18s、G50 +0.25s
  - 配件可提供开镜时间修正（TDI AKM-L -0.17s、Razor HD +0.17s、PM II +0.24s、NT-4 +0.35s 等）
  - 改枪面板/悬停显示精确到 0.01s
- **开镜精度**：开镜满进度按枪械类型提供 **×0.50 ~ ×0.70** 的精度倍率（狙击/步枪最强，手枪/霰弹最弱），瞄具/枪托/握把再乘算；散布收敛为 ease-out（前 50% 时间约 75% 精度）
- **切枪重置开镜**：切枪 / 收枪 / 丢枪会清零旧枪的瞄准进度，切回来必须重新开镜，避免“按住右键切枪再切回直接满精度”
- **后坐力 / 听力 / 散布 / 耐久损耗**：配件通过乘算倍率叠加，改枪面板悬停可直接预览
- **腰射散布**：握把、枪托、SKS 套件、激光开启等会提供腰射精度乘算；最终腰射精度不会优于枪械基础垂直散布
- **准星**：间距与当前实际散布（含配件乘算）正相关，不再只显示裸枪散布
- **卡壳机制**：按耐久多段线性映射，潮湿不再影响卡壳率
- **护木依赖**：AKM 的前握把 / 战术设备需要护木；SKS 的 UAS / Tapco 会改变可用瞄具、后托等改装
- **M4 加长枪管需配护木才能开火**：加长枪管是单枪管（无护木、无导轨），装上后必须再安装护木（MOE SL / Viper / KAC RIS，或长枪管专属 SMR Mk.16 / 2-15木制 / LVOA-S）才能射击；未装护木时扣扳机不会有任何反应，屏幕上方会提示「加长枪管需先安装护木才能开火」。装上加长枪管时，普通短护木与枪口装置会自动掉落到地上。
- **SKS 供弹模式**：
  - 默认装有 10 发弹仓改件，Direct 直供
  - 卸下弹仓后可安装 SKS-A5 弹匣，切换为 Mag 模式
- **瞄准镜放大与视野**：倍镜（HHS-1 / SpecterDR / Monstr / TA01NSN / Razor HD / PM II）放大时，AXMC 等枪械会启用扩展视野

## 世界生成（战利池）

> 自本次工作区改动起，模组物品不再"在容器上额外叠加"，而是**注册进原版战利池**参与抽取：
> 每个箱子 / 尸体 / 空投仍只出原版数量的物品，模组物品按固定份额替换其中一部分。
> 实现见 `Framework/LootTuning.cs`；旧版本"每个容器 7 次独立判定、最多 8 件"已移除。

### 各分类目标份额

| 分类 | 目标份额 | 包含 |
|------|---------|------|
| utility | 15% | 枪械 / 近战 / 夜视 / 面罩 / 战术耳机 |
| custom | 12% | 护甲 / 头盔 / 插板 |
| container | 12% | 背包 |
| food | 12% | 食物 |
| 其它（医疗 / 工具 / 药品） | 0% | 不进池 |

每个物品的注入频率 = 分类预算 × 旧掉落权重 / 分类权重和，
因此**组内稀有度与调参前一致**（手枪多于 AXMC、PACA 多于 6B43、SSh-68 多于 Rys-T）。

### 组内权重（沿用调整前的表）

| 组 | 旧概率 | 组内权重 |
|----|-------|---------|
| 枪械 | 5% | Glock/USP 10、MP133 8、SKS/UMP/Deagle 7、MP153 6、DVL 5、P90 4、AKM/M4 3、RPD 2、AXMC/AA12 1 |
| 近战 | 10% | Red Rebel 40% / M-2 60% |
| 护甲 | 5% | 弹挂 40% / 防弹衣 35% / 弹挂甲 25%（组内沿用原权重表） |
| 头盔 | 5% | SSh-68 8、6B47 6、Calman 5、EXFIL/ULACH/FAST MT 3、Rys-T 2 |
| 背包 | 3% | LK 3F 5、ReadyPack/ScavPack 4、DayPack/Berkut/MysteryRanch 3、Partizan/Pilgrim/SsoAttack2 2、6LBT-2670/6SH118 1 |
| 夜视 / 面罩 | 2% | PVS-14 70、FastVisor 40、GPNVG-18 30、FastVisor2 30、T-7 20 |

### 不进池的物品（仍只能通过其它途径获取）

自定义弹药与弹药盒、三种钥匙卡、Leatherman、武器维修套件、VSS、PVS-31A。

- 弹药：合成 / 红区子弹箱 / 崩溃舱弹匣内的子弹
- 钥匙卡：尸体旁独立判定（见下）
- 工具 / 维修套件：地堡大箱掉落
- VSS / PVS-31A：合成 / 红区

### 地堡（数值未变）

| 地堡 | 进入方式 | 内部物资 |
|------|---------|---------|
| Weapon Area | 门禁刷卡（`weaponroom_keycard`，每次损耗 2%） | 每房间 2~3 个小武器箱 + 1 个大型武器箱（小箱 1~2 配件；大箱 2~4 配件 + 必掉 1 把枪；同箱不重复掉落） |
| Blue Area | Blue Area 钥匙卡 | SMU06 医疗包、食物箱、自动医疗系统 |
| Red Area | Red Area 钥匙卡 | 大型武器箱、装备物资箱、子弹箱 |

35x12 实验室风格地堡，双层防弹加强钢墙体（挖掘/近战仅 10% 伤害）。
按层生成数量（1~5 层）：武器地堡 `0/2/2/3/0`、Blue Area `1/1/2/1/1`、Red Area `0/0/1/1/1`。

### 钥匙卡刷新（数值未变）

| 位置 | 武器室房卡 | Blue Area 钥匙卡 | Red Area 钥匙卡 |
|------|-----------|----------------|----------------|
| 尸体旁 | 1% | 1% | 1% |
| 物资箱 / 空投舱 / 空投胶囊 | - | - | - |

- 三种钥匙卡**只从尸体旁刷新**，每种独立 1% 判定；已设 `untradeable`，商人不再收购
- 终局实验室守卫死亡时掉落模组武器（85% 手枪 / 15% 长枪），并掉落对应弹匣
- **开局发放**：新开一局时每位玩家直接获得 3 张钥匙卡（各一张）；读取存档或下潜换层都不会补发
- 多人模式下每位玩家各自获得自己那份；尸体刷新仍由主机执行并同步

### 弹匣子弹数规则

| 来源 | 子弹数 |
|------|--------|
| 世界生成的弹匣 | 0 ~ 满弹 随机 |
| 世界生成的弹匣枪（弹匣已插入） | 0 ~ 满弹 随机 |
| 世界生成的直供枪（SKS / MP133 / MP153） | 0 ~ 满弹 随机（本次修复，此前恒为 0） |
| 合成产出 | 0 发 |

### 难度联动（待办）

模组份额目前是固定值，尚未乘 `WorldGeneration.totalLootRarity`（难度 0.4~1.5）；
低掉落难度下模组物品的相对占比会偏高，后续可在 `LootTuning` 中接入。

## 构建与部署

### 前置条件

1. 安装 .NET SDK 8.0+（本机可用医疗仓库的 `.devtools/env.ps1` 激活本地 SDK 8.0.428）
2. 安装游戏 **Casualties: Unknown v1.0.2**（正式版，非 Demo）
3. 克隆 [CUTarkovMedicalMod](https://github.com/hmm1313133/CUTarkovMedicalMod)，把本仓库放在其仓库根目录下
   （即 `<medical-root>/CUTarkovWeaponMod/`），使 `../vars.targets` 与
   `../CUTarkovMedicalMod/CUTarkovMedicalMod.csproj` 可解析
4. 安装 [CUCoreLib 1.1](https://github.com/hmm1313133/CUCoreLib) 到游戏 `BepInEx/plugins` 目录

> v2.1.0 已移除旧的 `../TKF_medical/...` 布局假设与未入库的 `CUCoreLibRef` 桩项目，
> 改为直接 `<Reference>` 真实 `$(BepInExDir)/plugins/CUCoreLib.dll`，与医疗 mod v0.5.0 同形态。

### 配置游戏路径

`vars.targets` 位于**医疗仓库根目录**（由两个项目共用）：

```xml
<Project>
  <PropertyGroup>
    <BaseGamePath>你的游戏路径/Casualties Unknown</BaseGamePath>
    <BepInExDir>$(BaseGamePath)/BepInEx</BepInExDir>
    <GameAssembliesDir>$(BaseGamePath)/CasualtiesUnknown_Data/Managed</GameAssembliesDir>
    <PluginDirName>CUTarkovMedicalMod</PluginDirName>
  </PropertyGroup>
</Project>
```

### 构建

```powershell
dotnet build CUTarkovWeaponMod.csproj -c Release
```

构建后 DLL 和资源会自动复制到 `BepInEx/plugins/CUTarkovWeaponMod/`。
若不想污染真实游戏目录，可覆盖 `BepInExDir` 指向临时目录（需在其中放一份 `plugins/CUCoreLib.dll`）：

```powershell
dotnet build CUTarkovWeaponMod.csproj -c Release -p:BepInExDir=<临时目录>/BepInEx
```

### 静态回归测试

```powershell
dotnet run --project tests/CUTarkovWeaponMod.Tests/CUTarkovWeaponMod.Tests.csproj -c Release
```

零 NuGet 包；纯逻辑层直接 Link 编译主项目 `Core/WeaponIconSizing.cs` / `WeaponLootMath.cs`。
主 csproj 已排除 `tests/**/*.cs`，避免 SDK 默认 glob 把测试工程收进插件编译。

## 项目结构

```
CUTarkovWeaponMod/
├── Plugin.cs                              # 入口：Run(stage,action) 阶段隔离 + PatchAllIsolated + 启动自检
├── CUTarkovWeaponMod.csproj               # 项目文件
├── Core/                                  # v2.1.0 新架构（零反向依赖，只依赖 BepInEx/CUCoreLib/Unity/System）
│   ├── WeaponItemSpec.cs                  # ★ 219 条单一物品表（唯一事实来源）
│   ├── WeaponCatalogConsistency.cs        # 物品表 ↔ 注册链路一致性自检
│   ├── WeaponAssets.cs                    # 官方 AssetLoader + PNG IHDR 反算 PPU
│   ├── WeaponIconSizing.cs                # 纯逻辑：IHDR → PPU（测试工程 Link 编译）
│   ├── WeaponLootMath.cs                  # 纯逻辑：小数掉落频率
│   ├── WeaponExecution.cs                 # 唯一权威判定（MultiplayerApi）
│   ├── WeaponSync.cs                      # SyncEnvelope v3 单通道
│   ├── WeaponLocalization.cs              # 官方 LocaleRegistry
│   ├── WeaponConfig.cs                    # ModOptionsRegistry
│   ├── WeaponDiagnostics.cs               # 启动自检与汇总
│   ├── WeaponStateSerializer.cs / WeaponUseAttribute.cs / WeaponMoodles.cs
│   └── WeaponIds.cs / WeaponLog.cs / Net48Polyfills.cs
├── tests/CUTarkovWeaponMod.Tests/         # net8.0 零包静态回归 runner（39 条）
├── docs/
│   ├── ITEM_SPEC_AUDIT.md                 # 物品表提取覆盖率与接线清单
│   ├── REGISTRATION_TIMING_AUDIT.md       # 注册时机改造可行性分析
│   ├── GAMEPLAY_AUDIT.md                  # 50 条玩法逻辑审查与分级处理
│   └── P1_LINK_STATUS.md                  # P1 各横向链路官方 API 迁移状态核对（验收依据）
├── Lang/
│   ├── EN.json                           # 英文翻译
│   └── zh_CN.json                        # 中文翻译
├── Integration/
│   ├── WeaponCUCoreLibMode.cs            # CUCoreLib 集成（模板缓存+ItemRegistry 注册+护甲/头盔/背包 WornSprite）
│   └── WeaponItemSaveProvider.cs         # 武器存档保存/恢复（弹药数/弹匣状态）
└── Framework/
    ├── WeaponItemRegistration.cs          # 物品注册到医疗模组系统（枪械+护甲+头盔+背包+弹匣+弹药）
    ├── WeaponUpdateNotifier.cs            # 版本检查 + "下载页"按钮（不再自动下载/覆盖）
    ├── AudioClipCache.cs                  # WAV 预加载缓存（替代 21 处主线程自旋解码）
    ├── GunBarrelOffset.cs                 # 枪管/火光基准位置记录（幂等偏移）
    ├── LootTuning.cs                      # 战利池份额与旧权重换算（注入频率）
    ├── MeleeSoundCache.cs                 # 近战挥砍音效预加载缓存
    ├── VanillaCommand.cs                  # 独立 vanillablock 控制台命令（list/on/off/单物品切换）
    ├── ScopeZoomPatch.cs                  # AXMC 瞄准镜视野扩展
    ├── ArmorConditionPatch.cs             # 护甲耐久归零后不再提供减伤
    ├── UnifiedHoverPatch.cs               # 物品悬停描述合并补丁（替代 83 个独立 Postfix）
    ├── [Key]ItemSystem.cs                 # 枪械/近战/护甲/头盔/背包物品系统（每件一个）
    ├── AmmoItemSystem.cs                  # 所有自定义弹药定义
    ├── GunMagPatch.cs                     # 枪<->弹匣映射 + 弹匣系统
    ├── CaliberPatch.cs                    # 口径注册表 + 装弹/退弹补丁
    ├── CustomSpawnPatch.cs                # 弹匣替换/钥匙卡判定（主体掉率已迁移到 LootTuning 的战利池注入）
    ├── VanillaBlockPatch.cs               # 封禁原版武器/弹药/弹匣
    ├── RecipePatch.cs                     # 弹药+弹匣+护甲合成/修复配方
    ├── RecipeSpawnPatch.cs                # 合成产出物品配置
    ├── RecipeSpritePatch.cs               # 合成配方自定义图标（弹药+弹匣+护甲+背包）
    ├── LocalePatch.cs                     # 物品名称注入游戏语言系统
    └── Assets/
        ├── *.png / *.webp                 # 枪械/弹药/弹匣图标
        ├── guns/[key]/[key]_*.wav         # 枪械音效（fire/open/close/magin/magout）
        ├── knife/*.png                    # 近战武器图标
        └── equipment/*.png                # 护甲/胸挂/插板/头盔/背包图标
```

## 技术要点

- **BepInDependency**: 硬依赖医疗模组 `com.yourname.cu.tarkovmedicalmod` 和 CUCoreLib `net.cucorelib`（过渡期保留兼容扩展点，与医疗 v0.5.0 自身保留 `I18n`/`KrokMpHelper` 一致）
- **Core/ 架构（v2.1.0）**: 单一物品表 `WeaponItems.All`（219 条）驱动 id/prefab 清单；`WeaponAssets` 走官方 `AssetLoader` 并按 PNG IHDR 归一化 PPU；`WeaponExecution` 为唯一权威源；`WeaponSync` 为单一 `SyncEnvelope v3` 通道；`WeaponDiagnostics` 汇总启动 issues
- **启动阶段化**: `Run(stage, action)` 具名阶段各自 try/catch + 失败去重；`PatchAllIsolated` 逐类隔离安装（HarmonyX 2.9 的 `PatchAll()` 无逐类 try/catch，一个类抛异常会中断后续全部补丁）——医疗 v0.4.5 曾因此 36 个补丁失效
- **本地化（P1 已收敛）**: 163 个文件 / 401 处 `I18n.Tr` 统一走 `Core/WeaponLocalization.Tr`，`Plugin.Awake` 注入 `Translator`（过渡期仍指向医疗 `I18n.Tr`，行为零变化）；注册链路增量调 `WeaponLocalization.RegisterSafe` 把翻译后名称发布到 CUCoreLib 官方 `LocaleRegistry`，保留 `ItemI18nRegistry` 兜底。静态回归规则禁止再直接调用 `I18n.Tr(`。`I18n.RegisterExternalLangDir()` 仍用于注入武器 `Lang/` 目录（P2 移除）
- **ConsoleSpawn 集成**: 通过 `ConsoleSpawnPatch.ExternalItemConfigurer` 回调注册物品配置；`CustomItemPrefabs` 是医疗侧预填 42 条医疗 id 的共享字典，一致性自检只校验武器 id 子集
- **InternalsVisibleTo**: 医疗模组通过 `InternalsVisibleTo` 暴露 internal 成员给武器模组
- **CUCoreLib 集成**: 通过 `WeaponCUCoreLibMode` 注册武器到 ItemRegistry，预创建模板缓存绕过 ChooseTemplateId；护甲/头盔/背包注册 WornSprite/Container/MultiWornSprites
- **KrokMP 兼容**: 使用 `KrokMpHelper.ShouldSpawnLoot` 门控世界生成，`KrokMpHelper.IsMultiplayer` 控制卸弹行为
- **静态回归**: `tests/` 39 条用例锁定上述架构不变量（禁裸 `PatchAll`、禁空 catch、禁 `<Stats>k__BackingField`、Core 零医疗依赖、版本号一致等）
- **MeleeSoundCache**: 近战音效在插件启动时一次性预加载，攻击时从内存直接取，避免 I/O 卡顿
- **护甲减伤系统**: 减伤公式 `伤害/(1+wearableArmor)`，`ArmorConditionPatch` 修复耐久归零后仍提供减伤的原版 bug
- **护甲双槽位**: 插板胸挂通过 `Body.GetWearableBySlotID` Postfix 补丁实现 outertorso + bandolier 双槽位锁定
- **护甲/背包时间衰减**: 衰减型装备通过 `Plugin.Update` 每帧调用 `TickDecay()` 按时间消耗耐久
- **医疗背包过滤**: 6LBT-2670 SFMP 从原版 medkit 预制体复制 `tagRestriction`，与原生医疗箱使用相同物品过滤逻辑
- **加权世界生成**: 装备/头盔/背包按价值反比加权随机，低价值物品更常见
