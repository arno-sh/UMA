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

        // ---- 单个角色的资源构成（取第 1 个生成的角色） ----
        public int MaterialCount = -1;   // GeneratedMaterial 数 = 图集套数
        public int AtlasCount = -1;      // 所有通道的图集贴图总数
        public int RendererCount = -1;
        public int VertexCount = -1;
        public int BlendShapeCount = -1;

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
                      $"Mat={MaterialCount} Atlas={AtlasCount} Verts={VertexCount}");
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

        /// <summary>取第一个生成的角色，统计它的图集/材质/顶点构成——这是判断"每角色成本"的关键数字。</summary>
        void CaptureAvatarStats()
        {
            MaterialCount = AtlasCount = RendererCount = VertexCount = BlendShapeCount = -1;
            if (spawner == null || spawner.Spawned.Count == 0) return;

            var dca = spawner.Spawned[0] != null ? spawner.Spawned[0].GetComponent<DynamicCharacterAvatar>() : null;
            if (dca == null || dca.umaData == null) return;

            var mats = dca.umaData.generatedMaterials.materials;
            if (mats != null)
            {
                MaterialCount = mats.Count;
                AtlasCount = 0;
                for (int i = 0; i < mats.Count; i++)
                {
                    var gm = mats[i];
                    if (gm != null && gm.resultingAtlasList != null)
                        AtlasCount += gm.resultingAtlasList.Length;
                }
            }

            var rs = dca.umaData.GetRenderers();
            if (rs != null)
            {
                RendererCount = rs.Length;
                VertexCount = 0;
                BlendShapeCount = 0;
                for (int i = 0; i < rs.Length; i++)
                {
                    if (rs[i] == null || rs[i].sharedMesh == null) continue;
                    VertexCount += rs[i].sharedMesh.vertexCount;
                    BlendShapeCount += rs[i].sharedMesh.blendShapeCount;
                }
            }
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
                              "materials,atlases,renderers,vertices,blendshapes," +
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
                MaterialCount, AtlasCount, RendererCount, VertexCount, BlendShapeCount,
                Quote(SystemInfo.graphicsDeviceName),
                Quote(SystemInfo.processorType),
                Quote(Screen.width + "x" + Screen.height)));

            File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            Debug.Log("[MMOProbe] 已写入 " + path);
        }

        static string Quote(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";
    }
}
