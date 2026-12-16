using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace KeycapIdle
{
    /// <summary>
    /// 키캡 친구: 키캡 윗면에 올라가는 작은 3D 친구. 꾸미기만 해요 (확률·TP는 그대로).
    /// TP로 사고, Lv2(살 때 값의 2배)부터 색을 3가지 중에서 골라요.
    /// </summary>
    public static class Friends
    {
        public const int Count = 4;
        public static readonly string[] Names = { "아기 고양이", "오리", "공룡", "로봇" };
        public static readonly string[] Desc =
        {
            "동그랗게 앉아서 꼬리를 살랑살랑",
            "뒤뚱뒤뚱, 날개를 파닥파닥",
            "등에 뾰족뾰족, 꼬리로 탁탁",
            "눈이 반짝, 안테나가 깜빡깜빡",
        };
        public static readonly double[] Price = { 50000, 50000, 3000000, 10000000 };
        public static double ColorPrice(int f) => Price[f] * 2;
        public static readonly string[][] ColorNames =
        {
            new[] { "주황", "회색", "까망" },
            new[] { "노랑", "하양", "민트" },
            new[] { "초록", "파랑", "보라" },
            new[] { "은색", "빨강", "금색" },
        };
        static readonly string[][] Hex =
        {
            new[] { "#F2A65A", "#A3A9B8", "#3A3A44" },
            new[] { "#FFD84A", "#F4F4EE", "#8FE3C8" },
            new[] { "#6CC46A", "#6AA8E0", "#A97BE0" },
            new[] { "#C8CCD6", "#E0605A", "#E8C060" },
        };
        public static Color ColorOf(int f, int c) => KeycapTier.Hex(Hex[f][Mathf.Clamp(c, 0, 2)]);

        public static bool Unlocked(int f, SaveData d)
        {
            if (f == 2) return d.bestLevel >= 15;
            if (f == 3) return d.autoLevel >= 20;
            return true;
        }
        public static string Condition(int f) => f == 2 ? "+15 도착하면 열려요" : f == 3 ? "자동 타건기 Lv20이면 열려요" : "";
    }

    public partial class Keycap3D
    {
        Transform friendRoot, friendTail, friendWingL, friendWingR;
        Material friendGlow;
        int friendId = -1, friendColor;
        float cheerT, sadT;
        static Mesh sphereMesh, coneMesh, boxMesh;

        /// <summary>키캡 위 친구 바꾸기 (-1 = 없음).</summary>
        public void SetFriend(int id, int color)
        {
            if (id == friendId && color == friendColor && (id < 0 || friendRoot != null)) return;
            friendId = id; friendColor = color;
            if (friendRoot != null) { friendRoot.gameObject.SetActive(false); Destroy(friendRoot.gameObject); }
            friendRoot = friendTail = friendWingL = friendWingR = null;
            friendGlow = null;
            if (id < 0 || id >= Friends.Count) return;
            BuildFriend(id, color);
        }

        public void FriendCheer() { cheerT = 0.9f; sadT = 0; }
        public void FriendSad() { sadT = 1.3f; cheerT = 0; }

        void BuildFriend(int id, int color)
        {
            if (sphereMesh == null) { sphereMesh = MakeSphere(14, 18); coneMesh = MakeCone(16); boxMesh = MakeBox(); }
            var lit = opaqueMat.shader;
            friendRoot = new GameObject("Friend") { layer = Layer }.transform;
            friendRoot.SetParent(cap, false);
            friendRoot.localPosition = FriendBase;
            friendRoot.gameObject.SetActive(true);
            Color main = Friends.ColorOf(id, color);
            Color dark = KeycapTier.Hex("#1E1E26"), white = KeycapTier.Hex("#FAFAF5");
            Material M(Color c, float smooth = 0.45f, float metal = 0f)
            {
                var m = MakeMat(lit, c, metal, smooth);
                m.SetFloat("_StencilRef", 1);
                return m;
            }
            var mMain = M(main);
            var mDark = M(dark, 0.8f);
            var mWhite = M(white);
            Transform P(Mesh mesh, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default, Transform parent = null)
            {
                var t = NewPart("FriendPart", mesh, mat, parent ?? friendRoot);
                t.localPosition = pos; t.localScale = scale; t.localRotation = Quaternion.Euler(euler);
                return t;
            }
            void Eyes(float x, float y, float z, float r)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    P(sphereMesh, mDark, new Vector3(s * x, y, z), Vector3.one * r);
                    P(sphereMesh, mWhite, new Vector3(s * x - 0.008f, y + 0.012f, z - r * 0.42f), Vector3.one * r * 0.35f);
                }
            }

            switch (id)
            {
                case 0: // 아기 고양이
                {
                    var belly = M(Color.Lerp(main, white, 0.6f));
                    P(sphereMesh, mMain, new Vector3(0, 0.13f, 0.03f), new Vector3(0.36f, 0.26f, 0.32f));
                    P(sphereMesh, belly, new Vector3(0, 0.12f, -0.09f), new Vector3(0.22f, 0.18f, 0.1f));
                    P(sphereMesh, mMain, new Vector3(0, 0.31f, -0.06f), new Vector3(0.3f, 0.26f, 0.27f));
                    P(coneMesh, mMain, new Vector3(-0.085f, 0.42f, -0.06f), new Vector3(0.1f, 0.12f, 0.08f), new Vector3(0, 0, 18));
                    P(coneMesh, mMain, new Vector3(0.085f, 0.42f, -0.06f), new Vector3(0.1f, 0.12f, 0.08f), new Vector3(0, 0, -18));
                    Eyes(0.062f, 0.33f, -0.185f, 0.045f);
                    P(sphereMesh, M(KeycapTier.Hex("#FF8FA8")), new Vector3(0, 0.3f, -0.198f), Vector3.one * 0.025f);
                    P(sphereMesh, belly, new Vector3(-0.07f, 0.03f, -0.11f), new Vector3(0.08f, 0.06f, 0.1f));
                    P(sphereMesh, belly, new Vector3(0.07f, 0.03f, -0.11f), new Vector3(0.08f, 0.06f, 0.1f));
                    friendTail = new GameObject("Tail") { layer = Layer }.transform;
                    friendTail.SetParent(friendRoot, false);
                    friendTail.localPosition = new Vector3(0.12f, 0.08f, 0.15f);
                    for (int i = 0; i < 4; i++)
                        P(sphereMesh, mMain, new Vector3(0.02f * i, 0.06f * i, 0.025f * i), Vector3.one * (0.075f - i * 0.006f), default, friendTail);
                    break;
                }
                case 1: // 오리
                {
                    var beak = M(KeycapTier.Hex("#FF9A3C"));
                    P(sphereMesh, mMain, new Vector3(0, 0.12f, 0.02f), new Vector3(0.36f, 0.24f, 0.38f));
                    P(sphereMesh, mMain, new Vector3(0, 0.32f, -0.07f), Vector3.one * 0.24f);
                    P(sphereMesh, beak, new Vector3(0, 0.3f, -0.2f), new Vector3(0.15f, 0.055f, 0.13f));
                    Eyes(0.058f, 0.35f, -0.165f, 0.04f);
                    P(sphereMesh, mMain, new Vector3(0, 0.2f, 0.2f), new Vector3(0.12f, 0.1f, 0.1f), new Vector3(-30, 0, 0));
                    friendWingL = P(sphereMesh, mMain, new Vector3(-0.18f, 0.14f, 0.03f), new Vector3(0.07f, 0.14f, 0.22f));
                    friendWingR = P(sphereMesh, mMain, new Vector3(0.18f, 0.14f, 0.03f), new Vector3(0.07f, 0.14f, 0.22f));
                    P(sphereMesh, beak, new Vector3(-0.07f, 0.01f, -0.06f), new Vector3(0.09f, 0.03f, 0.12f));
                    P(sphereMesh, beak, new Vector3(0.07f, 0.01f, -0.06f), new Vector3(0.09f, 0.03f, 0.12f));
                    break;
                }
                case 2: // 공룡
                {
                    var spike = M(Color.Lerp(main, KeycapTier.Hex("#FFE066"), 0.55f));
                    P(sphereMesh, mMain, new Vector3(0, 0.13f, 0.04f), new Vector3(0.32f, 0.26f, 0.38f));
                    P(sphereMesh, mMain, new Vector3(0, 0.3f, -0.12f), new Vector3(0.26f, 0.22f, 0.27f));
                    P(sphereMesh, mMain, new Vector3(0, 0.26f, -0.23f), new Vector3(0.19f, 0.13f, 0.13f));
                    Eyes(0.07f, 0.35f, -0.22f, 0.045f);
                    P(sphereMesh, mDark, new Vector3(-0.03f, 0.28f, -0.295f), Vector3.one * 0.015f);
                    P(sphereMesh, mDark, new Vector3(0.03f, 0.28f, -0.295f), Vector3.one * 0.015f);
                    P(coneMesh, spike, new Vector3(0, 0.39f, -0.06f), new Vector3(0.06f, 0.08f, 0.06f));
                    P(coneMesh, spike, new Vector3(0, 0.26f, 0.06f), new Vector3(0.075f, 0.09f, 0.07f), new Vector3(20, 0, 0));
                    P(coneMesh, spike, new Vector3(0, 0.2f, 0.17f), new Vector3(0.065f, 0.08f, 0.06f), new Vector3(40, 0, 0));
                    friendTail = new GameObject("Tail") { layer = Layer }.transform;
                    friendTail.SetParent(friendRoot, false);
                    friendTail.localPosition = new Vector3(0, 0.1f, 0.2f);
                    P(sphereMesh, mMain, new Vector3(0, -0.01f, 0.07f), new Vector3(0.14f, 0.12f, 0.24f), new Vector3(15, 0, 0), friendTail);
                    P(sphereMesh, mMain, new Vector3(0.05f, 0.02f, -0.06f), new Vector3(0.1f, 0.08f, 0.1f));
                    P(sphereMesh, mMain, new Vector3(-0.1f, 0.03f, -0.08f), new Vector3(0.1f, 0.07f, 0.12f));
                    P(sphereMesh, mMain, new Vector3(0.1f, 0.03f, -0.08f), new Vector3(0.1f, 0.07f, 0.12f));
                    break;
                }
                case 3: // 로봇
                {
                    var metal = M(main, 0.75f, 0.6f);
                    var panel = M(Color.Lerp(main, dark, 0.55f), 0.6f, 0.3f);
                    friendGlow = M(KeycapTier.Hex("#46E0FF"), 0.9f);
                    P(boxMesh, metal, new Vector3(0, 0.12f, 0.02f), new Vector3(0.3f, 0.22f, 0.24f));
                    P(boxMesh, panel, new Vector3(0, 0.12f, -0.101f), new Vector3(0.16f, 0.1f, 0.01f));
                    P(boxMesh, metal, new Vector3(0, 0.335f, -0.01f), new Vector3(0.28f, 0.2f, 0.22f));
                    P(boxMesh, panel, new Vector3(0, 0.335f, -0.121f), new Vector3(0.22f, 0.13f, 0.01f));
                    P(boxMesh, friendGlow, new Vector3(-0.055f, 0.35f, -0.128f), new Vector3(0.055f, 0.04f, 0.01f));
                    P(boxMesh, friendGlow, new Vector3(0.055f, 0.35f, -0.128f), new Vector3(0.055f, 0.04f, 0.01f));
                    P(boxMesh, metal, new Vector3(0, 0.475f, -0.01f), new Vector3(0.02f, 0.08f, 0.02f));
                    friendWingL = P(sphereMesh, M(KeycapTier.Hex("#FF5A5A"), 0.9f), new Vector3(0, 0.53f, -0.01f), Vector3.one * 0.06f);
                    P(sphereMesh, metal, new Vector3(-0.19f, 0.13f, 0), Vector3.one * 0.08f);
                    P(sphereMesh, metal, new Vector3(0.19f, 0.13f, 0), Vector3.one * 0.08f);
                    break;
                }
            }
        }

        bool snapWithFriend;
        Vector3 FriendBase { get { var s = CapKinds.Shapes[kind]; return new Vector3(0, s[6] - s[7] * 0.6f - 0.005f, s[8] + 0.06f); } }

        /// <summary>친구가 올라간 기본 키캡 사진 (친구 창 그림).</summary>
        public Texture2D FriendPhoto(int id, int color, int capKind, int level)
        {
            int oldId = friendId, oldColor = friendColor;
            SetFriend(id, color);
            snapWithFriend = true;
            var tex = Snapshot(capKind, level, 256);
            snapWithFriend = false;
            SetFriend(oldId, oldColor);
            return tex;
        }

        void UpdateFriend(float dt)
        {
            if (friendRoot == null) return;
            float t = Time.time;
            cheerT = Mathf.Max(0, cheerT - dt);
            sadT = Mathf.Max(0, sadT - dt);
            var pos = FriendBase + new Vector3(0, 0.008f * Mathf.Sin(t * 2.2f), 0);
            float yaw = Mathf.Sin(t * 0.7f) * 10f + (Mathf.Repeat(t, 7f) > 6f ? Mathf.Sin((t % 7f - 6f) * Mathf.PI) * 25f : 0f); // 가끔 두리번
            float pitch = 0f, sc = 1f;
            if (cheerT > 0)
            {
                float u = 1f - cheerT / 0.9f;
                pos.y += Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f)) * 0.18f * (1f - u * 0.4f); // 폴짝폴짝 두 번
                sc = 1f + 0.08f * Mathf.Sin(u * Mathf.PI * 4f);
            }
            if (sadT > 0)
            {
                float u = Mathf.Clamp01(sadT / 1.3f);
                pitch = -22f * Mathf.SmoothStep(0, 1, Mathf.Min(1f, u * 3f)); // 고개 푹
                yaw *= 0.2f;
            }
            friendRoot.localPosition = pos;
            friendRoot.localRotation = Quaternion.Euler(pitch, yaw, 0);
            friendRoot.localScale = new Vector3(sc, 2f - sc, sc);
            if (friendTail != null) friendTail.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * (cheerT > 0 ? 14f : 3f)) * 22f);
            if (friendId == 1 && friendWingL != null)
            {
                float flap = Mathf.Sin(t * (cheerT > 0 ? 30f : 2f)) * (cheerT > 0 ? 35f : 6f);
                friendWingL.localRotation = Quaternion.Euler(0, 0, -flap);
                friendWingR.localRotation = Quaternion.Euler(0, 0, flap);
            }
            if (friendGlow != null)
            {
                friendGlow.SetColor("_EmissionColor", KeycapTier.Hex("#46E0FF") * (Mathf.Repeat(t, 3f) < 0.12f ? 0.1f : 1.3f)); // 눈 깜빡
                if (friendWingL != null)
                    friendWingL.GetComponent<MeshRenderer>().sharedMaterial.SetColor("_EmissionColor", KeycapTier.Hex("#FF5A5A") * (Mathf.Repeat(t, 1.2f) < 0.6f ? 1.6f : 0.1f));
            }
        }

        // ── 친구용 간단한 모양 ──
        static Mesh MakeSphere(int lat, int lon)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int a = 0; a <= lat; a++)
            {
                float th = Mathf.PI * a / lat;
                for (int b = 0; b <= lon; b++)
                {
                    float ph = 2f * Mathf.PI * b / lon;
                    var p = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    v.Add(p * 0.5f); n.Add(p); uv.Add(new Vector2((float)b / lon, (float)a / lat));
                }
            }
            for (int a = 0; a < lat; a++)
                for (int b = 0; b < lon; b++)
                {
                    int i = a * (lon + 1) + b, j = i + lon + 1;
                    tri.Add(i); tri.Add(i + 1); tri.Add(j);
                    tri.Add(i + 1); tri.Add(j + 1); tri.Add(j);
                }
            var m = new Mesh { name = "FriendSphere" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds(); SetTangents(m);
            return m;
        }

        static Mesh MakeCone(int seg)
        {
            var v = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                float a0 = 2f * Mathf.PI * i / seg, a1 = 2f * Mathf.PI * (i + 1) / seg;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, -0.5f, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, -0.5f, Mathf.Sin(a1) * 0.5f);
                int k = v.Count;
                v.Add(p0); v.Add(new Vector3(0, 0.5f, 0)); v.Add(p1);
                tri.Add(k); tri.Add(k + 1); tri.Add(k + 2);
                k = v.Count;
                v.Add(p1); v.Add(new Vector3(0, -0.5f, 0)); v.Add(p0);
                tri.Add(k); tri.Add(k + 1); tri.Add(k + 2);
            }
            var m = new Mesh { name = "FriendCone" };
            m.SetVertices(v); m.SetTriangles(tri, 0);
            m.uv = new Vector2[v.Count];
            m.RecalculateNormals(); m.RecalculateBounds(); SetTangents(m);
            return m;
        }

        static Mesh MakeBox()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                var u = Vector3.Cross(d, Mathf.Abs(d.y) > 0.5f ? Vector3.forward : Vector3.up);
                var w = Vector3.Cross(d, u);
                int k = v.Count;
                v.Add((d - u - w) * 0.5f); v.Add((d + u - w) * 0.5f); v.Add((d + u + w) * 0.5f); v.Add((d - u + w) * 0.5f);
                for (int i = 0; i < 4; i++) n.Add(d);
                tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k); tri.Add(k + 2); tri.Add(k + 3);
            }
            var m = new Mesh { name = "FriendBox" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0);
            m.uv = new Vector2[v.Count];
            m.RecalculateBounds(); SetTangents(m);
            // 면이 안쪽을 보면 뒤집기
            var t = m.triangles; var vs = m.vertices;
            for (int i = 0; i < t.Length; i += 3)
            {
                var c = (vs[t[i]] + vs[t[i + 1]] + vs[t[i + 2]]) / 3f;
                var nn = Vector3.Cross(vs[t[i + 1]] - vs[t[i]], vs[t[i + 2]] - vs[t[i]]);
                if (Vector3.Dot(nn, c) < 0) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
            }
            m.triangles = t;
            return m;
        }
    }

    public partial class KeycapGame
    {
        Text panelTitle;

        /// <summary>창 제목 자리에 탭 2개 (같은 메뉴 안의 창끼리 오가기).</summary>
        void HeaderTabs(RectTransform win, string[] names, int current, params Action[] open)
        {
            if (panelTitle != null) panelTitle.enabled = false;
            float w = 420;
            for (int i = 0; i < names.Length; i++)
            {
                int t = i;
                bool on = i == current;
                var b = UI.Btn(win, names[i], on ? Palette.Orange : KeycapTier.Hex("#3A3F66"), on ? 46 : 40, () => { if (t != current) { Play(coinClip); open[t](); } });
                UI.Place(b.Image.rectTransform, new Vector2(0.5f, 1), new Vector2((i - (names.Length - 1) / 2f) * (w + 16), -22), new Vector2(w, 86));
                if (!on) b.Label.color = KeycapTier.Hex("#B8BEE8");
            }
        }

        static void Ring(Graphic g, Color c, float d)
        {
            var o = g.gameObject.AddComponent<Outline>(); o.effectColor = c; o.effectDistance = new Vector2(d, -d);
            var o2 = g.gameObject.AddComponent<Outline>(); o2.effectColor = c; o2.effectDistance = new Vector2(-d, d);
        }

        /// <summary>키캡 친구 창: 사기 · 올리기/내리기 · 색 바꾸기 (꾸미기만).</summary>
        void OpenFriends()
        {
            if (challenge != null) return;
            data.friendsSeen = true;
            var win = OpenPanel("키캡 친구", 1520);
            HeaderTabs(win, new[] { "오라", "키캡 친구" }, 1, OpenAuras, OpenFriends);
            var sub = UI.Label(win, "키캡 위에 올라가는 친구예요. <color=#FFE066>꾸미기만 해요</color> (확률은 그대로)", 30, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Normal);
            UI.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -122), new Vector2(880, 50));
            UI.BestFit(sub, 18);

            for (int f = 0; f < Friends.Count; f++)
            {
                int id = f;
                var pos = new Vector2(f % 2 == 0 ? -220 : 220, -185 - (f / 2) * 600);
                var card = UI.Img(win, data.friendOn == f ? KeycapTier.Hex("#3A3270") : Palette.Row).rectTransform;
                UI.Place(card, new Vector2(0.5f, 1), pos, new Vector2(425, 580));
                if (data.friendOn == f) Ring(card.GetComponent<Image>(), Palette.Yellow, 5);

                bool open = Friends.Unlocked(f, data);
                int lv = data.friendLv[f];
                var photoSize = new Vector2(250, 250);
                if (cap3d != null)
                {
                    var frame = UI.Img(card, KeycapTier.Hex("#0E0F15"), true, 1.6f);
                    frame.raycastTarget = false;
                    UI.Place(frame.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -18), photoSize);
                    frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                    var raw = UI.Rect("Photo", frame.rectTransform).gameObject.AddComponent<RawImage>();
                    raw.texture = cap3d.FriendPhoto(f, data.friendColor[f], 0, 5);
                    raw.raycastTarget = false;
                    UI.Stretch(raw.rectTransform);
                    if (!open) raw.color = new Color(0.15f, 0.15f, 0.2f, 1f);
                    else if (lv == 0) raw.color = new Color(0.75f, 0.75f, 0.8f, 1f);
                }

                var name = UI.Label(card, open ? Friends.Names[f] : "???", 40, Color.white);
                UI.Place(name.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -278), new Vector2(400, 56));
                var desc = UI.Label(card, open ? Friends.Desc[f] : Friends.Condition(f), 26, open ? Palette.SubText : Palette.Yellow, TextAnchor.MiddleCenter, FontStyle.Normal);
                UI.Place(desc.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -334), new Vector2(395, 44));
                UI.BestFit(desc, 16);

                UIButton b;
                if (!open) b = UI.Btn(card, "잠겨 있어요", Palette.Disabled, 32, () => Toast(Friends.Condition(id)));
                else if (lv == 0)
                {
                    double price = Friends.Price[f];
                    b = UI.Btn(card, NumberFormat.Fmt(price) + " TP", data.points >= price ? Palette.Green : Palette.Disabled, 36, () =>
                    {
                        if (!Spend(price)) return;
                        data.friendLv[id] = 1;
                        data.friendOn = id;
                        Play(discoverClip);
                        Toast($"<color=#FFE066>{Friends.Names[id]}</color>가 키캡 위에 올라왔어요!", 2.5f);
                        RefreshKeycap(); Save(); RefreshHud();
                        if (cap3d != null) cap3d.FriendCheer();
                        OpenFriends();
                    });
                }
                else if (data.friendOn == f)
                    b = UI.Btn(card, "내리기", KeycapTier.Hex("#3A3F66"), 34, () => { data.friendOn = -1; Play(coinClip); RefreshKeycap(); Save(); OpenFriends(); });
                else
                    b = UI.Btn(card, "올리기", Palette.Orange, 36, () =>
                    {
                        data.friendOn = id; Play(coinClip); RefreshKeycap(); Save();
                        if (cap3d != null) cap3d.FriendCheer();
                        OpenFriends();
                    });
                UI.Place(b.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -388), new Vector2(380, 90));

                // 색 바꾸기 (Lv2)
                if (open && lv == 1)
                {
                    double cp = Friends.ColorPrice(f);
                    var cb = UI.Btn(card, "색 바꾸기 열기\n<size=24>" + NumberFormat.Fmt(cp) + " TP</size>", data.points >= cp ? Palette.Purple : Palette.Disabled, 28, () =>
                    {
                        if (!Spend(cp)) return;
                        data.friendLv[id] = 2;
                        Play(discoverClip);
                        Toast("이제 색을 3가지 중에서 고를 수 있어요!");
                        Save(); RefreshHud(); OpenFriends();
                    });
                    UI.Place(cb.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -486), new Vector2(380, 80));
                }
                else if (open && lv >= 2)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int col = c;
                        bool sel = data.friendColor[f] == c;
                        var dot = UI.Btn(card, Friends.ColorNames[f][c], Friends.ColorOf(f, c), 24, () =>
                        {
                            data.friendColor[id] = col; Play(coinClip); RefreshKeycap(); Save(); OpenFriends();
                        });
                        UI.Place(dot.Image.rectTransform, new Vector2(0.5f, 1), new Vector2(-125 + c * 125, -486), new Vector2(112, 80));
                        dot.Label.color = Friends.ColorOf(f, c).grayscale > 0.6f ? KeycapTier.Hex("#1E1E26") : Color.white;
                        if (sel) Ring(dot.Image, Color.white, 6);
                    }
                }
            }
        }
    }
}
