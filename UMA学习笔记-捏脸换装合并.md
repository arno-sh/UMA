# UMA 学习笔记：捏脸 · 换装 · Mesh 合并 · 贴图合并

> 基于本仓库 `E:\work\UMA`（UMA 3.1f6 / 包版本 3.1.6，Unity 6.3+）。
> 文中 `路径:行号` 都指向本仓库真实代码，可直接跳转阅读。

---

## 0. 一句话理解 UMA

**UMA 是一个"运行时烘焙器"**：你编辑的是一堆**数据资产**（种族、槽位、贴图、配方、DNA），
玩家在屏幕上看到的是**烘焙产物**（一张合并后的 Mesh + 一张图集 + 一个材质 + 一套骨骼）。

所以 UMA 里没有"给角色加一件衣服"这种操作，只有：

> 改数据 → 标脏（dirty flag）→ 生成器只重跑被标脏的那几个阶段 → 换掉烘焙产物

**理解了"标脏粒度"，就理解了 UMA 一半的性能设计和全部换装/捏脸的代价模型。**

---

## 1. 项目地图

| 目录 | 作用 |
|---|---|
| `UMAProject/Assets/UMA/Core` | 运行时核心：生成器、合并器、图集、DNA、骨架、编辑器工具 |
| `UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts` | 生成管线主体（生成器 / Mesh / 贴图 / 材质 / 数据） |
| `UMAProject/Assets/UMA/Core/DynamicCharacterSystem` | `DynamicCharacterAvatar`、WardrobeRecipe、Collection |
| `UMAProject/Assets/UMA/Core/Scripts/NewDNA` | 新 DNA 系统（`DNA` + `DNAEffect_*`） |
| `UMAProject/Assets/UMA/Core/Scripts/DNA*` `DNAPlugins` | 旧 DNA 系统（`DynamicDNAConverterController` + 插件） |
| `UMAProject/Assets/UMA/UMA3` | 示例内容：种族、384 个 wearable 资产、DNA 资产、示例场景脚本 |
| `UMAProject/Assets/UMA/SRP/Samples/Scenes` | **所有示例场景都在这里**（`U3-*.unity`） |
| `UMAProject/Assets/UMA/Docs` | 官方文档（学习时优先读这个） |

核心运行时文件（按重要性）：

- [UMAGeneratorBuiltin.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorBuiltin.cs) — 生成器主循环、六阶段调度
- [UMAGeneratorPro.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorPro.cs) — 图集分组 + 矩形装箱 + UV 重映射
- [UMADefaultMeshCombiner.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMADefaultMeshCombiner.cs) — Mesh 合并主实现
- [SkinnedMeshCombiner.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/SkinnedMeshCombiner.cs) — 顶点/骨骼/索引拼接算法
- [TextureMerge.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureMerge.cs) + [TextureProcessPro.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureProcessPro.cs) — 图集绘制
- [UMAData.cs](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAData.cs) — 脏标记、DNA 应用、材质片段
- [DynamicCharacterAvatar.cs](UMAProject/Assets/UMA/Core/DynamicCharacterSystem/Scripts/DynamicCharacterAvatar.cs) — 换装/捏脸/存档 API

---

## 2. 通用心智模型（先看这节，四块知识都挂在这上面）

### 2.1 六个数据资产

| 资产 | 是什么 | 类比 |
|---|---|---|
| `RaceData` | 种族定义：骨架、T-Pose、基础配方、DNA 集合、兼容性、wardrobeSlots 区域表 | 类定义 |
| `SlotDataAsset` | 一个蒙皮网格（身体/衣服/头发/鞋），带骨骼权重、UV、BlendShape、材质引用 | 网格资源 |
| `OverlayDataAsset` | 一张/一组贴图 + 颜色通道 + 材质引用（albedo、normal、mask…） | 贴图资源 |
| `UMAMaterial` | 材质定义：若干 **channel**（每 channel 出一张贴图）+ 4 种 MaterialType | 材质规范 |
| `UMAWardrobeRecipe` / `UMAWardrobeCollection` | 配方：把 slot + overlay + 颜色 + DNA 打包成"一件可穿的东西" / "一整套" | 装配清单 |
| `DNA` / `DNAGroup` | 一个 0..1 的滑块 + 它对骨骼/BlendShape/贴图/颜色的影响列表 | 参数定义 |

### 2.2 一次生成的六个阶段（`UMAGeneratorBuiltin.GenerateSingleUMA`）

入口 [UMAGeneratorBuiltin.cs:867](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorBuiltin.cs#L867)：

| # | 阶段 | 代码 | 触发条件 |
|---|---|---|---|
| 1 | `meshCombiner.Preprocess` + `PreApply`（旧 DNA 预处理） | :937 / :3115 | 每次 |
| 2 | `NewDNAPreApply`（新 DNA 预处理） | :963 | `race.useNewDNA` |
| 3 | **贴图**：`UMAGeneratorPro.ProcessTexture` | :969-976 | `isTextureDirty` |
| 4 | **Mesh**：`UpdateUMAMesh`（内部 `meshCombiner.UpdateUMAMesh`） | :983-991 | `isMeshDirty` |
| 5 | **身体/骨骼/BlendShape**：`UpdateUMABody` → `ResetToTPoseAndApplyDNA` → `NewDNAPostApply` | :998-1003 / :3123 | `isShapeDirty` |
| 6 | 收尾：种族 BlendShape、法线、bounds、`skeleton` 提交 | :1058-1064 | 每次 |

如果第 5 步没被标脏，走 `ApplyRendererOnlyDNA`（:3100）——**只把 BlendShape 权重和材质属性写回 renderer，不做任何 build**。

### 2.3 脏标记 → 代价表（背下来这一张表）

```
isTextureDirty  →  重绘图集 + 重挂材质       （~几 ms/角色，取决于图集分辨率）
isMeshDirty     →  重拼网格 + 重映射 UV      （最贵，取决于顶点/骨骼数）
isShapeDirty    →  重置骨架 + 应用 DNA       （中，1 次 Animator 刷新）
（都不脏）      →  只写 BlendShape/材质属性  （几乎免费）
```

常见操作的映射：

| 你做的操作 | 脏标记 | 实际重做 |
|---|---|---|
| DNA 只驱动 BlendShape / 材质属性 | 无 | 只写权重（[DNAEffect_BlendShape.cs:42](UMAProject/Assets/UMA/Core/Scripts/NewDNA/DNAEffect_BlendShape.cs#L42)） |
| DNA 驱动骨骼（缩放/旋转/位移） | `isShapeDirty` | 骨架重算，不走 Mesh 合并 |
| DNA 驱动 MeshModifier（顶点雕刻） | `isMeshDirty` | 重拼网格 |
| DNA 驱动颜色 / Overlay UV | `isTextureDirty` | 重绘图集 |
| **换一件衣服** `SetSlot + BuildCharacter` | `Dirty(true,true,true)` | **全量：DNA + 贴图 + 网格** |
| 只改颜色 `SetRawColor` | `Dirty(false,true,false)` | 只重绘图集 |
| 换种族 | 全量 + 重建骨架 | 最贵 |

换装全量重建的证据：`SetSlot` 只写字典，`BuildCharacter` 最终走
[UMAAvatarBase.cs:81](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAAvatarBase.cs#L81) 的
`umaData.Dirty(true, true, true)`。

**这就是"捏脸便宜、换装贵"的根本原因**，后面每节都会回到这张表。

---

## 3. 捏脸（DNA + BlendShape + 表情）

### 3.0 "DNA" 这个词是什么意思

借的是生物学比喻：**DNA 是角色的"基因表"**，即一小组 `名字 → 0..1 浮点数`，决定这个角色长什么样。
它**不含网格、不含贴图**，只含参数；网格和贴图是它"表达"出来的结果（所以代码里到处是
`DNA expression`、`ExpressionPhases` 这类词）。

比喻贴切的三个原因：

| 生物学 | UMA |
|---|---|
| 基因信息量极小，却能决定整个身体 | 存档只存 `names[] + values[]`（[AvatarDefinition.cs](UMAProject/Assets/UMA/Core/DynamicCharacterSystem/Scripts/AvatarDefinition.cs#L190)），几 KB 重建整个角色 |
| 基因可遗传、可混合、可随机 | `DNARangeAsset` 里有 `means / spreads / deviations`，随机角色就是从"基因池"按均值±散布采样（[DNARangeAsset.cs:290](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/DNARangeAsset.cs#L290)） |
| 基因型 ≠ 表现型 | 同一套 DNA 换 race / 换衣服依然有效，只是"表达"结果不同 |

⚠️ **DNA ≠ BlendShape**。DNA 是参数（如 `eyeSize = 0.7`），BlendShape 只是它的一种实现方式；
同一个 DNA 也可以表达成"缩放骨骼""改颜色""改 UV""顶点雕刻"。

### 3.1 两套 DNA 系统，按种族二选一

| | 新系统（UMA 3） | 旧系统（UMA 2 遗留） |
|---|---|---|
| 资产 | `DNA` + `DNAEffect_*`（`[SerializeReference]` 多态列表） | `DynamicDNAConverterController` + 插件 |
| 判定 | `RaceData.useNewDNA == true` | false |
| 组合能力 | 一个 DNA 一个标量，效果列表可叠加 | `DNAEvaluatorList` 可多 DNA 加权 + `masterWeight` |
| 全局处理 | 无 | `overallModifiers`（身高/体重/半径） |

关键互斥点：[RaceData.cs:170-183](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/RaceData.cs#L170)
—— `useNewDNA` 为真时 `dnaConverterList` 直接返回 `null`，旧管线整体失效。

### 3.2 数值变换链（所有 effect 共用）

```
滑块 0..1
  → curve.Evaluate(value)          // AnimationCurve，可做死区/非线性
  → minMapping + v*(max-min)       // 映射到实际数值
  → 写入具体目标（骨骼 / BlendShape / 颜色 / UV / MeshModifier）
```

代码：[DNAEffect.cs:137-144](UMAProject/Assets/UMA/Core/Scripts/NewDNA/DNAEffect.cs#L137)。
双向滑块用 `min=-1, max=1` + 曲线中点，单向用 `0..1`。

### 3.3 一次捏脸的完整链路

1. UI：`avatar.GetDNA()[name].Set(v)` → 写 `DNAInstance.Value`（示例 [SliderController.cs:52-61](UMAProject/Assets/UMA/UMA3/Scenes/Scripts/SliderController.cs#L52)）
2. `avatar.ApplyDNAChange(name, false)` → `TryGetDNABuildType` → `ApplyDNABuildType`
3. `ApplyDNABuildType`（[DynamicCharacterAvatar.cs:6238](UMAProject/Assets/UMA/Core/DynamicCharacterSystem/Scripts/DynamicCharacterAvatar.cs#L6238)）按 DNA 声明的
   `DNABuildType` 位标记精确标脏：

   ```
   Texture | Mesh | Rig | BlendShape | SharedColors | MeshModifiers | MaterialProperty
   RendererOnly = BlendShape | MaterialProperty     // 不需要 build
   ```
   （[DNAInstanceCollection.cs:16-33](UMAProject/Assets/UMA/Core/Scripts/NewDNA/DNAInstanceCollection.cs#L16)）
4. 若需要 build：`Dirty(rig, texture, mesh)` → 生成器队列 → 六阶段
5. 骨骼类：`ResetAll` + `GotoTPose` + `NewDNAApply`（先 base pose 再 non-base）→ `skeleton.SetScale/SetRotation`
6. BlendShape 类：`NewDNAPostApply` → `SetBlendShapeWeight(name, mapped*100)`

**关键细节**：骨骼 effect 在每次 build 前会按 bone hash 回滚到"应用 DNA 之后"的基线，避免累加；
值等于 `defaultValue` 时效果被整体跳过（所以调回默认值时要确认 BlendShape 仍被
`ApplyRendererOnlyDNA` 写回）。

### 3.4 骨骼 vs BlendShape：不是口味问题，是"衣服跟不跟"

| | 骨骼驱动（BoneScale / BoneTranslate / BoneRotate / BonePose） | BlendShape 驱动 |
|---|---|---|
| 影响范围 | 骨架层级变换，**所有蒙皮到该骨骼的东西都跟随**（衣服、鞋、头发自动跟） | 只移动**带同名 shape 的顶点**，衣服**不会自动跟** |
| 运行时代价 | 中（骨架重置 + 1 次 Animator 刷新） | 极低（只写 weight） |
| 数据代价 | 无额外顶点数据 | 顶点 × 帧数，build 主线程时间 |
| 适用 | 身高、胖瘦、腿长、头身比等**整体比例** | 面部五官、肌肉、表情等**局部细节** |

要让衣服跟随身体 BlendShape：烘焙时用 `Assets > UMA > Transfer Blend Shapes To Selection`
把身体 shape 的位移写进衣服自己的 mesh（[UMABlendShapeTransferWindow.cs](UMAProject/Assets/UMA/Core/Editor/Scripts/UMABlendShapeTransferWindow.cs)），
运行时靠"同名 + 同权重"各写一次，**不是自动继承**。

### 3.5 表情 / Viseme / 皱纹：三层叠加

| 层 | 机制 | 代码 |
|---|---|---|
| 旧表情 `UMAExpressionPlayer` | `UMAExpressionSet` 的 posePair，本质是**骨骼 pose** | `UMAExpressionPlayer.cs` |
| 新表情 `DynamicExpressionPlayer` | `UMAExpressionGroup` 里的 **DNA 资产**，按 `ExpressionEffectPhase` 分 lane；BlendShape 走 `LateBlendShape` 直接写权重 | `DynamicExpressions/DynamicExpressionPlayer.Runtime.cs` |
| 皱纹 | **不进网格，是贴图**：每帧把表情值折成 ~15 个 zone weight 驱动 `_WrinkleMap` | `UMAExpressionWrinkles.cs` |

坑：DNA 和表达式驱动同名 BlendShape 时，**后写的赢**。

### 3.6 制作一个捏脸参数的实操步骤

1. `Assets > Create > UMA > DNA > DNA Group`，设 `DNAArea`（Face / Body）
2. `Assets > Create > UMA > DNA > DNA Item`，**资产名就是 DNA 的 ID**，设 `defaultValue`
3. 在该 DNA 的 Inspector 里 `Add New Effect Settings` → 选 `Bone Scale` / `Blend Shape` / … → 填 Curve / Min / Max → `Add Effect`
4. 把 DNA 拖进 DNAGroup
5. Race 上勾 `Use New DNA System`，把 DNAGroup 拖到 `DNACollection`
6. DCA 上 `Live DNA` 加实例，拉滑块验证

示例 DNA 资产可直接参考：`UMAProject/Assets/UMA/UMA3/DNA/Face/*.asset`（如 `eyeSize`、`chinPosition`、`BrowPosition`）。

### 3.7 捏脸常见坑

| 坑 | 说明 |
|---|---|
| 改 DNA 资产名 = 换 key | 旧存档里的 DNA 会变成 Unknown |
| `defaultValue` 效果被跳过 | 想让"回默认"也生效，需要 effect 的 `AppliesAtDefaultValue` |
| 骨头名/BlendShape 名大小写敏感 | `headSize` ≠ `HeadSize`，找不到就静默跳过 |
| 接缝法线 | 同位置多份顶点必须当 battle buddies 一起处理，**不能用 `RecalculateNormals`**，用 `UMABuddyNormals` |
| BlendShape 内存 | 零权重的 shape 也占内存；用 `RaceData.PrebakedBlendshapes` / `UnbakedShapesToInclude` 控制 build 剔除 |
| MeshModifier 与 BlendShape 双驱动 | 同一个变形会叠加成双倍 |

---

## 4. 换装（Wardrobe / Recipe / DCA）

### 4.1 数据模型

```
RaceData.Regions (= wardrobeSlots: Chest/Legs/Feet/...)   ← 可用槽位表
RaceData.baseRaceRecipe  ─┐
                          ├─ Merge → UMARecipe（最终 slot 列表 + 颜色 + DNA）
UMAWardrobeRecipe ────────┘
   ├─ slots[]        → SlotDataAsset   （网格）
   ├─ overlays[]     → OverlayDataAsset（贴图，带 colorIdx）
   ├─ colors[]       → OverlayColorData（共享色，按 name 对齐）
   └─ packedDna[]    → UMADna
```

- `UMAWardrobeCollection` 不是可穿的东西，是"**按种族分组的 recipe 名单**"，一次装一整套
  （`SetSlot(collection)` 会被转成 `LoadWardrobeCollection`）。
- recipe 在文件里就是一段 **JSON**（`recipeString`），反序列化成 `UMAPackRecipe`：
  `slotsV3[] / colors[] / sharedColorCount / packedDna[]`。
  字段级细节见 [UMAPackedRecipeBase.cs](UMAProject/Assets/UMA/Core/Scripts/UMAPackedRecipeBase.cs) 的 `UMAPackRecipe`。

### 4.2 换一件衣服到底发生了什么

| 步 | 发生了什么 | 位置 |
|---|---|---|
| 1 | `SetSlot(recipe)`：种族兼容性校验 → **只写字典** `_wardrobeRecipes[slot]` | [DynamicCharacterAvatar.cs:2655](UMAProject/Assets/UMA/Core/DynamicCharacterSystem/Scripts/DynamicCharacterAvatar.cs#L2655) |
| 2 | `BuildCharacter(true)`：按种族 wardrobeSlots 顺序遍历，收集 `Hides/HideTags/suppressWardrobeSlots/OverrideDNA`，`replaces` 分流 | :5122 |
| 3 | `LoadCharacter`：载基础配方 → `SetRace` → `AddWardrobeRecipes` → 跨种族修正 → MeshHide 重算 → overlay 排序（cutout 置后） | |
| 4 | `Merge`：槽位按 `HasRace` 过滤，**共享色按 name 合并** | `UMAData.cs` |
| 5 | `UpdateSameRace()` → `umaData.Dirty(true,true,true)` | [UMAAvatarBase.cs:81](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAAvatarBase.cs#L81) |
| 6 | 生成器队列 → 六阶段全跑 | `UMAGeneratorBuiltin.cs:881` |

**最重要的实践结论**：`SetSlot()` 本身不触发任何重建，**必须再调 `BuildCharacter()`**。
标准写法（示例 [NewUMAGUI.cs:202-209](UMAProject/Assets/UMA/UMA3/Scenes/Scripts/NewUMAGUI.cs#L202)）：

```csharp
avatar.SetSlot(recipe);
avatar.BuildCharacter(true);
```

而**换颜色**只走贴图段：

```csharp
avatar.SetRawColor(colorName, colorData, true);   // 内部 Dirty(false, true, false)
```

### 4.3 三种"换"的粒度对比

| 操作 | 重建范围 | 前提 |
|---|---|---|
| 换一件衣服 | 全量（贴图 + 网格 + 形状） | — |
| 只换颜色 | 只重绘图集 | 槽位集合、overlay 顺序与尺寸、材质集合、图集分辨率都不变 |
| 只改 DNA | 视 DNA 声明的 BuildType 而定 | — |

⚠️ "只换图"是我说的颜色路径，**不是换装的自动优化**。如果图集排版变了却没重拼网格，
`slot.UVArea` 还是旧的 → UV 错位。

### 4.4 性能与内存：真正的优化是"复用"，不是"跳过重建"

- **材质数 = 不同 `UMAMaterial` 的个数 × RendererAsset 个数**（按 overlayList + rendererAsset 去重，
  [UMAGeneratorPro.cs:429-443](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorPro.cs#L429)）。
  引入一个新材料 = 多一个 submesh + 多一张图集。
- **同一个 `UMAMaterial` 的所有 slot 共用一个 GeneratedMaterial / 一套图集**——所以"衣服都用一个材质"是省图集的第一原则。
- **生成资源复用**（`reuseGeneratedMeshes` / `reuseGeneratedTextures`）：按输入指纹（overlay 栈、rect、贴图对象/revision、
  shader、尺寸格式…）精确比对，命中就直接复用上一份 Mesh / 图集。
  **"同款不同色"很便宜，是因为网格指纹命中，只剩图集重绘。**
- **LOD**：改三角形只改 index range，不重建；换槽/改贴图分辨率才重建。

### 4.5 资产发现与运行时换装

- 索引：`UMAAssetIndexer` 按 `compatibleRaces`（含跨兼容展开）建立
  `race → wardrobeSlot → recipe` 三级表；查询 API：`GetRecipes(race)`、`GetRecipesForRaceSlot(race, slot)`。
- 运行时按名字换装：`SetSlot(UMAAssetIndexer.Instance.GetRecipe(name))` → `BuildCharacter()`。
  **名字 = UMA 资产名，不是路径。**
- Addressables：`LoadCharacter` 会先把 base recipe + 所有 wardrobe 的 label 并集 `Preload`，
  所以构建**跨帧**、`GenerateNow` 不可用、`GetCachedRecipe` 不缓存。

### 4.6 做一个鞋/裙子的 recipe

1. `Assets > Create > UMA > Wardrobe > Recipe`（代码注册路径，[UMAWardrobeRecipe.cs:110](UMAProject/Assets/UMA/Core/DynamicCharacterSystem/Scripts/UMAWardrobeRecipe.cs#L110)；
   文档里写的 `UMA > DCS > Wardrobe Recipe` 是旧路径，**以代码为准**）
2. **Race Settings**：拖入 RaceData（存的是种族名，靠索引解析）
3. **Wardrobe Settings**：`wardrobeSlot` 不能是 `None`（否则 `SetSlot` 直接 return false）
4. 防穿刺三件套：`Hides`（整槽隐藏，如鞋隐藏 `Feet`）、`MeshHideAsset`（三角面级）、`HideTags`（按 tag）
5. Slots 页：加 `SlotDataAsset` → 加 `OverlayDataAsset`；**材质必须与槽一致**
6. 共享色：overlay 勾 `Use Shared Color`，名字和 DCA 颜色表**完全一致**
7. 自检：`Assets > UMA > View Recipe JSON` 看 `slotsV3 / overlays / colors` 结构

### 4.7 换装常见坑

- `SetSlot` 后不调 `BuildCharacter` → 屏幕没反应
- `UMAWardrobeRecipe.replaces` 只是元数据，**运行时不生效**（真正生效的是 `Hides/suppressWardrobeSlots`）
- 槽位菜单是空的 → 没加兼容种族
- `Slots look OK` 只验证 slot id 可解析，**不验证 overlay/材质/兼容性**
- 多选 recipe 批量修：`Assets > UMA > Examine Wearables`

---

## 5. Mesh 合并

### 5.1 输入 / 输出

- **输入**：`UMAData.umaRecipe.slotDataList`（每个 slot 带 meshData、subMeshIndex、material、meshModifiers、meshHideMask）
- **输出**：每个 **RendererAsset 一个 `SkinnedMeshRenderer`**，共享网格名为 `UMAMesh`
- 常规角色 = **1 个 renderer + 1 个 Mesh**；只有 slot 显式指定不同 `UMARendererAsset` 才会裂成多个
- **submesh 数 = 该 renderer 下 GeneratedMaterial 数**（不是 slot 数）；开 Second Pass 再翻倍

### 5.2 合并算法（顺序拼接，不是"焊接"）

> 合并后顶点数 ≈ **各 slot 顶点数之和**。同位置的多份顶点仍然保留多份。

1. `EnsureUMADataSetup`：准备 renderer、合并 MeshHideMask、准备骨架
2. 按 rendererAsset 过滤材质 → `BuildCombineInstancesFiltered` 为每个材质片段建 `CombineInstance`
   （[UMADefaultMeshCombiner.cs:772](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMADefaultMeshCombiner.cs#L772)）
3. **骨骼归并**：按 bone hash 升序归并去重；每个源骨骼 `TranslateBoneIndex`，
   按 `(hash, bindPose 矩阵)` 分配目标索引——**同一 hash 不同 bindPose 会占多个目标槽**
4. **顶点通道**：`vertexCount = Σ source.vertices.Length`，逐源 `Array.Copy`
   （vertices / normals / tangents / uv / colors / boneWeights），`slotData.vertexOffset` 记录块起点
5. **索引**：预计算每个目标 submesh 长度，把源索引 `+ vertexOffset` 写入；
   有 mask 时走 `MaskedCopyIntArrayAdd` 丢三角形
6. **16/32 位索引**：`vertexCount > 65535` 时切 `IndexFormat.UInt32`
   （[UMADefaultMeshCombiner.cs:503-509](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMADefaultMeshCombiner.cs#L503)）
7. **收尾**：BlendShape 按名字并集复制 / 烘焙、UV 重映射到图集矩形、submesh descriptor、bounds、`bindposes`、`renderer.bones`

主算法入口：[SkinnedMeshCombiner.cs:141](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/SkinnedMeshCombiner.cs#L141) `CombineMeshes`。

### 5.3 接缝与 battle buddies（本项目的一条硬规则）

- **battle buddies** = 同一位置的多份顶点（UV 岛边缘的复制点、两个 slot 相接处的点）
- 合并只做拼接，副本仍在，索引各指各的面
- `Mesh.RecalculateNormals()` 按顶点索引算 → 每份副本只拿到自己那一侧的面 → **缝上出现亮边/黑边**
- 正确做法：把同位置顶点当成**一个表面点**，共享一个法线。用 `UMABuddyNormals`
  （按包围盒尺度取容差 + 位置量化分桶 → 累计邻域面法线 → 写给组内全部顶点）
- 硬边例外：两侧 `normalSides` 不同时，各自保留自己的法线，但位置仍然算同一个点
- **规则**：slot/角色法线一律用 `UMABuddyNormals`，**不要用 `Mesh.RecalculateNormals()`**

### 5.4 MeshHideAsset：只改索引

每个 submesh 一个三角形 BitArray；合并时作为 `triangleMask` 丢弃三角形。
**顶点数不变、几何不动、不影响其他 slot**——这也是"挖洞很便宜"的原因。

### 5.5 四种合并器怎么选

| 合并器 | 特点 | 何时用 |
|---|---|---|
| `UMADefaultMeshCombiner` | 全托管单线程，最易调试，特性最全 | 编辑器排错、无 Burst |
| `UMAJobifiedMeshCombiner` | Job + Burst，索引/骨骼/UV 并行 | 多角色频繁重建 |
| `UMAIncrementalMeshCombiner` | 分帧（默认 2ms 软预算），削峰不降总耗时 | 运行时创造器、人群、帧率优先 |
| `UMABoneBaking*Combiner` | 烘焙骨骼、只保留 humanoid、按 bindpose 重蒙皮 | 静态 NPC、移动端；切换需整角色重建 |

耗时来源：顶点通道拷贝、boneWeight 重映射、索引拷贝、UV 重映射、bounds、BlendShape 帧、
`SetVertices/SetBoneWeights/SetSubMeshes/UploadMeshData` 等 **Mesh API 调用次数**。

### 5.6 亲手验证（实验设计见第 8 节）

- 选中角色的 `UMARenderer` 子物体 → `SkinnedMeshRenderer.sharedMesh` 看顶点/三角形数、IndexFormat
- `UMAData` 检视面板按 slot 显示 `vertexOffset / vertexCount`
- `UMA/Debug/Runtime Data Viewer`、`UMA/Tools/Mesh Tools/Export OBJ`

---

## 6. 贴图合并（图集烘焙）

### 6.1 两段式：先"排"，再"画"

```
排（UMAGeneratorPro）                     画（TextureProcessPro + TextureMerge）
Start() 收集 fragment                     RenderTexture.GetTemporary
  → GenerateAtlasData() MaxRects 装箱       → DrawAllRects 逐层 Graphics.DrawTexture
  → OptimizeAtlas() 裁到 2 的幂            → 后处理（normal swizzle 等）
  → UpdateUV() 重写 mesh UV                 → 拷回 Texture2D / GPU 压缩 / 直接给 RT
```

入口：[UMAGeneratorPro.cs:677](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorPro.cs#L677) `ProcessTexture`
→ [TextureProcessPro.cs:245](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureProcessPro.cs#L245) `ProcessTexture`
→ [TextureMerge.cs:229](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/TextureMerge.cs#L229) `DrawAllRects`。

### 6.2 一张图集是靠什么分组的

- `GeneratedMaterial` 的 key = **`(overlayList, rendererAsset)`**，而 `FindOrCreateGeneratedMaterial` 的 key =
  **`(UMAMaterial, rendererAsset)`**
- **一个 GeneratedMaterial = 一套图集 = 每 channel 一张贴图**
- overlayList 相同的后续 slot 标 `isRectShared`，**不重复占矩形**
- 所以（`Atlas` 类型下）：**图集数 ≈ 不同 `UMAMaterial` × RendererAsset 个数**，而不是 slot 数
  —— 去重只在 `materialType == Atlas` 时生效（[UMAGeneratorPro.cs:88-105](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAGeneratorPro.cs#L88)），
  `NoAtlas` 是每个 fragment 各建一套

### 6.3 rect 尺寸、装箱、裁边

- rect 尺寸 = **base overlay 第 0 通道纹理**的尺寸 × `resolutionScale` × `slotData.overlayScale` × sourceUVRect
  → **所有通道共用同一矩形和 UV 布局**（各通道源图必须同尺寸同 UV）
- 装箱：`MaxRectsBinPack`（不允许旋转），fragment 按像素面积降序
- `FitMethod` 三种：`DecreaseResolution` / `BestFitSquare` / `MultipleHeuristics`
- ⚠️ `fitAtlas=false` 时**溢出矩形会被跳过而不是缩小** → "贴图莫名消失"
- `OptimizeAtlas` 把图集反复减半到刚好装下（`cropResolution`）→ 所以你看到的图集往往 **不是** `atlasResolution` 那么大
- `UpdateUV` 把 `atlasRegion` 归一化后写回 mesh UV（`UMADefaultMeshCombiner` 里也有一份 `RecalculateUV`）

### 6.4 UMAMaterial 的 channel 机制

`UMAMaterial.channels[]` 每项：`channelType / textureFormat / materialPropertyName / DownSample /
ConvertRenderTexture / UseExistingTextureForChannel / NeverCompress`
（[UMAMaterial.cs:163](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAMaterial.cs#L163)）。

- **一个 overlay 同时影响所有通道**：外层循环是通道，内层才是 overlay 栈
- Metallic / AO / Smoothness **不是独立通道类型**，而是同一张打包图（如 `_MaskMap`）的不同分量，
  语义由消费 shader 决定
- 合成着色 = `tex * _Color + _AdditiveColor`（`_Color` = `channelMask`，`_AdditiveColor` = `channelAdditiveMask`）

四种 `MaterialType`（[UMAMaterial.cs:155](UMAProject/Assets/UMA/Core/StandardAssets/UMA/Scripts/UMAMaterial.cs#L155)）：

| 类型 | 行为 |
|---|---|
| `Atlas` | 多 slot 打包共享（默认，最省 draw call） |
| `NoAtlas` | 仍合成但不打包，每 slot 各自材质/贴图 |
| `UseExistingMaterial` | 直接用材质，不合成 |
| `UseExistingTextures` | 通道强制为 TintedTexture，直接赋纹理并 tint |

### 6.5 图集复用

- 逐通道独立签名（快路径 `TryDescribeAtlasInputs` / 慢路径 `DescribeAtlas`）
- 命中 → 租约式共享 `UMACachedAtlas`，最后一个 owner 释放才销毁
- **没有"区域级重绘"**：要么整通道命中，要么整通道重画
- 若加了 `AtlasUpdated` 监听、自定义 compositor、运行时改了未注册 revision 的贴图 → 整通道旁路缓存

### 6.6 图集爆了怎么办（按顺序试）

1. 合并 / 共享 overlay（同 overlayList 引用 → `isRectShared` 不占位）
2. 降低 overlay 源尺寸（rect 由 base overlay 尺寸决定）
3. 降低 `slotData.overlayScale`
4. 开 Source UV Cropping
5. 通道 `DownSample`
6. 最后才升 `atlasResolution`（显存 ×4）

UDIM / Texture2DArray 是**另一条正交路线**（离线烘焙 + 自定义 shader 采样 array），
UMA 的图集管线不会自动把 UDIM tiles 变成 array。

### 6.7 贴图常见坑

| 坑 | 说明 |
|---|---|
| `fitAtlas=false` | 溢出被丢弃而不是缩小 |
| `keepConvertedTexturesReadable` 默认 false | 之后 `ReadPixels/EncodeToPNG` 会失败 |
| 手工 Destroy 共享图集/材质 | 会破坏租约，交给 UMA 释放 |
| 重建顺序 | 必须先 `RetainPreviousAtlases` 再 `CleanTextures`，否则没变的图集也会被销毁重画 |
| mipmap | GPU 拷贝前必须 `GenerateMips`，否则低 mip 全黑 |
| 移动端 | 每通道 RT 峰值叠加，建议关 `convertRenderTexture` |

---

## 7. 四块知识怎么串起来（三个"因果链"）

**链 1：一个 UMAMaterial → 一套图集 → 一个 submesh → 一次 draw call**
换装引入新材料 → 图集 +1、submesh +1、draw call +1。所以美术规范的第一条是"衣服共用材质"。

**链 2：脏标记 → 代价**
捏脸用 BlendShape = 零 build；用骨骼 = 一次骨架重算；用 MeshModifier = 重拼网格；
换装 = 全量。**给策划的滑块选 effect 类型时，就是在选性能预算。**

**链 3：battle buddies 贯穿所有环节**
合并会复制顶点 → 法线必须按位置归并 → 布料/身体接缝不能裂 → slot 生成、法线编辑、
顶点雕刻（MeshModifier）、BlendShape 转移全都得遵守同一条规则。

---

## 8. 动手路线（建议按顺序做）

### 阶段 A：先把它跑起来（30 分钟）

打开 `UMAProject/Assets/UMA/SRP/Samples/Scenes/U3-Character Creator.unity`。
点角色、拖 DNA 滑块、换衣服、换颜色，**每个操作都开一次 Profiler**，观察
`TextureChanged / SlotsChanged / DnaChanged` 计数（生成器上有这些统计字段）。

### 阶段 B：捏脸（1 天）

- 场景：`U3-How to Use a Slider to control DNA.unity`
- 读：[SliderController.cs](UMAProject/Assets/UMA/UMA3/Scenes/Scripts/SliderController.cs) 理解"滑块 → GetDNA().Set → ApplyDNAChange"
- 实验 1：把某个面部 DNA 的 curve 改成"中间平、两端陡"，看死区效果
- 实验 2：对比"骨骼驱动"与"BlendShape 驱动"同一个五官，观察**衣服是否跟随**
- 实验 3：对衣服跑一次 `Transfer Blend Shapes To Selection`，重复实验 2

### 阶段 C：换装（1 天）

- 场景：`U3-How to equip items.unity`
- 读：[NewUMAGUI.cs:202-209](UMAProject/Assets/UMA/UMA3/Scenes/Scripts/NewUMAGUI.cs#L202)（SetSlot + BuildCharacter 标准写法）
- 实验 4：连续换两件同槽衣服，用 Frame Debugger 看 submesh 数与材质数变化
- 实验 5：只改颜色（`SetRawColor`），确认只有贴图阶段在跑
- 实验 6：做一个自己的 recipe（`Assets > Create > UMA > Wardrobe > Recipe`），走完 Race/Wardrobe/Slots/颜色 四页

### 阶段 D：Mesh 合并（1 天）

- 实验 7：选中 `UMARenderer`，记录 `sharedMesh.vertexCount`；删一件衣服再记一次，
  差值应等于该 slot 的顶点数；核对 `vertexOffset + vertexCount` 是否首尾相接
- 实验 8：给外套加 `MeshHideAsset`，确认**顶点数不变、索引数变小**
- 实验 9：`UMA/Tools/Mesh Tools/Mesh Combiner Switcher` 切 Default / Jobified / Incremental，
  对比耗时、顶点数、bounds、IndexFormat
- 实验 10：`UMA/Normal Viewer` 对 body+shirt 做一次 Scan，看跨 slot 法线不一致点

### 阶段 E：贴图合并（1 天）

- 实验 11：给同一 slot 加 3 层 overlay，build 后用
  `UMA/Avatar/Runtime/Save Selected Avatar Atlas Textures` 导出每通道 PNG，
  标注每层落在图集的哪个矩形
- 实验 12：复制 UMAMaterial，把某通道 `DownSample` 改成 2 / 4，对比输出尺寸与耗时
- 实验 13：开 `reuseGeneratedTextures`，建两个同款角色，看 `Log Cache Diagnostics` 的命中与旁路原因

### 阶段 F：进阶（选做）

- 给 `UMAJobifiedMeshCombiner` 打点，量化 Mesh API 调用次数的占比
- 写一个最小自定义 combiner（继承 `UMADefaultMeshCombiner`，只覆写 `CombineMeshesForRenderer`）
- 读 `Decals` / `HairCards` / `ClothesDesigner` 三个插件，看它们如何复用上面的机制

---

## 9. 工具与菜单速查

| 目的 | 路径 |
|---|---|
| 全局入口 | `UMA > Welcome to UMA` |
| 资产索引 | `UMA > Global Library` |
| 建槽位 | `UMA > Content Creation > Slots > Slot Builder` |
| 建配方 | `Assets > Create > UMA > Wardrobe > Recipe`（代码路径） |
| 从槽+overlay 快速建配方 | `UMA > Content Creation > Wardrobe > Create Wardrobe Recipe from selected slot and overlay` |
| 建 DNA | `Assets > Create > UMA > DNA > DNA Item` / `DNA Group` |
| 模型转 UMA | `UMA > Model to Race & Clothing...` |
| 检查资产 | `Assets > UMA > Examine Slots / Overlays / Wearables / UMAMaterials` |
| 看配方 JSON | `Assets > UMA > View Recipe JSON` |
| 转移 BlendShape | `Assets > UMA > Transfer Blend Shapes To Selection` |
| 法线检查 | `UMA > Tools > Mesh Tools` / `UMANormalViewer` |
| 切合并器 | `UMA > Tools > Mesh Tools > Mesh Combiner Switcher` |
| 导出合并网格 | `UMA > Tools > Mesh Tools > Export OBJ` |
| 导出图集 | `UMA > Avatar > Runtime > Save Selected Avatar Atlas Textures` |
| 贴图工具 | `UMA > Textures > Texture Tools / Texture Utilities / Create MaskMap` |
| 运行时数据 | `UMA > Debug > Runtime Data Viewer` / `Selected UMA Diagnostics` / `Render Texture Diagnostics` |
| 性能基线 | `UMA > Testing > Generation Baseline...` |

---

## 10. 推荐阅读顺序

**文档（先读，每篇只读你当前需要的部分）**

1. `Docs/!GettingStarted.md` — 把工程跑起来
2. `Docs/!README.md` 的 "How UMA Fits Together" — 建立全局图
3. 捏脸：`NewDNASystem.md` → `DNACreationGuide.md` → `OptimizingBlendshapes.MD` → `BlendshapeTransfer.md` → `DynamicExpressionPlayer.md`
4. 换装：`DynamicCharacterAvatar.md` → `WardrobeRecipeEditor.md` → `ExamineWearables.md` → `UMAAssetIndexer.md`
5. 合并：`MeshCombiners.md` → `IncrementalMeshCombiner.md` → `MeshHideAssets.md` → `AtlasAndMeshReuse.md` → `GeneratedResourceReuse.md`
6. 贴图：`UMAMaterial.md` → `OverlayDataAsset.md` → `AtlasAndMeshReuse.md` → `SourceUVCropping.md` → `Textures-UDIM-Arrays.md`

**代码（按调用链读，不要按目录读）**

```
生成器:   UMAGeneratorBuiltin.GenerateSingleUMA (867)
  ↓
贴图:     UMAGeneratorPro.ProcessTexture (677) → GenerateAtlasData (910) → OptimizeAtlas (1233) → UpdateUV (1300)
          → TextureProcessPro.ProcessTexture (245) → TextureMerge.DrawAllRects (229)
  ↓
网格:     UMADefaultMeshCombiner.UpdateUMAMesh (367) → BuildCombineInstancesFiltered (772)
          → SkinnedMeshCombiner.CombineMeshes (141)
  ↓
DNA:      DNAInstanceCollection → DNA.GetBuildType → DNAEffect_*.Apply/PostApply
          → UMAData.ResetToTPoseAndApplyDNA (1467) → UMAGeneratorBuiltin.UpdateUMABody (3123)
```

---

## 11. 一页速查表

| 问题 | 答案 |
|---|---|
| 一次生成跑几步？ | 预处理 → 贴图 → 网格 → 骨架/DNA → 收尾 |
| 换装为什么贵？ | `Dirty(true,true,true)`，三段全跑 |
| 捏脸为什么便宜？ | BlendShape 类 DNA 只写权重，零 build |
| 图集有几张？ | ≈ 不同 `UMAMaterial` × RendererAsset 个数 |
| submesh 有几个？ | = 该 renderer 下的 GeneratedMaterial 数（Second Pass 翻倍） |
| 合并会焊接顶点吗？ | 不会，顶点数 ≈ 各 slot 之和 |
| 接缝法线怎么算？ | 按位置归并（battle buddies），用 `UMABuddyNormals` |
| 挖洞改什么？ | 只改索引，`MeshHideAsset` 的 triangleMask |
| 图集为什么不是 1024²？ | `OptimizeAtlas` 减半到刚好装下 |
| 真正省性能的开关？ | 生成资源复用（网格/图集指纹）+ 共材质 + BlendShape 捏脸 |

---

## 12. 待确认 / 存疑（学习时留意）

- `isAtlasedMaterialDirty` 在 3.1f6 **不存在**，只有 `isMeshDirty / isShapeDirty / isTextureDirty / isAtlasDirty / needsMaterialClear`。
- "换同材质衣服只重绘图集"**没有自动路径**：`UpdateSameRace()` 无条件三脏全标。想省必须满足
  "槽位集合 + overlay 顺序尺寸 + 材质集合 + 图集分辨率"全不变，且装箱排序按面积降序（非稳定排序），
  同尺寸 overlay 的顺序不保证可复现。
- 文档 `WardrobeRecipeEditor.md` 里的菜单路径 `Assets > Create > UMA > DCS > Wardrobe Recipe` 已过时，
  代码实际是 `Assets/Create/UMA/Wardrobe/Recipe`。
- 32 位索引阈值是 `vertexCount > 65535`（保守值；65536 顶点时最大索引 65535 其实还能用 UInt16）。
- `UMABuddyNormals` 与 renderer 的 Recalculate Normals 是两套实现（后者按角度阈值），结果不必完全相同。
- UMA 图集管线**不会自动**把 UDIM tiles 变成 texture array。

---

*本笔记由源码与 `Assets/UMA/Docs` 交叉核对整理；行号以 3.1f6 当前 checkout 为准，升级版本后请重新验证。*
