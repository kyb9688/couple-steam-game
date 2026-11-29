using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// 방 구석 고정/회전 CCTV.
    ///
    /// [v2.5] 스캔 리듬: 일정 주기로 '경계 ON(빨간불 · 렌즈 회전)' ↔ '사각/녹화 대기(불빛 꺼짐)'
    /// 구간이 번갈아 온다. 불빛이 꺼진 틈에 낚아채면 의심 상승이 거의 없고(×0.15),
    /// 빨간불이 켜진 정면에서 훔치면 크게 오른다(×1.0). → "언제 손을 뻗을까"라는 리듬이 생긴다.
    ///
    /// 2번 장비(물티슈/대걸레 단계)로 조준해 좌클릭하면 거품에 덮여 일정 시간 완전 무력화.
    /// </summary>
    public class SecurityCameraController : MonoBehaviour
    {
        public Transform pivotTransform;
        public Renderer visionConeRenderer;
        public Light statusLight;
        public float sweepAngle = 38f;
        public float sweepSpeed = 0.7f;
        public float viewRange = 6.0f;
        public float viewHalfAngle = 30f;

        [Header("Scan Rhythm (v2.5)")]
        public float scanCycle = 3.4f;        // 경계 ON + 사각 구간 전체 주기(초)
        public float alertPortion = 0.62f;    // 주기 중 빨간불(경계) 비중
        public float phaseOffset = 0f;        // 카메라마다 리듬을 어긋나게

        public bool IsBlinded => _blindTimer > 0f;
        public float BlindRemaining => Mathf.Max(0f, _blindTimer);

        /// <summary>빨간불이 켜져 실제로 '목격'되는 구간.</summary>
        public bool IsAlertWindow => !IsBlinded && _scanTimer < scanCycle * Mathf.Clamp(alertPortion, 0.2f, 0.95f);
        /// <summary>불빛이 꺼진 사각 구간 — 이때 슈킹하면 의심이 거의 안 오른다.</summary>
        public bool IsBlindWindow => !IsBlinded && !IsAlertWindow;
        /// <summary>의심 상승 배율(0 = 완전 무력화, 0.15 = 사각, 1.0 = 정면 목격).</summary>
        public float ExposureFactor01 => IsBlinded ? 0f : IsAlertWindow ? 1f : 0.15f;
        /// <summary>다음 빨간불까지 남은 시간(사각 구간일 때만 의미).</summary>
        public float TimeToAlert => IsAlertWindow ? 0f : Mathf.Max(0f, scanCycle - _scanTimer);
        public float ScanPhase01 => scanCycle > 0.01f ? Mathf.Repeat(_scanTimer / scanCycle, 1f) : 0f;
        public int ScanWindowId { get; private set; }

        private Quaternion _baseRot;
        private float _blindTimer;
        private float _sprayProgress;
        private float _phase;
        private float _scanTimer;
        private Material _coneMat;
        private Material _orbMat;

        private void Awake()
        {
            if (pivotTransform == null) pivotTransform = transform;
            _baseRot = pivotTransform.localRotation;
            if (visionConeRenderer != null)
            {
                _coneMat = visionConeRenderer.material;
            }
            _scanTimer = Mathf.Repeat(phaseOffset, Mathf.Max(0.2f, scanCycle));
        }

        private void Update()
        {
            if (scanCycle < 0.3f) scanCycle = 0.3f;
            _scanTimer += Time.deltaTime;
            if (_scanTimer >= scanCycle)
            {
                _scanTimer -= scanCycle;
                ScanWindowId++;
            }

            if (_blindTimer > 0f)
            {
                _blindTimer -= Time.deltaTime;
                if (visionConeRenderer != null) visionConeRenderer.enabled = false;
                if (statusLight != null) statusLight.color = new Color(0.55f, 0.85f, 1.0f);
                if (_orbMat != null)
                {
                    Color bc = new Color(0.45f, 0.88f, 1.0f);
                    if (_orbMat.HasProperty("_BaseColor")) _orbMat.SetColor("_BaseColor", bc);
                    _orbMat.SetColor("_EmissionColor", bc * 1.8f);
                }
                return;
            }

            bool alert = IsAlertWindow;
            if (visionConeRenderer != null) visionConeRenderer.enabled = true;

            if (alert)
            {
                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 7.5f + phaseOffset);
                if (statusLight != null) statusLight.color = Color.red;
                if (_orbMat != null)
                {
                    Color rc = new Color(1f, 0.12f, 0.10f);
                    if (_orbMat.HasProperty("_BaseColor")) _orbMat.SetColor("_BaseColor", rc);
                    _orbMat.SetColor("_EmissionColor", rc * (1.6f + pulse));
                }
                if (_coneMat != null)
                {
                    if (_coneMat.HasProperty("_BaseColor")) _coneMat.SetColor("_BaseColor", new Color(1f, 0.14f, 0.10f, 0.16f));
                    if (_coneMat.HasProperty("_EmissionColor")) _coneMat.SetColor("_EmissionColor", new Color(0.90f, 0.10f, 0.08f) * 0.9f);
                }
            }
            else
            {
                // 사각 구간: 불빛 꺼짐. 다음 경계가 0.6초 앞이면 살짝 깜빡여 예고한다.
                bool warning = TimeToAlert <= 0.6f;
                float blink = warning ? (Mathf.Sin(Time.time * 26f) > 0f ? 0.9f : 0.05f) : 0.08f;
                if (statusLight != null) statusLight.color = new Color(0.12f, 0.14f, 0.20f) * 1f;
                if (_orbMat != null)
                {
                    Color dc = new Color(0.22f, 0.26f, 0.34f);
                    if (_orbMat.HasProperty("_BaseColor")) _orbMat.SetColor("_BaseColor", dc);
                    _orbMat.SetColor("_EmissionColor", new Color(0.55f, 0.20f, 0.14f) * (0.4f + blink * 2.2f));
                }
                if (_coneMat != null)
                {
                    if (_coneMat.HasProperty("_BaseColor")) _coneMat.SetColor("_BaseColor", new Color(0.40f, 0.44f, 0.52f, 0.05f));
                    if (_coneMat.HasProperty("_EmissionColor")) _coneMat.SetColor("_EmissionColor", Color.black);
                }
            }

            // 경계 구간에는 회전 스캔, 사각 구간에는 렌즈를 고정(잠깐 쉬는 느낌)
            if (alert)
            {
                _phase += Time.deltaTime * sweepSpeed;
                float yaw = Mathf.Sin(_phase) * sweepAngle;
                pivotTransform.localRotation = _baseRot * Quaternion.Euler(0f, yaw, 0f);
            }
        }

        /// <summary>기하학적으로 시야 안에 있는가(불빛 상태 무관).</summary>
        public bool CanSeePosition(Vector3 targetPos)
        {
            if (IsBlinded) return false;
            Vector3 origin = pivotTransform.position;
            Vector3 toTarget = targetPos - origin;
            float dist = toTarget.magnitude;
            if (dist > viewRange) return false;

            float angle = Vector3.Angle(pivotTransform.forward, toTarget.normalized);
            if (angle > viewHalfAngle) return false;

            if (Physics.Raycast(origin, toTarget.normalized, out RaycastHit hit, dist - 0.15f))
            {
                if (!hit.collider.GetComponentInParent<FirstPersonCleanerController>() &&
                    !hit.collider.GetComponentInParent<TreasureTarget>())
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>[v2.5] 실제로 목격되는가 = 시야 안 + 빨간불 ON.</summary>
        public bool CanSpotPosition(Vector3 targetPos)
        {
            return IsAlertWindow && CanSeePosition(targetPos);
        }

        /// <summary>2번 장비(물티슈/대걸레)로 거품을 뿌려 CCTV 무력화</summary>
        public bool ApplyFoamSpray(float dt, float blindDuration)
        {
            if (IsBlinded) return false;
            _sprayProgress += dt;
            if (_sprayProgress >= 0.45f)
            {
                _sprayProgress = 0f;
                _blindTimer = blindDuration;
                return true;
            }
            return false;
        }

        /// <summary>[v2.5] 블랙카드(경비 매수) 같은 외부 효과로 즉시 무력화.</summary>
        public void ForceBlind(float seconds)
        {
            _blindTimer = Mathf.Max(_blindTimer, seconds);
            _sprayProgress = 0f;
        }

        public void ResetCamera()
        {
            _blindTimer = 0f;
            _sprayProgress = 0f;
            _scanTimer = Mathf.Repeat(phaseOffset, Mathf.Max(0.2f, scanCycle));
            if (pivotTransform == null) pivotTransform = transform;
            _baseRot = pivotTransform.localRotation;
        }

        /// <summary>
        /// Stage 2~7에 장식용으로 배치된 security_camera 프롭을 실시간 감시/거품 무력화 가능한 CCTV로 자동 연결한다.
        /// </summary>
        public static void AutoAttachToStageCameras()
        {
            var renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                Transform t = r.transform;
                string lower = t.name.ToLowerInvariant();
                if (!lower.Contains("security_camera")) continue;
                if (t.GetComponentInParent<SecurityCameraController>() != null) continue;

                GameObject camGo = t.gameObject;
                BoxCollider col = camGo.GetComponent<BoxCollider>();
                if (col == null) col = camGo.AddComponent<BoxCollider>();
                col.size = new Vector3(0.55f, 0.55f, 0.55f);
                col.isTrigger = true;

                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(orb.GetComponent<Collider>());
                orb.name = "CCTV_StatusOrb";
                orb.transform.SetParent(camGo.transform, false);
                orb.transform.localPosition = new Vector3(0f, 0.10f, 0.18f);
                orb.transform.localScale = Vector3.one * 0.12f;
                Material orbMat = new Material(lit);
                orbMat.color = Color.red;
                if (orbMat.HasProperty("_BaseColor")) orbMat.SetColor("_BaseColor", Color.red);
                orbMat.EnableKeyword("_EMISSION");
                orbMat.SetColor("_EmissionColor", Color.red * 2.2f);
                orb.GetComponent<Renderer>().sharedMaterial = orbMat;

                var ctrl = camGo.AddComponent<SecurityCameraController>();
                ctrl.pivotTransform = camGo.transform;
                ctrl._orbMat = orbMat;
                ctrl.sweepAngle = 28f;
                ctrl.sweepSpeed = 0.65f;
                ctrl.viewRange = 7.5f;
                ctrl.viewHalfAngle = 36f;
                ctrl.scanCycle = 3.4f;
                ctrl.phaseOffset = Mathf.Abs(camGo.transform.position.x * 1.7f + camGo.transform.position.z * 0.9f) % 3.4f;
            }
        }

        /// <summary>
        /// [v2.5] 넓어진 신규 구역(백화점 명품관 등)에 감시 카메라를 런타임 생성.
        /// </summary>
        public static SecurityCameraController SpawnRuntime(Transform parent, Vector3 pos, float yawDegrees, float range, float halfAngle, float sweep)
        {
            GameObject camGo = new GameObject("SecurityCamera_Runtime");
            if (parent != null) camGo.transform.SetParent(parent, false);
            camGo.transform.position = pos;
            camGo.transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material bodyMat = new Material(lit);
            Color body = new Color(0.86f, 0.86f, 0.84f);
            if (bodyMat.HasProperty("_BaseColor")) bodyMat.SetColor("_BaseColor", body);
            bodyMat.color = body;
            if (bodyMat.HasProperty("_Smoothness")) bodyMat.SetFloat("_Smoothness", 0.35f);

            GameObject body2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(body2.GetComponent<Collider>());
            body2.name = "Body";
            body2.transform.SetParent(camGo.transform, false);
            body2.transform.localPosition = Vector3.zero;
            body2.transform.localScale = new Vector3(0.34f, 0.22f, 0.46f);
            body2.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(lens.GetComponent<Collider>());
            lens.name = "Lens";
            lens.transform.SetParent(camGo.transform, false);
            lens.transform.localPosition = new Vector3(0f, 0f, 0.30f);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lens.transform.localScale = new Vector3(0.18f, 0.10f, 0.18f);
            lens.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(orb.GetComponent<Collider>());
            orb.name = "CCTV_StatusOrb";
            orb.transform.SetParent(camGo.transform, false);
            orb.transform.localPosition = new Vector3(0f, 0.15f, 0.16f);
            orb.transform.localScale = Vector3.one * 0.14f;
            Material orbMat = new Material(lit);
            orbMat.color = Color.red;
            if (orbMat.HasProperty("_BaseColor")) orbMat.SetColor("_BaseColor", Color.red);
            orbMat.EnableKeyword("_EMISSION");
            orbMat.SetColor("_EmissionColor", Color.red * 2.2f);
            orb.GetComponent<Renderer>().sharedMaterial = orbMat;

            BoxCollider col = camGo.AddComponent<BoxCollider>();
            col.size = new Vector3(0.55f, 0.55f, 0.7f);
            col.isTrigger = true;

            var ctrl = camGo.AddComponent<SecurityCameraController>();
            ctrl.pivotTransform = camGo.transform;
            ctrl._orbMat = orbMat;
            ctrl.sweepAngle = sweep;
            ctrl.sweepSpeed = 0.6f;
            ctrl.viewRange = range;
            ctrl.viewHalfAngle = halfAngle;
            ctrl.scanCycle = 3.4f;
            ctrl.phaseOffset = Mathf.Abs(pos.x * 1.3f + pos.z * 0.7f) % 3.4f;
            return ctrl;
        }
    }
}
