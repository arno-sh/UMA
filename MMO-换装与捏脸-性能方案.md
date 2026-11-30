# MMO 换装 / 捏脸 性能方案

> 面向"部件换装 + 同屏几十个玩家"的 MMO。以本仓库 UMA 3.1f6 为参照系——
> 它默认是**角色创建器配置**（1~4 个角色、每人一张独立图集），直接搬到 MMO 会爆。
> 本文讲清：哪些方案在 MMO 里必须放弃、MMO 的四层结构、以及 UMA 里哪些机制能直接用。

---

## 1. 先把问题重新定义

单机里"换装性能"= 一次重建要多久。
MMO 里它变成 **四个账本同时放大 N 倍**：

| 账本 | 单角色 | 同屏 50 人 | 放大因子 |
|---|---|---|---|
| Draw call | 1~8 | 50~400（阴影再翻倍） | 角色数 × 部位数 |
| 显存（贴图） | 1~4 MB | **50~200 MB**（若每人独享） | 角色数 |
| 蒙皮 | 15k 顶点 × 75 骨 | 75 万顶点/帧 | 角色数（与合并无关） |
| CPU 生成尖峰 | 5~30 ms | 进主城瞬间 **几百 ms** | 同时 spawn 数 |

但真正决定成败的只有一个量：

> **M = 同屏角色中"外观组合"的唯一数量**
> **N = 同屏角色数**

- 如果 **M ≈ N**（每个玩家都独一无二）：所有共享、缓存、instancing 全部失效，只能硬扛。
- 如果 **M << N**（大量 NPC/守卫/同款玩家）：一份 mesh + 一张图集服务几十个实例，成本几乎与人数无关。

**所以 MMO 换装的第一性原理不是"怎么合并"，而是"怎么把 M 压到远小于 N"。**
下面所有手段都在服务这一句话。

---

## 2. 先判死刑：不适合 MMO 的方案

### 2.1 每角色独立图集（UMA 默认路径）

UMA 的 overlay 合成 = 每人跑一次 MaxRects 装箱 + 逐通道 RenderTexture 绘制 + readback。

- 显存：50 人 × 2 MB = 100 MB 起
- 每张图集都是独立 texture → 无法 GPU instancing，SRP Batcher 也只能按材质分组
- 生成时 RT 峰值叠加，移动端直接掉帧

**例外**：角色创建器 / 预览 / 玩家自己那一个角色（N=1）。这正是 UMA 的设计目标。

### 2.2 运行时逐层叠加贴图

overlay 栈每层一次 draw、每通道一张 RT。用于"玩家自己"没问题，用于同屏所有人就是灾难。

**MMO 的替代**：贴图在**离线**就画好、UV 预先分配好、运行时零合成。
（UMA 里对应 `MaterialType.UseExistingTextures` 或干脆不用 UMA 的图集管线。）

### 2.3 身体 BlendShape 体型（几十上百个 shape）

- 数据量 = 顶点数 × shape 帧数，随 mesh 走
- Unity 每个 SMR 逐 shape 求值，成本 ≈ 顶点数 × 激活 shape 数
- 为了不同体型不穿插，常被迫把体型烘成"每人一份独特 mesh" → 失去共享，M 直接等于 N

**例外**：**脸**可以用 BlendShape。头 3~5k 顶点、20~40 个 shape，且 **mesh 可以共享**——
BlendShape 权重是 per-renderer 的，100 个玩家可以共用同一个 head mesh，只是 weight 不同。
**身体**请用骨骼缩放或预烘焙体型变体。

### 2.4 颜色烘进图集

UMA 的 `channelMask` 是把颜色**乘进图集像素**的——这导致"同一件衣服 8 种配色 = 8 张图集"。
MMO 必须把染色移到**材质属性 / 顶点色 / 调色板**上（见第 5 节）。

### 2.5 任意部件自由组合 + 每组合预烘焙

部件组合数是**维度相乘**：10 个部位 × 每部位 20 件 = 天文数字。
只能对"高频组合"预烘焙，其余走运行时组合 + 缓存。

### 2.6 每次 spawn 同步合并网格

一次合并 5~30 ms；进主城 20 人同时来 = 卡半秒。
必须：队列 + 分帧预算 + 异步 job + 预热。

### 2.7 每角色一个 unique Avatar / 昂贵 Animator

humanoid `Avatar` 可以按种族共享；`Animator` 每角色一个，其状态机开销在几十人时才是真瓶颈
（远景人群应改为手动采样动画或烘焙）。

---

## 3. MMO 的四层结构

### L0 数据层：外观 = 一个紧凑描述符

```c
struct Appearance {
  uint16 raceId;
  uint8  bodyDNA[8];      // 身高/胖瘦/腿长… 量化到 0..255
  uint8  faceDNA[24];     // 脸型
  uint16 equip[12];       // 每个部位的 itemId（0 = 空）
  uint8  dye[12][3];      // 染色 RGB
  uint8  flags;           // 隐藏/披风物理开关…
}   // ≈ 120~200 字节
```

- 服务端只存这个，**永远不下发 mesh/贴图**
- 客户端按它选资产；校验也在这里做（防伪造装备）
- 带**资源版本号**，避免旧客户端读新装备表崩溃
- UMA 的 `AvatarDefinition` 就是同一思路，但它是 JSON，MMO 要二进制 + 量化

### L1 资产层：共享才是王道

一个种族 = 1 套骨架 + 1 个 body mesh + **2~4 个共享材质**。

服装按部位切，**所有部位的 UV 预先分配到共享图集**：

```
race_human_atlas_2048
├── UV 区 A: 身体皮肤/脸        (固定)
├── UV 区 B: 上衣 0..N          (新衣服只能往空闲区加)
├── UV 区 C: 下装 0..N
├── UV 区 D: 头发/眉毛
└── UV 区 E: 通用配件/武器
```

**这是整个方案的地基，也是最容易返工的一步。** 规范一旦定错（比如允许某件衣服自带 4K 贴图），
后面所有缓存和批处理都会失效。

要点：

- 新内容只能"追加"到空闲 UV，**不能改动已发布区域的 UV 布局**
- 单件衣服的分辨率预算固定（如 512×512 格子），不允许自由发挥
- 材质数量硬上限（body / cloth / hair / weapon = 4），超了就是新的 draw call
- 骨架和 bindpose 全种族统一（跨种族要么换骨架，要么烘焙）

### L2 组合层：三选一（或混用）

| 方案 | 每角色 draw call | 换装成本 | Mesh 内存 | 适用 |
|---|---|---|---|---|
| **(a) 分部位渲染** | 部位数（5~8） | **0**（换 mesh 引用） | 共享，1 份/件 | 玩家、近距离、需要"随时可换" |
| **(b) spawn 时合并** | **1** | 重建（5~30ms） | 每人 1 份（除非缓存） | 中近距离、组合重复率高 |
| **(c) 合并 + 签名缓存** | 1 | 首次建，之后命中 | 1 份/组合 | NPC、人群、最优解 |

> ⚠️ **合并不能减少蒙皮开销。** 1 个 30k 顶点的合并 mesh 和 6 个部件合计 30k 顶点，
> GPU 蒙皮量完全一样。合并省的是 **draw call**，代价是 **每人一份 mesh 内存**。
> **所以"合并"的价值在"共享"，不在"合并"本身**——如果每个玩家都独一无二，
> 合并反而更亏（内存涨、还不能 instancing）。

生产上的常见组合：

- **玩家自己**：(a) 分部位，保持可编辑、可即时换装
- **队友/附近玩家**：(c) 签名缓存，组合重复时共享
- **NPC/人群**：完全预烘焙 + instancing（见下）

### L3 渲染层

| 手段 | 作用 | 备注 |
|---|---|---|
| LOD0/1/2 | 顶点从 25k 降到 2k | LOD1 可合并成单 mesh |
| Impostor / billboard | 远景人群 2 个三角形 | 30m 外基本看不出差别 |
| 挖洞（hide body） | 被衣服盖住的身体顶点删掉 | 直接省蒙皮成本，还避免穿插 |
| GPU instancing | 同 mesh + 同 material 才生效 | 军队、守卫、同款人群 |
| 距离/数量上限 | 同屏最多 K 个"完整"角色 | 其余降 LOD 或只画轮廓 |

### L4 调度层

- **生成队列 + 每帧预算**：UMA 的 `MaxMultiStepWorkMilliseconds = 2ms`
  （[UMAGeneratorBuiltin.cs:233](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorBuiltin.cs#L233)）、
  NPC 快捷路径 8ms/帧
- **异步 job**：合并、图集、蒙皮准备都能分帧
- **预热**：进主城/换线前，按"热门组合"预建模板
- **缓存淘汰**：外观签名做 key 的 LRU

---

## 4. 把 M 压下去：六个手段

| # | 手段 | 效果 |
|---|---|---|
| 1 | 共享图集 + 固定 UV 分区 | 消除"每人一张贴图" |
| 2 | 外观签名缓存（mesh + atlas） | 相同组合 M→1 份资源 |
| 3 | 染色走参数，不烘图 | 颜色不再产生新资源 |
| 4 | **装备分层** | 把组合维度从 10 个降到 3~4 个（见下） |
| 5 | 距离降级（LOD/impostor） | 远景不参与组合计算 |
| 6 | 数量上限 + 优先级 | 玩家 > 队友 > 附近 > 远景 |

### 手段 4 详解：装备分层（MMO 最关键的设计决策）

传统 MMO"按职业等级整体换"本质就是**把所有部件压成一个维度**，所以组合数极小。
现代 MMO 想保留自由度，正确做法不是"全自由"，而是**分层**：

| 层 | 内容 | 变化频率 | 实现 |
|---|---|---|---|
| **低频层** | 身体、上衣、下装 | 换装备时 | 归入"套装/外观模板"，走**整换**（预烘焙或缓存） |
| **高频层** | 武器、头盔、披风、肩甲 | 随时 | 独立渲染，套在同骨架上 |
| **装饰层** | 染色、纹身、贴花、发光 | 随时 | 全参数化，零资源 |

这样：
- 低频层组合数 = 套装数（几十），可预烘焙
- 高频层只有 3~4 个部件，自由组合也不爆炸
- 装饰层完全不产生新资源

> **一句话：把"自由度"卖给玩家，把"组合数"留给引擎。**
> 你能接受的组合数 ≈ 你愿意承受的独特资源数，先定这个预算，再设计外观系统。

---

## 5. 染色放哪里：四种方案对比

| 方案 | 显存 | 批处理 | 精度 | 适用 |
|---|---|---|---|---|
| 烘进图集（UMA 做法） | **每种配色 1 张图** | 差 | 高 | 角色创建器、静态预览 |
| 材质属性（per-material） | 1 张 | SRP Batcher 好 | 高 | 少量固定配色（如阵营色） |
| `MaterialPropertyBlock`（per-renderer） | 1 张 | **破坏 SRP Batcher** | 高 | 少量角色 / 玩家自己 |
| GPU instancing + instanced color | 1 张 | 需同 mesh | 高 | 军队、同款 NPC |
| 顶点色 tint | 1 张 | **完美** | 8bit/通道 | 服装分区染色（mask + tint） |
| 调色板贴图（palette index） | 1 张 | 好 | 中 | 多部件共享一个 palette |

**推荐组合**：

- 贴图里存 **可染区域 mask + 灰度底色**，shader 做 `base * tint`
- 玩家/少量角色：`MaterialPropertyBlock` 传 tint（牺牲批处理换灵活）
- 同款人群：GPU instancing + instanced 属性
- 多部件统一配色：一块 palette 贴图 + 每顶点 index

> UMA 里这条线是反的：`OverlayColorData.channelMask` 被乘进图集像素
> （[TextureMerge.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureMerge.cs) 的 `_Color / _AdditiveColor`），
> 所以"换色 = 重绘图集"。MMO 必须改成运行时参数。

---

## 6. 预算表（按项目调整）

| 指标 | PC MMO | 移动 MMO |
|---|---|---|
| 同屏角色（完整渲染） | 50 | 20 |
| draw call / 角色（含阴影） | ≤ 8 | ≤ 4 |
| 材质 / 角色 | ≤ 4 | ≤ 3 |
| 顶点 LOD0 / LOD1 / LOD2 | 25k / 8k / 2k | 12k / 4k / 1k |
| 骨骼 / 角色 | ≤ 90 | ≤ 60 |
| 独享贴图 / 角色 | **0** | **0** |
| 共享图集 / 种族 | 2048² BC7 ≈ 5.6 MB | 1024² ≈ 1.4 MB |
| 外观数据 / 人 | ≤ 256 B | ≤ 256 B |
| 首次生成（异步） | ≤ 16 ms | ≤ 24 ms |
| 缓存命中 | ≤ 0.2 ms | ≤ 0.2 ms |

自检：**"如果同屏 50 人都是不同玩家，我的显存和 draw call 会是多少？"**
如果答案不可接受，说明 M 还没压下来。

---

## 7. 按项目规模选方案

| 项目 | 同屏 | 方案 |
|---|---|---|
| 单机 / 角色创建器 | 1~4 | UMA 默认（overlay 合成 + 合并）最优 |
| 小规模联机（MOBA 大厅 / 吃鸡） | 10~20 | 共享图集 + 分部位 + 签名缓存 |
| MMO 主城 | 30~100 | 共享图集 + **套装为主/部件为辅** + 签名缓存 + LOD/impostor |
| 大规模人群（SLG/攻城） | 200+ | 完全预烘焙 + instancing + impostor，放弃实时换装 |

---

## 8. 映射到 UMA：哪些直接用，哪些必须改

| MMO 需求 | UMA 现成机制 | 要改 / 注意 |
|---|---|---|
| 共享图集、零运行时合成 | `UMAMaterial` + `UseExistingTextures` | 放弃 overlay 合成；自己定 UV 分区 |
| 组合缓存 | `UMAResourceReuse`（mesh/atlas 指纹） | 指纹按对象+revision，MMO 要改成"外观签名" |
| 同款人群 | `BuildNPC()` 模板 + 实例共享租约 | 模板是"冻结外观"，编辑要走 `BuildCharacter` |
| 分帧生成 | `UMAIncrementalMeshCombiner`（2ms 预算） | 预算按帧率调 |
| 挖掉身体 | `MeshHideAsset` | 只改索引，顶点数不变（省的是绘制） |
| LOD | `UMASimpleLOD` | 远景 impostor 要自己做 |
| 远景省骨骼 | `BoneBaking` combiner | 切换需整角色重建 |
| 脸型捏脸 | 新 DNA `DNAEffect_BlendShape` | 限制 shape 数；**mesh 可共享**，只权重不同 |
| 体型捏脸 | 新 DNA `DNAEffect_BoneScale` | 便宜（只改骨骼 transform），但要限制范围防穿插 |
| 部件换装 | Recipe + `SetSlot` + `BuildCharacter` | 换装 = `Dirty(true,true,true)` 全量重建，MMO 里要改成"只换 mesh 引用" |
| 染色 | `OverlayColorData` → 烘进图集 | **必须改**成材质属性/顶点色 |
| 外观存档 | `AvatarDefinition`（JSON） | 改二进制 + 量化 |

> 关键认知：**UMA 的换装 API 是"重建式"的**（`SetSlot` → 全量 `Dirty`），
> 因为它假设"一次只编辑一个角色"。MMO 需要的是"引用式"换装（换 mesh 引用，零重建）。
> 两者不是同一个问题，别指望调参解决。

---

## 9. 落地路线（按顺序，别跳）

**P0 美术规范（最贵的一步，做错全返工）**
- 种族/骨架统一；图集尺寸与 UV 分区表；单件分辨率预算；材质上限；骨骼数上限
- 产出：一张"UV 分配表" + 导入检查工具（新资产越界/超尺寸直接报错）

**P1 数据层**
- `Appearance` 结构 + 量化 + 二进制序列化 + 服务端校验 + 资源版本号

**P2 组合层**
- 外观签名（race + 部位 itemId + 染色 + 体型量化）→ 资源缓存 key
- 分帧生成队列 + 预热 + LRU 淘汰

**P3 渲染层**
- LOD 链（LOD1 合并、LOD2 低模、LOD3 impostor）
- hide body、距离/数量上限、instancing（同款人群）

**P4 观测**
- 面板：同屏 draw call、纹理内存、唯一组合数 M、生成耗时 P95、缓存命中率
- **M/N 比值是最重要的一个指标**，它掉下来，其他都好办

---

## 10. 发布前检查清单

- [ ] 同屏 50 人、全身不同外观时，draw call 与显存是否达标？
- [ ] 任意两件服装混搭，UV 是否冲突？（图集分区是否真的互不重叠）
- [ ] 换装是否需要重建 mesh？（若是，能否改成换 mesh 引用）
- [ ] 染色是否产生新图集？（若是，改成参数）
- [ ] 首次进主城的最坏帧耗时？预热是否覆盖热门组合？
- [ ] 远景人群是否还在跑完整骨架和 BlendShape？
- [ ] 每个角色的材质数是否 ≤ 4？每个种族的共享图集是否 ≤ 2 张？
- [ ] 外观数据是否 ≤ 256 B、是否量化、是否有版本号？
- [ ] 身体 BlendShape 是否已全部清除（只保留脸）？
- [ ] 缓存是否有上限和淘汰？会不会因为组合太多把内存吃穿？

---

## 11. 参考工程（按四层对应）

没有"开源的 MMO 换装系统"这种完整工程——它和内容管线、运营策略强绑定，通常会固化在公司内部。但**每一层都有工业级的开源参考**：

| 层 | 参考 | 学什么 |
|---|---|---|
| **L0 数据层** | WoW 的 DBC 表结构（`ItemDisplayInfo.dbc` / `CharSections.dbc` / `CreatureDisplayInfoExtra.dbc`），见 [TrinityCore DBCStructure.h](https://github.com/TrinityCore/TrinityCore/blob/master/src/server/shared/DataStores/DBCStructure.h) 与 [WoW Character Display 解析](https://corepunch.github.io/open-realm/wow-character/) | "外观 = 一串 display id + 8 个贴图组件槽"的经典设计：`CreatureDisplayInfoExtra` 就是逐部位 `ShoulderDisplayId / ShirtDisplayId / LegsDisplayId / BootsDisplayId / GlovesDisplayId / TabardDisplayId / CloakDisplayId…` |
| **L1 资产层** | 同上 + WoW 的 **composite texture**（角色贴图由 8 个组件槽合成一张） | 共享图集 + UV 分区 + 组件化贴图 |
| **L2 组合层** | [Modular Avatar](https://github.com/bdunderscore/modular-avatar)（VRChat 生态，非破坏式换装：骨架合并、BlendShape 同步、mesh 删除、动画合并） | **引用式换装**的正确做法；"把衣服的骨架合进主骨架"的实现细节 |
| **L3 渲染层** | [Unity-Technologies/Animation-Instancing](https://github.com/Unity-Technologies/Animation-Instancing) | 骨骼动画烘焙进贴图 + GPU instancing，1 万角色 ~20 draw call（M=1, N=10000 的标准形态） |
| L3 渲染层（备选） | [chenjd/Render-Crowd-Of-Animated-Characters](https://github.com/chenjd/Render-Crowd-Of-Animated-Characters) | 同类方案，带 LOD；读完两篇能自己写一套 |
| 工具 | [RectangleBinPack](https://github.com/juj/RectangleBinPack)（UMA 装箱用的就是同一个算法）、[UnityMeshSimplifier](https://github.com/whinarn/UnityMeshSimplifier) | 图集装箱、LOD 生成 |

**怎么用这张表**：先看 L3（决定你的人数上限），再看 L2（决定换装是不是零成本），最后才看 L1/L0。
UMA 在这张表里对应 L2 的"合并式"分支 + L1 的"运行时合成"分支——**它的算法部分可学，产品决策部分不可学**。

---

*配套阅读：[UMA学习笔记-捏脸换装合并.md](UMA学习笔记-捏脸换装合并.md)（机制与代码位置）*
