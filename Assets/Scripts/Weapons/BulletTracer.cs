using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Renders thin glowing bullet tracer lines that zip from the muzzle toward the hit point
/// and fade out quickly. Uses a lightweight pool so full-auto and shotgun blasts stay smooth.
/// </summary>
public class BulletTracer : MonoBehaviour
{
    const int MaxPool = 32;
    const float TracerDuration = 0.09f;
    const float StartWidth = 0.015f;
    const float EndWidth = 0.005f;

    static readonly Queue<BulletTracer> inactive = new Queue<BulletTracer>();
    static Material tracerMat;

    LineRenderer lr;
    Vector3 origin;
    Vector3 target;
    float elapsed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        inactive.Clear();
        tracerMat = null;
    }

    static Material GetMaterial()
    {
        if (tracerMat == null)
        {
            tracerMat = Resources.Load<Material>("M_BulletTracer");
            if (tracerMat == null)
            {
                var shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Sprites/Default");
                tracerMat = new Material(shader);
            }
        }
        return tracerMat;
    }

    public static void Spawn(Vector3 start, Vector3 end)
    {
        Vector3 dir = end - start;
        float dist = dir.magnitude;
        if (dist < 0.25f) return;

        // Start slightly forward of the muzzle so it never clips into the near plane
        Vector3 nDir = dir / dist;
        Vector3 pStart = start + nDir * Mathf.Min(0.18f, dist * 0.2f);

        BulletTracer tracer = null;
        while (inactive.Count > 0 && tracer == null)
            tracer = inactive.Dequeue();

        if (tracer == null)
        {
            var go = new GameObject("BulletTracer");
            tracer = go.AddComponent<BulletTracer>();
            tracer.lr = go.AddComponent<LineRenderer>();
            tracer.lr.positionCount = 2;
            tracer.lr.useWorldSpace = true;
            tracer.lr.numCapVertices = 2;
            tracer.lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.lr.receiveShadows = false;
            tracer.lr.sharedMaterial = GetMaterial();
            tracer.lr.startWidth = StartWidth;
            tracer.lr.endWidth = EndWidth;
        }

        tracer.origin = pStart;
        tracer.target = end;
        tracer.elapsed = 0f;
        tracer.gameObject.SetActive(true);
        tracer.UpdateVisual(0f);
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        float t = elapsed / TracerDuration;
        if (t >= 1f)
        {
            gameObject.SetActive(false);
            if (inactive.Count < MaxPool) inactive.Enqueue(this);
            else Destroy(gameObject);
            return;
        }
        UpdateVisual(t);
    }

    void UpdateVisual(float t)
    {
        // Tail catches up smoothly to the impact point while the head reaches target rapidly
        float headT = Mathf.Clamp01(t * 4.5f + 0.35f);
        float tailT = Mathf.Clamp01(t * t * 0.9f);
        Vector3 pTail = Vector3.Lerp(origin, target, tailT);
        Vector3 pHead = Vector3.Lerp(origin, target, headT);

        lr.SetPosition(0, pTail);
        lr.SetPosition(1, pHead);

        float alpha = (1f - t) * (1f - t);
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1.0f, 0.72f, 0.25f), 0f), // warm gold tail
                new GradientColorKey(new Color(1.0f, 0.97f, 0.80f), 1f)  // bright white-gold head
            },
            new[]
            {
                new GradientAlphaKey(0.05f * alpha, 0f),
                new GradientAlphaKey(0.95f * alpha, 0.85f),
                new GradientAlphaKey(1.00f * alpha, 1f)
            }
        );
        lr.colorGradient = grad;
    }
}
