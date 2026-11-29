using System.Collections.Generic;
using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v2.5] 스테이지별 런타임 세계 개조.
    ///
    ///  - 씬(.unity) 파일은 절대 저장/수정하지 않는다. 기존 껍데기(바닥·외벽·문)는 그대로 두고,
    ///    넓혀야 하는 스테이지(2~6)는 바닥·천장·외벽을 '바깥으로' 확장해 새 면적을 만든다.
    ///  - 내벽(방 구역)은 카메라·플레이어가 그대로 통과할 수 있도록 문틈(gap)을 두고 세운다.
    ///  - 모든 소품은 프리미티브(큐브/실린더/스피어)로만 만들어 WebGL 스트리핑·드로우콜을 안전하게 유지한다.
    ///  - 7단계 저택 내벽은 StageFacilityWall 태그를 달아 '벽 폭파' 설비로 무너뜨릴 수 있게 한다.
    /// </summary>
    public static class StageThemeBuilder
    {
        public const string ThemeRootName = "StageTheme_v25_Root";

        private static Transform _root;
        private static readonly Dictionary<string, Material> _matCache = new Dictionary<string, Material>();
        private static readonly List<StageFacilityWall> _facilityWalls = new List<StageFacilityWall>();

        public static Transform Root => _root;
        public static int ThemePropCount { get; private set; }

        // ------------------------------------------------------------
        // 공개 API
        // ------------------------------------------------------------
        public static void Apply(GamePrototypeManager mgr, int stage)
        {
            StagePlan plan = StageLayoutSpec.Get(stage);
            Transform stageRoot = FindStageRoot(mgr);
            Clear();

            GameObject rootGo = new GameObject(ThemeRootName);
            if (stageRoot != null) rootGo.transform.SetParent(stageRoot, false);
            rootGo.transform.position = Vector3.zero;
            rootGo.transform.rotation = Quaternion.identity;
            _root = rootGo.transform;
            ThemePropCount = 0;

            if (plan.expandShell) ExpandShell(mgr, plan, stageRoot);
            else HideShellPiecesIfTooSmall(stageRoot, plan);

            BuildPartitions(plan);
            BuildProps(plan);
            BuildLights(plan);
            BuildCameras(plan);

            if (stage == 7) RegisterVaultWalls(stageRoot);
        }

        /// <summary>7단계 '벽 폭파' — 태그가 맞는 내벽을 전부 무너뜨린다. 무너뜨린 개수를 돌려준다.</summary>
        public static int BreakFacilityWalls(string tag)
        {
            int broken = 0;
            for (int i = _facilityWalls.Count - 1; i >= 0; i--)
            {
                var w = _facilityWalls[i];
                if (w == null) { _facilityWalls.RemoveAt(i); continue; }
                if (!string.IsNullOrEmpty(tag) && w.facilityTag != tag) continue;
                if (w.BreakApart()) broken++;
                _facilityWalls.RemoveAt(i);
            }
            return broken;
        }

        public static int FacilityWallCount => _facilityWalls.Count;

        // ------------------------------------------------------------
        // 껍데기 확장
        // ------------------------------------------------------------
        private static void ExpandShell(GamePrototypeManager mgr, StagePlan plan, Transform stageRoot)
        {
            Transform oldFloor = FindChildByName(stageRoot, "Floor_Main");
            float floorTop = 0f;
            Bounds oldBounds = new Bounds(Vector3.zero, new Vector3(8f, 0.4f, 7f));
            if (oldFloor != null)
            {
                var r = oldFloor.GetComponent<Renderer>();
                if (r != null)
                {
                    oldBounds = r.bounds;
                    floorTop = oldBounds.max.y;
                }
            }

            // 1) 기존 외벽/천장 숨김 (바닥은 콜라이더 유지용으로 남긴다)
            string[] hide = { "Wall_South", "Wall_East", "Wall_West", "Wall_North_Left", "Wall_North_Right", "Wall_North_Top", "Ceiling_Main", "Wall_South_Full", "Wall_East_Full", "Wall_West_Full" };
            for (int i = 0; i < hide.Length; i++)
            {
                Transform t = FindChildByName(stageRoot, hide[i]);
                if (t != null) t.gameObject.SetActive(false);
            }

            float h = plan.ceilingHeight > 0.05f ? plan.ceilingHeight : Mathf.Max(2.6f, oldBounds.max.y + 2.5f);
            float thick = 0.35f;
            Material floorMat = Mat(plan.floorColor, 0.15f, 0.05f);
            Material wallMat = Mat(plan.wallColor, 0.12f, 0.02f);

            // 2) 새 바닥(기존 바닥보다 1cm 아래 → Z-fighting 없음) + 새 천장
            Vector3 floorCenter = new Vector3((plan.minX + plan.maxX) * 0.5f, floorTop - 0.51f, (plan.minZ + plan.maxZ) * 0.5f);
            Vector3 floorSize = new Vector3(plan.Width + thick * 2f, 1.0f, plan.Depth + thick * 2f);
            MakeBox("ThemeFloor", floorCenter, floorSize, floorMat, true);
            MakeBox("ThemeCeiling", new Vector3(floorCenter.x, h + 0.2f, floorCenter.z), new Vector3(plan.Width + thick * 2f, 0.4f, plan.Depth + thick * 2f), Mat(plan.wallColor * 0.96f, 0.05f, 0f), false);

            // 3) 현관문 좌표 (문틈을 정확히 맞추기 위해 실제 문에서 읽는다)
            // [v3.1] ST.2 아파트는 박스 끼임 방지를 위해 층고와 함께 현관문 높이도 1.5배 상승!
            float doorScaleY = plan.stage == 2 ? 1.50f : 1.0f;
            float doorTopY = 2.15f * doorScaleY;
            float doorX = 0f, doorZ = plan.maxZ;
            var door = Object.FindFirstObjectByType<InteractiveDoor>();
            if (door != null)
            {
                door.transform.localScale = new Vector3(1f, doorScaleY, 1f);
                Vector3 dc = door.doorCollider != null ? door.doorCollider.transform.position : door.transform.position;
                doorX = dc.x;
                doorZ = dc.z;
            }

            // 북쪽(현관) 벽: 문 양옆 + 상인방
            float doorHalf = 0.58f;
            BuildXWall("ThemeWall_North_L", plan.minX - thick, doorX - doorHalf, doorZ, 0f, h, wallMat);
            BuildXWall("ThemeWall_North_R", doorX + doorHalf, plan.maxX + thick, doorZ, 0f, h, wallMat);
            if (h > doorTopY + 0.05f)
                BuildXWall("ThemeWall_North_Top", doorX - doorHalf, doorX + doorHalf, doorZ, doorTopY, h, wallMat);
            // 남/동/서 벽
            BuildXWall("ThemeWall_South", plan.minX - thick, plan.maxX + thick, plan.minZ - thick * 0.5f, 0f, h, wallMat);
            BuildZWall("ThemeWall_West", plan.minX - thick * 0.5f, plan.minZ - thick, plan.maxZ + thick, 0f, h, wallMat);
            BuildZWall("ThemeWall_East", plan.maxX + thick * 0.5f, plan.minZ - thick, plan.maxZ + thick, 0f, h, wallMat);
            ThemePropCount += 7;

            // 4) 문 앞 처마/포치가 뜨지 않게 기존 현관 바닥은 그대로 두고, 새 바닥과의 이음매만 덮는다
            if (oldFloor != null)
            {
                float zGap = plan.maxZ - oldBounds.max.z;
                if (zGap > 0.05f)
                {
                    MakeBox("ThemeFloorGapFill", new Vector3(floorCenter.x, floorTop - 0.02f, oldBounds.max.z + zGap * 0.5f),
                        new Vector3(plan.Width + thick * 2f, 0.04f, zGap + 0.02f), floorMat, false);
                }
            }

            if (mgr != null) mgr.doorThresholdZ = doorZ;
        }

        private static void HideShellPiecesIfTooSmall(Transform stageRoot, StagePlan plan)
        {
            // 7단계는 씬 자체가 3층 저택 구조라 그대로 쓴다(외벽을 건드리지 않는다).
        }

        // ------------------------------------------------------------
        // 내벽
        // ------------------------------------------------------------
        private static void BuildPartitions(StagePlan plan)
        {
            Material mat = Mat(plan.wallColor, 0.10f, 0.02f);
            for (int i = 0; i < plan.walls.Count; i++)
            {
                StageWallSpec w = plan.walls[i];
                float dir = Mathf.Sign(w.to - w.from);
                if (Mathf.Approximately(dir, 0f)) dir = 1f;
                float lo = Mathf.Min(w.from, w.to);
                float hi = Mathf.Max(w.from, w.to);

                // 문틈(중심·폭)을 좌표순으로 정렬
                int n = w.gapCenter.Length;
                var centers = new float[n];
                var widths = new float[n];
                for (int g = 0; g < n; g++) { centers[g] = Mathf.Clamp(w.gapCenter[g], lo, hi); widths[g] = Mathf.Max(0.4f, w.gapWidth[g]); }
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                        if (centers[b] < centers[a])
                        {
                            float tc = centers[a]; centers[a] = centers[b]; centers[b] = tc;
                            float tw = widths[a]; widths[a] = widths[b]; widths[b] = tw;
                        }

                float cursor = lo;
                int segIdx = 0;
                for (int g = 0; g <= n; g++)
                {
                    float segEnd = g < n ? Mathf.Clamp(centers[g] - widths[g] * 0.5f, lo, hi) : hi;
                    if (segEnd - cursor > 0.05f)
                    {
                        GameObject go = w.alongX
                            ? BuildXWall($"Partition_{plan.stage}_{i}_{segIdx}", cursor, segEnd, w.fixedCoord, w.baseY, w.baseY + w.height, mat)
                            : BuildZWall($"Partition_{plan.stage}_{i}_{segIdx}", w.fixedCoord, cursor, segEnd, w.baseY, w.baseY + w.height, mat);
                        AttachFacilityWall(go, w.tag);
                        segIdx++;
                    }
                    if (g < n)
                    {
                        float gapL = Mathf.Clamp(centers[g] - widths[g] * 0.5f, lo, hi);
                        float gapR = Mathf.Clamp(centers[g] + widths[g] * 0.5f, lo, hi);
                        float lintelBase = plan.stage == 2 ? 3.08f : 2.05f;
                        if (w.height > lintelBase + 0.10f && gapR - gapL > 0.05f)
                        {
                            GameObject lintelGo = w.alongX
                                ? BuildXWall($"Partition_{plan.stage}_{i}_L{g}", gapL, gapR, w.fixedCoord, w.baseY + lintelBase, w.baseY + w.height, mat)
                                : BuildZWall($"Partition_{plan.stage}_{i}_L{g}", w.fixedCoord, gapL, gapR, w.baseY + lintelBase, w.baseY + w.height, mat);
                            AttachFacilityWall(lintelGo, w.tag);
                        }
                        cursor = Mathf.Clamp(centers[g] + widths[g] * 0.5f, lo, hi);
                        segIdx++;
                    }
                }
                _ = dir;
            }
        }

        private static void AttachFacilityWall(GameObject go, string tag)
        {
            if (go == null) return;
            var fw = go.AddComponent<StageFacilityWall>();
            fw.facilityTag = string.IsNullOrEmpty(tag) ? "interior" : tag;
            _facilityWalls.Add(fw);
        }

        private static void RegisterVaultWalls(Transform stageRoot)
        {
            string[] names = { "3F_VaultRoom_North", "3F_VaultRoom_East" };
            for (int i = 0; i < names.Length; i++)
            {
                Transform t = FindChildByName(stageRoot, names[i]);
                if (t == null) continue;
                var fw = t.gameObject.AddComponent<StageFacilityWall>();
                fw.facilityTag = "vault";
                _facilityWalls.Add(fw);
            }
        }

        // ------------------------------------------------------------
        // 소품 · 조명 · 카메라
        // ------------------------------------------------------------
        private static void BuildProps(StagePlan plan)
        {
            for (int i = 0; i < plan.props.Count; i++)
            {
                StagePropSpec s = plan.props[i];
                Material m = Mat(s.color, s.smoothness, s.metallic, s.emissive);
                GameObject go;
                switch (s.kind)
                {
                    case StagePropKind.Cylinder:
                        go = MakeCylinder($"ThemeProp_{plan.stage}_{i}_{s.name}", s.pos, new Vector3(s.size.x, s.size.y * 0.5f, s.size.z), s.euler, m, s.collider);
                        break;
                    case StagePropKind.Sphere:
                        go = MakeSphere($"ThemeProp_{plan.stage}_{i}_{s.name}", s.pos, s.size, m, s.collider);
                        break;
                    default:
                        go = MakeBox($"ThemeProp_{plan.stage}_{i}_{s.name}", s.pos, s.size, m, s.collider);
                        break;
                }
                if (go != null && s.euler != Vector3.zero && s.kind == StagePropKind.Box)
                    go.transform.rotation = Quaternion.Euler(s.euler);
                ThemePropCount++;
            }
        }

        private static void BuildLights(StagePlan plan)
        {
            for (int i = 0; i < plan.lights.Count; i++)
            {
                StageLightSpec s = plan.lights[i];
                GameObject go = new GameObject($"ThemeLight_{plan.stage}_{i}");
                go.transform.SetParent(_root, false);
                go.transform.position = s.pos;
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = s.color;
                l.intensity = s.intensity;
                l.range = s.range;
                l.shadows = LightShadows.None;
            }
        }

        private static void BuildCameras(StagePlan plan)
        {
            for (int i = 0; i < plan.cameras.Count; i++)
            {
                StageCameraSpec s = plan.cameras[i];
                SecurityCameraController.SpawnRuntime(_root, s.pos, s.yaw, s.range, s.halfAngle, s.sweepAngle);
            }
        }

        // ------------------------------------------------------------
        // 헬퍼
        // ------------------------------------------------------------
        private static Transform FindStageRoot(GamePrototypeManager mgr)
        {
            if (mgr != null && mgr.stage1Container != null) return mgr.stage1Container.transform;
            var door = Object.FindFirstObjectByType<InteractiveDoor>();
            if (door != null && door.transform.parent != null) return door.transform.parent;
            return null;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) return all[i];
            return null;
        }

        private static void Clear()
        {
            _facilityWalls.Clear();
            if (_root != null) Object.Destroy(_root.gameObject);
            _root = null;
            GameObject leftover = GameObject.Find(ThemeRootName);
            if (leftover != null) Object.Destroy(leftover);
        }

        private static GameObject BuildXWall(string name, float x1, float x2, float z, float yBottom, float yTop, Material mat)
        {
            float w = Mathf.Abs(x2 - x1);
            if (w < 0.02f) return null;
            float h = Mathf.Max(0.02f, yTop - yBottom);
            return MakeBox(name, new Vector3((x1 + x2) * 0.5f, yBottom + h * 0.5f, z), new Vector3(w, h, 0.22f), mat, true);
        }

        private static GameObject BuildZWall(string name, float x, float z1, float z2, float yBottom, float yTop, Material mat)
        {
            float d = Mathf.Abs(z2 - z1);
            if (d < 0.02f) return null;
            float h = Mathf.Max(0.02f, yTop - yBottom);
            return MakeBox(name, new Vector3(x, yBottom + h * 0.5f, (z1 + z2) * 0.5f), new Vector3(0.22f, h, d), mat, true);
        }

        private static GameObject MakeBox(string name, Vector3 pos, Vector3 size, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_root, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (r != null) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            if (!collider) KillCollider(go);
            return go;
        }

        private static GameObject MakeCylinder(string name, Vector3 pos, Vector3 size, Vector3 euler, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(_root, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            if (euler != Vector3.zero) go.transform.rotation = Quaternion.Euler(euler);
            var r = go.GetComponent<Renderer>();
            if (r != null) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            if (!collider) KillCollider(go);
            return go;
        }

        private static GameObject MakeSphere(string name, Vector3 pos, Vector3 size, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(_root, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (r != null) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            if (!collider) KillCollider(go);
            return go;
        }

        private static void KillCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }

        private static Material Mat(Color c, float smoothness, float metallic, bool emissive = false)
        {
            string key = $"{c.r:0.00}_{c.g:0.00}_{c.b:0.00}_{smoothness:0.00}_{metallic:0.00}_{(emissive ? 1 : 0)}";
            if (_matCache.TryGetValue(key, out Material cached) && cached != null) return cached;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(lit);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 1.6f);
            }
            _matCache[key] = m;
            return m;
        }
    }
}
