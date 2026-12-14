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
