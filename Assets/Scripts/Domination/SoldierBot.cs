using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace DominationFPS
{
    /// <summary>
    /// Tactical Counter-Strike style AI soldier for both Ally (CT/SWAT) and Enemy (T) teams.
    /// Captures Domination points, spots opposing combatants with line-of-sight checks,
    /// aims its held weapon via BotWeaponRig, fires scheduled bursts, and respawns via DominationGameManager.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class SoldierBot : MonoBehaviour, ICombatant
    {
        [Header("Identity")]
        public Team team = Team.Terrorist;
        public string displayName = "Soldier";
        public string weaponName = "AK-74";
        public float maxHealth = 100f;

        [Header("Movement")]
        public float moveSpeed = 4.3f;
        public float combatStrafeSpeed = 2.6f;
        public float repathInterval = 0.35f;

        [Header("Combat (FPS Tuning)")]
        public float sightRange = 42f;
        public float engageDistance = 24f;
        public float fireRate = 6.5f;         // rounds/sec
        public float bulletDamage = 15f;
        public float reactionDelayMin = 0.25f;
        public float reactionDelayMax = 0.48f;
        public float spreadAngleDeg = 3.2f;
        public int pelletsPerShot = 1;
        public int magSize = 24;
        public float reloadTime = 2.0f;

        public Team Team => team;
        public string DisplayName => displayName;
        public bool IsAlive => !isDead;
        public bool IsPlayer => false;
        public Transform Transform => transform;
        public Vector3 AimPoint => transform.position + Vector3.up * 1.28f;
        public Vector3 EyePoint => transform.position + Vector3.up * 1.58f;
        public float Health { get; private set; }

        NavMeshAgent agent;
        Animator animator;
        Transform visualRoot;
        BotWeaponRig weaponRig;
        Collider rootCollider;
        Rigidbody[] ragdollBodies;
        Collider[] ragdollColliders;

        bool isDead;
        int preferredPointIndex;
        float baseMoveSpeed;
        float gaitOffset;
        float currentLean;
        float prevYaw;

        // Combat state
        ICombatant currentTarget;
        float targetSeenTime;
        float nextScanTime;
        float nextRepathTime;
        float nextShotTime;
        int ammoInMag;
        float reloadEndTime;
        float burstEndTime;
        float nextBurstStartTime;
        float strafeDir = 1f;
        float nextStrafeFlip;
        float nextGrenadeTime;

        static float nextGlobalCtGrenadeTime;
        static float nextGlobalTGrenadeTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBotGrenadeCooldowns()
        {
            nextGlobalCtGrenadeTime = 0f;
            nextGlobalTGrenadeTime = 0f;
        }

        // Patrol / hunt state (Team Deathmatch — free full-map roaming)
        Vector3 patrolDestination;
        bool hasPatrolDestination;
        float nextPatrolPickTime;
        Vector3 lastStuckCheckPos;
        float nextStuckCheckTime;
        Vector3 objectiveOffset;

        static Vector3[] cachedNavMeshPoints;
        static NavMeshPath sharedPathCheck;

        // Overhead Marker
        TextMesh overheadMarker;
        Transform hpBarFill;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            weaponRig = GetComponentInChildren<BotWeaponRig>();
            rootCollider = GetComponent<Collider>();

            // Cache ragdoll bones (all Rigidbodies in child skeleton) and keep them kinematic while alive
            ragdollBodies = GetComponentsInChildren<Rigidbody>(true);
            var ragCols = new List<Collider>();
            foreach (var rb in ragdollBodies)
            {
                if (rb.gameObject == gameObject) continue;
                var col = rb.GetComponent<Collider>();
                if (col != null) ragCols.Add(col);
            }
            ragdollColliders = ragCols.ToArray();
            SetRagdollActive(false);

            if (animator != null)
            {
                animator.applyRootMotion = false;
                visualRoot = animator.transform;
            }
            prevYaw = transform.eulerAngles.y;

            Health = maxHealth;
            ammoInMag = magSize;
            baseMoveSpeed = moveSpeed;
            gaitOffset = Random.Range(0f, Mathf.PI * 2f);

            agent.speed = moveSpeed;
            agent.acceleration = 8.0f;
            agent.angularSpeed = 210f;
            agent.autoBraking = true;
            agent.stoppingDistance = 1.5f;
        }

        void SetRagdollActive(bool active)
        {
            if (ragdollBodies == null) return;
            foreach (var rb in ragdollBodies)
            {
                if (rb == null || rb.gameObject == gameObject) continue;
                rb.isKinematic = !active;
                rb.useGravity = true;
                rb.collisionDetectionMode = active
                    ? CollisionDetectionMode.ContinuousDynamic
                    : CollisionDetectionMode.Discrete;
            }
        }

        public void InitializeBot(int slotIndex)
        {
            preferredPointIndex = slotIndex;
            moveSpeed *= Random.Range(0.92f, 1.08f);
            baseMoveSpeed = moveSpeed;
            agent.speed = moveSpeed;
            agent.avoidancePriority = Random.Range(25, 75);
            objectiveOffset = new Vector3(Random.Range(-2.2f, 2.2f), 0f, Random.Range(-2.2f, 2.2f));
            nextGrenadeTime = Time.time + Random.Range(4.5f, 11.5f);
            BuildOverheadMarker();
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
            if (overheadMarker == null) BuildOverheadMarker();
        }

        void Update()
        {
            if (isDead) return;
            if (DominationGameManager.Instance == null || DominationGameManager.Instance.MatchOver)
            {
                if (agent.isOnNavMesh) agent.isStopped = true;
                UpdateAnimator(0f, false, false);
                return;
            }

            if (Time.time >= nextScanTime)
            {
                nextScanTime = Time.time + 0.18f;
                ScanForTargets();
            }

            bool firingNow = false;
            bool aimingNow = false;

            if (currentTarget != null && currentTarget.IsAlive)
            {
                // Take manual control of facing in combat so NavMeshAgent doesn't fight our aim rotation while strafing
                if (agent.isOnNavMesh) agent.updateRotation = false;
                aimingNow = true;
                firingNow = UpdateCombat();
            }
            else
            {
                if (agent.isOnNavMesh) agent.updateRotation = true;
                currentTarget = null;
                if (weaponRig != null) weaponRig.isAiming = false;
                UpdateObjectiveMovement();
            }

            float speed = agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
            UpdateBodyLean(speed);
            UpdateAnimator(speed, aimingNow, firingNow);
            BillboardOverhead();
        }

        void ScanForTargets()
        {
            var list = DominationGameManager.Instance.AllCombatants;
            ICombatant best = null;
            float bestScore = float.MaxValue;
            Vector3 myEye = EyePoint;

            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || !c.IsAlive || c.Team == team || c.Team == Team.Neutral) continue;

                Vector3 toTarget = c.AimPoint - myEye;
                float dist = toTarget.magnitude;
                if (dist > sightRange) continue;

                if (!HasLineOfSight(myEye, c.AimPoint, c.Transform)) continue;

                // Prefer closer targets, slight hysteresis to keep current target
                float score = dist - (c == currentTarget ? 4f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            if (best != currentTarget)
            {
                currentTarget = best;
                if (currentTarget != null)
                {
                    targetSeenTime = Time.time + Random.Range(reactionDelayMin, reactionDelayMax);
                    nextBurstStartTime = targetSeenTime;
                    burstEndTime = targetSeenTime + Random.Range(0.45f, 0.85f);
                }
            }
        }

        bool HasLineOfSight(Vector3 origin, Vector3 targetPos, Transform targetRoot)
        {
            Vector3 dir = targetPos - origin;
            float dist = dir.magnitude;
            if (dist < 0.2f) return true;

            RaycastHit[] hits = Physics.RaycastAll(origin, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                Transform ht = col.transform;
                if (ht.IsChildOf(transform)) continue; // ignore self
                if (targetRoot != null && ht.IsChildOf(targetRoot)) return true; // clear hit on target!

                // Ignore teammates (ally bots & player) so allies don't block each other's line of sight
                var friendlyHb = col.GetComponent<CombatantHitbox>();
                if (friendlyHb != null && friendlyHb.Owner != null && friendlyHb.Owner.Team == team) continue;
                var friendlyPlayer = col.GetComponentInParent<PlayerCombatant>();
                if (friendlyPlayer != null && friendlyPlayer.Team == team) continue;

                return false; // blocked by wall/cover
            }
            return true;
        }

        bool UpdateCombat()
        {
            Vector3 toTarget = currentTarget.AimPoint - transform.position;
            float dist = toTarget.magnitude;

            // Rotate smoothly to face target
            Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flatDir.sqrMagnitude > 0.01f)
            {
                Quaternion lookRot = Quaternion.LookRotation(flatDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, 9.0f * Time.deltaTime);
            }

            if (weaponRig != null)
            {
                weaponRig.isAiming = true;
                weaponRig.aimWorldPosition = currentTarget.AimPoint;
            }

            // Tactical movement during combat: close in if far, strafe if in engage range
            if (agent.isOnNavMesh && Time.time >= nextRepathTime)
            {
                nextRepathTime = Time.time + 0.3f;
                if (dist > engageDistance)
                {
                    agent.isStopped = false;
                    agent.speed = moveSpeed;
                    agent.SetDestination(currentTarget.Transform.position);
                }
                else
                {
                    if (Time.time >= nextStrafeFlip)
                    {
                        strafeDir = Random.value < 0.5f ? -1f : 1f;
                        nextStrafeFlip = Time.time + Random.Range(1.2f, 2.8f);
                    }
                    float strafeDist = Random.Range(4.0f, 7.5f);
                    Vector3 side = Vector3.Cross(Vector3.up, flatDir.normalized) * strafeDir * strafeDist;
                    Vector3 forwardBias = flatDir.normalized * Random.Range(-2.5f, 3.5f);
                    Vector3 strafeTarget = transform.position + side + forwardBias;
                    if (NavMesh.SamplePosition(strafeTarget, out NavMeshHit hit, 3.5f, NavMesh.AllAreas))
                    {
                        agent.isStopped = false;
                        agent.speed = combatStrafeSpeed;
                        agent.SetDestination(hit.position);
                    }
                }
            }

            // Wait for reaction delay and reload
            if (Time.time < targetSeenTime || Time.time < reloadEndTime)
                return false;

            // Tactical grenade throw (RGD-5 / Flash / Smoke) at mid-range enemies on cooldown
            if (dist >= 6.5f && dist <= 24f && TryThrowTacticalGrenade(currentTarget.Transform.position))
                return false;

            // Burst cadence (pause briefly between bursts like tactical CS bots)
            if (Time.time > burstEndTime)
            {
                if (Time.time < nextBurstStartTime) return false;
                burstEndTime = Time.time + Random.Range(0.4f, 0.85f);
                nextBurstStartTime = burstEndTime + Random.Range(0.35f, 0.7f);
            }

            // Scheduled clock fire rate (from fps-shooter skill)
            float interval = 1f / fireRate;
            if (nextShotTime < Time.time - interval)
                nextShotTime = Time.time;

            bool fired = false;
            while (nextShotTime <= Time.time && ammoInMag > 0)
            {
                FireOneShot();
                ammoInMag--;
                nextShotTime += interval;
                fired = true;

                if (ammoInMag <= 0)
                {
                    reloadEndTime = Time.time + reloadTime;
                    ammoInMag = magSize;
                    break;
                }
            }

            return fired || Time.time <= burstEndTime;
        }

        void FireOneShot()
        {
            Vector3 muzzle = weaponRig != null ? weaponRig.GetMuzzlePosition() : EyePoint;
            Vector3 aimDir = (currentTarget.AimPoint - muzzle).normalized;
            int pellets = Mathf.Max(1, pelletsPerShot);
            Vector3 lastHitPoint = muzzle + aimDir * sightRange;

            for (int p = 0; p < pellets; p++)
            {
                // Disc spread (uniform in a cone, never square!)
                float r = Mathf.Sqrt(Random.value) * spreadAngleDeg;
                float theta = Random.value * Mathf.PI * 2f;
                Quaternion spreadRot = Quaternion.Euler(Mathf.Sin(theta) * r, Mathf.Cos(theta) * r, 0f);
                Vector3 shotDir = (Quaternion.LookRotation(aimDir) * spreadRot) * Vector3.forward;

                Vector3 hitPoint = muzzle + shotDir * sightRange;

                RaycastHit[] hits = Physics.RaycastAll(muzzle, shotDir, sightRange, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col.transform.IsChildOf(transform)) continue; // ignore self

                    hitPoint = hits[i].point;

                    var hitbox = col.GetComponent<CombatantHitbox>();
                    if (hitbox != null)
                    {
                        if (hitbox.Owner != null && hitbox.Owner.Team == team) continue; // shoot past teammates
                        hitbox.ApplyHitscanDamage(bulletDamage, team, displayName, weaponName, shotDir, hitPoint);
                        break;
                    }

                    var playerCombatant = col.GetComponentInParent<PlayerCombatant>();
                    if (playerCombatant != null)
                    {
                        if (playerCombatant.Team == team) continue; // shoot past friendly player
                        playerCombatant.TakeDamage(bulletDamage, team, displayName, weaponName, false, shotDir * 3f, hitPoint);
                        break;
                    }

                    // Hit world geometry — leave a flush bullet hole decal + impact dust puff on walls/props
                    BulletHoleManager.Spawn(hits[i].point, hits[i].normal, col.transform);
                    BulletHoleManager.SpawnImpactDust(hits[i].point, hits[i].normal);
                    break;
                }

                lastHitPoint = hitPoint;
                if (p > 0) BulletTracer.Spawn(muzzle, hitPoint);
            }

            if (weaponRig != null)
                weaponRig.PlayFireEffects(lastHitPoint);
            else
                BulletTracer.Spawn(muzzle, lastHitPoint);
        }

        bool TryThrowTacticalGrenade(Vector3 targetPos)
        {
            if (Time.time < nextGrenadeTime) return false;
            float teamCd = team == Team.CounterTerrorist ? nextGlobalCtGrenadeTime : nextGlobalTGrenadeTime;
            if (Time.time < teamCd) return false;

            var gm = DominationGameManager.Instance;
            if (gm == null) return false;

            // 50% RGD-5 Frag, 25% Flash, 25% Smoke
            float roll = Random.value;
            GrenadeType gType;
            GameObject prefab;
            if (roll < 0.50f && gm.botRgd5Prefab != null)
            {
                gType = GrenadeType.Frag_RGD5;
                prefab = gm.botRgd5Prefab;
            }
            else if (roll < 0.75f && gm.botFlashPrefab != null)
            {
                gType = GrenadeType.Flash;
                prefab = gm.botFlashPrefab;
            }
            else if (gm.botSmokePrefab != null)
            {
                gType = GrenadeType.Smoke;
                prefab = gm.botSmokePrefab;
            }
            else return false;

            nextGrenadeTime = Time.time + Random.Range(11f, 18f);
            if (team == Team.CounterTerrorist) nextGlobalCtGrenadeTime = Time.time + 5.0f;
            else nextGlobalTGrenadeTime = Time.time + 5.0f;

            Vector3 spawnPos = EyePoint + transform.forward * 0.55f + transform.right * 0.18f;
            Vector3 toTarget = (targetPos + Vector3.up * 0.5f) - spawnPos;
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            float horizDist = flat.magnitude;
            Vector3 horizDir = horizDist > 0.01f ? flat / horizDist : transform.forward;

            // Ballistic arc toward target with slight human inaccuracy
            float flightTime = Mathf.Clamp(horizDist / 14.5f, 0.45f, 1.35f);
            float vx = Mathf.Clamp(horizDist / flightTime, 7.5f, 18.5f);
            float vy = Mathf.Clamp((toTarget.y + 0.5f * 9.81f * flightTime * flightTime) / flightTime, 2.2f, 7.5f);
            Vector3 vel = horizDir * vx + Vector3.up * vy
                        + transform.right * Random.Range(-1.1f, 1.1f);

            var obj = Instantiate(prefab, spawnPos, Quaternion.LookRotation(horizDir));
            obj.name = $"BotThrown_{prefab.name}";
            if (gType == GrenadeType.Flash)
                obj.transform.localScale = new Vector3(1.60f, 1.22f, 1.60f);

            var pin = obj.transform.Find("Pin");
            if (pin != null) pin.gameObject.SetActive(false);

            var col = obj.GetComponent<Collider>();
            if (col == null)
            {
                var sc = obj.AddComponent<SphereCollider>();
                sc.radius = 0.055f;
                col = sc;
            }
            col.material = new PhysicsMaterial("BotGrenadeBounce")
            {
                bounciness = 0.36f,
                dynamicFriction = 0.45f,
                staticFriction = 0.5f,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };

            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (c != null && c.enabled) Physics.IgnoreCollision(col, c, true);

            var rb = obj.GetComponent<Rigidbody>();
            if (rb == null) rb = obj.AddComponent<Rigidbody>();
            rb.mass = 0.45f;
            rb.linearDamping = 0.06f;
            rb.angularDamping = 0.35f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = vel;
            rb.angularVelocity = transform.right * 8f + Vector3.up * 3f;

            var tg = obj.AddComponent<ThrownGrenade>();
            tg.grenadeType = gType;
            tg.throwerTeam = team;
            tg.throwerName = displayName;
            tg.fuseTime = gType == GrenadeType.Frag_RGD5 ? 2.5f : (gType == GrenadeType.Flash ? 1.5f : 1.6f);
            tg.explosionVfxPrefab = gm.botExplosionVfxPrefab;

            // Brief pause after throwing before resuming gunfire
            nextShotTime = Time.time + 0.55f;
            return true;
        }

        void UpdateObjectiveMovement()
        {
            if (!agent.isOnNavMesh) return;

            // Natural speed modulation: slight gait variation + slow down smoothly on sharp turns
            float gaitWave = 1f + Mathf.Sin(Time.time * 2.1f + gaitOffset) * 0.055f;
            float turnSlowdown = 1f;
            Vector3 desired = agent.desiredVelocity; desired.y = 0f;
            if (desired.sqrMagnitude > 0.25f)
            {
                float angle = Vector3.Angle(transform.forward, desired);
                turnSlowdown = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(25f, 110f, angle));
            }
            agent.speed = baseMoveSpeed * gaitWave * turnSlowdown;

            if (Time.time < nextRepathTime) return;
            nextRepathTime = Time.time + repathInterval;

            // Detect stuck bots and pick a fresh direction immediately
            bool stuck = false;
            if (Time.time >= nextStuckCheckTime)
            {
                if (hasPatrolDestination && (transform.position - lastStuckCheckPos).sqrMagnitude < 0.35f)
                    stuck = true;
                lastStuckCheckPos = transform.position;
                nextStuckCheckTime = Time.time + 2.2f;
            }

            bool arrived = !hasPatrolDestination ||
                           stuck ||
                           (!agent.pathPending && agent.remainingDistance <= 2.4f) ||
                           Time.time >= nextPatrolPickTime;

            if (arrived)
            {
                patrolDestination = ChooseTacticalPatrolPoint();
                hasPatrolDestination = true;
                nextPatrolPickTime = Time.time + Random.Range(6.0f, 11.0f);
                agent.isStopped = false;
                agent.SetDestination(patrolDestination);
            }
            else if (agent.isStopped)
            {
                agent.isStopped = false;
                agent.SetDestination(patrolDestination);
            }
        }

        static void EnsureNavMeshPointsCached()
        {
            if (cachedNavMeshPoints != null && cachedNavMeshPoints.Length > 0) return;
            var tri = NavMesh.CalculateTriangulation();
            var list = new List<Vector3>(tri.vertices.Length);
            for (int i = 0; i < tri.vertices.Length; i++)
            {
                Vector3 v = tri.vertices[i];
                if (v.y <= 1.2f) list.Add(v);
            }
            cachedNavMeshPoints = list.ToArray();
        }

        bool IsReachablePoint(Vector3 candidate, out Vector3 snapped)
        {
            snapped = candidate;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                return false;
            if (sharedPathCheck == null) sharedPathCheck = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, sharedPathCheck) || sharedPathCheck.status != NavMeshPathStatus.PathComplete)
                return false;
            snapped = hit.position;
            return true;
        }

        Vector3 ChooseTacticalPatrolPoint()
        {
            var gm = DominationGameManager.Instance;
            if (gm == null) return transform.position;
            EnsureNavMeshPointsCached();

            float roll = Random.value;

            // 1) 60% Free full-map roaming: pick any reachable NavMesh spot across left, right, center, alleys
            if (roll < 0.60f && cachedNavMeshPoints != null && cachedNavMeshPoints.Length > 0)
            {
                for (int attempt = 0; attempt < 16; attempt++)
                {
                    Vector3 raw = cachedNavMeshPoints[Random.Range(0, cachedNavMeshPoints.Length)];
                    raw += new Vector3(Random.Range(-2.5f, 2.5f), 0f, Random.Range(-2.5f, 2.5f));
                    float distSq = (raw - transform.position).sqrMagnitude;
                    if (distSq < 81f) continue; // at least 9m away so bots actually travel around the map
                    if (IsReachablePoint(raw, out Vector3 snapped))
                        return snapped;
                }
            }

            // 2) 25% Side-flank push: pick a random left or right flank around mid-map or an enemy
            if (roll < 0.85f)
            {
                float flankSign = Random.value < 0.5f ? -1f : 1f;
                Vector3 a = gm.ctBase != null ? gm.ctBase.transform.position : new Vector3(10f, 0f, -12f);
                Vector3 b = gm.tBase != null ? gm.tBase.transform.position : new Vector3(10f, 0f, 40f);
                Vector3 mid = Vector3.Lerp(a, b, Random.Range(0.15f, 0.85f));
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    Vector3 flank = mid + new Vector3(flankSign * Random.Range(8f, 20f), 0f, Random.Range(-10f, 10f));
                    if (IsReachablePoint(flank, out Vector3 snapped))
                        return snapped;
                }
            }

            // 3) 15% Hunt toward a random living enemy with wide left/right flank offset
            var enemies = new List<ICombatant>();
            var all = gm.AllCombatants;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c != null && c.IsAlive && c.Team != team && c.Team != Team.Neutral)
                    enemies.Add(c);
            }
            if (enemies.Count > 0)
            {
                var target = enemies[Random.Range(0, enemies.Count)];
                Vector3 candidate = target.Transform.position + new Vector3(Random.Range(-10f, 10f), 0f, Random.Range(-8f, 8f));
                if (IsReachablePoint(candidate, out Vector3 snapped))
                    return snapped;
                if (IsReachablePoint(target.Transform.position, out Vector3 snapped2))
                    return snapped2;
            }

            // Fallback: any valid cached NavMesh point
            if (cachedNavMeshPoints != null && cachedNavMeshPoints.Length > 0)
            {
                Vector3 fallback = cachedNavMeshPoints[Random.Range(0, cachedNavMeshPoints.Length)];
                if (IsReachablePoint(fallback, out Vector3 snapped))
                    return snapped;
            }

            return transform.position;
        }

        void UpdateBodyLean(float speed)
        {
            if (visualRoot == null || Time.deltaTime <= 0.0001f) return;
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(prevYaw, yaw) / Time.deltaTime;
            prevYaw = yaw;
            float speedFactor = Mathf.Clamp01(speed / Mathf.Max(0.5f, baseMoveSpeed));
            float targetLean = Mathf.Clamp(-yawRate * 0.05f, -8f, 8f) * speedFactor;
            currentLean = Mathf.Lerp(currentLean, targetLean, 7.5f * Time.deltaTime);
            var e = visualRoot.localEulerAngles;
            visualRoot.localRotation = Quaternion.Euler(0f, e.y, currentLean);
        }

        void UpdateAnimator(float speed, bool aiming, bool firing)
        {
            if (animator == null) return;
            animator.SetFloat("Speed", speed, 0.16f, Time.deltaTime);
            animator.SetBool("IsAiming", aiming);
            animator.SetBool("IsFiring", firing);

            // Match Walk animation playback speed to actual ground velocity so feet never ice-skate
            var st = animator.GetCurrentAnimatorStateInfo(0);
            if (st.IsName("Walk") && speed > 0.15f)
                animator.speed = Mathf.Clamp(speed / 3.4f, 0.5f, 1.35f);
            else
                animator.speed = 1f;
        }

        public void TakeDamage(float amount, Team attackerTeam, string attackerName, string usedWeapon, bool isHeadshot, Vector3 impulse, Vector3 hitPoint)
        {
            if (isDead || amount <= 0f) return;
            if (attackerTeam == team) return; // no friendly fire

            Health = Mathf.Max(0f, Health - amount);
            UpdateHealthBarVisual();

            // Alert bot to look around if shot from behind
            if (currentTarget == null)
                nextScanTime = 0f;

            if (Health <= 0f)
                Die(attackerTeam, attackerName, usedWeapon, isHeadshot, impulse, hitPoint);
        }

        void Die(Team killerTeam, string killerName, string usedWeapon, bool isHeadshot, Vector3 impulse, Vector3 hitPoint)
        {
            if (isDead) return;
            isDead = true;

            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.UnregisterCombatant(this);

            if (agent != null)
            {
                if (agent.isOnNavMesh) agent.isStopped = true;
                agent.enabled = false;
            }

            // Disable root capsule so ragdoll limbs collide freely with the floor & walls
            if (rootCollider != null) rootCollider.enabled = false;

            if (overheadMarker != null) overheadMarker.gameObject.SetActive(false);

            if (weaponRig != null)
            {
                weaponRig.isAiming = false;
                weaponRig.DropWeaponOnDeath();
            }

            if (animator != null) animator.enabled = false;

            // Activate full physics Ragdoll and apply directional bullet force!
            SetRagdollActive(true);
            if (ragdollBodies != null && ragdollBodies.Length > 0)
            {
                Vector3 force = impulse.sqrMagnitude > 0.01f
                    ? impulse * (isHeadshot ? 3.2f : 2.2f)
                    : (-transform.forward + Vector3.up * 0.25f) * 8f;

                Rigidbody nearest = null;
                float bestDist = float.MaxValue;
                foreach (var rb in ragdollBodies)
                {
                    if (rb == null || rb.gameObject == gameObject) continue;
                    float d = (rb.worldCenterOfMass - hitPoint).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; nearest = rb; }
                }
                if (nearest != null)
                    nearest.AddForceAtPosition(force, hitPoint, ForceMode.Impulse);
            }

            bool killerIsPlayer = killerName == "YOU";
            if (DominationGameManager.Instance != null)
                DominationGameManager.Instance.ReportKill(killerTeam, killerName, team, displayName, usedWeapon, isHeadshot, killerIsPlayer, false);

            Destroy(gameObject, 7f);
        }

        void BuildOverheadMarker()
        {
            if (overheadMarker != null) return;
            var markerGo = new GameObject("OverheadMarker");
            markerGo.transform.SetParent(transform, false);
            markerGo.transform.localPosition = new Vector3(0f, 2.08f, 0f);

            overheadMarker = markerGo.AddComponent<TextMesh>();
            Team playerTeam = DominationGameManager.Instance != null
                ? DominationGameManager.Instance.PlayerTeam
                : Team.CounterTerrorist;
            overheadMarker.text = team == playerTeam ? $"▼ {displayName}" : "◆";
            overheadMarker.fontSize = 32;
            overheadMarker.characterSize = 0.055f;
            overheadMarker.anchor = TextAnchor.MiddleCenter;
            overheadMarker.alignment = TextAlignment.Center;
            overheadMarker.fontStyle = FontStyle.Bold;
            overheadMarker.color = TeamInfo.GetColor(team);

            // Mini HP bar below marker
            var barBg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            barBg.name = "HpBg";
            Destroy(barBg.GetComponent<Collider>());
            barBg.transform.SetParent(markerGo.transform, false);
            barBg.transform.localPosition = new Vector3(0f, -0.14f, 0f);
            barBg.transform.localScale = new Vector3(0.65f, 0.07f, 1f);
            var bgMat = new Material(Shader.Find("Sprites/Default"));
            bgMat.color = new Color(0f, 0f, 0f, 0.65f);
            barBg.GetComponent<Renderer>().sharedMaterial = bgMat;

            var barFill = GameObject.CreatePrimitive(PrimitiveType.Quad);
            barFill.name = "HpFill";
            Destroy(barFill.GetComponent<Collider>());
            barFill.transform.SetParent(markerGo.transform, false);
            barFill.transform.localPosition = new Vector3(0f, -0.14f, -0.01f);
            barFill.transform.localScale = new Vector3(0.62f, 0.05f, 1f);
            var fillMat = new Material(Shader.Find("Sprites/Default"));
            fillMat.color = TeamInfo.GetColor(team);
            barFill.GetComponent<Renderer>().sharedMaterial = fillMat;
            hpBarFill = barFill.transform;
        }

        void UpdateHealthBarVisual()
        {
            if (hpBarFill == null) return;
            float pct = Mathf.Clamp01(Health / maxHealth);
            hpBarFill.localScale = new Vector3(0.62f * pct, 0.05f, 1f);
        }

        void BillboardOverhead()
        {
            if (overheadMarker == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 dir = overheadMarker.transform.position - cam.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                overheadMarker.transform.rotation = Quaternion.LookRotation(dir);
        }
    }
}
