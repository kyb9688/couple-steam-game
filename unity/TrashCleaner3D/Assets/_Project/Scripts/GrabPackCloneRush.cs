using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v3.0] 다중 복제 그랩팩 러쉬 (Keep on Mining! 영감 + 1인칭 시야 보호).
    /// 카메라가 아니라 '조준한 쓰레기 더미 주변 허공 포털'에서 반투명 네온 그랩팩 손들이
    /// 최대 10개까지 사방에서 쉭! 튀어나와 쓰레기를 낚아채고 포털로 돌아간다.
    /// </summary>
    public class GrabPackCloneRush : MonoBehaviour
    {
        private class CloneSlot
        {
            public GameObject root;
            public Transform portalRing;
            public Transform handTransform;
            public Transform wireTransform;
            public GrabPackHandPose handPose;
            public Renderer[] renderers;
            public MaterialPropertyBlock mpb;

            public bool active;
            public float age;
            public float duration;
            public Vector3 portalPos;
            public Vector3 targetPos;
            public bool grabbed;
            public Color color;
        }

        private const int MaxClones = 12;
        private CloneSlot[] _slots;
        private Material _holoMat;
        private Material _wireMat;
        private Mesh _ringMesh;
        private float _spawnAccum;
        private readonly List<Vector3> _tmpPositions = new List<Vector3>(8);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static GrabPackCloneRush Create()
        {
            GameObject go = new GameObject("GrabPackCloneRush");
            var rush = go.AddComponent<GrabPackCloneRush>();
            rush.Init();
            return rush;
        }

        private void Init()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            _holoMat = CreateTransparentUnlit(unlit, true);
            _wireMat = CreateTransparentUnlit(unlit, false);
            _ringMesh = BuildRingMesh(24, 0.72f, 1.0f);

            _slots = new CloneSlot[MaxClones];
            for (int i = 0; i < MaxClones; i++)
            {
                _slots[i] = BuildSlot(i);
            }
        }

        private CloneSlot BuildSlot(int idx)
        {
            GameObject root = new GameObject($"CloneGrab_{idx}");
            root.transform.SetParent(transform, false);

            // 허공 미니 포털 링
            GameObject ringObj = new GameObject("PortalRing");
            ringObj.transform.SetParent(root.transform, false);
            ringObj.AddComponent<MeshFilter>().sharedMesh = _ringMesh;
            var ringRend = ringObj.AddComponent<MeshRenderer>();
            ringRend.sharedMaterial = _holoMat;
            ringRend.shadowCastingMode = ShadowCastingMode.Off;
            ringRend.receiveShadows = false;

            // [v3.4] 초경량 홀로그램 그랩팩 손 (28 프리미티브 → 6 프리미티브로 드로우콜 72% 절감!)
            GameObject handObj = new GameObject("HoloHand");
            handObj.transform.SetParent(root.transform, false);
            BuildLightweightHoloHand(handObj.transform, _holoMat);
            handObj.transform.localScale = Vector3.one * 0.92f;
            GrabPackHandPose handPose = null;
            var handRends = handObj.GetComponentsInChildren<Renderer>(true);
            foreach (var r in handRends)
            {
                if (r == null) continue;
                r.sharedMaterial = _holoMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            // 포털 ↔ 홀로그램 손 연결 케이블
            GameObject wireObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(wireObj.GetComponent<Collider>());
            wireObj.name = "HoloWire";
            wireObj.transform.SetParent(root.transform, false);
            var wireRend = wireObj.GetComponent<Renderer>();
            wireRend.sharedMaterial = _wireMat;
            wireRend.shadowCastingMode = ShadowCastingMode.Off;
            wireRend.receiveShadows = false;

            var allRends = new List<Renderer>(handRends.Length + 2) { ringRend, wireRend };
            allRends.AddRange(handRends);

            root.SetActive(false);
            return new CloneSlot
            {
                root = root,
                portalRing = ringObj.transform,
                handTransform = handObj.transform,
                wireTransform = wireObj.transform,
                handPose = handPose,
                renderers = allRends.ToArray(),
                mpb = new MaterialPropertyBlock(),
                active = false
            };
        }

        private static void BuildLightweightHoloHand(Transform parent, Material mat)
        {
            // 손바닥 1개
            AddHoloPrim(PrimitiveType.Sphere, parent, mat, new Vector3(0f, 0f, 0.045f), new Vector3(0.18f, 0.068f, 0.17f), Quaternion.identity);
            // 4손가락 4개
            float[] fx = { -0.066f, -0.022f, 0.022f, 0.066f };
            float[] fy = { -14f, -4f, 4f, 14f };
            for (int i = 0; i < 4; i++)
                AddHoloPrim(PrimitiveType.Capsule, parent, mat, new Vector3(fx[i], -0.005f, 0.19f), new Vector3(0.036f, 0.085f, 0.036f), Quaternion.Euler(78f, fy[i], 0f));
            // 엄지 1개
            AddHoloPrim(PrimitiveType.Capsule, parent, mat, new Vector3(-0.105f, -0.015f, 0.095f), new Vector3(0.040f, 0.072f, 0.040f), Quaternion.Euler(65f, -38f, 0f));
        }

        private static void AddHoloPrim(PrimitiveType type, Transform parent, Material mat, Vector3 pos, Vector3 scale, Quaternion rot)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static Material CreateTransparentUnlit(Shader sh, bool additive)
        {
            Material m = new Material(sh);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + 25;
            Color c = new Color(0.28f, 0.84f, 1f, 0.72f);
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, c);
            m.color = c;
            return m;
        }

        private static Mesh BuildRingMesh(int segments, float innerR, float outerR)
        {
            Mesh m = new Mesh();
            Vector3[] verts = new Vector3[segments * 2];
            int[] tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts[i * 2] = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
                int ni = (i + 1) % segments;
                int t = i * 6;
                tris[t] = i * 2; tris[t + 1] = i * 2 + 1; tris[t + 2] = ni * 2 + 1;
                tris[t + 3] = i * 2; tris[t + 4] = ni * 2 + 1; tris[t + 5] = ni * 2;
            }
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            return m;
        }

        /// <summary>그랩팩 홀드 중 호출: 조준 구역 사방 허공에서 복제 그랩팩 손들을 연속 출격시킨다.</summary>
        public void TickRush(
            GamePrototypeManager manager,
            GrabPackFxController fx,
            CatalystTrashSystem catalysts,
            Vector3 aimPoint,
            Vector3 playerDest,
            bool isHolding,
            float dt,
            bool activeOverdrive = false)
        {
            if (_slots == null || manager == null || manager.trashSwarm == null) return;

            int desired = activeOverdrive ? MaxClones : manager.CloneHandCount;
            bool canSpawn = (isHolding || activeOverdrive) && desired > 0 && (!manager.IsBinFull || manager.HasWhiteHole);

            if (canSpawn)
            {
                float speedMult = activeOverdrive ? 0.48f : 1f;
                float spawnInterval = Mathf.Clamp(0.42f / Mathf.Max(1, desired) * Mathf.Clamp(manager.EffectiveHoldDuration * 2.2f, 0.45f, 1.35f) * speedMult, 0.032f, 0.24f);
                _spawnAccum += dt;
                if (_spawnAccum >= spawnInterval)
                {
                    _spawnAccum = 0f;
                    TrySpawnClone(manager, aimPoint, desired, activeOverdrive);
                }
            }
            else
            {
                _spawnAccum = 0f;
            }

            // 활성 복제손 애니메이션 + 실제 수거 처리
            for (int i = 0; i < MaxClones; i++)
            {
                CloneSlot s = _slots[i];
                if (!s.active) continue;

                s.age += dt;
                if (s.age >= s.duration)
                {
                    s.active = false;
                    s.root.SetActive(false);
                    continue;
                }

                float u = s.age / s.duration;
                float reach01;
                float open01;

                if (u < 0.32f)
                {
                    // 포털에서 빠르게 발사
                    float k = u / 0.32f;
                    reach01 = 1f - (1f - k) * (1f - k);
                    open01 = Mathf.Lerp(0f, 1f, k);
                }
                else if (u < 0.56f)
                {
                    // 목표 위에서 움켜쥐기!
                    float k = (u - 0.32f) / 0.24f;
                    reach01 = 1f;
                    open01 = 1f - k;
                    if (!s.grabbed && k >= 0.65f)
                    {
                        s.grabbed = true;
                        int perClone = manager.GrabEvolutionTier >= 4 ? 3 : manager.GrabEvolutionTier >= 3 ? 2 : 1;
                        _tmpPositions.Clear();
                        int got = manager.trashSwarm.CollectBurstAround(s.targetPos, 0.65f, perClone, playerDest, false, _tmpPositions);
                        if (got > 0)
                        {
                            if (fx != null) fx.SpawnGrabBurst(s.targetPos, (i % 2 == 0), 4, false, false);
                            if (manager.sfx != null) manager.sfx.PlayPop(1.05f + (i % 5) * 0.06f);
                            if (catalysts != null) catalysts.TryDetonateNear(s.targetPos, 0.85f, playerDest);
                        }
                    }
                }
                else
                {
                    // 포털로 빠르게 회수
                    float k = (u - 0.56f) / 0.44f;
                    reach01 = 1f - k * k;
                    open01 = 0f;
                }

                Vector3 handPos = Vector3.Lerp(s.portalPos, s.targetPos, reach01);
                Vector3 dir = (s.targetPos - s.portalPos);
                if (dir.sqrMagnitude < 0.0001f) dir = Vector3.down;
                Quaternion lookRot = Quaternion.LookRotation(dir.normalized, Vector3.up);

                s.portalRing.position = s.portalPos;
                s.portalRing.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                float portalPulse = Mathf.Sin(u * Mathf.PI);
                float rScale = Mathf.Lerp(0.06f, 0.26f, portalPulse);
                s.portalRing.localScale = new Vector3(rScale, 1f, rScale);

                s.handTransform.position = handPos;
                s.handTransform.rotation = lookRot;
                if (s.handPose != null) s.handPose.SetOpen01(open01);

                // 와이어 연결
                Vector3 diff = handPos - s.portalPos;
                float dist = diff.magnitude;
                if (dist > 0.05f)
                {
                    s.wireTransform.gameObject.SetActive(true);
                    s.wireTransform.position = (s.portalPos + handPos) * 0.5f;
                    s.wireTransform.rotation = Quaternion.FromToRotation(Vector3.up, diff / dist);
                    s.wireTransform.localScale = new Vector3(0.018f, dist * 0.5f, 0.018f);
                }
                else
                {
                    s.wireTransform.gameObject.SetActive(false);
                }

                Color c = s.color;
                c.a = s.color.a * Mathf.Clamp01(Mathf.Sin(u * Mathf.PI) * 1.4f);
                s.mpb.SetColor(BaseColorId, c);
                s.mpb.SetColor(ColorId, c);
                for (int r = 0; r < s.renderers.Length; r++)
                {
                    if (s.renderers[r] != null) s.renderers[r].SetPropertyBlock(s.mpb);
                }
            }
        }

        private void TrySpawnClone(GamePrototypeManager manager, Vector3 aimPoint, int desiredMax, bool activeOverdrive = false)
        {
            int activeCount = 0;
            CloneSlot free = null;
            for (int i = 0; i < MaxClones; i++)
            {
                if (_slots[i].active) activeCount++;
                else if (free == null) free = _slots[i];
            }
            if (free == null || activeCount >= Mathf.Min(desiredMax, MaxClones)) return;

            float spread = Mathf.Clamp(manager.SweepRadius * (activeOverdrive ? 1.55f : 1.15f), 0.75f, 2.80f);
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float rad = Random.Range(0.28f, spread);
            Vector3 targetPos = aimPoint + new Vector3(Mathf.Cos(ang) * rad, 0.04f, Mathf.Sin(ang) * rad);

            // 포털은 목표 지점 주변 대각선 위 허공 (1인칭 시야 방해 없음!)
            float portalAng = ang + Random.Range(-0.55f, 0.55f);
            Vector3 portalPos = targetPos + new Vector3(Mathf.Cos(portalAng) * 0.55f, Random.Range(0.75f, 1.35f), Mathf.Sin(portalAng) * 0.55f);

            free.active = true;
            free.age = 0f;
            float baseDur = Mathf.Clamp(0.46f - manager.GrabEvolutionTier * 0.045f, 0.28f, 0.44f);
            free.duration = activeOverdrive ? baseDur * 0.62f : baseDur;
            free.portalPos = portalPos;
            free.targetPos = targetPos;
            free.grabbed = false;

            int tier = activeOverdrive ? 4 : manager.GrabEvolutionTier;
            if (tier >= 4)
                free.color = (Random.value > 0.45f) ? new Color(1.0f, 0.84f, 0.24f, 0.78f) : new Color(1.0f, 0.36f, 0.86f, 0.76f);
            else if (tier >= 3)
                free.color = (Random.value > 0.5f) ? new Color(0.28f, 0.86f, 1.0f, 0.76f) : new Color(0.66f, 0.44f, 1.0f, 0.76f);
            else
                free.color = new Color(0.30f, 0.88f, 1.0f, 0.70f);

            free.root.SetActive(true);
        }
    }
}
