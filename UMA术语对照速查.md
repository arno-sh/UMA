# UMA 术语对照速查（从你已有的经验出发）

> 前提：你会 BS 捏脸、骨骼捏脸、老 MMO 的整套换装。
> 这份表只做一件事：**把 UMA 的词，翻译成你已经会的词。**

---

## 0. 为什么你看着晕（三个原因，都不是你的问题）

1. **范式不同**：你以前是**直接操作产物**（`renderer.sharedMesh = xxx`、换 material）。
   UMA 是**操作数据，让它重造产物**——所以你找不到"给这个角色换 mesh"的 API，只有 `SetSlot`。
2. **通用性溢价**：你做的是"固定骨架 + 固定部位"，UMA 要支持"任意骨架 + 任意部位 + 任意组合"，
   于是多出一层"配方（recipe）"和"生成（generator）"。**这层你不需要。**
3. **我文档的组织方式错了**：按六阶段、脏标记、函数行号来写——那是给要改 UMA 源码的人看的，
   不是给要做 MMO 外观的人看的。

---

## 1. 资产对照表

| 你脑子里的东西 | UMA 的名字 | 差别 / 坑 |
|---|---|---|
| 角色模型 / prefab | `RaceData` + 基础 `SlotDataAsset` | Race = 骨架 + T-Pose + 基础配方 + 规则 |
| 一件衣服的 mesh（带蒙皮权重） | `SlotDataAsset` | 多了 UV 区域、BlendShape、材质**不在这里** |
| 一件衣服的贴图 | `OverlayDataAsset` | 带贴图数组、颜色、通道掩码，**UMAMaterial 挂在这里** |
| "这件衣服 mesh+贴图" 打包成一条配置 | `UMAWardrobeRecipe` | 就是"一件装备的资产" |
| 你的换装表（部位 → 装备 ID） | `RaceData.wardrobeSlots`（部位定义）+ DCA 的字典（当前穿着） | 部位在 Race 里定义，穿什么在角色身上 |
| 整套换（职业套装） | `UMAWardrobeCollection` | 一次装一整套 recipe |
| 材质 | `UMAMaterial`（规范） / `GeneratedMaterial`（产物） | 前者是"通道定义"，后者是"一套图集+一个材质实例" |
| 拼合多个 mesh | `SkinnedMeshCombiner` | 顺序拼接 + 骨骼重映射，不是焊接 |
| 打图集 / UV 排布 | `UMAGeneratorPro` + `TextureMerge` | 装箱 + RenderTexture 绘制 + UV 重写 |
| UV 缝上那两份重复顶点 | **battle buddies** | 老问题，UMA 给了个名字（详见第 5 节） |

> ⚠️ **第一个坑**：材质不在 Slot 上，在 Overlay 上。
> `SlotData.material` 其实是"取第一个 overlay 的材质"（`SlotData.cs:171-188`）。
> 所以换贴图顺手换了材质、换了通道数，就会莫名其妙重拼。

---

## 2. 捏脸对照表（你会的东西 → UMA 的名字）

| 你会做的 | UMA 里的名字 | 代价 |
|---|---|---|
| BS 捏脸（SetBlendShapeWeight） | `DNAEffect_BlendShape` | **零重建**，只写权重 |
| 骨骼捏脸（缩放/旋转骨骼） | `DNAEffect_BoneScale / _BoneTranslate / _BoneRotate` | 重建骨架（中） |
| 骨骼姿势（pose 文件） | `UMABonePose` + `DNAEffect_BonePose` | 重建骨架（中） |
| 顶点雕刻 / 变形 | `MeshModifier` / `DNAEffect_MeshModifier` | **重拼网格**（贵） |
| 改颜色 | `DNAEffect_SharedColor` / `OverlayColorData` | 重绘图集 |
| 捏脸参数表（名字→数值） | `DNA` 资产 + `DNAInstance` | — |
| 一组参数（脸/体型分组） | `DNAGroup` → `DNACollection` | — |
| 表情（骨骼 pose 驱动） | `UMAExpressionPlayer` / `DynamicExpressionPlayer` | 运行时每帧 |
| 表情（BS 驱动） | 同上，走 `LateBlendShape` lane | 运行时每帧 |
| 皱纹 | `UMAExpressionWrinkles`（纯贴图，不进网格） | 贴图采样 |

**一句话**：你原来的 BS / 骨骼 / 雕刻三件套，在 UMA 里变成"同一个滑块可以挂三种 effect"。
UMA 并没有发明新的捏脸方式，只是把它们统一成了 `DNA`。

---

## 3. 换装对照表

| 你会做的 | UMA 里的名字 | 差别 |
|---|---|---|
| 职业套装整套换 | `UMAWardrobeCollection` 或"一个 recipe 含多个 slot" | 一样的概念 |
| 部位换装（头/胸/腿/脚） | 每个部位一个 slot，`wardrobeSlot` 字段指定归哪个部位 | 一样 |
| 换装 = 换 renderer.mesh | `SetSlot(recipe)` + `BuildCharacter()` | **UMA 是全量重建**（贴图+网格+骨架），不是换引用 |
| 防穿插：隐藏身体 | `Hides` / `HideTags` / `MeshHideAsset` | MeshHide 只改索引，不删顶点 |
| 同款不同色 | `OverlayColorData` → **烘进图集** | 每色一份图集（MMO 必须改） |
| 换装表存服务端 | `AvatarDefinition`（JSON） | 思路一样，但要改二进制+量化 |

> ⚠️ **第二个坑**：`SetSlot()` 只写字典，**不重建**。必须再调 `BuildCharacter()`。
> 而且要重建三段——这就是为什么"换一件衣服"比"改一个颜色"贵一个数量级。

---

## 4. 三条链路，用你熟悉的词描述

**① 捏一次脸（BS）**
```
滑块 → 参数值 → SetBlendShapeWeight → 屏幕变化
UMA：GetDNA()[name].Set(v) → ApplyDNAChange() → 写权重 → 不重建
```

**② 换一件衣服**
```
你的做法：换 mesh + 换 material
UMA：SetSlot(recipe) → BuildCharacter() → 标脏(贴图/网格/骨架) → 生成器重跑三段 → 换产物
```

**③ 一次生成的实质**
```
收集所有 slot 的 mesh → 拼成一个 mesh（骨骼重映射、submesh 分组）
收集所有 overlay → 画进图集 → 重写 UV
两块产物挂到一个 SkinnedMeshRenderer 上
```
**你以前是手动准备这两块产物；UMA 是运行时算出来。**

---

## 5. 唯一一个真正的新概念：battle buddies

不是新问题，是你早就遇到过的：**UV 缝两边有两份坐标相同的顶点**。

- 合并 mesh 时它们各走各的，索引各指各的面
- `RecalculateNormals()` 会让两份顶点各拿一个法线 → 缝上出现亮边/黑边
- UMA 的规则：同位置顶点视为**一个表面点**，共享一个法线，用 `UMABuddyNormals` 算
- 硬边例外：两侧 `normalSides` 不同时各留各的法线，但位置仍是同一个点

**这条规则值钱**：绝大多数团队在这里翻车，而且现象很怪（只在某些角度/某些 LOD 下出现）。

---

## 6. 做 MMO 的话，UMA 里 80% 的东西你不需要

| UMA 的东西 | 你需要吗 | 原因 |
|---|---|---|
| 六阶段生成管线 | ❌ | 你用预烘焙 + 引用式换装 |
| DNA 系统（DNA/DNAEffect） | ❌ | 你自己有 BS/骨骼捏脸方案 |
| Recipe / Wardrobe / DCA | ❌ | 你自己有换装表 |
| Overlay 运行时合成 | ❌ | 你要离线烘图集 |
| 图集复用 / 签名缓存 | ⭕ 参考思路 | 你会自己写，但可以看它怎么设计 key |
| **Mesh 合并（骨骼重映射）** | ✅ 值得读 | 你要拼部件就得处理 |
| **battle buddies 法线** | ✅ 值得读 | 最容易翻车的地方 |
| **图集装箱 + UV 重映射** | ✅ 值得读 | 离线烘图集就是这套 |
| 骨骼烘焙 / 换骨架 | ⭕ 可选 | 跨种族或远景省骨骼时用 |

**所以"不想学 UMA"是对的——但请只读那 3 个文件**：
`SkinnedMeshCombiner.cs`、`UMABuddyNormals.cs`、`UMAGeneratorPro.cs`（只看 `GenerateAtlasData` + `UpdateUV`）。

---

## 7. 三份文档怎么读

| 文档 | 什么时候读 |
|---|---|
| **本文** | 现在。建立"你的词 ↔ UMA 的词"的映射 |
| [MMO-换装与捏脸-性能方案.md](MMO-换装与捏脸-性能方案.md) | 要设计系统时读。这是**你要做的事**，不是 UMA |
| [UMA学习笔记-捏脸换装合并.md](UMA学习笔记-捏脸换装合并.md) | 只当参考手册，查某个机制细节时翻，**不要通读** |
