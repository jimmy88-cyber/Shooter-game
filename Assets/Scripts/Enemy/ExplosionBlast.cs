using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put on an explosion prefab. When the explosion spawns, every EnemyRagdoll in range is killed and thrown
/// away from the blast centre, and the player takes damage that fades with distance.
/// </summary>
public class ExplosionBlast : MonoBehaviour
{
    public float radius = 9f;
    public float blastSpeed = 14f;      // launch speed (m/s) at the centre
    public float upwardModifier = 1.2f; // lifts the bodies so they fly instead of sliding
    public bool needLineOfSight = true; // walls shield enemies and the player

    [Header("Player")]
    public float playerMaxDamage = 70f; // damage at the centre, fades to 0 at the radius

    void Awake()
    {
        if (!enabled) return;

        Vector3 c = transform.position;
        var seen = new HashSet<EnemyRagdoll>();
        var seenBots = new HashSet<DominationFPS.SoldierBot>();
        foreach (var col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Collide))
        {
            var e = col.GetComponentInParent<EnemyRagdoll>();
            if (e != null && seen.Add(e))
            {
                if (!needLineOfSight || !Blocked(c, e.transform.position + Vector3.up * 1.0f))
                    e.Explode(c, radius, blastSpeed, upwardModifier);
            }

            var bot = col.GetComponentInParent<DominationFPS.SoldierBot>();
            if (bot != null && bot.IsAlive && seenBots.Add(bot))
            {
                Vector3 chest = bot.AimPoint;
                float dist = Vector3.Distance(c, chest);
                if (dist < radius && !(needLineOfSight && Blocked(c, chest)))
                {
                    float falloff = Mathf.Clamp01(1f - dist / radius);
                    float dmg = Mathf.Max(25f, playerMaxDamage * 1.4f * falloff);
                    Vector3 pushDir = (chest - c).normalized + Vector3.up * 0.45f;
                    bot.TakeDamage(dmg, DominationFPS.Team.Neutral, "EXPLOSION", "Explosion", false, pushDir.normalized * blastSpeed, chest);
                }
            }
        }

        // Damage active PlayerCombatant (TDM/Domination player)
        var playerCombatant = FindFirstObjectByType<DominationFPS.PlayerCombatant>();
        if (playerCombatant != null && playerCombatant.IsAlive)
        {
            Vector3 chest = playerCombatant.AimPoint;
            float d = Vector3.Distance(c, chest);
            if (d < radius && !(needLineOfSight && Blocked(c, chest)))
            {
                float dmg = playerMaxDamage * Mathf.Clamp01(1f - d / radius);
                Vector3 dir = (chest - c).normalized;
                playerCombatant.TakeDamage(dmg, DominationFPS.Team.Neutral, "EXPLOSION", "Explosion", false, dir * blastSpeed, chest);
            }
        }
        else
        {
            var hp = PlayerHealth.Instance != null ? PlayerHealth.Instance : FindFirstObjectByType<PlayerHealth>();
            if (hp != null && !hp.IsDead)
            {
                Vector3 chest = hp.transform.position + Vector3.up * 1.0f;
                float d = Vector3.Distance(c, chest);
                if (d < radius && !(needLineOfSight && Blocked(c, chest)))
                    hp.TakeDamage(playerMaxDamage * (1f - d / radius));
            }
        }
    }

    bool Blocked(Vector3 c, Vector3 target)
    {
        Vector3 origin = c + Vector3.up * 0.5f;
        Vector3 d = target - origin;
        foreach (var h in Physics.RaycastAll(origin, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<EnemyRagdoll>() != null) continue; // enemies don't shield
            if (h.collider.GetComponentInParent<DominationFPS.SoldierBot>() != null) continue;
            if (h.collider.CompareTag("Player") || h.collider.GetComponentInParent<PlayerJump>() != null || h.collider.GetComponentInParent<DominationFPS.PlayerCombatant>() != null) continue; // neither does the player
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue;         // debris / bullets
            return true;
        }
        return false;
    }

    void OnDrawGizmosSelected() { Gizmos.color = Color.red; Gizmos.DrawWireSphere(transform.position, radius); }
}
