using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>
    /// 실사풍 3D 키캡 (제품 사진 느낌).
    /// - 체리 프로파일 비슷한 키캡: 아래가 넓고, 윗면은 원통형으로 오목, 모서리 둥근 필렛
    /// - 기계식 스위치 위에 꽂혀 있음 (투명 상부 하우징 + 십자 축 + 하부 하우징)
    /// - 밝은 스튜디오 바닥, 부드러운 그림자, 윗면에 인쇄된 글자
    ///
    /// 모양·조명·재질을 전부 코드로 만들고, 전용 카메라로 찍은 화면을 UI(RawImage)에 보여 줍니다.
    /// Blender 등에서 만든 진짜 모델(.fbx)을 쓰고 싶으면 MakeCapMesh 대신 그 메시를 넣으면 됩니다.
    /// </summary>
    public partial class Keycap3D : MonoBehaviour
    {
        const int Layer = 31;          // 3D 키캡 전용 레이어
        const int LegendLayer = 30;    // 윗면 글자 텍스처를 만드는 전용 레이어

        // 키캡 치수 (1 = 키캡 아랫면 너비)
        const float CapH = 0.56f, CapTopW = 0.72f, CapTopD = 0.68f, TopShiftZ = 0.04f, Dish = 0.035f, Fillet = 0.07f;
        const float CapRestY = 0.36f;  // 스위치 위에 얹힌 높이
        const float PressDepth = 0.1f, PressTime = 0.12f, SpinTime = 0.7f;

        static readonly Color Studio = KeycapTier.Hex("#0E0F15");    // 어두운 쇼케이스 배경색
        static readonly Color FloorColor = KeycapTier.Hex("#2A2B33"); // 조명이 떨어지는 바닥
        static readonly float[] GrainByTier = { 0.5f, 0.15f, 1f, 0.3f, 0f, 0f, 0.8f, 0.35f, 0.2f, 0f, 0f, 0.05f, 0f, 0.1f, 0.05f, 0.1f };

        /// <summary>UI에 붙는 카드(둥근 사각형).</summary>
        public RectTransform Card { get; private set; }

        Camera cam, legendCam;
        Transform rig, cap, stem;
        MeshRenderer capRenderer;
        Material opaqueMat, glassMat, stemMat;
        RenderTexture rt, legendRT;
        Text legendText;
        float pressT, spinT, glow, shake;
        Vector3 camRest;
        // 누르는 느낌: 쑥 내려가서 잠깐 멈췄다가 살짝 튀어 오르며 돌아와요
        const float PressStretch = 2.2f, PressDepthBoost = 1.6f, PressMaxDepth = 0.26f;
        KeycapFX fx;
        KeycapBloom bloom;
        Texture2D[] surf; // 플라스틱/나무/금속 × (색, 요철, 거칠기)

        /// <summary>
        /// 키캡 단계별 재질 사진: 어떤 사진(0 플라스틱, 1 나무, 2 금속), 크기, 무늬 색 양, 요철 세기, 거칠기 차이.
        /// 젤리·레진·크리스탈·오로라·홀로그램(반투명)은 사진 없이 유리 재질.
        /// </summary>
        static readonly float[,] SurfaceByTier =
        {
            //  종류  크기  색    요철  거칠기
            { 0, 2.5f, 0.6f, 0.55f, 0.5f },  // 플라스틱
            { 0, 3.0f, 0.3f, 0.25f, 0.3f },  // ABS (매끈)
            { 0, 4.0f, 0.8f, 1.10f, 0.8f },  // PBT (오돌토돌)
            { 0, 3.0f, 0.4f, 0.35f, 0.4f },  // 더블샷
            { -1, 0, 0, 0, 0 },              // 젤리
            { -1, 0, 0, 0, 0 },              // 레진
            { 1, 1.9f, 1.0f, 0.45f, 0.7f },  // 우드
            { 2, 1.6f, 0.12f, 0.35f, 0.6f }, // 알루미늄 (헤어라인)
            { 2, 1.6f, 0.12f, 0.3f, 0.5f },  // 황동
            { -1, 0, 0, 0, 0 },              // 크리스탈
            { -1, 0, 0, 0, 0 },              // 오로라
            { 0, 3.0f, 0.15f, 0.15f, 0.25f }, // 네온 (매끈)
            { -1, 0, 0, 0, 0 },              // 홀로그램
            { 2, 1.6f, 0.2f, 0.2f, 0.3f },   // 은하수 (반짝이는 금속 가루)
            { 0, 3.0f, 0.1f, 0.1f, 0.15f },  // 흑요석 (아주 매끈)
            { 2, 1.8f, 0.15f, 0.25f, 0.3f }, // 전설의 아티산 (광택 금)
        };

        readonly List<Transform> heroRow = new List<Transform>();

        /// <summary>주변 부품(케이스, 옆 키캡)에 재질 사진 입히기. surf가 아직 없으면 나중에 다시.</summary>
        void ApplySurfaceTo(Material m, int tier) { pendingSurf.Add((m, tier)); }
        readonly List<(Material, int)> pendingSurf = new List<(Material, int)>();

        void ApplySurface(Material m, int tier)
        {
            int kind = tier >= 0 ? (int)SurfaceByTier[tier, 0] : -1;
            bool ok = kind >= 0 && surf != null && surf[kind * 3] != null && surf[kind * 3 + 1] != null && surf[kind * 3 + 2] != null;
            if (!ok)
            {
                m.SetFloat("_AlbedoAmount", 0); m.SetFloat("_NormalStrength", 0); m.SetFloat("_RoughAmount", 0);
                return;
            }
            m.SetTexture("_DetailAlbedo", surf[kind * 3]);
            m.SetTexture("_DetailNormal", surf[kind * 3 + 1]);
            m.SetTexture("_DetailRough", surf[kind * 3 + 2]);
            m.SetFloat("_DetailScale", SurfaceByTier[tier, 1]);
            m.SetFloat("_AlbedoAmount", SurfaceByTier[tier, 2]);
            m.SetFloat("_NormalStrength", SurfaceByTier[tier, 3]);
            m.SetFloat("_RoughAmount", SurfaceByTier[tier, 4]);
            m.SetFloat("_Grain", 0); // 진짜 사진이 있으면 가짜 질감은 끔
        }
        int tierIndex, curLevel;
        KeycapDof dof;
        Color baseColor;

        /// <summary>셰이더를 못 쓰는 환경이면 null (그때는 2D 키캡으로 대체).</summary>
        public static Keycap3D Create(RectTransform parent, Vector2 size)
        {
            var lit = Resources.Load<Shader>("KeycapLit");
            var glass = Resources.Load<Shader>("KeycapGlass");
            var blob = Resources.Load<Shader>("KeycapBlob");
            if (lit == null || glass == null || blob == null || !lit.isSupported || !glass.isSupported) return null;

            var root = new GameObject("Keycap3D");
            root.transform.position = new Vector3(0, -1000, 0); // 메인 카메라에서 멀리
            var k = root.AddComponent<Keycap3D>();
            k.Build(lit, glass, blob, parent, size);
            return k;
        }

        void Build(Shader lit, Shader glass, Shader blob, RectTransform parent, Vector2 size)
        {
            rig = transform;
            opaqueMat = new Material(lit);
            glassMat = new Material(glass);
            BuildLegendMaker();
            opaqueMat.SetTexture("_LegendTex", legendRT);
            glassMat.SetTexture("_LegendTex", legendRT);
            opaqueMat.SetFloat("_StencilRef", 1); // 주인공 키캡 표시 (오라 빛이 키캡을 덮지 않게)
            glassMat.SetFloat("_StencilRef", 1);

            // 스튜디오 바닥 (화면을 가득 채우는 큰 판)
            var floorMat = MakeMat(lit, FloorColor, 0, 0.62f); // 살짝 광택 있는 검은 무대
            NewPart("Floor", MakeQuad(60f), floorMat, rig);

            // 바닥에 닿는 부드러운 그림자
            var blobMat = new Material(blob);
            blobMat.SetTexture("_MainTex", MakeBlobTexture());
            blobMat.SetFloat("_Strength", 0.75f);
            var blobT = NewPart("ContactShadow", MakeQuad(1.7f), blobMat, rig);
            blobT.localPosition = new Vector3(0.05f, 0.202f, 0.08f);
            blobT.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 키보드: 금속 케이스 + 주변 키캡 (진짜 키보드 위에 있는 것처럼, 카메라 심도로 흐리게)
            var caseMat = MakeMat(lit, KeycapTier.Hex("#3A3D46"), 0.85f, 0.55f);
            var kbCase = NewPart("KeyboardCase", MakeCapMesh(6.6f, 5.2f, 0.25f, 6.6f, 5.2f, 0.25f, 0.34f, 0f, 0f, 0.05f, false), caseMat, rig);
            kbCase.localPosition = new Vector3(0, -0.14f, 1.95f); // 윗판 높이 0.2 (스위치 아랫부분은 판 속에), 앞 모서리는 주인공 바로 앞
            ApplySurfaceTo(caseMat, 7); // 알루미늄 헤어라인
            var neighbourMat = MakeMat(lit, KeycapTier.Hex("#2E3038"), 0f, 0.25f); // 검은 PBT 키캡
            ApplySurfaceTo(neighbourMat, 2);
            var nMesh = MakeCapMesh(1f, 1f, 0.12f, CapTopW, CapTopD, 0.16f, CapH, Dish, TopShiftZ, Fillet, true);
            float[] rowZ = { 0f, 1.06f, 2.12f, 3.18f };   // 주인공은 맨 앞줄 (카메라를 가리지 않게)
            float[] rowShift = { 0f, -0.25f, -0.5f, -0.75f }; // 실제 키보드처럼 줄마다 엇갈림
            for (int r = 0; r < rowZ.Length; r++)
                for (int c = -3; c <= 3; c++)
                {
                    if (r == 0 && c == 0) continue; // 가운데는 주인공 키캡 자리
                    float x = c * 1.06f + rowShift[r];
                    if (Mathf.Abs(x) > 3.2f) continue;
                    var nb = NewPart("Neighbour", nMesh, neighbourMat, rig);
                    nb.localPosition = new Vector3(x, CapRestY, rowZ[r]);
                    if (r == 0) heroRow.Add(nb);
                }

            // 기계식 스위치: 하부 하우징(불투명) + 상부 하우징(투명) + 십자 축
            var housingMat = MakeMat(lit, KeycapTier.Hex("#2A2A2E"), 0, 0.45f);
            NewPart("SwitchBottom", MakeCapMesh(0.78f, 0.78f, 0.06f, 0.76f, 0.76f, 0.06f, 0.2f, 0f, 0f, 0.015f, false), housingMat, rig);
            var topHousingMat = MakeMat(glass, new Color(0.95f, 0.97f, 1f, 0.35f), 0, 0.95f);
            var topHousing = NewPart("SwitchTop", MakeCapMesh(0.74f, 0.74f, 0.08f, 0.56f, 0.6f, 0.1f, 0.2f, 0f, 0f, 0.03f, false), topHousingMat, rig);
            topHousing.localPosition = new Vector3(0, 0.2f, 0);
            stemMat = MakeMat(lit, Color.red, 0, 0.55f);
            var stemRoot = new GameObject("Stem") { layer = Layer }.transform;
            stemRoot.SetParent(rig, false);
            NewPart("StemX", MakeCapMesh(0.26f, 0.07f, 0.01f, 0.26f, 0.07f, 0.01f, 0.22f, 0f, 0f, 0f, false), stemMat, stemRoot);
            NewPart("StemZ", MakeCapMesh(0.07f, 0.26f, 0.01f, 0.07f, 0.26f, 0.01f, 0.22f, 0f, 0f, 0f, false), stemMat, stemRoot);
            stemRoot.localPosition = new Vector3(0, 0.28f, 0);
            stem = stemRoot;

            // 키캡
            cap = NewPart("Cap", MakeCapMesh(1f, 1f, 0.12f, CapTopW, CapTopD, 0.16f, CapH, Dish, TopShiftZ, Fillet, true), opaqueMat, rig);
            capRenderer = cap.GetComponent<MeshRenderer>();

            // 카메라: 살짝 위 앞에서 내려다보는 제품 사진 구도
            var camGo = new GameObject("Keycap3D_Camera") { layer = Layer };
            camGo.transform.SetParent(rig, false);
            camGo.transform.localPosition = new Vector3(0, 2.1f, -3.5f); // 효과가 보이도록 살짝 뒤로
            camGo.transform.LookAt(rig.position + new Vector3(0, 0.5f, 0.1f));
            cam = camGo.AddComponent<Camera>();
            camRest = camGo.transform.localPosition;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Studio;
            cam.cullingMask = 1 << Layer;
            cam.fieldOfView = 28;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            int w = 1024, h = Mathf.RoundToInt(1024 * size.y / size.x);
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8, name = "Keycap3D_RT" };
            rt.Create();
            cam.targetTexture = rt;

            // 빛 번짐(블룸): 밝기 1을 넘는 빛을 담을 수 있는 폰에서만 켬
            bool bloomOk = KeycapBloom.DeviceCanBloom();
            cam.allowHDR = bloomOk;
            dof = KeycapDof.Attach(cam); // 아웃포커스 (블룸보다 먼저)
            if (bloomOk) bloom = KeycapBloom.Attach(cam);

            // 조명: 진열장처럼 위에서 내리쬐는 스포트라이트(그림자) + 양옆 뒤에서 테두리를 살리는 빛
            var spotGo = new GameObject("Keycap3D_Spot") { layer = Layer };
            spotGo.transform.SetParent(rig, false);
            spotGo.transform.localPosition = new Vector3(-1.3f, 4.2f, -1.6f);
            spotGo.transform.LookAt(rig.position + new Vector3(0, 0.3f, 0.1f));
            var key = spotGo.AddComponent<Light>();
            key.type = LightType.Spot;
            key.spotAngle = 46f;
            key.innerSpotAngle = 20f;
            key.range = 12f;
            key.intensity = 2.6f;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.cullingMask = 1 << Layer;
            key.renderMode = LightRenderMode.ForcePixel;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.75f;
            key.shadowResolution = UnityEngine.Rendering.LightShadowResolution.VeryHigh;
            key.shadowBias = 0.02f;
            key.shadowNormalBias = 0.25f;
            AddLight(new Vector3(18, 150, 0), new Color(0.75f, 0.85f, 1f), 0.55f);   // 오른쪽 뒤 (차가운 테두리)
            AddLight(new Vector3(18, -150, 0), new Color(1f, 0.9f, 0.8f), 0.4f);    // 왼쪽 뒤 (따뜻한 테두리)
            AddLight(new Vector3(35, -10, 0), Color.white, 0.18f);                    // 앞쪽 약한 채움 빛
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 12f);
            QualitySettings.pixelLightCount = Mathf.Max(QualitySettings.pixelLightCount, 4);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.3f, 0.31f, 0.35f);
            RenderSettings.ambientEquatorColor = new Color(0.2f, 0.2f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.1f, 0.1f, 0.11f);
            // 반사: 실제 사진 스튜디오를 360도로 찍은 HDRI (금속·유리·광택 플라스틱에 진짜 같은 반사)
            var hdri = Resources.Load<Cubemap>("Surfaces/StudioHDRI");
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = hdri != null ? (Texture)hdri : MakeEnvironment();
            RenderSettings.reflectionIntensity = hdri != null ? 0.7f : 1f;

            // 실제 재질 사진 (없으면 예전처럼 단색)
            surf = new[]
            {
                Resources.Load<Texture2D>("Surfaces/Plastic_Color"), Resources.Load<Texture2D>("Surfaces/Plastic_Normal"), Resources.Load<Texture2D>("Surfaces/Plastic_Rough"),
                Resources.Load<Texture2D>("Surfaces/Wood_Color"), Resources.Load<Texture2D>("Surfaces/Wood_Normal"), Resources.Load<Texture2D>("Surfaces/Wood_Rough"),
                Resources.Load<Texture2D>("Surfaces/Metal_Color"), Resources.Load<Texture2D>("Surfaces/Metal_Normal"), Resources.Load<Texture2D>("Surfaces/Metal_Rough"),
            };

            foreach (var (pm, pt) in pendingSurf) ApplySurface(pm, pt);
            if (opaqueMat.HasProperty("_Grain")) foreach (var (pm, _) in pendingSurf) pm.SetFloat("_Grain", 0.3f);

            // UI 카드: 둥근 사진 액자 안에 3D 화면
            var card = UI.Img(parent, Studio, true, 2.5f);
            card.raycastTarget = false;
            card.gameObject.name = "Keycap3D_Card";
            UI.Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            card.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            Card = card.rectTransform;

            var img = UI.Rect("View", Card).gameObject.AddComponent<RawImage>();
            img.texture = rt;
            img.raycastTarget = false;
            UI.Stretch(img.rectTransform);

            // 사진처럼 가장자리를 살짝 어둡게 (비네팅)
            var vignette = UI.Rect("Vignette", Card).gameObject.AddComponent<RawImage>();
            vignette.texture = MakeVignette();
            vignette.raycastTarget = false;
            UI.Stretch(vignette.rectTransform);

            // 강화 단계별 효과 (후광, 불티, 링, 플라즈마 번개, 불꽃 오라)
            var additive = Resources.Load<Shader>("KeycapAdditive");
            if (additive != null && additive.isSupported) fx = KeycapFX.Create(rig, cam.transform, Layer, additive);
        }

        void OnDestroy()
        {
            if (rt != null) rt.Release();
            if (legendRT != null) legendRT.Release();
        }

        /// <summary>지금 키캡이 찍히는 화면 (다른 창에서 같은 키캡을 보여 줄 때).</summary>
        public Texture Texture => rt;

        readonly Dictionary<long, Texture2D> snaps = new Dictionary<long, Texture2D>();

        /// <summary>
        /// 키캡 사진 한 장 (도감·키캡 트리 칸에 쓰는 진짜 3D 키캡). 같은 종류·단계는 한 번만 찍고 다시 써요.
        /// 찍는 동안만 잠깐 그 키캡으로 바꿨다가 원래대로 돌려놔요.
        /// </summary>
        public Texture2D Snapshot(int snapKind, int level, int px = 256)
        {
            bool showF = snapWithFriend && friendRoot != null;
            long key = ((long)snapKind << 32) | ((long)level << 12) | (uint)px;
            if (showF) key ^= ((long)(friendId * 4 + friendColor + 1)) << 48;
            if (snaps.TryGetValue(key, out var have) && have != null) return have;

            int oldKind = kind, oldLevel = curLevel;
            var oldPos = cam.transform.localPosition; var oldRot = cam.transform.localRotation;
            var oldTarget = cam.targetTexture;
            float oldFocus = dof != null ? dof.focus : 0f;
            bool fxOn = fx != null && fx.gameObject.activeSelf;
            var oldCapPos = cap.localPosition; var oldCapRot = cap.localRotation; var oldCapScale = cap.localScale;
            var oldStem = stem.localPosition;

            SetKind(snapKind);
            Set(level);
            if (fx != null) fx.gameObject.SetActive(false);
            if (friendRoot != null)
            {
                friendRoot.gameObject.SetActive(showF);
                friendRoot.localPosition = FriendBase; friendRoot.localRotation = Quaternion.identity; friendRoot.localScale = Vector3.one;
            }
            float sc = CapKinds.Shapes[snapKind][10];
            cap.localPosition = new Vector3(0, CapRestY, 0);
            cap.localRotation = Quaternion.Euler(0, -14f, 0);
            cap.localScale = Vector3.one * sc;
            stem.localPosition = new Vector3(0, 0.28f, 0);
            var mat = capRenderer.sharedMaterial;
            mat.SetColor("_EmissionColor", baseColor * glow * 0.85f);

            float far = Mathf.Max(1f, CapKinds.Shapes[snapKind][0] * sc * 0.85f); // 넓은 키캡은 조금 멀리서
            if (showF) far *= 0.92f;
            var target = rig.position + new Vector3(0, showF ? 0.78f : 0.5f, 0.05f);
            cam.transform.position = target + new Vector3(0, 1.25f, -2.45f) * far;
            cam.transform.LookAt(target);
            if (dof != null) dof.focus = Vector3.Distance(cam.transform.position, target);

            var tmp = RenderTexture.GetTemporary(px, px, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            cam.targetTexture = tmp;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = tmp;
            var tex = new Texture2D(px, px, TextureFormat.RGB24, false) { name = "KeycapSnap", wrapMode = TextureWrapMode.Clamp };
            tex.ReadPixels(new Rect(0, 0, px, px), 0, 0);
            tex.Apply(false, true);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(tmp);

            // 원래대로
            cam.targetTexture = oldTarget;
            cam.transform.localPosition = oldPos; cam.transform.localRotation = oldRot;
            if (dof != null) dof.focus = oldFocus;
            if (fx != null) fx.gameObject.SetActive(fxOn);
            if (friendRoot != null) friendRoot.gameObject.SetActive(true);
            cap.localPosition = oldCapPos; cap.localRotation = oldCapRot; cap.localScale = oldCapScale;
            stem.localPosition = oldStem;
            SetKind(oldKind);
            Set(oldLevel);

            snaps[key] = tex;
            return tex;
        }

        public void Set(int level)
        {
            tierIndex = KeycapData.TierIndex(level);
            curLevel = level;
            skin = CapSkins.Get(kind, level); // 키캡 종류마다 다른 강화 모습
            bool glassy = skin.Alpha < 0.99f;

            var m = glassy ? glassMat : opaqueMat;
            capRenderer.sharedMaterial = m;
            capRenderer.shadowCastingMode = glassy
                ? UnityEngine.Rendering.ShadowCastingMode.Off
                : UnityEngine.Rendering.ShadowCastingMode.On;
            baseColor = skin.Top;
            baseColor.a = skin.Alpha;
            m.SetColor("_Color", baseColor);
            m.SetFloat("_Metallic", skin.Metallic);
            m.SetFloat("_Glossiness", skin.Smooth);
            m.SetColor("_LegendColor", skin.Text);
            if (m.HasProperty("_Grain")) m.SetFloat("_Grain", skin.Surf >= 0 ? GrainByTier[skin.Surf] : 0f);
            if (!glassy) ApplySurface(m, skin.Surf);
            glow = skin.Glow;

            RenderLegend(CapKinds.Legends[kind] ?? skin.Name);
            if (fx != null) fx.SetFlair(level, skin.Top); // 높은 단계일수록 화려하게
        }

        /// <summary>결과를 기다리는 두근두근 (0~1): 키캡이 하얗게 달아오르고 뒤가 밝아져요.</summary>
        public void SetCharge(float k)
        {
            charge = k;
            if (fx != null) fx.Charge = k;
        }
        float charge;

        CapSkin skin;
        float wobT = 99f, flashT;

        int kind;
        readonly Mesh[] kindMeshes = new Mesh[CapKinds.Count];

        /// <summary>키캡 종류에 따라 모양을 바꿔요 (모양 = 종류, 색·재질 = 강화 단계). 다음 Set 때 색·글자도 반영.</summary>
        public void SetKind(int k)
        {
            if (k < 0 || k >= CapKinds.Count) k = 0;
            kind = k;
            var s = CapKinds.Shapes[k];
            if (kindMeshes[k] == null)
                kindMeshes[k] = MakeCapMesh(s[0], s[1], s[2], s[3], s[4], s[5], s[6], s[7], s[8], s[9], true);
            cap.GetComponent<MeshFilter>().sharedMesh = kindMeshes[k];
            cap.localScale = Vector3.one * s[10];
            float half = s[0] * s[10] / 2f; // 주인공 키캡 반 너비 (스페이스바는 넓어서 옆 키를 밀어냄)
            foreach (var nb in heroRow)
            {
                int c = Mathf.RoundToInt(nb.localPosition.x / 1.06f);
                if (c == 0) continue;
                float x = Mathf.Sign(c) * (Mathf.Max(1.06f, half + 0.56f) + (Mathf.Abs(c) - 1) * 1.06f);
                nb.localPosition = new Vector3(x, CapRestY, 0f);
                nb.gameObject.SetActive(Mathf.Abs(x) < 3.4f);
            }
        }

        /// <summary>스위치 종류에 따라 십자 축 색이 바뀜 (적축/갈축/청축).</summary>
        public void SetSwitch(SwitchType type)
        {
            string hex = type == SwitchType.Red ? "#E2363F" : type == SwitchType.Brown ? "#8A5A35" : "#2F6FD8";
            stemMat.SetColor("_Color", KeycapTier.Hex(hex));
        }

        public void Press()
        {
            var p = CapSkins.Press[kind];
            pressT = p.Time * PressStretch; wobT = 0f; flashT = p.Flash > 0 ? 0.18f : 0f;
        }
        /// <summary>누름 진행(0~1) → 눌린 정도. 0.15까지 쑥 내려가고, 0.3까지 꾹 머물고, 살짝 튀어 오르며 돌아와요.</summary>
        static float PressCurve(float u)
        {
            if (u >= 1f) return 0f;
            if (u < 0.15f) return Mathf.SmoothStep(0, 1, u / 0.15f);
            if (u < 0.3f) return 1f;
            float v = (u - 0.3f) / 0.7f - 1f; // -1 → 0
            const float c1 = 1.2f, c3 = c1 + 1f;
            return -(c3 * v * v * v + c1 * v * v); // 1 → 살짝 위로 (-0.07) → 0
        }
        public void Spin() { spinT = SpinTime; if (fx != null) fx.Pulse(); }

        /// <summary>키캡 주위에 보일 오라 (-1 = 안 보임).</summary>
        public void SetAura(int aura, int level) { if (fx != null) fx.SetAura(aura, level); }

        /// <summary>강화 중 덜덜 떨림 세기 (0이면 멈춤).</summary>
        public void SetShake(float amount) => shake = amount;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            var ps = CapSkins.Press[kind];
            pressT = Mathf.Max(0, pressT - dt);
            spinT = Mathf.Max(0, spinT - dt);
            wobT += dt;
            flashT = Mathf.Max(0, flashT - dt);

            float pressLen = ps.Time * PressStretch;
            float press = PressCurve(pressLen > 0 && pressT > 0 ? 1f - pressT / pressLen : 1f);
            float down = Mathf.Max(0, press);
            float depth = Mathf.Min(ps.Depth * PressDepthBoost, PressMaxDepth);
            // 출렁임: 눌렀다 놓으면 몇 번 통통 튀다가 멈춰요 (말랑·고양이 발·공룡)
            float wob = ps.WobFreq > 0 ? Mathf.Exp(-wobT * ps.WobDecay) * Mathf.Sin(wobT * ps.WobFreq * 2 * Mathf.PI) : 0;
            float sq = ps.Squash * (down + 0.6f * wob);
            float baseScale = CapKinds.Shapes[kind][10];
            cap.localScale = new Vector3(baseScale * (1 + sq * 0.35f), baseScale * (1 - sq), baseScale * (1 + sq * 0.35f));

            var pos = new Vector3(0, CapRestY - depth * press, 0);
            if (shake > 0) pos += new Vector3(Random.Range(-shake, shake), Random.Range(0, shake * 0.5f), Random.Range(-shake, shake));
            if (ps.Jitter > 0 && wobT < 0.2f) pos += new Vector3(Random.Range(-ps.Jitter, ps.Jitter), 0, Random.Range(-ps.Jitter, ps.Jitter) * 0.5f);
            cap.localPosition = pos;
            stem.localPosition = new Vector3(0, 0.28f - depth * down, 0);
            // 화면도 살짝 '쿵': 카메라가 조금 내려가고 사진 액자가 살짝 작아졌다 돌아와요
            cam.transform.localPosition = camRest + new Vector3(0, -0.03f * down, 0.02f * down);
            Card.localScale = Vector3.one * (1f - 0.015f * down);

            float yaw = Mathf.Sin(Time.time * 0.8f) * 2.5f;
            if (spinT > 0)
            {
                // 키보드에서 쏙 뽑혀 올라와 한 바퀴 돌고 다시 끼워져요 (옆 키캡과 부딪히지 않게)
                float k = 1f - spinT / SpinTime;
                float up = Mathf.SmoothStep(0, 1, k / 0.22f) * (1f - Mathf.SmoothStep(0, 1, (k - 0.78f) / 0.22f));
                pos.y += up * 0.72f;
                cap.localPosition = pos;
                float sk = Mathf.Clamp01((k - 0.18f) / 0.64f);
                yaw += 360f * (1f - (1f - sk) * (1f - sk));
            }
            float tilt = ps.Tilt * down; // 타자기: 앞으로 '탁' / 스페이스바: 옆으로 덜컹
            cap.localRotation = ps.Tilt < 0 ? Quaternion.Euler(0, yaw, tilt) : Quaternion.Euler(tilt, yaw, 0);

            var m = capRenderer.sharedMaterial;
            var col = baseColor;
            float t = Time.time;
            Color Hue(float h, float s) { var c = Color.HSVToRGB(Mathf.Repeat(h, 1f), s, 1f); c.a = baseColor.a; return c; }
            switch (skin.Anim)
            {
                case 1: col = Hue(0.47f + 0.43f * (0.5f + 0.5f * Mathf.Sin(t * 0.5f)), 0.6f); break; // 오로라
                case 2: col = Hue(t * 0.25f, 0.5f); break;                                          // 홀로그램
                case 3: col = Hue(t * 0.5f, 0.95f); break;                                          // RGB: 쨍한 색이 빙글빙글
                case 4: // 글리치: 가끔 지지직 색이 튐
                    if (Mathf.Repeat(t * 7.3f, 1f) < 0.12f) col = Hue(Mathf.Floor(t * 13f) * 0.37f, 0.9f);
                    break;
                case 5: col = Color.Lerp(baseColor, Hue(t * 0.12f, 0.35f), 0.6f); col.a = baseColor.a; break; // 파스텔
                case 6: col = Color.Lerp(KeycapTier.Hex("#FF7A3C"), KeycapTier.Hex("#B23CFF"), 0.5f + 0.5f * Mathf.Sin(t * 0.7f)); col.a = baseColor.a; break; // 노을
                case 7: col = Color.Lerp(baseColor, Color.white, 0.25f * Mathf.Max(0, Mathf.Sin(t * 2.2f))); break; // 금빛 반짝
                case 8: col = Mathf.Repeat(t * 5f, 1f) < 0.5f ? Hue(t * 0.9f, 1f) : Hue(Mathf.Floor(t * 9f) * 0.29f, 1f); break; // 오류 무지개
            }
            if (skin.Anim != 0) m.SetColor("_Color", col);
            float pulse = 0.75f + 0.25f * Mathf.Sin(t * 3f);
            float flash = ps.Flash * (flashT / 0.18f); // 게이밍·유리 등: 누르면 빛이 번쩍
            m.SetColor("_EmissionColor", col * (glow * pulse + flash * (0.25f + glow)) + Color.white * (charge * 0.55f));
            UpdateFriend(dt);
        }

        // ───────────────────────── 윗면 글자 ─────────────────────────

        /// <summary>글자를 텍스처로 찍어서 키캡 윗면에 '인쇄'합니다 (곡면을 따라 휘어 보임).</summary>
        void BuildLegendMaker()
        {
            legendRT = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32) { name = "Keycap3D_Legend", wrapMode = TextureWrapMode.Clamp };
            legendRT.Create();

            var root = new GameObject("LegendMaker") { layer = LegendLayer };
            root.transform.SetParent(rig, false);
            root.transform.localPosition = new Vector3(0, 0, 500);

            var canvasGo = new GameObject("LegendCanvas", typeof(RectTransform), typeof(Canvas)) { layer = LegendLayer };
            canvasGo.transform.SetParent(root.transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var crt = (RectTransform)canvasGo.transform;
            crt.sizeDelta = new Vector2(200, 200);
            crt.localScale = Vector3.one * 0.01f; // 2 x 2 월드 크기

            legendText = UI.Label(crt, "", 64, Color.white);
            legendText.gameObject.layer = LegendLayer;
            UI.Anchors(legendText.rectTransform, 0.12f, 0.2f, 0.88f, 0.8f);
            UI.BestFit(legendText, 10);

            var camGo = new GameObject("LegendCam") { layer = LegendLayer };
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(0, 0, -5);
            legendCam = camGo.AddComponent<Camera>();
            legendCam.orthographic = true;
            legendCam.orthographicSize = 1f;
            legendCam.clearFlags = CameraClearFlags.SolidColor;
            legendCam.backgroundColor = new Color(0, 0, 0, 0);
            legendCam.cullingMask = 1 << LegendLayer;
            legendCam.targetTexture = legendRT;
            legendCam.enabled = false; // 글자가 바뀔 때만 찍음
        }

        void RenderLegend(string text)
        {
            legendText.text = text;
            Canvas.ForceUpdateCanvases();
            legendCam.Render();
        }

        // ───────────────────────── 만들기 도우미 ─────────────────────────

        static Material MakeMat(Shader s, Color c, float metallic, float smooth)
        {
            var m = new Material(s);
            m.SetColor("_Color", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smooth);
            return m;
        }

        Transform NewPart(string name, Mesh mesh, Material mat, Transform parent)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
            return go.transform;
        }

        Light AddLight(Vector3 euler, Color color, float intensity)
        {
            var go = new GameObject("Keycap3D_Light") { layer = Layer };
            go.transform.SetParent(rig, false);
            go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.cullingMask = 1 << Layer;
            l.shadows = LightShadows.None;
            return l;
        }

        static Mesh MakeQuad(float size)
        {
            float h = size / 2;
            var m = new Mesh { name = "Quad" };
            m.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            SetTangents(m);
            return m;
        }

        /// <summary>
        /// 키캡/하우징 모양 메시.
        /// 아래(bw×bd) → 위(tw×td)로 좁아지고, 위 모서리는 둥근 필렛,
        /// withDish면 윗면이 원통형으로 오목하고 윗면에 글자용 UV가 들어갑니다.
        /// </summary>
        static Mesh MakeCapMesh(float bw, float bd, float br, float tw, float td, float tr,
            float height, float dish, float topZ, float fillet, bool withDish)
        {
            const int seg = 14; // 모서리 둥글기 (높을수록 매끈)
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float halfTop = tw / 2;

            float DishAt(float x) => withDish ? dish * (1 - Mathf.Clamp01((x / halfTop) * (x / halfTop))) : 0f;

            // 옆면 링: 아래 → 약간 볼록한 허리 → 필렛(5단) → 윗면 테두리
            var rings = new List<Vector3[]>();
            rings.Add(Outline(bw, bd, br, 0f, 0f, seg));
            // 옆면: 진짜 키캡처럼 곧게 좁아지다 살짝 오목 (예전엔 허리가 볼록해서 장난감 같았음)
            float wallTop = height - fillet;
            for (int j = 1; j <= 5; j++)
            {
                float k = j / 6f;
                float y = wallTop * k;
                float kk = y / height;
                float cave = -0.01f * Mathf.Sin(k * Mathf.PI); // 아주 살짝 오목
                rings.Add(Outline(Mathf.Lerp(bw, tw, kk) + cave, Mathf.Lerp(bd, td, kk) + cave, Mathf.Lerp(br, tr, kk), y, topZ * kk, seg));
            }
            const int F = 7;
            for (int j = 0; j <= F; j++)
            {
                float th = j / (float)F * Mathf.PI * 0.5f;
                float off = fillet * Mathf.Cos(th);
                float y = height - fillet + fillet * Mathf.Sin(th);
                var ring = Outline(tw + off * 2f, td + off * 2f, tr + off * 0.8f, y, topZ, seg);
                float t = Mathf.Sin(th); // 필렛 위쪽일수록 오목한 윗면을 따라감
                for (int i = 0; i < ring.Length; i++) ring[i].y -= DishAt(ring[i].x) * t;
                rings.Add(ring);
            }
            int n = rings[0].Length;
            foreach (var r in rings) { verts.AddRange(r); for (int i = 0; i < n; i++) uvs.Add(Vector2.zero); }
            for (int k = 0; k < rings.Count - 1; k++)
            {
                int a0 = k * n, b0 = (k + 1) * n;
                for (int i = 0; i < n; i++)
                {
                    int i1 = (i + 1) % n;
                    tris.Add(a0 + i); tris.Add(b0 + i); tris.Add(a0 + i1);
                    tris.Add(a0 + i1); tris.Add(b0 + i); tris.Add(b0 + i1);
                }
            }

            // 윗면 (가운데로 갈수록 오목)
            const int K = 12;
            var rim = rings[rings.Count - 1];
            var center = new Vector3(0, height, topZ);
            int start = verts.Count;
            for (int k = 0; k <= K; k++)
            {
                float s = (float)k / K;
                for (int i = 0; i < n; i++)
                {
                    var p = center + (rim[i] - center) * s;
                    p.y = height - DishAt(p.x);
                    verts.Add(p);
                    uvs.Add(withDish ? new Vector2(p.x / tw + 0.5f, (p.z - topZ) / td + 0.5f) : Vector2.zero);
                }
            }
            for (int k = 1; k <= K; k++)
            {
                int c0 = start + (k - 1) * n, o0 = start + k * n;
                for (int i = 0; i < n; i++)
                {
                    int i1 = (i + 1) % n;
                    tris.Add(o0 + i); tris.Add(c0 + i); tris.Add(o0 + i1);
                    tris.Add(o0 + i1); tris.Add(c0 + i); tris.Add(c0 + i1);
                }
            }

            var mesh = new Mesh { name = "KeycapMesh" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            SetTangents(mesh);
            return mesh;
        }

        /// <summary>노멀맵 계산에 필요한 접선(표면을 따라가는 방향)을 넣어 줌. 방향만 일정하면 충분.</summary>
        static void SetTangents(Mesh mesh)
        {
            var normals = mesh.normals;
            var tangents = new Vector4[normals.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                var n = normals[i];
                var refAxis = Mathf.Abs(n.y) < 0.95f ? Vector3.up : Vector3.right;
                var t = Vector3.Cross(refAxis, n).normalized;
                tangents[i] = new Vector4(t.x, t.y, t.z, 1f);
            }
            mesh.tangents = tangents;
        }

        static Vector3[] Outline(float w, float d, float r, float y, float z, int seg)
        {
            r = Mathf.Min(r, w / 2 - 0.001f, d / 2 - 0.001f);
            float hw = w / 2 - r, hd = d / 2 - r;
            var centers = new[] { new Vector2(hw, hd), new Vector2(-hw, hd), new Vector2(-hw, -hd), new Vector2(hw, -hd) };
            var pts = new Vector3[4 * (seg + 1)];
            int idx = 0;
            for (int c = 0; c < 4; c++)
            for (int i = 0; i <= seg; i++)
            {
                float a = (c * 90f + 90f * i / seg) * Mathf.Deg2Rad;
                pts[idx++] = new Vector3(centers[c].x + r * Mathf.Cos(a), y, centers[c].y + r * Mathf.Sin(a) + z);
            }
            return pts;
        }

        static Texture2D MakeBlobTexture()
        {
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                // 둥근 사각형 모양으로 퍼지는 그림자
                float u = Mathf.Abs((x + 0.5f) / s * 2 - 1), v = Mathf.Abs((y + 0.5f) / s * 2 - 1);
                float d = Mathf.Pow(Mathf.Pow(u, 4) + Mathf.Pow(v, 4), 0.25f);
                float a = Mathf.Clamp01(1 - Mathf.SmoothStep(0.35f, 1f, d));
                px[y * s + x] = new Color32(0, 0, 0, (byte)(a * a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeVignette()
        {
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                float d = Mathf.Sqrt(u * u + v * v) / 1.414f;
                float a = Mathf.SmoothStep(0.35f, 1f, d) * 0.55f;
                px[y * s + x] = new Color32(0, 0, 0, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>금속·유리 반사용 스튜디오 환경 (위쪽 큰 소프트박스, 아래는 바닥색).</summary>
        static Cubemap MakeEnvironment()
        {
            const int s = 64;
            var cube = new Cubemap(s, TextureFormat.RGBA32, false);
            var ground = new Color(0.07f, 0.07f, 0.08f); // 어두운 진열장: 검은 벽 + 밝은 조명판이 반사됨
            var wall = new Color(0.05f, 0.05f, 0.06f);
            var faces = new[]
            {
                CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY,
                CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ,
            };
            foreach (var f in faces)
            {
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                    Vector3 dir;
                    switch (f)
                    {
                        case CubemapFace.PositiveX: dir = new Vector3(1, -v, -u); break;
                        case CubemapFace.NegativeX: dir = new Vector3(-1, -v, u); break;
                        case CubemapFace.PositiveY: dir = new Vector3(u, 1, v); break;
                        case CubemapFace.NegativeY: dir = new Vector3(u, -1, -v); break;
                        case CubemapFace.PositiveZ: dir = new Vector3(u, -v, 1); break;
                        default: dir = new Vector3(-u, -v, -1); break;
                    }
                    dir.Normalize();
                    var c = dir.y < 0 ? Color.Lerp(wall, ground, -dir.y) : wall;
                    // 위쪽 큰 소프트박스 + 왼쪽 세로 스트립 조명
                    if (dir.y > 0.55f) c = Color.Lerp(c, Color.white, Mathf.SmoothStep(0.55f, 0.8f, dir.y));
                    if (dir.x < -0.75f && Mathf.Abs(dir.y) < 0.4f) c = Color.Lerp(c, Color.white, 0.8f);
                    if (dir.x > 0.8f && dir.y > -0.1f && dir.y < 0.3f) c = Color.Lerp(c, new Color(0.9f, 0.93f, 1f), 0.5f);
                    cube.SetPixel(f, x, y, c);
                }
            }
            cube.Apply();
            return cube;
        }
    }
}
