using System.Collections.Generic;
using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡 주위 오라 모양. 강화 단계가 아니라 **오라 창에서 고른 오라**를 보여줘요 (AuraData.cs).
    ///
    ///  은은한 후광   후광 + 바닥 빛        반짝이 불티  위로 떠오르는 불씨
    ///  플라즈마 번개 키캡에서 튀는 번개     에너지 링    바닥에서 도는 고리
    ///  빛 구슬       주위를 도는 구슬       그림자 오라  검보라 연기(불꽃)
    ///  눈꽃 오라     하얀 눈송이            별가루 오라  금빛 별가루 + 고리
    ///  물결 오라     바닥 물결 고리         황금 왕관    금빛 후광·고리·구슬
    ///  무지개 금빛   모든 효과 + 무지개 색
    /// 오라 레벨이 높을수록 크고 화려해져요.
    ///
    /// 강화 성공(Spin) 때는 바닥에 충격파가 퍼지고 후광이 번쩍해요.
    /// </summary>
    public class KeycapFX : MonoBehaviour
    {
        int layer;
        Transform rig, cam;
        Material haloMat, floorGlowMat, ringMat, shockMat, boltMat, sparkMat, flameMat, wispMat;
        Transform halo, floorGlow, ring, shock;
        Light fxLight;
        ParticleSystem sparks, flames;
        readonly List<Bolt> bolts = new List<Bolt>();
        readonly List<Transform> wisps = new List<Transform>();
        readonly List<TrailRenderer> wispTrails = new List<TrailRenderer>();

        // 강화 단계 꾸밈 (오라와 따로): 높은 단계일수록 반짝이·빛 알갱이·뒤쪽 빛줄기
        Material raysMat, rays2Mat, starMat, moteMat, flairGlowMat;
        Transform rays, rays2, flairGlow;
        ParticleSystem twinkles, motes;
        int flairLevel = -1;
        float flairRays, flairRays2, flairFloor;
        Color flairColor = Color.white;
        bool flairRainbow;

        /// <summary>결과를 기다리는 두근두근 (0~1): 키캡 뒤가 하얗게 차올라요.</summary>
        public float Charge;

        int styleKey = int.MinValue; // 지금 보이는 오라 (바뀔 때만 다시 설정)
        bool active, haloOn, rainbow;
        float haloGain = 1f;     // 후광이 주인공인 오라(은은한 후광·눈꽃)는 더 밝게
        float strength;          // 0~1, 오라 레벨에 따라
        int boltCount, wispCount;
        Color fxColor = Color.white;
        float shockT = -1f, flash;

        class Bolt
        {
            public LineRenderer outer, core;
            public float timer;
        }

        // 키캡 위치·크기 (Keycap3D 좌표계)
        const float CapTop = 0.9f, CapHalf = 0.5f;

        public static KeycapFX Create(Transform rig, Transform cam, int layer, Shader additive)
        {
            var go = new GameObject("KeycapFX") { layer = layer };
            go.transform.SetParent(rig, false);
            var fx = go.AddComponent<KeycapFX>();
            fx.Build(rig, cam, layer, additive);
            return fx;
        }

        void Build(Transform rigT, Transform camT, int lyr, Shader additive)
        {
            rig = rigT; cam = camT; layer = lyr;

            var glowTex = MakeRadial(128, 1.3f);
            var sparkTex = MakeRadial(64, 5f);
            var ringTex = MakeRing(256, 0.78f, 0.035f, true);
            var shockTex = MakeRing(256, 0.85f, 0.06f, false);
            var boltTex = MakeBoltTexture();

            haloMat = NewMat(additive, glowTex);
            floorGlowMat = NewMat(additive, glowTex);
            ringMat = NewMat(additive, ringTex);
            shockMat = NewMat(additive, shockTex);
            // 후광·바닥 빛·링·충격파는 옆 키캡에 가려지지 않게 (주인공 키캡 위에만 안 그려요)
            foreach (var m in new[] { haloMat, floorGlowMat, ringMat, shockMat })
            {
                m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                m.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.NotEqual);
            }
            boltMat = NewMat(additive, boltTex);
            sparkMat = NewMat(additive, sparkTex);
            flameMat = NewMat(additive, glowTex);
            wispMat = NewMat(additive, boltTex);

            // 후광: 키캡 뒤에서 카메라를 바라보는 큰 빛
            halo = Quad("Halo", haloMat, 1f, false);
            halo.localPosition = new Vector3(0, 0.55f, 0.45f);

            // 바닥에 번지는 빛
            floorGlow = Quad("FloorGlow", floorGlowMat, 1f, true);
            floorGlow.localPosition = new Vector3(0, 0.21f, 0.05f); // 키보드 판 위

            // 바닥 에너지 링
            ring = Quad("Ring", ringMat, 2.6f, true);
            ring.localPosition = new Vector3(0, 0.212f, 0.05f);

            // 강화 성공 충격파
            shock = Quad("Shock", shockMat, 1f, true);
            shock.localPosition = new Vector3(0, 0.214f, 0.05f);
            shock.gameObject.SetActive(false);

            // 키캡을 비추는 색 조명 (효과의 빛이 키캡과 바닥에 실제로 비치게)
            var lgo = new GameObject("FxLight") { layer = layer };
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = new Vector3(0, 1.35f, 1.1f); // 뒤쪽 위: 키캡 테두리와 바닥을 물들임
            fxLight = lgo.AddComponent<Light>();
            fxLight.type = LightType.Point;
            fxLight.range = 4f;
            fxLight.intensity = 0;
            fxLight.cullingMask = 1 << layer;
            fxLight.shadows = LightShadows.None;

            sparks = MakeSparks();
            flames = MakeFlames();
            BuildFlair(additive, glowTex);
        }

        // ───────────────────────── 강화 단계 꾸밈 ─────────────────────────

        void BuildFlair(Shader additive, Texture2D glowTex)
        {
            var raysTex = MakeRays(256, 12);
            raysMat = NewMat(additive, raysTex);
            rays2Mat = NewMat(additive, MakeRays(256, 7));
            starMat = NewMat(additive, MakeStar(64));
            moteMat = NewMat(additive, MakeRadial(32, 4f));
            flairGlowMat = NewMat(additive, glowTex);
            foreach (var m in new[] { raysMat, rays2Mat, flairGlowMat })
            {
                m.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                m.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.NotEqual);
            }
            // 키캡 뒤에서 천천히 도는 빛줄기 (+20부터, +25부터 두 겹)
            rays = Quad("FlairRays", raysMat, 1f, false);
            rays.localPosition = new Vector3(0, 0.6f, 0.5f);
            rays2 = Quad("FlairRays2", rays2Mat, 1f, false);
            rays2.localPosition = new Vector3(0, 0.6f, 0.52f);
            // 바닥에 번지는 단계 색 빛 (+15부터)
            flairGlow = Quad("FlairGlow", flairGlowMat, 1f, true);
            flairGlow.localPosition = new Vector3(0, 0.208f, 0.05f);
            rays.gameObject.SetActive(false);
            rays2.gameObject.SetActive(false);
            flairGlow.gameObject.SetActive(false);
            twinkles = MakeTwinkles();
            motes = MakeMotes();
        }

        /// <summary>
        /// 강화 단계에 맞춰 꾸밈을 바꿔요. +8 반짝이 → +15 빛 알갱이·바닥 빛 → +20 빛줄기 → +25 두 겹 빛줄기 → +30 무지개.
        /// color = 지금 키캡의 색 (밝게 바꿔서 써요).
        /// </summary>
        public void SetFlair(int level, Color color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            flairColor = Color.HSVToRGB(h, Mathf.Min(s, 0.65f), 1f);
            flairRainbow = level >= KeycapData.MaxLevel;
            if (level == flairLevel) { ApplyFlairColor(); return; }
            flairLevel = level;

            float twinkle = level < 8 ? 0f : level < 15 ? 4f + (level - 8) : level < 20 ? 12f + (level - 15) * 1.5f : level < 25 ? 20f + (level - 20) * 1.5f : level < 30 ? 30f + (level - 25) * 2f : 48f;
            float mote = level < 15 ? 0f : level < 20 ? 8f + (level - 15) * 2f : level < 25 ? 18f + (level - 20) * 2f : level < 30 ? 30f : 44f;
            flairFloor = level < 15 ? 0f : level < 20 ? 0.45f : level < 25 ? 0.65f : 0.85f;
            flairRays = level < 20 ? 0f : level < 25 ? 0.75f + (level - 20) * 0.06f : level < 30 ? 1.05f + (level - 25) * 0.04f : 1.4f;
            flairRays2 = level < 25 ? 0f : level < 30 ? 0.55f + (level - 25) * 0.05f : 0.9f;

            var te = twinkles.emission; te.rateOverTime = twinkle;
            var me = motes.emission; me.rateOverTime = mote;
            var tm = twinkles.main;
            tm.startSize = new ParticleSystem.MinMaxCurve(0.14f, Mathf.Lerp(0.24f, 0.42f, Mathf.InverseLerp(8, 30, level)));
            flairGlow.gameObject.SetActive(flairFloor > 0);
            rays.gameObject.SetActive(flairRays > 0);
            rays2.gameObject.SetActive(flairRays2 > 0);
            ApplyFlairColor();
        }

        void ApplyFlairColor()
        {
            var tm = twinkles.main;
            tm.startColor = new ParticleSystem.MinMaxGradient(Color.white, Color.Lerp(flairColor, Color.white, 0.3f));
            var mm = motes.main;
            mm.startColor = new ParticleSystem.MinMaxGradient(flairColor, Color.Lerp(flairColor, Color.white, 0.5f));
        }

        void UpdateFlair(float t)
        {
            if (flairRainbow)
            {
                flairColor = Color.HSVToRGB(Mathf.Repeat(t * 0.12f, 1f), 0.55f, 1f);
                ApplyFlairColor();
            }
            float breathe = 0.85f + 0.15f * Mathf.Sin(t * 1.7f);
            float charge = Charge;
            if (rays.gameObject.activeSelf || charge > 0.01f)
            {
                rays.gameObject.SetActive(true);
                rays.rotation = cam.rotation * Quaternion.Euler(0, 0, t * 9f);
                float size = 4.8f + 0.3f * Mathf.Sin(t * 1.3f) + charge * 1.2f;
                rays.localScale = new Vector3(size, size, 1);
                var c = Color.Lerp(flairColor, Color.white, charge);
                raysMat.SetColor("_Color", Glow(c, flairRays * breathe + charge * 0.6f));
                if (flairRays <= 0 && charge <= 0.01f) rays.gameObject.SetActive(false);
            }
            if (rays2.gameObject.activeSelf)
            {
                rays2.rotation = cam.rotation * Quaternion.Euler(0, 0, -t * 14f);
                float size = 4.2f + 0.35f * Mathf.Sin(t * 0.9f + 1f);
                rays2.localScale = new Vector3(size, size, 1);
                rays2Mat.SetColor("_Color", Glow(Color.Lerp(flairColor, Color.white, 0.3f), flairRays2 * breathe));
            }
            if (flairGlow.gameObject.activeSelf)
            {
                float s = 3.2f + 0.25f * Mathf.Sin(t * 2f);
                flairGlow.localScale = new Vector3(s, 1, s);
                flairGlowMat.SetColor("_Color", Glow(flairColor, flairFloor * breathe));
            }
        }

        ParticleSystem MakeTwinkles()
        {
            var go = new GameObject("Twinkles") { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.62f, 0.05f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startSpeed = 0f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.maxParticles = 120;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape; // 키캡을 둘러싼 껍질에서 반짝
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.85f;
            sh.radiusThickness = 0.35f;
            sh.scale = new Vector3(1.15f, 0.7f, 0.9f);
            var sz = ps.sizeOverLifetime; // 톡 커졌다 사라짐
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.25f, 1f), new Keyframe(1, 0)));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = starMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        ParticleSystem MakeMotes()
        {
            var go = new GameObject("Motes") { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.22f, 0.05f);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.maxParticles = 160;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape; // 키캡 둘레 바닥에서 천천히 떠올라요
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 2f;
            sh.radius = 1.05f;
            sh.radiusThickness = 0.35f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.9f, 0.2f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.8f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = moteMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        // ───────────────────────── 오라 모양 설정 ─────────────────────────

        /// <summary>
        /// 고른 오라의 모양으로 바꿔요 (aura = -1이면 아무것도 안 보임).
        /// 오라 레벨이 높을수록 조금 더 크고 화려해져요.
        /// </summary>
        public void SetAura(int aura, int auraLevel)
        {
            bool on = aura >= 0 && auraLevel > 0;
            int key = on ? aura * 100 + auraLevel : -1;
            if (key == styleKey) return;
            styleKey = key;
            active = on;

            float k = on ? Mathf.Clamp01((auraLevel - 1) / 9f) : 0f;
            bool haloV = false, floorV = false, ringV = false;
            float spark = 0f, flame = 0f;
            int bolt = 0, wisp = 0;
            rainbow = false;
            switch (on ? (AuraId)aura : (AuraId)(-1))
            {
                case AuraId.Halo: haloV = floorV = true; break;
                case AuraId.Ember: haloV = true; spark = Mathf.Lerp(20f, 45f, k); break;
                case AuraId.Bolt: haloV = true; bolt = 2 + Mathf.RoundToInt(k * 4); break;
                case AuraId.Ring: haloV = floorV = ringV = true; break;
                case AuraId.Orb: haloV = true; wisp = 2 + Mathf.RoundToInt(k * 2); break;
                case AuraId.Shadow: floorV = true; flame = Mathf.Lerp(25f, 45f, k); break;
                case AuraId.Snow: haloV = true; spark = Mathf.Lerp(20f, 40f, k); break;
                case AuraId.Stardust: ringV = true; spark = Mathf.Lerp(35f, 60f, k); break;
                case AuraId.Wave: floorV = ringV = true; break;
                case AuraId.Crown: haloV = floorV = ringV = true; spark = Mathf.Lerp(15f, 30f, k); wisp = 2; break;
                case AuraId.Rainbow:
                    haloV = floorV = ringV = true; spark = 60f; flame = 55f; bolt = 6; wisp = 4; rainbow = true;
                    break;
            }
            strength = !on ? 0f : rainbow ? Mathf.Lerp(0.8f, 1f, k) : Mathf.Lerp(0.35f, 0.75f, k);
            haloOn = haloV;
            haloGain = on && (AuraId)aura == AuraId.Halo ? 2.2f : on && (AuraId)aura == AuraId.Snow ? 1.7f : 1f;

            halo.gameObject.SetActive(haloV);
            floorGlow.gameObject.SetActive(floorV);
            ring.gameObject.SetActive(ringV);

            var em = sparks.emission;
            em.rateOverTime = spark;
            var sm = sparks.main;
            sm.startSize = new ParticleSystem.MinMaxCurve(0.04f, Mathf.Lerp(0.08f, 0.13f, strength));

            var fe = flames.emission;
            fe.rateOverTime = flame;

            boltCount = bolt;
            while (bolts.Count < boltCount) bolts.Add(MakeBolt());
            for (int i = 0; i < bolts.Count; i++)
            {
                bool b = i < boltCount;
                bolts[i].outer.enabled = bolts[i].core.enabled = b;
            }

            wispCount = wisp;
            while (wisps.Count < wispCount) MakeWisp();
            for (int i = 0; i < wisps.Count; i++)
            {
                bool w = i < wispCount;
                if (wisps[i].gameObject.activeSelf != w)
                {
                    wisps[i].gameObject.SetActive(w);
                    wispTrails[i].Clear();
                }
            }

            ApplyColor(on ? Auras.ColorOf(aura) : Color.white);
        }

        /// <summary>강화 성공 연출: 충격파 + 번쩍.</summary>
        public void Pulse()
        {
            shockT = 0f;
            flash = 1f;
            shock.gameObject.SetActive(true);
            sparks.Emit(active ? 45 : 25);
        }

        void ApplyColor(Color c)
        {
            fxColor = c;
            var sm = sparks.main;
            sm.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(c, Color.white, 0.6f), c);
            var fm = flames.main;
            fm.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, new Color(1f, 0.55f, 0.2f), 0.35f));
            fxLight.color = c;
            foreach (var b in bolts)
            {
                b.outer.startColor = b.outer.endColor = c;
                b.core.startColor = b.core.endColor = Color.Lerp(c, Color.white, 0.8f);
            }
            for (int i = 0; i < wispTrails.Count; i++)
            {
                wispTrails[i].startColor = Color.Lerp(c, Color.white, 0.5f);
                wispTrails[i].endColor = new Color(c.r, c.g, c.b, 0f);
            }
        }

        // ───────────────────────── 매 프레임 ─────────────────────────

        void LateUpdate()
        {

            float t = Time.time, dt = Time.unscaledDeltaTime;

            if (rainbow) // 무지개 금빛: 색이 천천히 무지개처럼
            {
                var h = Color.HSVToRGB(Mathf.Repeat(t * 0.07f, 1f), 0.65f, 1f);
                ApplyColor(Color.Lerp(KeycapTier.Hex("#FFC94A"), h, 0.2f + 0.2f * Mathf.Sin(t * 0.5f)));
            }

            flash = Mathf.Max(0, flash - dt * 2.2f);
            UpdateFlair(t);
            float pulse = 0.82f + 0.18f * Mathf.Sin(t * 2.6f) + 0.05f * Mathf.Sin(t * 11.3f);

            // 후광 (항상 카메라를 바라봄)
            float haloAmount = (haloOn ? Mathf.Lerp(0.28f, 0.45f, strength) * haloGain * pulse : 0f) + flash * 0.6f + Charge * 0.7f;
            halo.gameObject.SetActive(haloAmount > 0.001f);
            if (haloAmount > 0.001f)
            {
                halo.rotation = cam.rotation;
                float size = Mathf.Lerp(2.3f, 3.6f, strength) * (0.95f + 0.05f * pulse) + flash * 1.2f;
                halo.localScale = new Vector3(size, size, 1);
                haloMat.SetColor("_Color", Glow(Color.Lerp(active ? fxColor : Color.white, Color.white, Charge), haloAmount));
            }
            if (floorGlow.gameObject.activeSelf)
            {
                float s = Mathf.Lerp(2.3f, 3.6f, strength);
                floorGlow.localScale = new Vector3(s, 1, s);
                floorGlowMat.SetColor("_Color", Glow(fxColor, Mathf.Lerp(0.35f, 0.5f, strength) * haloGain * pulse + flash * 0.5f));
            }
            if (ring.gameObject.activeSelf)
            {
                ring.localRotation = Quaternion.Euler(0, t * Mathf.Lerp(25f, 70f, strength), 0);
                float k = Mathf.Lerp(0.3f, 0.65f, strength) * (0.85f + 0.15f * Mathf.Sin(t * 4f));
                ringMat.SetColor("_Color", Glow(fxColor, k));
            }

            // 충격파
            if (shockT >= 0)
            {
                shockT += dt;
                float k = shockT / 0.6f;
                if (k >= 1f) { shockT = -1f; shock.gameObject.SetActive(false); }
                else
                {
                    float s = Mathf.Lerp(0.8f, 4.2f, 1 - (1 - k) * (1 - k));
                    shock.localScale = new Vector3(s, 1, s);
                    var c = active ? fxColor : Color.white;
                    shockMat.SetColor("_Color", Glow(c, (1 - k) * 1.3f));
                }
            }

            // 번개
            float flicker = 0f;
            for (int i = 0; i < boltCount; i++)
            {
                var b = bolts[i];
                b.timer -= dt;
                if (b.timer <= 0)
                {
                    b.timer = Random.Range(0.05f, 0.13f);
                    bool show = Random.value < 0.8f;
                    b.outer.enabled = b.core.enabled = show;
                    if (show) Strike(b);
                }
                if (b.outer.enabled) flicker += 1f;
            }

            // 플라즈마 구슬 궤도
            for (int i = 0; i < wispCount; i++)
            {
                float a = t * (2.2f + i * 0.35f) + i * Mathf.PI * 2f / wispCount;
                float tilt = Mathf.Sin(t * 0.9f + i * 1.7f) * 0.35f;
                float r = 0.92f + 0.08f * Mathf.Sin(t * 3f + i);
                wisps[i].localPosition = new Vector3(Mathf.Cos(a) * r, 0.5f + tilt + 0.15f * Mathf.Sin(a * 2f), Mathf.Sin(a) * r * 0.9f);
            }

            // 효과의 빛이 키캡을 비춤 (번개가 칠 때 깜빡)
            float li = !active ? 0f : Mathf.Lerp(0.5f, 1.3f, strength) * pulse;
            li += Mathf.Min(boltCount, 4) * 0.08f * (flicker > 0 ? Random.Range(0.6f, 1.4f) : 0f);
            li += flairRays * 0.9f; // 빛줄기가 있으면 키캡 둘레도 은은하게
            fxLight.intensity = (li + flash * 1.5f + Charge * 1.2f) * 0.6f;
            fxLight.color = Color.Lerp(active ? fxColor : flairRays > 0 ? flairColor : Color.white, Color.white, Charge);
        }

        /// <summary>번개 한 줄기: 키캡 윗모서리에서 바깥(공중 또는 바닥)으로 지그재그.</summary>
        void Strike(Bolt b)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var start = new Vector3(dir.x * CapHalf * 0.75f, CapTop - Random.Range(0f, 0.25f), dir.z * CapHalf * 0.75f + 0.04f);
            Vector3 end;
            float reach = Mathf.Lerp(0.9f, 1.5f, strength);
            if (Random.value < 0.35f) // 바닥을 때림
                end = new Vector3(dir.x * Random.Range(0.8f, reach), 0.01f, dir.z * Random.Range(0.8f, reach) + 0.05f);
            else
                end = start + dir * Random.Range(0.45f, reach * 0.8f) + Vector3.up * Random.Range(-0.15f, 0.5f);

            const int N = 14;
            var pts = new Vector3[N];
            var perp1 = Vector3.Cross(end - start, Vector3.up).normalized;
            var perp2 = Vector3.Cross(end - start, perp1).normalized;
            float len = (end - start).magnitude;
            for (int i = 0; i < N; i++)
            {
                float k = i / (N - 1f);
                float env = Mathf.Sin(k * Mathf.PI); // 양 끝은 고정, 가운데가 가장 크게 흔들림
                pts[i] = Vector3.Lerp(start, end, k)
                    + perp1 * Random.Range(-1f, 1f) * len * 0.16f * env
                    + perp2 * Random.Range(-1f, 1f) * len * 0.12f * env;
            }
            b.outer.positionCount = N; b.outer.SetPositions(pts);
            b.core.positionCount = N; b.core.SetPositions(pts);
            float w = Mathf.Lerp(0.07f, 0.12f, strength);
            b.outer.widthMultiplier = w;
            b.core.widthMultiplier = w * 0.28f;
        }

        // ───────────────────────── 만들기 ─────────────────────────

        Bolt MakeBolt()
        {
            var b = new Bolt { outer = Line("BoltGlow"), core = Line("BoltCore") };
            b.outer.startColor = b.outer.endColor = fxColor;
            b.core.startColor = b.core.endColor = Color.white;
            return b;
        }

        LineRenderer Line(string name)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.sharedMaterial = boltMat;
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.7f, 0.8f), new Keyframe(1, 0.25f));
            return lr;
        }

        void MakeWisp()
        {
            var go = new GameObject("Wisp") { layer = layer };
            go.transform.SetParent(transform, false);
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = wispMat;
            tr.time = 0.4f;
            tr.minVertexDistance = 0.02f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0, 0.09f), new Keyframe(1, 0f));
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.textureMode = LineTextureMode.Stretch;
            // 구슬 머리 (작은 빛 덩어리)
            var head = Quad("WispHead", sparkMat, 0.22f, false);
            head.SetParent(go.transform, false);
            head.localPosition = Vector3.zero;
            head.gameObject.AddComponent<FaceCamera>().cam = cam;
            wisps.Add(go.transform);
            wispTrails.Add(tr);
        }

        ParticleSystem MakeSparks()
        {
            var go = new GameObject("Sparks") { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.25f, 0.05f);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
            m.gravityModifier = -0.04f;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.maxParticles = 300;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone; // 바닥 원에서 위로 떠오름
            sh.angle = 10f;
            sh.radius = 0.75f;
            sh.radiusThickness = 0.6f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0.3f)));
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 1.2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        ParticleSystem MakeFlames()
        {
            var go = new GameObject("Flames") { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.22f, 0.05f);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.5f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.maxParticles = 200;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var em = ps.emission; em.rateOverTime = 0;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 4f;
            sh.radius = 0.58f;
            sh.radiusThickness = 0.15f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.55f, 0.2f), new GradientAlphaKey(0.25f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.4f, 1f), new Keyframe(1, 0.2f)));
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(1.2f); // 소용돌이
            vel.radial = new ParticleSystem.MinMaxCurve(-0.15f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = flameMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        Transform Quad(string name, Material mat, float size, bool flat)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(transform, false);
            float h = size / 2;
            var m = new Mesh { name = name };
            m.vertices = flat
                ? new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) }
                : new[] { new Vector3(-h, -h, 0), new Vector3(-h, h, 0), new Vector3(h, h, 0), new Vector3(h, -h, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>색 × 밝기 (투명도는 텍스처가 정하므로 1로 고정).</summary>
        static Color Glow(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        static Material NewMat(Shader s, Texture tex)
        {
            var m = new Material(s);
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", Color.white);
            return m;
        }

        // ───────────────────────── 텍스처 (코드로 생성) ─────────────────────────

        static Texture2D MakeRadial(int s, float sharp)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                float d = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v));
                float a = Mathf.Exp(-d * d * sharp * 2f) * (1 - d * d);
                byte b = (byte)(Mathf.Clamp01(a) * 255);
                px[y * s + x] = new Color32(255, 255, 255, b);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>링: 가운데 선 + 은은한 번짐, runes면 바깥에 눈금 무늬.</summary>
        static Texture2D MakeRing(int s, float radius, float width, bool runes)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                float d = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float line = Mathf.Exp(-Mathf.Pow((d - radius) / width, 2));
                float glow = Mathf.Exp(-Mathf.Pow((d - radius) / (width * 5f), 2)) * 0.35f;
                float a = line + glow;
                if (runes)
                {
                    float inner = Mathf.Exp(-Mathf.Pow((d - radius * 0.86f) / (width * 0.5f), 2)) * 0.7f;
                    float ticks = Mathf.Abs(d - radius * 0.93f) < width * 1.3f && Mathf.Repeat(ang * 24f / Mathf.PI, 2f) < 0.6f ? 0.8f : 0f;
                    float gaps = Mathf.Repeat(ang * 3f / Mathf.PI, 2f) < 0.15f ? 0.2f : 1f;
                    a = (line + glow) * gaps + inner + ticks;
                }
                if (d > 0.99f) a = 0;
                px[y * s + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>빛줄기: 가운데에서 뻗어 나가는 n개의 부드러운 줄.</summary>
        static Texture2D MakeRays(int s, int n)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                float d = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float beam = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(ang * n), 5f) * (0.75f + 0.25f * Mathf.Cos(ang * 3f + 1f));
                float a = beam * Mathf.Pow(Mathf.Clamp01(1f - d), 1.4f) * Mathf.Clamp01(d * 4f) + Mathf.Exp(-d * d * 18f) * 0.35f;
                px[y * s + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>반짝이 별: 십자 모양 빛 + 가운데 동그란 빛.</summary>
        static Texture2D MakeStar(int s)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2 - 1, v = (y + 0.5f) / s * 2 - 1;
                float au = Mathf.Abs(u), av = Mathf.Abs(v);
                float cross = Mathf.Exp(-au * 22f) * Mathf.Clamp01(1f - av) + Mathf.Exp(-av * 22f) * Mathf.Clamp01(1f - au);
                float core = Mathf.Exp(-(u * u + v * v) * 30f);
                px[y * s + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(cross * 0.9f + core) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>번개 단면: 가운데가 밝고 가장자리로 갈수록 번짐.</summary>
        static Texture2D MakeBoltTexture()
        {
            const int w = 4, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h * 2 - 1;
                float a = Mathf.Exp(-v * v * 9f) * 0.75f + Mathf.Exp(-v * v * 60f) * 0.5f;
                for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }

    /// <summary>항상 카메라 쪽을 바라보는 판 (빛 덩어리용).</summary>
    public class FaceCamera : MonoBehaviour
    {
        public Transform cam;
        void LateUpdate() { if (cam != null) transform.rotation = cam.rotation; }
    }
}
