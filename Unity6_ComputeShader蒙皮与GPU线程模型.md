# Unity 6 Compute Shader 蒙皮与 GPU 线程模型

## 1. Compute Shader 蒙皮与 MeshDeformation 档位

### 1.1 “Compute Shader 里算蒙皮，结果写回顶点缓冲”

这是 **GPU 蒙皮的一种具体工作流**。Unity 把顶点位置、骨骼权重等数据放在 GPU 缓冲区里，然后用一个 Compute Shader（计算着色器）并行计算每个顶点受骨骼影响后的新位置。算完之后，结果被写入（写回）一个顶点缓冲区，渲染管线直接拿这个缓冲区当顶点输入来画模型。

### 1.2 Unity 6 的 MeshDeformation 档位

`MeshDeformation` 是 Unity 6 里控制网格变形方式的枚举设置（旧版的 `gpuSkinning` 开关已标记为弃用，会被映射到这个新设置上）。它的档位包括：

| 档位 | 含义 |
|---|---|
| **CPU** | 蒙皮在 CPU 上算，结果每帧上传 GPU。慢，但兼容性最好 |
| **GPU** | 用 Compute Shader 算蒙皮，**每个网格（以及每个活动的 BlendShape）单独发起一次 dispatch 调用** |
| **GPUBatched** | 同样用 Compute Shader，但把多个网格和 BlendShape **合并成批次**一起处理，减少 dispatch 次数，性能更好。这是默认值 |

所以，“在 Compute Shader 里做蒙皮计算，把结果写回顶点缓冲”——这正是 Unity 6 `MeshDeformation` 设置为 **GPU** 或 **GPUBatched** 时底层发生的事情。其中 `GPUBatched` 是更推荐的档位，因为它会把多个蒙皮网格的 Compute Shader 调用合批，减少开销。

补充：如果要自己写 Compute Shader 去读写 Unity 生成的蒙皮顶点缓冲，可能需要给 `SkinnedMeshRenderer.vertexBufferTarget` 额外加上 `GraphicsBuffer.Target.Raw` 标志，否则 Compute Shader 无法以原始字节方式访问那个缓冲区。

---

## 2. Dispatch 是什么意思

在 Compute Shader 的语境里，**dispatch（调度）** 指的是 **从 CPU 端发起一次 Compute Shader 执行的命令**。写在 Compute Shader 里的代码不会自动跑，必须由 CPU 调用一次 dispatch，GPU 才会启动一批线程去执行它。

### 2.1 具体过程

1. **写一个 kernel**（Compute Shader 里的一个函数，带 `#pragma kernel` 标记）。
2. **CPU 端调用** `ComputeShader.Dispatch(kernelIndex, x, y, z)`，或者用 `CommandBuffer.DispatchCompute(...)`。
3. GPU 收到命令后，按 `x × y × z` 个**线程组**启动执行。每个线程组里又有固定数量的线程（由 `[numthreads(a,b,c)]` 声明）。所以总线程数 = `x*y*z × a*b*c`。

举例：`[numthreads(64,1,1)]` + `Dispatch(0, 100, 1, 1)` → 启动 100 个线程组 × 64 线程 = 6400 个线程并行跑这个 kernel。

### 2.2 为什么强调“减少 dispatch 次数”

每次 dispatch 都是一次 **CPU → GPU 的命令提交**，有固定开销（命令缓冲记录、状态切换、GPU 调度启动）。如果每个蒙皮网格、每个 BlendShape 都单独 dispatch 一次，网格一多，CPU 端光提交命令就累死了。

所以 `GPUBatched` 档位的思路是：**把多个网格的蒙皮数据打包进同一个批次，用一次 dispatch 处理多个网格**，从而减少 dispatch 调用次数，降低 CPU 开销。

**一句话总结：dispatch = CPU 让 GPU 跑一次 Compute Shader kernel 的命令，调用次数越少、每次干的活越多，通常越高效。**

---

## 3. GPU 的线程工作原理

GPU 的线程模型和 CPU 很不一样：**CPU 是少数几个强核心，每个核心串行跑复杂逻辑；GPU 是成千上万个弱核心，靠海量线程并行掩盖延迟。**

### 3.1 线程的三层组织结构

以 `[numthreads(64,1,1)]` + `Dispatch(100,1,1)` 为例：

| 层级 | 数量 | 说明 |
|---|---|---|
| **线程 (Thread)** | 64 × 100 = 6400 | 最小执行单元，每个线程跑一次 kernel 函数体 |
| **线程组 (Thread Group / Workgroup)** | 100 | 由 `Dispatch` 的 x×y×z 决定。组内线程**可以共享内存、可以同步**（`GroupMemoryBarrierWithGroupSync`） |
| **Dispatch** | 1 次 | 一次命令提交，启动 100 个组 |

关键区别：**线程组内的线程能互相通信**（共享 `groupshared` 内存、做 barrier 同步）；**不同线程组之间不能同步**，彼此独立、执行顺序不确定。

### 3.2 GPU 硬件怎么映射这些线程

显卡的物理结构大致是：
