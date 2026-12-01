# 示范种族规格表：HumanMale30（按规范落地）

> 这是把《MMO 捏脸与换装规范》里的抽象数字，落到**一个具体种族**上的样子。
> 用途：给美术/程序当模板，给面试当案例。
> 配套：`Assets/MMODemo/Editor/RaceSpecValidator.cs`（可运行的校验器）

---

## 1. 种族概况

| 项 | 值 |
|---|---|
| 种族名 | `Human Male 3.0` |
| 骨架 | 人形，**90 根骨骼**（人形标准 55 + 面部/衣物矫正 35） |
| 材质数 | **3**（Skin / Cloth / Hair） |
| 图集 | 3 张（2048² / 2048² / 1024²） |
| 部位数 | 9 必需 + 3 可选 |
| 顶点预算 | 身体 ≤ 15k，单件 ≤ 3k，合计 ≤ 25k |
| DNA 参数 | 12 体型（骨骼）+ 40 面部（BlendShape） |

---

## 2. 部位表

| 部位 | 必需 | 归属层 | 互斥 / 隐藏规则 |
|---|---|---|---|
| `Body` | ✅ | 低频 | 永远存在，不可隐藏 |
| `Chest` | | 低频 | 存在时隐藏 `TopUnderlayer` |
| `Legs` | | 低频 | 存在时隐藏 `BottomUnderlayer`；长裙压制 `Feet` 的靴筒 |
| `Feet` | | 高频 | 隐藏 `Body` 的脚部三角面（MeshHide） |
| `Hands` | | 高频 | 隐藏手部；长袖压制短手套 |
| `Shoulders` | | 高频 | 与 `Chest` 的重甲互斥（同一套时二选一） |
| `Head` | | 高频 | 存在时隐藏 `Hair`（或换短发版） |
| `Hair` | | 高频 | 与 `Head` 互斥 |
| `Back` | | 高频 | 与 `Shoulders` 的大披风互斥 |
| `TopUnderlayer` | 可选 | 低频 | 被 `Chest` 隐藏 |
| `BottomUnderlayer` | 可选 | 低频 | 被 `Legs` 隐藏 |
| `Beard` | 可选 | 高频 | 与 `Head` 互斥 |

**规则**：互斥关系必须写在**配方资产的 `Hides` / `suppressWardrobeSlots` 字段里**，不写死在代码。

---

## 3. 材质（3 个，硬上限）

| 材质 | 覆盖 | 通道 | 工作流 |
|---|---|---|---|
| `MMO_Skin` | 身体 + 脸 + 眼 + 睫 + 眉 | `_BaseMap` / `_BumpMap` / `_MaskMap` | **Metallic** |
| `MMO_Cloth` | 所有服装、鞋、手套、护肩、披风 | `_BaseMap` / `_BumpMap` / `_MaskMap` | Metallic |
| `MMO_Hair` | 头发、胡子 | `_BaseMap` / `_BumpMap` / `_Opacity` | Metallic + Alpha |

### MaskMap 通道（Unity 标准布局）

| 通道 | 含义 | 范围 |
|---|---|---|
| R | Metallic | 0 / 1（过渡区才用中间值） |
| G | Ambient Occlusion | 0.4 ~ 1.0 |
| B | Detail Mask | 0（本种族不用） |
| A | Smoothness（= 1 − Roughness） | 0.05 ~ 0.9 |

**染色 mask 不放贴图**，放**顶点色 R 通道**（详见第 5 节）。

---

## 4. 图集布局

### Skin 图集 2048²

```
┌─────────────────┬─────────────────┐
│ 身体正面        │ 身体背面        │
│ [0.00,0.00]     │ [0.50,0.00]     │
│ [0.50,0.50]     │ [1.00,0.50]     │
├─────────────────┼─────────────────┤
│ 头部 / 脸       │ 眼 / 眉 / 睫    │
│ [0.00,0.50]     │ [0.50,0.50]     │
│ [0.50,0.75]     │ [0.75,0.75]     │
├─────────────────┼─────────────────┤
│ 牙齿 / 口腔     │ 预留（新内容）  │
│ [0.75,0.50]     │ [0.75,0.75]     │
│ [1.00,0.75]     │ [1.00,1.00]     │
└─────────────────┴─────────────────┘
```

### Cloth 图集 2048²（8×8 = 64 格，每格 256²）

```
每件服装占 1 格：Chest 12 格 / Legs 12 格 / Feet 8 格
Hands 4 格 / Shoulders 4 格 / Head 6 格 / Back 4 格 / 预留 14 格
```

**硬约束**：
- 新装备只能追加到**预留格**
- 发布后**永不改动已分配区域的 UV**
- 单件贴图不允许超过 256²（越界 = 图集爆）

### Hair 图集 1024²（4×4 = 16 格，每格 256²）

---

## 5. 网格与顶点预算

| 项 | LOD0 | LOD1 | LOD2 | LOD3 |
|---|---|---|---|---|
| 身体 | 15k | 6k | 2k | impostor |
| 单件服装 | 3k | **不做**（0 成本） | 随整体壳 | 不渲染 |
| 全身合计 | ≤ 25k | ≤ 10k | ≤ 3k | 2 tri |

> **部件不做 LOD**：LOD1 靠"少画小件"实现（零资源），LOD2 用整体合并壳。
> 只有单件 >3k 顶点的大型衣物（重甲/大裙摆/披风）才做 1 级 LOD。
> 原因：全装备做 LOD 会让包体 +60%，而省下的顶点会被整体壳完全覆盖。

- 骨骼 ≤ 90，每顶点影响 ≤ 4
- BlendShape **只在头部 mesh**（3~5k 顶点）
- 接缝顶点必须同位置同法线（battle buddies），禁止 `RecalculateNormals`

**顶点色约定**（染色用）：

| 通道 | 含义 |
|---|---|
| R | 染区 mask（1 = 可染） |
| G | 保留（未来做磨损/污渍） |
| B | 保留 |
| A | 1 |

---

## 6. DNA 参数全表

### 6.1 体型参数（12 个，**骨骼缩放**）

| # | 参数 | 作用骨骼 | 范围 |
|---|---|---|---|
| 1 | `height` | Position（根） | 0.85~1.15 |
| 2 | `weight` | Spine / Hip / Thigh | 0.7~1.4 |
| 3 | `muscle` | UpperArm / Forearm / Chest | 0.7~1.3 |
| 4 | `belly` | Spine1 | 0.6~1.5 |
| 5 | `chest` | Chest | 0.8~1.3 |
| 6 | `waist` | Spine | 0.8~1.3 |
| 7 | `hip` | Hip | 0.8~1.3 |
| 8 | `legLength` | Thigh / Shin | 0.9~1.1 |
| 9 | `armLength` | UpperArm / Forearm | 0.9~1.1 |
| 10 | `shoulder` | Shoulder / Clavicle | 0.85~1.15 |
| 11 | `neck` | Neck | 0.9~1.1 |
| 12 | `headScale` | Head | 0.9~1.1 |

> **全部用骨骼的原因**：衣服、鞋、头发、头盔都绑在同一骨架 → 自动跟随，零额外数据。

### 6.2 面部参数（40 个，**BlendShape**，前缀 `face_`）

| 组 | 参数 |
|---|---|
| 眼（8） | `face_eyeSize` `face_eyeSpacing` `face_eyeHeight` `face_eyeDepth` `face_eyeAngle` `face_eyeRound` `face_eyeTilt` `face_eyeWidth` |
| 眉（5） | `face_browHeight` `face_browSpacing` `face_browThickness` `face_browArch` `face_browTilt` |
| 鼻（7） | `face_noseWidth` `face_noseHeight` `face_noseLength` `face_noseTip` `face_noseBridge` `face_nostril` `face_noseProfile` |
| 嘴（8） | `face_mouthWidth` `face_mouthHeight` `face_upperLip` `face_lowerLip` `face_lipThickness` `face_mouthCorner` `face_philtrum` `face_teethVisible` |
| 下巴（5） | `face_chinWidth` `face_chinHeight` `face_chinForward` `face_chinCleft` `face_jawWidth` |
| 颧骨（4） | `face_cheekWidth` `face_cheekHeight` `face_cheekFullness` `face_cheekbone` |
| 脸型（3） | `face_foreheadWidth` `face_foreheadHeight` `face_templeWidth` |

**表情 shape（≤32，前缀 `expr_` / `viseme_`）**：与上面完全隔离，不允许同名。

---

## 7. 装备清单与组合空间

| 部位 | 件数 | 说明 |
|---|---|---|
| Chest | 12 | 套装层 |
| Legs | 12 | 套装层 |
| Feet | 8 | 高频 |
| Hands | 4 | 高频 |
| Shoulders | 4 | 高频 |
| Head | 6 | 高频 |
| Back | 4 | 高频 |
| Hair | 8 | 高频 |

**组合空间计算**（按规范公式）：

```
原始组合 = 12 × 12 × 8 × 4 × 4 × 6 × 4 × 8 = 8,847,360
```

**远超预算**。所以必须分层收敛：

| 层 | 策略 | 结果 |
|---|---|---|
| 套装层（Chest+Legs） | 预烘焙 20 套，不可自由混搭 | **20** |
| 高频层 | 只允许 武器 × 头饰 × 披风 同时变化 | 8 × 6 × 4 = 192 |
| 装饰层 | 染色参数化 | ×1 |

```
M = 20 × 192 = 3840     ← 仍然太高
```

**再收敛**：高频层按"战斗/生活/节日"状态下发，同屏只允许同一状态：

```
M = 20 × 8（武器）= 160    ← 可接受（PC）
移动端：M = 6 套 × 4 武器 = 24
```

---

## 8. 外观描述符（网络同步用）

```c
#pragma pack(push,1)
struct MMOAppearance {          // 116 B
    uint8  version;             //  1   资源版本
    uint16 raceId;              //  2
    uint8  bodyDNA[12];         // 12   0..255 → 0..1
    uint8  faceDNA[40];         // 40
    uint16 outfit[12];          // 24   每部位 itemId（0 = 空）
    uint8  tint[12][3];         // 36   每部位 RGB
    uint8  flags;               //  1   隐藏/物理开关
};                              // 合计 116 B ≤ 128 B
```

**示例（hex）**：
```
01 0100 80 80 80 80 80 80 80 80 80 80 80 80    ← 版本 + 种族 + 12 个体型值（全 0.5）
80 80 ... (40 个)                              ← 40 个面部值
0A00 0B00 0000 0100 ...                        ← 12 个装备 id
FF0000 00FF00 ...                              ← 12 组染色
00                                             ← flags
```

---

## 9. 资源签名（决定缓存命中）

```
签名 = raceId
     + Σ(部位 itemId)
     + Σ(部位 tint)            ← 颜色进签名（否则染色会串）
     + bodyDNA 量化值          ← 骨骼参数不改资源 → 可不进签名（这是骨骼捏脸的优势）
     + faceDNA 量化值          ← BlendShape 参数也不改资源 → 同样可不进签名
     + 材质集合标识
     + 图集分辨率
```

> **关键洞察**：如果体型和面部都不改网格/贴图（骨骼 + BS 方案），那么**签名只需要装备 id + 颜色**。
> 这是"骨骼捏脸 + BS 捏脸"相对于"MeshModifier 捏脸"的最大优势——**捏脸完全不破坏资源复用**。

---

## 10. 校验器输出示例（现状 vs 规范）

在 Unity 里选中 `UMA31_Human_Male.asset`，跑 `MMODemo/规范校验/扫描选中的种族`，大致会看到：

```
# 规范校验报告：Human Male 3.0
── 部位表 ──
  现状（15）：Body, Chest, Legs, Feet, Hands, Head, ...
  ✅ 必需部位：齐全
── 基础配方 ──
  槽位数：272
  ❌ 材质数：7 > 3
     材质清单：UMA3_SkinRealisticSSS_..., LitShaderAlpha_..., UMA_URP_Diffuse_...
  ✅ 身体顶点：16376（含 5 个 UDIM 分区）
  ⚠️ 部位重复：Body_UDIM1001×1, Body_UDIM1002×1 ...
── BlendShape 命名 ──
  ❌ 命名前缀：不符合的示例：headSize, eyeSize, chinPosition ...
── DNA 参数 ──
  ✅ 参数数量：52 ≤ 52
════════ 结论 ════════
通过 6 · 警告 2 · 失败 2
❌ 该种族不符合规范，见上方 ❌ 项
```

**这份报告就是"规范 → 可执行"的证据**：它把"我觉得材质太多"变成"6 项通过、2 项失败、2 项警告"。

---

## 11. 落地顺序（照做）

1. **图集与 UV 分区表**（最贵，改一次全返工）
2. 部位表 + 互斥规则
3. 3 个材质 + MaskMap 通道约定
4. 导入校验工具（没有工具，规范等于没有）
5. 捏脸参数表（可以慢慢加，布局不能）

---

*配套：[MMO-捏脸与换装规范.md](MMO-捏脸与换装规范.md)｜[MMO-面试规则卡.md](MMO-面试规则卡.md)｜校验器：`Assets/MMODemo/Editor/RaceSpecValidator.cs`*
