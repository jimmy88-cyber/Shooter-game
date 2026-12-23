// Copyright 2021, Infima Games. All Rights Reserved.

using UnityEngine;

namespace InfimaGames.LowPolyShooterPack
{
    /// <summary>
    /// Camera Look. Handles the rotation of the camera.
    /// </summary>
    public class CameraLook : MonoBehaviour
    {
        #region FIELDS SERIALIZED
        
        [Header("Settings")]
        
        [Tooltip("Sensitivity when looking around.")]
        [SerializeField]
        private Vector2 sensitivity = new Vector2(1, 1);

        [Tooltip("Minimum and maximum up/down rotation angle the camera can have.")]
        [SerializeField]
        private Vector2 yClamp = new Vector2(-60, 60);

        [Tooltip("Should the look rotation be interpolated?")]
        [SerializeField]
        private bool smooth;

        [Tooltip("The speed at which the look rotation is interpolated.")]
        [SerializeField]
        private float interpolationSpeed = 25.0f;

        [Header("Head Bob")]

        [Tooltip("Enable subtle camera head-bob while walking/running.")]
        [SerializeField]
        private bool enableHeadBob = true;

        [Tooltip("Vertical bob amplitude while walking (meters).")]
        [SerializeField]
        private float bobVerticalAmplitude = 0.048f;

        [Tooltip("Horizontal sway amplitude while walking (meters).")]
        [SerializeField]
        private float bobHorizontalAmplitude = 0.024f;

        [Tooltip("Step bob frequency multiplier.")]
        [SerializeField]
        private float bobFrequency = 2.3f;
        
        #endregion
        
        #region FIELDS
        
        /// <summary>
        /// Player Character.
        /// </summary>
        private CharacterBehaviour playerCharacter;
        /// <summary>
        /// The player character's rigidbody component.
        /// </summary>
        private Rigidbody playerCharacterRigidbody;

        /// <summary>
        /// The player character's rotation.
        /// </summary>
        private Quaternion rotationCharacter;
        /// <summary>
        /// The camera's rotation.
        /// </summary>
        private Quaternion rotationCamera;

        private Vector3 baseLocalPosition;
        private float bobPhase;
        private float landingDip;
        private bool wasGrounded = true;
        private PlayerJump playerJump;

        #endregion
        
        #region UNITY

        private void Awake()
        {
            //Get Player Character.
            playerCharacter = ServiceLocator.Current.Get<IGameModeService>().GetPlayerCharacter();
            //Cache the rigidbody.
            playerCharacterRigidbody = playerCharacter.GetComponent<Rigidbody>();
        }
        private void Start()
        {
            //Cache the character's initial rotation.
            rotationCharacter = playerCharacter.transform.localRotation;
            //Cache the camera's initial rotation.
            rotationCamera = transform.localRotation;
            baseLocalPosition = transform.localPosition;
            playerJump = playerCharacter.GetComponent<PlayerJump>();
        }
        private void LateUpdate()
        {
            //Frame Input. The Input to add this frame!
            Vector2 frameInput = playerCharacter.IsCursorLocked() ? playerCharacter.GetInputLook() : default;
            //Sensitivity.
            frameInput *= sensitivity;

            //Yaw.
            Quaternion rotationYaw = Quaternion.Euler(0.0f, frameInput.x, 0.0f);
            //Pitch.
            Quaternion rotationPitch = Quaternion.Euler(-frameInput.y, 0.0f, 0.0f);
            
            //Save rotation. We use this for smooth rotation.
            rotationCamera *= rotationPitch;
            rotationCharacter *= rotationYaw;
            
            //Local Rotation.
            Quaternion localRotation = transform.localRotation;

            //Smooth.
            if (smooth)
            {
                //Interpolate local rotation.
                localRotation = Quaternion.Slerp(localRotation, rotationCamera, Time.deltaTime * interpolationSpeed);
                //Interpolate character rotation.
                playerCharacterRigidbody.MoveRotation(Quaternion.Slerp(playerCharacterRigidbody.rotation, rotationCharacter, Time.deltaTime * interpolationSpeed));
            }
            else
            {
                //Rotate local.
                localRotation *= rotationPitch;
                //Clamp.
                localRotation = Clamp(localRotation);

                //Rotate character.
                playerCharacterRigidbody.MoveRotation(playerCharacterRigidbody.rotation * rotationYaw);
            }
            
            //Set.
            transform.localRotation = localRotation;

            UpdateHeadBob();
        }

        private void UpdateHeadBob()
        {
            if (!enableHeadBob || playerCharacterRigidbody == null)
                return;

            Vector3 horizVel = playerCharacterRigidbody.linearVelocity;
            horizVel.y = 0.0f;
            float speed = horizVel.magnitude;
            bool isGrounded = playerJump == null || playerJump.IsGrounded;

            // Subtle knee-bend dip when landing from a jump
            if (isGrounded && !wasGrounded)
                landingDip = -0.10f;
            wasGrounded = isGrounded;
            landingDip = Mathf.Lerp(landingDip, 0.0f, Time.deltaTime * 11.0f);

            Vector3 targetOffset = new Vector3(0.0f, landingDip, 0.0f);
            if (isGrounded && speed > 0.25f)
            {
                bobPhase += speed * bobFrequency * Time.deltaTime;
                float speedScale = Mathf.Clamp(speed / 5.0f, 0.2f, 1.5f) * (playerCharacter.IsAiming() ? 0.2f : 1.0f);
                float bobY = Mathf.Sin(bobPhase * 2.0f) * bobVerticalAmplitude * speedScale;
                float bobX = Mathf.Cos(bobPhase) * bobHorizontalAmplitude * speedScale;
                targetOffset += new Vector3(bobX, bobY, 0.0f);
            }

            transform.localPosition = Vector3.Lerp(transform.localPosition, baseLocalPosition + targetOffset, Time.deltaTime * 12.0f);
        }

        #endregion

        #region FUNCTIONS

        /// <summary>
        /// Clamps the pitch of a quaternion according to our clamps.
        /// </summary>
        private Quaternion Clamp(Quaternion rotation)
        {
            rotation.x /= rotation.w;
            rotation.y /= rotation.w;
            rotation.z /= rotation.w;
            rotation.w = 1.0f;

            //Pitch.
            float pitch = 2.0f * Mathf.Rad2Deg * Mathf.Atan(rotation.x);

            //Clamp.
            pitch = Mathf.Clamp(pitch, yClamp.x, yClamp.y);
            rotation.x = Mathf.Tan(0.5f * Mathf.Deg2Rad * pitch);

            //Return.
            return rotation;
        }

        #endregion
    }
}