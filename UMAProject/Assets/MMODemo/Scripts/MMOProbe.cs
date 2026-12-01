using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Profiling;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace MMODemo
{
    /// <summary>
    /// 采样性能并写 CSV。等 CrowdSpawner 完成后自动开始：
    /// 预热 → 测量窗口 → 记录 FPS / P95 帧时间 / 内存 / draw call / 角色资源数。
    ///
    /// 重要：编辑器里的 draw call 用 UnityStats（含 Scene 窗口，偏大）。
    /// 最终数据请用 Build 版 + Frame Debugger / URP Rendering Debugger 复核。
    /// </summary>
    public class MMOProbe : MonoBehaviour
    {
        public CrowdSpawner spawner;

        [Header("Timing")]
        public float warmupSeconds = 3f;
        public float measureSeconds = 5f;

        [Header("Output")]
        public string csvFileName = "MMODemo_Result.csv";
        public string label = "M0";
        public bool autoRun = true;

        // ---- 帧统计 ----
        public float AvgFps, P95FrameMs, MaxFrameMs;
        public int SampleFrames;

        // ---- 内存 / draw call ----
        public ulong TextureMemoryBytes;
        public long TotalAllocatedBytes;
        public int DrawCalls = -1, Batches = -1, SetPassCalls = -1;
        public long Triangles = -1;

        // ---- 单角色资源构成（所有角色平均） ----
        public int MaterialCount = -1;   // GeneratedMaterial 数 = 图集套数 = submesh 数
        public int AtlasCount = -1;      // 所有通道的图集贴图总数
        public int RendererCount = -1;
        public int VertexCount = -1;
        public int VertexCountMax;
        public int BlendShapeCount = -1;

        // ---- 真实共享度（引用去重）----
        // 统计数字相同 ≠ 共享。只有引用相同才是共享。
        public int DistinctMeshes = -1;
        public int DistinctMaterials = -1;
        public int TotalRenderers = -1;

        bool running;

        void Start()
        {
            if (autoRun) StartCoroutine(RunRoutine());
        }

        IEnumerator RunRoutine()
        {
            while (spawner != null && !spawner.IsFinished) yield return null;
            if (spawner != null && !string.IsNullOrEmpty(spawner.Failure))
            {
                Debug.LogError("[MMOProbe] spawner 失败：" + spawner.Failure);
                yield break;
            }
            yield return Measure();
        }

        public IEnumerator Measure()
        {
            if (running) yield break;
            running = true;

            yield return new WaitForSecondsRealtime(warmupSeconds);

            var frames = new List<float>(1024);
            float elapsed = 0f;
            while (elapsed < measureSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                frames.Add(Time.unscaledDeltaTime * 1000f); // ms
                yield return null;
            }

            SampleFrames = frames.Count;
            double sum = 0; float max = 0f;
            foreach (var f in frames) { sum += f; if (f > max) max = f; }
            AvgFps = SampleFrames > 0 && sum > 0 ? (float)(SampleFrames / (sum / 1000.0)) : 0f;

            var sorted = new List<float>(frames);
            sorted.Sort();
            P95FrameMs = sorted.Count > 0
                ? sorted[Mathf.Clamp(Mathf.RoundToInt(0.95f * (sorted.Count - 1)), 0, sorted.Count - 1)]
                : 0f;
            MaxFrameMs = max;

            CaptureMemoryAndDrawCalls();
            CaptureAvatarStats();

            Debug.Log($"[MMOProbe] {label} N={spawner?.count} M={spawner?.UniqueSignatureCount} " +
                      $"FPS={AvgFps:F1} P95={P95FrameMs:F2}ms " +
                      $"DrawCalls={(DrawCalls < 0 ? "n/a" : DrawCalls.ToString())} " +
                      $"Tex={TextureMemoryBytes / (1024f * 1024f):F1}MB " +
                      $"Mat={MaterialCount} Atlas={AtlasCount} " +
                      $"Verts={VertexCount}(max {VertexCountMax}) " +
                      $"共享: mesh {DistinctMeshes}/{TotalRenderers} mat {DistinctMaterials}");
            WriteCsv();
            running = false;
        }

        void CaptureMemoryAndDrawCalls()
        {
            TextureMemoryBytes = Texture.currentTextureMemory;
            TotalAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();

#if UNITY_EDITOR
            try
            {
                DrawCalls = UnityStats.drawCalls;
                Batches = UnityStats.batches;
                SetPassCalls = UnityStats.setPassCalls;
                Triangles = (long)UnityStats.triangles;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MMOProbe] UnityStats 不可用：" + e.Message);
            }
#endif
        }

        /// <summary>
        /// 统计所有角色的资源构成，取平均（以及顶点数的最大值）。
        /// 只取第 1 个角色是错的：不同外观的顶点数、材质数都不同，M0 和 M1 就不可比了。
        /// </summary>
        void CaptureAvatarStats()
        {
            MaterialCount = AtlasCount = RendererCount = VertexCount = BlendShapeCount = -1;
            VertexCountMax = 0;
            DistinctMeshes = DistinctMaterials = TotalRenderers = -1;
            if (spawner == null || spawner.Spawned.Count == 0) return;

            int n = 0, sumMat = 0, sumAtlas = 0, sumRend = 0, sumVert = 0, sumShape = 0;

            var meshSet = new HashSet<Mesh>(ReferenceComparer<Mesh>.Instance);
            var matSet = new HashSet<Material>(ReferenceComparer<Material>.Instance);
            int totalRenderers = 0;

            for (int s = 0; s < spawner.Spawned.Count; s++)
            {
                var go = spawner.Spawned[s];
                if (go == null) continue;
                var dca = go.GetComponent<DynamicCharacterAvatar>();
                if (dca == null || dca.umaData == null) continue;

                var mats = dca.umaData.generatedMaterials.materials;
                if (mats == null) continue;

                int matCount = mats.Count;
                int atlasCount = 0;
                for (int i = 0; i < mats.Count; i++)
                {
                    var gm = mats[i];
                    if (gm != null && gm.resultingAtlasList != null)
                        atlasCount += gm.resultingAtlasList.Length;
                }

                var rs = dca.umaData.GetRenderers();
                int rendCount = rs != null ? rs.Length : 0;
                int verts = 0, shapes = 0;
                if (rs != null)
                {
                    for (int i = 0; i < rs.Length; i++)
                    {
                        if (rs[i] == null) continue;
                        totalRenderers++;
                        if (rs[i].sharedMesh != null)
                        {
                            verts += rs[i].sharedMesh.vertexCount;
                            shapes += rs[i].sharedMesh.blendShapeCount;
                            meshSet.Add(rs[i].sharedMesh);
                        }
                        var shared = rs[i].sharedMaterials;
                        if (shared != null)
                            for (int m = 0; m < shared.Length; m++)
                                if (shared[m] != null) matSet.Add(shared[m]);
                    }
                }

                n++;
                sumMat += matCount;
                sumAtlas += atlasCount;
                sumRend += rendCount;
                sumVert += verts;
                sumShape += shapes;
                if (verts > VertexCountMax) VertexCountMax = verts;
            }

            if (n == 0) return;
            MaterialCount = sumMat / n;
            AtlasCount = sumAtlas / n;
            RendererCount = sumRend / n;
            VertexCount = sumVert / n;
            BlendShapeCount = sumShape / n;

            DistinctMeshes = meshSet.Count;
            DistinctMaterials = matSet.Count;
            TotalRenderers = totalRenderers;
        }

        /// <summary>按“引用相等”比较 UnityEngine.Object，避免把两个长得一样但独立的资源当成同一个。</summary>
        sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ReferenceComparer<T> Instance = new ReferenceComparer<T>();
            public bool Equals(T a, T b) => ReferenceEquals(a, b);
            public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        void WriteCsv()
        {
            string dir = Application.isEditor
                ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "MMODemo_Results")
                : Application.persistentDataPath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, csvFileName);
            bool newFile = !File.Exists(path);

            var sb = new StringBuilder();
            if (newFile)
            {
                sb.AppendLine("label,timestamp,n,m,m_over_n,total_spawn_ms,build_avg_ms,build_p95_ms," +
                              "fps_avg,frame_p95_ms,frame_max_ms,samples," +
                              "draw_calls,batches,set_pass_calls,triangles,texture_mb,alloc_mb," +
                              "materials,atlases,renderers,vertices,vertices_max,blendshapes," +
                              "distinct_meshes,distinct_materials,total_renderers," +
                              "gpu,cpu,screen");
            }

            float textureMb = TextureMemoryBytes / (1024f * 1024f);
            float allocMb = TotalAllocatedBytes / (1024f * 1024f);
            int n = spawner != null ? spawner.count : 0;
            int m = spawner != null ? spawner.UniqueSignatureCount : 0;

            sb.AppendLine(string.Join(",",
                label,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                n, m,
                n > 0 ? (m / (float)n).ToString("F2", CultureInfo.InvariantCulture) : "0",
                spawner != null ? spawner.TotalSpawnMs.ToString("F0", CultureInfo.InvariantCulture) : "0",
                spawner != null ? spawner.Average().ToString("F1", CultureInfo.InvariantCulture) : "0",
                spawner != null ? spawner.Percentile(95).ToString("F1", CultureInfo.InvariantCulture) : "0",
                AvgFps.ToString("F1", CultureInfo.InvariantCulture),
                P95FrameMs.ToString("F2", CultureInfo.InvariantCulture),
                MaxFrameMs.ToString("F2", CultureInfo.InvariantCulture),
                SampleFrames,
                DrawCalls, Batches, SetPassCalls, Triangles,
                textureMb.ToString("F1", CultureInfo.InvariantCulture),
                allocMb.ToString("F1", CultureInfo.InvariantCulture),
                MaterialCount, AtlasCount, RendererCount, VertexCount, VertexCountMax, BlendShapeCount,
                DistinctMeshes, DistinctMaterials, TotalRenderers,
                Quote(SystemInfo.graphicsDeviceName),
                Quote(SystemInfo.processorType),
                Quote(Screen.width + "x" + Screen.height)));

            File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            Debug.Log("[MMOProbe] 已写入 " + path);
        }

        static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";
    }
}
