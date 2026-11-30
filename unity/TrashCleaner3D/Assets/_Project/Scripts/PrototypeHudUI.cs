using System.Collections.Generic;
using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// TrashCleaner3D v1.8 UI:
    /// - 무설명 UX: 긴 설명 문장 대신 짧은 키 배지([F]·[E]·[M]) · 아이콘 · 수치(+3% · ×1.2) · 색상 펄스로 안내
    /// - 통합 강화소([E]) 내부 268노드 10계열 강화 트리 + 휠 줌·드래그 팬·[R]·뷰포트 컬링
    /// - 수거통이 가득 차면 테두리 색 펄스 + 차량 방향 컴패스(➤ 방향 · m) 표시
    /// - 차량 칩: 적재 제한·배차 대기 없이 정산 배수(×1.0~×1.8)와 편의성 해금(마당/문앞/80% 원격)만 표시
    /// - Stage 2 4방(거실·주방·안방·화장실) 실시간 클리어 체크리스트 + Before→After 점등 플래시
    /// </summary>
    public class PrototypeHudUI : MonoBehaviour
    {
        public GamePrototypeManager manager;
        public FirstPersonCleanerController controller;

        private enum PostRoundTab { Receipt, CashUpgrades }
        private PostRoundTab _postTab = PostRoundTab.Receipt;
        private GamePhase _lastObservedPhase = GamePhase.Phase1_TrashRemoval;

        private float _pileHpDisplay = 1f;
        private float _pileHpTrail = 1f;

        private bool _stylesReady;
        private Camera _cam;
        private Font _krFont;
        private Texture2D _whiteTex;
        private Texture2D _dimTex;
        private Texture2D _vignetteTex;
        private Texture2D[] _stageThumbs;

        private GUIStyle _inkLeft;
        private GUIStyle _inkBold;
        private GUIStyle _inkCenter;
        private GUIStyle _inkRight;
        private GUIStyle _inkSmall;
        private GUIStyle _inkWrap;
        private GUIStyle _inkTinyRight;

        private GUIStyle _lightLeft;
        private GUIStyle _lightBold;
        private GUIStyle _lightCenter;
        private GUIStyle _lightRight;
        private GUIStyle _lightSmall;
        private GUIStyle _lightBigCenter;

        private GUIStyle _worldPopStyle;
        private GUIStyle _worldPopMoneyStyle;
        private GUIStyle _moneyBadgeStyle;
        private GUIStyle _moneyPendingStyle;
        private GUIStyle _kioskHeaderStyle;
        private GUIStyle _nodeTitleStyle;
        private GUIStyle _nodeSubStyle;
        private GUIStyle _btnStyle;

        private struct TreeNodeDef
        {
            public string id, shortName, fullTitle, statDesc, unlockHint, parentId, desc;
            public Vector2 offset;
            public int level, maxLevel, cost, branch;
            public bool unlocked, affordable, isMilestone, isCore;
            public Color accent;
        }

        private void Awake()
        {
            _whiteTex = MakeTex(Color.white);
            _dimTex = MakeTex(new Color(0.075f, 0.065f, 0.055f, 0.86f));
            _vignetteTex = MakeVignetteTex(64);
            if (Application.platform == RuntimePlatform.WebGLPlayer)
            {
                _krFont = Resources.Load<Font>("Fonts/KRFont");
            }
            if (_krFont == null)
            {
                try
                {
                    _krFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "NanumGothic", "Arial" }, 14);
                }
                catch
                {
                    _krFont = null;
                }
            }
            if (_krFont == null) _krFont = Resources.Load<Font>("Fonts/KRFont");

            _stageThumbs = new Texture2D[CampaignProgressStore.TotalStages];
            for (int i = 0; i < CampaignProgressStore.TotalStages; i++)
            {
                _stageThumbs[i] = Resources.Load<Texture2D>(CampaignProgressStore.Stages[i].thumbResourcePath);
            }
        }

        private static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static Texture2D MakeVignetteTex(int sz)
        {
            var t = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            float inv = 1f / (sz - 1);
            for (int y = 0; y < sz; y++)
            {
                float ny = (y * inv) * 2f - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x * inv) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.SmoothStep(0.42f, 1.18f, r);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            t.Apply();
            return t;
        }

        private GUIStyle MakeLabelStyle(int size, FontStyle fs, TextAnchor align, Color col, bool wrap = false)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                font = _krFont != null ? _krFont : GUI.skin.font,
                fontSize = size,
                fontStyle = fs,
                alignment = align,
                wordWrap = wrap,
                clipping = wrap ? TextClipping.Clip : TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            s.normal.textColor = col;
            return s;
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            Color ink = new Color(0.185f, 0.150f, 0.115f);
            Color white = Color.white;

            _inkLeft = MakeLabelStyle(13, FontStyle.Normal, TextAnchor.MiddleLeft, ink);
            _inkBold = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleLeft, ink);
            _inkCenter = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleCenter, ink);
            _inkRight = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleRight, ink);
            _inkSmall = MakeLabelStyle(12, FontStyle.Normal, TextAnchor.MiddleLeft, ink);
            _inkWrap = MakeLabelStyle(12, FontStyle.Normal, TextAnchor.UpperLeft, ink, true);
            _inkTinyRight = MakeLabelStyle(11, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.42f, 0.33f, 0.20f));

            _lightLeft = MakeLabelStyle(13, FontStyle.Normal, TextAnchor.MiddleLeft, white);
            _lightBold = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleLeft, white);
            _lightCenter = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleCenter, white);
            _lightRight = MakeLabelStyle(13, FontStyle.Bold, TextAnchor.MiddleRight, white);
            _lightSmall = MakeLabelStyle(12, FontStyle.Bold, TextAnchor.MiddleLeft, white);
            _lightBigCenter = MakeLabelStyle(20, FontStyle.Bold, TextAnchor.MiddleCenter, white);

            _worldPopStyle = MakeLabelStyle(17, FontStyle.Bold, TextAnchor.MiddleCenter, white);
            _worldPopMoneyStyle = MakeLabelStyle(22, FontStyle.Bold, TextAnchor.MiddleCenter, white);
            _moneyBadgeStyle = MakeLabelStyle(26, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(1f, 0.94f, 0.62f));
            _moneyPendingStyle = MakeLabelStyle(14, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.55f, 1f, 0.72f));
            _kioskHeaderStyle = MakeLabelStyle(17, FontStyle.Bold, TextAnchor.MiddleLeft, white);
            _nodeTitleStyle = MakeLabelStyle(12, FontStyle.Bold, TextAnchor.MiddleCenter, white);
            _nodeSubStyle = MakeLabelStyle(11, FontStyle.Bold, TextAnchor.MiddleCenter, white);

            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                font = _krFont != null ? _krFont : GUI.skin.font,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 2, 2)
            };
        }

        private void OnGUI()
        {
            if (manager == null) return;
            EnsureStyles();
            if (_cam == null) _cam = Camera.main;

            if (manager.Phase != _lastObservedPhase)
            {
                if (manager.Phase == GamePhase.RoomCompleted) _postTab = PostRoundTab.Receipt;
                _lastObservedPhase = manager.Phase;
            }

            float w = Screen.width;
            float h = Screen.height;

            DrawScreenOverlays(w, h);
            DrawFloatingWorldPopups(w, h);

            if (manager.Phase == GamePhase.StageMindMap) DrawStageMindMap(w, h);
            else if (manager.Phase == GamePhase.Phase1_TrashRemoval || manager.Phase == GamePhase.Phase2_FloorMopping)
            {
                DrawHud(w, h);
                DrawCrosshairAndPrompt(w, h);
            }
            else if (manager.Phase == GamePhase.TreasureDecision)
            {
                DrawHud(w, h);
                DrawTreasureDecisionModal(w, h);
            }
            else if (manager.Phase == GamePhase.MindMapUpgrade)
            {
                if (manager.IsMansionStage) DrawMansionWorkbench(w, h);
                else DrawUpgradeKioskTree(w, h, false);
            }
            else if (manager.Phase == GamePhase.SettingsMenu) DrawSettingsMenu(w, h);
            else if (manager.Phase == GamePhase.RoomCompleted) DrawPostRoundHub(w, h);
        }

        private void DrawScreenOverlays(float w, float h)
        {
            float blur = manager.StenchBlur01;
            if (blur > 0.01f && _vignetteTex != null)
            {
                float pulse = 0.90f + 0.10f * Mathf.Sin(Time.time * 1.8f);
                Color veil = manager.StenchStage >= 3
                    ? new Color(0.56f, 0.44f, 0.24f, 0.52f * blur * pulse)
                    : new Color(0.58f, 0.50f, 0.30f, 0.32f * blur * pulse);
                GUI.color = veil;
                GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);
                GUI.color = Color.white;
            }

            if (!manager.IsOutsideVentilating && manager.StenchPercent >= 75f && _vignetteTex != null)
            {
                float t = Mathf.Clamp01((manager.StenchPercent - 75f) / 25f);
                Color edge = manager.StenchStage >= 3
                    ? new Color(0.50f, 0.14f, 0.44f, Mathf.Lerp(0.18f, 0.50f, t))
                    : new Color(0.38f, 0.46f, 0.12f, Mathf.Lerp(0.12f, 0.38f, t));
                GUI.color = edge;
                GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);
                GUI.color = Color.white;
            }

            if (manager.TreasureFlash01 > 0.01f)
            {
                DrawRect(new Rect(0, 0, w, h), new Color(1.0f, 0.92f, 0.45f, manager.TreasureFlash01 * 0.26f));
            }

            if (manager.StealAlertFlash01 > 0.01f && _vignetteTex != null)
            {
                GUI.color = new Color(0.95f, 0.16f, 0.14f, manager.StealAlertFlash01 * 0.48f);
                GUI.DrawTexture(new Rect(0, 0, w, h), _vignetteTex);
                GUI.color = Color.white;
            }

            if (manager.FreshAirFlash01 > 0.01f) DrawRect(new Rect(0, 0, w, h), new Color(0.65f, 0.92f, 1f, manager.FreshAirFlash01 * 0.12f));
            if (manager.RoomClearFlash01 > 0.01f) DrawRect(new Rect(0, 0, w, h), new Color(1.0f, 0.98f, 0.84f, manager.RoomClearFlash01 * 0.24f));
        }

        private void DrawBorderGlow(float w, float h, Color c, float bw)
        {
            DrawRect(new Rect(0, 0, w, bw), c);
            DrawRect(new Rect(0, h - bw, w, bw), c);
            DrawRect(new Rect(0, bw, bw, h - bw * 2), c);
            DrawRect(new Rect(w - bw, bw, bw, h - bw * 2), c);
        }

        private void DrawFloatingWorldPopups(float w, float h)
        {
            if (_cam == null) return;
            foreach (var ft in manager.FloatingTexts)
            {
                Vector3 sp = _cam.WorldToScreenPoint(ft.worldPos);
                if (sp.z <= 0.1f) continue;
                float sx = Mathf.Round(sp.x), sy = Mathf.Round(h - sp.y);
                float alpha = Mathf.Clamp01(1f - (ft.age / ft.duration) * (ft.age / ft.duration));
                Color c = ft.color; c.a = alpha;

                bool moneyPop = ft.text.IndexOf('$') >= 0;
                GUIStyle st = moneyPop ? _worldPopMoneyStyle : _worldPopStyle;
                float bw = moneyPop ? 420f : 320f;
                float bh = moneyPop ? 34f : 28f;

                st.normal.textColor = new Color(0.09f, 0.075f, 0.055f, alpha * 0.92f);
                GUI.Label(new Rect(sx - bw * 0.5f + 1, sy - bh * 0.5f, bw, bh), ft.text, st);
                GUI.Label(new Rect(sx - bw * 0.5f - 1, sy - bh * 0.5f, bw, bh), ft.text, st);
                GUI.Label(new Rect(sx - bw * 0.5f, sy - bh * 0.5f - 1, bw, bh), ft.text, st);
                GUI.Label(new Rect(sx - bw * 0.5f, sy - bh * 0.5f + 1, bw, bh), ft.text, st);
                st.normal.textColor = c;
                GUI.Label(new Rect(sx - bw * 0.5f, sy - bh * 0.5f, bw, bh), ft.text, st);
            }
        }

        private void DrawGlassPanel(Rect r, Color bg, Color border, Color? leftAccent = null, int bw = 1)
        {
            DrawBorderedBox(r, bg, border, bw);
            // 상단 1px 유리 광택 하이라이트 + 하단 1px 깊이감 엣지
            if (r.width > 4f && r.height > 4f)
            {
                DrawRect(new Rect(r.x + bw, r.y + bw, r.width - bw * 2f, 1f), new Color(1f, 1f, 1f, 0.13f));
                DrawRect(new Rect(r.x + bw, r.yMax - bw - 1f, r.width - bw * 2f, 1f), new Color(0f, 0f, 0f, 0.35f));
            }
            if (leftAccent.HasValue)
            {
                DrawRect(new Rect(r.x + bw, r.y + bw, 3f, r.height - bw * 2f), leftAccent.Value);
            }
        }

        private void DrawGlossyBar(Rect r, float fill01, Color fillCol, Color trackCol)
        {
            DrawRect(r, trackCol);
            float f = Mathf.Clamp01(fill01);
            if (f <= 0.001f) return;
            float fw = Mathf.Max(2f, r.width * f);
            DrawRect(new Rect(r.x, r.y, fw, r.height), fillCol);
            // 상단 글로스 스트립
            float glossH = Mathf.Max(1f, Mathf.Floor(r.height * 0.40f));
            DrawRect(new Rect(r.x, r.y, fw, glossH), Color.Lerp(fillCol, Color.white, 0.30f));
        }

        private void DrawActionSlot(Rect r, string keyCap, string subLabel, string aiIconName, bool selected, bool ready, bool active, float cooldown01, Color accentCol)
        {
            Color bg = active ? new Color(accentCol.r * 0.25f, accentCol.g * 0.25f, accentCol.b * 0.25f, 0.92f)
                     : selected ? new Color(0.11f, 0.14f, 0.20f, 0.92f)
                     : new Color(0.055f, 0.070f, 0.105f, 0.84f);
            Color bd = (selected || active) ? accentCol
                     : ready ? new Color(accentCol.r, accentCol.g, accentCol.b, 0.55f)
                     : new Color(1f, 1f, 1f, 0.14f);

            // 선택/활성 시 은은한 상단 글로우
            if (selected || active)
            {
                DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(accentCol.r, accentCol.g, accentCol.b, 0.22f));
            }
            DrawGlassPanel(r, bg, bd, null, (selected || active) ? 2 : 1);

            // 3D AI 아이콘
            Texture2D ic = LoadAiIcon(aiIconName);
            if (ic != null)
            {
                float pad = 9f;
                Rect ir = new Rect(r.x + pad, r.y + 7f, r.width - pad * 2f, r.height - 22f);
                GUI.color = (selected || ready || active) ? Color.white : new Color(0.45f, 0.48f, 0.55f, 0.72f);
                GUI.DrawTexture(ir, ic, ScaleMode.ScaleToFit);
                GUI.color = Color.white;
            }

            // 쿨타임 어두운 오버레이 (위에서 아래로 줄어듦)
            if (cooldown01 > 0.005f)
            {
                float ch = (r.height - 2f) * Mathf.Clamp01(cooldown01);
                DrawRect(new Rect(r.x + 1f, r.yMax - 1f - ch, r.width - 2f, ch), new Color(0.02f, 0.03f, 0.06f, 0.68f));
            }

            // 좌상단 미니 키캡 배지
            Rect kb = new Rect(r.x + 3f, r.y + 3f, 16f, 15f);
            DrawRect(kb, (selected || active) ? accentCol : new Color(0.14f, 0.18f, 0.25f, 0.92f));
            GUI.color = (selected || active) ? new Color(0.06f, 0.07f, 0.10f) : new Color(0.86f, 0.90f, 0.96f);
            GUI.Label(kb, keyCap, _nodeSubStyle);

            // 하단 짧은 라벨 (또는 쿨타임 초)
            GUI.color = (selected || active) ? Color.white : ready ? new Color(0.82f, 0.86f, 0.92f) : new Color(0.58f, 0.62f, 0.70f);
            GUI.Label(new Rect(r.x + 2f, r.yMax - 16f, r.width - 4f, 15f), subLabel, _nodeSubStyle);
            GUI.color = Color.white;
        }

        private void DrawHud(float w, float h)
        {
            // ===== [v4.0] 20종 유사게임 HUD 벤치마크 기반 4-구역 3D 아이콘 택티컬 글래스 HUD =====
            float topY = Mathf.Round(Mathf.Max(18f, h * 0.026f));
            float botSafe = Mathf.Round(Mathf.Max(30f, h * 0.044f));
            float sideX = Mathf.Round(Mathf.Max(18f, w * 0.022f));

            Color glassBg = new Color(0.055f, 0.070f, 0.105f, 0.84f);
            Color glassLine = new Color(1f, 1f, 1f, 0.15f);
            bool isMopPhase = manager.Phase == GamePhase.Phase2_FloorMopping;
            Color phaseAccent = isMopPhase ? new Color(0.28f, 0.78f, 1f) : new Color(0.26f, 0.90f, 0.56f);

            // ===== 1. 좌상단: 스테이지 & 청소 진행률 카드 (PowerWash / Lawn Mowing / Crime Scene 패턴) =====
            float leftW = 242f;
            Rect stageCard = new Rect(sideX, topY, leftW, 70f);
            DrawGlassPanel(stageCard, glassBg, glassLine, phaseAccent, 1);

            // 상단 행: ST.N 스테이지명 + 페이즈 뱃지
            GUI.color = new Color(0.94f, 0.96f, 1f);
            GUI.Label(new Rect(stageCard.x + 12f, stageCard.y + 7f, 154f, 20f), $"ST.{manager.CurrentStage} {manager.CurrentStageTitle}", _lightBold);

            Rect phasePill = new Rect(stageCard.xMax - 74f, stageCard.y + 7f, 64f, 19f);
            DrawBorderedBox(phasePill, new Color(phaseAccent.r * 0.18f, phaseAccent.g * 0.18f, phaseAccent.b * 0.18f, 0.92f), new Color(phaseAccent.r, phaseAccent.g, phaseAccent.b, 0.70f), 1);
            GUI.color = phaseAccent;
            GUI.Label(phasePill, isMopPhase ? "스팀세척" : "수거중", _nodeSubStyle);

            // 하단 행: 굵은 광택 진행 바 + 선명한 % 수치
            Rect progBg = new Rect(stageCard.x + 12f, stageCard.y + 41f, leftW - 76f, 11f);
            DrawGlossyBar(progBg, manager.OverallCleanPercent / 100f, phaseAccent, new Color(1f, 1f, 1f, 0.12f));
            GUI.color = Color.white;
            GUI.Label(new Rect(stageCard.xMax - 58f, stageCard.y + 33f, 48f, 24f), $"{manager.OverallCleanPercent:0}%", _lightBigCenter);

            float leftNextY = stageCard.yMax + 7f;
            if (manager.IsMansionStage)
            {
                Rect mansionChip = new Rect(sideX, leftNextY, 134f, 26f);
                DrawGlassPanel(mansionChip, new Color(0.14f, 0.11f, 0.05f, 0.90f), new Color(0.92f, 0.76f, 0.30f), new Color(1f, 0.84f, 0.28f), 1);
                GUI.color = new Color(1f, 0.92f, 0.54f);
                GUI.Label(new Rect(mansionChip.x + 8f, mansionChip.y, mansionChip.width - 10f, mansionChip.height), "[Tab] 저택 작업대", _lightSmall);
                GUI.color = Color.white;
                leftNextY += 30f;
            }
            if (manager.CanEarlyCheckout)
            {
                Rect kChip = new Rect(sideX, leftNextY, 128f, 26f);
                DrawGlassPanel(kChip, new Color(0.22f, 0.07f, 0.08f, 0.88f), new Color(0.94f, 0.36f, 0.32f), new Color(1f, 0.42f, 0.38f), 1);
                GUI.color = new Color(1f, 0.78f, 0.74f);
                GUI.Label(new Rect(kChip.x + 8f, kChip.y, kChip.width - 10f, kChip.height), "[K] 조기 정산", _lightSmall);
                GUI.color = Color.white;
            }

            // ===== 2. 상단 중앙: 생존/위협 다이내믹 필 (악취 3D 아이콘 + CCTV 스캔 + 발각 위험) =====
            float barW = Mathf.Round(Mathf.Min(300f, w * 0.32f));
            float barX = Mathf.Round((w - barW) * 0.5f);
            float topCenterY = topY;

            if (manager.StenchPercent >= 1f)
            {
                int st = manager.StenchStage;
                Color stCol = manager.IsOutsideVentilating ? new Color(0.36f, 0.86f, 1f) :
                    st == 0 ? new Color(0.34f, 0.88f, 0.50f) :
                    st == 1 ? new Color(0.98f, 0.84f, 0.22f) :
                    st == 2 ? new Color(0.98f, 0.48f, 0.16f) : new Color(0.88f, 0.26f, 0.94f);

                Rect tc = new Rect(barX, topCenterY, barW, 32f);
                DrawGlassPanel(tc, glassBg, new Color(stCol.r, stCol.g, stCol.b, 0.55f), null, 1);

                // 방독면 3D 아이콘
                Texture2D maskIc = LoadAiIcon("icon_mask_oxygen");
                if (maskIc != null)
                {
                    GUI.DrawTexture(new Rect(tc.x + 6f, tc.y + 4f, 24f, 24f), maskIc, ScaleMode.ScaleToFit);
                }

                float cellStartX = tc.x + 36f;
                float trackW = barW - 84f;
                float[] segStarts = { 0f, 75f, 90f, 99.5f };
                float[] segEnds   = { 75f, 90f, 99.5f, 100f };
                float[] segRatios = { 0.54f, 0.20f, 0.16f, 0.10f };
                float curX = cellStartX;
                for (int i = 0; i < 4; i++)
                {
                    float cw = Mathf.Floor((trackW - 9f) * segRatios[i]);
                    Rect cell = new Rect(curX, tc.y + 11f, cw, 10f);
                    float seg = Mathf.Clamp01((manager.StenchPercent - segStarts[i]) / Mathf.Max(0.5f, segEnds[i] - segStarts[i]));
                    DrawGlossyBar(cell, seg, stCol, new Color(1f, 1f, 1f, 0.12f));
                    curX += cw + 3f;
                }

                GUI.color = stCol;
                string stLabel = manager.IsOutsideVentilating ? "환기" : $"{manager.StenchPercent:0}%";
                GUI.Label(new Rect(tc.xMax - 44f, tc.y + 6f, 38f, 20f), stLabel, _lightRight);
                GUI.color = Color.white;
                topCenterY = tc.yMax + 6f;
            }

            if (manager.SuspicionPercent > 0.5f)
            {
                Rect suspR = new Rect(barX + Mathf.Round((barW - 150f) * 0.5f), topCenterY, 150f, 24f);
                bool highSusp = manager.SuspicionPercent >= 50f;
                Color sCol = highSusp ? new Color(0.98f, 0.28f, 0.24f) : new Color(0.94f, 0.62f, 0.24f);
                DrawGlassPanel(suspR, new Color(0.22f, 0.05f, 0.07f, 0.90f), sCol, sCol, 1);
                GUI.color = highSusp ? new Color(1f, 0.60f, 0.56f) : new Color(1f, 0.86f, 0.58f);
                GUI.Label(suspR, $"발각 위험 {manager.SuspicionPercent:0}%", _nodeSubStyle);
                GUI.color = Color.white;
                topCenterY = suspR.yMax + 5f;
            }

            var threatCam = manager.ThreatCamera;
            if (threatCam != null)
            {
                Rect camR = new Rect(barX + Mathf.Round((barW - 190f) * 0.5f), topCenterY, 190f, 26f);
                bool alert = threatCam.IsAlertWindow;
                Color cCol = alert ? new Color(0.98f, 0.26f, 0.22f) : new Color(0.30f, 0.82f, 0.52f);
                DrawGlassPanel(camR, new Color(0.08f, 0.09f, 0.13f, 0.90f), cCol, null, 1);

                float trackW = camR.width - 78f;
                Rect track = new Rect(camR.x + 10f, camR.y + 10f, trackW, 6f);
                DrawRect(track, new Color(1f, 1f, 1f, 0.16f));
                float alertPart = Mathf.Clamp(threatCam.alertPortion, 0.2f, 0.95f);
                DrawRect(new Rect(track.x, track.y, track.width * alertPart, track.height), new Color(0.86f, 0.18f, 0.14f, 0.88f));
                float marker = track.x + track.width * threatCam.ScanPhase01;
                DrawRect(new Rect(marker - 1.5f, track.y - 3f, 3f, track.height + 6f), Color.white);

                GUI.color = alert ? new Color(1f, 0.58f, 0.52f) : new Color(0.58f, 1f, 0.74f);
                GUI.Label(new Rect(camR.x + trackW + 14f, camR.y + 4f, 60f, 18f), alert ? "● 감시중" : "○ 사각", _nodeSubStyle);
                GUI.color = Color.white;
            }

            // ===== 3. 우상단: 현금 + [Tab] 강화 펄스 + 의뢰 메모 + 주머니 장물 (Slime Rancher / Schedule I / Digging 패턴) =====
            float rightW = 236f;
            float rightX = w - sideX - rightW;
            int shownMoney = Mathf.RoundToInt(manager.DisplayMoney);
            Rect cashCard = new Rect(rightX, topY, rightW, 66f);
            DrawGlassPanel(cashCard, glassBg, new Color(0.96f, 0.82f, 0.34f, 0.45f), new Color(1f, 0.84f, 0.28f), 1);

            Texture2D cashIc = LoadAiIcon("icon_price_cash");
            if (cashIc != null)
            {
                GUI.DrawTexture(new Rect(cashCard.x + 12f, cashCard.y + 13f, 38f, 38f), cashIc, ScaleMode.ScaleToFit);
            }

            GUI.color = new Color(1f, 0.92f, 0.50f);
            GUI.Label(new Rect(cashCard.x + 56f, cashCard.y + 8f, rightW - 66f, 32f), FormatCash(shownMoney), _moneyBadgeStyle);
            if (manager.CollectingPendingValue > 0)
            {
                GUI.color = new Color(0.45f, 0.96f, 0.68f);
                GUI.Label(new Rect(cashCard.x + 56f, cashCard.y + 40f, rightW - 68f, 18f), $"+{FormatCash(manager.CollectingPendingValue)} 정산 대기", _lightSmall);
            }
            else
            {
                GUI.color = new Color(0.62f, 0.68f, 0.78f);
                GUI.Label(new Rect(cashCard.x + 56f, cashCard.y + 40f, rightW - 68f, 18f), manager.CurrentVehicleName, _lightSmall);
            }
            GUI.color = Color.white;

            float rightNextY = cashCard.yMax + 7f;
            int availUpgrades = manager.CountAffordableCashUpgrades();
            if (availUpgrades > 0)
            {
                float p = 0.50f + 0.50f * Mathf.Sin(Time.time * 5.0f);
                Rect tabChip = new Rect(rightX, rightNextY, rightW, 30f);
                Color goldBd = Color.Lerp(new Color(0.88f, 0.68f, 0.18f), new Color(1f, 0.96f, 0.52f), p);
                DrawRect(new Rect(tabChip.x - 1f, tabChip.y - 1f, tabChip.width + 2f, tabChip.height + 2f), new Color(1f, 0.84f, 0.24f, 0.14f + 0.14f * p));
                DrawGlassPanel(tabChip, Color.Lerp(new Color(0.16f, 0.13f, 0.05f, 0.92f), new Color(0.24f, 0.19f, 0.06f, 0.94f), p), goldBd, goldBd, 2);
                GUI.color = new Color(1f, 0.95f, 0.58f);
                GUI.Label(tabChip, $"★ [Tab] 강화 가능 (+{availUpgrades})", _lightCenter);
                GUI.color = Color.white;
                rightNextY += 36f;
            }

            // 의뢰 메모 [H] (기본 미니멀 칩)
            bool showMemo = controller != null && controller.ShowHelp;
            if (!showMemo)
            {
                Rect chip = new Rect(w - sideX - 92f, rightNextY, 92f, 25f);
                DrawGlassPanel(chip, glassBg, glassLine, null, 1);
                GUI.color = new Color(0.86f, 0.90f, 0.96f);
                GUI.Label(chip, "[H] 메모", _nodeSubStyle);
                GUI.color = Color.white;
                rightNextY += 30f;
            }
            else
            {
                Rect postItRect = new Rect(rightX - 10f, rightNextY, rightW + 10f, 76f);
                DrawGlassPanel(postItRect, glassBg, new Color(0.96f, 0.82f, 0.34f, 0.65f), new Color(1f, 0.84f, 0.30f), 1);
                GUI.color = new Color(1f, 0.90f, 0.45f);
                GUI.Label(new Rect(postItRect.x + 12f, postItRect.y + 6f, 150f, 18f), "의뢰 메모 [H]", _lightSmall);
                GUI.color = new Color(0.92f, 0.95f, 0.99f);
                GUI.Label(new Rect(postItRect.x + 12f, postItRect.y + 26f, postItRect.width - 22f, 22f), manager.CurrentClientHint, _lightSmall);
                string lostStatus = manager.FoundClientLostItem ? "● 반환 완료 (5성)"
                                  : manager.StoleDesignatedItem ? "! 분실물 슈킹됨"
                                  : "쓰레기 속 탐색 중";
                GUI.color = manager.FoundClientLostItem ? new Color(0.40f, 0.94f, 0.65f)
                          : manager.StoleDesignatedItem ? new Color(1f, 0.46f, 0.42f)
                          : new Color(0.70f, 0.76f, 0.86f);
                GUI.Label(new Rect(postItRect.x + 12f, postItRect.y + 48f, postItRect.width - 22f, 18f), lostStatus, _nodeSubStyle);
                GUI.color = Color.white;
                rightNextY += 82f;
            }

            // 주머니(미정산 장물)
            if (manager.HasPocketLoot)
            {
                Rect pR = new Rect(rightX, rightNextY, rightW, 50f);
                Color pBd = Color.Lerp(new Color(0.86f, 0.66f, 0.20f), new Color(1f, 0.92f, 0.44f), 0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f));
                DrawGlassPanel(pR, new Color(0.12f, 0.10f, 0.06f, 0.92f), pBd, pBd, manager.LootFlash01 > 0.01f ? 2 : 1);
                Texture2D trIc = LoadAiIcon("icon_treasure");
                if (trIc != null) GUI.DrawTexture(new Rect(pR.x + 10f, pR.y + 9f, 28f, 28f), trIc, ScaleMode.ScaleToFit);
                GUI.color = new Color(1f, 0.90f, 0.45f);
                GUI.Label(new Rect(pR.x + 42f, pR.y + 5f, 100f, 20f), $"주머니 {manager.PendingLootCount}개", _lightSmall);
                GUI.Label(new Rect(pR.x + 132f, pR.y + 5f, 94f, 20f), manager.LootMultiplierTag, _lightRight);
                GUI.color = new Color(0.72f, 0.96f, 0.78f);
                GUI.Label(new Rect(pR.x + 42f, pR.y + 23f, 184f, 18f), $"+{FormatCash(manager.PendingLootExpectedValue)} · 트럭 정산", _lightSmall);
                GUI.color = Color.white;
                DrawGlossyBar(new Rect(pR.x + 10f, pR.yMax - 6f, pR.width - 20f, 4f), manager.LootTierProgress01, new Color(1f, 0.82f, 0.30f), new Color(1f, 1f, 1f, 0.14f));
                rightNextY += 56f;
            }

            // ===== 4. 하단 중앙: 통합 3D 아이콘 액션 도크 + 다크 글래스 차량 컴퍼스 + 대형 배너 =====
            DrawBottomBinAndVehicleBar(w, h, botSafe);
            DrawVehicleCompass(w, h, botSafe);
            DrawBigEventBanner(w, h);

            // ===== 5. 7단계 대저택 전용 설비/장비 스트립 =====
            if (manager.IsMansionStage) DrawMansionStrip(w, h, sideX, rightNextY);

            // ===== 6. 장물 압수 배너 =====
            if (manager.ConfiscateFlash01 > 0.01f)
            {
                float a = manager.ConfiscateFlash01;
                Rect b = new Rect(w * 0.5f - 240f, h * 0.26f, 480f, 44f);
                DrawGlassPanel(b, new Color(0.30f, 0.05f, 0.05f, 0.92f * a), new Color(1f, 0.35f, 0.30f, a), new Color(1f, 0.32f, 0.28f, a), 2);
                GUI.color = new Color(1f, 0.56f, 0.50f, a);
                GUI.Label(b, manager.LastConfiscatedLootCount > 0
                    ? $"! 장물 {manager.LastConfiscatedLootCount}개 압수 · 청소 돈과 스킬은 그대로"
                    : "! 의심 100% · 잃은 장물 없음", _lightCenter);
                GUI.color = Color.white;
            }
        }

        /// <summary>[v4.0] 7단계: Z/X/N/V 설비 + 장착 장비를 우측 하단에 겹침 없이 표시.</summary>
        private void DrawMansionStrip(float w, float h, float sideX, float startY)
        {
            float pw = 236f;
            float px = w - sideX - pw;
            float py = startY;
            float rowH = 20f;
            Rect card = new Rect(px, py, pw, 12f + rowH * 4f + 10f + 18f + 14f);
            DrawGlassPanel(card, new Color(0.07f, 0.08f, 0.11f, 0.88f), new Color(0.86f, 0.70f, 0.30f, 0.75f), new Color(0.95f, 0.78f, 0.28f), 1);
            GUI.color = new Color(1f, 0.90f, 0.55f);
            GUI.Label(new Rect(card.x + 10, card.y + 3, pw - 16, 18), "저택 설비 [Z/X/N/V]", _lightSmall);
            GUI.color = Color.white;

            for (int i = 0; i < 4; i++)
            {
                var f = (MansionFacility)i;
                bool done = manager.IsFacilityDone(f);
                int cost = manager.MansionFacilityCost(f);
                bool afford = manager.Money >= cost;
                float y = card.y + 22f + i * rowH;
                GUI.color = done ? new Color(0.55f, 0.95f, 0.66f)
                          : afford ? new Color(1f, 0.92f, 0.58f) : new Color(0.62f, 0.64f, 0.70f);
                GUI.Label(new Rect(card.x + 10, y, 22, 18), GamePrototypeManager.MansionFacilityKeys[i], _nodeSubStyle);
                GUI.Label(new Rect(card.x + 34, y, 118, 18), GamePrototypeManager.MansionFacilityNames[i], _lightSmall);
                GUI.Label(new Rect(card.x + 152, y, pw - 160, 18), done ? "완료" : $"${cost / 1000000f:0.#}M", _lightRight);
                GUI.color = Color.white;
            }

            float my = card.y + 22f + 4f * rowH + 2f;
            GUI.color = new Color(0.92f, 0.96f, 1f);
            GUI.Label(new Rect(card.x + 10, my, pw - 16, 18), "훔친 장비", _nodeSubStyle);
            GUI.color = manager.HasTurboEngine ? new Color(0.55f, 1f, 0.86f) : new Color(0.55f, 0.58f, 0.64f);
            GUI.Label(new Rect(card.x + 10, my + 18, 96, 16), "터보 엔진", _lightSmall);
            GUI.color = manager.HasBlackCard ? new Color(0.55f, 1f, 0.86f) : new Color(0.55f, 0.58f, 0.64f);
            GUI.Label(new Rect(card.x + 88, my + 18, 82, 16), manager.HasBlackCard ? "블랙카드 [B]" : "블랙카드", _lightSmall);
            GUI.color = manager.HasAntiGravCore ? new Color(0.55f, 1f, 0.86f) : new Color(0.55f, 0.58f, 0.64f);
            GUI.Label(new Rect(card.x + 162, my + 18, 70, 16), "반중력", _lightSmall);
            GUI.color = Color.white;
        }

        /// <summary>
        /// [v4.0] 다크 글래스 차량 컴퍼스 — 수거통 70% 이상 시 부드럽게 표시.
        /// 3D 차량 아이콘 + 회전 방향 화살표 + 거리(m)로 톤앤매너 통일!
        /// </summary>
        private void DrawVehicleCompass(float w, float h, float botSafe)
        {
            if (manager.truckBedGoal == null || _cam == null) return;
            if (manager.Phase != GamePhase.Phase1_TrashRemoval && manager.Phase != GamePhase.Phase2_FloorMopping) return;
            Vector3 tp = manager.truckBedGoal.position;
            Vector3 d = tp - _cam.transform.position; d.y = 0f;
            float dist = d.magnitude;
            if (dist < 0.6f) return;
            Vector3 f = _cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) f = Vector3.forward;
            float ang = Vector3.SignedAngle(f.normalized, d.normalized, Vector3.up);

            bool full = manager.IsBinFull;
            float fill = manager.BinFill01;
            if (!full && fill < 0.70f) return;

            float cx = Mathf.Round(w * 0.5f);
            float cy = Mathf.Round(h - botSafe - 74f);
            Color accent = full ? Color.Lerp(new Color(0.98f, 0.36f, 0.22f), new Color(1f, 0.86f, 0.36f), 0.5f + 0.5f * Mathf.Sin(Time.time * 7f))
                               : new Color(0.32f, 0.90f, 0.58f);
            Rect chip = new Rect(cx - 72f, cy - 15f, 144f, 30f);
            DrawGlassPanel(chip, new Color(0.055f, 0.070f, 0.105f, 0.88f), accent, null, full ? 2 : 1);

            Texture2D vehIc = LoadAiIcon("icon_vehicle");
            if (vehIc != null)
            {
                GUI.DrawTexture(new Rect(chip.x + 8f, chip.y + 4f, 22f, 22f), vehIc, ScaleMode.ScaleToFit);
            }

            Matrix4x4 prev = GUI.matrix;
            Color prevCol = GUI.color;
            GUI.color = accent;
            GUIUtility.RotateAroundPivot(ang, new Vector2(chip.x + 44f, cy));
            GUI.Label(new Rect(chip.x + 30f, cy - 11f, 28f, 22f), "▶", _lightCenter);
            GUI.matrix = prev;
            GUI.color = prevCol;

            GUI.color = full ? new Color(1f, 0.90f, 0.54f) : new Color(0.90f, 0.95f, 1f);
            GUI.Label(new Rect(chip.x + 62f, cy - 11f, 74f, 22f), full ? $"정산 {dist:0}m" : $"차량 {dist:0}m", _lightSmall);
            GUI.color = Color.white;
        }

        private GUIStyle _bigBannerStyle;

        /// <summary>[v3.5] 필드 특수 아이템 등장/기폭 시 상단 중앙에 뜨는 큼지막한 고가독성 배너.</summary>
        private void DrawBigEventBanner(float w, float h)
        {
            if (manager == null || manager.BigBannerTimer <= 0f || string.IsNullOrEmpty(manager.BigBannerText)) return;
            if (_bigBannerStyle == null)
            {
                _bigBannerStyle = new GUIStyle(_lightCenter)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            float u = Mathf.Clamp01(manager.BigBannerTimer / Mathf.Max(0.2f, manager.BigBannerDuration));
            float alpha = u < 0.25f ? (u / 0.25f) : (u > 0.90f ? (1f - u) / 0.10f : 1f);
            float bw = Mathf.Clamp(w * 0.44f, 360f, 540f);
            float bh = 50f;
            float bx = Mathf.Round((w - bw) * 0.5f);
            float by = 78f;

            Color prev = GUI.color;
            Color bg = new Color(0.055f, 0.070f, 0.105f, 0.90f * alpha);
            Color bd = manager.BigBannerColor;
            bd.a = alpha;
            DrawGlassPanel(new Rect(bx, by, bw, bh), bg, bd, bd, 2);

            GUI.color = new Color(1f, 0.98f, 0.92f, alpha);
            GUI.Label(new Rect(bx + 12f, by, bw - 24f, bh), manager.BigBannerText, _bigBannerStyle);
            GUI.color = prev;
        }

        private void DrawBottomBinAndVehicleBar(float w, float h, float botSafe)
        {
            // ===== [v4.0] 하단 중앙 통합 3D 아이콘 액션 도크 (수거통 + [1][2] 장비 + [Q][G] 액티브 + 실시간 버프) =====
            bool hasQ = controller != null && manager.HasActiveMagnet;
            bool hasG = controller != null && manager.HasActiveCloneRush;
            bool showFoamBomb = controller != null && manager.IsMopSlot;

            float binW = 264f;
            float slotSz = 54f;
            float gap = 7f;
            int slotCount = 2 + (showFoamBomb ? 1 : 0) + (hasQ ? 1 : 0) + (hasG ? 1 : 0);
            float totalDockW = binW + gap + slotCount * slotSz + (slotCount - 1) * gap;
            float startX = Mathf.Round((w - totalDockW) * 0.5f);
            float by = Mathf.Round(h - botSafe - slotSz);

            Color glassBg = new Color(0.055f, 0.070f, 0.105f, 0.86f);
            bool inZone = controller != null && controller.SettlementZoneActive;
            bool full = manager.IsBinFull;
            float fullPulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f);
            Color binAccent = inZone ? new Color(1f, 0.84f, 0.28f)
                            : full ? Color.Lerp(new Color(0.96f, 0.28f, 0.22f), new Color(1f, 0.60f, 0.36f), fullPulse)
                            : new Color(0.30f, 0.78f, 0.98f);

            // 1) 수거통 메인 카드
            Rect binCard = new Rect(startX, by, binW, slotSz);
            if (inZone || full)
            {
                DrawRect(new Rect(binCard.x - 1f, binCard.y - 1f, binCard.width + 2f, binCard.height + 2f),
                    new Color(binAccent.r, binAccent.g, binAccent.b, 0.18f));
            }
            DrawGlassPanel(binCard, glassBg, (inZone || full) ? binAccent : new Color(1f, 1f, 1f, 0.16f), binAccent, (inZone || full) ? 2 : 1);

            Texture2D binIc = LoadAiIcon("icon_bin_cap");
            if (binIc != null)
            {
                GUI.DrawTexture(new Rect(binCard.x + 11f, binCard.y + 9f, 34f, 34f), binIc, ScaleMode.ScaleToFit);
            }

            GUI.color = full ? new Color(1f, 0.56f, 0.46f) : Color.white;
            GUI.Label(new Rect(binCard.x + 50f, binCard.y + 7f, 110f, 22f), $"{manager.CollectingCount} / {manager.BinCapacity}", _lightBold);

            if (manager.CollectingCount > 0)
            {
                GUI.color = inZone ? new Color(1f, 0.90f, 0.40f) : new Color(0.48f, 0.96f, 0.72f);
                string rightStr = inZone ? $"[RMB] {FormatCash(manager.CollectingPendingValue)}" : $"+{FormatCash(manager.CollectingPendingValue)}";
                GUI.Label(new Rect(binCard.x + 126f, binCard.y + 7f, binW - 136f, 22f), rightStr, _lightRight);
            }
            else if (inZone)
            {
                GUI.color = new Color(0.68f, 0.76f, 0.86f);
                GUI.Label(new Rect(binCard.x + 126f, binCard.y + 7f, binW - 136f, 22f), "정산 구역", _lightRight);
            }
            GUI.color = Color.white;

            Rect track = new Rect(binCard.x + 50f, binCard.y + 34f, binW - 62f, 10f);
            DrawGlossyBar(track, manager.BinFill01, binAccent, new Color(1f, 1f, 1f, 0.12f));

            // 2) [1] 그랩팩 & [2] 대걸레 3D 아이콘 슬롯
            float sx = binCard.xMax + gap;
            bool isMop = manager.IsMopSlot;
            string grabIcon = manager.HasBlackHole ? "icon_drone"
                            : manager.HasOrbGun ? "icon_clone_rush"
                            : manager.HasVacuum ? "icon_grab_magnet"
                            : manager.HasBroom ? "icon_grab_turbo"
                            : manager.HasTwoHand ? "icon_two_hand" : "icon_grab_speed";
            string grabShort = manager.HasBlackHole ? "드론팩"
                             : manager.HasOrbGun ? "복제팩"
                             : manager.HasVacuum ? "자석팩"
                             : manager.HasBroom ? "가속팩" : "그랩팩";
            DrawActionSlot(new Rect(sx, by, slotSz, slotSz), "1", grabShort, grabIcon, !isMop, true, manager.TurboBoostActive && !isMop, 0f, new Color(1f, 0.82f, 0.28f));
            sx += slotSz + gap;

            DrawActionSlot(new Rect(sx, by, slotSz, slotSz), "2", "스팀", "icon_mop_scrub", isMop, true, controller != null && controller.IsSteamSpraying, 0f, new Color(0.32f, 0.86f, 1f));
            sx += slotSz + gap;

            // [v4.1] [2] 스팀 모드일 때 RMB 세제 거품 폭탄 슬롯 표시!
            if (showFoamBomb)
            {
                bool fReady = controller.FoamBombCooldown <= 0f;
                float fCd01 = fReady ? 0f : Mathf.Clamp01(controller.FoamBombCooldown / Mathf.Max(0.1f, manager.FoamBombCooldownMax));
                string fSub = fReady ? "거품탄" : $"{controller.FoamBombCooldown:0.0}s";
                DrawActionSlot(new Rect(sx, by, slotSz, slotSz), "R", fSub, "icon_mop_scrub", false, fReady, false, fCd01, new Color(0.42f, 0.98f, 0.88f));
                sx += slotSz + gap;
            }

            // 3) [Q] 초전도 EMP / [G] 천수관음 폭주 3D 아이콘 슬롯
            if (hasQ)
            {
                bool active = controller.ActiveMagnetRemaining > 0f;
                bool ready = controller.ActiveMagnetCooldown <= 0f;
                float cd01 = ready ? 0f : Mathf.Clamp01(controller.ActiveMagnetCooldown / 18f);
                string qSub = active ? $"{controller.ActiveMagnetRemaining:0.0}s" : ready ? "EMP" : $"{controller.ActiveMagnetCooldown:0}s";
                DrawActionSlot(new Rect(sx, by, slotSz, slotSz), "Q", qSub, "icon_emp_shock", false, ready, active, cd01, new Color(0.84f, 0.44f, 1f));
                sx += slotSz + gap;
            }
            if (hasG)
            {
                bool active = controller.ActiveCloneRemaining > 0f;
                bool ready = controller.ActiveCloneCooldown <= 0f;
                float cd01 = ready ? 0f : Mathf.Clamp01(controller.ActiveCloneCooldown / 25f);
                string gSub = active ? $"{controller.ActiveCloneRemaining:0.0}s" : ready ? "폭주" : $"{controller.ActiveCloneCooldown:0}s";
                DrawActionSlot(new Rect(sx, by, slotSz, slotSz), "G", gSub, "icon_clone_rush", false, ready, active, cd01, new Color(1f, 0.86f, 0.26f));
            }

            // 4) 도크 좌측: 실시간 활성 버프 칩 (골드 피버 ×3 · 터보 부스트 · 연속 피버 · 감사 버프)
            float bxLeft = startX - gap;
            if (manager.GoldFeverTimer > 0f)
            {
                float gw = 98f;
                bxLeft -= gw;
                Rect gf = new Rect(bxLeft, by + 10f, gw, 34f);
                DrawGlassPanel(gf, new Color(0.22f, 0.16f, 0.04f, 0.92f), new Color(1f, 0.86f, 0.24f), new Color(1f, 0.86f, 0.24f), 2);
                Texture2D gIc = LoadAiIcon("icon_gold_bag");
                if (gIc != null) GUI.DrawTexture(new Rect(gf.x + 8f, gf.y + 5f, 22f, 22f), gIc, ScaleMode.ScaleToFit);
                GUI.color = new Color(1f, 0.94f, 0.44f);
                GUI.Label(new Rect(gf.x + 32f, gf.y + 7f, gw - 36f, 20f), $"×3 {manager.GoldFeverTimer:0.0}s", _lightBold);
                bxLeft -= gap;
            }
            if (manager.TurboBoostActive)
            {
                float tw = 96f;
                bxLeft -= tw;
                Rect tf = new Rect(bxLeft, by + 10f, tw, 34f);
                DrawGlassPanel(tf, new Color(0.24f, 0.10f, 0.04f, 0.92f), new Color(1f, 0.56f, 0.18f), new Color(1f, 0.56f, 0.18f), 2);
                Texture2D tIc = LoadAiIcon("icon_grab_turbo");
                if (tIc != null) GUI.DrawTexture(new Rect(tf.x + 8f, tf.y + 5f, 22f, 22f), tIc, ScaleMode.ScaleToFit);
                GUI.color = new Color(1f, 0.82f, 0.42f);
                GUI.Label(new Rect(tf.x + 32f, tf.y + 7f, tw - 36f, 20f), "TURBO!", _lightBold);
                bxLeft -= gap;
            }
            if (manager.HasFeverEngine && manager.ContinuousFever01 >= 0.12f)
            {
                float fw = 86f;
                bxLeft -= fw;
                Rect fr = new Rect(bxLeft, by + 10f, fw, 34f);
                Color fCol = manager.IsFeverHot ? new Color(1f, 0.42f, 0.20f) : new Color(1f, 0.72f, 0.24f);
                DrawGlassPanel(fr, glassBg, fCol, null, manager.IsFeverHot ? 2 : 1);
                Texture2D fIc = LoadAiIcon("icon_fever");
                if (fIc != null) GUI.DrawTexture(new Rect(fr.x + 6f, fr.y + 6f, 20f, 20f), fIc, ScaleMode.ScaleToFit);
                DrawGlossyBar(new Rect(fr.x + 30f, fr.y + 13f, fw - 38f, 8f), manager.ContinuousFever01, fCol, new Color(1f, 1f, 1f, 0.14f));
                bxLeft -= gap;
            }
            if (manager.StainComboCount >= 2 && manager.StainComboTimer > 0f)
            {
                float sw = 98f;
                bxLeft -= sw;
                Rect sc = new Rect(bxLeft, by + 10f, sw, 34f);
                DrawGlassPanel(sc, new Color(0.05f, 0.18f, 0.24f, 0.92f), new Color(0.36f, 0.92f, 1f), new Color(0.36f, 0.92f, 1f), 2);
                Texture2D sIc = LoadAiIcon("icon_mop_scrub");
                if (sIc != null) GUI.DrawTexture(new Rect(sc.x + 8f, sc.y + 5f, 22f, 22f), sIc, ScaleMode.ScaleToFit);
                GUI.color = new Color(0.62f, 0.98f, 1f);
                GUI.Label(new Rect(sc.x + 32f, sc.y + 7f, sw - 36f, 20f), $"광택 ×{manager.StainComboCount}", _lightBold);
                bxLeft -= gap;
            }
            if (manager.TrustBuffTimer > 0.2f)
            {
                float bw2 = 94f;
                bxLeft -= bw2;
                Rect br = new Rect(bxLeft, by + 10f, bw2, 34f);
                DrawGlassPanel(br, new Color(0.05f, 0.20f, 0.18f, 0.90f), new Color(0.32f, 0.96f, 0.78f), new Color(0.32f, 0.96f, 0.78f), 1);
                GUI.color = new Color(0.62f, 1f, 0.86f);
                GUI.Label(br, $"감사 {manager.TrustBuffTimer:0}s", _lightCenter);
            }
            GUI.color = Color.white;
        }

        private void DrawCrosshairAndPrompt(float w, float h)
        {
            if (controller == null) return;
            float cx = Mathf.Round(w * 0.5f), cy = Mathf.Round(h * 0.5f);

            if (GamePrototypeManager.UiCursorFree)
            {
                Rect uiR = new Rect(cx - 170, cy - 22, 340, 40);
                DrawPaperCard(uiR, new Color(0.24f, 0.52f, 0.80f), 2);
                GUI.color = new Color(0.10f, 0.24f, 0.44f);
                GUI.Label(uiR, "[ [ ] 하단 테스트 버튼 선택 ON", _lightCenter);
                GUI.color = Color.white;
                return;
            }

            if (Application.platform == RuntimePlatform.WebGLPlayer && Cursor.lockState != CursorLockMode.Locked)
            {
                Rect lockR = new Rect(cx - 130, cy - 20, 260, 40);
                DrawPaperCard(lockR, new Color(0.76f, 0.52f, 0.14f), 2);
                GUI.Label(lockR, "▶ 화면 클릭 · 1인칭 시작", _inkCenter);
                return;
            }

            bool hasTarget = controller.AimDoor != null || controller.AimTreasure != null || controller.AimCctv != null ||
                             controller.AimIsPile || controller.AimIsSwarmNear || controller.AimIsStain;
            Color dotCol = hasTarget ? new Color(0.24f, 0.58f, 0.36f) : new Color(0.20f, 0.17f, 0.13f, 0.92f);
            float outer = hasTarget ? 9f : 7f;
            DrawRect(new Rect(cx - outer * 0.5f, cy - outer * 0.5f, outer, outer), new Color(1f, 0.985f, 0.95f, 0.78f));
            float sz = hasTarget ? 5f : 3f;
            DrawRect(new Rect(cx - sz * 0.5f, cy - sz * 0.5f, sz, sz), dotCol);

            if (controller.AimIsPile)
            {
                float hp = Mathf.Clamp01(controller.AimPileHp01);
                _pileHpDisplay = Mathf.MoveTowards(_pileHpDisplay, hp, Time.deltaTime * 3.2f);
                if (hp > _pileHpDisplay) _pileHpDisplay = hp;
                _pileHpTrail = Mathf.Max(hp, Mathf.MoveTowards(_pileHpTrail, hp, Time.deltaTime * 0.85f));

                Rect pb = new Rect(cx - 44, cy + 14, 88, 9);
                DrawPaperCard(pb, new Color(0.55f, 0.47f, 0.34f), 1);
                Rect inner = new Rect(pb.x + 1, pb.y + 1, pb.width - 2, pb.height - 2);
                DrawRect(inner, new Color(0.24f, 0.20f, 0.16f, 0.55f));
                if (_pileHpTrail > 0.005f)
                    DrawRect(new Rect(inner.x, inner.y, inner.width * _pileHpTrail, inner.height), new Color(0.98f, 0.94f, 0.80f, 0.55f));
                Color hpC = hp > 0.6f ? new Color(0.36f, 0.74f, 0.42f) : hp > 0.3f ? new Color(0.94f, 0.72f, 0.20f) : new Color(0.90f, 0.32f, 0.22f);
                if (_pileHpDisplay > 0.005f)
                    DrawRect(new Rect(inner.x, inner.y, inner.width * _pileHpDisplay, inner.height), hpC);
            }
            else
            {
                _pileHpDisplay = 1f;
                _pileHpTrail = 1f;
            }

            if (!controller.AimIsPile && controller.AimProgress01 > 0.01f && controller.AimProgress01 < 0.999f)
            {
                Rect pb = new Rect(cx - 34, cy + 14, 68, 7);
                DrawPaperCard(pb, new Color(0.55f, 0.47f, 0.34f), 1);
                DrawRect(new Rect(pb.x + 1, pb.y + 1, (pb.width - 2) * controller.AimProgress01, pb.height - 2), new Color(0.92f, 0.74f, 0.18f));
            }

            // [v3.6] 화면 중앙 흰색 설명칸 제거 — 조준점과 게이지만 깔끔하게 유지!

            // [v2.5] 우클릭 홀드 = 주머니: 채워지는 홀드 링
            if (controller.AimTreasure != null && controller.TreasureHold01 > 0.01f)
            {
                float pw2 = 150f;
                Rect hr = new Rect(cx - pw2 * 0.5f, cy + 26f, pw2, 10f);
                DrawBorderedBox(hr, new Color(0.10f, 0.09f, 0.06f, 0.86f), new Color(1f, 0.86f, 0.32f), 1);
                DrawRect(new Rect(hr.x + 1, hr.y + 1, (hr.width - 2) * controller.TreasureHold01, hr.height - 2), new Color(1f, 0.80f, 0.24f));
            }

            if (controller.KioskActive)
            {
                float fy = cy + 32f;
                Rect fp = new Rect(cx - 225f, fy, 450f, 50f);
                DrawPaperCard(fp, controller.KioskColor, 2);

                GUI.color = Color.Lerp(controller.KioskColor, new Color(0.24f, 0.18f, 0.10f), 0.55f);
                GUI.Label(new Rect(fp.x + 10f, fp.y + 5f, fp.width - 20f, 22f), controller.KioskTitle, _lightBold);
                GUI.color = new Color(0.32f, 0.28f, 0.22f);
                GUI.Label(new Rect(fp.x + 10f, fp.y + 26f, fp.width - 20f, 20f), controller.KioskDetail, _lightSmall);
                GUI.color = Color.white;
            }
        }

        // ===== v1.9 [Tab] 강화 트리 · 완벽한 클리핑 + 고대비 슬레이트 + 정예 108노드 10계열 =====
        private const float TreeZoomMin = 0.28f;
        private const float TreeZoomMax = 1.45f;
        private const float TreeZoomDefault = 0.90f;
        private float _treeZoom = TreeZoomDefault;
        private Vector2 _treePan;
        private bool _treeDragging;
        private bool _treeDragged;
        private int _selectedBranch = -1;
        private bool _showAllLockedNodes = false;

        private static Color BranchColor(int branch)
        {
            if (branch < 0 || branch >= UpgradeTreeV18.Branches.Length)
                return new Color(0.96f, 0.80f, 0.36f);
            return UpgradeTreeV18.Branches[branch].color;
        }

        private struct TreeMeta
        {
            public string id, shortName, fullTitle, statDesc, unlockHint, parentId, desc;
            public Vector2 offset;
            public int maxLevel, branch;
            public bool isMilestone, isCore;
            public Color accent;
        }

        private List<TreeMeta> _treeMeta;
        private readonly List<TreeNodeDef> _treeNodesBuffer = new List<TreeNodeDef>(128);

        private void ResetTreeView()
        {
            _treeZoom = TreeZoomDefault;
            _treePan = Vector2.zero;
            _selectedBranch = -1;
        }

        private void FocusBranch(int branchIdx, Rect view)
        {
            if (_selectedBranch == branchIdx)
            {
                _selectedBranch = -1;
                _treePan = Vector2.zero;
                return;
            }
            _selectedBranch = branchIdx;
            if (branchIdx >= 0 && branchIdx < UpgradeTreeV18.Branches.Length)
            {
                float rad = UpgradeTreeV18.Branches[branchIdx].angle * Mathf.Deg2Rad;
                _treeZoom = 0.84f;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                bool wide = Mathf.Abs(dir.x) > 0.82f;
                _treePan = -dir * ((wide ? 540f : 350f) * _treeZoom);
                ClampTreePan(view);
            }
        }

        private static Dictionary<string, Texture2D> _pixelIcons;

        // [v2.3] 64x64 고해상도 부드러운 안티앨리어싱 벡터 아이콘 생성기 (도트 0%!)
        private static Texture2D MakeSmoothIcon(System.Func<float, float, float> sdf)
        {
            const int S = 64;
            Texture2D tex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] px = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                float ny = (y + 0.5f) / S * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + 0.5f) / S * 2f - 1f;
                    float d = sdf(nx, ny);
                    float a = Mathf.Clamp01(0.5f - d * 24f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static float SdCircle(float x, float y, float cx, float cy, float r)
            => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        private static float SdBox(float x, float y, float cx, float cy, float hx, float hy, float rad = 0.06f)
        {
            float dx = Mathf.Abs(x - cx) - hx + rad;
            float dy = Mathf.Abs(y - cy) - hy + rad;
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - rad;
        }

        private static float SdSeg(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay;
            float bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.0001f, bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static Dictionary<string, Texture2D> _aiIcons;

        private static Texture2D LoadAiIcon(string iconName)
        {
            if (_aiIcons == null) _aiIcons = new Dictionary<string, Texture2D>(32);
            if (_aiIcons.TryGetValue(iconName, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>("SkillIcons/" + iconName);
            if (tex != null)
            {
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
            }
            _aiIcons[iconName] = tex;
            return tex;
        }

        private static string ResolveAiIconName(string id, int branch)
        {
            // 1) 코어 28노드 1:1 매핑
            switch (id)
            {
                case "hold1": case "hold2": case "hold3": return "icon_grab_speed";
                case "rad1": case "rad2": return "icon_grab_range";
                case "broom": return "icon_grab_turbo";
                case "vacuum": return "icon_grab_magnet";
                case "fever": return "icon_fever";
                case "bin1": case "bin2": case "bin3": return "icon_bin_cap";
                case "price1": case "price2": case "combo": return "icon_price_cash";
                case "cart": case "damas": case "truck1t": return "icon_vehicle";
                case "speed1": case "speed2": return "icon_boot_speed";
                case "mask1": case "mask2": return "icon_mask_oxygen";
                case "mop": case "scrub": return "icon_mop_scrub";
                case "fist1": case "fist2": return "icon_armor_break";
                case "roomba": case "rspd1": case "rspd2": return "icon_roomba";
            }

            // 2) V18 확장 노드 effect 기반 1:1 매핑 (24종 3D 아이콘 전면 활용!)
            var vn = UpgradeTreeV18.Get(id);
            if (vn != null)
            {
                switch (vn.effect)
                {
                    case V18Effect.HoldSpeed: return "icon_grab_speed";
                    case V18Effect.Radius: case V18Effect.GrabCount: case V18Effect.ChainRadius: case V18Effect.ChainCount: return "icon_grab_range";
                    case V18Effect.CritChance: case V18Effect.ChainChance: return "icon_grab_turbo";
                    case V18Effect.TwoHand: return "icon_two_hand";
                    case V18Effect.OrbUnlock: case V18Effect.OrbPull: case V18Effect.OrbRadius: case V18Effect.OrbCharge:
                    case V18Effect.OrbSize: case V18Effect.OrbCash: case V18Effect.OrbBurst: case V18Effect.OrbFly:
                    case V18Effect.OrbAuto: case V18Effect.ActiveCloneRush: return "icon_clone_rush";
                    case V18Effect.GrabMagnet: case V18Effect.ActiveMagnet: case V18Effect.FieldVoidCapsule: return "icon_emp_shock";
                    case V18Effect.CompactCrush: return "icon_compact_cube";
                    case V18Effect.RicochetGrab: return "icon_ricochet";
                    case V18Effect.ArmorBreaker: case V18Effect.FistPower: case V18Effect.FistCritChance: case V18Effect.FistCritMult:
                    case V18Effect.BurstFever: case V18Effect.BurstCash: case V18Effect.ChainUnlock: case V18Effect.HeavyDamage: return "icon_armor_break";
                    case V18Effect.StaticArc: return "icon_static_arc";
                    case V18Effect.OverheatCombo: return "icon_overheat";
                    case V18Effect.BhUnlock: case V18Effect.BhRadius: case V18Effect.BhCount: case V18Effect.BhSpin:
                    case V18Effect.BhDuration: case V18Effect.BhPull: return "icon_drone";
                    case V18Effect.RoombaSpeed: case V18Effect.RoombaPickup: case V18Effect.RoombaDetect: case V18Effect.RoombaBattery: return "icon_roomba";
                    case V18Effect.BinCap: return "icon_bin_cap";
                    case V18Effect.Price: case V18Effect.ComboWindow: case V18Effect.SettleBonus: case V18Effect.SortBonus: case V18Effect.HeavyValue: return "icon_price_cash";
                    case V18Effect.VehicleBulk: case V18Effect.VehicleMult: case V18Effect.BulkThreshold: case V18Effect.BulkSettle:
                    case V18Effect.RemoteCooldown: case V18Effect.WhUnlock: case V18Effect.WhCash: case V18Effect.WhAuto: return "icon_vehicle";
                    case V18Effect.ScrubSpeed: case V18Effect.ScrubRange: case V18Effect.StainReward: case V18Effect.ScrubFever: return "icon_mop_scrub";
                    case V18Effect.MaskFilter: case V18Effect.StenchSlowResist: case V18Effect.BlurReduce:
                    case V18Effect.OxygenUnlock: case V18Effect.OxygenPower: case V18Effect.OxygenMove: case V18Effect.OxygenFeverHold: return "icon_mask_oxygen";
                    case V18Effect.MoveSpeed: return "icon_boot_speed";
                    case V18Effect.FieldButane: return "icon_butane_bomb";
                    case V18Effect.FieldGoldBag: return "icon_gold_bag";
                    case V18Effect.FeverGain: case V18Effect.FeverHold: case V18Effect.FeverMax: case V18Effect.FeverPrice: return "icon_fever";
                    case V18Effect.TrashCan: case V18Effect.TrashEwaste: case V18Effect.TrashBig: case V18Effect.TrashGold:
                    case V18Effect.TrashRatio: case V18Effect.TrashDurability: case V18Effect.RarityBonus: case V18Effect.HeavyJackpot:
                    case V18Effect.TrashDensity: case V18Effect.TrashCluster: case V18Effect.WaveBonus: case V18Effect.MegaDump: return "icon_treasure";
                }
            }

            return branch switch
            {
                0 => "icon_grab_speed",
                1 => "icon_armor_break",
                2 => "icon_bin_cap",
                3 => "icon_vehicle",
                4 => "icon_drone",
                5 => "icon_roomba",
                6 => "icon_fever",
                7 => "icon_mask_oxygen",
                8 => "icon_mop_scrub",
                _ => "icon_treasure"
            };
        }

        private static Texture2D GetNodeIcon(string id, int branch, out bool isFullColor3D)
        {
            string aiName = ResolveAiIconName(id, branch);
            var aiTex = LoadAiIcon(aiName);
            if (aiTex != null)
            {
                isFullColor3D = true;
                return aiTex;
            }
            isFullColor3D = false;

            if (_pixelIcons == null)
            {
                _pixelIcons = new Dictionary<string, Texture2D>
                {
                    ["hand"] = MakeSmoothIcon((x, y) => {
                        float palm = SdBox(x, y, 0f, -0.18f, 0.36f, 0.32f, 0.14f);
                        float f1 = SdSeg(x, y, -0.26f, 0.08f, -0.30f, 0.60f, 0.09f);
                        float f2 = SdSeg(x, y, -0.09f, 0.10f, -0.09f, 0.72f, 0.09f);
                        float f3 = SdSeg(x, y,  0.09f, 0.10f,  0.09f, 0.68f, 0.09f);
                        float f4 = SdSeg(x, y,  0.26f, 0.06f,  0.30f, 0.52f, 0.085f);
                        float th = SdSeg(x, y, -0.30f, -0.24f, -0.58f, 0.02f, 0.095f);
                        return Mathf.Min(palm, Mathf.Min(Mathf.Min(f1, f2), Mathf.Min(Mathf.Min(f3, f4), th)));
                    }),
                    ["speed"] = MakeSmoothIcon((x, y) => {
                        float s1 = SdSeg(x, y, 0.18f, 0.72f, -0.24f, 0.04f, 0.13f);
                        float s2 = SdSeg(x, y, -0.24f, 0.04f, 0.24f, 0.04f, 0.12f);
                        float s3 = SdSeg(x, y, 0.24f, 0.04f, -0.18f, -0.72f, 0.13f);
                        return Mathf.Min(s1, Mathf.Min(s2, s3));
                    }),
                    ["dollar"] = MakeSmoothIcon((x, y) => {
                        float bar = SdSeg(x, y, 0f, -0.74f, 0f, 0.74f, 0.07f);
                        float top = Mathf.Abs(SdCircle(x, y, 0f, 0.26f, 0.26f)) - 0.08f;
                        if (x > 0.08f && y < 0.26f) top = 1f;
                        float bot = Mathf.Abs(SdCircle(x, y, 0f, -0.26f, 0.26f)) - 0.08f;
                        if (x < -0.08f && y > -0.26f) bot = 1f;
                        return Mathf.Min(bar, Mathf.Min(top, bot));
                    })
                };
            }
            return _pixelIcons["hand"];
        }

        private void DrawOrthogonalBranch(Vector2 a, Vector2 b, Color col, float width, float nodeHalfSz)
        {
            Vector2 segStart = a;
            if (Mathf.Abs(a.x - b.x) < 2f || Mathf.Abs(a.y - b.y) < 2f)
            {
                DrawLine(a, b, col, width);
            }
            else
            {
                // 깔끔한 직각 L자 연결 가지
                Vector2 corner = Mathf.Abs(b.x - a.x) >= Mathf.Abs(b.y - a.y)
                    ? new Vector2(b.x, a.y)
                    : new Vector2(a.x, b.y);
                DrawLine(a, corner, col, width);
                DrawLine(corner, b, col, width);
                segStart = corner;
            }

            // [v3.6] 선행 → 후속 방향 화살촉 (노드 테두리 직전에 표시해 선행 조건 흐름을 한눈에 파악!)
            Vector2 delta = b - segStart;
            float len = delta.magnitude;
            if (len > nodeHalfSz + 8f && nodeHalfSz >= 14f)
            {
                Vector2 dir = delta / len;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float arrowSz = Mathf.Clamp(width * 2.1f + 2f, 4.5f, 8.5f);
                Vector2 tip = b - dir * (nodeHalfSz + 2.5f);
                // 3단 계단형 화살촉 (선명한 방향성!)
                for (int step = 0; step < 3; step++)
                {
                    float back = step * (arrowSz * 0.34f);
                    float halfW = (step + 1) * (arrowSz * 0.30f);
                    Vector2 p = tip - dir * back;
                    Vector2 p1 = p - perp * halfW;
                    Vector2 p2 = p + perp * halfW;
                    DrawLine(p1, p2, col, Mathf.Max(2f, arrowSz * 0.36f));
                }
            }
        }

        private void DrawUpgradeKioskTree(float w, float h, bool embeddedInHub)
        {
            if (!embeddedInHub) GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);

            float topPad = embeddedInHub ? 76f : 18f;
            float botPad = embeddedInHub ? 70f : 18f;
            float pw = Mathf.Min(w - 28f, 1240f);
            float ph = Mathf.Min(h - topPad - botPad, 740f);
            Rect panel = new Rect(Mathf.Round((w - pw) * 0.5f), Mathf.Round(topPad + (h - topPad - botPad - ph) * 0.5f), pw, ph);

            // [v3.6] 프리미엄 다크 메탈릭 3D 스킬 트리 패널
            DrawBorderedBox(panel, new Color(0.048f, 0.058f, 0.084f, 0.985f), new Color(0.38f, 0.54f, 0.78f, 0.35f), 2);

            // 상단 헤더: 좌측 '강화' + 상태 범례 + 우측 '$돈' + 닫기 'X'
            Rect hdr = new Rect(panel.x + 14, panel.y + 10, panel.width - 28, 38);
            GUI.color = new Color(0.95f, 0.97f, 1f);
            GUI.Label(new Rect(hdr.x + 4, hdr.y + 4, 120, 30), "강화 트리", _kioskHeaderStyle);

            // [v3.6] 한눈에 구분되는 4-상태 범례 (구매가능 vs 돈 부족 vs 완료 vs 선행방향)
            if (hdr.width >= 680f)
            {
                float lx = hdr.x + 132f;
                float ly = hdr.y + 11f;
                DrawRect(new Rect(lx, ly + 3f, 10, 10), new Color(1f, 0.84f, 0.24f));
                GUI.color = new Color(1f, 0.92f, 0.55f);
                GUI.Label(new Rect(lx + 14, ly - 1f, 70, 18), "구매가능", _lightSmall);

                lx += 82f;
                DrawRect(new Rect(lx, ly + 3f, 10, 10), new Color(0.32f, 0.36f, 0.44f));
                GUI.color = new Color(0.62f, 0.66f, 0.74f);
                GUI.Label(new Rect(lx + 14, ly - 1f, 70, 18), "돈 부족", _lightSmall);

                lx += 78f;
                DrawRect(new Rect(lx, ly + 3f, 10, 10), new Color(0.32f, 0.96f, 0.58f));
                GUI.color = new Color(0.50f, 1f, 0.72f);
                GUI.Label(new Rect(lx + 14, ly - 1f, 60, 18), "완료", _lightSmall);

                lx += 66f;
                GUI.color = new Color(0.68f, 0.78f, 0.92f);
                GUI.Label(new Rect(lx, ly - 1f, 170, 18), "▶ 화살표 = 선행→후속", _lightSmall);
            }

            float closeW = embeddedInHub ? 0f : 38f;
            Rect cashR = new Rect(hdr.xMax - closeW - 188f, hdr.y + 2, 180f, 34f);
            DrawBorderedBox(cashR, new Color(0.05f, 0.18f, 0.12f, 0.95f), new Color(0.96f, 0.84f, 0.36f, 0.75f), 1);
            GUI.color = new Color(1f, 0.92f, 0.50f);
            GUI.Label(new Rect(cashR.x + 10, cashR.y + 3, 160, 28), FormatCash(manager.Money), _moneyBadgeStyle);
            GUI.color = Color.white;

            if (!embeddedInHub)
            {
                Rect closeR = new Rect(hdr.xMax - 36f, hdr.y + 2, 34f, 34f);
                DrawBorderedBox(closeR, new Color(0.16f, 0.12f, 0.14f, 0.95f), new Color(1f, 1f, 1f, 0.25f), 1);
                GUI.color = new Color(0.95f, 0.95f, 0.98f);
                GUI.Label(closeR, "X", _lightCenter);
                GUI.color = Color.white;
                if (GUI.Button(closeR, GUIContent.none, GUIStyle.none)) manager.CloseUpgradeKiosk();
            }

            // 전체 뷰포트 캔버스
            Rect view = new Rect(panel.x + 12, hdr.yMax + 8f, panel.width - 24, panel.yMax - hdr.yMax - 20f);
            DrawBorderedBox(view, new Color(0.036f, 0.044f, 0.066f, 0.99f), new Color(1f, 1f, 1f, 0.10f), 1);

            Event e = Event.current;
            Vector2 mPos = e.mousePosition;
            bool mouseInView = view.Contains(mPos);
            Vector2 localMouse = mPos - view.position;
            Vector2 viewLocalCenter = new Vector2(view.width * 0.5f, view.height * 0.5f);
            float scale = _treeZoom;
            Vector2 localCenter = viewLocalCenter + _treePan;
            float nodeSz = Mathf.Round(58f * scale);

            var nodes = BuildTreeNodes();
            var idToIdx = new Dictionary<string, int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++) idToIdx[nodes[i].id] = i;

            bool[] visible = new bool[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.unlocked || n.level > 0 || string.IsNullOrEmpty(n.parentId)) visible[i] = true;
                else if (idToIdx.TryGetValue(n.parentId, out int pIdx) && (nodes[pIdx].unlocked || nodes[pIdx].level > 0)) visible[i] = true;
            }

            int hoveredIdx = -1;
            if (mouseInView)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!visible[i]) continue;
                    Rect r = NodeRectOf(nodes[i], localCenter, scale, nodeSz, nodeSz);
                    if (r.Contains(localMouse)) { hoveredIdx = i; break; }
                }
            }

            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.R || e.keyCode == KeyCode.Home)) { ResetTreeView(); e.Use(); }
            else if (e.type == EventType.ScrollWheel && mouseInView)
            {
                float old = _treeZoom;
                float next = Mathf.Clamp(old * (e.delta.y > 0f ? 0.88f : 1.12f), TreeZoomMin, TreeZoomMax);
                if (!Mathf.Approximately(next, old))
                {
                    Vector2 treePoint = (localMouse - viewLocalCenter - _treePan) / old;
                    _treePan = localMouse - viewLocalCenter - treePoint * next;
                    _treeZoom = next;
                    ClampTreePan(view);
                }
                e.Use();
            }
            else if (e.type == EventType.MouseDown && mouseInView && e.button == 0 && hoveredIdx >= 0)
            {
                var hv = nodes[hoveredIdx];
                if (hv.unlocked && hv.level < hv.maxLevel && manager.Money >= hv.cost) manager.BuyNode(hv.id);
                _treeDragged = false;
                _treeDragging = false;
                e.Use();
            }
            else if (e.type == EventType.MouseDown && mouseInView && (e.button == 1 || e.button == 2 || e.button == 0))
            {
                _treeDragging = true;
                _treeDragged = false;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _treeDragging)
            {
                _treePan += e.delta;
                if (e.delta.sqrMagnitude > 0.01f) _treeDragged = true;
                ClampTreePan(view);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _treeDragging)
            {
                _treeDragging = false;
                e.Use();
            }

            scale = _treeZoom;
            localCenter = viewLocalCenter + _treePan;
            nodeSz = Mathf.Round(58f * scale);
            float nodeHalf = nodeSz * 0.5f;
            float affordPulse = 0.50f + 0.50f * Mathf.Sin(Time.time * 5.0f);
            string hoveredId = hoveredIdx >= 0 ? nodes[hoveredIdx].id : null;
            string hoveredParentId = hoveredIdx >= 0 ? nodes[hoveredIdx].parentId : null;

            Rect viewLocalBounds = new Rect(0f, 0f, view.width, view.height);
            GUI.BeginGroup(view);

            // 미세한 격자 배경
            float gridStep = Mathf.Max(28f, 76f * scale);
            for (float gx = Mathf.Repeat(_treePan.x + view.width * 0.5f, gridStep); gx < view.width; gx += gridStep)
                DrawRect(new Rect(gx, 0f, 1f, view.height), new Color(1f, 1f, 1f, 0.035f));
            for (float gy = Mathf.Repeat(_treePan.y + view.height * 0.5f, gridStep); gy < view.height; gy += gridStep)
                DrawRect(new Rect(0f, gy, view.width, 1f), new Color(1f, 1f, 1f, 0.035f));

            // 1) 직각(L자) 연결 가지 + 선행→후속 방향 화살촉
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!visible[i]) continue;
                var n = nodes[i];
                Vector2 nPos = localCenter + n.offset * scale;
                Vector2 pPos = localCenter;
                if (!string.IsNullOrEmpty(n.parentId))
                {
                    if (!idToIdx.TryGetValue(n.parentId, out int pIdx) || !visible[pIdx]) continue;
                    pPos = localCenter + nodes[pIdx].offset * scale;
                }

                bool isLink = hoveredId != null && (n.id == hoveredId || n.parentId == hoveredId);
                Color lineCol = isLink ? new Color(1f, 0.90f, 0.34f, 1f)
                              : n.level > 0 ? new Color(0.32f, 0.92f, 0.58f, 0.85f)
                              : n.affordable ? new Color(1f, 0.84f, 0.28f, 0.78f)
                              : n.unlocked ? new Color(0.42f, 0.48f, 0.60f, 0.42f)
                              : new Color(0.24f, 0.28f, 0.36f, 0.26f);
                float lineW = isLink ? 3.5f : n.level > 0 ? 2.6f : n.affordable ? 2.3f : 1.6f;
                DrawOrthogonalBranch(pPos, nPos, lineCol, lineW, nodeHalf);
            }

            // 2) [v3.6] 3D 고퀄리티 스킬 아이콘 노드 (4-상태 명확 구분 + 모든 노드 하단 레벨 바 점등!)
            TreeNodeDef? hovered = null;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!visible[i]) continue;
                var n = nodes[i];
                Rect r = NodeRectOf(n, localCenter, scale, nodeSz, nodeSz);
                if (!viewLocalBounds.Overlaps(r)) continue;

                bool isLineage = hoveredId != null && (n.id == hoveredId || n.id == hoveredParentId || n.parentId == hoveredId);
                bool isMax = n.level >= n.maxLevel;
                bool canBuy = n.unlocked && !isMax && n.affordable;

                // 구매 가능 노드에만 은은한 황금빛 외곽 글로우! (돈 부족 시 글로우 0!)
                if (canBuy)
                {
                    float gPad = 3f;
                    DrawRect(new Rect(r.x - gPad, r.y - gPad, r.width + gPad * 2f, r.height + gPad * 2f),
                        new Color(1f, 0.82f, 0.22f, 0.18f + 0.18f * affordPulse));
                }

                Color bg = !n.unlocked ? new Color(0.055f, 0.062f, 0.085f, 0.96f)
                         : isMax ? new Color(0.055f, 0.18f, 0.12f, 0.98f)
                         : canBuy ? Color.Lerp(new Color(0.14f, 0.12f, 0.05f, 0.98f), new Color(0.24f, 0.19f, 0.07f, 0.98f), affordPulse)
                         : new Color(0.080f, 0.090f, 0.118f, 0.96f); // 해금됐지만 돈 부족 → 어두운 슬레이트

                Color bd = isLineage ? new Color(1f, 0.94f, 0.36f)
                         : !n.unlocked ? new Color(0.18f, 0.21f, 0.28f)
                         : isMax ? new Color(0.30f, 0.96f, 0.58f)
                         : canBuy ? Color.Lerp(new Color(0.95f, 0.78f, 0.22f), new Color(1f, 0.96f, 0.55f), affordPulse)
                         : new Color(0.28f, 0.32f, 0.40f); // 돈 부족 → 무채색 어두운 테두리 (절대 발광 X!)

                int borderW = (isLineage || canBuy) ? 3 : isMax ? 2 : n.isMilestone ? 2 : 1;
                DrawBorderedBox(r, bg, bd, borderW);

                // 3D 고퀄리티 아이콘 (구매가능/완료만 풀컬러, 돈 부족은 어둡게, 잠금은 진하게 어둡게!)
                Texture2D icon = GetNodeIcon(n.id, n.branch, out bool is3D);
                if (icon != null && nodeSz >= 18f)
                {
                    float pad = Mathf.Round(nodeSz * (is3D ? 0.11f : 0.18f));
                    float pipReserve = nodeSz >= 20f ? 6f : 0f;
                    Rect ir = new Rect(r.x + pad, r.y + pad - 1f, r.width - pad * 2f, r.height - pad * 2f - pipReserve);
                    if (is3D)
                    {
                        GUI.color = !n.unlocked ? new Color(0.26f, 0.28f, 0.34f, 0.55f)
                                  : isMax ? Color.white
                                  : canBuy ? Color.white
                                  : new Color(0.46f, 0.48f, 0.54f, 0.78f);
                    }
                    else
                    {
                        GUI.color = !n.unlocked ? new Color(0.32f, 0.36f, 0.44f, 0.60f)
                                  : isMax ? new Color(0.50f, 1f, 0.70f)
                                  : canBuy ? Color.Lerp(n.accent, Color.white, 0.45f)
                                  : new Color(0.45f, 0.48f, 0.54f, 0.78f);
                    }
                    GUI.DrawTexture(ir, icon, ScaleMode.ScaleToFit);
                    GUI.color = Color.white;
                }

                // [v3.6] 하단 레벨 인디케이터 — 1레벨 노드 포함 모든 노드에서 강화 시 확실히 점등!
                if (nodeSz >= 20f)
                {
                    float barH = Mathf.Max(3.5f, Mathf.Round(4.5f * scale));
                    float dy = r.yMax - barH - 3.5f;
                    if (n.maxLevel <= 1)
                    {
                        float barW = Mathf.Round(r.width * 0.58f);
                        float dx = r.x + (r.width - barW) * 0.5f;
                        Color dc = n.level >= 1 ? new Color(0.32f, 1f, 0.58f) : new Color(1f, 1f, 1f, 0.16f);
                        DrawRect(new Rect(dx, dy, barW, barH), dc);
                    }
                    else
                    {
                        int dots = Mathf.Min(n.maxLevel, 5);
                        float dotSz = Mathf.Max(4f, Mathf.Round(5.2f * scale));
                        float gap = 2.5f;
                        float totalW = dots * dotSz + (dots - 1) * gap;
                        float dx = r.x + (r.width - totalW) * 0.5f;
                        for (int d = 0; d < dots; d++)
                        {
                            Color dc = d < n.level ? new Color(0.35f, 1f, 0.60f) : new Color(1f, 1f, 1f, 0.18f);
                            DrawRect(new Rect(dx + d * (dotSz + gap), dy, dotSz, barH), dc);
                        }
                    }
                }

                if (hoveredIdx == i) hovered = n;
            }

            // 3) 중앙 시작 코어 슬롯
            float coreSz = Mathf.Round(62f * scale);
            Rect coreR = new Rect(localCenter.x - coreSz * 0.5f, localCenter.y - coreSz * 0.5f, coreSz, coreSz);
            if (viewLocalBounds.Overlaps(coreR))
            {
                DrawBorderedBox(coreR, new Color(0.16f, 0.13f, 0.06f), new Color(1f, 0.86f, 0.34f), 2);
                Texture2D cIcon = GetNodeIcon("price1", 2, out bool core3D);
                if (cIcon != null)
                {
                    float cp = Mathf.Round(coreSz * (core3D ? 0.12f : 0.20f));
                    GUI.color = core3D ? Color.white : new Color(1f, 0.90f, 0.42f);
                    GUI.DrawTexture(new Rect(coreR.x + cp, coreR.y + cp, coreR.width - cp * 2f, coreR.height - cp * 2f), cIcon, ScaleMode.ScaleToFit);
                    GUI.color = Color.white;
                }
            }

            GUI.EndGroup();

            // 4) [v2.2] 마우스 호버 시에만 노드 옆에 깔끔한 플로팅 툴팁 카드 표시 (레퍼런스 사진 4번 스타일!)
            if (hovered.HasValue)
            {
                var hv = hovered.Value;
                bool isMax = hv.level >= hv.maxLevel;
                float tw = 276f;
                float th = 114f;
                float tx = mPos.x + 22f;
                float ty = mPos.y - 20f;
                if (tx + tw > panel.xMax - 12f) tx = mPos.x - tw - 22f;
                if (ty + th > panel.yMax - 12f) ty = panel.yMax - th - 12f;
                if (ty < view.y + 8f) ty = view.y + 8f;

                Rect tip = new Rect(Mathf.Round(tx), Mathf.Round(ty), tw, th);
                DrawBorderedBox(tip, new Color(0.06f, 0.075f, 0.11f, 0.97f), hv.accent, 2);

                GUI.color = Color.white;
                GUI.Label(new Rect(tip.x + 12, tip.y + 8, tw - 68, 22), hv.fullTitle, _lightBold);
                GUI.color = isMax ? new Color(0.45f, 1f, 0.65f) : new Color(0.75f, 0.80f, 0.90f);
                GUI.Label(new Rect(tip.xMax - 56, tip.y + 8, 44, 22), $"{hv.level}/{hv.maxLevel}", _lightRight);

                string detail;
                if (hv.isCore) detail = CoreDesc(hv.id);
                else
                {
                    var vn = UpgradeTreeV18.Get(hv.id);
                    detail = vn != null ? vn.desc : "";
                }
                GUI.color = new Color(0.84f, 0.88f, 0.94f);
                GUI.Label(new Rect(tip.x + 12, tip.y + 34, tw - 24, 38), detail, _inkWrap);

                // 하단 가격/상태 스트립
                Rect foot = new Rect(tip.x + 10, tip.yMax - 32, tw - 20, 24);
                Color fBg = !hv.unlocked ? new Color(0.16f, 0.18f, 0.22f)
                          : isMax ? new Color(0.10f, 0.28f, 0.18f)
                          : hv.affordable ? new Color(0.28f, 0.22f, 0.07f)
                          : new Color(0.26f, 0.12f, 0.12f);
                DrawBorderedBox(foot, fBg, new Color(1f, 1f, 1f, 0.12f), 1);
                GUI.color = !hv.unlocked ? new Color(0.70f, 0.75f, 0.82f)
                          : isMax ? new Color(0.48f, 1f, 0.68f)
                          : hv.affordable ? new Color(1f, 0.92f, 0.45f)
                          : new Color(1f, 0.56f, 0.52f);
                string fTxt = !hv.unlocked ? hv.unlockHint
                            : isMax ? "MAX"
                            : FormatCash(hv.cost);
                GUI.Label(foot, fTxt, _lightCenter);
                GUI.color = Color.white;
            }
        }

        private static Rect NodeRectOf(TreeNodeDef n, Vector2 center, float scale, float nW, float nH)
        {
            return new Rect(
                Mathf.Round(center.x + n.offset.x * scale - nW * 0.5f),
                Mathf.Round(center.y + n.offset.y * scale - nH * 0.5f), nW, nH);
        }

        private void ClampTreePan(Rect view)
        {
            // 268노드 트리는 반경 1,300px까지 뻗으므로 줌 배율에 맞춰 이동 한계를 넓힌다.
            float extent = 1720f * _treeZoom;
            float mx = Mathf.Max(view.width * 0.8f, extent);
            float my = Mathf.Max(view.height * 0.8f, extent);
            _treePan = new Vector2(Mathf.Clamp(_treePan.x, -mx, mx), Mathf.Clamp(_treePan.y, -my, my));
        }

        private void EnsureTreeMeta()
        {
            if (_treeMeta != null) return;
            _treeMeta = new List<TreeMeta>(UpgradeTreeV18.TotalNodeCount);

            Color cTool = BranchColor(0), cVeh = BranchColor(2), cSurv = BranchColor(7), cAuto = BranchColor(5);
            Color cCore = new Color(0.95f, 0.80f, 0.36f);

            void Core(string id, string shortName, string fullTitle, string hint, string parentId, Vector2 offset, int maxLv, bool milestone, Color accent)
            {
                _treeMeta.Add(new TreeMeta
                {
                    id = id, shortName = shortName, fullTitle = fullTitle, statDesc = "", desc = "",
                    unlockHint = hint, parentId = parentId, offset = offset,
                    maxLevel = maxLv, branch = -1, isMilestone = milestone, isCore = true,
                    accent = milestone ? cCore : accent
                });
            }

            // ===== [v3.1] 코어 28노드 — 구장비(빗자루·청소기) 제거, 그랩팩 진화 모듈로 전면 개편! =====
            // 1) 왼쪽(-X): 그랩팩 진화·흡입·피버
            Core("hold1",  "그랩속도 I",  "그랩 속도 I",            "시작 노드", "", new Vector2(-76, 0), 3, false, cTool);
            Core("rad1",   "그랩반경 I",  "그랩 반경·사거리 I",     "선행: 그랩속도 I", "hold1", new Vector2(-152, 0), 3, false, cTool);
            Core("broom",  "가속 코어",   "★ 2단계: 가속 그랩팩",   "선행: 속도 I & 반경 I", "rad1", new Vector2(-228, 0), 1, true, cTool);
            Core("hold2",  "그랩속도 II", "그랩 속도 II",           "선행: 가속 코어", "broom", new Vector2(-304, 0), 4, false, cTool);
            Core("rad2",   "그랩반경 II", "그랩 반경·사거리 II",    "선행: 가속 코어", "broom", new Vector2(-228, -76), 4, false, cTool);
            Core("fever",  "피버 엔진",   "피버 엔진",              "선행: 그랩속도 II", "hold2", new Vector2(-304, 76), 3, false, cTool);
            Core("vacuum", "자석 코어",   "★ 3단계: 전자석 그랩팩", "선행: 속도 II & 반경 II", "hold2", new Vector2(-380, 0), 1, true, cTool);
            Core("hold3",  "그랩속도 III","그랩 속도 III",          "선행: 자석 코어", "vacuum", new Vector2(-380, -76), 3, false, cTool);

            // 2) 오른쪽(+X): 걸레질·얼룩·방독면·기동
            Core("speed1", "이동속도 I",  "운동화 I",         "시작 노드", "", new Vector2(76, 0), 3, false, cSurv);
            Core("speed2", "이동속도 II", "운동화 II",        "선행: 이동속도 I", "speed1", new Vector2(76, -76), 3, false, cSurv);
            Core("mask1",  "방독면 I",    "방독면 필터 I",    "선행: 이동속도 I", "speed1", new Vector2(152, 0), 3, false, cSurv);
            Core("mask2",  "방독면 II",   "방독면 필터 II",   "선행: 방독면 I", "mask1", new Vector2(152, -76), 4, false, cSurv);
            Core("mop",    "고압스팀",    "★ 고압 스팀 노즐", "선행: 방독면 I", "mask1", new Vector2(228, 0), 1, true, cSurv);
            Core("scrub",  "거품 세제",   "고압 거품 세제",   "선행: 고압 스팀 노즐", "mop", new Vector2(304, 0), 4, false, cSurv);

            // 3) 아래쪽(+Y): 쓰레기통 용량·정산 단가·차량
            Core("bin1",    "수거통 I",   "수거통 용량 I",    "시작 노드", "", new Vector2(0, 76), 3, false, cVeh);
            Core("price1",  "정산단가 I", "분리수거 단가 I",  "선행: 수거통 I", "bin1", new Vector2(-76, 76), 3, false, cVeh);
            Core("combo",   "정산콤보",   "연속 정산 콤보",   "선행: 정산단가 I", "price1", new Vector2(-76, 152), 3, false, cVeh);
            Core("cart",    "리어카",     "차량 1단계: 리어카","선행: 수거통 I", "bin1", new Vector2(0, 152), 1, true, cVeh);
            Core("bin2",    "수거통 II",  "수거통 용량 II",   "선행: 리어카", "cart", new Vector2(0, 228), 4, false, cVeh);
            Core("price2",  "정산단가 II","분리수거 단가 II", "선행: 리어카 & 단가 I", "cart", new Vector2(76, 152), 4, false, cVeh);
            Core("damas",   "다마스",     "차량 2단계: 다마스","선행: 수거통 II & 단가 II", "bin2", new Vector2(0, 304), 1, true, cVeh);
            Core("bin3",    "수거통 III", "수거통 용량 III",  "선행: 다마스", "damas", new Vector2(76, 304), 4, false, cVeh);
            Core("truck1t", "1톤트럭",    "차량 3단계: 1톤 트럭","선행: 다마스 & 수거통 III", "damas", new Vector2(0, 380), 1, true, cVeh);

            // 4) 위쪽(-Y): 로봇청소기·주먹 파괴
            Core("fist1",  "주먹 힘 I",   "봉투 파괴력 I",    "시작 노드", "", new Vector2(0, -76), 3, false, cAuto);
            Core("fist2",  "주먹 힘 II",  "봉투 파괴력 II",   "선행: 주먹 힘 I", "fist1", new Vector2(-76, -76), 3, false, cAuto);
            Core("roomba", "로봇청소",    "로봇청소기 (최대 3대)","선행: 주먹 힘 I", "fist1", new Vector2(0, -152), 3, true, cAuto);
            Core("rspd1",  "로봇속도 I",  "로봇 가속 I",      "선행: 로봇청소기", "roomba", new Vector2(0, -228), 3, false, cAuto);
            Core("rspd2",  "로봇속도 II", "로봇 가속 II",     "선행: 로봇 2대 & 속도 I", "rspd1", new Vector2(0, -304), 3, false, cAuto);

            // ===== v1.9 정예 마이크로 노드 80개 =====
            foreach (var v in UpgradeTreeV18.Nodes)
            {
                _treeMeta.Add(new TreeMeta
                {
                    id = v.id,
                    shortName = v.name,
                    fullTitle = v.title,
                    statDesc = "",
                    desc = v.desc,
                    unlockHint = string.IsNullOrEmpty(v.prereq) ? "선행 없음"
                        : $"선행: {NodeDisplayName(v.prereq)} Lv.{v.prereqLevel}",
                    parentId = v.prereq,
                    offset = v.pos,
                    maxLevel = v.maxLevel,
                    branch = v.branch,
                    isMilestone = v.milestone,
                    isCore = false,
                    accent = BranchColor(v.branch)
                });
            }
        }

        private string CoreDesc(string id)
        {
            switch (id)
            {
                case "hold1": case "hold2": case "hold3":
                    int curPct = Mathf.RoundToInt(100f / Mathf.Max(0.05f, manager.EffectiveHoldDuration));
                    return $"현재 그랩 속도 {curPct}% (레벨업 시 속도 % 가속)";
                case "rad1": case "rad2": return $"현재 반경 {manager.SweepRadius:0.00}m · 줍기 사거리 {manager.PickupReach:0.00}m · 동시 {manager.AutoGrabPerTick}개";
                case "broom": return "★ 5콤보마다 3초 터보 부스트(+35% 가속 · 화염 이펙트)! 그랩 속도 +16% · 반경 확장";
                case "vacuum": return "★ 줍기마다 주변 1.35m 쓰레기 2개 추가 클럼프 흡입! 그랩 속도 +28% · 수거통 ×2";
                case "fever": return $"Lv.{manager.LvFever}/3 · 범위·속도·수익 증폭";
                case "bin1": case "bin2": case "bin3": return $"현재 최대 {manager.BinCapacity:N0}개 휴대";
                case "price1": case "price2": return $"쓰레기 수익 배율 ×{manager.EffectiveTrashPriceMult:0.00}";
                case "combo": return $"연속 정산 +20%/스택 · 유지 {manager.MaxComboWindow:0.0}초";
                case "cart": return "정산 ×1.20 · 차량 정산 반경 4.2m 확장 (수동 [RMB])";
                case "damas": return "정산 ×1.45 · 정산 반경 6.2m + 마당 진입 시 자동 흡입 정산 해금!";
                case "truck1t": return $"정산 ×1.80 · 정산 반경 9.0m + 방 안 {manager.RemoteSettleFill01 * 100f:0}% 원격 자동수거 해금!";
                case "speed1": case "speed2": return $"이동속도 +{manager.TotalSpeedLv * 3}%";
                case "mask1": case "mask2": return $"악취 상승 -{Mathf.Min(56, manager.TotalMaskLv * 8)}% · 산소 {(manager.HasOxygenBoost ? (manager.OxygenBoostMult - 1f) * 100f : 0f):0}%";
                case "mop": return "★ [2] 고압 스팀 출력 ×2.4 · 분사/거품탄 반경 대폭 확장 · 쿨타임 단축";
                case "scrub": return $"현재 스팀 세척 배율 ×{manager.ScrubSpeedMult:0.00} · 분사 반경 {manager.SteamSprayRadius:0.0}m";
                case "fist1": case "fist2": return $"봉투 타격 {manager.FistDamage:0.0} · 치명 {manager.FistCritChance * 100f:0}%";
                case "roomba": return manager.RoombaCount == 0 ? "구매 시 방 안 자동 수거 로봇 배치!" : $"현재 {manager.RoombaCount}대 · {manager.RoombaEatInterval:0.00}초/개";
                case "rspd1": case "rspd2": return $"로봇 주기 {manager.RoombaEatInterval:0.00}초 · 이동 {manager.RoombaMoveSpeed:0.0}";
                default: return "";
            }
        }

        private List<TreeNodeDef> BuildTreeNodes()
        {
            EnsureTreeMeta();
            _treeNodesBuffer.Clear();
            for (int i = 0; i < _treeMeta.Count; i++)
            {
                var m = _treeMeta[i];
                bool unlocked = manager.IsNodeUnlocked(m.id);
                int lv = manager.GetNodeLevel(m.id);
                int maxLv = manager.GetNodeMaxLevel(m.id);
                int cost = manager.GetNodeCost(m.id);
                bool afford = unlocked && lv < maxLv && manager.Money >= cost;
                _treeNodesBuffer.Add(new TreeNodeDef
                {
                    id = m.id,
                    shortName = m.shortName,
                    fullTitle = m.fullTitle,
                    statDesc = "",
                    desc = m.desc,
                    isCore = m.isCore,
                    unlockHint = m.unlockHint,
                    parentId = m.parentId,
                    offset = m.offset,
                    level = lv,
                    maxLevel = maxLv,
                    cost = cost,
                    branch = m.branch,
                    unlocked = unlocked,
                    affordable = afford,
                    isMilestone = m.isMilestone,
                    accent = m.accent
                });
            }
            return _treeNodesBuffer;
        }

        private static string NodeDisplayName(string id)
        {
            var n = UpgradeTreeV18.Get(id);
            if (n != null) return n.name;
            switch (id)
            {
                case "hold1": return "그랩속도 I"; case "rad1": return "그랩반경 I";
                case "broom": return "가속 코어"; case "hold2": return "그랩속도 II";
                case "rad2": return "그랩반경 II"; case "vacuum": return "자석 코어";
                case "hold3": return "그랩속도 III"; case "fever": return "피버 엔진";
                case "bin1": return "수거통 I"; case "price1": return "정산단가 I";
                case "cart": return "리어카"; case "bin2": return "수거통 II";
                case "price2": return "정산단가 II"; case "damas": return "다마스";
                case "bin3": return "수거통 III"; case "combo": return "정산콤보";
                case "truck1t": return "1톤트럭";
                case "speed1": return "이동속도 I"; case "mask1": return "방독면 I";
                case "mop": return "대걸레"; case "speed2": return "이동속도 II";
                case "mask2": return "방독면 II"; case "scrub": return "강력 세제";
                case "fist1": return "주먹 힘 I"; case "roomba": return "로봇청소기";
                case "rspd1": return "로봇속도 I"; case "fist2": return "주먹 힘 II";
                case "rspd2": return "로봇속도 II";
                default: return id;
            }
        }

        // ===== 클리어 후 정산 허브 ([다시 시작] [다음 단계 ▶] [$ 강화 트리]) =====
        private void DrawPostRoundHub(float w, float h)
        {
            GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);

            float topY = Mathf.Round(Mathf.Max(22f, h * 0.032f));
            Rect hdr = new Rect(Mathf.Round(w * 0.5f - 290), topY, 580, 42);
            DrawReceiptBox(hdr);
            GUI.Label(new Rect(hdr.x + 16, hdr.y + 9, 130, 24), $"STAGE {manager.CurrentStage}", _inkBold);
            GUI.color = new Color(0.06f, 0.46f, 0.20f);
            GUI.Label(new Rect(hdr.x + 150, hdr.y + 9, 160, 24), $"현금 ${manager.Money:N0}", _lightBold);
            GUI.color = new Color(0.45f, 0.34f, 0.14f);
            GUI.Label(new Rect(hdr.x + 310, hdr.y + 9, 180, 24), $"{manager.CurrentVehicleName}", _inkRight);
            GUI.color = Color.white;

            if (_postTab != PostRoundTab.Receipt)
            {
                if (GUI.Button(new Rect(hdr.xMax - 76, hdr.y + 7, 68, 28), "영수증", _btnStyle))
                    _postTab = PostRoundTab.Receipt;
            }

            if (_postTab == PostRoundTab.Receipt) DrawReceiptSummaryCard(w, h);
            else DrawUpgradeKioskTree(w, h, true);

            int btnCount = 4;
            float barW = Mathf.Min(780f, w - 40f);
            float btnGap = 10f;
            float btnW = Mathf.Floor((barW - btnGap * (btnCount - 1)) / btnCount);
            float startX = Mathf.Round((w - (btnW * btnCount + btnGap * (btnCount - 1))) * 0.5f);
            float btnY = Mathf.Round(h - 60f);

            int bi = 0;
            DrawHubButton(new Rect(startX + (btnW + btnGap) * bi++, btnY, btnW, 44), "다시 시작", false, new Color(0.28f, 0.32f, 0.38f), () => manager.ReplayRoomKeepUpgrades());
            DrawHubButton(new Rect(startX + (btnW + btnGap) * bi++, btnY, btnW, 44), "★ 7종 스테이지 맵", false, new Color(0.22f, 0.48f, 0.80f), () => manager.OpenStageMindMap());
            string nextLabel = manager.CurrentStage < CampaignProgressStore.TotalStages
                ? $"ST.{manager.CurrentStage + 1} {CampaignProgressStore.GetInfo(manager.CurrentStage + 1).shortName} ▶"
                : "★ 전체 캠페인 완료!";
            DrawHubButton(new Rect(startX + (btnW + btnGap) * bi++, btnY, btnW, 44), nextLabel, false, new Color(0.16f, 0.56f, 0.30f), () =>
            {
                if (manager.CurrentStage < CampaignProgressStore.TotalStages) manager.StartNextStage();
                else manager.OpenStageMindMap();
            });
            DrawHubButton(new Rect(startX + (btnW + btnGap) * bi++, btnY, btnW, 44), "$ 강화 트리", _postTab == PostRoundTab.CashUpgrades, new Color(0.78f, 0.54f, 0.10f), () => _postTab = PostRoundTab.CashUpgrades);
        }

        // ===== v1.5 Play 시작 즉시 노출 · 7종 캠페인 스테이지 마인드맵 (순차 해금 + 색상 구별 + 썸네일 슬롯) =====
        private void DrawStageMindMap(float w, float h)
        {
            GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);

            float pw = Mathf.Min(w - 28f, 1180f);
            float ph = Mathf.Min(h - 28f, 690f);
            Rect panel = new Rect(Mathf.Round((w - pw) * 0.5f), Mathf.Round((h - ph) * 0.5f), pw, ph);

            // 외곽 카드
            DrawBorderedBox(panel, new Color(0.095f, 0.088f, 0.076f, 0.978f), new Color(0.961f, 0.620f, 0.043f), 3);

            // 상단 헤더 바
            Rect hdr = new Rect(panel.x + 14, panel.y + 12, panel.width - 28, 54);
            DrawReceiptBox(hdr);
            GUI.color = new Color(0.56f, 0.36f, 0.03f);
            GUI.Label(new Rect(hdr.x + 14, hdr.y + 6, 460, 26), "★ TrashCleaner3D · 7단계 캠페인 스테이지 마인드맵", _kioskHeaderStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(hdr.x + 14, hdr.y + 30, 520, 18),
                $"앞 스테이지를 클리어하면 다음 스테이지가 해금됩니다 · 진행률 {CampaignProgressStore.ClearedStageCount}/{CampaignProgressStore.TotalStages}", _inkSmall);

            // 우측 보유 현금 배지
            Rect cash = new Rect(hdr.xMax - 196, hdr.y + 9, 184, 36);
            DrawBorderedBox(cash, new Color(0.043f, 0.243f, 0.149f), new Color(0.98f, 0.845f, 0.35f), 2);
            GUI.Label(new Rect(cash.x + 10, cash.y + 4, 164, 28), $"${manager.Money:N0}", _moneyBadgeStyle);

            // 상태 색상 범례 + 테스트 토글 바
            Color colLocked    = new Color(0.392f, 0.455f, 0.545f); // #64748B
            Color colAvailable = new Color(0.961f, 0.620f, 0.043f); // #F59E0B
            Color colCleared   = new Color(0.063f, 0.725f, 0.506f); // #10B981

            float legY = hdr.yMax + 8f;
            DrawLegendChip(new Rect(panel.x + 16, legY, 152, 24), colLocked,    "■ 잠김 (미클리어)");
            DrawLegendChip(new Rect(panel.x + 176, legY, 164, 24), colAvailable, "▶ 도전 가능 (클릭)");
            DrawLegendChip(new Rect(panel.x + 348, legY, 174, 24), colCleared,   "● 클리어 (재방문 가능)");

            // 테스트용 전체 잠금해제 토글 & 진행 초기화 버튼
            Rect resetR = new Rect(panel.xMax - 118, legY, 102, 24);
            DrawBorderedBox(resetR, new Color(0.24f, 0.16f, 0.16f), new Color(0.75f, 0.35f, 0.35f), 1);
            GUI.color = new Color(1f, 0.80f, 0.80f);
            GUI.Label(resetR, "진행 초기화", _nodeSubStyle);
            GUI.color = Color.white;
            if (GUI.Button(resetR, GUIContent.none, GUIStyle.none))
            {
                CampaignProgressStore.ResetCampaignProgress();
                manager.ShowToast("캠페인 진행을 초기화했습니다 (Stage 1부터 시작)");
            }

            Rect unlockR = new Rect(resetR.x - 172, legY, 164, 24);
            bool devAll = CampaignProgressStore.DevUnlockAll;
            DrawBorderedBox(unlockR, devAll ? new Color(0.18f, 0.34f, 0.22f) : new Color(0.20f, 0.20f, 0.22f),
                devAll ? colCleared : new Color(0.55f, 0.55f, 0.60f), 1);
            GUI.color = devAll ? new Color(0.65f, 1f, 0.75f) : new Color(0.84f, 0.84f, 0.88f);
            GUI.Label(unlockR, devAll ? "테스트 전체해금: ON" : "테스트 전체해금: OFF", _nodeSubStyle);
            GUI.color = Color.white;
            if (GUI.Button(unlockR, GUIContent.none, GUIStyle.none))
            {
                CampaignProgressStore.DevUnlockAll = !CampaignProgressStore.DevUnlockAll;
                manager.ShowToast(CampaignProgressStore.DevUnlockAll ? "테스트 모드: Stage 1~7 전체 해금 ON" : "정상 순차 해금 모드로 복귀");
            }

            // 7개 노드 좌표 배치 (상단 4개: ST.1~4, 하단 3개: ST.5~7 — 연결 로드맵!)
            float mapTop = legY + 34f;
            float infoH = 62f;
            float mapBottom = panel.yMax - infoH - 18f;
            float mapH = Mathf.Max(280f, mapBottom - mapTop);
            float mapW = panel.width - 36f;

            float gapX = Mathf.Round(Mathf.Clamp(mapW * 0.025f, 14f, 30f));
            float cardW = Mathf.Round(Mathf.Min(256f, (mapW - gapX * 3f) / 4f));
            float gapY = Mathf.Round(Mathf.Clamp(mapH * 0.11f, 22f, 44f));
            float cardH = Mathf.Round(Mathf.Min(182f, (mapH - gapY) * 0.5f));

            float row1TotalW = cardW * 4f + gapX * 3f;
            float row1StartX = Mathf.Round(panel.x + (panel.width - row1TotalW) * 0.5f);
            float row1Y = Mathf.Round(mapTop + (mapH - (cardH * 2f + gapY)) * 0.5f);

            float row2TotalW = cardW * 3f + gapX * 2f;
            float row2StartX = Mathf.Round(panel.x + (panel.width - row2TotalW) * 0.5f);
            float row2Y = Mathf.Round(row1Y + cardH + gapY);

            Rect[] rects = new Rect[7];
            for (int i = 0; i < 4; i++)
                rects[i] = new Rect(row1StartX + i * (cardW + gapX), row1Y, cardW, cardH);
            for (int i = 0; i < 3; i++)
                rects[4 + i] = new Rect(row2StartX + i * (cardW + gapX), row2Y, cardW, cardH);

            // 로드맵 연결선 (ST.1→2→3→4 ──┐ └── ST.5→6→7)
            for (int i = 0; i < 6; i++)
            {
                bool nextUnlocked = CampaignProgressStore.IsStageUnlocked(i + 2);
                bool curCleared = CampaignProgressStore.IsStageCleared(i + 1);
                Color lineCol = curCleared ? colCleared : nextUnlocked ? colAvailable : new Color(0.39f, 0.45f, 0.55f, 0.45f);
                float lw = curCleared || nextUnlocked ? 4f : 2.5f;

                if (i == 3)
                {
                    // ST.4 하단 중앙 → 중간 꺾임선 → ST.5 상단 중앙
                    Vector2 a = new Vector2(rects[3].center.x, rects[3].yMax);
                    Vector2 b = new Vector2(rects[4].center.x, rects[4].y);
                    float midY = (a.y + b.y) * 0.5f;
                    DrawLine(a, new Vector2(a.x, midY), lineCol, lw);
                    DrawLine(new Vector2(a.x, midY), new Vector2(b.x, midY), lineCol, lw);
                    DrawLine(new Vector2(b.x, midY), b, lineCol, lw);
                }
                else
                {
                    Vector2 a = new Vector2(rects[i].xMax, rects[i].center.y);
                    Vector2 b = new Vector2(rects[i + 1].x, rects[i + 1].center.y);
                    DrawLine(a, b, lineCol, lw);
                }
            }

            // 7개 스테이지 카드 렌더
            int hoveredStage = -1;
            Vector2 mPos = Event.current.mousePosition;
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 4.5f);

            for (int i = 0; i < 7; i++)
            {
                int stageNum = i + 1;
                var info = CampaignProgressStore.Stages[i];
                var state = CampaignProgressStore.GetStageState(stageNum);
                Rect r = rects[i];
                bool isHover = r.Contains(mPos);
                if (isHover) hoveredStage = stageNum;

                Color accent = state == StageUnlockState.Cleared ? colCleared
                             : state == StageUnlockState.Available ? colAvailable
                             : colLocked;

                Color cardBg = state == StageUnlockState.Locked
                    ? new Color(0.16f, 0.18f, 0.21f, 0.96f)
                    : state == StageUnlockState.Cleared
                        ? new Color(0.11f, 0.21f, 0.17f, 0.98f)
                        : new Color(0.22f, 0.17f, 0.09f, 0.98f);

                // 진행 가능 노드는 은은한 글로우 외곽
                if (state == StageUnlockState.Available)
                {
                    DrawRect(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(colAvailable.r, colAvailable.g, colAvailable.b, 0.28f * pulse));
                }
                else if (isHover && state != StageUnlockState.Locked)
                {
                    DrawRect(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(accent.r, accent.g, accent.b, 0.30f));
                }

                DrawBorderedBox(r, cardBg, accent, state == StageUnlockState.Available ? 3 : 2);

                // 상단 썸네일 영역 (커스텀 PNG 썸네일이 있으면 표시, 없으면 방 분위기 컬러 헤더!)
                float thumbH = Mathf.Round(r.height * 0.38f);
                Rect thumbR = new Rect(r.x + 3, r.y + 3, r.width - 6, thumbH);
                Texture2D thumbTex = (_stageThumbs != null && i < _stageThumbs.Length) ? _stageThumbs[i] : null;
                if (thumbTex != null)
                {
                    Color prev = GUI.color;
                    GUI.color = state == StageUnlockState.Locked ? new Color(0.45f, 0.48f, 0.54f, 0.85f) : Color.white;
                    GUI.DrawTexture(thumbR, thumbTex, ScaleMode.ScaleAndCrop);
                    GUI.color = prev;
                }
                else
                {
                    Color bannerCol = state == StageUnlockState.Locked
                        ? new Color(0.24f, 0.27f, 0.32f)
                        : Color.Lerp(info.themeColor, new Color(0.16f, 0.14f, 0.12f), 0.32f);
                    DrawRect(thumbR, bannerCol);
                    DrawRect(new Rect(thumbR.x, thumbR.yMax - 3, thumbR.width, 3), accent);
                }

                // 썸네일 위 좌상단 STAGE 배지 + 우상단 상태 배지
                Rect stBadge = new Rect(thumbR.x + 6, thumbR.y + 5, 68, 20);
                DrawBorderedBox(stBadge, new Color(0.10f, 0.10f, 0.12f, 0.88f), accent, 1);
                GUI.color = Color.white;
                GUI.Label(stBadge, $"STAGE {stageNum}", _nodeSubStyle);

                string statusTag = state == StageUnlockState.Cleared ? $"● {new string('★', Mathf.Max(1, CampaignProgressStore.GetStageStars(stageNum)))}"
                                 : state == StageUnlockState.Available ? "▶ 도전 가능"
                                 : "■ 잠김";
                Rect statBadge = new Rect(thumbR.xMax - 86, thumbR.y + 5, 80, 20);
                DrawBorderedBox(statBadge, accent, new Color(0.10f, 0.10f, 0.10f, 0.6f), 1);
                GUI.color = ReadableOn(accent);
                GUI.Label(statBadge, statusTag, _nodeSubStyle);
                GUI.color = Color.white;

                // 썸네일 하단 태그 (3층 복층 / 튜토리얼 / 최강 악취 등)
                string subFeat = stageNum == 1 ? "튜토리얼 · 기본 원룸"
                               : stageNum == 6 ? "최강 악취 · 방독면 필수"
                               : stageNum == 7 ? "★ FINAL · 3층 복층!"
                               : info.cctvLabel;
                GUI.color = new Color(0.96f, 0.96f, 0.94f, state == StageUnlockState.Locked ? 0.55f : 0.95f);
                GUI.Label(new Rect(thumbR.x + 8, thumbR.yMax - 22, thumbR.width - 16, 18), subFeat, _lightSmall);
                GUI.color = Color.white;

                // 카드 본문: 방 이름 + 규격/쓰레기 수 (잠긴 카드도 높은 대비로 읽히게!)
                float bodyY = thumbR.yMax + 6f;
                GUI.color = state == StageUnlockState.Locked ? new Color(0.84f, 0.87f, 0.92f) : Color.white;
                GUI.Label(new Rect(r.x + 10, bodyY, r.width - 20, 22), info.title, _lightBold);
                GUI.color = state == StageUnlockState.Locked ? new Color(0.72f, 0.76f, 0.82f) : new Color(0.86f, 0.85f, 0.80f);
                GUI.Label(new Rect(r.x + 10, bodyY + 22, r.width - 20, 18), $"{info.sizeLabel}", _lightSmall);
                GUI.Label(new Rect(r.x + 10, bodyY + 40, r.width - 20, 18), $"{info.trashLabel}", _lightSmall);
                GUI.color = Color.white;

                // 하단 클릭 액션 버튼 스트립
                Rect actR = new Rect(r.x + 8, r.yMax - 30, r.width - 16, 23);
                Color actBg = state == StageUnlockState.Locked ? new Color(0.24f, 0.28f, 0.35f) : accent;
                DrawBorderedBox(actR, actBg, new Color(0.12f, 0.12f, 0.12f, 0.65f), 1);
                GUI.color = state == StageUnlockState.Locked ? new Color(0.82f, 0.86f, 0.92f) : ReadableOn(actBg);
                string actLabel = state == StageUnlockState.Locked ? $"ST.{stageNum - 1} 클리어 후 해금"
                                : state == StageUnlockState.Cleared ? "● 클릭하여 재입장"
                                : "▶ 클릭하여 청소 시작";
                GUI.Label(actR, actLabel, _nodeSubStyle);
                GUI.color = Color.white;

                if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    manager.EnterStageFromMindMap(stageNum);
                }
            }

            // 하단 의뢰인 메모 상세 영수증 바
            Rect infoR = new Rect(panel.x + 14, panel.yMax - infoH - 10, panel.width - 28, infoH);
            DrawReceiptBox(infoR);
            int focusStage = hoveredStage > 0 ? hoveredStage : manager.CurrentStage;
            var fInfo = CampaignProgressStore.GetInfo(focusStage);
            var fState = CampaignProgressStore.GetStageState(focusStage);
            string fBadge = fState == StageUnlockState.Cleared ? "[● 클리어 완료]"
                          : fState == StageUnlockState.Available ? "[▶ 입장 가능 · 클릭 시작]"
                          : $"[■ 잠김 · Stage {focusStage - 1} 클리어 필요]";
            GUI.Label(new Rect(infoR.x + 14, infoR.y + 6, infoR.width - 28, 22),
                $"STAGE {fInfo.stageNumber} · {fInfo.title}   {fBadge}   ({fInfo.sizeLabel} · {fInfo.cctvLabel})", _inkBold);
            GUI.Label(new Rect(infoR.x + 14, infoR.y + 30, infoR.width - 28, 24),
                $"의뢰인 메모: \"{fInfo.clientMemo}\"", _inkSmall);

            if (!string.IsNullOrEmpty(manager.ToastMessage))
            {
                Rect toastR = new Rect(Mathf.Round(w * 0.5f - 220), panel.y - 34, 440, 28);
                if (toastR.y < 8f) toastR.y = hdr.yMax + 6f;
                DrawPaperCard(toastR, colAvailable, 2);
                GUI.color = new Color(0.46f, 0.28f, 0.02f);
                GUI.Label(toastR, manager.ToastMessage, _lightCenter);
                GUI.color = Color.white;
            }
        }

        private void DrawLegendChip(Rect r, Color accent, string label)
        {
            DrawBorderedBox(r, new Color(0.16f, 0.15f, 0.14f, 0.94f), accent, 1);
            DrawRect(new Rect(r.x + 4, r.y + 4, 8, r.height - 8), accent);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 16, r.y, r.width - 18, r.height), label, _lightSmall);
            GUI.color = Color.white;
        }

        private void DrawReceiptSummaryCard(float w, float h)
        {
            float rw = 480f, rh = 395f;
            Rect r = new Rect(Mathf.Round((w - rw) * 0.5f), Mathf.Round((h - rh) * 0.5f - 10f), rw, rh);
            DrawReceiptBox(r);

            string title = manager.WasEarlyCheckout
                ? $"[STAGE {manager.CurrentStage} 80% 조기 정산 영수증]"
                : $"[STAGE {manager.CurrentStage} 청소 완료 영수증]";
            GUI.color = manager.WasCaughtStealing ? new Color(0.76f, 0.14f, 0.14f) : new Color(0.08f, 0.46f, 0.20f);
            GUI.Label(new Rect(r.x + 16, r.y + 16, rw - 32, 28), title, new GUIStyle(_lightCenter) { fontSize = 18 });
            GUI.color = Color.white;

            string stars = new string('★', Mathf.Clamp(manager.LastStarRating, 1, 5));
            GUI.color = manager.LastStarRating >= 4 ? new Color(0.86f, 0.54f, 0.04f) : manager.LastStarRating == 1 ? new Color(0.76f, 0.14f, 0.14f) : new Color(0.55f, 0.45f, 0.15f);
            GUI.Label(new Rect(r.x + 16, r.y + 44, rw - 32, 22), $"의뢰인 평점  {stars} ({manager.LastStarRating}/5)", _lightCenter);
            GUI.color = Color.white;

            GUI.Label(new Rect(r.x + 16, r.y + 68, rw - 32, 18), "--------------------------------------------------", _inkCenter);

            float y = r.y + 92f;
            DrawReceiptRow(r, y, "청소 진행률", $"{manager.OverallCleanPercent:0.0}%"); y += 26;
            DrawReceiptRow(r, y, "현재 장비", manager.CurrentToolName); y += 26;
            DrawReceiptRow(r, y, "수거 차량", manager.CurrentVehicleName); y += 26;
            DrawReceiptRow(r, y, "의뢰인 분실물", manager.FoundClientLostItem ? "● 선반 보관 완료" : manager.StoleDesignatedItem ? "! 분실물 슈킹됨" : "미보관"); y += 26;
            DrawReceiptRow(r, y, "보물 슈킹 / 발각", manager.WasCaughtStealing ? $"발각! (-${manager.LastConfiscatedValue:N0} 벌금)" : manager.StolenCount > 0 ? $"성공 ({manager.StolenCount}건 · 미발각)" : "정직 청소 (0건)"); y += 26;
            DrawReceiptRow(r, y, "완청·정직 보너스", $"+${manager.LastClearBonus:N0}"); y += 26;

            GUI.Label(new Rect(r.x + 16, y + 2, rw - 32, 18), "--------------------------------------------------", _inkCenter);
            GUI.Label(new Rect(r.x + 22, y + 22, rw - 44, 42), manager.LastReviewComment, _inkWrap);

            Rect stamp = new Rect(r.x + 28, r.yMax - 50, rw - 56, 32);
            Color sCol = manager.WasCaughtStealing ? new Color(0.76f, 0.16f, 0.16f) : new Color(0.18f, 0.58f, 0.30f);
            DrawBorderedBox(stamp, manager.WasCaughtStealing ? new Color(0.98f, 0.90f, 0.90f) : new Color(0.92f, 0.96f, 0.92f), sCol, 2);
            GUI.color = sCol;
            GUI.Label(stamp, manager.WasCaughtStealing ? $"슈킹 발각 배상금 -${manager.LastConfiscatedValue:N0} 차감!" : "수익 · 모든 장비 · 강화 100% 유지", _lightCenter);
            GUI.color = Color.white;
        }

        private void DrawTreasureDecisionModal(float w, float h)
        {
            var tr = manager.ActiveTreasure;
            if (tr == null) return;

            GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);

            float t = manager.TreasurePopupOpenAge;
            float bounce = t < 0.22f
                ? Mathf.Lerp(0.65f, 1.05f, t / 0.22f)
                : t < 0.34f ? Mathf.Lerp(1.05f, 1.0f, (t - 0.22f) / 0.12f) : 1f;

            bool isLost = tr.isMentionedByClient;
            Color theme = isLost ? new Color(0.24f, 0.88f, 1.0f)
                        : tr.rarity == TreasureRarity.Rare ? new Color(1.0f, 0.78f, 0.18f)
                        : new Color(0.98f, 0.84f, 0.34f);

            Vector2 center = new Vector2(w * 0.5f, h * 0.5f);

            // 1) 뒤쪽 회전 방사형 빛줄기(Sunburst Rays)
            int rayCount = 12;
            float rayLen = Mathf.Min(w, h) * 0.44f * bounce;
            for (int i = 0; i < rayCount; i++)
            {
                float ang = (i / (float)rayCount) * Mathf.PI * 2f + Time.unscaledTime * 0.55f;
                Vector2 end = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rayLen;
                float a = 0.16f + 0.08f * Mathf.Sin(Time.unscaledTime * 3.5f + i);
                DrawLine(center, end, new Color(theme.r, theme.g, theme.b, a), 14f);
            }

            // 2) 주변 반짝이는 별빛 파티클 16개
            for (int i = 0; i < 16; i++)
            {
                float ang = i * 2.39996f + Time.unscaledTime * (0.35f + (i % 3) * 0.12f);
                float rad = (190f + (i % 4) * 42f) * bounce;
                float sx = center.x + Mathf.Cos(ang) * rad;
                float sy = center.y + Mathf.Sin(ang) * rad * 0.72f;
                float sz = 5f + 5f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4.2f + i * 1.3f));
                Color sc = (i % 2 == 0) ? new Color(1f, 0.96f, 0.65f, 0.85f) : new Color(theme.r, theme.g, theme.b, 0.80f);
                DrawRect(new Rect(sx - sz * 0.5f, sy - sz * 0.5f, sz, sz), sc);
            }

            // 3) 대형 득템 팝업 카드
            float cw = Mathf.Round(560f * bounce);
            float ch = Mathf.Round(390f * bounce);
            Rect card = new Rect(Mathf.Round(center.x - cw * 0.5f), Mathf.Round(center.y - ch * 0.5f), cw, ch);

            // 외곽 글로우 2중 프레임
            DrawBorderedBox(new Rect(card.x - 6, card.y - 6, card.width + 12, card.height + 12),
                new Color(theme.r, theme.g, theme.b, 0.22f), new Color(theme.r, theme.g, theme.b, 0.65f), 2);
            DrawBorderedBox(card, new Color(0.10f, 0.12f, 0.17f, 0.985f), theme, 4);

            // 상단 등급 배지 리본
            Rect ribbon = new Rect(card.x + 28, card.y - 18, card.width - 56, 36);
            DrawBorderedBox(ribbon, theme, new Color(0.12f, 0.10f, 0.06f), 2);
            GUI.color = ReadableOn(theme);
            string badgeTxt = isLost ? "★ 의뢰인 지정 분실물 발견! ★"
                            : tr.rarity == TreasureRarity.Rare ? "★ S급 희귀 보물 득템! ★"
                            : "★ 숨겨진 귀중품 발견! ★";
            GUI.Label(ribbon, badgeTxt, _lightBigCenter);
            GUI.color = Color.white;

            // 중앙 아이템 쇼케이스 영역
            Rect showcase = new Rect(card.x + 26, card.y + 34, card.width - 52, 168);
            DrawBorderedBox(showcase, new Color(0.14f, 0.17f, 0.24f, 0.96f), new Color(theme.r, theme.g, theme.b, 0.55f), 2);

            // 아이템 이름
            GUI.color = Color.white;
            GUI.Label(new Rect(showcase.x + 14, showcase.y + 16, showcase.width - 28, 34), tr.itemName,
                new GUIStyle(_lightBigCenter) { fontSize = 24 });

            // 예상 감정 시세
            int returnTip = isLost ? Mathf.Max(45, Mathf.RoundToInt(tr.value * 0.55f)) : Mathf.Max(20, Mathf.RoundToInt(tr.value * 0.25f));
            int stealCash = Mathf.Max(50, Mathf.RoundToInt(tr.value * 1.35f));
            GUI.color = new Color(1.0f, 0.90f, 0.42f);
            GUI.Label(new Rect(showcase.x + 14, showcase.y + 58, showcase.width - 28, 30),
                $"감정 시세  {FormatCash(tr.value)}", _lightBigCenter);

            // 설명 / CCTV 경고
            GUI.color = isLost ? new Color(0.45f, 0.94f, 1.0f)
                      : manager.ActiveTreasureWatchedByCctv ? new Color(1.0f, 0.42f, 0.36f)
                      : new Color(0.84f, 0.88f, 0.94f);
            string note = isLost
                ? "의뢰인이 애타게 찾는 분실물! 반환 시 5성 평점 확정 · 슈킹 시 발각 100%!"
                : manager.ActiveTreasureWatchedByCctv
                    ? "! 주의: 현재 CCTV 감시 구역! 슈킹 시 발각 위험 대폭 상승!"
                    : "쓰레기 아래 숨겨져 있던 귀중품입니다. 정직하게 돌려줄까요, 몰래 챙길까요?";
            GUI.Label(new Rect(showcase.x + 18, showcase.y + 100, showcase.width - 36, 48), note, _lightCenter);
            GUI.color = Color.white;

            // 하단 대형 2버튼 ([Q] 반환 vs [E] 슈킹)
            bool locked = manager.TreasureDecisionLockTimer > 0f;
            float btnY = showcase.yMax + 20f;
            float btnW = (card.width - 66f) * 0.5f;
            float btnH = 112f;

            // 왼쪽: [Q] 의뢰인에게 반환 (돈 대신 신뢰도 + 위험 감소 + 감사 버프!)
            Rect qBtn = new Rect(card.x + 26, btnY, btnW, btnH);
            Color qBg = new Color(0.10f, 0.36f, 0.26f, 0.98f);
            Color qBd = new Color(0.32f, 0.94f, 0.64f);
            DrawBorderedBox(qBtn, qBg, qBd, 3);
            GUI.color = new Color(0.68f, 1.0f, 0.82f);
            GUI.Label(new Rect(qBtn.x + 8, qBtn.y + 14, qBtn.width - 16, 28), "[Q] 의뢰인에게 반환", _lightBigCenter);
            GUI.color = Color.white;
            GUI.Label(new Rect(qBtn.x + 8, qBtn.y + 48, qBtn.width - 16, 24), isLost ? "신뢰도 +2 · 흡입 +22% (35s)" : "신뢰도 +1 · 흡입 +22% (20s)", _lightCenter);
            GUI.color = new Color(0.76f, 0.96f, 0.86f);
            GUI.Label(new Rect(qBtn.x + 8, qBtn.y + 74, qBtn.width - 16, 22), isLost ? "발각 위험 -25% · 5성 확보!" : "발각 위험 -15%", _nodeSubStyle);
            GUI.color = Color.white;
            if (!locked && GUI.Button(qBtn, GUIContent.none, GUIStyle.none)) manager.ResolveActiveTreasure(false);

            // 오른쪽: [E] 몰래 슈킹
            Rect eBtn = new Rect(qBtn.xMax + 14, btnY, btnW, btnH);
            Color eBg = isLost ? new Color(0.46f, 0.12f, 0.12f, 0.98f) : new Color(0.42f, 0.28f, 0.08f, 0.98f);
            Color eBd = isLost ? new Color(1.0f, 0.34f, 0.30f) : new Color(1.0f, 0.78f, 0.22f);
            DrawBorderedBox(eBtn, eBg, eBd, 3);
            GUI.color = isLost ? new Color(1.0f, 0.68f, 0.64f) : new Color(1.0f, 0.92f, 0.56f);
            GUI.Label(new Rect(eBtn.x + 8, eBtn.y + 14, eBtn.width - 16, 28), "[E] 몰래 슈킹하기", _lightBigCenter);
            GUI.color = Color.white;
            GUI.Label(new Rect(eBtn.x + 8, eBtn.y + 48, eBtn.width - 16, 24), $"즉시 현금 +{FormatCash(stealCash)}", _lightCenter);
            GUI.color = new Color(1.0f, 0.78f, 0.72f);
            float addSusp = isLost ? 100f : tr.baseSuspicionGain * (manager.ActiveTreasureWatchedByCctv ? 1.85f : 1f);
            GUI.Label(new Rect(eBtn.x + 8, eBtn.y + 74, eBtn.width - 16, 22), isLost ? "주의! 발각 위험 100%" : $"발각 위험 +{addSusp:0}%", _nodeSubStyle);
            GUI.color = Color.white;
            if (!locked && GUI.Button(eBtn, GUIContent.none, GUIStyle.none)) manager.ResolveActiveTreasure(true);
        }

        /// <summary>
        /// [v2.5] 7단계 전용 작업대 — 스탯 +N% 트리 대신 '저택 설비 4종'과 '훔친 장비 3종'만 보여 준다.
        /// </summary>
        private void DrawMansionWorkbench(float w, float h)
        {
            GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);

            float pw = Mathf.Min(w - 40f, 760f);
            float ph = Mathf.Min(h - 40f, 470f);
            Rect panel = new Rect(Mathf.Round((w - pw) * 0.5f), Mathf.Round((h - ph) * 0.5f), pw, ph);
            DrawBorderedBox(panel, new Color(0.095f, 0.085f, 0.072f, 0.985f), new Color(0.92f, 0.74f, 0.24f), 3);

            GUI.color = new Color(1f, 0.90f, 0.52f);
            GUI.Label(new Rect(panel.x + 20, panel.y + 12, panel.width - 220, 30), "재벌 회장 대저택 · 설비/장비 작업대", _kioskHeaderStyle);
            GUI.color = new Color(0.86f, 0.88f, 0.92f);
            GUI.Label(new Rect(panel.x + 20, panel.y + 42, panel.width - 40, 20), "청소 돈으로 저택을 부수고, 훔친 장비를 그 자리에서 장착한다  ·  [Tab] 닫기", _inkSmall);
            GUI.color = Color.white;

            Rect cash = new Rect(panel.xMax - 200, panel.y + 14, 180, 34);
            DrawBorderedBox(cash, new Color(0.06f, 0.22f, 0.14f), new Color(0.98f, 0.845f, 0.35f), 2);
            GUI.Label(new Rect(cash.x + 8, cash.y + 4, 164, 26), $"${manager.Money:N0}", _moneyBadgeStyle);

            float rowY = panel.y + 74f;
            float rowH = 66f;
            for (int i = 0; i < 4; i++)
            {
                var f = (MansionFacility)i;
                bool done = manager.IsFacilityDone(f);
                int cost = manager.MansionFacilityCost(f);
                bool afford = !done && manager.Money >= cost;

                Rect row = new Rect(panel.x + 20, rowY + i * rowH, panel.width - 40, rowH - 8);
                Color bd = done ? new Color(0.32f, 0.90f, 0.56f) : afford ? new Color(0.96f, 0.82f, 0.34f) : new Color(0.42f, 0.44f, 0.50f);
                DrawBorderedBox(row, done ? new Color(0.08f, 0.18f, 0.12f, 0.95f) : new Color(0.12f, 0.12f, 0.16f, 0.95f), bd, afford ? 2 : 1);

                Rect key = new Rect(row.x + 10, row.y + 10, 42, 34);
                DrawBorderedBox(key, new Color(0.18f, 0.16f, 0.12f), bd, 1);
                GUI.color = bd;
                GUI.Label(key, GamePrototypeManager.MansionFacilityKeys[i], _lightCenter);
                GUI.color = Color.white;

                GUI.color = done ? new Color(0.60f, 0.96f, 0.70f) : new Color(0.98f, 0.94f, 0.86f);
                GUI.Label(new Rect(row.x + 62, row.y + 8, 300, 22), GamePrototypeManager.MansionFacilityNames[i], _lightBold);
                GUI.color = new Color(0.74f, 0.78f, 0.84f);
                GUI.Label(new Rect(row.x + 62, row.y + 32, row.width - 250, 20), GamePrototypeManager.MansionFacilityDesc[i], _lightSmall);

                GUI.color = done ? new Color(0.55f, 0.95f, 0.68f) : afford ? new Color(1f, 0.90f, 0.50f) : new Color(0.64f, 0.66f, 0.72f);
                GUI.Label(new Rect(row.xMax - 172, row.y + 18, 160, 26), done ? "완료" : $"${cost:N0}", _lightRight);
                GUI.color = Color.white;

                if (!done && GUI.Button(row, GUIContent.none, GUIStyle.none)) manager.TryBuyFacility(f);
            }

            float my = rowY + 4f * rowH + 6f;
            GUI.color = new Color(0.86f, 0.90f, 0.96f);
            GUI.Label(new Rect(panel.x + 20, my, 200, 22), $"훔친 장비  {manager.MansionModuleCount}/3", _lightBold);
            GUI.color = new Color(0.66f, 0.70f, 0.76f);
            GUI.Label(new Rect(panel.x + 20, my + 24, panel.width - 40, 20),
                "장비는 저택 곳곳에 숨어 있다 — 찾아서 [R]로 훔치면 그 자리에서 장착된다", _lightSmall);
            GUI.color = Color.white;

            string[] mnames = { "슈퍼카 터보 엔진", "회장 블랙카드", "반중력 코어" };
            bool[] mowned = { manager.HasTurboEngine, manager.HasBlackCard || manager.BlackCardUsed, manager.HasAntiGravCore };
            string[] mstate = { manager.HasTurboEngine ? "장착됨" : "미발견",
                                manager.HasBlackCard ? "장착됨 · [B]" : manager.BlackCardUsed ? "사용함" : "미발견",
                                manager.HasAntiGravCore ? "장착됨" : "미발견" };
            float chipW = (panel.width - 40f - 20f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                Rect chip = new Rect(panel.x + 20 + i * (chipW + 10f), my + 50f, chipW, 48f);
                DrawBorderedBox(chip, mowned[i] ? new Color(0.06f, 0.20f, 0.16f, 0.96f) : new Color(0.12f, 0.12f, 0.15f, 0.96f),
                    mowned[i] ? new Color(0.34f, 0.96f, 0.76f) : new Color(0.40f, 0.42f, 0.48f), 1);
                GUI.color = mowned[i] ? new Color(0.62f, 1f, 0.86f) : new Color(0.60f, 0.62f, 0.68f);
                GUI.Label(new Rect(chip.x + 6, chip.y + 6, chip.width - 12, 20), mnames[i], _lightCenter);
                GUI.Label(new Rect(chip.x + 6, chip.y + 25, chip.width - 12, 18), mstate[i], _nodeSubStyle);
                GUI.color = Color.white;
            }

            GUI.color = new Color(0.70f, 0.74f, 0.80f);
            GUI.Label(new Rect(panel.x + 20, panel.yMax - 26, panel.width - 180, 20),
                manager.HasBlackCard ? $"[B] 블랙카드로 경비 매수 (${GamePrototypeManager.MansionBlackCardCost:N0} · CCTV 60초 무력화)" : "블랙카드를 훔치면 [B]로 경비를 매수할 수 있다", _lightSmall);
            GUI.color = Color.white;

            if (GUI.Button(new Rect(panel.xMax - 130, panel.yMax - 34, 110, 26), "닫기 [Tab]", _btnStyle))
                manager.CloseUpgradeKiosk();
        }

        private void DrawSettingsMenu(float w, float h)
        {
            GUI.DrawTexture(new Rect(0, 0, w, h), _dimTex);
            Rect r = new Rect(Mathf.Round((w - 390) * 0.5f), Mathf.Round((h - 310) * 0.5f), 390, 310);
            DrawReceiptBox(r);

            GUI.Label(new Rect(r.x + 16, r.y + 14, 358, 26), "환경 설정 [ESC]", _inkCenter);

            GUI.Label(new Rect(r.x + 22, r.y + 50, 220, 22), $"마우스 감도  {manager.MouseSensitivity:0.00}", _inkBold);
            float ns = GUI.HorizontalSlider(new Rect(r.x + 22, r.y + 76, 346, 18), manager.MouseSensitivity, 0.03f, 0.45f);
            if (!Mathf.Approximately(ns, manager.MouseSensitivity)) manager.SetMouseSensitivity(ns);

            GUI.Label(new Rect(r.x + 22, r.y + 106, 220, 22), $"전체 볼륨  {manager.MasterVolume * 100f:0}%", _inkBold);
            float nv = GUI.HorizontalSlider(new Rect(r.x + 22, r.y + 132, 346, 18), manager.MasterVolume, 0f, 1f);
            if (!Mathf.Approximately(nv, manager.MasterVolume)) manager.SetMasterVolume(nv);

            GUI.Label(new Rect(r.x + 22, r.y + 168, 346, 20), "캠페인 스테이지 이동", _inkBold);
            if (GUI.Button(new Rect(r.x + 22, r.y + 194, 346, 36), "★ 7종 스테이지 마인드맵 열기 [M]", _btnStyle))
                manager.OpenStageMindMap();

            if (GUI.Button(new Rect(r.x + 115, r.y + 252, 160, 38), "계속하기 [ESC]", _btnStyle))
                manager.ToggleSettingsMenu();
        }

        private static string FormatCash(long amount)
        {
            long abs = amount < 0 ? -amount : amount;
            string sign = amount < 0 ? "-" : "";
            if (abs >= 1000000000L) return $"{sign}${abs / 1000000000f:0.00}B";
            if (abs >= 1000000L) return $"{sign}${abs / 1000000f:0.00}M";
            if (abs >= 100000L) return $"{sign}${abs / 1000f:0.#}K";
            return $"{sign}${abs:N0}";
        }

        private static Color ReadableOn(Color bg)
        {
            float lum = bg.r * 0.299f + bg.g * 0.587f + bg.b * 0.114f;
            return lum > 0.60f ? new Color(0.22f, 0.17f, 0.10f) : Color.white;
        }

        private void DrawHubButton(Rect r, string label, bool active, Color accent, System.Action onClick)
        {
            if (active)
            {
                DrawBorderedBox(r, accent, new Color(0.24f, 0.19f, 0.13f), 3);
                GUI.color = ReadableOn(accent);
                GUI.Label(r, label, _lightCenter);
                GUI.color = Color.white;
            }
            else
            {
                DrawPaperCard(r, new Color(0.68f, 0.61f, 0.50f), 2);
                GUI.color = new Color(0.28f, 0.23f, 0.17f);
                GUI.Label(r, label, _lightCenter);
                GUI.color = Color.white;
            }
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) onClick?.Invoke();
        }

        private void DrawReceiptRow(Rect r, float y, string left, string right)
        {
            GUI.Label(new Rect(r.x + 24, y, r.width * 0.52f, 24), left, _inkLeft);
            GUI.Label(new Rect(r.x + r.width * 0.42f, y, r.width * 0.58f - 24f, 24), right, _inkRight);
        }

        private void DrawReceiptBox(Rect r)
        {
            DrawRect(new Rect(r.x + 2, r.y + 4, r.width, r.height), new Color(0, 0, 0, 0.16f));
            DrawBorderedBox(r, new Color(0.972f, 0.952f, 0.905f, 0.97f), new Color(0.335f, 0.285f, 0.220f), 2);
            DrawRect(new Rect(r.x + 2, r.y + 2, r.width - 4, 2), new Color(0.855f, 0.815f, 0.735f));
        }

        private void DrawPaperCard(Rect r, Color border, int bw = 1)
        {
            DrawRect(new Rect(r.x + 2, r.y + 3, r.width, r.height), new Color(0, 0, 0, 0.18f));
            DrawBorderedBox(r, new Color(0.966f, 0.947f, 0.902f, 0.955f), border, bw);
        }

        private void DrawPostItBox(Rect r)
        {
            DrawRect(new Rect(r.x + 3, r.y + 3, r.width, r.height), new Color(0, 0, 0, 0.20f));
            DrawBorderedBox(r, new Color(0.995f, 0.912f, 0.545f, 0.98f), new Color(0.775f, 0.635f, 0.215f), 1);
        }

        private void DrawBorderedBox(Rect r, Color fill, Color border, int bw)
        {
            DrawRect(r, border);
            DrawRect(new Rect(r.x + bw, r.y + bw, r.width - bw * 2, r.height - bw * 2), fill);
        }

        private void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _whiteTex);
            GUI.color = prev;
        }

        private void DrawLine(Vector2 a, Vector2 b, Color c, float width)
        {
            Matrix4x4 prevMtx = GUI.matrix;
            Color prevCol = GUI.color;
            GUI.color = c;
            float angle = Vector3.Angle(b - a, Vector2.right);
            if (b.y < a.y) angle = -angle;
            float len = Vector2.Distance(a, b);
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), _whiteTex);
            GUI.matrix = prevMtx;
            GUI.color = prevCol;
        }
    }
}
