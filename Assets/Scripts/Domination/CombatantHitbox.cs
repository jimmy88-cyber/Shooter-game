using UnityEngine;

namespace DominationFPS
{
    /// <summary>
    /// Hitbox placed on a SoldierBot's body or head collider.
    /// Receives both physical Projectile collisions (from player's Infima Games weapons)
    /// and raycast/hitscan hits (from AI bots). Enforces no friendly fire.
    /// </summary>
    public class CombatantHitbox : MonoBehaviour
    {
        public bool isHead = false;
        public float damageMultiplier = 1f;
        public float playerBulletDamage = 35f;
        public float hitImpulse = 6f;

        SoldierBot owner;

        void Awake()
        {
            owner = GetComponentInParent<SoldierBot>();
        }

        public SoldierBot Owner => owner != null ? owner : (owner = GetComponentInParent<SoldierBot>());

        void OnCollisionEnter(Collision c)
        {
            if (Owner == null) return;
            var proj = c.collider.GetComponent<Projectile>();
            if (proj == null) return;

            // Enforce no friendly fire on player's chosen team (CT or Terrorist)
            Team playerTeam = DominationGameManager.Instance != null
                ? DominationGameManager.Instance.PlayerTeam
                : Team.CounterTerrorist;
            if (Owner.team == playerTeam)
            {
                Destroy(proj.gameObject);
                return;
            }

            Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            Vector3 dir = proj.transform.forward;

            if (Owner.IsAlive)
            {
                string wepName = GetPlayerWeaponName();
                float baseDmg = GetPlayerWeaponDamage(wepName, playerBulletDamage);
                float dmg = baseDmg * damageMultiplier;
                Owner.TakeDamage(dmg, playerTeam, "YOU", wepName, isHead, dir * hitImpulse, point);
                bool killed = !Owner.IsAlive;

                if (DominationHUD.Instance != null)
                    DominationHUD.Instance.ShowHitmarker(isHead, killed);
            }
            else
            {
                // Ragdoll corpse: push the hit bone freely with bullet impulse
                var rb = GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                    rb.AddForceAtPosition(dir * hitImpulse * 1.4f, point, ForceMode.Impulse);
            }

            Destroy(proj.gameObject);
        }

        public void ApplyHitscanDamage(float baseDamage, Team attackerTeam, string attackerName, string weaponName, Vector3 dir, Vector3 hitPoint)
        {
            if (Owner == null || !Owner.IsAlive) return;
            if (Owner.team == attackerTeam) return; // no friendly fire

            Owner.TakeDamage(baseDamage * damageMultiplier, attackerTeam, attackerName, weaponName, isHead, dir * hitImpulse, hitPoint);
        }

        static string GetPlayerWeaponName()
        {
            var ch = FindAnyObjectByType<InfimaGames.LowPolyShooterPack.Character>();
            if (ch != null)
            {
                var inv = ch.GetInventory();
                var wep = inv != null ? inv.GetEquipped() : null;
                if (wep != null)
                {
                    string n = wep.gameObject.name;
                    if (n.Contains("AR_01")) return "AK-74";
                    if (n.Contains("Bennelli_M4")) return "Benelli M4";
                    if (n.Contains("Handgun_03")) return "M1911";
                    if (n.Contains("M4_8")) return "M4A1";
                    if (n.Contains("M107")) return "M107 Sniper";
                    if (n.Contains("M249")) return "M249";
                    if (n.Contains("Uzi")) return "Uzi";
                    return n.Replace("P_LPSP_WEP_", "").Replace("_", " ");
                }
            }
            return "Rifle";
        }

        static float GetPlayerWeaponDamage(string weaponName, float defaultDamage)
        {
            switch (weaponName)
            {
                case "M107 Sniper": return 95f;
                case "Benelli M4":  return 26f;
                case "Uzi":         return 24f;
                case "M249":        return 32f;
                case "M1911":       return 30f;
                case "M4A1":        return 35f;
                case "AK-74":       return 36f;
                default:            return defaultDamage;
            }
        }
    }
}
