using System.Collections;
using UnityEngine;

namespace MMODemo
{
    /// <summary>
    /// 等 CrowdSpawner 生成完成后，把相机退到能看见所有人的位置。
    ///
    /// 为什么需要它：Draw call 只统计"相机看得见"的东西。
    /// 人群摆在网格上时，如果相机不动，大半角色会被视锥剔除，
    /// 测出来的 draw call 会系统性偏低。
    ///
    /// 用法：挂在 Main Camera 上，spawner 可留空（会自动找）。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CrowdCamera : MonoBehaviour
    {
        [Tooltip("留空会自动找场景里的 CrowdSpawner")]
        public CrowdSpawner spawner;

        [Tooltip("画面留白倍率。1.0 = 刚好贴边，1.2 = 留 20% 边距")]
        public float padding = 1.2f;

        [Tooltip("俯视角（度）。0 = 平视，30 = 从斜上方看")]
        public float pitch = 20f;

        [Tooltip("生成完成后自动框选，并在接下来 2 秒内重复框几次（防止角色还没就位）")]
        public bool frameAfterSpawn = true;

        [Tooltip("场景里没有地面时，运行时创建一个 50×50 的平面，方便判断角色位置")]
        public bool createGroundIfMissing = true;

        Camera cam;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (spawner == null) spawner = FindObjectOfType<CrowdSpawner>();
            if (createGroundIfMissing) EnsureGround();
        }

        IEnumerator Start()
        {
            if (!frameAfterSpawn) yield break;
            if (spawner == null)
            {
                Debug.LogWarning("[CrowdCamera] 场景里找不到 CrowdSpawner，无法自动框选。");
                yield break;
            }

            // 等生成结束
            while (!spawner.IsFinished) yield return null;

            // 再框几次：有些角色的 renderer bounds 要晚一两帧才正确
            for (int k = 0; k < 5; k++)
            {
                Frame();
                yield return new WaitForSecondsRealtime(0.25f);
            }
        }

        void EnsureGround()
        {
            // 场景里已经有地面（名字含 Ground/Plane/Floor）就不重复创建
            var existing = GameObject.Find("MMO_Ground");
            if (existing != null) return;

            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = "MMO_Ground";
            go.transform.position = Vector3.zero;
            go.transform.localScale = new Vector3(5f, 1f, 5f); // Plane 默认 10×10 → 50×50

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader != null)
            {
                var mat = new Material(shader);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.35f, 0.35f, 0.38f));
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.35f, 0.35f, 0.38f));
                go.GetComponent<Renderer>().sharedMaterial = mat;
            }
            Debug.Log("[CrowdCamera] 已创建 50×50 地面（MMO_Ground），y=0");
        }

        [ContextMenu("Frame Crowd Now")]
        public void Frame()
        {
            if (cam == null) cam = GetComponent<Camera>();
            if (spawner == null) spawner = FindObjectOfType<CrowdSpawner>();
            if (spawner == null || spawner.Spawned.Count == 0) return;

            bool has = false;
            Bounds b = default;
            int counted = 0;
            for (int i = 0; i < spawner.Spawned.Count; i++)
            {
                var go = spawner.Spawned[i];
                if (go == null) continue;
                var rs = go.GetComponentsInChildren<Renderer>();
                for (int r = 0; r < rs.Length; r++)
                {
                    if (rs[r] == null || !rs[r].enabled) continue;
                    // 只统计有网格的 renderer，避免被空 bounds 拉偏
                    var smr = rs[r] as SkinnedMeshRenderer;
                    if (smr != null && smr.sharedMesh == null) continue;
                    counted++;
                    if (!has) { b = rs[r].bounds; has = true; }
                    else b.Encapsulate(rs[r].bounds);
                }
            }

            if (!has)
            {
                Debug.LogWarning($"[CrowdCamera] 没有找到可用 renderer（角色数 {spawner.Spawned.Count}）。" +
                                 $"可能还在生成中，或者 prefab 上没有网格。");
                return;
            }

            float radius = Mathf.Max(b.extents.magnitude, 0.5f);
            float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float dist = radius / Mathf.Tan(halfFov) * padding;

            cam.nearClipPlane = Mathf.Max(0.05f, dist * 0.01f);
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, dist + radius * 4f);

            var rot = Quaternion.Euler(pitch, 0f, 0f);
            cam.transform.rotation = rot;
            cam.transform.position = b.center - rot * Vector3.forward * dist;

            Debug.Log($"[CrowdCamera] 框住 {spawner.Spawned.Count} 个角色（{counted} 个 renderer）" +
                      $" 中心={b.center} 尺寸={b.size} 相机距离={dist:F1}m");
        }
    }
}
