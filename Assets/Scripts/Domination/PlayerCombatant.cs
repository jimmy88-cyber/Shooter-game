using UnityEngine;

namespace DominationFPS
{
    /// <summary>
    /// Attaches to the FPS Player (P_LPSP_FP_CH).
    /// Implements ICombatant (Team.CounterTerrorist), handles player damage/death in Domination mode,
    /// and supports respawning at any CT-owned DominationPoint selected in the Spawn UI.
    /// </summary>
    public class PlayerCombatant : MonoBehaviour, ICombatant
    {
        public float maxHealth = 100f;
        public float spawnProtectionTime = 1.5f;

        [Header("Regeneration")]
        public float regenDelay = 5f;
        public float regenPerSecond = 8f;

        public Team Team { get; private set; } = Team.CounterTerrorist;
        public void SetTeam(Team newTeam) => Team = newTeam;
        public string DisplayName => "YOU";
        public bool IsAlive => !isDead;
        public bool IsPlayer => true;
        public Transform Transform => transform;
        public Vector3 AimPoint => transform.position + Vector3.up * 1.25f;
        public Vector3 EyePoint => transform.position + Vector3.up * 1.6f;

        public float Health { get; private set; }
        public float DamageFlashAlpha { get; private set; }

        bool isDead;
        float spawnProtectedUntil;
        float lastDamageTime = -999f;
        Rigidbody rb;
        Collider rootCollider;
        MonoBehaviour movementScript;
        MonoBehaviour playerJumpScript;
        UnityEngine.InputSystem.PlayerInput playerInput;
        InfimaGames.LowPolyShooterPack.Character fpsCharacter;

        // Death ragdoll & killcam state
        GameObject activeRagdoll;
        Transform ragdollHips;
        GameObject deathCamObj;
        Camera deathCam;
        Transform killerTarget;
        float deathTime;
        Vector3 deathForward;
        Vector3 deathRight;
        readonly System.Collections.Generic.List<Camera> disabledCameras = new System.Collections.Generic.List<Camera>();
        readonly System.Collections.Generic.List<Renderer> disabledRenderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<Canvas> disabledHudCanvases = new System.Collections.Generic.List<Canvas>();

        void Awake()
        {
            Health = maxHealth;
            rb = GetComponent<Rigidbody>();
            rootCollider = GetComponent<Collider>();
            playerInput = GetComponentInChildren<UnityEngine.InputSystem.PlayerInput>(true);
            fpsCharacter = GetComponentInChildren<InfimaGames.LowPolyShooterPack.Character>();
            foreach (var mb in GetComponents<MonoBehaviour>())
            {
                if (mb == null) continue;
                string typeName = mb.GetType().Name;
                if (typeName == "Movement") movementScript = mb;
                else if (typeName == "PlayerJump") playerJumpScript = mb;
            }

            // Disable legacy PlayerHealth so Domination respawn & HUD handle health cleanly
            var legacyHealth = GetComponent<PlayerHealth>();
            if (legacyHealth != null) legacyHealth.enabled = false;
            var legacyHud = GameObject.Find("HealthHUD");
            if (legacyHud != null) legacyHud.SetActive(false);
        }

        void OnEnable()
        {
            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.RegisterCombatant(this);
        }

        void OnDisable()
        {
            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.UnregisterCombatant(this);
        }

        void Start()
        {
            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.RegisterCombatant(this);
        }

        void Update()
        {
            if (DamageFlashAlpha > 0f)
                DamageFlashAlpha = Mathf.MoveTowards(DamageFlashAlpha, 0f, 2.4f * Time.deltaTime);

            if (!isDead && Health < maxHealth && Time.time - lastDamageTime >= regenDelay)
                Health = Mathf.Min(maxHealth, Health + regenPerSecond * Time.deltaTime);

            if (isDead && deathCam != null)
                UpdateDeathCamera();
        }

        public void TakeDamage(float amount, Team attackerTeam, string attackerName, string weaponName, bool isHeadshot, Vector3 impulse, Vector3 hitPoint)
        {
            if (isDead || amount <= 0f) return;
            if (attackerTeam == Team) return;
            if (Time.time < spawnProtectedUntil) return;
            if (DominationGameManager.Instance != null && DominationGameManager.Instance.MatchOver) return;

            lastDamageTime = Time.time;
            Health = Mathf.Max(0f, Health - amount);
            DamageFlashAlpha = Mathf.Clamp01(0.35f + amount / maxHealth);

            if (Health <= 0f)
                Die(attackerTeam, attackerName, weaponName, isHeadshot, impulse, hitPoint);
        }

        void Die(Team killerTeam, string killerName, string weaponName, bool isHeadshot, Vector3 impulse, Vector3 hitPoint)
        {
            if (isDead) return;
            isDead = true;
            deathTime = Time.time;
            deathForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            if (deathForward.sqrMagnitude < 0.01f) deathForward = Vector3.forward;
            deathRight = Vector3.Cross(Vector3.up, deathForward).normalized;

            SetControlLocked(true, false);

            // Disable player capsule & physics while dead so it doesn't push our own ragdoll or block bots
            if (rootCollider != null) rootCollider.enabled = false;
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }

            // Capture player eye pose before disabling FP cameras
            Camera mainCam = Camera.main;
            Vector3 startCamPos = mainCam != null ? mainCam.transform.position : EyePoint;
            Quaternion startCamRot = mainCam != null ? mainCam.transform.rotation : transform.rotation;

            // Clear any leftover death objects before setting up the new killcam
            CleanupDeathObjects();

            // Locate killer bot transform for Phase 2 killcam
            killerTarget = FindKillerTransform(killerName);

            // Hide first-person cameras and arms while dead
            DisablePlayerVisuals();

            // Spawn full-physics SWAT ragdoll at player's exact position
            SpawnPlayerRagdoll(impulse, hitPoint);

            // Spawn cinematic death camera (Phase 1: watch ragdoll fall -> Phase 2: focus on killer bot)
            CreateDeathCamera(startCamPos, startCamRot, mainCam);

            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.ReportKill(killerTeam, killerName, Team, DisplayName, weaponName, isHeadshot, false, true);
        }

        Transform FindKillerTransform(string killerName)
        {
            if (string.IsNullOrEmpty(killerName)) return null;
            var bots = FindObjectsByType<SoldierBot>(FindObjectsSortMode.None);
            for (int i = 0; i < bots.Length; i++)
            {
                if (bots[i] != null && bots[i].DisplayName == killerName)
                    return bots[i].transform;
            }
            return null;
        }

        void DisablePlayerVisuals()
        {
            disabledCameras.Clear();
            foreach (var cam in GetComponentsInChildren<Camera>(true))
            {
                if (cam != null && cam.enabled)
                {
                    cam.enabled = false;
                    disabledCameras.Add(cam);
                }
            }

            disabledRenderers.Clear();
            foreach (var rend in GetComponentsInChildren<Renderer>(true))
            {
                if (rend != null && rend.enabled)
                {
                    rend.enabled = false;
                    disabledRenderers.Add(rend);
                }
            }

            // Hide FPS crosshair & weapon HUD canvas (P_LPSP_UI_Canvas) during death/killcam
            disabledHudCanvases.Clear();
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c != null && c.enabled && c.gameObject.name.Contains("LPSP_UI"))
                {
                    c.enabled = false;
                    disabledHudCanvases.Add(c);
                }
            }
        }

        void RestorePlayerVisuals()
        {
            for (int i = 0; i < disabledCameras.Count; i++)
                if (disabledCameras[i] != null) disabledCameras[i].enabled = true;
            disabledCameras.Clear();

            for (int i = 0; i < disabledRenderers.Count; i++)
                if (disabledRenderers[i] != null) disabledRenderers[i].enabled = true;
            disabledRenderers.Clear();

            for (int i = 0; i < disabledHudCanvases.Count; i++)
                if (disabledHudCanvases[i] != null) disabledHudCanvases[i].enabled = true;
            disabledHudCanvases.Clear();
        }

        void SpawnPlayerRagdoll(Vector3 impulse, Vector3 hitPoint)
        {
            var gm = DominationGameManager.Instance;
            GameObject[] pool = Team == Team.Terrorist ? gm?.tBotPrefabs : gm?.ctBotPrefabs;
            GameObject prefab = (pool != null && pool.Length > 0) ? pool[0] : null;
            if (prefab == null) return;

            Quaternion yawRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            activeRagdoll = Instantiate(prefab, transform.position, yawRot);
            activeRagdoll.name = "PlayerDeathRagdoll";

            // Strip AI, NavMesh, weapon rig, hitboxes, and root collider so pure ragdoll physics takes over
            var bot = activeRagdoll.GetComponent<SoldierBot>();
            if (bot != null) { bot.enabled = false; Destroy(bot); }
            var nav = activeRagdoll.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null) { nav.enabled = false; Destroy(nav); }
            var rig = activeRagdoll.GetComponentInChildren<BotWeaponRig>();
            if (rig != null) { rig.enabled = false; Destroy(rig); }
            var rootCol = activeRagdoll.GetComponent<Collider>();
            if (rootCol != null) rootCol.enabled = false;
            foreach (var hb in activeRagdoll.GetComponentsInChildren<CombatantHitbox>(true))
                Destroy(hb);

            var anim = activeRagdoll.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                ragdollHips = anim.GetBoneTransform(HumanBodyBones.Hips);
                anim.enabled = false;
            }
            if (ragdollHips == null) ragdollHips = activeRagdoll.transform;

            // Activate all ragdoll rigidbodies & apply directional fall impulse
            var rbs = activeRagdoll.GetComponentsInChildren<Rigidbody>(true);
            Vector3 force = impulse.sqrMagnitude > 0.01f
                ? impulse * 2.4f + Vector3.up * 2.0f
                : (-deathForward * 6.5f + Vector3.up * 2.5f);

            Rigidbody nearest = null;
            float bestDist = float.MaxValue;
            foreach (var r in rbs)
            {
                if (r == null || r.gameObject == activeRagdoll) continue;
                r.isKinematic = false;
                r.useGravity = true;
                r.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                float d = (r.worldCenterOfMass - hitPoint).sqrMagnitude;
                if (d < bestDist) { bestDist = d; nearest = r; }
            }
            if (nearest != null)
                nearest.AddForceAtPosition(force, hitPoint, ForceMode.Impulse);
            else if (ragdollHips != null && ragdollHips.TryGetComponent<Rigidbody>(out var hipsRb))
                hipsRb.AddForce(force, ForceMode.Impulse);
        }

        void CreateDeathCamera(Vector3 startPos, Quaternion startRot, Camera referenceCam)
        {
            deathCamObj = new GameObject("PlayerDeathCamera");
            deathCamObj.transform.SetPositionAndRotation(startPos, startRot);
            deathCam = deathCamObj.AddComponent<Camera>();
            deathCam.fieldOfView = 60f;
            deathCam.nearClipPlane = 0.08f;
            deathCam.farClipPlane = 300f;
            deathCam.depth = 50f;
            if (referenceCam != null)
            {
                deathCam.clearFlags = referenceCam.clearFlags;
                deathCam.backgroundColor = referenceCam.backgroundColor;
            }
        }

        void UpdateDeathCamera()
        {
            float elapsed = Time.time - deathTime;
            bool focusKiller = elapsed >= 1.65f && killerTarget != null;

            Vector3 ragPos = ragdollHips != null ? ragdollHips.position + Vector3.up * 0.25f : transform.position + Vector3.up * 0.5f;

            if (!focusKiller)
            {
                // Phase 1: Pull out to third-person and watch the player's ragdoll collapse freely
                Vector3 desiredPos = ragPos - deathForward * 2.8f + deathRight * 0.85f + Vector3.up * 2.15f;
                desiredPos = ClipCameraPosition(ragPos, desiredPos);

                deathCamObj.transform.position = Vector3.Lerp(deathCamObj.transform.position, desiredPos, 5.5f * Time.deltaTime);
                Vector3 lookDir = ragPos - deathCamObj.transform.position;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    deathCamObj.transform.rotation = Quaternion.Slerp(deathCamObj.transform.rotation, targetRot, 7.5f * Time.deltaTime);
                }
                deathCam.fieldOfView = Mathf.Lerp(deathCam.fieldOfView, 58f, 4f * Time.deltaTime);
            }
            else
            {
                // Phase 2: Smoothly pan & zoom toward the killer bot!
                Vector3 killerFocus = killerTarget.position + Vector3.up * 1.35f;
                Vector3 fromKillerToPlayer = (ragPos - killerFocus);
                fromKillerToPlayer.y = 0f;
                if (fromKillerToPlayer.sqrMagnitude < 0.01f) fromKillerToPlayer = -deathForward;
                fromKillerToPlayer.Normalize();

                Vector3 desiredPos = killerFocus + fromKillerToPlayer * 4.2f + Vector3.up * 1.15f;
                desiredPos = ClipCameraPosition(killerFocus, desiredPos);

                deathCamObj.transform.position = Vector3.Lerp(deathCamObj.transform.position, desiredPos, 4.2f * Time.deltaTime);
                Vector3 lookDir = killerFocus - deathCamObj.transform.position;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    deathCamObj.transform.rotation = Quaternion.Slerp(deathCamObj.transform.rotation, targetRot, 6.5f * Time.deltaTime);
                }
                deathCam.fieldOfView = Mathf.Lerp(deathCam.fieldOfView, 44f, 3.5f * Time.deltaTime);
            }
        }

        Vector3 ClipCameraPosition(Vector3 pivot, Vector3 desiredPos)
        {
            Vector3 dir = desiredPos - pivot;
            float dist = dir.magnitude;
            if (dist < 0.1f) return desiredPos;
            RaycastHit[] hits = Physics.SphereCastAll(pivot, 0.22f, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].collider.transform;
                if (ht.IsChildOf(transform)) continue;
                if (activeRagdoll != null && ht.IsChildOf(activeRagdoll.transform)) continue;
                if (killerTarget != null && ht.IsChildOf(killerTarget)) continue;
                if (hits[i].collider.GetComponentInParent<SoldierBot>() != null) continue;
                return pivot + (dir / dist) * Mathf.Max(0.45f, hits[i].distance - 0.2f);
            }
            return desiredPos;
        }

        void CleanupDeathObjects()
        {
            if (deathCamObj != null) { Destroy(deathCamObj); deathCamObj = null; deathCam = null; }
            if (activeRagdoll != null) { Destroy(activeRagdoll); activeRagdoll = null; ragdollHips = null; }
            killerTarget = null;
        }

        public void RespawnAt(Vector3 position, Quaternion rotation)
        {
            isDead = false;
            Health = maxHealth;
            DamageFlashAlpha = 0f;
            lastDamageTime = -999f;
            spawnProtectedUntil = Time.time + spawnProtectionTime;

            CleanupDeathObjects();
            RestorePlayerVisuals();

            if (rootCollider != null) rootCollider.enabled = true;
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = position;
                rb.rotation = rotation;
            }
            transform.SetPositionAndRotation(position, rotation);

            SetControlLocked(false);
        }

        public void SetControlLocked(bool locked, bool unlockCursor = false)
        {
            if (movementScript != null) movementScript.enabled = !locked;
            if (playerJumpScript != null) playerJumpScript.enabled = !locked;
            if (playerInput != null) playerInput.enabled = !locked;

            bool showCursor = locked && unlockCursor;
            if (fpsCharacter != null) fpsCharacter.SetCursorLocked(!showCursor);

            Cursor.lockState = showCursor ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = showCursor;

            if (locked && rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
    }
}
