using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v2.6] 그랩팩(GrabPack) 손가락 2단 관절 포즈 컨트롤러.
    ///
    /// 로컬 축 약속 (GloveHandBuilder 와 반드시 동일):
    ///   +Z = 손끝이 뻗는 방향, -Y = 손바닥 면(그립 패드가 붙은 쪽).
    ///   → 손가락은 -Y(손바닥 쪽)로 말려 들어가 쥐고, 펴지면 +Z 로 곧게 뻗는다.
    ///
    /// open01 = -0.12 : 손가락이 손바닥을 파고들 듯 꽉 깨문 주먹 (그립 오버슈트)
    /// open01 =  0.00 : 기본 주먹 (발사/회수/대기)
    /// open01 =  1.00 : 다섯 손가락을 부채처럼 활짝 펼친 손바닥 (도착 직전, 쓰레기를 향해)
    /// </summary>
    public class GrabPackHandPose : MonoBehaviour
    {
        public Transform[] fingerBases;
        public Transform[] fingerMids;
        public Transform thumbBase;
        public Transform thumbMid;

        // 손가락마다 벌어지는 방향과 정도. 새끼손가락이 가장 크게 벌어져 '보자기' 부채꼴이 된다.
        private static readonly float[] OpenSpreadY = { -23f, -8f, 8f, 25f };
        private static readonly float[] OpenSpreadScale = { 0.78f, 0.94f, 1.00f, 1.32f };

        private float _currentOpen01 = -99f;

        public float CurrentOpen01 => _currentOpen01;

        /// <summary>0 = 주먹, 1 = 활짝 편 손바닥. 값이 같으면 불필요한 Transform 갱신을 건너뛴다.</summary>
        public void SetOpen01(float open01)
        {
            open01 = Mathf.Clamp(open01, -0.12f, 1.10f);
            // 급격한 '재개방'(무거운 쓰레기를 놓쳐 다시 벌릴 때)만 한 프레임 0.4로 제한해 튀는 것을 막는다.
            // 정상적인 움켜쥐기 스냅은 그대로 살린다.
            if (_currentOpen01 > -1f && open01 - _currentOpen01 > 0.40f) open01 = _currentOpen01 + 0.40f;
            if (Mathf.Abs(open01 - _currentOpen01) < 0.0004f) return;
            _currentOpen01 = open01;

            float o = Mathf.Clamp01(open01);
            float spreadT = Mathf.Pow(o, 0.80f);   // 펴질 때 손가락이 시원하게 벌어지도록

            if (fingerBases != null)
            {
                for (int i = 0; i < fingerBases.Length; i++)
                {
                    Transform fb = fingerBases[i];
                    if (fb == null) continue;

                    float spread = i < OpenSpreadY.Length ? OpenSpreadY[i] : 0f;
                    float scale = i < OpenSpreadScale.Length ? OpenSpreadScale[i] : 1f;

                    // 주먹 84°(손바닥 쪽으로 말림) ↔ 활짝 -9°(곧게 뻗어 살짝 젖혀짐)
                    float pitch = Mathf.Lerp(84f, -9f, o);
                    if (open01 < 0f) pitch += -open01 * 62f;   // 그립 오버슈트: 손바닥을 더 파고들게 감아쥔다

                    float yaw = spread * scale * spreadT;
                    fb.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                }
            }

            if (fingerMids != null)
            {
                float midPitch = Mathf.Lerp(82f, 0f, o);
                if (open01 < 0f) midPitch += -open01 * 44f;
                Quaternion midRot = Quaternion.Euler(midPitch, 0f, 0f);
                for (int i = 0; i < fingerMids.Length; i++)
                {
                    if (fingerMids[i] != null) fingerMids[i].localRotation = midRot;
                }
            }

            if (thumbBase != null)
            {
                thumbBase.localRotation = Quaternion.Euler(
                    Mathf.Lerp(28f, -10f, o),
                    Mathf.Lerp(62f, -46f, o),
                    Mathf.Lerp(-24f, 14f, o));
            }

            if (thumbMid != null)
            {
                thumbMid.localRotation = Quaternion.Euler(
                    Mathf.Lerp(48f, -2f, o),
                    Mathf.Lerp(18f, -8f, o),
                    0f);
            }
        }
    }
}
