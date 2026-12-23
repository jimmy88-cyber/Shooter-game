using UnityEngine;

namespace DominationFPS
{
    /// <summary>
    /// Attaches a 3D rifle prefab (M4_8 / AK74) to the soldier's RightHand bone,
    /// drives LeftHand IK onto the rifle's foregrip and LookAt IK toward the combat target,
    /// and handles muzzle flash, bullet tracers, gunshot audio, and dropping the weapon on death.
    /// Must live on the same GameObject as the Humanoid Animator so OnAnimatorIK fires.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class BotWeaponRig : MonoBehaviour
    {
        [Header("Weapon Asset")]
        public GameObject weaponPrefab;
        public bool isTerroristWeapon = false;

        [Header("Shoulder Mount (relative to RightUpperArm / UpperChest)")]
        public Vector3 shoulderMountOffset = new Vector3(0.03f, -0.02f, 0.34f);
        public float weaponScale = 1.02f;

        [Header("Grip & Muzzle Offsets (Weapon local space; barrel is -Z in Low Poly Weapons VOL.1)")]
        public Vector3 rightHandGripLocalPos = new Vector3(0.01f, -0.045f, 0.13f);
        public Vector3 rightHandGripLocalEuler = new Vector3(10f, 180f, 0f);
        public Vector3 leftHandGripLocalPos = new Vector3(-0.01f, -0.025f, -0.13f);
        public Vector3 leftHandGripLocalEuler = new Vector3(12f, 180f, 75f);
        public Vector3 muzzleLocalPos = new Vector3(0f, 0.03f, -0.36f);

        public Transform WeaponInstance { get; private set; }
        public Transform MuzzlePoint { get; private set; }
        public Transform RightHandGrip { get; private set; }
        public Transform LeftHandGrip { get; private set; }

        [HideInInspector] public bool isAiming;
        [HideInInspector] public Vector3 aimWorldPosition;

        Animator animator;
        Transform rightUpperArm;
        Transform leftUpperArm;
        Transform rightHandBone;
        Transform leftHandBone;
        Transform chestBone;
        Transform headBone;
        Transform[] rightProximalFingers;
        Transform[] rightIntermediateFingers;
        Transform[] rightDistalFingers;
        Transform[] leftProximalFingers;
        Transform[] leftIntermediateFingers;
        Transform[] leftDistalFingers;
        Transform rightIndexProximal;
        Transform rightIndexIntermediate;
        Transform leftThumbBone;
        Transform rightThumbBone;
        Light muzzleLight;
        AudioSource audioSource;
        float muzzleFlashTimer;
        bool weaponDropped;
        Vector3 smoothedAimDir;
        bool aimDirInitialized;
        int lastPoseFrame = -1;

        static AudioClip cachedShotClip;

        void Awake()
        {
            animator = GetComponent<Animator>();
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 1f;
            audioSource.minDistance = 6f;
            audioSource.maxDistance = 65f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.volume = 0.92f;
            audioSource.playOnAwake = false;
        }

        void Start()
        {
            AttachWeapon();
        }

        public void AttachWeapon()
        {
            if (WeaponInstance != null || weaponPrefab == null || animator == null) return;

            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftHandBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                        ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);

            CacheFingerBones();

            // Auto-configure exact cheek-weld shoulder mount & wrist anchors per weapon model.
            // Raised to eye/cheek level so the soldier looks down the sights with a bent support elbow underneath.
            string wName = weaponPrefab != null ? weaponPrefab.name : "";
            if (wName.Contains("Bennelli"))
            {
                weaponScale = 0.92f;
                shoulderMountOffset = new Vector3(-0.055f, 0.060f, 0.42f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.060f, 0.205f);
                leftHandGripLocalPos = new Vector3(0.038f, -0.032f, -0.085f);
                muzzleLocalPos = new Vector3(0f, -0.01f, -0.49f);
            }
            else if (wName.Contains("Uzi"))
            {
                weaponScale = 1.05f;
                shoulderMountOffset = new Vector3(-0.055f, 0.045f, 0.31f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.035f, 0.045f);
                leftHandGripLocalPos = new Vector3(0.038f, -0.015f, -0.105f);
                muzzleLocalPos = new Vector3(0f, 0.02f, -0.22f);
            }
            else if (wName.Contains("M249"))
            {
                weaponScale = 0.96f;
                shoulderMountOffset = new Vector3(-0.045f, 0.035f, 0.40f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.025f, 0.175f);
                leftHandGripLocalPos = new Vector3(0.045f, -0.010f, -0.095f);
                muzzleLocalPos = new Vector3(0f, 0.02f, -0.43f);
            }
            else if (wName.Contains("M107"))
            {
                weaponScale = 0.85f;
                shoulderMountOffset = new Vector3(-0.055f, 0.060f, 0.46f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.055f, 0.195f);
                leftHandGripLocalPos = new Vector3(0.042f, -0.035f, -0.115f);
                muzzleLocalPos = new Vector3(0f, 0.01f, -0.69f);
            }
            else if (wName.Contains("AK") || isTerroristWeapon)
            {
                weaponScale = 1.02f;
                shoulderMountOffset = new Vector3(-0.055f, 0.060f, 0.34f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.042f, 0.148f);
                leftHandGripLocalPos = new Vector3(0.025f, -0.018f, -0.110f);
                muzzleLocalPos = new Vector3(0f, -0.01f, -0.45f);
            }
            else
            {
                weaponScale = 1.02f;
                shoulderMountOffset = new Vector3(-0.055f, 0.038f, 0.39f);
                rightHandGripLocalPos = new Vector3(-0.012f, -0.020f, 0.188f);
                leftHandGripLocalPos = new Vector3(0.046f, 0.008f, -0.065f);
                muzzleLocalPos = new Vector3(0f, 0.03f, -0.36f);
            }

            // Parent to Model root (not RightHand) so two-handed IK has zero circular feedback
            var go = Instantiate(weaponPrefab, transform);
            go.name = "EquippedWeapon";
            go.transform.localScale = Vector3.one * weaponScale;

            // Remove any colliders/rigidbodies from weapon prefab while held
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);

            WeaponInstance = go.transform;

            // Right hand pistol grip anchor
            var rh = new GameObject("RightHandGrip");
            rh.transform.SetParent(WeaponInstance, false);
            rh.transform.localPosition = rightHandGripLocalPos;
            rh.transform.localRotation = Quaternion.Euler(rightHandGripLocalEuler);
            RightHandGrip = rh.transform;

            // Left hand foregrip anchor
            var lh = new GameObject("LeftHandGrip");
            lh.transform.SetParent(WeaponInstance, false);
            lh.transform.localPosition = leftHandGripLocalPos;
            lh.transform.localRotation = Quaternion.Euler(leftHandGripLocalEuler);
            LeftHandGrip = lh.transform;

            // Muzzle tip anchor + flash light
            var mz = new GameObject("MuzzlePoint");
            mz.transform.SetParent(WeaponInstance, false);
            mz.transform.localPosition = muzzleLocalPos;
            MuzzlePoint = mz.transform;

            muzzleLight = mz.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1f, 0.72f, 0.25f);
            muzzleLight.range = 5.5f;
            muzzleLight.intensity = 0f;

            smoothedAimDir = transform.forward;
            aimDirInitialized = true;
            UpdateWeaponPose();
        }

        void Update()
        {
            if (muzzleFlashTimer > 0f)
            {
                muzzleFlashTimer -= Time.deltaTime;
                if (muzzleLight != null)
                    muzzleLight.intensity = muzzleFlashTimer > 0f ? 4.5f : 0f;
            }
        }

        void UpdateWeaponPose()
        {
            if (weaponDropped || WeaponInstance == null || animator == null) return;
            if (lastPoseFrame == Time.frameCount) return;
            lastPoseFrame = Time.frameCount;

            Vector3 anchorPos = rightUpperArm != null
                ? rightUpperArm.position
                : (chestBone != null ? chestBone.position + transform.right * 0.14f : transform.position + Vector3.up * 1.38f + transform.right * 0.14f);

            Vector3 targetDir = isAiming
                ? (aimWorldPosition - anchorPos)
                : (transform.forward + Vector3.down * 0.05f);
            if (targetDir.sqrMagnitude < 0.001f) targetDir = transform.forward;
            targetDir.Normalize();

            // Clamp vertical aim pitch so the rifle stays natural on the shoulder
            Vector3 flatFwd = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            if (flatFwd.sqrMagnitude > 0.001f)
            {
                float maxDot = Vector3.Dot(flatFwd, new Vector3(targetDir.x, 0f, targetDir.z).normalized);
                if (maxDot < 0.25f) targetDir = Vector3.Slerp(flatFwd, targetDir, 0.5f).normalized;
            }
            targetDir.y = Mathf.Clamp(targetDir.y, -0.45f, 0.45f);
            targetDir.Normalize();

            if (!aimDirInitialized)
            {
                smoothedAimDir = targetDir;
                aimDirInitialized = true;
            }
            else
            {
                smoothedAimDir = Vector3.Slerp(smoothedAimDir, targetDir, Mathf.Clamp01(14f * Time.deltaTime));
            }

            Quaternion aimRot = Quaternion.LookRotation(smoothedAimDir, Vector3.up);
            // Low Poly Weapons VOL.1 rifles have their barrel along -Z, so rotate 180 deg around Y
            WeaponInstance.rotation = aimRot * Quaternion.Euler(0f, 180f, 0f);
            // Mount buttstock snugly into the right shoulder pocket
            WeaponInstance.position = anchorPos + aimRot * shoulderMountOffset;
        }

        void LateUpdate()
        {
            UpdateWeaponPose();
            ApplyHandPoseAndFingerCurl();
        }

        void CacheFingerBones()
        {
            if (animator == null) return;
            rightProximalFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal),
                animator.GetBoneTransform(HumanBodyBones.RightRingProximal),
                animator.GetBoneTransform(HumanBodyBones.RightLittleProximal)
            };
            rightIntermediateFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate),
                animator.GetBoneTransform(HumanBodyBones.RightRingIntermediate),
                animator.GetBoneTransform(HumanBodyBones.RightLittleIntermediate)
            };
            rightDistalFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal),
                animator.GetBoneTransform(HumanBodyBones.RightRingDistal),
                animator.GetBoneTransform(HumanBodyBones.RightLittleDistal)
            };
            rightIndexProximal = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            rightIndexIntermediate = animator.GetBoneTransform(HumanBodyBones.RightIndexIntermediate);
            rightThumbBone = animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);

            leftProximalFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal),
                animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal),
                animator.GetBoneTransform(HumanBodyBones.LeftRingProximal),
                animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal)
            };
            leftIntermediateFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.LeftIndexIntermediate),
                animator.GetBoneTransform(HumanBodyBones.LeftMiddleIntermediate),
                animator.GetBoneTransform(HumanBodyBones.LeftRingIntermediate),
                animator.GetBoneTransform(HumanBodyBones.LeftLittleIntermediate)
            };
            leftDistalFingers = new[]
            {
                animator.GetBoneTransform(HumanBodyBones.LeftIndexDistal),
                animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal),
                animator.GetBoneTransform(HumanBodyBones.LeftRingDistal),
                animator.GetBoneTransform(HumanBodyBones.LeftLittleDistal)
            };
            leftThumbBone = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal);
        }

        void ApplyHandPoseAndFingerCurl()
        {
            if (weaponDropped || WeaponInstance == null || animator == null) return;

            Vector3 aimFwd = -WeaponInstance.forward;
            Vector3 aimUp = WeaponInstance.up;
            Vector3 aimRight = -WeaponInstance.right;

            // Mixamo Humanoid hand bone axes:
            //   local +Y = along fingers, local +Z = palm normal (inward/gripping side).
            // So Quaternion.LookRotation(palmDir, fingersDir) maps +Z -> palmDir and +Y -> fingersDir!
            if (rightHandBone != null)
            {
                Vector3 rPalm = (-aimRight * 0.94f + aimFwd * 0.30f + aimUp * 0.12f).normalized;
                Vector3 rFingers = (aimFwd * 0.85f - aimUp * 0.45f - aimRight * 0.20f).normalized;
                rightHandBone.rotation = Quaternion.LookRotation(rPalm, rFingers);
            }

            if (leftHandBone != null)
            {
                Vector3 lPalm = (aimUp * 0.88f + aimRight * 0.45f + aimFwd * 0.08f).normalized;
                Vector3 lFingers = (aimFwd * 0.80f + aimRight * 0.54f + aimUp * 0.24f).normalized;
                leftHandBone.rotation = Quaternion.LookRotation(lPalm, lFingers);
            }

            // Firm closed grip around pistol grip (right) and snug wrap around handguard (left)
            SetCurl(rightProximalFingers, 74f);
            SetCurl(rightIntermediateFingers, 88f);
            SetCurl(rightDistalFingers, 55f);
            if (rightIndexProximal != null) rightIndexProximal.localRotation = Quaternion.Euler(46f, 0f, 0f);
            if (rightIndexIntermediate != null) rightIndexIntermediate.localRotation = Quaternion.Euler(52f, 0f, 0f);
            if (rightThumbBone != null) rightThumbBone.localRotation = Quaternion.Euler(38f, -24f, -18f);

            SetCurl(leftProximalFingers, 58f);
            SetCurl(leftIntermediateFingers, 68f);
            SetCurl(leftDistalFingers, 42f);
            if (leftThumbBone != null) leftThumbBone.localRotation = Quaternion.Euler(30f, 22f, 16f);

            // Subtle cheek-weld head tilt into the rifle stock so the soldier sights down the barrel
            if (headBone != null)
                headBone.localRotation = headBone.localRotation * Quaternion.Euler(5f, 0f, -8f);
        }

        static void SetCurl(Transform[] bones, float angleDeg)
        {
            if (bones == null) return;
            Quaternion q = Quaternion.Euler(angleDeg, 0f, 0f);
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null) bones[i].localRotation = q;
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (animator == null || weaponDropped) return;

            // Update rifle pose first so both hand IK targets are 100% in sync this frame
            UpdateWeaponPose();

            // Aim torso & head toward combat target
            if (isAiming)
            {
                animator.SetLookAtWeight(0.85f, 0.35f, 0.85f, 0.5f, 0.4f);
                animator.SetLookAtPosition(aimWorldPosition);
            }
            else
            {
                animator.SetLookAtWeight(0f);
            }

            Quaternion aimRot = Quaternion.LookRotation(smoothedAimDir.sqrMagnitude > 0.001f ? smoothedAimDir : transform.forward, Vector3.up);

            // Position-only IK for wrists; exact bone-space wrist rotation + finger curl is applied in LateUpdate
            if (RightHandGrip != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 1f);
                animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.RightHand, RightHandGrip.position);

                if (rightUpperArm != null)
                {
                    // Right elbow raised horizontally level with the rifle stock (classic ADS cheek-weld stance)
                    animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0.9f);
                    animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightUpperArm.position + aimRot * new Vector3(0.36f, -0.03f, 0.04f));
                }
            }

            if (LeftHandGrip != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 1f);
                animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                animator.SetIKPosition(AvatarIKGoal.LeftHand, LeftHandGrip.position);

                if (leftUpperArm != null)
                {
                    // Left elbow dropped directly underneath the rifle for a crisp upward V-support grip
                    animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0.95f);
                    animator.SetIKHintPosition(AvatarIKHint.LeftElbow, leftUpperArm.position + aimRot * new Vector3(0.02f, -0.40f, 0.24f));
                }
            }
        }

        public Vector3 GetMuzzlePosition()
        {
            if (MuzzlePoint != null) return MuzzlePoint.position;
            return transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
        }

        public void PlayFireEffects(Vector3 hitPoint)
        {
            Vector3 muzzle = GetMuzzlePosition();
            muzzleFlashTimer = 0.05f;
            if (muzzleLight != null) muzzleLight.intensity = 5.5f;

            BulletTracer.Spawn(muzzle, hitPoint);
            GunfireAudioSynth.PlayBotShot(audioSource, isTerroristWeapon);
        }

        public void DropWeaponOnDeath()
        {
            if (weaponDropped || WeaponInstance == null) return;
            weaponDropped = true;
            if (muzzleLight != null) muzzleLight.intensity = 0f;

            WeaponInstance.SetParent(null, true);
            var col = WeaponInstance.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(0.08f, 0.16f, 0.65f);
            var rb = WeaponInstance.gameObject.AddComponent<Rigidbody>();
            rb.mass = 2.5f;
            rb.AddForce((transform.forward + Vector3.up * 0.6f) * 2.2f, ForceMode.Impulse);
            Destroy(WeaponInstance.gameObject, 6f);
        }

        static AudioClip CreateProceduralShotClip()
        {
            int sampleRate = 22050;
            int length = (int)(sampleRate * 0.14f);
            float[] data = new float[length];
            var rng = new System.Random(42);
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 34f);
                float punch = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 55f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp((noise * 0.75f + punch * 0.55f) * env, -1f, 1f);
            }
            var clip = AudioClip.Create("BotRifleShot", length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
