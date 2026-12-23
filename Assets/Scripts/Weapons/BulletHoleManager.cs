using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns flat surface-aligned bullet hole decals with a fixed ring-buffer cap
/// so shooting walls and props leaves persistent bullet marks without hurting FPS.
/// </summary>
public static class BulletHoleManager
{
    const int MaxHoles = 80;
    const int MaxActiveDust = 24;
    const float SurfaceOffset = 0.0008f;

    static readonly Queue<GameObject> pool = new Queue<GameObject>(MaxHoles);
    static readonly Queue<GameObject> dustPool = new Queue<GameObject>(MaxActiveDust);
    static Material decalMat;
    static Mesh quadMesh;
    static GameObject impactDustPrefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        pool.Clear();
        dustPool.Clear();
        decalMat = null;
        quadMesh = null;
        impactDustPrefab = null;
    }

    public static void SetImpactVfxPrefab(GameObject prefab)
    {
        impactDustPrefab = prefab;
    }

    public static void SpawnImpactDust(Vector3 point, Vector3 normal)
    {
        if (impactDustPrefab == null) return;

        // Clean up any already-destroyed dust instances at front of queue
        while (dustPool.Count > 0 && dustPool.Peek() == null)
            dustPool.Dequeue();

        // Cap simultaneous dust bursts so heavy bot firefights stay 60+ FPS
        if (dustPool.Count >= MaxActiveDust)
        {
            var oldest = dustPool.Dequeue();
            if (oldest != null) Object.Destroy(oldest);
        }

        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        var fx = Object.Instantiate(impactDustPrefab, point, Quaternion.LookRotation(n));

        // Disable duplicate particle bullet-hole billboard (we already spawn a flush decal via BulletHoleManager.Spawn)
        var holePs = fx.transform.Find("Concrete Bullet Hole Particles");
        if (holePs != null) holePs.gameObject.SetActive(false);

        // Keep bot impact audio subtle and properly 3D spatialized
        var audio = fx.GetComponent<AudioSource>();
        if (audio != null)
        {
            audio.spatialBlend = 1f;
            audio.maxDistance = 18f;
            audio.volume *= 0.35f;
        }

        Object.Destroy(fx, 2.2f);
        dustPool.Enqueue(fx);
    }

    static void EnsureAssets()
    {
        if (decalMat == null)
            decalMat = Resources.Load<Material>("M_BulletHoleDecal");

        if (quadMesh == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quadMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
        }
    }

    public static void Spawn(Vector3 point, Vector3 normal, Transform hitTransform)
    {
        // Never leave bullet holes on soldiers (allies/enemies) or player
        if (hitTransform != null && (
            hitTransform.CompareTag("Player") ||
            hitTransform.GetComponentInParent<DominationFPS.SoldierBot>() != null ||
            hitTransform.GetComponent<DominationFPS.CombatantHitbox>() != null ||
            hitTransform.GetComponentInParent<DominationFPS.PlayerCombatant>() != null))
            return;

        EnsureAssets();
        if (decalMat == null || quadMesh == null) return;

        // Clean any destroyed entries at the front of the queue
        while (pool.Count > 0 && pool.Peek() == null)
            pool.Dequeue();

        GameObject go;
        if (pool.Count >= MaxHoles)
        {
            go = pool.Dequeue();
            if (go == null) go = CreateQuad();
        }
        else
        {
            go = CreateQuad();
        }

        // Snap onto exact collider surface to eliminate sphere-projectile contact skin offset
        Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        if (hitTransform != null)
        {
            var col = hitTransform.GetComponent<Collider>();
            Ray snapRay = new Ray(point + n * 0.06f, -n);
            if (col != null && col.Raycast(snapRay, out RaycastHit colHit, 0.18f))
            {
                point = colHit.point;
                n = colHit.normal;
            }
            else if (Physics.Raycast(snapRay, out RaycastHit worldHit, 0.18f, ~0, QueryTriggerInteraction.Ignore))
            {
                point = worldHit.point;
                n = worldHit.normal;
            }
        }

        // Flush on the wall (0.8mm + tiny jitter; shader uses Offset -2,-2 so zero Z-fighting and zero floating!)
        float offset = SurfaceOffset + Random.Range(0f, 0.0003f);
        go.transform.SetParent(null, false);
        go.transform.position = point + n * offset;
        // Unity's Quad front face points along -Z, so LookRotation(-n) faces outward along +n
        go.transform.rotation = Quaternion.LookRotation(-n) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

        float size = Random.Range(0.13f, 0.19f);
        go.transform.localScale = new Vector3(size, size, 1f);

        // If hitting a dynamic moving object, parent to it so the bullet hole moves with it
        if (hitTransform != null)
        {
            var rb = hitTransform.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
                go.transform.SetParent(hitTransform, true);
        }

        go.SetActive(true);
        pool.Enqueue(go);
    }

    static GameObject CreateQuad()
    {
        var go = new GameObject("BulletHoleDecal");
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = quadMesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = decalMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return go;
    }
}
