// Copyright 2021, Infima Games. All Rights Reserved.

using UnityEngine;

namespace InfimaGames.LowPolyShooterPack
{
    /// <summary>
    /// Weapon. This class handles most of the things that weapons need.
    /// </summary>
    public class Weapon : WeaponBehaviour
    {
        #region FIELDS SERIALIZED
        
        [Header("Firing")]

        [Tooltip("Is this weapon automatic? If yes, then holding down the firing button will continuously fire.")]
        [SerializeField] 
        private bool automatic;
        
        [Tooltip("How fast the projectiles are.")]
        [SerializeField]
        private float projectileImpulse = 400.0f;

        [Tooltip("Amount of shots this weapon can shoot in a minute. It determines how fast the weapon shoots.")]
        [SerializeField] 
        private int roundsPerMinutes = 200;

        [Tooltip("Mask of things recognized when firing.")]
        [SerializeField]
        private LayerMask mask;

        [Tooltip("Maximum distance at which this weapon can fire accurately. Shots beyond this distance will not use linetracing for accuracy.")]
        [SerializeField]
        private float maximumDistance = 500.0f;

        [Tooltip("Number of projectiles fired per shot (1 for normal guns, >1 for shotguns).")]
        [SerializeField]
        private int pelletsPerShot = 1;

        [Tooltip("Random spread angle in degrees per pellet (used when pelletsPerShot > 1 or > 0).")]
        [SerializeField]
        private float pelletSpread = 0.0f;

        [Header("Animation")]

        [Tooltip("Transform that represents the weapon's ejection port, meaning the part of the weapon that casings shoot from.")]
        [SerializeField]
        private Transform socketEjection;

        [Header("Resources")]

        [Tooltip("Casing Prefab.")]
        [SerializeField]
        private GameObject prefabCasing;
        
        [Tooltip("Projectile Prefab. This is the prefab spawned when the weapon shoots.")]
        [SerializeField]
        private GameObject prefabProjectile;
        
        [Tooltip("The AnimatorController a player character needs to use while wielding this weapon.")]
        [SerializeField] 
        public RuntimeAnimatorController controller;

        [Tooltip("Weapon Body Texture.")]
        [SerializeField]
        private Sprite spriteBody;
        
        [Header("Audio Clips Holster")]

        [Tooltip("Holster Audio Clip.")]
        [SerializeField]
        private AudioClip audioClipHolster;

        [Tooltip("Unholster Audio Clip.")]
        [SerializeField]
        private AudioClip audioClipUnholster;
        
        [Header("Audio Clips Reloads")]

        [Tooltip("Reload Audio Clip.")]
        [SerializeField]
        private AudioClip audioClipReload;
        
        [Tooltip("Reload Empty Audio Clip.")]
        [SerializeField]
        private AudioClip audioClipReloadEmpty;
        
        [Header("Audio Clips Other")]

        [Tooltip("AudioClip played when this weapon is fired without any ammunition.")]
        [SerializeField]
        private AudioClip audioClipFireEmpty;

        #endregion

        #region FIELDS

        /// <summary>
        /// Weapon Animator.
        /// </summary>
        private Animator animator;
        /// <summary>
        /// Attachment Manager.
        /// </summary>
        private WeaponAttachmentManagerBehaviour attachmentManager;

        /// <summary>
        /// Amount of ammunition left.
        /// </summary>
        private int ammunitionCurrent;
        private int ammunitionReserve;
        private bool reserveInitialized;

        #region Attachment Behaviours
        
        /// <summary>
        /// Equipped Magazine Reference.
        /// </summary>
        private MagazineBehaviour magazineBehaviour;
        /// <summary>
        /// Equipped Muzzle Reference.
        /// </summary>
        private MuzzleBehaviour muzzleBehaviour;

        #endregion

        /// <summary>
        /// The GameModeService used in this game!
        /// </summary>
        private IGameModeService gameModeService;
        /// <summary>
        /// The main player character behaviour component.
        /// </summary>
        private CharacterBehaviour characterBehaviour;

        /// <summary>
        /// The player character's camera.
        /// </summary>
        private Transform playerCamera;
        
        #endregion

        #region UNITY
        
        protected override void Awake()
        {
            //Get Animator.
            animator = GetComponent<Animator>();
            //Get Attachment Manager.
            attachmentManager = GetComponent<WeaponAttachmentManagerBehaviour>();

            //Cache the game mode service. We only need this right here, but we'll cache it in case we ever need it again.
            gameModeService = ServiceLocator.Current.Get<IGameModeService>();
            //Cache the player character.
            characterBehaviour = gameModeService.GetPlayerCharacter();
            //Cache the world camera. We use this in line traces.
            playerCamera = characterBehaviour.GetCameraWorld().transform;
        }
        protected override void Start()
        {
            #region Cache Attachment References
            
            //Get Magazine.
            magazineBehaviour = attachmentManager.GetEquippedMagazine();
            //Get Muzzle.
            muzzleBehaviour = attachmentManager.GetEquippedMuzzle();

            #endregion

            //Max Out Ammo.
            int magCap = magazineBehaviour.GetAmmunitionTotal();
            if (!reserveInitialized)
            {
                ammunitionCurrent = magCap;
                ammunitionReserve = GetDefaultReserveForWeapon(magCap);
                reserveInitialized = true;
            }
        }

        #endregion

        #region GETTERS

        public override Animator GetAnimator() => animator;
        
        public override Sprite GetSpriteBody() => spriteBody;

        public override AudioClip GetAudioClipHolster() => audioClipHolster;
        public override AudioClip GetAudioClipUnholster() => audioClipUnholster;

        public override AudioClip GetAudioClipReload() => audioClipReload;
        public override AudioClip GetAudioClipReloadEmpty() => audioClipReloadEmpty;

        public override AudioClip GetAudioClipFireEmpty() => audioClipFireEmpty;
        
        public override AudioClip GetAudioClipFire() => muzzleBehaviour.GetAudioClipFire();
        
        public override int GetAmmunitionCurrent() => ammunitionCurrent;

        public override int GetAmmunitionTotal() => ammunitionReserve;

        public override bool IsAutomatic() => automatic;
        public override float GetRateOfFire() => roundsPerMinutes;
        
        public override bool IsFull() => magazineBehaviour == null || ammunitionCurrent >= magazineBehaviour.GetAmmunitionTotal() || ammunitionReserve <= 0;
        public int GetMagazineCapacity() => magazineBehaviour != null ? magazineBehaviour.GetAmmunitionTotal() : 0;
        public int GetReserveAmmo() => ammunitionReserve;
        private int GetDefaultReserveForWeapon(int magCap)
        {
            string n = gameObject.name;
            if (n.IndexOf("Handgun", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("M1911", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 100; // M1911: 10 / 100
            return magCap * 4;
        }

        public void RefillFullAmmo()
        {
            if (magazineBehaviour == null && attachmentManager != null)
                magazineBehaviour = attachmentManager.GetEquippedMagazine();
            int magCap = magazineBehaviour != null ? magazineBehaviour.GetAmmunitionTotal() : 30;
            ammunitionCurrent = magCap;
            ammunitionReserve = GetDefaultReserveForWeapon(magCap);
            reserveInitialized = true;
        }

        public void AddReserveAmmo()
        {
            if (magazineBehaviour == null && attachmentManager != null)
                magazineBehaviour = attachmentManager.GetEquippedMagazine();
            int magCap = magazineBehaviour != null ? magazineBehaviour.GetAmmunitionTotal() : 30;
            if (!reserveInitialized)
            {
                ammunitionCurrent = magCap;
                ammunitionReserve = GetDefaultReserveForWeapon(magCap);
                reserveInitialized = true;
            }
            ammunitionReserve += GetDefaultReserveForWeapon(magCap);
            if (ammunitionCurrent < magCap)
                ammunitionCurrent = magCap;
        }
        public override bool HasAmmunition() => ammunitionCurrent > 0;

        public override RuntimeAnimatorController GetAnimatorController() => controller;
        public override WeaponAttachmentManagerBehaviour GetAttachmentManager() => attachmentManager;

        #endregion

        #region METHODS

        public override void Reload()
        {
            //Play Reload Animation.
            animator.Play(HasAmmunition() ? "Reload" : "Reload Empty", 0, 0.0f);
        }
        public override void Fire(float spreadMultiplier = 1.0f)
        {
            //We need a muzzle in order to fire this weapon!
            if (muzzleBehaviour == null)
                return;
            
            //Make sure that we have a camera cached, otherwise we don't really have the ability to perform traces.
            if (playerCamera == null)
                return;

            //Get Muzzle Socket. This is the point we fire from.
            Transform muzzleSocket = muzzleBehaviour.GetSocket();
            
            //Play the firing animation.
            const string stateName = "Fire";
            animator.Play(stateName, 0, 0.0f);
            //Reduce ammunition! We just shot, so we need to get rid of one!
            ammunitionCurrent = Mathf.Clamp(ammunitionCurrent - 1, 0, magazineBehaviour.GetAmmunitionTotal());

            //Play all muzzle effects.
            muzzleBehaviour.Effect();
            DominationFPS.GunfireAudioSynth.PlayPlayerPunch(muzzleSocket.position, pelletsPerShot > 1);
            
            //Determine the rotation that we want to shoot our projectile in.
            Quaternion rotation = Quaternion.LookRotation(playerCamera.forward * 1000.0f - muzzleSocket.position);
            
            //If there's something blocking, then we can aim directly at that thing, which will result in more accurate shooting.
            if (Physics.Raycast(new Ray(playerCamera.position, playerCamera.forward),
                out RaycastHit hit, maximumDistance, mask))
                rotation = Quaternion.LookRotation(hit.point - muzzleSocket.position);
                
            //Spawn projectile(s) from the projectile spawn point.
            int count = Mathf.Max(1, pelletsPerShot);
            float spread = pelletSpread * spreadMultiplier;
            for (int i = 0; i < count; i++)
            {
                Quaternion pelletRot = rotation;
                if (spread > 0f)
                {
                    float rx = Random.Range(-spread, spread);
                    float ry = Random.Range(-spread, spread);
                    pelletRot = rotation * Quaternion.Euler(rx, ry, 0f);
                }

                GameObject projectile = Instantiate(prefabProjectile, muzzleSocket.position, pelletRot);
                //Add velocity to the projectile.
                Vector3 pelletDir = projectile.transform.forward;
                projectile.GetComponent<Rigidbody>().linearVelocity = pelletDir * projectileImpulse;

                //Spawn a thin glowing tracer line from muzzle to target impact point.
                int tracerMask = ~(1 << 9 | 1 << 10); // ignore First Person View & Character layers
                Vector3 tracerEnd = muzzleSocket.position + pelletDir * 80.0f;
                if (Physics.Raycast(muzzleSocket.position, pelletDir, out RaycastHit tracerHit, 120.0f, tracerMask, QueryTriggerInteraction.Ignore))
                    tracerEnd = tracerHit.point;
                BulletTracer.Spawn(muzzleSocket.position, tracerEnd);
            }
        }

        public override void FillAmmunition(int amount)
        {
            if (magazineBehaviour == null || ammunitionReserve <= 0) return;
            int magCap = magazineBehaviour.GetAmmunitionTotal();
            int needed = amount != 0 ? Mathf.Min(amount, magCap - ammunitionCurrent) : (magCap - ammunitionCurrent);
            if (needed <= 0) return;
            int taken = Mathf.Min(needed, ammunitionReserve);
            ammunitionCurrent = Mathf.Clamp(ammunitionCurrent + taken, 0, magCap);
            ammunitionReserve = Mathf.Max(0, ammunitionReserve - taken);
        }

        public override void EjectCasing()
        {
            //Spawn casing prefab at spawn point.
            if(prefabCasing != null && socketEjection != null)
                Instantiate(prefabCasing, socketEjection.position, socketEjection.rotation);
        }

        #endregion
    }
}