using System.Collections;
using System.Collections.Generic;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace MMODemo
{
    /// <summary>
    /// 捏脸 / 体型 演示：一个角色 + 运行时 UI 滑块。
    ///
    /// 用法：把本组件挂到空物体上，avatarPrefab 拖一个 DCA prefab，Play。
    /// 或者用菜单 MMODemo/创建捏脸测试场景 自动生成。
    ///
    /// 三块内容：
    ///   ① 体型 DNA（height / belly / chest ...）—— 骨骼缩放，衣服自动跟随
    ///   ② 面部 DNA（eyeSize / chinPosition ...）—— 本资源是骨骼驱动
    ///   ③ BlendShape —— 如果网格里有的话（很多资源没有）
    /// </summary>
    public class AvatarPlayground : MonoBehaviour
    {
        [Header("Prefab")]
        public DynamicCharacterAvatar avatarPrefab;
        public string raceName = "Human Male 3.0";

        [Header("Options")]
        [Tooltip("加载 BlendShape（本资源可能没有面部 BS）")]
        public bool loadBlendShapes = true;
        [Tooltip("如果资源没有 BlendShape，程序生成 2 个测试 shape（鼓腮/眯眼）验证链路")]
        public bool generateTestBlendShapes = false;
        [Tooltip("拖动时实时重建（默认关：拖动只记录，点“应用”才重建，手感更顺）")]
        public bool liveApply = false;

        [Header("UI")]
        public float uiScale = 1.2f;
        public int columns = 2;

        DynamicCharacterAvatar avatar;
        readonly List<string> dnaNames = new List<string>();
        readonly Dictionary<string, float> dnaValues = new Dictionary<string, float>();
        readonly List<ShapeRef> shapes = new List<ShapeRef>();
        readonly Dictionary<string, float> shapeValues = new Dictionary<string, float>();

        struct ShapeRef
        {
            public SkinnedMeshRenderer smr;
            public int index;
            public string name;
        }

        Vector2 dnaScroll, bsScroll;
        string status = "生成中…";
        bool dirty;

        IEnumerator Start()
        {
            if (avatarPrefab == null)
            {
                status = "❌ 没有指定 avatarPrefab";
                yield break;
            }

            var go = Instantiate(avatarPrefab.gameObject, transform);
            go.name = "Avatar";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            avatar = go.GetComponent<DynamicCharacterAvatar>();
            if (avatar == null)
            {
                status = "❌ prefab 上没有 DynamicCharacterAvatar";
                yield break;
            }

            avatar.BuildCharacterEnabled = false;
            avatar.loadBlendShapes = loadBlendShapes;
            // 生成测试 BS 需要读顶点，所以网格必须可读
            if (generateTestBlendShapes) avatar.markNotReadable = false;
            // NPC 模板路径有回调限制，这里不需要
            avatar.useNPCBuilds = false;
            if (!string.IsNullOrEmpty(raceName)) avatar.RacePreset = raceName;

            avatar.BuildCharacter(true);

            float timeout = 60f;
            while (timeout > 0f && !IsReady(avatar))
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            if (!IsReady(avatar))
            {
                status = "❌ 生成失败（超时）。检查种族名是否是 \"" + raceName + "\"";
                yield break;
            }

            CollectDNA();
            CollectBlendShapes();

            if (generateTestBlendShapes)
            {
                GenerateTestShapes();
                CollectBlendShapes();
            }

            status = $"✅ 已生成：DNA {dnaNames.Count} 个，BlendShape {shapes.Count} 个";
            Debug.Log($"[AvatarPlayground] {status}");
        }

        static bool IsReady(DynamicCharacterAvatar dca)
        {
            if (dca == null || dca.umaData == null || dca.umaData.dirty) return false;
            var rs = dca.umaData.GetRenderers();
            return rs != null && rs.Length > 0 && rs[0] != null && rs[0].sharedMesh != null;
        }

        void CollectDNA()
        {
            dnaNames.Clear();
            dnaValues.Clear();

            var dna = avatar.GetDNA();
            if (dna == null) return;

            foreach (var kv in dna)
            {
                dnaNames.Add(kv.Key);
                dnaValues[kv.Key] = kv.Value.Value;
            }
            // 体型在前、面部在后，各自按名字排序
            dnaNames.Sort((a, b) =>
            {
                bool fa = DnaChineseNames.IsFace(a), fb = DnaChineseNames.IsFace(b);
                if (fa != fb) return fa ? 1 : -1;
                return string.Compare(a, b, System.StringComparison.OrdinalIgnoreCase);
            });
        }

        void CollectBlendShapes()
        {
            shapes.Clear();
            shapeValues.Clear();

            var rs = avatar.umaData.GetRenderers();
            if (rs == null) return;

            for (int r = 0; r < rs.Length; r++)
            {
                var smr = rs[r];
                if (smr == null || smr.sharedMesh == null) continue;
                int n = smr.sharedMesh.blendShapeCount;
                for (int i = 0; i < n; i++)
                {
                    string name = smr.sharedMesh.GetBlendShapeName(i);
                    // 运行时 AddBlendShapeFrame 加的 shape 没有名字，给个兜底名
                    if (string.IsNullOrEmpty(name)) name = $"BlendShape{i}";
                    if (shapeValues.ContainsKey(name)) continue; // 同名只保留一个
                    shapes.Add(new ShapeRef { smr = smr, index = i, name = name });
                    shapeValues[name] = smr.GetBlendShapeWeight(i);
                }
            }
        }

        void ApplyDna(string name, float v)
        {
            dnaValues[name] = v;
            avatar.SetDNA(name, v, false);
            avatar.ApplyDNAChange(name, false);
        }

        /// <summary>把当前所有 DNA 值一次性写回，只重建一次。</summary>
        void ApplyAll()
        {
            foreach (var kv in dnaValues) avatar.SetDNA(kv.Key, kv.Value, false);
            avatar.BuildCharacter(true);
            dirty = false;
        }

        void ApplyShape(ShapeRef s, float v)
        {
            shapeValues[s.name] = v;
            s.smr.SetBlendShapeWeight(s.index, v);
        }

        /// <summary>
        /// 资源没有 BlendShape 时，程序生成两个测试 shape，用来验证 BS 链路能跑通。
        /// 做法：取包围盒上方 20% 当"头部"，把顶点沿径向/向中线位移。
        /// 注意：这是示意用的，不是真正的五官变形。
        /// </summary>
        void GenerateTestShapes()
        {
            var rs = avatar.umaData.GetRenderers();
            if (rs == null || rs.Length == 0) return;
            var smr = rs[0];
            if (smr == null || smr.sharedMesh == null) return;
            var mesh = smr.sharedMesh;
            if (!mesh.isReadable)
            {
                Debug.LogWarning("[AvatarPlayground] 网格不可读，无法生成测试 BS。请勾选 generateTestBlendShapes（会在 build 前关掉 markNotReadable）。");
                return;
            }

            var verts = mesh.vertices;
            if (verts == null || verts.Length == 0) return;

            var b = new Bounds(verts[0], Vector3.zero);
            for (int i = 1; i < verts.Length; i++) b.Encapsulate(verts[i]);

            float headStart = b.min.y + b.size.y * 0.80f;
            float eyeLine = headStart + b.size.y * 0.08f;
            float cx = b.center.x, cz = b.center.z;

            var puff = new Vector3[verts.Length];
            var squint = new Vector3[verts.Length];

            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                if (v.y < headStart) continue;

                var dir = new Vector3(v.x - cx, 0f, v.z - cz);
                if (dir.sqrMagnitude < 1e-6f) continue;
                dir.Normalize();

                // 鼓腮：头部顶点沿径向向外
                puff[i] = dir * 0.02f;

                // 眯眼：眼部以上顶点向中线收
                if (v.y > eyeLine) squint[i] = -dir * 0.012f;
            }

            // 这个 Unity 版本的 AddBlendShapeFrame 是「按名字」的重载：
            //   AddBlendShapeFrame(string shapeName, float frameWeight, Vector3[] deltaVerts, ...)
            mesh.AddBlendShapeFrame("test_cheekPuff", 100f, puff, null, null);
            mesh.AddBlendShapeFrame("test_squint", 100f, squint, null, null);
            Debug.Log($"[AvatarPlayground] 已追加 2 个测试 BlendShape：test_cheekPuff / test_squint（顶点 {verts.Length}）");
        }

        void OnGUI()
        {
            float s = uiScale;
            GUI.skin.label.fontSize = Mathf.RoundToInt(13 * s);
            GUI.skin.button.fontSize = Mathf.RoundToInt(13 * s);
            GUI.skin.box.fontSize = Mathf.RoundToInt(13 * s);

            float w = Mathf.Min(Screen.width * 0.36f, 460f * s);
            float h = Screen.height - 20f;
            float x0 = 10f, y0 = 10f;

            // ---------- 左栏：DNA ----------
            GUILayout.BeginArea(new Rect(x0, y0, w, h), GUI.skin.box);
            GUILayout.Label("① DNA（体型 + 面部）");
            GUILayout.Label(status);
            GUILayout.Space(4);

            dnaScroll = GUILayout.BeginScrollView(dnaScroll);
            for (int i = 0; i < dnaNames.Count; i++)
            {
                string name = dnaNames[i];
                float v = dnaValues[name];
                GUILayout.BeginHorizontal();
                GUILayout.Label(DnaChineseNames.Display(name), GUILayout.Width(210 * s));
                float nv = GUILayout.HorizontalSlider(v, 0f, 1f);
                GUILayout.Label(nv.ToString("F2"), GUILayout.Width(40 * s));
                GUILayout.EndHorizontal();

                if (!Mathf.Approximately(nv, v))
                {
                    if (liveApply) ApplyDna(name, nv);
                    else { dnaValues[name] = nv; dirty = true; }
                }
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全部重置 0.5"))
            {
                foreach (var n in dnaNames) dnaValues[n] = 0.5f;
                ApplyAll();
            }
            if (GUILayout.Button("随机"))
            {
                foreach (var n in dnaNames) dnaValues[n] = Random.value;
                ApplyAll();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // ---------- 右栏：BlendShape ----------
            GUILayout.BeginArea(new Rect(x0 + w + 8f, y0, w, h), GUI.skin.box);
            GUILayout.Label($"② BlendShape（{shapes.Count} 个）");
            if (shapes.Count == 0)
            {
                GUILayout.Label("这个资源没有 BlendShape。");
                GUILayout.Label("UMA3 的面部是骨骼捏脸（228 根矫正骨），");
                GUILayout.Label("所以面部变化请用左边的 DNA 滑块。");
            }
            else
            {
                bsScroll = GUILayout.BeginScrollView(bsScroll);
                for (int i = 0; i < shapes.Count; i++)
                {
                    var sh = shapes[i];
                    float v = shapeValues[sh.name];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(sh.name, GUILayout.Width(170 * s));
                    float nv = GUILayout.HorizontalSlider(v, 0f, 100f);
                    GUILayout.Label(nv.ToString("F0"), GUILayout.Width(40 * s));
                    GUILayout.EndHorizontal();
                    if (!Mathf.Approximately(nv, v)) ApplyShape(sh, nv);
                }
                GUILayout.EndScrollView();
            }
            GUILayout.EndArea();

            // ---------- 底部：手动应用 ----------
            if (!liveApply && dirty)
            {
                var r = new Rect(Screen.width * 0.5f - 90f, Screen.height - 46f, 180f, 34f);
                if (GUI.Button(r, "应用（重建一次）"))
                {
                    ApplyAll();
                }
            }
        }
    }
}
