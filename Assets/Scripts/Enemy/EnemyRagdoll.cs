using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Enemy health + ragdoll. Bones are kinematic while alive; on death the
/// animator/AI are disabled and the bones switch to physics.
/// </summary>
[DisallowMultipleComponent]
public class EnemyRagdoll : MonoBehaviour
{
    [SerializeField] float maxHealth = 100f;
    [SerializeField] Collider mainCollider;
    [SerializeField] Animator animator;
    [SerializeField] Behaviour[] disableOnDeath;
    [SerializeField] float despawnDelay = 10f; // 0 = never despawn
    public UnityEvent onDeath;

    public float Health { get; private set; }
    public bool IsDead { get; private set; }

    Rigidbody[] bones;

    void Awake()
    {
        Health = maxHealth;
        bones = GetComponentsInChildren<Rigidbody>();
        SetRagdoll(false);
    }

    public void TakeDamage(float damage, Vector3 force = default, Vector3 point = default)
    {
        if (IsDead) return;
        Health -= damage;
        if (Health <= 0f) Die(force, point);
    }

    public void Die(Vector3 force = default, Vector3 point = default)
    {
        if (IsDead) return;
        IsDead = true;

        if (animator) animator.enabled = false;
        if (disableOnDeath != null)
            foreach (var b in disableOnDeath) if (b) b.enabled = false;
        if (mainCollider) mainCollider.enabled = false;

        SetRagdoll(true);

        if (force != Vector3.zero)
        {
            Rigidbody nearest = null;
            float best = float.MaxValue;
            foreach (var rb in bones)
            {
                float d = (rb.worldCenterOfMass - point).sqrMagnitude;
                if (d < best) { best = d; nearest = rb; }
            }
            if (nearest) nearest.AddForceAtPosition(force, point, ForceMode.Impulse);
        }

        onDeath?.Invoke();
        if (despawnDelay > 0f) Destroy(gameObject, despawnDelay);
    }

    /// <summary>Kills the enemy (if alive) and blasts every bone away from the explosion centre.
    /// speed = launch speed (m/s) at the centre, fades to 0 at radius.</summary>
    public void Explode(Vector3 center, float radius, float speed, float upward)
    {
        Die();
        foreach (var rb in bones)
            rb.AddExplosionForce(speed, center, radius, upward, ForceMode.VelocityChange);
    }

    void SetRagdoll(bool on)
    {
        foreach (var rb in bones)
        {
            rb.isKinematic = !on;
            rb.collisionDetectionMode = on ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
        }
    }

    [ContextMenu("Test: Die")]
    void TestDie() { Die(transform.forward * -8f, transform.position + Vector3.up * 1.4f); }
}
