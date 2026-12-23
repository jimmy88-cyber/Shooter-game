using UnityEngine;

namespace DominationFPS
{
    /// <summary>
    /// Synthesizes heavy, punchy Counter-Strike style rifle and shotgun gunfire audio:
    /// deep sub-bass chest thump + supersonic crack + gritty distortion + outdoor echo tail.
    /// Used by both AI bots (AK-74 / M4A1) and layered onto the player's own weapons.
    /// </summary>
    public static class GunfireAudioSynth
    {
        static AudioClip ak74Clip;
        static AudioClip m4a1Clip;
        static AudioClip playerRiflePunch;
        static AudioClip playerShotgunBoom;
        static AudioSource playerAudioSource;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ak74Clip = null;
            m4a1Clip = null;
            playerRiflePunch = null;
            playerShotgunBoom = null;
            playerAudioSource = null;
        }

        public static void PlayBotShot(AudioSource src, bool isTerrorist)
        {
            if (src == null) return;
            EnsureClips();
            src.maxDistance = 65f;
            src.minDistance = 6f;
            src.pitch = Random.Range(0.93f, 1.06f);
            src.PlayOneShot(isTerrorist ? ak74Clip : m4a1Clip, 0.92f);
        }

        public static void PlayPlayerPunch(Vector3 worldPos, bool isShotgun)
        {
            EnsureClips();
            if (playerAudioSource == null)
            {
                var go = new GameObject("PlayerGunfirePunchAudio");
                playerAudioSource = go.AddComponent<AudioSource>();
                playerAudioSource.spatialBlend = 0f; // 2D first-person punch
                playerAudioSource.playOnAwake = false;
            }
            playerAudioSource.pitch = Random.Range(0.95f, 1.05f);
            playerAudioSource.PlayOneShot(isShotgun ? playerShotgunBoom : playerRiflePunch, isShotgun ? 0.95f : 0.78f);
        }

        static void EnsureClips()
        {
            if (ak74Clip == null)
                ak74Clip = BuildAggressiveShot("AK74_Heavy", 0.34f, baseFreq: 88f, crackFreq: 1650f, grit: 2.8f, tailDecay: 10.5f, seed: 101);
            if (m4a1Clip == null)
                m4a1Clip = BuildAggressiveShot("M4A1_Tactical", 0.28f, baseFreq: 112f, crackFreq: 2100f, grit: 2.3f, tailDecay: 13.0f, seed: 202);
            if (playerRiflePunch == null)
                playerRiflePunch = BuildAggressiveShot("Player_RiflePunch", 0.32f, baseFreq: 76f, crackFreq: 1900f, grit: 3.1f, tailDecay: 11.5f, seed: 303);
            if (playerShotgunBoom == null)
                playerShotgunBoom = BuildAggressiveShot("Player_ShotgunBoom", 0.44f, baseFreq: 55f, crackFreq: 1200f, grit: 3.6f, tailDecay: 7.5f, seed: 404);
        }

        static AudioClip BuildAggressiveShot(string name, float duration, float baseFreq, float crackFreq, float grit, float tailDecay, int seed)
        {
            int sr = 44100;
            int len = Mathf.Max(1, (int)(sr * duration));
            float[] data = new float[len];
            var rng = new System.Random(seed);

            float lp = 0f;
            float bp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // 1. Initial supersonic muzzle crack (first 8ms, razor sharp)
                float crackEnv = Mathf.Exp(-t * 220f);
                float crack = (white * 0.85f + Mathf.Sin(2f * Mathf.PI * crackFreq * t) * 0.4f) * crackEnv * 1.4f;

                // 2. Heavy chest-thumping sub-bass pitch drop (baseFreq -> 0.45*baseFreq)
                float pitchSweep = baseFreq * (0.45f + 0.55f * Mathf.Exp(-t * 38f));
                float subEnv = Mathf.Exp(-t * 22f);
                float sub = Mathf.Sin(2f * Mathf.PI * pitchSweep * t) * subEnv * 1.15f;

                // 3. Aggressive mid-range propellant roar (filtered noise)
                lp = Mathf.Lerp(lp, white, 0.22f);
                bp = Mathf.Lerp(bp, white - lp, 0.35f);
                float bodyEnv = Mathf.Exp(-t * 28f);
                float body = (lp * 0.9f + bp * 0.85f) * bodyEnv * 1.1f;

                // 4. Outdoor urban canyon echo/tail
                float tailEnv = Mathf.Exp(-t * tailDecay) * (1f - Mathf.Exp(-t * 60f));
                float tail = lp * tailEnv * 0.42f;

                // Soft-clip saturation for aggressive, loud punch without harsh digital clipping
                float raw = (crack + sub + body + tail) * grit;
                data[i] = (float)System.Math.Tanh(raw) * 0.95f;
            }

            var clip = AudioClip.Create(name, len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
