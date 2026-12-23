// Copyright 2021, Infima Games. All Rights Reserved.

using System.Linq;
using UnityEngine;

namespace InfimaGames.LowPolyShooterPack
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public class Movement : MovementBehaviour
    {
        #region FIELDS SERIALIZED

        [Header("Audio Clips")]
        
        [Tooltip("The audio clip that is played while walking.")]
        [SerializeField]
        private AudioClip audioClipWalking;

        [Tooltip("The audio clip that is played while running.")]
        [SerializeField]
        private AudioClip audioClipRunning;

        [Header("Speeds")]

        [SerializeField]
        private float speedWalking = 5.0f;

        [Tooltip("How fast the player moves while running."), SerializeField]
        private float speedRunning = 9.0f;

        [Header("Natural Movement")]

        [Tooltip("How quickly the player accelerates on the ground (m/s^2).")]
        [SerializeField]
        private float groundAcceleration = 26.0f;

        [Tooltip("How quickly the player slows down when stopping on the ground (m/s^2).")]
        [SerializeField]
        private float groundDeceleration = 20.0f;

        [Tooltip("Acceleration multiplier while airborne.")]
        [SerializeField]
        private float airControlMultiplier = 0.4f;

        [Tooltip("Speed multiplier when strafing sideways.")]
        [SerializeField]
        private float strafeSpeedMultiplier = 0.88f;

        [Tooltip("Speed multiplier when walking backward.")]
        [SerializeField]
        private float backpedalSpeedMultiplier = 0.78f;

        [Tooltip("Speed multiplier while aiming down sights.")]
        [SerializeField]
        private float aimingSpeedMultiplier = 0.65f;

        #endregion

        #region PROPERTIES

        //Velocity.
        private Vector3 Velocity
        {
            //Getter.
            get => rigidBody.linearVelocity;
            //Setter.
            set => rigidBody.linearVelocity = value;
        }

        #endregion

        #region FIELDS

        /// <summary>
        /// Attached Rigidbody.
        /// </summary>
        private Rigidbody rigidBody;
        /// <summary>
        /// Attached CapsuleCollider.
        /// </summary>
        private CapsuleCollider capsule;
        /// <summary>
        /// Attached AudioSource.
        /// </summary>
        private AudioSource audioSource;
        
        /// <summary>
        /// True if the character is currently grounded.
        /// </summary>
        private bool grounded;

        /// <summary>
        /// Player Character.
        /// </summary>
        private CharacterBehaviour playerCharacter;
        /// <summary>
        /// The player character's equipped weapon.
        /// </summary>
        private WeaponBehaviour equippedWeapon;
        
        /// <summary>
        /// Smoothed horizontal velocity for natural acceleration and inertia.
        /// </summary>
        private Vector3 currentHorizontalVelocity;

        /// <summary>
        /// Array of RaycastHits used for ground checking.
        /// </summary>
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        #endregion

        #region UNITY FUNCTIONS

        /// <summary>
        /// Awake.
        /// </summary>
        protected override void Awake()
        {
            //Get Player Character.
            playerCharacter = ServiceLocator.Current.Get<IGameModeService>().GetPlayerCharacter();
        }

        /// Initializes the FpsController on start.
        protected override  void Start()
        {
            //Rigidbody Setup.
            rigidBody = GetComponent<Rigidbody>();
            rigidBody.constraints = RigidbodyConstraints.FreezeRotation;
            //Cache the CapsuleCollider.
            capsule = GetComponent<CapsuleCollider>();

            //Audio Source Setup.
            audioSource = GetComponent<AudioSource>();
            audioSource.clip = audioClipWalking;
            audioSource.loop = true;
        }

        /// Checks if the character is on the ground.
        private void OnCollisionStay()
        {
            //Bounds.
            Bounds bounds = capsule.bounds;
            //Extents.
            Vector3 extents = bounds.extents;
            //Radius.
            float radius = extents.x - 0.01f;
            
            //Cast. This checks whether there is indeed ground, or not.
            Physics.SphereCastNonAlloc(bounds.center, radius, Vector3.down,
                groundHits, extents.y - radius * 0.5f, ~0, QueryTriggerInteraction.Ignore);
            
            //We can ignore the rest if we don't have any proper hits.
            if (!groundHits.Any(hit => hit.collider != null && hit.collider != capsule)) 
                return;
            
            //Store RaycastHits.
            for (var i = 0; i < groundHits.Length; i++)
                groundHits[i] = new RaycastHit();

            //Set grounded. Now we know for sure that we're grounded.
            grounded = true;
        }
			
        protected override void FixedUpdate()
        {
            //Move.
            MoveCharacter();
            
            //Unground.
            grounded = false;
        }

        /// Moves the camera to the character, processes jumping and plays sounds every frame.
        protected override  void Update()
        {
            //Get the equipped weapon!
            equippedWeapon = playerCharacter.GetInventory().GetEquipped();
            
            //Play Sounds!
            PlayFootstepSounds();
        }

        #endregion

        #region METHODS

        private void MoveCharacter()
        {
            #region Calculate Movement Velocity

            //Get Movement Input!
            Vector2 frameInput = playerCharacter.GetInputMovement();
            if (frameInput.sqrMagnitude > 1.0f)
                frameInput.Normalize();

            //Natural directional speed scaling (strafing and backpedaling are slightly slower than forward).
            float sideInput = frameInput.x * strafeSpeedMultiplier;
            float forwardInput = frameInput.y < 0.0f ? frameInput.y * backpedalSpeedMultiplier : frameInput.y;

            //Calculate local-space direction by using the player's input.
            var movement = new Vector3(sideInput, 0.0f, forwardInput);

            //Determine target speed.
            bool canRun = playerCharacter.IsRunning() && frameInput.y > 0.1f && !playerCharacter.IsAiming();
            float targetSpeed = canRun ? speedRunning : speedWalking;
            if (playerCharacter.IsAiming())
                targetSpeed *= aimingSpeedMultiplier;

            movement *= targetSpeed;

            //World space velocity calculation. This allows us to add it to the rigidbody's velocity properly.
            movement = transform.TransformDirection(movement);

            #endregion

            //Smooth acceleration & deceleration for natural weight and inertia.
            bool hasInput = frameInput.sqrMagnitude > 0.001f;
            float rate = hasInput ? groundAcceleration : groundDeceleration;
            if (!grounded)
                rate *= airControlMultiplier;

            currentHorizontalVelocity = Vector3.MoveTowards(
                currentHorizontalVelocity,
                new Vector3(movement.x, 0.0f, movement.z),
                rate * Time.fixedDeltaTime
            );

            //Update Velocity.
            Velocity = new Vector3(currentHorizontalVelocity.x, 0.0f, currentHorizontalVelocity.z);
        }

        /// <summary>
        /// Plays Footstep Sounds. This code is slightly old, so may not be great, but it functions alright-y!
        /// </summary>
        private void PlayFootstepSounds()
        {
            //Check if we're moving on the ground. We don't need footsteps in the air.
            if (grounded && rigidBody.linearVelocity.sqrMagnitude > 0.1f)
            {
                //Select the correct audio clip to play.
                audioSource.clip = playerCharacter.IsRunning() ? audioClipRunning : audioClipWalking;
                //Play it!
                if (!audioSource.isPlaying)
                    audioSource.Play();
            }
            //Pause it if we're doing something like flying, or not moving!
            else if (audioSource.isPlaying)
                audioSource.Pause();
        }

        #endregion
    }
}