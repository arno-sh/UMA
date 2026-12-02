# UMA3 DNA 参数中文对照

> 数据来源：`Assets/UMA/UMA3/DNA/` 下的资产，逐个提取了「效果类型」与「作用的骨骼」。
> 默认值都是 **0.5**（0.5 = 不变形）。

---

## 一、体型参数（20 个）

| 参数 | 中文 | 效果类型 | 作用骨骼 |
|---|---|---|---|
| `height` | **身高（整体）** | 缩放 | `Position`（根骨） |
| `legsSize` | 腿长/腿围 | 缩放 + 平移 | Leg、UpLeg、Position |
| `waist` | 腰围 | 缩放 | LowerBackAdjust |
| `belly` | 肚子 | 姿势 | — |
| `chestSize` | 胸围（胸腔） | 缩放 | OuterBreast |
| `upperWeight` | 上半身胖瘦 | 缩放 | Spine / Shoulder / Breast 等 7 根 |
| `lowerWeight` | 下半身胖瘦 | 缩放 + 平移 | UpLeg / Leg / LowerBack 等 6 根 |
| `upperMuscle` | 上半身肌肉 | 缩放 + 平移 | Neck / Spine / Shoulder / Trapezius 等 9 根 |
| `lowerMuscle` | 下半身肌肉 | 缩放 | UpLeg / Leg Adjust |
| `shoulderWidth` | 肩宽 | 姿势 | — |
| `armLength` | 手臂长 | 缩放 | LeftArm、RightArm |
| `armWidth` | 手臂粗 | 缩放 | ArmAdjust |
| `forearmLength` | 前臂长 | 缩放 | ForeArm |
| `forearmWidth` | 前臂粗 | 缩放 | ForeArmAdjust、TwistAdjust |
| `handsSize` | 手大小 | 缩放 | Hand |
| `gluteusSize` | 臀部大小 | 缩放 | Gluteus |
| `legSeparation` | 两腿间距 | 平移 | UpLeg |
| `feetSize` | 脚大小 | 缩放 + 平移 | Foot、Position |
| `feetHighHeels` | 高跟脚型 | 姿势 | — |
| `Fitness` | 健美（体脂/肌肉） | 颜色通道 + 姿势 | — |

> **姿势（BonePose）** 类参数不是简单缩放，而是施加一组预定义的骨骼旋转，所以衣服跟随得更好，但范围受限。

---

## 二、面部参数（39 个，全部骨骼驱动）

| 参数 | 中文 | 效果类型 |
|---|---|---|
| `EyeDilation` | **瞳孔大小** | **BlendShape** ⭐ |
| `eyeSize` | 眼睛大小 | 缩放 |
| `eyeSpacing` | 两眼间距 | 平移 |
| `eyeDepth` | 眼球深浅（凹/凸） | 平移 |
| `eyeRotation` | 眼球转动 | 旋转 |
| `EyePosition` | 眼睛整体位置 | 姿势 |
| `BrowPosition` | 眉毛位置 | 姿势 |
| `foreheadPosition` | 额头前后 | 平移 |
| `foreheadSize` | 额头高度 | 平移 |
| `headSize` | 头大小 | 缩放 |
| `headWidth` | 头宽度 | 缩放 + 平移 |
| `cheekSize` | 颧骨大小 | 缩放 |
| `cheekWidth` | 颧骨宽度 | 平移 |
| `cheekPosition` | 颧骨位置（高低） | 平移 |
| `cheekPronounced` | 颧骨突出度 | 平移 |
| `lowCheekPosition` | 下脸颊位置 | 平移 |
| `lowCheekPronounced` | 下脸颊突出（法令纹） | 平移 |
| `chinSize` | 下巴大小 | 缩放 |
| `chinPosition` | 下巴前后 | 平移 |
| `chinPronounced` | 下巴突出度 | 缩放 |
| `jawsSize` | 下颌角大小 | 平移 |
| `jawsPosition` | 下颌角位置 | 平移 |
| `mandibleSize` | 下颌骨宽度 | 缩放 + 平移 |
| `mouthSize` | 嘴巴大小 | 平移 |
| `lipsSize` | 嘴唇厚薄 | 缩放 |
| `noseSize` | 鼻子大小 | 缩放 |
| `noseWidth` | 鼻翼宽度 | 缩放 |
| `nosePosition` | 鼻子高低 | 平移 |
| `noseCurve` | 鼻梁弧度（鹰钩/上翘） | 缩放 |
| `noseFlatten` | 鼻梁塌陷 | 缩放 |
| `noseInclination` | 鼻子倾斜角 | 旋转 |
| `nosePronounced` | 鼻子突出度 | 平移 |
| `noseBroken` | 歪鼻（断鼻） | 旋转 |
| `earsSize` | 耳朵大小 | 缩放 |
| `earsPosition` | 耳朵位置 | 平移 |
| `earsRotation` | 耳朵旋转 | 旋转 |
| `earsPitch` | 耳朵俯仰 | 旋转 |
| `earsYaw` | 耳朵朝向 | 旋转 |
| `neckThickness` | 脖子粗细 | 缩放 |

⭐ **`EyeDilation` 是唯一用 BlendShape 的**——其余面部全部是骨骼。这就是为什么这套资源有 228 根骨骼。

---

## 三、女性专用（6 个）

| 参数 | 中文 |
|---|---|
| `breastSize` | 胸部大小 |
| `breastWidth` | 胸部宽度 |
| `breastPosition` | 胸部高度 |
| `breastOrientation` | 胸部朝向（外扩/内收） |
| `breastCleavage` | 胸部聚拢（事业线） |
| `Fitness` | 健美（女性版） |

---

## 四、调参注意事项

**① 0.5 是默认值，不是 0**

拖到 0 = 变小/变矮，拖到 0.5 = 不变，拖到 1 = 变大/变高。

**② `height` 的映射是非线性的**

| 滑块值 | 实际缩放 |
|---|---|
| 0.0 | 0.73× |
| 0.5 | 1.00× |
| 1.0 | **1.60×** |

上半段（0.5→1）比下半段（0→0.5）剧烈得多。

**③ `height` 会影响其他参数**

它缩放的是根骨 `Position`，所以其他参数的变形会被一起放大。
建议调参顺序：**先调局部（腿长/手臂），最后调 `height`**。

**④ 极端值会穿模**

骨骼缩放超过 ±30% 时，关节处容易塌陷、衣物容易穿插。规范里建议把范围钳制在 0.3~0.8（对应约 0.85×~1.15×）。

---

## 五、Demo 里怎么看

打开 `AvatarPlayground` 场景，Play：

- 左栏按 **体型在前、面部在后** 分组显示，标签是「英文（中文）」
- 拖滑块 → 点底部「应用（重建一次）」
- 左键拖拽旋转、滚轮缩放

**推荐先试这三个**：

| 参数 | 看什么 |
|---|---|
| `height` | 整体高矮，**衣服鞋跟着缩放**（骨骼捏脸的核心优势） |
| `belly` | 肚子，**衣服跟着鼓** |
| `noseSize` / `chinPosition` | 面部，验证是骨骼在动而不是 BS |

---

*配套：`Assets/MMODemo/Scripts/DnaChineseNames.cs`（对照表代码）、`AvatarPlayground.cs`（演示 UI）*
