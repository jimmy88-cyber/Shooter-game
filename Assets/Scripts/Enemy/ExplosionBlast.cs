using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put on an explosion prefab. When the explosion spawns, every EnemyRagdoll in range
/// is killed and thrown away from the blast centre.
/// </summary>
public class ExplosionBlast : MonoBehaviour
{
    public float radius = 9f;
    public float blastSpeed = 14f;      // launch speed (m/s) at the centre
    public float upwardModifier = 1.2f; // lifts the bodies so they fly instead of sliding
    public bool needLineOfSight = true; // walls shield enemies

    void Start()
    {
        Vector3 c = transform.position;
        var seen = new HashSet<EnemyRagdoll>();
        foreach (var col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Collide))
        {
            var e = col.GetComponentInParent<EnemyRagdoll>();
            if (e == null || !seen.Add(e)) continue;
            if (needLineOfSight && Blocked(c, e)) continue;
            e.Explode(c, radius, blastSpeed, upwardModifier);
        }
    }

    bool Blocked(Vector3 c, EnemyRagdoll e)
    {
        Vector3 origin = c + Vector3.up * 0.5f;
        Vector3 target = e.transform.position + Vector3.up * 1.0f;
        Vector3 d = target - origin;
        foreach (var h in Physics.RaycastAll(origin, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<EnemyRagdoll>() != null) continue; // enemies don't shield
            if (h.collider.CompareTag("Player") || h.collider.GetComponentInParent<PlayerJump>() != null) continue; // the player's own body doesn't shield
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;         // debris / bullets
            return true;
        }
        return false;
    }

    void OnDrawGizmosSelected() { Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position, radius); }
}
