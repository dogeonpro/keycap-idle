using UnityEngine;

namespace KeycapIdle
{
    /// <summary>
    /// 배경음악을 코드로 만들어요 (음악 파일 없음 → 저작권 걱정 없음).
    /// 92 BPM, 16마디(약 42초)가 끊김 없이 반복되는 잔잔한 곡:
    /// 오르골 같은 멜로디 + 부드러운 화음 + 낮은 베이스 + 작은 쉐이커.
    /// 키캡 소리를 가리지 않게 조용하고 높은 소리는 적게.
    /// </summary>
    public static class MusicSynth
    {
        public const int SR = 22050;
        const float Bpm = 92f;
        const float Beat = 60f / Bpm;
        const float Bar = Beat * 4;
        const int Bars = 16;

        // 화음 진행: C maj7 → A m7 → F maj7 → G6 (두 번씩 → 4번 반복)
        static readonly int[] BassRoot = { 48, 45, 41, 43 };
        static readonly int[][] Chord =
        {
            new[] { 60, 64, 67, 71 },
            new[] { 57, 60, 64, 67 },
            new[] { 53, 57, 60, 64 },
            new[] { 55, 59, 62, 64 },
        };

        // 멜로디 (8분음표 8칸 = 한 마디, -1 = 쉼). 앞 8마디 A, 뒤 8마디 B.
        static readonly int[] Melody =
        {
            76,-1,79,-1,81,79,76,-1,   72,-1,76,-1,74,72,69,-1,
            69,-1,72,-1,74,76,74,-1,   74,-1,-1,79,-1,76,74,-1,
            76,-1,79,-1,84,-1,81,79,   76,-1,-1,72,74,-1,76,-1,
            81,-1,79,-1,76,-1,74,72,   74,-1,72,-1,71,-1,-1,-1,

            67,-1,-1,72,-1,-1,76,-1,   74,-1,72,-1,-1,-1,69,-1,
            69,-1,-1,72,-1,-1,77,-1,   76,-1,74,-1,-1,-1,-1,-1,
            79,-1,-1,76,-1,-1,72,-1,   76,-1,74,-1,72,-1,69,-1,
            72,-1,69,-1,72,-1,74,-1,   71,-1,74,-1,79,-1,-1,-1,
        };

        /// <summary>곡 전체 샘플 (모노). 무거우니 백그라운드 스레드에서 불러도 돼요.</summary>
        public static float[] Render()
        {
            int len = Mathf.RoundToInt(Bar * Bars * SR);
            var d = new float[len];
            var rng = new System.Random(11);
            float eighth = Beat / 2;

            for (int bar = 0; bar < Bars; bar++)
            {
                int c = (bar / 2) % 4;
                float t0 = bar * Bar;

                // 화음: 마디 처음에 천천히 피어나는 부드러운 소리
                foreach (int n in Chord[c]) Pad(d, t0, Bar * 1.05f, Midi(n), 0.055f);
                // 2박·4박 뒤에 살짝 치는 건반 (통통)
                foreach (int n in Chord[c])
                {
                    Keys(d, t0 + Beat * 1.5f, Midi(n), 0.03f);
                    Keys(d, t0 + Beat * 3.5f, Midi(n), 0.025f);
                }

                // 베이스: 1박, 3박, 4박 뒤 옥타브
                int r = BassRoot[c];
                Bass(d, t0, Beat * 1.8f, Midi(r), 0.26f);
                Bass(d, t0 + Beat * 2, Beat * 1.3f, Midi(r), 0.2f);
                Bass(d, t0 + Beat * 3.5f, Beat * 0.45f, Midi(r + 12), 0.12f);

                // 작은 북(퉁) 1박·3박, 쉐이커 뒷박
                Kick(d, t0, 0.16f);
                Kick(d, t0 + Beat * 2, 0.11f);
                for (int i = 0; i < 4; i++) Shaker(d, t0 + Beat * i + eighth, i % 2 == 1 ? 0.03f : 0.02f, rng);

                // 멜로디 (오르골)
                for (int i = 0; i < 8; i++)
                {
                    int m = Melody[bar * 8 + i];
                    if (m >= 0) Bell(d, t0 + i * eighth, Midi(m), 0.2f);
                }
            }

            float max = 0;
            foreach (var v in d) max = Mathf.Max(max, Mathf.Abs(v));
            if (max > 0) for (int i = 0; i < len; i++) d[i] *= 0.85f / max;
            return d;
        }

        public static AudioClip Clip(float[] d)
        {
            var c = AudioClip.Create("bgm", d.Length, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        static float Midi(int n) => 440f * Mathf.Pow(2f, (n - 69) / 12f);

        /// <summary>곡 끝을 넘는 소리는 처음으로 넘겨서 반복 이음매가 안 들려요.</summary>
        static void Add(float[] d, int i, float v) => d[i % d.Length] += v;

        static void Bell(float[] d, float start, float f, float amp)
        {
            int s0 = (int)(start * SR), n = (int)(1.6f * SR);
            float w = 2 * Mathf.PI * f / SR;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-3.2f * t);
                float v = Mathf.Sin(w * i) + 0.35f * Mathf.Sin(2 * w * i) * Mathf.Exp(-6f * t) + 0.12f * Mathf.Sin(3.01f * w * i) * Mathf.Exp(-9f * t);
                Add(d, s0 + i, v * env * amp);
            }
        }

        static void Pad(float[] d, float start, float dur, float f, float amp)
        {
            int s0 = (int)(start * SR), n = (int)((dur + 0.4f) * SR);
            float w = 2 * Mathf.PI * f / SR, w2 = 2 * Mathf.PI * f * 1.004f / SR;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Min(1f, t / 0.25f) * (t < dur ? 1f : Mathf.Exp(-8f * (t - dur))) * (1f - 0.3f * t / (dur + 0.4f));
                float v = Mathf.Sin(w * i) + Mathf.Sin(w2 * i) + 0.2f * Mathf.Sin(2 * w * i);
                Add(d, s0 + i, v * 0.5f * env * amp);
            }
        }

        static void Keys(float[] d, float start, float f, float amp)
        {
            int s0 = (int)(start * SR), n = (int)(0.5f * SR);
            float w = 2 * Mathf.PI * f / SR;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-9f * t);
                Add(d, s0 + i, (Mathf.Sin(w * i) + 0.4f * Mathf.Sin(2 * w * i)) * env * amp);
            }
        }

        static void Bass(float[] d, float start, float dur, float f, float amp)
        {
            int s0 = (int)(start * SR), n = (int)((dur + 0.08f) * SR);
            float w = 2 * Mathf.PI * f / SR;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = Mathf.Min(1f, t / 0.012f) * Mathf.Exp(-1.2f * t) * (t < dur ? 1f : Mathf.Exp(-60f * (t - dur)));
                Add(d, s0 + i, (Mathf.Sin(w * i) + 0.25f * Mathf.Sin(2 * w * i)) * env * amp);
            }
        }

        static void Kick(float[] d, float start, float amp)
        {
            int s0 = (int)(start * SR), n = (int)(0.25f * SR);
            float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float f = 45f + 70f * Mathf.Exp(-30f * t);
                ph += 2 * Mathf.PI * f / SR;
                Add(d, s0 + i, Mathf.Sin(ph) * Mathf.Exp(-14f * t) * amp);
            }
        }

        static void Shaker(float[] d, float start, float amp, System.Random rng)
        {
            int s0 = (int)(start * SR), n = (int)(0.07f * SR);
            float y = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float x = (float)(rng.NextDouble() * 2 - 1);
                y += 0.5f * (x - y);
                float env = Mathf.Min(1f, t / 0.01f) * Mathf.Exp(-45f * t);
                Add(d, s0 + i, (x - y) * env * amp);
            }
        }
    }
}
