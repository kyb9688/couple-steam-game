using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v2.5] 7단계 재벌 회장 대저택의 '부술 수 있는 벽'.
    ///  - facilityTag: "main" = 본관 내벽(벽 폭파), "vault" = 비밀 금고 벽(금고 개방)
    ///  - BreakApart(): 먼지·파편 연출과 함께 콜라이더/렌더러를 끄고 오브젝트를 제거한다.
    /// </summary>
    public class StageFacilityWall : MonoBehaviour
    {
        public string facilityTag = "interior";
        public bool broken;

        public bool BreakApart()
        {
            if (broken) return false;
            broken = true;

            Vector3 c = transform.position + Vector3.up * 0.9f;
            BurstImpactFx.Spawn(c, new Color(0.96f, 0.86f, 0.62f), 2.2f);
            SparkleBurst.Spawn(c, 18, 1.2f, new Color(1f, 0.92f, 0.70f));

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = false;
            var colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].enabled = false;

            Destroy(gameObject);
            return true;
        }
    }
}
