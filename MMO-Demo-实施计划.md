# MMO Demo 实施计划（基于 UMA3 现成资源）

> 目标：用仓库里现成的 UMA3 内容（HumanFemale + 384 件 wearable），做一个**部件换装 + 同屏 N 人**的 Demo，
> 用数据回答三个问题：
> 1. UMA 默认配置在 N=50 时到底多惨？
> 2. 每一项优化（组合收敛 / 模板 / LOD / 共享图集）各值多少？
> 3. 达到 60fps 的配置边界在哪里？

---

## 1. 实验设计：每次只改一个变量

这是整个 Demo 的核心。**不要一次加三个优化再测**——那样你永远不知道是哪个起了作用。

| 里程碑 | 唯一变量 | 预期现象 | 记录 |
|---|---|---|---|
| **M0** 基线 | N=1，UMA 默认 | 单个角色的成本 | build 耗时、图集数、材质数 |
| **M1** 全随机 | N=50，**M≈N**（每人不同） | 最坏情况：内存/draw call 线性涨 | FPS、贴图内存、生成总耗时 |
| **M2** 组合收敛 | N=50，**M=5**（普通 build） | 资源复用是否自动生效 | 同上 + 复用命中 |
| **M3** NPC 模板 | N=50，M=5，**BuildNPC** | 除首个外几乎零生成成本 | 生成总耗时对比 M2 |
| **M1.5** 蒙皮档位（免费变量） | `meshDeformation` = CPU / GPU / GPUBatched + `skinWeights` 4→2 | 蒙皮放哪算，值多少 | CPU/GPU 帧时间对比 |
| **M4** LOD | + 3 级 LOD | 远景顶点数/draw call 降 | FPS 提升幅度 |
| **M5** 共享图集（可选，改造） | 离线烘图集 + 引用式换装 | 贴图内存趋近于"种族数"而非"人数" | 贴图内存 |

> **M1.5 为什么单独列**：`meshDeformation` 是 Player Settings 里的一个下拉框，改它不需要动代码。
> 但它决定了蒙皮是 CPU 算、compute 算（每 mesh + 每个激活 BlendShape 一次 dispatch），还是批量 compute 算。
> **安卓端要按最坏情况（CPU 或顶点着色器 skinning）设计**，所以 M1.5 必须测 CPU 档，而不是只测 GPU 档。

每个里程碑的产出：**一份 CSV + 一个截图 + 一句结论**。
最后把六个结论拼成一张表，就是你要的"MMO 方案证据链"。

**预期结果**（提前写下来，用来验证判断）：
- M1 → M2 应该有**数量级**的内存差异，FPS 差异取决于瓶颈
- M2 → M3 生成总耗时应该降到接近 0（只剩 instantiate）
- M4 的收益取决于你的瓶颈是 CPU 还是 GPU

**移动端前提（重要）**：
- 安卓上 compute shader 取决于 GLES 3.1+ / Vulkan，低端机和 GLES 3.0 会 `supportsComputeShaders=false` → 回退。
- 所以**不要把 `GPUBatched` 当基线**。移动端要按"顶点着色器 skinning 或 CPU"设计。
- 六项研究里只有"蒙皮在哪算"依赖 compute；组合收敛、共享图集、引用式换装、合并、LOD 全部不依赖。
- 最终结论以 **Android 真机 Build** 为准，编辑器数据只做相对比较。

---

## 2. 度量口径（先说清，避免自欺）

| 指标 | 定义 | 注意 |
|---|---|---|
| **FPS** | 预热 3s 后，5s 窗口内的平均帧率 | 关掉编辑器其他窗口 |
| **P95 帧时间** | 同一窗口内 95 分位帧时间 | 比平均值更能反映卡顿 |
| **生成耗时** | 从 `BuildCharacter()` 调用到"该角色出图"的墙钟；另记"全部就绪"的总耗时 | UMA 生成器是**串行队列**，N 人需要几十帧 |
| **M / N** | 外观签名去重后的数量 / 总人数 | 这是整个实验的自变量 |
| **贴图内存** | `Texture.currentTextureMemory` | 最能体现"每人一张图集"的代价 |
| **draw call** | 编辑器：`UnityStats.drawCalls`；Build：Frame Debugger 抽样 | 编辑器数字偏大，最终以 Build 为准 |
| **三角形** | `UnityStats.triangles` | 判断是否被 LOD 影响 |

⚠️ **编辑器数据不能当最终结论**。M0~M4 用来做**相对比较**（同一环境下 A vs B），绝对数值请用 Build 版复核一次。

---

## 3. 场景搭建（编辑器装好后照做）

1. 打开 `E:\work\UMA\UMAProject`，等资源导入完成（首次要几分钟）。
2. 菜单 `UMA > Welcome to UMA`，确认管线与内容已配置（如果提示装 URP/HDRP 包，按提示走）。
3. 打开 `Assets/UMA/SRP/Samples/Scenes/U3-Character Creator.unity`，点 Play 确认能出角色。
   **这一步不通过，后面全部无意义。**
4. 新建场景 `Assets/MMODemo/Scenes/Crowd.unity`，保存。
5. 从 `Assets/UMA/UMA3/Getting Started/UMADynamicCharacterAvatar Variant.prefab` 拖一个到场景里，
   **确认它是配好的 HumanFemale**（点 Play 应该自己出角色）。
6. 删掉这个实例（或留一个作为 M0 基线），新建空物体 `Crowd`，挂上：
   - `CrowdSpawner`（拖上面那个 prefab 到 `avatarPrefab`）
   - `MMOProbe`（拖 `Crowd` 自己到 `spawner`）
7. 在 `CrowdSpawner > candidateRecipes` 里拖入若干 `UMAWardrobeRecipe`：
   - 建议 5 件上衣 + 5 件下装 + 3 双鞋（在 `Assets/UMA/UMA3/Wearables/` 下搜 `*_Recipe`）
   - 不同 `wardrobeSlot` 的会自动分到不同部位，同一部位只穿一件
8. 设 `count` / `uniqueAppearances`，Play，看 Console 和 `MMODemo_Results/` 下的 CSV。

**M0 基线**：`count=1`，其他默认。先拿到单个角色的数字，再放量。

---

## 4. 脚本说明

### `Assets/MMODemo/Scripts/CrowdSpawner.cs`

| 字段 | 作用 |
|---|---|
| `avatarPrefab` | 带 DCA 的 prefab |
| `count` | 同屏人数 N |
| `uniqueAppearances` | 唯一外观数 M；等于 count 就是全随机 |
| `candidateRecipes` | 外观池（按 wardrobeSlot 自动分组） |
| `dnaOverrides` | 可选，`headSize:0.9` 这种 |
| `columns` / `spacing` | 摆位 |

输出：`UniqueSignatureCount`（实际 M）、`TotalSpawnMs`、`BuildMs`（逐角色耗时）、`Percentile(95)`。

### `Assets/MMODemo/Scripts/MMOProbe.cs`

等 spawner 完成后自动预热 + 采样，写一行 CSV 到 `MMODemo_Results/MMODemo_Result.csv`。
每次换里程碑，**改一下 `label`**（M0/M1/M2…），最后所有数据都在一张表里。

---

## 5. 判读指南（数据出来怎么读）

| 现象 | 说明 | 下一步 |
|---|---|---|
| M1 内存爆炸、FPS 崩 | 预期。证明"每人独立图集"不可用于 MMO | 进 M2 |
| M2 内存降了但 FPS 没变 | 瓶颈在蒙皮/动画，不在贴图 | 查 Profiler 的 Rendering/Animation |
| M2 无改善 | 资源复用没命中（外观签名不一致） | 打印签名，确认 M 真的等于 5 |
| M3 生成耗时没降 | 模板没生效（可能退化成普通 build） | 看 `dca.NPCBuildStatus` |
| M4 FPS 提升小 | 瓶颈不在顶点数 | 看 GPU 还是 CPU bound |
| draw call 远高于预期 | 材质数超了（每个新 UMAMaterial = 新 submesh） | 统计每角色的 GeneratedMaterial 数 |

---

## 6. 已知风险

| 风险 | 应对 |
|---|---|
| UMA 生成器串行，50 人需要几十帧 | 正常。计"全部就绪总耗时"，不要按单帧算 |
| 首次跑可能直接卡死 | 先把 count 降到 10 验证链路 |
| 编辑器数字偏大 | 只在同一环境下做相对比较；最终用 Build |
| 脚本 v1 可能有编译错误 | 我根据报错修，不影响计划 |
| 没开 Addressables | 本 Demo 不需要；资源走 AssetDatabase |
| 材质数随衣服增加 | 这是 M5 要解决的问题，M1~M4 先承认它 |

---

## 7. 我这边已准备好的

- ✅ `CrowdSpawner.cs` —— 按 M/N 生成人群，记录逐角色与总耗时、外观签名
- ✅ `MMOProbe.cs` —— 采样 FPS/P95/内存/draw call，输出 CSV
- ✅ 六个里程碑的实验设计（上表）
- ⏳ M3 的 `BuildNPC` 版本（等 M2 数据出来再写，避免盲写）
- ⏳ M5 的共享图集烘焙工具（需要先在编辑器里验证 UMA 的 UV 流程）

## 8. 你装好编辑器后，只需要做三件事

1. 确认 `U3-Character Creator` 能 Play 出角色
2. 按第 3 节建好 `Crowd.unity`，`count=1` 跑 **M0**
3. 把 CSV 发我（或直接说数字），我据此调整脚本并进入 M1

---
*配套：[MMO-换装与捏脸-性能方案.md](MMO-换装与捏脸-性能方案.md)（设计原则）、[UMA术语对照速查.md](UMA术语对照速查.md)（词汇）*
