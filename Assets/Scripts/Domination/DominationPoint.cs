using System;
using UnityEngine;
using UnityEngine.AI;

namespace DominationFPS
{
    /// <summary>
    /// A Domination capture zone (A, B, C) or a permanent Home Base (CT Base / T Base).
    /// Standing inside captureRadius shifts captureProgress toward your team (-1 = T, +1 = CT).
    /// Once owned by a team, both players and bots of that team can spawn here.
    /// </summary>
    public class DominationPoint : MonoBehaviour
    {
        [Header("Identity")]
        public string pointId = "A";
        public string displayName = "POINT A";
        public bool isHomeBase = false;
        public Team initialOwner = Team.Neutral;

        [Header("Capture Rules")]
        public float captureRadius = 5.5f;
        public float heightTolerance = 3.5f;
        public float captureSpeedPerUnit = 0.22f; // ~4.5s for 1 soldier from neutral to full
        public float maxCaptureMultiplier = 2.5f;

        [Header("Spawn Settings")]
        public float spawnRingRadius = 2.8f;

        public Team Owner { get; private set; }
        /// <summary>-1 = Full Terrorist, 0 = Neutral, +1 = Full Counter-Terrorist.</summary>
        public float CaptureProgress { get; private set; }
        public bool IsContested { get; private set; }
        public int CtInsideCount { get; private set; }
        public int TInsideCount { get; private set; }
        public bool PlayerInside { get; private set; }

        public event Action<DominationPoint, Team, Team> OnOwnerChanged;

        // Visuals built at runtime / setup
        Renderer ringRenderer;
        Renderer beaconRenderer;
        Light zoneLight;
        TextMesh worldLabel;
        Material ringMat;
        Material beaconMat;

        void Awake()
        {
            Owner = initialOwner;
            CaptureProgress = initialOwner == Team.CounterTerrorist ? 1f :
                              initialOwner == Team.Terrorist ? -1f : 0f;
            // Base capture visuals disabled (Team Deathmatch mode)
            var existing = transform.Find("ZoneVisuals");
            if (existing != null) Destroy(existing.gameObject);
        }

        void Update()
        {
            // Base capture mechanics disabled (Team Deathmatch mode)
        }

        void CountCombatantsInside()
        {
            CtInsideCount = 0;
            TInsideCount = 0;
            PlayerInside = false;

            var list = DominationGameManager.Instance.AllCombatants;
            Vector3 center = transform.position;
            float rSq = captureRadius * captureRadius;

            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || !c.IsAlive) continue;
                Transform t = c.Transform;
                if (t == null) continue;

                Vector3 pos = t.position;
                if (Mathf.Abs(pos.y - center.y) > heightTolerance) continue;

                float dx = pos.x - center.x;
                float dz = pos.z - center.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    if (c.Team == Team.CounterTerrorist) CtInsideCount++;
                    else if (c.Team == Team.Terrorist) TInsideCount++;
                    if (c.IsPlayer) PlayerInside = true;
                }
            }

            IsContested = CtInsideCount > 0 && TInsideCount > 0;
        }

        void UpdateCapture(float dt)
        {
            if (IsContested) return;

            int diff = CtInsideCount - TInsideCount; // >0 CT capturing, <0 T capturing
            if (diff == 0)
            {
                // Slowly decay partial uncaptured progress back toward owner state
                float target = Owner == Team.CounterTerrorist ? 1f :
                               Owner == Team.Terrorist ? -1f : 0f;
                CaptureProgress = Mathf.MoveTowards(CaptureProgress, target, dt * 0.08f);
                return;
            }

            float mult = Mathf.Min(Mathf.Abs(diff), maxCaptureMultiplier);
            float delta = Mathf.Sign(diff) * captureSpeedPerUnit * mult * dt;
            CaptureProgress = Mathf.Clamp(CaptureProgress + delta, -1f, 1f);

            Team prevOwner = Owner;

            // Neutralize if enemy crosses 0
            if (Owner == Team.CounterTerrorist && CaptureProgress <= 0f)
                Owner = Team.Neutral;
            else if (Owner == Team.Terrorist && CaptureProgress >= 0f)
                Owner = Team.Neutral;

            // Capture at +/- 1
            if (CaptureProgress >= 0.999f)
            {
                CaptureProgress = 1f;
                Owner = Team.CounterTerrorist;
            }
            else if (CaptureProgress <= -0.999f)
            {
                CaptureProgress = -1f;
                Owner = Team.Terrorist;
            }

            if (Owner != prevOwner)
            {
                OnOwnerChanged?.Invoke(this, prevOwner, Owner);
                DominationGameManager.Instance.NotifyPointOwnerChanged(this, prevOwner, Owner);
            }
        }

        /// <summary>Returns a NavMesh-validated spawn position near this zone, avoiding crowding.</summary>
        public Vector3 GetSafeSpawnPosition()
        {
            Vector3 basePos = transform.position;
            Vector3 bestPos = basePos + Vector3.up * 0.1f;
            float bestClearance = -1f;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = (attempt * 30f + UnityEngine.Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
                float dist = UnityEngine.Random.Range(1.0f, spawnRingRadius);
                Vector3 candidate = basePos + new Vector3(Mathf.Cos(angle) * dist, 0.5f, Mathf.Sin(angle) * dist);

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    continue;

                float clearance = MinDistanceToCombatants(hit.position);
                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    bestPos = hit.position + Vector3.up * 0.05f;
                }
                if (clearance >= 2.2f)
                    return bestPos;
            }

            if (NavMesh.SamplePosition(basePos, out NavMeshHit fallback, 4f, NavMesh.AllAreas))
                return fallback.position + Vector3.up * 0.05f;

            return bestPos;
        }

        float MinDistanceToCombatants(Vector3 pos)
        {
            if (DominationGameManager.Instance == null) return 99f;
            float minSq = 999f;
            var list = DominationGameManager.Instance.AllCombatants;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || !c.IsAlive || c.Transform == null) continue;
                float dSq = (c.Transform.position - pos).sqrMagnitude;
                if (dSq < minSq) minSq = dSq;
            }
            return Mathf.Sqrt(minSq);
        }

        void BuildVisuals()
        {
            // Avoid duplicates if scene already had visuals
            var existing = transform.Find("ZoneVisuals");
            if (existing != null) Destroy(existing.gameObject);

            var root = new GameObject("ZoneVisuals");
            root.transform.SetParent(transform, false);

            Shader unlitShader = Shader.Find("Sprites/Default") ?? Shader.Find("Standard");

            // Ground capture ring (flat cylinder outline)
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "CaptureRing";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ring.transform.localScale = new Vector3(captureRadius * 2f, 0.02f, captureRadius * 2f);
            ringRenderer = ring.GetComponent<Renderer>();
            ringMat = new Material(Shader.Find("Standard"));
            SetTransparent(ringMat);
            ringRenderer.sharedMaterial = ringMat;
            ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Vertical flag/beacon pole
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "BeaconPole";
            Destroy(pole.GetComponent<Collider>());
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, isHomeBase ? 2.0f : 3.2f, 0f);
            pole.transform.localScale = new Vector3(0.14f, isHomeBase ? 2.0f : 3.2f, 0.14f);
            beaconRenderer = pole.GetComponent<Renderer>();
            beaconMat = new Material(Shader.Find("Standard"));
            beaconMat.EnableKeyword("_EMISSION");
            beaconRenderer.sharedMaterial = beaconMat;

            // Point light on beacon top
            var lightGo = new GameObject("BeaconLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, isHomeBase ? 4.2f : 6.6f, 0f);
            zoneLight = lightGo.AddComponent<Light>();
            zoneLight.type = LightType.Point;
            zoneLight.range = 10f;
            zoneLight.intensity = 1.8f;

            // Floating world-space label (A, B, C, CT, T)
            var labelGo = new GameObject("WorldLabel");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, isHomeBase ? 4.8f : 7.2f, 0f);
            worldLabel = labelGo.AddComponent<TextMesh>();
            worldLabel.text = isHomeBase ? displayName : pointId;
            worldLabel.fontSize = 48;
            worldLabel.characterSize = 0.22f;
            worldLabel.anchor = TextAnchor.MiddleCenter;
            worldLabel.alignment = TextAlignment.Center;
            worldLabel.fontStyle = FontStyle.Bold;
        }

        static void SetTransparent(Material m)
        {
            m.SetFloat("_Mode", 3f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
        }

        void UpdateVisuals()
        {
            Color c;
            if (IsContested)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
                c = Color.Lerp(TeamInfo.CtColor, TeamInfo.TerroristColor, pulse);
            }
            else if (Owner != Team.Neutral)
            {
                c = TeamInfo.GetColor(Owner);
            }
            else if (Mathf.Abs(CaptureProgress) > 0.02f)
            {
                Color target = CaptureProgress > 0f ? TeamInfo.CtColor : TeamInfo.TerroristColor;
                c = Color.Lerp(TeamInfo.NeutralColor, target, Mathf.Abs(CaptureProgress));
            }
            else
            {
                c = TeamInfo.NeutralColor;
            }

            if (ringMat != null)
            {
                Color rc = c;
                rc.a = isHomeBase ? 0.14f : 0.24f;
                ringMat.color = rc;
            }
            if (beaconMat != null)
            {
                beaconMat.color = c;
                beaconMat.SetColor("_EmissionColor", c * 1.4f);
            }
            if (zoneLight != null) zoneLight.color = c;
            if (worldLabel != null) worldLabel.color = c;
        }

        void BillboardLabel()
        {
            if (worldLabel == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 dir = worldLabel.transform.position - cam.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
                worldLabel.transform.rotation = Quaternion.LookRotation(dir);
        }
    }
}
