using System.Collections;
using System.Collections.Generic;
using DominationFPS;
using UnityEngine;
using UnityEngine.AI;

public enum GrenadeType
{
    Frag_RGD5,
    Flash,
    Smoke
}

/// <summary>
/// Physical thrown grenade supporting RGD-5 (Frag), Flash (Flashbang), and Smoke (Tactical Smoke).
/// </summary>
public class ThrownGrenade : MonoBehaviour
{
    public static readonly List<ThrownGrenade> ActiveFragGrenades = new List<ThrownGrenade>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticList()
    {
        ActiveFragGrenades.Clear();
    }

    public GrenadeType grenadeType = GrenadeType.Frag_RGD5;
    public Team throwerTeam = Team.CounterTerrorist;
    public string throwerName = "YOU";
    public float fuseTime = 2.4f;
    public GameObject explosionVfxPrefab;

    [Header("Frag (RGD-5)")]
    public float fragRadius = 8.0f;
    public float fragMaxDamage = 140f;

    [Header("Flash")]
    public float flashRadius = 18.0f;
    public float botBlindDuration = 3.2f;

    [Header("Smoke")]
    public float smokeDuration = 12.0f;
    public float smokeRadius = 4.5f;

    private bool detonated;
    private float lastBounceTime;

    private static Texture2D sharedSmokeTex;
    private static AudioClip sharedBangClip;
    private static AudioClip sharedBounceClip;
    private static AudioClip sharedHissClip;

    private void Start()
    {
        if (grenadeType == GrenadeType.Frag_RGD5 && !ActiveFragGrenades.Contains(this))
            ActiveFragGrenades.Add(this);
        StartCoroutine(FuseRoutine());
    }

    private void OnDestroy()
    {
        ActiveFragGrenades.Remove(this);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (detonated) return;
        if (Time.time - lastBounceTime < 0.12f) return;
        if (collision.relativeVelocity.magnitude < 1.0f) return;

        lastBounceTime = Time.time;
        EnsureProceduralAudio();
        if (sharedBounceClip != null)
            AudioSource.PlayClipAtPoint(sharedBounceClip, transform.position, Mathf.Clamp01(collision.relativeVelocity.magnitude * 0.08f) * 0.55f);
    }

    private IEnumerator FuseRoutine()
    {
        yield return new WaitForSeconds(fuseTime);
        Detonate();
    }

    private void Detonate()
    {
        if (detonated) return;
        detonated = true;
        ActiveFragGrenades.Remove(this);

        Vector3 pos = transform.position;
        EnsureProceduralAudio();

        switch (grenadeType)
        {
            case GrenadeType.Frag_RGD5:
                DetonateFrag(pos);
                Destroy(gameObject);
                break;

            case GrenadeType.Flash:
                DetonateFlash(pos);
                Destroy(gameObject);
                break;

            case GrenadeType.Smoke:
                StartCoroutine(SmokeCloudRoutine(pos));
                break;
        }
    }

    private void DetonateFrag(Vector3 pos)
    {
        if (explosionVfxPrefab != null)
        {
            var fx = Instantiate(explosionVfxPrefab, pos, Quaternion.identity);
            Destroy(fx, 4.5f);
        }

        if (sharedBangClip != null)
            AudioSource.PlayClipAtPoint(sharedBangClip, pos, 0.95f);

        // Damage all opposing bots & player within blast radius (blocked by solid walls)
        bool isPlayerThrow = throwerName == "YOU";
        bool hitAnyEnemy = false;
        bool killedAnyEnemy = false;

        var bots = FindObjectsByType<SoldierBot>(FindObjectsSortMode.None);
        foreach (var bot in bots)
        {
            if (bot == null || !bot.IsAlive) continue;
            if (bot.team == throwerTeam) continue; // no friendly fire on thrower's teammates

            Vector3 targetPos = bot.transform.position + Vector3.up * 1.0f;
            float dist = Vector3.Distance(pos, targetPos);
            if (dist > fragRadius) continue;
            if (!HasLineOfSight(pos + Vector3.up * 0.15f, targetPos, bot.transform)) continue;

            float falloff = 1f - Mathf.Clamp01(dist / fragRadius);
            float dmg = fragMaxDamage * Mathf.Lerp(0.25f, 1f, falloff);
            Vector3 push = (targetPos - pos).normalized * (12f * falloff + 4f) + Vector3.up * 3f;

            bot.TakeDamage(dmg, throwerTeam, throwerName, "RGD-5", false, push, targetPos);
            hitAnyEnemy = true;
            if (!bot.IsAlive) killedAnyEnemy = true;
        }

        if (isPlayerThrow && hitAnyEnemy && DominationHUD.Instance != null)
            DominationHUD.Instance.ShowHitmarker(false, killedAnyEnemy);

        // Damage player if thrown by enemy team (full damage) or if player threw it too close to themselves (65% self-damage)
        var player = FindAnyObjectByType<PlayerCombatant>();
        if (player != null && player.IsAlive && (throwerTeam != player.Team || isPlayerThrow))
        {
            Vector3 pPos = player.transform.position + Vector3.up * 1.0f;
            float dist = Vector3.Distance(pos, pPos);
            if (dist <= fragRadius && HasLineOfSight(pos + Vector3.up * 0.15f, pPos, player.transform))
            {
                float falloff = 1f - Mathf.Clamp01(dist / fragRadius);
                float dmgMult = isPlayerThrow ? 0.65f : 0.85f;
                float pDmg = fragMaxDamage * dmgMult * falloff;
                Team attackerTeam = isPlayerThrow
                    ? (player.Team == Team.CounterTerrorist ? Team.Terrorist : Team.CounterTerrorist)
                    : throwerTeam;
                string killerLabel = isPlayerThrow ? "RGD-5" : throwerName;
                player.TakeDamage(pDmg, attackerTeam, killerLabel, "RGD-5", false, (pPos - pos).normalized * 4f, pPos);
            }
        }

        // Trigger nearby explosive barrels / gas tanks
        var cols = Physics.OverlapSphere(pos, fragRadius * 0.85f);
        foreach (var c in cols)
        {
            var barrel = c.GetComponentInParent<ExplosiveBarrelScript>();
            if (barrel != null) barrel.explode = true;
            var gas = c.GetComponentInParent<GasTankScript>();
            if (gas != null) gas.isHit = true;
        }
    }

    private void DetonateFlash(Vector3 pos)
    {
        if (sharedBangClip != null)
            AudioSource.PlayClipAtPoint(sharedBangClip, pos, 0.85f);

        // World flash light burst
        var lightObj = new GameObject("FlashbangLight");
        lightObj.transform.position = pos + Vector3.up * 0.25f;
        var lt = lightObj.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.color = new Color(1f, 0.98f, 0.92f);
        lt.range = 24f;
        lt.intensity = 18f;
        Destroy(lightObj, 0.22f);

        // Blind player if within range and line of sight
        var cam = Camera.main;
        if (cam != null)
        {
            float dist = Vector3.Distance(pos, cam.transform.position);
            if (dist <= flashRadius && HasLineOfSight(pos + Vector3.up * 0.15f, cam.transform.position, cam.transform.root))
            {
                Vector3 toFlash = (pos - cam.transform.position).normalized;
                float facing = Vector3.Dot(cam.transform.forward, toFlash); // 1 = staring right at it
                float distFactor = 1f - Mathf.Clamp01(dist / flashRadius);
                float facingFactor = facing > 0.15f ? Mathf.Lerp(0.45f, 1f, facing) : 0.2f;
                float intensity = Mathf.Clamp01(distFactor * facingFactor * 1.35f);
                if (intensity > 0.12f)
                    PlayerGrenadeController.TriggerFlashBlind(intensity);
            }
        }

        // Briefly stun/blind opposing bots within range + LOS
        var bots = FindObjectsByType<SoldierBot>(FindObjectsSortMode.None);
        foreach (var bot in bots)
        {
            if (bot == null || !bot.IsAlive || bot.team == throwerTeam) continue;
            Vector3 eye = bot.transform.position + Vector3.up * 1.5f;
            float dist = Vector3.Distance(pos, eye);
            if (dist <= flashRadius * 0.75f && HasLineOfSight(pos + Vector3.up * 0.15f, eye, bot.transform))
            {
                bot.StartCoroutine(BlindBotRoutine(bot, botBlindDuration));
            }
        }
    }

    private static IEnumerator BlindBotRoutine(SoldierBot bot, float duration)
    {
        if (bot == null) yield break;
        // Flashed bots keep rushing & firing instead of freezing still — just with wide blind spray!
        float addedSpread = 14f;
        bot.spreadAngleDeg += addedSpread;

        yield return new WaitForSeconds(duration);

        if (bot != null)
            bot.spreadAngleDeg = Mathf.Max(1.5f, bot.spreadAngleDeg - addedSpread);
    }

    private IEnumerator SmokeCloudRoutine(Vector3 pos)
    {
        if (sharedHissClip != null)
            AudioSource.PlayClipAtPoint(sharedHissClip, pos, 0.7f);

        EnsureSmokeTexture();

        var cloudObj = new GameObject("SmokeGrenadeCloud");
        cloudObj.transform.position = pos + Vector3.up * 0.25f;

        var ps = cloudObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = smokeDuration;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4.2f, 5.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(2.4f, 4.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.84f, 0.86f, 0.88f, 0.88f),
            new Color(0.72f, 0.75f, 0.78f, 0.82f));
        main.gravityModifier = -0.04f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;

        var emission = ps.emission;
        emission.rateOverTime = 22f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.85f;

        var limitVel = ps.limitVelocityOverLifetime;
        limitVel.enabled = true;
        limitVel.limit = 0.7f;
        limitVel.dampen = 0.25f;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.86f, 0.88f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.14f), new GradientAlphaKey(0.86f, 0.75f), new GradientAlphaKey(0f, 1f) }
        );
        colLife.color = new ParticleSystem.MinMaxGradient(grad);

        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = true;
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.45f));

        var rend = cloudObj.GetComponent<ParticleSystemRenderer>();
        var mat = new Material(Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        mat.mainTexture = sharedSmokeTex;
        mat.SetFloat("_Mode", 2f);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = 3000;
        rend.material = mat;

        ps.Play();

        yield return new WaitForSeconds(smokeDuration + 5.5f);
        if (cloudObj != null) Destroy(cloudObj);
        if (gameObject != null) Destroy(gameObject);
    }

    private static bool HasLineOfSight(Vector3 from, Vector3 to, Transform targetRoot)
    {
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.05f) return true;

        var hits = Physics.RaycastAll(from, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            var t = hits[i].collider.transform;
            if (targetRoot != null && (t == targetRoot || t.IsChildOf(targetRoot)))
                return true;
            if (t.GetComponentInParent<SoldierBot>() != null || t.GetComponentInParent<PlayerCombatant>() != null)
                continue;
            return false; // blocked by wall/prop
        }
        return true;
    }

    private static void EnsureSmokeTexture()
    {
        if (sharedSmokeTex != null) return;
        const int sz = 128;
        const float half = sz * 0.5f;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        var px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a); // smooth radial cloud puff
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        sharedSmokeTex = tex;
    }

    private static void EnsureProceduralAudio()
    {
        if (sharedBangClip == null)
        {
            int sr = 22050;
            int len = sr;
            var data = new float[len];
            var rng = new System.Random(42);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 5.2f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.14f);
                float sub = Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 7f);
                data[i] = Mathf.Clamp((lp * 1.8f + sub * 0.9f) * env, -1f, 1f);
            }
            sharedBangClip = AudioClip.Create("GrenadeBang", len, 1, sr, false);
            sharedBangClip.SetData(data, 0);
        }

        if (sharedBounceClip == null)
        {
            int sr = 22050;
            int len = sr / 8;
            var data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 45f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 1180f * t) * 0.35f) * env;
            }
            sharedBounceClip = AudioClip.Create("GrenadeBounce", len, 1, sr, false);
            sharedBounceClip.SetData(data, 0);
        }

        if (sharedHissClip == null)
        {
            int sr = 22050;
            int len = sr * 2;
            var data = new float[len];
            var rng = new System.Random(99);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Clamp01(t * 5f) * Mathf.Exp(-t * 0.9f);
                data[i] = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.32f * env;
            }
            sharedHissClip = AudioClip.Create("SmokeHiss", len, 1, sr, false);
            sharedHissClip.SetData(data, 0);
        }
    }
}
