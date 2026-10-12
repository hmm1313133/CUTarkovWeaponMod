## CUTarkovWeaponMod v2.0.0.2

**CUCoreLib 1.0.4 / 1.0.5 适配版 —— 已升级 CUCoreLib 的玩家请务必更新。**

### 主要修复

- 弹匣/子弹贴图错误、枪械背包预览错乱（CUCoreLib 把空图标当"缺图"换成占位图）
- 控制台 / 刷物品终端 / 读档生成的枪械无法开火、弹药盒取不出子弹（武器模板被 CUCoreLib 清空）
- 背包预览现在跟随配件与弹匣状态：空枪显示无弹匣贴图，装弹鼓/护木/消音会同步变化
- 补齐 TEP-300、ProFlex DX5 耳塞与护甲插板、弹药盒的贴图
- 卡壳率公式方向写反（越新越容易卡壳），已修正；10 件格洛克物品名显示为乱码 key，已修正
- 若干数值/文案不一致：AA12 / Glock17 / P90 / RPD 伤害、TEP-300 续航、消音器与枪口配件效果、格洛克加长弹匣口径
- 多人：退弹被重复执行、装弹匣后地上多出一个弹匣、专用服务器不同步状态等问题
- 性能：枪械开/闭栓音效不再每次生成都重新解码；读档只重建一次贴图

### 本次其它调整

- 霰弹枪（MP133 / MP153 / AA12）暂时不支持安装任何配件
- 全部配件重量统一为 0.1
- 单倍瞄准镜瞄准时间：MRS −0.1s、EOTech 553 −0.2s、DeltaPoint / ACRO P-1 −0.15s

### 安装

1. 删除旧的 `BepInEx/plugins/CUTarkovWeaponMod*` 目录
2. 解压本包得到 `CUTarkovWeaponMod/`（含 `CUTarkovWeaponMod.dll`、`Framework/`、`Lang/`），放入 `BepInEx/plugins/`
3. 依赖：**CUTarkovMedicalMod** + **CUCoreLib ≥ 1.0.4**
