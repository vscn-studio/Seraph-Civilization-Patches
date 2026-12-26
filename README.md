# Seraph Civilization Patches

Vintage Story 整合包兼容补丁，模组 ID 为 `vsscpmod`，版本为 `1.0.19`，支持游戏 `1.22.3+`。客户端和服务端均需安装同一发布包，相关兼容功能随对应模组启用。

[更新日志 / Changelog](CHANGELOG.md)

## 功能

| 范围 | 功能 |
| --- | --- |
| 制作 | RKN 制作数量、物品消耗和异常耐久修复，Toolsmith 工具柄配方兼容 |
| 搬运 | Logging 与 Carry On 树干库存保护、搬运解锁。Stone Quarry 石板由 Carry On 搬运并保留方块实体内容，不添加石板专属负重 |
| 方块 | 围栏连接变化时保留加固与锁定数据，Fields of Salt 岩石连接兼容 |
| 花坛与花期 | 同时安装 Flowerbeds 和 Seasonal Flowers 时，服务端按 `seasonalflowers.json` 的 `OnlyBloomsAsBeeFood` 设置统计花坛蜜源。开启后按花坛位置和各花种的花期判断，关闭时保留原始计数。 |
| 雕刻方块 | 移植原版 1.23.0-pre.4 的区块加载修复，防止融雪后雕刻方块隐形。检测到原版已有修复时跳过移植补丁。加载区块时仍会自动校正旧存档的覆雪状态。 |
| Scaffolding 1.4.1 | 修复客户端清理模型缓存后，木制或竹制脚手架整体隐形、顶板或底座缺失的问题。可继续使用内存优化模式。 |
| FoodShelves 3.x | 修复首次同步或恢复柜门、抽屉、冰和水的动画时柜体不可见的问题。启用 Offline No Spoil 后由它负责修复，本模组跳过两处渲染补丁。 |
| QP Chisel Tools 1.17.9 | 手刨按显示模式工作。手刨和高级缩放仪只统计实际改动，空操作保留耐久和撤销记录。门工具首次设关门时使用目标形状，之后由服务端读取复制内容。联动选择按工具槽分开保存。 |
| 车船与石板 | 车船连续货位占用、石板装卸和旧存档石板回收 |
| 坐骑护甲 | Jaunt 处理坐骑受伤时跳过物品数据不完整的装备槽，保留有效护甲的减伤和耐久消耗 |
| 捕捉与马具 | Catch Livestock 的右键和独立捕捉键跳过 Equus 成年马，避免拦截 Jaunt 的马具拆卸操作。幼马和其他动物沿用原捕捉规则。 |
| 马拉手推车 | Equus 成年马可通过马辕牵引 Cartwright’s Caravan 的宽车和窄车。挂接后马、马辕和车共用地形碰撞箱，遇阻会一起停住并保持连接。制作、挂接和解挂步骤见游戏内生存手册《马拉手推车》。 |
| 渲染 | Toolsmith 和玩家网格恢复，Dead 存活玩家可见性兼容，披风渲染恢复及失效纹理图集防护 |
| 界面 | 创意分类滚动、Jaunt 骑乘 HUD、Komet 快捷键和中文字体兼容 |
| 技能与生理 | Seraph Leveling 与 SLSS 技能效果面板 |
| Commercially 0.1.1 | 修复未渲染过可换材质模型时退出世界的空引用异常，保留原有模型释放流程 |
| 海草 | 兼容 Valley of Ashes 1.5.1 和 1.5.2 的掉落补丁。与 Wild Farming Fork、Long-term food 共用时保留海草段和植物残渣 |
| 物品与资产 | Billposting 张贴与取下、VintageCanvas 绘画与纹理、Envelopes 戒指预览及 Candela 火把修复 |
| 配方与显示 | 披风、蜂箱木桶、硫酸铬、派、Long-term food 配方与食品兼容 |
| 乡村烹饪 | 烤盘可放在围石篝火或石烤炉的烹饪空间煎肉。副手持夹钳操作，按配方加入配菜和炖液后，主手空手取盘，移入预热的石烤炉烘焙空间烤熟 |
| 晾晒架 | Cottage Industry 晾晒架优先使用 Butchering 烟熏配方。支持 Rustic Cookery 的红肉大肉、野味大肉和整鱼，以及 Primitive Survival 的禽肉、腌制禽肉、鱼片和四种捆扎肉。 |
| 启动 | Komet 与 Primitive Survival 共存兼容 |
| 信息限制 | 时间、坐标、调试信息与查询命令限制，Immersive Maps 坐标界面兼容 |

同时安装 Seraph Leveling 与 SLSS 时，按 C 可在人物界面查看“技能效果”。旧存档的拖运石板可在双手空手时用 Shift＋右键放置并收回材料。放置前请清理遮挡的草丛，并确保下方有完整支撑。

## 指令

| 指令 | 权限与条件 | 用途 |
| --- | --- | --- |
| `/vsscpmod` | 玩家 | 查看服务端指令提示 |
| `/vsscpmod info status` | 管理员玩家，`controlserver` | 查看自己的信息限制状态，省略 `status` 时效果相同 |
| `/vsscpmod info off` | 管理员玩家，`controlserver` | 解除自己本次连接的信息限制，重连后恢复默认 |
| `/vsscpmod info on` | 管理员玩家，`controlserver` | 恢复自己的信息限制 |
| `/vsscpmod info reload` | 管理员玩家，`controlserver` | 重载信息限制配置并同步在线玩家 |
| `/vsscpmod fixstack` | 玩家，启用 RKN 兼容 | 清除主手物品的 RKN 异常耐久属性 |
| `/vsscpmod trunkrelease` | 玩家，启用 Logging 搬运兼容 | 将手中搬运的树干放到身旁并解除双手锁定 |
| `/vsscpmod chiselrefresh` | 管理员玩家，`controlserver` | 校正并重新同步当前维度半径 16 格内已加载的原版雕刻方块和微方块。显示请求刷新、校正和跳过空数据的数量。 |
| `/vsscpmod horseplowcleanup` | 管理员，`controlserver`，已禁用 Horse Plow | 清理已加载区域的旧犁、掉落物、犁绳及其区域存档记录，并为此世界启用后续区域加载时的犁绳清理。 |
| `.vsscpmod inventory start` | 客户端，已进入世界 | 开启 30 秒库存鼠标交互诊断 |
| `.vsscpmod inventory stop` | 客户端 | 停止库存诊断，日志标记为 `[vsscpmodinvdiag]` |

升级后，服务端随区块加载自动校正旧存档中原版雕刻方块和微方块的覆雪记录，正常保存世界即可。如果客户端仍然看不见方块或能穿过它，请管理员靠近受影响位置执行 `/vsscpmod chiselrefresh`。即使服务端记录正常，命令也会重发雕刻数据。两种方式都不会重建已变成空气、缺少方块实体或丢失材质和形状的方块。

从 1.0.12 或更早版本升级后，请在受影响的世界重新执行一次 `/vsscpmod horseplowcleanup` 并正常保存世界。命令分别统计当前犁绳和区域存档中的记录，同一条绳可能同时计入两项。重启后继续检查新加载区域中的 Horse Plow 1.1.2 主绳和副绳。重新启用 Horse Plow 时暂停清理。

## 配置

配置保存在服务端游戏数据目录的 `ModConfig` 中，启动时自动生成。Carry On 的石板移速与饥饿惩罚使用 Carry On 自身配置。

### `vsscpmod-privacy.json`

修改后使用 `/vsscpmod info reload` 生效。

| 字段 | 默认值 | 作用 |
| --- | --- | --- |
| `InformationRestrictionsEnabled` | `true` | 信息限制总开关 |
| `HideTime` | `true` | 隐藏精确时间 |
| `HideCoordinates` | `true` | 隐藏坐标 |
| `HideDebugInfo` | `true` | 隐藏相关调试信息 |
| `BlockInformationCommands` | `true` | 按对应信息限制拦截查询命令 |
| `HideImmersiveMapsCoordinateUi` | `true` | 隐藏 Immersive Maps 坐标界面 |
| `RedactCoordinateNotifications` | `true` | 隐去通知中的坐标 |

`vsscpmod-quarry-carry.json` 不再生成或读取。旧版本留下的同名文件不会施加石板背包栏、减速、数量或动作限制。

## 晾晒架烟熏

需要满足 Cottage Industry 原有的烟熏条件。整鱼保留鱼种和生长阶段，切过的大肉保留剩余份数。Primitive Survival 的红肉、野味肉、禽肉、鱼肉每捆产出四份对应的烟熏肉，按晾晒架原有操作逐份取下。

旧版只有“已烟熏”标记的肉，放回架子再取下即可转换为已注册的对应成品。蛇肉和蟹肉没有专属烟熏成品，沿用晾晒架的“已烟熏”标记和保鲜倍率。

## 数据文件

以下路径相对于各端游戏数据目录。

| 路径 | 内容 |
| --- | --- |
| `Logs/client-main.log`、`Logs/client-debug.log` | 客户端渲染、兼容及库存诊断日志 |

## 版权

马辕模型作者为 KitamuraEri。

FoodShelves 柜体渲染修复及测试移植自 VSCN-Studio 的 Offline No Spoil 1.6.1-pre.5。该上游部分及其授权仍按原有第三方声明处理。

Copyright (c) 2026 HansJack。项目自有内容保留所有权利，禁止再次分发。第三方内容仍按各自声明处理，详见 LICENSE。
