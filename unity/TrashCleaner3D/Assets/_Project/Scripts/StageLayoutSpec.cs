using System.Collections.Generic;
using UnityEngine;

namespace TrashCleaner3D
{
    /// <summary>
    /// [v2.5] 1~7 스테이지의 '방 구역·내벽·소품·조명' 데이터를 한 곳에 모은 정의서.
    ///
    /// 왜 따로 두나:
    ///  - 쓰레기 스폰(InstancedTrashSwarm)과 런타임 내벽/소품 생성(StageThemeBuilder)이
    ///    같은 좌표를 봐야 쓰레기가 벽을 뚫고 나오거나 빈 구역에 깔리는 사고가 없다.
    ///  - 씬(.unity) 파일은 절대 건드리지 않는다. 기존 씬의 껍데기(바닥/외벽/문)는 그대로 두고,
    ///    넓혀야 하는 스테이지는 런타임에 바닥·외벽을 확장하고 내벽을 세운다.
    ///
    /// 좌표 규칙(모든 스테이지 공통):
    ///  - 현관문은 +Z(북쪽) 벽 중앙. 플레이어는 문 앞에서 -Z를 바라보고 시작한다.
    ///  - 바닥 y=0(1F), 2F=3.11, 3F=6.11 (Stage 7 전용).
    ///  - 방 구역(Room)은 서로 겹치지 않게 잡는다(쓰레기 밀도 계산이 겹치면 뻥튀기된다).
    /// </summary>
    public sealed class StageRoomSpec
    {
        public string name;
        public float minX, maxX, minZ, maxZ, floorY;
        public int count;
        public Vector3 Center => new Vector3((minX + maxX) * 0.5f, floorY, (minZ + maxZ) * 0.5f);
    }

    /// <summary>축에 나란한 내벽. gapCenter/gapWidth 쌍으로 문틈을 낸다(폭 0이면 벽).</summary>
    public sealed class StageWallSpec
    {
        public bool alongX;        // true: X축으로 뻗음(z=고정), false: Z축으로 뻗음(x=고정)
        public float fixedCoord;
        public float from, to;
        public float height = 2.7f;
        public float baseY = 0f;          // 2F=3.11, 3F=6.11 (Stage 7)
        public float[] gapCenter = new float[0];
        public float[] gapWidth = new float[0];
        public string tag = "interior";     // "main" = 7단계 '벽 폭파' 대상
        public Color color = new Color(0.90f, 0.88f, 0.84f);
    }

    public enum StagePropKind { Box, Cylinder, Sphere }

    public sealed class StagePropSpec
    {
        public string name = "Prop";
        public StagePropKind kind = StagePropKind.Box;
        public Vector3 pos;
        public Vector3 size = Vector3.one;
        public Vector3 euler;
        public Color color = Color.gray;
        public float metallic;
        public float smoothness = 0.25f;
        public bool collider = true;
        public bool emissive;
    }

    public sealed class StageLightSpec
    {
        public Vector3 pos;
        public Color color = new Color(1f, 0.95f, 0.86f);
        public float intensity = 8f;
        public float range = 12f;
    }

    public sealed class StageCameraSpec
    {
        public Vector3 pos;
        public float yaw;
        public float range = 8.5f;
        public float halfAngle = 36f;
        public float sweepAngle = 26f;
    }

    public sealed class StagePlan
    {
        public int stage;
        public string themeName;
        public bool expandShell;                 // 기존 씬 껍데기보다 넓히는가
        public float minX, maxX, minZ, maxZ;
        public float ceilingHeight;              // 0 이하면 기존 천장 유지
        public Color wallColor = new Color(0.92f, 0.90f, 0.86f);
        public Color floorColor = new Color(0.72f, 0.66f, 0.58f);
        public Color accentColor = Color.white;
        public readonly List<StageRoomSpec> rooms = new List<StageRoomSpec>();
        public readonly List<StageWallSpec> walls = new List<StageWallSpec>();
        public readonly List<StagePropSpec> props = new List<StagePropSpec>();
        public readonly List<StageLightSpec> lights = new List<StageLightSpec>();
        public readonly List<StageCameraSpec> cameras = new List<StageCameraSpec>();

        public Vector3 Center => new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
        public float Width => maxX - minX;
        public float Depth => maxZ - minZ;

        public StageRoomSpec FindRoom(string namePart)
        {
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].name != null && rooms[i].name.Contains(namePart)) return rooms[i];
            return rooms.Count > 0 ? rooms[0] : new StageRoomSpec { name = "구역", minX = minX, maxX = maxX, minZ = minZ, maxZ = maxZ, count = 1 };
        }
    }

    public static class StageLayoutSpec
    {
        private static readonly StagePlan[] _plans = new StagePlan[8];

        public static StagePlan Get(int stage)
        {
            stage = Mathf.Clamp(stage, 1, 7);
            if (_plans[stage] == null) _plans[stage] = Build(stage);
            return _plans[stage];
        }

        public static StageRoomSpec[] RoomsFor(int stage)
        {
            StagePlan p = Get(stage);
            return p.rooms.ToArray();
        }

        private static StagePlan Build(int stage)
        {
            switch (stage)
            {
                case 2: return BuildApartment();
                case 3: return BuildGrandDiner();
                case 4: return BuildPenthouse();
                case 5: return BuildFactory();
                case 6: return BuildDepartmentStore();
                case 7: return BuildMansion();
                default: return BuildStudio();
            }
        }

        // ============================================================
        // STAGE 1 · 반지하 원룸 (기존 튜토리얼 유지)
        // ============================================================
        private static StagePlan BuildStudio()
        {
            var p = new StagePlan
            {
                stage = 1, themeName = "반지하 원룸", expandShell = false,
                minX = -4.35f, maxX = 4.35f, minZ = -3.60f, maxZ = 3.55f,
                ceilingHeight = 0f,
                wallColor = new Color(0.86f, 0.80f, 0.68f),
                floorColor = new Color(0.60f, 0.48f, 0.36f),
                accentColor = new Color(0.96f, 0.78f, 0.30f)
            };
            p.rooms.Add(new StageRoomSpec { name = "반지하 원룸", minX = -4.35f, maxX = 4.35f, minZ = -3.60f, maxZ = 3.55f, floorY = 0f, count = 1200 });
            p.lights.Add(new StageLightSpec { pos = new Vector3(0f, 2.5f, 0f), intensity = 7f, range = 12f });
            return p;
        }

        // ============================================================
        // STAGE 2 · 아파트 (100m²: 12.5m × 8.0m · 층고 & 문 1.5배 = 4.05m · 택배 박스 특화)
        // ============================================================
        private static StagePlan BuildApartment()
        {
            var p = new StagePlan
            {
                stage = 2, themeName = "신축 아파트 (100m² · 박스 대폭발)", expandShell = true,
                minX = -6.25f, maxX = 6.25f, minZ = -4.6f, maxZ = 3.4f,
                ceilingHeight = 4.32f, // 2.7m × 1.6배
                wallColor = new Color(0.94f, 0.93f, 0.90f),
                floorColor = new Color(0.80f, 0.70f, 0.55f),
                accentColor = new Color(0.46f, 0.72f, 0.94f)
            };

            p.rooms.Add(new StageRoomSpec { name = "거실", minX = -1.6f, maxX = 6.0f, minZ = -0.4f, maxZ = 3.2f, floorY = 0f, count = 3600 });
            p.rooms.Add(new StageRoomSpec { name = "안방", minX = -6.0f, maxX = -2.2f, minZ = 0.5f, maxZ = 3.2f, floorY = 0f, count = 1900 });
            p.rooms.Add(new StageRoomSpec { name = "작은방·아이방", minX = -6.0f, maxX = -2.2f, minZ = -4.4f, maxZ = -0.9f, floorY = 0f, count = 1700 });
            p.rooms.Add(new StageRoomSpec { name = "주방·다이닝", minX = -1.6f, maxX = 6.0f, minZ = -4.4f, maxZ = -0.9f, floorY = 0f, count = 2800 });

            // 방 3개를 가르는 내벽 (층고 4.05m + 높은 문틈 1.5배!)
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = -1.9f, from = -4.6f, to = 3.4f, height = 4.05f,
                gapCenter = new[] { 2.0f, -2.6f }, gapWidth = new[] { 1.4f, 1.4f },
                color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = -0.6f, from = -1.9f, to = 6.25f, height = 4.05f,
                gapCenter = new[] { 2.4f }, gapWidth = new[] { 2.2f },
                color = p.wallColor
            });

            AddKitchen(p, -1.9f, -0.6f, p.rooms[3]);
            AddApartmentFurniture(p);
            p.lights.Add(new StageLightSpec { pos = new Vector3(2.2f, 3.6f, 1.4f), intensity = 10f, range = 16f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(2.2f, 3.6f, -2.6f), intensity = 10f, range = 16f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-4.0f, 3.6f, 1.8f), intensity = 8f, range = 12f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-4.0f, 3.6f, -2.6f), intensity = 8f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(5.9f, 3.4f, 3.05f), yaw = -135f, range = 10f, halfAngle = 36f });
            return p;
        }

        private static void AddKitchen(StagePlan p, float wallX, float wallZ, StageRoomSpec kitchen)
        {
            p.props.Add(new StagePropSpec { name = "KitchenCounter", pos = new Vector3(3.6f, 0.45f, -4.35f), size = new Vector3(2.0f, 0.9f, 0.7f), color = new Color(0.86f, 0.86f, 0.84f), smoothness = 0.55f });
            p.props.Add(new StagePropSpec { name = "KitchenIsland", pos = new Vector3(2.1f, 0.45f, -2.4f), size = new Vector3(1.6f, 0.9f, 0.8f), color = new Color(0.74f, 0.70f, 0.64f), smoothness = 0.4f });
            p.props.Add(new StagePropSpec { name = "Fridge", pos = new Vector3(-0.6f, 0.9f, -4.35f), size = new Vector3(0.75f, 1.8f, 0.75f), color = new Color(0.80f, 0.82f, 0.85f), smoothness = 0.8f, metallic = 0.5f });
            p.props.Add(new StagePropSpec { name = "DiningTable", pos = new Vector3(2.2f, 0.38f, 2.0f), size = new Vector3(1.5f, 0.76f, 0.9f), color = new Color(0.55f, 0.40f, 0.28f) });
            for (int i = 0; i < 4; i++)
                p.props.Add(new StagePropSpec { name = "DiningChair", pos = new Vector3(1.5f + i * 0.45f, 0.23f, 2.75f), size = new Vector3(0.38f, 0.46f, 0.38f), color = new Color(0.42f, 0.30f, 0.22f) });
        }

        private static void AddApartmentFurniture(StagePlan p)
        {
            p.props.Add(new StagePropSpec { name = "LivingSofa", pos = new Vector3(3.9f, 0.32f, 0.6f), size = new Vector3(0.95f, 0.64f, 2.0f), color = new Color(0.42f, 0.48f, 0.56f) });
            p.props.Add(new StagePropSpec { name = "LivingTable", pos = new Vector3(2.6f, 0.24f, 0.6f), size = new Vector3(1.0f, 0.48f, 0.7f), color = new Color(0.62f, 0.50f, 0.36f) });
            p.props.Add(new StagePropSpec { name = "TVStand", pos = new Vector3(0.2f, 0.28f, 1.0f), size = new Vector3(0.5f, 0.56f, 1.7f), color = new Color(0.28f, 0.26f, 0.24f) });
            p.props.Add(new StagePropSpec { name = "BedMain", pos = new Vector3(-3.4f, 0.30f, 2.4f), size = new Vector3(1.6f, 0.60f, 2.1f), color = new Color(0.78f, 0.74f, 0.70f) });
            p.props.Add(new StagePropSpec { name = "WardrobeMain", pos = new Vector3(-4.5f, 1.05f, 1.4f), size = new Vector3(0.6f, 2.1f, 1.5f), color = new Color(0.72f, 0.62f, 0.50f) });
            p.props.Add(new StagePropSpec { name = "BedChild", pos = new Vector3(-3.4f, 0.28f, -3.6f), size = new Vector3(1.2f, 0.56f, 1.9f), color = new Color(0.66f, 0.76f, 0.88f) });
            p.props.Add(new StagePropSpec { name = "DeskChild", pos = new Vector3(-4.3f, 0.36f, -1.2f), size = new Vector3(0.6f, 0.72f, 1.2f), color = new Color(0.74f, 0.66f, 0.54f) });
            // 현관 신발장
            p.props.Add(new StagePropSpec { name = "ShoeRack", pos = new Vector3(-1.1f, 0.55f, 3.05f), size = new Vector3(1.2f, 1.1f, 0.35f), color = new Color(0.66f, 0.58f, 0.48f) });
        }

        // ============================================================
        // STAGE 3 · 대형 식당 (135m²: 15.0m × 9.0m · 바닥 오염물 대폭 특화)
        // ============================================================
        private static StagePlan BuildGrandDiner()
        {
            var p = new StagePlan
            {
                stage = 3, themeName = "200석 대형 식당 (135m² · 오염 집중)", expandShell = true,
                minX = -7.5f, maxX = 7.5f, minZ = -6.5f, maxZ = 2.5f,
                ceilingHeight = 4.59f, // 2.7m × 1.7배
                wallColor = new Color(0.88f, 0.84f, 0.76f),
                floorColor = new Color(0.52f, 0.44f, 0.36f),
                accentColor = new Color(0.94f, 0.52f, 0.22f)
            };

            p.rooms.Add(new StageRoomSpec { name = "홀", minX = -7.2f, maxX = 7.2f, minZ = -1.9f, maxZ = 2.3f, floorY = 0f, count = 17500 });
            p.rooms.Add(new StageRoomSpec { name = "주방", minX = -7.2f, maxX = 0.6f, minZ = -6.3f, maxZ = -2.1f, floorY = 0f, count = 12500 });
            p.rooms.Add(new StageRoomSpec { name = "세척실·창고", minX = 1.2f, maxX = 7.2f, minZ = -6.3f, maxZ = -2.1f, floorY = 0f, count = 7500 });

            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = -2.0f, from = -7.5f, to = 7.5f, height = 3.4f,
                gapCenter = new[] { -3.0f, 3.8f }, gapWidth = new[] { 2.4f, 1.6f },
                color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 0.9f, from = -6.5f, to = -2.0f, height = 3.4f,
                gapCenter = new[] { -4.2f }, gapWidth = new[] { 1.3f },
                color = p.wallColor
            });

            // 홀: 카운터·테이블·의자
            p.props.Add(new StagePropSpec { name = "HallCounter", pos = new Vector3(-4.4f, 0.55f, 1.1f), size = new Vector3(0.9f, 1.1f, 2.4f), color = new Color(0.48f, 0.32f, 0.22f) });
            p.props.Add(new StagePropSpec { name = "HallMenuBoard", pos = new Vector3(-5.75f, 1.9f, 1.1f), size = new Vector3(0.1f, 1.2f, 1.8f), color = new Color(0.12f, 0.12f, 0.14f), emissive = true });
            for (int i = 0; i < 6; i++)
            {
                float tx = -3.4f + (i % 3) * 2.4f;
                float tz = -0.9f + (i / 3) * 2.1f;
                p.props.Add(new StagePropSpec { name = "HallTable", pos = new Vector3(tx, 0.38f, tz), size = new Vector3(1.1f, 0.76f, 1.1f), color = new Color(0.56f, 0.40f, 0.28f) });
                p.props.Add(new StagePropSpec { name = "HallStoolA", pos = new Vector3(tx - 0.8f, 0.23f, tz), size = new Vector3(0.36f, 0.46f, 0.36f), color = new Color(0.34f, 0.26f, 0.20f) });
                p.props.Add(new StagePropSpec { name = "HallStoolB", pos = new Vector3(tx + 0.8f, 0.23f, tz), size = new Vector3(0.36f, 0.46f, 0.36f), color = new Color(0.34f, 0.26f, 0.20f) });
            }
            // 주방: 조리대·후드·튀김기
            p.props.Add(new StagePropSpec { name = "KitchenLine", pos = new Vector3(-3.0f, 0.48f, -3.0f), size = new Vector3(5.0f, 0.96f, 0.9f), color = new Color(0.72f, 0.74f, 0.76f), metallic = 0.65f, smoothness = 0.6f });
            p.props.Add(new StagePropSpec { name = "KitchenHood", pos = new Vector3(-3.0f, 2.35f, -3.0f), size = new Vector3(5.0f, 0.7f, 1.1f), color = new Color(0.62f, 0.64f, 0.66f), metallic = 0.7f });
            p.props.Add(new StagePropSpec { name = "Fryer", pos = new Vector3(-5.2f, 0.55f, -5.4f), size = new Vector3(1.0f, 1.1f, 1.0f), color = new Color(0.55f, 0.50f, 0.44f), metallic = 0.5f });
            p.props.Add(new StagePropSpec { name = "PrepTable", pos = new Vector3(0.0f, 0.45f, -5.6f), size = new Vector3(1.8f, 0.9f, 0.8f), color = new Color(0.74f, 0.76f, 0.78f), metallic = 0.6f });
            // 세척실
            p.props.Add(new StagePropSpec { name = "DishSink", pos = new Vector3(3.4f, 0.45f, -6.0f), size = new Vector3(2.4f, 0.9f, 0.7f), color = new Color(0.78f, 0.80f, 0.82f), metallic = 0.8f });
            p.props.Add(new StagePropSpec { name = "DishRack", pos = new Vector3(5.4f, 1.0f, -4.2f), size = new Vector3(0.5f, 2.0f, 1.6f), color = new Color(0.70f, 0.72f, 0.74f), metallic = 0.6f });
            p.props.Add(new StagePropSpec { name = "RiceBox", pos = new Vector3(1.9f, 0.35f, -5.6f), size = new Vector3(0.8f, 0.7f, 0.8f), color = new Color(0.86f, 0.82f, 0.70f) });

            p.lights.Add(new StageLightSpec { pos = new Vector3(0f, 3.0f, 0.8f), intensity = 10f, range = 16f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-3.0f, 3.0f, -4.0f), intensity = 8f, range = 12f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(3.5f, 3.0f, -4.0f), intensity = 8f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-5.8f, 2.9f, 2.3f), yaw = -45f, range = 10f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(5.8f, 2.9f, -2.1f), yaw = 225f, range = 10f });
            return p;
        }

        // ============================================================
        // STAGE 4 · 펜트하우스 (169m²: 13.0m × 13.0m · CCTV 감시 & 고급 귀중품 특화)
        // ============================================================
        private static StagePlan BuildPenthouse()
        {
            var p = new StagePlan
            {
                stage = 4, themeName = "복층 펜트하우스 (169m² · 귀중품·보안)", expandShell = true,
                minX = -6.5f, maxX = 6.5f, minZ = -10.1f, maxZ = 2.9f,
                ceilingHeight = 4.86f, // 2.7m × 1.8배
                wallColor = new Color(0.95f, 0.92f, 0.86f),
                floorColor = new Color(0.84f, 0.82f, 0.78f),
                accentColor = new Color(0.92f, 0.76f, 0.30f)
            };

            p.rooms.Add(new StageRoomSpec { name = "더블하이트 거실", minX = -1.8f, maxX = 6.2f, minZ = -2.8f, maxZ = 2.7f, floorY = 0f, count = 24374 });
            p.rooms.Add(new StageRoomSpec { name = "다이닝·주방", minX = -6.2f, maxX = -2.0f, minZ = -2.8f, maxZ = 2.7f, floorY = 0f, count = 11250 });
            p.rooms.Add(new StageRoomSpec { name = "안방·스위트", minX = -6.2f, maxX = -0.1f, minZ = -9.8f, maxZ = -3.1f, floorY = 0f, count = 15000 });
            p.rooms.Add(new StageRoomSpec { name = "욕실·드레스룸", minX = 0.2f, maxX = 6.2f, minZ = -9.8f, maxZ = -3.1f, floorY = 0f, count = 9376 });

            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = -1.9f, from = -2.9f, to = 2.9f, height = 4.2f,
                gapCenter = new[] { 0.6f }, gapWidth = new[] { 2.4f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = -2.9f, from = -6.5f, to = 6.5f, height = 4.2f,
                gapCenter = new[] { -3.8f, 3.0f }, gapWidth = new[] { 1.8f, 2.0f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 0.1f, from = -10.1f, to = -2.9f, height = 4.2f,
                gapCenter = new[] { -6.4f }, gapWidth = new[] { 1.6f }, color = p.wallColor
            });

            // 고급 인테리어: 대형 샹들리에·골드 트림·파노라마 창틀·마블 기둥
            p.props.Add(new StagePropSpec { name = "ChandelierLiving", pos = new Vector3(2.0f, 3.1f, 0.4f), size = new Vector3(1.4f, 1.2f, 1.4f), kind = StagePropKind.Cylinder, color = new Color(1f, 0.92f, 0.62f), emissive = true, collider = false });
            p.props.Add(new StagePropSpec { name = "ChandelierDining", pos = new Vector3(-3.6f, 2.6f, 0.5f), size = new Vector3(0.9f, 0.8f, 0.9f), kind = StagePropKind.Cylinder, color = new Color(1f, 0.92f, 0.62f), emissive = true, collider = false });
            p.props.Add(new StagePropSpec { name = "MarbleColumnA", pos = new Vector3(-1.6f, 2.0f, -1.7f), size = new Vector3(0.4f, 4.0f, 0.4f), kind = StagePropKind.Cylinder, color = new Color(0.94f, 0.93f, 0.90f), smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "MarbleColumnB", pos = new Vector3(5.2f, 2.0f, -1.7f), size = new Vector3(0.4f, 4.0f, 0.4f), kind = StagePropKind.Cylinder, color = new Color(0.94f, 0.93f, 0.90f), smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "GoldTrimSofaBack", pos = new Vector3(0.4f, 1.7f, 2.78f), size = new Vector3(9.4f, 0.12f, 0.12f), color = new Color(0.86f, 0.68f, 0.22f), metallic = 0.9f, smoothness = 0.85f });
            p.props.Add(new StagePropSpec { name = "PanoramaGlass", pos = new Vector3(1.8f, 1.9f, -1.85f), size = new Vector3(6.6f, 3.4f, 0.06f), color = new Color(0.62f, 0.80f, 0.92f), smoothness = 0.95f, metallic = 0.1f, collider = false, emissive = false });
            p.props.Add(new StagePropSpec { name = "LeatherSofa", pos = new Vector3(1.0f, 0.36f, 1.4f), size = new Vector3(2.6f, 0.72f, 1.0f), color = new Color(0.30f, 0.20f, 0.16f), smoothness = 0.55f });
            p.props.Add(new StagePropSpec { name = "CoffeeTable", pos = new Vector3(1.0f, 0.24f, 0.3f), size = new Vector3(1.6f, 0.48f, 0.8f), color = new Color(0.18f, 0.16f, 0.15f), smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "DiningTableLux", pos = new Vector3(-3.6f, 0.38f, 0.5f), size = new Vector3(2.2f, 0.76f, 1.1f), color = new Color(0.26f, 0.18f, 0.14f), smoothness = 0.6f });
            p.props.Add(new StagePropSpec { name = "WineCabinet", pos = new Vector3(-5.25f, 1.1f, -1.4f), size = new Vector3(0.45f, 2.2f, 1.4f), color = new Color(0.24f, 0.16f, 0.12f), smoothness = 0.55f });
            p.props.Add(new StagePropSpec { name = "KingBed", pos = new Vector3(-2.8f, 0.32f, -4.6f), size = new Vector3(2.2f, 0.64f, 2.2f), color = new Color(0.90f, 0.88f, 0.84f) });
            p.props.Add(new StagePropSpec { name = "DressRoomShelf", pos = new Vector3(4.9f, 1.1f, -4.6f), size = new Vector3(0.6f, 2.2f, 2.4f), color = new Color(0.72f, 0.66f, 0.58f) });
            p.props.Add(new StagePropSpec { name = "BathtubLux", pos = new Vector3(2.6f, 0.34f, -5.4f), size = new Vector3(1.5f, 0.68f, 0.9f), color = new Color(0.96f, 0.96f, 0.96f), smoothness = 0.9f });

            p.lights.Add(new StageLightSpec { pos = new Vector3(2.0f, 3.6f, 0.4f), color = new Color(1f, 0.94f, 0.80f), intensity = 14f, range = 18f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-3.4f, 2.6f, 0.6f), color = new Color(1f, 0.90f, 0.74f), intensity = 7f, range = 10f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-2.6f, 2.6f, -4.2f), color = new Color(1f, 0.92f, 0.80f), intensity = 7f, range = 10f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(3.0f, 2.6f, -4.2f), color = new Color(0.90f, 0.94f, 1f), intensity = 6f, range = 9f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(6.2f, 3.6f, 2.6f), yaw = -135f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-6.2f, 3.6f, -9.6f), yaw = 45f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(6.2f, 3.6f, -9.6f), yaw = 135f, range = 12f });
            return p;
        }

        // ============================================================
        // STAGE 5 · 대형 공장·창고 (350m²: 25.0m × 14.0m · 고내구 단단한 중량물 특화)
        // ============================================================
        private static StagePlan BuildFactory()
        {
            var p = new StagePlan
            {
                stage = 5, themeName = "대형 물류 창고 (350m² · 초고내구)", expandShell = true,
                minX = -12.5f, maxX = 12.5f, minZ = -10.5f, maxZ = 3.5f,
                ceilingHeight = 5.13f, // 2.7m × 1.9배
                wallColor = new Color(0.70f, 0.71f, 0.70f),
                floorColor = new Color(0.44f, 0.45f, 0.44f),
                accentColor = new Color(0.96f, 0.62f, 0.18f)
            };

            p.rooms.Add(new StageRoomSpec { name = "생산동 A", minX = -12.1f, maxX = -0.3f, minZ = -10.2f, maxZ = -3.4f, floorY = 0f, count = 23182 });
            p.rooms.Add(new StageRoomSpec { name = "생산동 B", minX = 0.3f, maxX = 12.1f, minZ = -10.2f, maxZ = -3.4f, floorY = 0f, count = 23182 });
            p.rooms.Add(new StageRoomSpec { name = "자재 창고", minX = -12.1f, maxX = -0.3f, minZ = -3.0f, maxZ = 3.2f, floorY = 0f, count = 21636 });
            p.rooms.Add(new StageRoomSpec { name = "사장실·비자금", minX = 0.3f, maxX = 12.1f, minZ = -3.0f, maxZ = 3.2f, floorY = 0f, count = 17000 });

            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = -3.2f, from = -12.5f, to = 12.5f, height = 5.4f,
                gapCenter = new[] { -6.0f, 6.0f }, gapWidth = new[] { 3.2f, 3.2f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 0f, from = -10.5f, to = -3.2f, height = 5.4f,
                gapCenter = new[] { -6.8f }, gapWidth = new[] { 2.8f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 0f, from = -3.2f, to = 3.5f, height = 5.4f,
                gapCenter = new[] { 0.4f }, gapWidth = new[] { 1.8f }, color = p.wallColor
            });

            // 생산 라인 2줄 + 컨베이어 + 기계
            for (int i = 0; i < 2; i++)
            {
                float z = -6.6f + i * 2.4f;
                p.props.Add(new StagePropSpec { name = "Conveyor", pos = new Vector3(-4.0f, 0.45f, z), size = new Vector3(6.4f, 0.9f, 0.8f), color = new Color(0.32f, 0.34f, 0.36f), metallic = 0.6f, smoothness = 0.5f });
                p.props.Add(new StagePropSpec { name = "Conveyor", pos = new Vector3(4.2f, 0.45f, z), size = new Vector3(6.4f, 0.9f, 0.8f), color = new Color(0.32f, 0.34f, 0.36f), metallic = 0.6f, smoothness = 0.5f });
            }
            p.props.Add(new StagePropSpec { name = "MachinePressA", pos = new Vector3(-6.6f, 1.35f, -3.9f), size = new Vector3(1.8f, 2.7f, 1.6f), color = new Color(0.42f, 0.46f, 0.40f), metallic = 0.4f });
            p.props.Add(new StagePropSpec { name = "MachinePressB", pos = new Vector3(6.6f, 1.35f, -3.9f), size = new Vector3(1.8f, 2.7f, 1.6f), color = new Color(0.42f, 0.46f, 0.40f), metallic = 0.4f });
            p.props.Add(new StagePropSpec { name = "CoolantTankA", pos = new Vector3(-7.2f, 1.6f, -7.6f), size = new Vector3(1.4f, 3.2f, 1.4f), kind = StagePropKind.Cylinder, color = new Color(0.66f, 0.52f, 0.30f), metallic = 0.5f });
            p.props.Add(new StagePropSpec { name = "CoolantTankB", pos = new Vector3(7.2f, 1.6f, -7.6f), size = new Vector3(1.4f, 3.2f, 1.4f), kind = StagePropKind.Cylinder, color = new Color(0.66f, 0.52f, 0.30f), metallic = 0.5f });
            // 자재 창고: 파렛트 더미
            for (int i = 0; i < 6; i++)
                p.props.Add(new StagePropSpec { name = "Pallet", pos = new Vector3(-6.6f + (i % 3) * 1.5f, 0.45f + (i / 3) * 0.9f, 1.6f), size = new Vector3(1.2f, 0.18f, 1.2f), color = new Color(0.62f, 0.50f, 0.34f) });
            // 사장실: 책상·금고·서류 캐비닛
            p.props.Add(new StagePropSpec { name = "BossDesk", pos = new Vector3(4.4f, 0.4f, 1.6f), size = new Vector3(2.0f, 0.8f, 1.0f), color = new Color(0.30f, 0.22f, 0.16f), smoothness = 0.6f });
            p.props.Add(new StagePropSpec { name = "BossChair", pos = new Vector3(4.4f, 0.45f, 2.5f), size = new Vector3(0.7f, 0.9f, 0.7f), color = new Color(0.20f, 0.18f, 0.18f) });
            p.props.Add(new StagePropSpec { name = "FloorSafe", pos = new Vector3(7.2f, 0.7f, -1.9f), size = new Vector3(1.2f, 1.4f, 1.2f), color = new Color(0.22f, 0.24f, 0.26f), metallic = 0.85f, smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "FileCabinet", pos = new Vector3(1.0f, 1.0f, 3.1f), size = new Vector3(0.8f, 2.0f, 0.6f), color = new Color(0.58f, 0.60f, 0.62f), metallic = 0.4f });
            // 천장 행거 조명 (공장 감성)
            for (int i = 0; i < 3; i++)
            {
                p.props.Add(new StagePropSpec { name = "HangingLamp", pos = new Vector3(-5.0f + i * 5.0f, 4.2f, -5.4f), size = new Vector3(0.5f, 0.35f, 0.5f), kind = StagePropKind.Cylinder, color = new Color(1f, 0.96f, 0.80f), emissive = true, collider = false });
            }

            p.lights.Add(new StageLightSpec { pos = new Vector3(-4.0f, 4.4f, -5.4f), color = new Color(0.96f, 0.97f, 0.90f), intensity = 12f, range = 18f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(4.0f, 4.4f, -5.4f), color = new Color(0.96f, 0.97f, 0.90f), intensity = 12f, range = 18f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-4.0f, 3.4f, 1.0f), color = new Color(0.94f, 0.92f, 0.84f), intensity = 9f, range = 14f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(4.0f, 3.0f, 1.0f), color = new Color(1f, 0.90f, 0.70f), intensity = 8f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-7.8f, 4.4f, -2.8f), yaw = -40f, range = 13f, halfAngle = 40f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(7.8f, 4.4f, -2.8f), yaw = 220f, range = 13f, halfAngle = 40f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(7.8f, 2.9f, 3.3f), yaw = 200f, range = 10f });
            return p;
        }

        // ============================================================
        // STAGE 6 · 백화점 (300m²: 20.0m × 15.0m · 전체 강화 + 명품 장물 폭발!)
        // ============================================================
        private static StagePlan BuildDepartmentStore()
        {
            var p = new StagePlan
            {
                stage = 6, themeName = "폐점 백화점 (300m² · 명품 노다지)", expandShell = true,
                minX = -10.0f, maxX = 10.0f, minZ = -13.2f, maxZ = 1.8f,
                ceilingHeight = 5.40f, // 2.7m × 2.0배
                wallColor = new Color(0.92f, 0.90f, 0.86f),
                floorColor = new Color(0.86f, 0.84f, 0.80f),
                accentColor = new Color(0.98f, 0.80f, 0.28f)
            };

            p.rooms.Add(new StageRoomSpec { name = "중앙 홀", minX = -4.6f, maxX = 4.6f, minZ = -8.4f, maxZ = 1.5f, floorY = 0f, count = 22000 });
            p.rooms.Add(new StageRoomSpec { name = "명품관", minX = 5.0f, maxX = 9.7f, minZ = -8.4f, maxZ = 1.5f, floorY = 0f, count = 17000 });
            p.rooms.Add(new StageRoomSpec { name = "푸드코트", minX = -9.7f, maxX = -5.0f, minZ = -8.4f, maxZ = 1.5f, floorY = 0f, count = 14000 });
            p.rooms.Add(new StageRoomSpec { name = "생활관·가전", minX = -9.7f, maxX = 9.7f, minZ = -12.9f, maxZ = -8.9f, floorY = 0f, count = 32000 });

            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = -4.8f, from = -8.6f, to = 1.8f, height = 5.0f,
                gapCenter = new[] { -3.0f }, gapWidth = new[] { 3.4f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 4.8f, from = -8.6f, to = 1.8f, height = 5.0f,
                gapCenter = new[] { -3.0f }, gapWidth = new[] { 3.4f }, color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = -8.6f, from = -10.0f, to = 10.0f, height = 5.0f,
                gapCenter = new[] { -7.2f, 7.2f }, gapWidth = new[] { 2.8f, 2.8f }, color = p.wallColor
            });

            // 중앙 홀: 대형 조형물 + 에스컬레이터 데코 + 진열대
            p.props.Add(new StagePropSpec { name = "HallMonument", pos = new Vector3(0f, 1.6f, -8.4f), size = new Vector3(1.8f, 3.2f, 1.8f), kind = StagePropKind.Cylinder, color = new Color(0.86f, 0.84f, 0.78f), smoothness = 0.8f });
            p.props.Add(new StagePropSpec { name = "HallMonumentCap", pos = new Vector3(0f, 3.4f, -8.4f), size = new Vector3(2.4f, 0.4f, 2.4f), kind = StagePropKind.Cylinder, color = new Color(0.86f, 0.68f, 0.22f), metallic = 0.9f, smoothness = 0.85f });
            p.props.Add(new StagePropSpec { name = "EscalatorBase", pos = new Vector3(0f, 0.55f, -4.4f), size = new Vector3(2.8f, 1.1f, 5.4f), color = new Color(0.60f, 0.62f, 0.64f), metallic = 0.7f, smoothness = 0.6f });
            p.props.Add(new StagePropSpec { name = "EscalatorRailL", pos = new Vector3(-1.5f, 1.4f, -4.4f), size = new Vector3(0.14f, 0.12f, 5.4f), euler = new Vector3(-14f, 0f, 0f), color = new Color(0.20f, 0.20f, 0.22f), smoothness = 0.8f, collider = false });
            p.props.Add(new StagePropSpec { name = "EscalatorRailR", pos = new Vector3(1.5f, 1.4f, -4.4f), size = new Vector3(0.14f, 0.12f, 5.4f), euler = new Vector3(-14f, 0f, 0f), color = new Color(0.20f, 0.20f, 0.22f), smoothness = 0.8f, collider = false });
            p.props.Add(new StagePropSpec { name = "CeilingLightPanel", pos = new Vector3(0f, 4.6f, -5.6f), size = new Vector3(11f, 0.08f, 1.2f), color = new Color(1f, 0.98f, 0.92f), emissive = true, collider = false });
            // 명품관: 진열장·마네킹
            for (int i = 0; i < 5; i++)
            {
                float z = -5.0f + i * 1.4f;
                p.props.Add(new StagePropSpec { name = "LuxuryCase", pos = new Vector3(6.6f, 0.55f, z), size = new Vector3(1.1f, 1.1f, 1.1f), color = new Color(1f, 0.98f, 0.94f), smoothness = 0.85f });
                p.props.Add(new StagePropSpec { name = "Mannequin", pos = new Vector3(5.2f, 0.85f, z), size = new Vector3(0.32f, 1.7f, 0.32f), kind = StagePropKind.Cylinder, color = new Color(0.90f, 0.88f, 0.84f), smoothness = 0.6f });
            }
            p.props.Add(new StagePropSpec { name = "LuxuryWallPanel", pos = new Vector3(7.85f, 2.0f, -2.2f), size = new Vector3(0.12f, 3.4f, 7.0f), color = new Color(0.36f, 0.22f, 0.18f), smoothness = 0.6f });
            // 푸드코트: 테이블·카운터
            for (int i = 0; i < 6; i++)
                p.props.Add(new StagePropSpec { name = "FoodTable", pos = new Vector3(-7.0f + (i % 3) * 1.4f, 0.4f, -4.2f + (i / 3) * 2.0f), size = new Vector3(1.0f, 0.8f, 1.0f), color = new Color(0.76f, 0.70f, 0.60f) });
            p.props.Add(new StagePropSpec { name = "FoodCounter", pos = new Vector3(-6.4f, 0.55f, 0.9f), size = new Vector3(2.4f, 1.1f, 0.9f), color = new Color(0.82f, 0.42f, 0.24f) });
            p.props.Add(new StagePropSpec { name = "FoodMenuBoard", pos = new Vector3(-7.85f, 2.4f, 0.9f), size = new Vector3(0.1f, 1.4f, 2.6f), color = new Color(0.10f, 0.10f, 0.12f), emissive = true });
            // 생활관: 가전 진열·박스
            for (int i = 0; i < 4; i++)
            {
                p.props.Add(new StagePropSpec { name = "ApplianceRow", pos = new Vector3(-5.6f + i * 3.6f, 0.75f, -9.55f), size = new Vector3(2.4f, 1.5f, 0.8f), color = new Color(0.70f, 0.72f, 0.74f), smoothness = 0.6f });
                p.props.Add(new StagePropSpec { name = "ApplianceRow", pos = new Vector3(-5.6f + i * 3.6f, 0.75f, -7.65f), size = new Vector3(2.4f, 1.5f, 0.8f), color = new Color(0.66f, 0.68f, 0.70f), smoothness = 0.6f });
            }
            p.props.Add(new StagePropSpec { name = "BulkStack", pos = new Vector3(3.2f, 0.9f, -8.6f), size = new Vector3(1.8f, 1.8f, 1.8f), color = new Color(0.74f, 0.62f, 0.44f) });

            p.lights.Add(new StageLightSpec { pos = new Vector3(0f, 4.4f, -1.0f), color = new Color(1f, 0.97f, 0.90f), intensity = 15f, range = 20f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(0f, 4.4f, -7.6f), color = new Color(1f, 0.97f, 0.90f), intensity = 13f, range = 18f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(6.2f, 3.8f, -2.0f), color = new Color(1f, 0.92f, 0.78f), intensity = 8f, range = 11f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-6.2f, 3.8f, -2.0f), color = new Color(1f, 0.92f, 0.78f), intensity = 8f, range = 11f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-7.8f, 4.4f, 1.6f), yaw = -35f, range = 13f, halfAngle = 40f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(7.8f, 4.4f, 1.6f), yaw = 215f, range = 13f, halfAngle = 40f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-7.8f, 4.4f, -6.9f), yaw = 35f, range = 13f, halfAngle = 40f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(7.8f, 4.4f, -6.9f), yaw = -35f, range = 13f, halfAngle = 40f });
            return p;
        }

        // ============================================================
        // STAGE 7 · 재벌 회장 대저택 (500m²: 25.0m × 20.0m · 양·단단함·오염·박스·보물 총출동!)
        // ============================================================
        private static StagePlan BuildMansion()
        {
            var p = new StagePlan
            {
                stage = 7, themeName = "재벌 회장 대저택 (500m² · 최종 총결산)", expandShell = true,
                minX = -12.5f, maxX = 12.5f, minZ = -16.0f, maxZ = 4.0f,
                ceilingHeight = 11.4f, // 2.7m × 2.1배 감각 다층 개방감
                wallColor = new Color(0.93f, 0.90f, 0.84f),
                floorColor = new Color(0.84f, 0.81f, 0.76f),
                accentColor = new Color(0.92f, 0.74f, 0.24f)
            };

            // 1F 대확장 (500m²) + 2F/3F 연결 구역
            p.rooms.Add(new StageRoomSpec { name = "1F 본관 대청", minX = -1.2f, maxX = 12.0f, minZ = -3.8f, maxZ = 3.7f, floorY = 0f, count = 24000 });
            p.rooms.Add(new StageRoomSpec { name = "1F 대형 차고", minX = -12.0f, maxX = -1.5f, minZ = 1.2f, maxZ = 3.7f, floorY = 0f, count = 11000 });
            p.rooms.Add(new StageRoomSpec { name = "1F 남관 대연회실", minX = -12.0f, maxX = 12.0f, minZ = -15.6f, maxZ = -4.4f, floorY = 0f, count = 22000 });
            p.rooms.Add(new StageRoomSpec { name = "2F 연회장", minX = -2.6f, maxX = 4.6f, minZ = -3.7f, maxZ = 3.7f, floorY = 3.11f, count = 28000 });
            p.rooms.Add(new StageRoomSpec { name = "2F 서재·집무실", minX = -4.7f, maxX = -3.05f, minZ = 0.9f, maxZ = 3.7f, floorY = 3.11f, count = 10000 });
            p.rooms.Add(new StageRoomSpec { name = "3F 비밀 금고", minX = -4.7f, maxX = -2.0f, minZ = -3.7f, maxZ = -1.2f, floorY = 6.11f, count = 12000 });
            p.rooms.Add(new StageRoomSpec { name = "3F 연구실·복도", minX = -4.7f, maxX = 2.5f, minZ = -1.0f, maxZ = 3.7f, floorY = 6.11f, count = 15000 });
            p.rooms.Add(new StageRoomSpec { name = "3F 랜딩", minX = 2.9f, maxX = 4.7f, minZ = 0.9f, maxZ = 3.7f, floorY = 6.11f, count = 4000 });

            // 1F 차고 벽 (벽 폭파 대상) — 계단(서남 x-3.9, 동남 x+3.9)과 겹치지 않는 위치
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = -1.35f, from = 1.2f, to = 3.7f, height = 2.8f,
                gapCenter = new[] { 2.5f }, gapWidth = new[] { 1.1f }, tag = "main", color = p.wallColor
            });
            p.walls.Add(new StageWallSpec
            {
                alongX = true, fixedCoord = 1.2f, from = -4.9f, to = -1.35f, height = 2.8f, tag = "main", color = p.wallColor
            });
            // 2F 서재 벽
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = -2.9f, from = 0.9f, to = 3.9f, height = 2.8f, baseY = 3.11f,
                gapCenter = new[] { 2.4f }, gapWidth = new[] { 1.1f }, tag = "main", color = p.wallColor
            });
            // 3F 연구실 랜딩 벽
            p.walls.Add(new StageWallSpec
            {
                alongX = false, fixedCoord = 2.8f, from = 0.9f, to = 3.9f, height = 2.8f, baseY = 6.11f,
                gapCenter = new[] { 2.2f }, gapWidth = new[] { 1.1f }, tag = "main", color = p.wallColor
            });

            // 1F 차고: 슈퍼카 + 공구 선반
            p.props.Add(new StagePropSpec { name = "SuperCarBody", pos = new Vector3(-3.4f, 0.55f, 2.4f), size = new Vector3(1.7f, 0.7f, 3.4f), color = new Color(0.72f, 0.12f, 0.12f), smoothness = 0.9f, metallic = 0.6f });
            p.props.Add(new StagePropSpec { name = "SuperCarCabin", pos = new Vector3(-3.4f, 1.02f, 2.6f), size = new Vector3(1.4f, 0.5f, 1.5f), color = new Color(0.10f, 0.12f, 0.16f), smoothness = 0.95f, metallic = 0.4f });
            for (int i = 0; i < 4; i++)
                p.props.Add(new StagePropSpec { name = "Wheel", pos = new Vector3(-4.2f + (i % 2) * 1.6f, 0.36f, 1.5f + (i / 2) * 2.0f), size = new Vector3(0.62f, 0.24f, 0.62f), kind = StagePropKind.Cylinder, euler = new Vector3(0f, 0f, 90f), color = new Color(0.10f, 0.10f, 0.10f) });
            p.props.Add(new StagePropSpec { name = "ToolShelf", pos = new Vector3(-4.8f, 1.1f, 1.45f), size = new Vector3(0.3f, 2.2f, 0.5f), color = new Color(0.34f, 0.30f, 0.26f), metallic = 0.5f });
            // 2F 서재: 책장 + 책상
            p.props.Add(new StagePropSpec { name = "Bookshelf", pos = new Vector3(-4.7f, 3.11f + 1.2f, 2.4f), size = new Vector3(0.35f, 2.4f, 2.2f), color = new Color(0.34f, 0.22f, 0.16f), smoothness = 0.4f });
            p.props.Add(new StagePropSpec { name = "BookshelfB", pos = new Vector3(-3.8f, 3.11f + 1.2f, 3.75f), size = new Vector3(1.6f, 2.4f, 0.32f), color = new Color(0.34f, 0.22f, 0.16f), smoothness = 0.4f });
            p.props.Add(new StagePropSpec { name = "StudyDesk", pos = new Vector3(-3.7f, 3.11f + 0.4f, 2.1f), size = new Vector3(1.4f, 0.8f, 0.8f), color = new Color(0.26f, 0.18f, 0.14f), smoothness = 0.55f });
            // 1F 본관 대청: 대형 계단 난간·샹들리에·기둥
            p.props.Add(new StagePropSpec { name = "GrandChandelier", pos = new Vector3(0.5f, 2.4f, 1.4f), size = new Vector3(1.8f, 1.4f, 1.8f), kind = StagePropKind.Cylinder, color = new Color(1f, 0.94f, 0.66f), emissive = true, collider = false });
            p.props.Add(new StagePropSpec { name = "GrandColumnA", pos = new Vector3(-4.7f, 1.4f, 1.8f), size = new Vector3(0.5f, 2.8f, 0.5f), kind = StagePropKind.Cylinder, color = new Color(0.94f, 0.92f, 0.88f), smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "GrandColumnB", pos = new Vector3(4.7f, 1.4f, 1.8f), size = new Vector3(0.5f, 2.8f, 0.5f), kind = StagePropKind.Cylinder, color = new Color(0.94f, 0.92f, 0.88f), smoothness = 0.7f });
            p.props.Add(new StagePropSpec { name = "GrandHallTable", pos = new Vector3(0.5f, 0.38f, 0.6f), size = new Vector3(2.6f, 0.76f, 1.2f), color = new Color(0.24f, 0.16f, 0.12f), smoothness = 0.65f });
            // 2F 연회장: 긴 연회 테이블·의자
            p.props.Add(new StagePropSpec { name = "BanquetTable", pos = new Vector3(1.2f, 0.38f, 0.2f), size = new Vector3(5.6f, 0.76f, 1.4f), color = new Color(0.86f, 0.82f, 0.74f) });
            for (int i = 0; i < 10; i++)
                p.props.Add(new StagePropSpec { name = "BanquetChair", pos = new Vector3(-1.4f + i * 0.62f, 3.11f + 0.23f, 1.3f), size = new Vector3(0.34f, 0.46f, 0.34f), color = new Color(0.48f, 0.10f, 0.12f) });
            p.props.Add(new StagePropSpec { name = "BanquetChandelier", pos = new Vector3(1.2f, 3.11f + 2.1f, 0.2f), size = new Vector3(1.6f, 1.1f, 1.6f), kind = StagePropKind.Cylinder, color = new Color(1f, 0.94f, 0.70f), emissive = true, collider = false });
            // 2F 집무실: 책상·서류 금고
            p.props.Add(new StagePropSpec { name = "OfficeSafe", pos = new Vector3(-4.2f, 3.11f + 0.7f, 3.4f), size = new Vector3(0.9f, 1.4f, 0.9f), color = new Color(0.20f, 0.22f, 0.24f), metallic = 0.85f });
            // 3F 비밀 금고: 금고문·금괴 더미·연구 장비
            p.props.Add(new StagePropSpec { name = "VaultDoor", pos = new Vector3(-4.7f, 6.11f + 1.2f, -3.75f), size = new Vector3(2.2f, 2.4f, 0.35f), color = new Color(0.30f, 0.32f, 0.34f), metallic = 0.9f, smoothness = 0.8f });
            p.props.Add(new StagePropSpec { name = "VaultGoldStack", pos = new Vector3(-4.2f, 6.11f + 0.35f, -3.2f), size = new Vector3(1.2f, 0.7f, 1.2f), color = new Color(0.98f, 0.80f, 0.24f), metallic = 0.9f, smoothness = 0.9f });
            p.props.Add(new StagePropSpec { name = "VaultGoldStackB", pos = new Vector3(-3.0f, 6.11f + 0.28f, -3.3f), size = new Vector3(0.9f, 0.55f, 0.9f), color = new Color(0.98f, 0.80f, 0.24f), metallic = 0.9f, smoothness = 0.9f });
            p.props.Add(new StagePropSpec { name = "ResearchConsole", pos = new Vector3(3.8f, 6.11f + 0.55f, 1.6f), size = new Vector3(1.4f, 1.1f, 0.9f), color = new Color(0.18f, 0.22f, 0.30f), smoothness = 0.7f, emissive = true });
            p.props.Add(new StagePropSpec { name = "CorePedestal", pos = new Vector3(3.8f, 6.11f + 0.9f, 3.0f), size = new Vector3(0.7f, 1.8f, 0.7f), kind = StagePropKind.Cylinder, color = new Color(0.30f, 0.34f, 0.40f), metallic = 0.7f });
            // 저택 정원: 현관 앞 생울타리 (문 밖 Z+)
            p.props.Add(new StagePropSpec { name = "GardenHedgeL", pos = new Vector3(-3.4f, 0.55f, 5.6f), size = new Vector3(5.0f, 1.1f, 0.8f), color = new Color(0.20f, 0.40f, 0.20f) });
            p.props.Add(new StagePropSpec { name = "GardenHedgeR", pos = new Vector3(3.6f, 0.55f, 5.6f), size = new Vector3(4.4f, 1.1f, 0.8f), color = new Color(0.20f, 0.40f, 0.20f) });
            p.props.Add(new StagePropSpec { name = "GardenFountain", pos = new Vector3(-6.6f, 0.6f, 6.4f), size = new Vector3(1.4f, 1.2f, 1.4f), kind = StagePropKind.Cylinder, color = new Color(0.80f, 0.80f, 0.82f), smoothness = 0.8f });

            p.lights.Add(new StageLightSpec { pos = new Vector3(0.5f, 2.5f, 1.2f), color = new Color(1f, 0.94f, 0.80f), intensity = 10f, range = 14f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(1.2f, 5.2f, 0.2f), color = new Color(1f, 0.94f, 0.82f), intensity = 9f, range = 13f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(-3.6f, 3.11f + 2.4f, 1.8f), color = new Color(1f, 0.92f, 0.78f), intensity = 6f, range = 8f });
            p.lights.Add(new StageLightSpec { pos = new Vector3(0f, 6.11f + 2.4f, 0f), color = new Color(0.86f, 0.90f, 1f), intensity = 7f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(4.7f, 2.7f, 3.6f), yaw = -135f, range = 10f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(-4.7f, 3.11f + 2.7f, -3.6f), yaw = 45f, range = 12f });
            p.cameras.Add(new StageCameraSpec { pos = new Vector3(4.6f, 6.11f + 2.7f, 3.6f), yaw = -135f, range = 10f });
            return p;
        }

        /// <summary>스테이지 7 전용: 설비/모듈 배치 좌표(테마 빌더와 매니저가 공유).</summary>
        public static readonly Vector3 MansionHallGather = new Vector3(0.6f, 0f, 1.0f);
        public static readonly Vector3 MansionTurboSpot = new Vector3(-2.0f, 0.06f, 2.2f);     // 차고 슈퍼카 옆
        public static readonly Vector3 MansionBlackCardSpot = new Vector3(-3.6f, 3.17f, 1.5f);  // 2F 서재 책상 옆
        public static readonly Vector3 MansionCoreSpot = new Vector3(3.8f, 6.17f, 2.4f);        // 3F 연구실 랜딩
        public static readonly Vector3 MansionVaultSpot = new Vector3(-3.4f, 6.17f, -2.8f);     // 3F 금고
    }
}
