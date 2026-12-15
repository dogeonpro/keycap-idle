using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 효과음. 타건음은 실제 녹음(Resources/Switches)을 쓰고, 나머지는 코드로 합성합니다.
    /// </summary>
    public static class SoundSynth
    {
        const int SR = 44100;
        static readonly System.Random Rng = new System.Random(7);

        /// <summary>
        /// 실제 녹음한 축 소리 묶음 (Resources/Switches/red|brown|blue).
        /// 녹음: Mechvibes 체리 MX 사운드팩, CC BY 4.0 — "Keyboard sounds from Mechvibes (https://mechvibes.com)".
        /// 파일이 없으면 코드로 합성한 소리 하나를 대신 씁니다.
        /// </summary>
        public static AudioClip[] SwitchSet(SwitchType type)
        {
            string folder = type == SwitchType.Red ? "red" : type == SwitchType.Brown ? "brown" : "blue";
            var clips = Resources.LoadAll<AudioClip>("Switches/" + folder);
            if (clips == null || clips.Length == 0) return new[] { Switch(type) };
            System.Array.Sort(clips, (a, b) => string.CompareOrdinal(a.name, b.name));
            return clips;
        }

        public static AudioClip Switch(SwitchType type)
        {
            var d = new float[(int)(SR * 0.12f)];
            switch (type)
            {
                case SwitchType.Red: // 리니어: 낮고 부드러운 '도각'
                    Tone(d, 0f, 170f, 0.018f, 1f);
                    Noise(d, 0f, 0.025f, 0.6f, 0.15f, false);
                    Tone(d, 0f, 900f, 0.006f, 0.25f);
                    break;
                case SwitchType.Brown: // 넌클릭: 살짝 걸리는 '톡'
                    Noise(d, 0f, 0.01f, 0.35f, 0.4f, false);
                    Tone(d, 0.022f, 230f, 0.016f, 1f);
                    Noise(d, 0.022f, 0.02f, 0.5f, 0.25f, false);
                    Tone(d, 0.022f, 1500f, 0.005f, 0.3f);
                    break;
                default: // 클릭: '찰칵'
                    Noise(d, 0f, 0.006f, 1f, 0.9f, true);
                    Tone(d, 0f, 4200f, 0.004f, 0.6f);
                    Noise(d, 0.028f, 0.008f, 0.8f, 0.9f, true);
                    Tone(d, 0.028f, 3100f, 0.005f, 0.5f);
                    Tone(d, 0.03f, 200f, 0.015f, 0.7f);
                    break;
            }
            return Clip("switch_" + type, d, 0.9f);
        }

        /// <summary>도-미-솔 같은 짧은 멜로디 (합치기, 새 키캡 발견).</summary>
        public static AudioClip Notes(string name, float[] freqs, float step, float decay)
        {
            var d = new float[(int)(SR * (step * freqs.Length + decay * 5))];
            for (int i = 0; i < freqs.Length; i++)
            {
                Tone(d, i * step, freqs[i], decay, 1f);
                Tone(d, i * step, freqs[i] * 2, decay * 0.5f, 0.3f);
            }
            return Clip(name, d, 0.7f);
        }

        public static AudioClip Pop()
        {
            var d = new float[(int)(SR * 0.12f)];
            Tone(d, 0f, 420f, 0.04f, 1f, 950f, 0.1f);
            return Clip("pop", d, 0.7f);
        }

        public static AudioClip Error()
        {
            var d = new float[(int)(SR * 0.25f)];
            Tone(d, 0f, 180f, 0.06f, 1f);
            Tone(d, 0.09f, 140f, 0.06f, 1f);
            return Clip("error", d, 0.5f);
        }

        /// <summary>강화 중 두근두근 짧은 '틱'.</summary>
        public static AudioClip Tick()
        {
            var d = new float[(int)(SR * 0.06f)];
            Tone(d, 0f, 1300f, 0.012f, 1f);
            return Clip("tick", d, 0.4f);
        }

        /// <summary>두근두근 심장 소리: 낮은 '쿵-쿵'.</summary>
        public static AudioClip Heartbeat()
        {
            var d = new float[(int)(SR * 0.5f)];
            Tone(d, 0f, 75f, 0.06f, 1f, 45f, 0.25f);
            Tone(d, 0f, 150f, 0.02f, 0.25f, 90f, 0.08f);
            Tone(d, 0.2f, 65f, 0.07f, 0.75f, 40f, 0.28f);
            return Clip("heartbeat", d, 0.9f);
        }

        /// <summary>키캡이 부서지는 '와장창'.</summary>
        public static AudioClip Crash()
        {
            var d = new float[(int)(SR * 0.7f)];
            Noise(d, 0f, 0.45f, 1f, 0.5f, true);
            Noise(d, 0.03f, 0.25f, 0.7f, 0.2f, false);
            Tone(d, 0f, 300f, 0.12f, 0.8f, 60f, 0.5f);
            Noise(d, 0.12f, 0.05f, 0.5f, 0.9f, true);
            Noise(d, 0.22f, 0.04f, 0.4f, 0.9f, true);
            return Clip("crash", d, 0.8f);
        }

        // ───────────────────────── 키캡 종류별 소리 ─────────────────────────

        /// <summary>축 소리를 얼마나 크게 섞을지 (말랑·고양이 발은 축 소리를 줄이고 말랑한 소리를 키워요).</summary>
        public static readonly float[] SwitchVolume = { 1f, 0.3f, 0.8f, 0.8f, 0.7f, 0.75f, 0.3f, 0.6f, 0.5f, 0.6f, 0.8f, 0.7f };

        /// <summary>키캡 종류별로 누를 때 겹쳐 나는 소리 (4가지 조금씩 다르게). 기본 키캡은 null.</summary>
        public static AudioClip[] KindTap(int kind)
        {
            if (kind <= 0) return null;
            var clips = new AudioClip[4];
            for (int v = 0; v < 4; v++)
            {
                float r = 1f + (v - 1.5f) * 0.05f; // 조금씩 다른 높이
                float[] d;
                switch ((CapKind)kind)
                {
                    case CapKind.Soft: // '뽀용': 낮게 내려가는 둥근 소리 + 폭신한 바람
                        d = new float[(int)(SR * 0.25f)];
                        Tone(d, 0f, 330f * r, 0.05f, 1f, 150f * r, 0.16f);
                        Tone(d, 0.01f, 660f * r, 0.03f, 0.25f, 300f * r, 0.1f);
                        Noise(d, 0f, 0.05f, 0.35f, 0.05f, false);
                        break;
                    case CapKind.Type: // '탁': 쇠 부딪히는 소리
                        d = new float[(int)(SR * 0.12f)];
                        Noise(d, 0f, 0.012f, 1f, 0.9f, true);
                        Tone(d, 0f, 2400f * r, 0.012f, 0.5f);
                        Tone(d, 0f, 3650f * r, 0.008f, 0.35f);
                        Tone(d, 0.004f, 140f, 0.02f, 0.6f);
                        break;
                    case CapKind.Gaming: // '틱': 아주 짧고 또렷하게
                        d = new float[(int)(SR * 0.08f)];
                        Noise(d, 0f, 0.004f, 1f, 0.95f, true);
                        Tone(d, 0f, 5200f * r, 0.004f, 0.6f);
                        Square(d, 0.006f, 1760f * r, 0.012f, 0.18f);
                        break;
                    case CapKind.Retro: // '도각': 낮고 묵직하게
                        d = new float[(int)(SR * 0.16f)];
                        Tone(d, 0f, 125f * r, 0.03f, 1f);
                        Noise(d, 0f, 0.03f, 0.7f, 0.12f, false);
                        Tone(d, 0f, 520f * r, 0.01f, 0.3f);
                        break;
                    case CapKind.Space: // '덜컹': 큰 키 + 철사 떨림
                        d = new float[(int)(SR * 0.2f)];
                        Tone(d, 0f, 95f * r, 0.04f, 1f);
                        Noise(d, 0f, 0.04f, 0.7f, 0.1f, false);
                        Noise(d, 0.035f, 0.02f, 0.35f, 0.8f, true);
                        Tone(d, 0.035f, 3100f, 0.01f, 0.15f);
                        break;
                    case CapKind.Cat: // '꾹': 말랑한 발바닥
                        d = new float[(int)(SR * 0.2f)];
                        Tone(d, 0f, 420f * r, 0.04f, 1f, 220f * r, 0.12f);
                        Noise(d, 0f, 0.04f, 0.3f, 0.06f, false);
                        break;
                    case CapKind.Glitch: // '지직': 거친 디지털 소리
                        d = new float[(int)(SR * 0.12f)];
                        Crush(d, 0f, 0.05f, 0.8f, 6);
                        Square(d, 0.01f, 880f * r * (v % 2 == 0 ? 1f : 1.5f), 0.02f, 0.35f);
                        break;
                    case CapKind.Glass: // '팅': 맑은 유리
                        d = new float[(int)(SR * 0.35f)];
                        Tone(d, 0f, 2637f * r, 0.08f, 0.7f);
                        Tone(d, 0f, 3951f * r, 0.05f, 0.4f);
                        Tone(d, 0f, 5274f * r, 0.03f, 0.25f);
                        Noise(d, 0f, 0.004f, 0.4f, 0.9f, true);
                        break;
                    case CapKind.Dino: // '쿵'
                        d = new float[(int)(SR * 0.25f)];
                        Tone(d, 0f, 75f * r, 0.06f, 1f, 50f, 0.2f);
                        Noise(d, 0f, 0.06f, 0.6f, 0.05f, false);
                        break;
                    case CapKind.Esc: // 반짝 실로폰 (도레미솔라 중 하나)
                        d = new float[(int)(SR * 0.4f)];
                        float[] penta = { 1046.5f, 1174.7f, 1318.5f, 1568f };
                        Tone(d, 0f, penta[v], 0.09f, 0.8f);
                        Tone(d, 0f, penta[v] * 2, 0.04f, 0.25f);
                        break;
                    default: // 우주: '슝' 올라가는 소리
                        d = new float[(int)(SR * 0.3f)];
                        Tone(d, 0f, 900f * r, 0.08f, 0.7f, 1900f * r, 0.22f);
                        Tone(d, 0.02f, 1800f * r, 0.06f, 0.25f, 3800f * r, 0.18f);
                        break;
                }
                clips[v] = Clip($"tap_{kind}_{v}", d, 0.75f);
            }
            return clips;
        }

        /// <summary>가끔 나는 특별한 소리 (타자기 '띵', 고양이 '냥', 공룡 '크앙'). 없으면 null.</summary>
        public static AudioClip KindExtra(int kind)
        {
            float[] d;
            switch ((CapKind)kind)
            {
                case CapKind.Type: // 줄 바꿈 종 '띵~'
                    d = new float[(int)(SR * 1.0f)];
                    Tone(d, 0f, 2093f, 0.25f, 1f);
                    Tone(d, 0f, 4186f, 0.12f, 0.3f);
                    Tone(d, 0f, 5400f, 0.06f, 0.15f);
                    return Clip("ding", d, 0.6f);
                case CapKind.Cat: // '냥': 올라갔다 내려오는 짧은 소리
                    d = new float[(int)(SR * 0.4f)];
                    Tone(d, 0f, 620f, 0.08f, 1f, 1050f, 0.1f);
                    Tone(d, 0.1f, 1050f, 0.06f, 1f, 640f, 0.18f);
                    Tone(d, 0f, 1240f, 0.06f, 0.3f, 2100f, 0.1f);
                    Tone(d, 0.1f, 2100f, 0.05f, 0.3f, 1280f, 0.18f);
                    return Clip("meow", d, 0.55f);
                case CapKind.Dino: // '크앙': 낮게 떨리는 소리
                    d = new float[(int)(SR * 0.6f)];
                    Square(d, 0f, 140f, 0.15f, 0.5f, 90f, 0.5f);
                    Noise(d, 0f, 0.45f, 0.8f, 0.08f, false);
                    return Clip("roar", d, 0.6f);
            }
            return null;
        }

        /// <summary>네모난 파형 (8비트 게임 소리).</summary>
        static void Square(float[] d, float start, float freq, float decay, float amp, float sweepTo = -1f, float len = -1f)
        {
            int s0 = (int)(start * SR);
            int n = (int)((len > 0 ? len : decay * 6f) * SR);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= d.Length) break;
                float t = (float)i / SR;
                float f = sweepTo > 0 ? Mathf.Lerp(freq, sweepTo, (float)i / n) : freq;
                phase += f / SR;
                float env = Mathf.Exp(-t / decay) * Mathf.Min(1f, i / (0.002f * SR));
                d[idx] += (phase % 1.0 < 0.5 ? 1f : -1f) * amp * env;
            }
        }

        /// <summary>뚝뚝 끊기는 잡음 (글리치).</summary>
        static void Crush(float[] d, float start, float dur, float amp, int hold)
        {
            int s0 = (int)(start * SR);
            int n = (int)(dur * SR);
            float v = 0;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= d.Length) break;
                if (i % (hold * 8) == 0) v = (float)(Rng.NextDouble() * 2 - 1);
                d[idx] += Mathf.Round(v * 3f) / 3f * amp * Mathf.Exp(-4f * i / n);
            }
        }

        static void Tone(float[] d, float start, float freq, float decay, float amp, float sweepTo = -1f, float len = -1f)
        {
            int s0 = (int)(start * SR);
            int n = (int)((len > 0 ? len : decay * 6f) * SR);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= d.Length) break;
                float t = (float)i / SR;
                float f = sweepTo > 0 ? Mathf.Lerp(freq, sweepTo, (float)i / n) : freq;
                phase += 2 * Mathf.PI * f / SR;
                float env = Mathf.Exp(-t / decay) * Mathf.Min(1f, i / (0.002f * SR));
                d[idx] += (float)System.Math.Sin(phase) * amp * env;
            }
        }

        static void Noise(float[] d, float start, float dur, float amp, float lowpass, bool highpass)
        {
            int s0 = (int)(start * SR);
            int n = Mathf.Max(1, (int)(dur * SR));
            float y = 0;
            for (int i = 0; i < n; i++)
            {
                int idx = s0 + i;
                if (idx >= d.Length) break;
                float x = (float)(Rng.NextDouble() * 2 - 1);
                y += lowpass * (x - y);
                float v = highpass ? x - y : y;
                d[idx] += v * amp * Mathf.Exp(-5f * i / n);
            }
        }

        static AudioClip Clip(string name, float[] d, float peak)
        {
            float max = 0;
            foreach (var v in d) max = Mathf.Max(max, Mathf.Abs(v));
            if (max > 0) for (int i = 0; i < d.Length; i++) d[i] *= peak / max;
            var c = AudioClip.Create(name, d.Length, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
