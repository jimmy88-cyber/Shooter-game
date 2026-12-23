using System;
using System.Collections.Generic;
using System.Reflection;
using DominationFPS;
using InfimaGames.LowPolyShooterPack;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// First-person Tactical Grenade system for the player (RGD-5 Frag, Flashbang, Smoke):
/// - Hotkeys: [4] RGD-5, [5] Flash, [6] Smoke, [G] cycle grenades, [1-3] or Scroll Wheel returns to gun.
/// - Positions the player's actual FP arms/hands via 2-bone IK so the right hand holds the grenade
///   and the left hand pulls the safety pin on wind-up, then snaps forward on throw.
/// - Left-Click (hold & release) = overhand throw; Right-Click (hold & release) = short underhand lob.
/// - Renders compact bottom-right tactical grenade HUD + Flashbang white-out blind overlay.
/// </summary>
[DefaultExecutionOrder(50)]
public class PlayerGrenadeController : MonoBehaviour
{
    [Header("Grenade Prefabs")]
    public GameObject rgd5Prefab;
    public GameObject flashPrefab;
    public GameObject smokePrefab;
    public GameObject explosionVfxPrefab;

    [Header("Starting Counts (Refilled on Respawn)")]
    public int startRgd5 = 2;
    public int startFlash = 2;
    public int startSmoke = 2;

    [Header("Throw Tuning")]
    public float overhandSpeed = 19.5f;
    public float overhandUpBoost = 3.4f;
    public float underhandSpeed = 10.0f;
    public float underhandUpBoost = 2.0f;

    [Header("FP Holding Pose (Camera Local Space)")]
    public Vector3 rightHandHoldLocal = new Vector3(0.20f, -0.15f, 0.35f);
    public Vector3 leftHandReadyLocal = new Vector3(-0.36f, -0.46f, 0.20f);
    public Vector3 rightHandCockLocal = new Vector3(0.32f, -0.02f, 0.22f);
    public Vector3 leftHandPinPullLocal = new Vector3(-0.04f, -0.08f, 0.34f);
    public Vector3 rightHandThrowEndLocal = new Vector3(0.08f, -0.04f, 0.56f);

    private enum HoldState { None, Idle, PullingPin, Throwing }

    private int[] counts = new int[3];
    private bool grenadeEquipped;
    private int activeIndex; // 0 = RGD-5, 1 = Flash, 2 = Smoke
    private HoldState state = HoldState.None;
    private float stateTimer;
    private bool isUnderhandThrow;
    private bool pinPulled;
    private bool wasPlayerAlive = true;

    private Character character;
    private PlayerCombatant playerCombatant;
    private InputAction inventoryNextAction;
    private InputAction reloadAction;
    private int reEnableInventoryNextFrame = -1;
    private Camera worldCam;
    private Camera fpCam;
    private Transform upperArmR, lowerArmR, handR, middleR, thumbR, indexR;
    private Transform upperArmL, lowerArmL, handL;
    private FieldInfo fHolstered, fHoldingFire, fHoldingAim, fAiming, fReloading;
    private Animator characterAnimator;

    private GameObject heldVisualRoot;
    private Transform heldPinTransform;
    private Vector3 heldPinDefaultLocalPos;
    private readonly List<Renderer> hiddenWeaponRenderers = new List<Renderer>();
    private GameObject hiddenWeaponObj;

    // Static Flashbang blind overlay & Grenade HUD icon state
    private static float flashBlindAlpha;
    private static Texture2D whiteTex;
    private static Texture2D darkPanelTex;
    private static Texture2D[] grenadeIcons;
    private static AudioClip pinPullClip;
    private static AudioClip whooshClip;

    public bool IsGrenadeEquipped => grenadeEquipped;

    public static void TriggerFlashBlind(float intensity)
    {
        flashBlindAlpha = Mathf.Max(flashBlindAlpha, Mathf.Clamp01(intensity) * 1.15f);
    }

    private void Awake()
    {
        RefillGrenades();
        CacheReferences();
        EnsureProceduralAudio();
    }

    private void OnEnable()
    {
        CacheReferences();
    }

    private void CacheReferences()
    {
        if (character == null) character = GetComponent<Character>();
        if (playerCombatant == null) playerCombatant = GetComponent<PlayerCombatant>();

        // Disable Infima Games debug TimeHandler & its Key-5 "Time Speed Toggle" action (which freezes Time.timeScale = 0!)
        foreach (var mb in GetComponents<MonoBehaviour>())
        {
            if (mb != null && mb.GetType().Name == "TimeHandler" && mb.enabled)
                mb.enabled = false;
        }
        var pi = GetComponent<PlayerInput>();
        if (pi != null && pi.actions != null)
        {
            pi.actions.FindAction("Time Speed Toggle", false)?.Disable();
            pi.actions.FindAction("Time Speed Up", false)?.Disable();
            pi.actions.FindAction("Time Speed Down", false)?.Disable();
            if (inventoryNextAction == null)
                inventoryNextAction = pi.actions.FindAction("Inventory Next", false);
            if (reloadAction == null)
                reloadAction = pi.actions.FindAction("Reload", false);
        }
        if (Time.timeScale <= 0.01f) Time.timeScale = 1f;

        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        if (character != null && fHolstered == null)
        {
            var t = character.GetType();
            fHolstered = t.GetField("holstered", flags);
            fHoldingFire = t.GetField("holdingButtonFire", flags);
            fHoldingAim = t.GetField("holdingButtonAim", flags);
            fAiming = t.GetField("aiming", flags);
            fReloading = t.GetField("reloading", flags);
            var fAnim = t.GetField("characterAnimator", flags);
            if (fAnim != null) characterAnimator = fAnim.GetValue(character) as Animator;
        }

        if (worldCam == null || fpCam == null)
        {
            foreach (var c in GetComponentsInChildren<Camera>(true))
            {
                if (c.name == "M107_PiP_ScopeCamera") continue;
                if (c.depth <= 0f && worldCam == null) worldCam = c;
                else if (c.depth > 0f && fpCam == null) fpCam = c;
            }
        }

        if (handR == null || handL == null)
        {
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (upperArmR == null && tr.name == "upperarm_r") upperArmR = tr;
                if (lowerArmR == null && tr.name == "lowerarm_r") lowerArmR = tr;
                if (handR == null && tr.name == "hand_r") handR = tr;
                if (middleR == null && tr.name == "middle_01_r") middleR = tr;
                if (thumbR == null && tr.name == "thumb_01_r") thumbR = tr;
                if (indexR == null && tr.name == "index_01_r") indexR = tr;
                if (upperArmL == null && tr.name == "upperarm_l") upperArmL = tr;
                if (lowerArmL == null && tr.name == "lowerarm_l") lowerArmL = tr;
                if (handL == null && tr.name == "hand_l") handL = tr;
            }
        }
    }

    public void RefillGrenades()
    {
        counts[0] = startRgd5;
        counts[1] = startFlash;
        counts[2] = startSmoke;
    }

    public int GetGrenadeCount(int idx)
    {
        return (idx >= 0 && idx < counts.Length) ? counts[idx] : 0;
    }

    public void AddGrenade(int idx, int amount = 1)
    {
        if (idx < 0 || idx >= counts.Length || amount <= 0) return;
        counts[idx] = Mathf.Min(9, counts[idx] + amount);
    }

    private void Update()
    {
        if (reEnableInventoryNextFrame >= 0 && Time.frameCount >= reEnableInventoryNextFrame)
        {
            reEnableInventoryNextFrame = -1;
            if (!grenadeEquipped)
            {
                if (inventoryNextAction != null) inventoryNextAction.Enable();
                if (reloadAction != null) reloadAction.Enable();
            }
        }

        if (DominationGameManager.Instance != null && DominationGameManager.Instance.MatchOver)
            return;

        // Decay flashbang blind smoothly
        if (flashBlindAlpha > 0f)
            flashBlindAlpha = Mathf.Max(0f, flashBlindAlpha - Time.deltaTime * 0.42f);

        bool alive = playerCombatant == null || playerCombatant.IsAlive;
        if (!alive)
        {
            // Player died while holding a grenade: destroy held grenade visual,
            // but DO NOT re-enable hidden weapon renderers until respawn (otherwise the gun floats during killcam!)
            if (grenadeEquipped)
            {
                grenadeEquipped = false;
                state = HoldState.None;
                stateTimer = 0f;
                pinPulled = false;
                DestroyHeldVisual();
                if (character != null && fHolstered != null) fHolstered.SetValue(character, false);
                reEnableInventoryNextFrame = Time.frameCount + 1;
            }
            wasPlayerAlive = false;
            return;
        }
        else if (!wasPlayerAlive)
        {
            // Player just respawned -> restore any weapon renderers hidden before death (grenades are bought in Shop!)
            RestoreHiddenWeaponRenderers();
            wasPlayerAlive = true;
        }

        HandleInput();
        UpdateStateMachine();
    }

    private void HandleInput()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null) return;

        // Direct hotkeys: [4] RGD-5, [5] Flash, [6] Smoke, [G] Cycle
        // Block switching to grenades while the weapon is reloading (or while R is held)
        bool blockGrenadeSwitch = !grenadeEquipped && (IsWeaponReloading() || kb.rKey.isPressed);
        if (!blockGrenadeSwitch)
        {
            if (kb.digit4Key.wasPressedThisFrame) TryEquipIndex(0);
            else if (kb.digit5Key.wasPressedThisFrame) TryEquipIndex(1);
            else if (kb.digit6Key.wasPressedThisFrame) TryEquipIndex(2);
            else if (kb.gKey.wasPressedThisFrame) CycleGrenade();
        }

        // Switching back to guns via Q, 1/2/3, or Mouse Scroll Wheel
        if (grenadeEquipped && state != HoldState.Throwing)
        {
            bool scrollUsed = mouse != null && Mathf.Abs(mouse.scroll.ReadValue().y) > 0.1f;
            if (kb.qKey.wasPressedThisFrame || kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.digit3Key.wasPressedThisFrame || scrollUsed)
            {
                UnequipGrenade();
                return;
            }
        }

        if (!grenadeEquipped || mouse == null) return;

        // Keep gun from firing/aiming while holding a grenade
        SuppressGunActions();

        if (state == HoldState.Idle)
        {
            if (mouse.leftButton.wasPressedThisFrame)
                BeginPullPin(false);
            else if (mouse.rightButton.wasPressedThisFrame)
                BeginPullPin(true);
        }
        else if (state == HoldState.PullingPin)
        {
            // Use !isPressed instead of wasReleasedThisFrame so quick-clicking never gets stuck!
            bool stillHolding = isUnderhandThrow ? mouse.rightButton.isPressed : mouse.leftButton.isPressed;
            if (!stillHolding && stateTimer >= 0.12f)
                BeginThrow();
        }
    }

    private void SuppressGunActions()
    {
        if (character == null) return;
        if (fHoldingFire != null) fHoldingFire.SetValue(character, false);
        if (fHoldingAim != null) fHoldingAim.SetValue(character, false);
        if (fAiming != null) fAiming.SetValue(character, false);
    }

    private void CycleGrenade()
    {
        if (!grenadeEquipped)
        {
            for (int i = 0; i < 3; i++)
            {
                int idx = (activeIndex + i) % 3;
                if (counts[idx] > 0) { EquipGrenade(idx); return; }
            }
            return;
        }

        // Cycle to next available grenade, or back to gun if none/wrapped
        for (int i = 1; i <= 2; i++)
        {
            int idx = (activeIndex + i) % 3;
            if (counts[idx] > 0) { EquipGrenade(idx); return; }
        }
        UnequipGrenade();
    }

    private void TryEquipIndex(int idx)
    {
        if (grenadeEquipped && activeIndex == idx && state == HoldState.Idle)
        {
            UnequipGrenade();
            return;
        }
        if (counts[idx] <= 0) return;
        EquipGrenade(idx);
    }

    public bool IsWeaponReloading()
    {
        if (character != null && fReloading != null)
        {
            object val = fReloading.GetValue(character);
            if (val is bool b && b) return true;
        }
        if (characterAnimator != null && characterAnimator.isActiveAndEnabled)
        {
            int layers = characterAnimator.layerCount;
            for (int i = 0; i < layers; i++)
            {
                var st = characterAnimator.GetCurrentAnimatorStateInfo(i);
                if (st.IsName("Reload") || st.IsName("Reload Empty") || st.IsName("Reload Open") || st.IsName("Reload Insert") || st.IsName("Reload Close"))
                    return true;
                if (characterAnimator.IsInTransition(i))
                {
                    var next = characterAnimator.GetNextAnimatorStateInfo(i);
                    if (next.IsName("Reload") || next.IsName("Reload Empty") || next.IsName("Reload Open") || next.IsName("Reload Insert") || next.IsName("Reload Close"))
                        return true;
                }
            }
        }
        return false;
    }

    public void EquipGrenade(int idx)
    {
        if (idx < 0 || idx > 2 || counts[idx] <= 0) return;
        CacheReferences();
        if (!grenadeEquipped && IsWeaponReloading()) return;

        activeIndex = idx;
        grenadeEquipped = true;
        state = HoldState.Idle;
        stateTimer = 0f;
        pinPulled = false;

        // Block PlayerInput's Q ("Inventory Next") and R ("Reload") while holding a grenade
        reEnableInventoryNextFrame = -1;
        if (inventoryNextAction != null)
            inventoryNextAction.Disable();
        if (reloadAction != null)
            reloadAction.Disable();

        HideEquippedWeapon(true);
        SpawnHeldVisual(idx);
        SuppressGunActions();
    }

    public void UnequipGrenade()
    {
        grenadeEquipped = false;
        state = HoldState.None;
        stateTimer = 0f;
        pinPulled = false;

        DestroyHeldVisual();
        HideEquippedWeapon(false);

        // Re-enable Q ("Inventory Next") on the next frame so the Q press that put the grenade away doesn't skip guns
        reEnableInventoryNextFrame = Time.frameCount + 1;
    }

    private void BeginPullPin(bool underhand)
    {
        state = HoldState.PullingPin;
        stateTimer = 0f;
        isUnderhandThrow = underhand;
        pinPulled = false;

        if (pinPullClip != null && worldCam != null)
            AudioSource.PlayClipAtPoint(pinPullClip, worldCam.transform.position, 0.55f);
    }

    private void BeginThrow()
    {
        state = HoldState.Throwing;
        stateTimer = 0f;

        if (whooshClip != null && worldCam != null)
            AudioSource.PlayClipAtPoint(whooshClip, worldCam.transform.position, 0.65f);

        SpawnThrownGrenade(activeIndex, isUnderhandThrow);
        counts[activeIndex] = Mathf.Max(0, counts[activeIndex] - 1);
        DestroyHeldVisual();
    }

    private void UpdateStateMachine()
    {
        if (!grenadeEquipped) return;
        stateTimer += Time.deltaTime;

        if (state == HoldState.PullingPin && !pinPulled && stateTimer >= 0.22f)
            pinPulled = true;

        if (state == HoldState.Throwing && stateTimer >= 0.28f)
        {
            // Auto re-equip same grenade if remaining, otherwise switch back to gun
            if (counts[activeIndex] > 0)
                EquipGrenade(activeIndex);
            else
                UnequipGrenade();
        }
    }

    private void LateUpdate()
    {
        if (!grenadeEquipped || fpCam == null || handR == null || upperArmR == null || lowerArmR == null)
            return;

        SuppressGunActions();

        // Keep equipped weapon hidden if inventory swapped anything
        // Block PlayerInput's Q ("Inventory Next") while holding a grenade so 1st Q returns to the SAME gun
        reEnableInventoryNextFrame = -1;
        if (inventoryNextAction != null)
            inventoryNextAction.Disable();

        HideEquippedWeapon(true);

        Transform camT = fpCam.transform;
        float bob = Mathf.Sin(Time.time * 2.4f) * 0.004f;

        Vector3 targetR = rightHandHoldLocal + new Vector3(0f, bob, 0f);
        Vector3 targetL = leftHandReadyLocal + new Vector3(0f, -bob * 0.6f, 0f);

        if (state == HoldState.PullingPin)
        {
            float p = Mathf.Clamp01(stateTimer / 0.26f);
            float ease = p * p * (3f - 2f * p);
            targetR = Vector3.Lerp(rightHandHoldLocal, rightHandCockLocal, ease);
            targetL = Vector3.Lerp(leftHandReadyLocal, leftHandPinPullLocal, ease);

            if (heldPinTransform != null)
            {
                heldPinTransform.localPosition = heldPinDefaultLocalPos + new Vector3(-0.08f * ease, 0.02f * ease, 0f);
                if (p > 0.85f) heldPinTransform.gameObject.SetActive(false);
            }
        }
        else if (state == HoldState.Throwing)
        {
            float p = Mathf.Clamp01(stateTimer / 0.18f);
            float ease = 1f - (1f - p) * (1f - p);
            targetR = Vector3.Lerp(rightHandCockLocal, rightHandThrowEndLocal, ease);
            targetL = Vector3.Lerp(leftHandPinPullLocal, new Vector3(-0.26f, -0.30f, 0.24f), ease);
        }

        if (state == HoldState.Idle)
            targetR += new Vector3(0.01f, 0.045f, 0.03f);

        // Place right hand in upright palm-facing grenade grip (same clean grip for RGD-5, Flash, and Smoke):
        Vector3 worldR = camT.TransformPoint(targetR);
        SolveTwoBoneIK(upperArmR, lowerArmR, handR, worldR, 1f, -camT.up + camT.right * 0.55f);

        if (middleR != null && thumbR != null)
        {
            Vector3 curFwd = (middleR.position - handR.position).normalized;
            // Upright palm-facing grip: palm faces camera, thumb wraps upper-front, 4 fingers curl around the left side
            Vector3 wantFwd = (-camT.right * 0.85f + camT.up * 0.20f + camT.forward * 0.48f).normalized;
            Vector3 wantThumbDir = Vector3.ProjectOnPlane(camT.up * 0.80f - camT.forward * 0.55f - camT.right * 0.15f, wantFwd);

            if (curFwd.sqrMagnitude > 0.001f)
                handR.rotation = Quaternion.FromToRotation(curFwd, wantFwd) * handR.rotation;

            Vector3 curThumbDir = Vector3.ProjectOnPlane(thumbR.position - handR.position, wantFwd);
            if (curThumbDir.sqrMagnitude > 1e-5f && wantThumbDir.sqrMagnitude > 1e-5f)
            {
                float roll = Vector3.SignedAngle(curThumbDir.normalized, wantThumbDir.normalized, wantFwd);
                handR.rotation = Quaternion.AngleAxis(roll, wantFwd) * handR.rotation;
            }
        }

        if (upperArmL != null && lowerArmL != null && handL != null)
        {
            Vector3 worldL = camT.TransformPoint(targetL);
            Quaternion origHandL = handL.rotation;
            SolveTwoBoneIK(upperArmL, lowerArmL, handL, worldL, 1f, -camT.up - camT.right * 0.5f);
            handL.rotation = Quaternion.Slerp(handL.rotation, origHandL, 0.5f);
        }

        // Seat held 3D grenade snugly inside the right hand (same upright position for RGD-5, Flash, and Smoke)!
        if (heldVisualRoot != null)
        {
            Vector3 palmPos = (middleR != null && thumbR != null)
                ? (middleR.position * 0.50f + thumbR.position * 0.50f)
                  + camT.forward * 0.006f + camT.up * 0.004f - camT.right * 0.024f
                : handR.position + camT.up * 0.03f + camT.forward * 0.04f;
            float tiltZ = state == HoldState.PullingPin ? -10f : 6f;
            heldVisualRoot.transform.position = palmPos;
            heldVisualRoot.transform.rotation = camT.rotation * Quaternion.Euler(4f, 165f, tiltZ);
        }
    }

    private void SpawnHeldVisual(int idx)
    {
        DestroyHeldVisual();
        GameObject prefab = GetPrefabForIndex(idx);
        if (prefab == null) return;

        heldVisualRoot = Instantiate(prefab);
        heldVisualRoot.name = "FP_HeldGrenade";
        SetLayerRecursive(heldVisualRoot, 9); // First Person View layer!

        // Remove any colliders or rigidbodies on the FP held visual
        foreach (var c in heldVisualRoot.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var rb in heldVisualRoot.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);

        // Match Flash size to Smoke size (Smoke is ~0.071 x 0.152 vs Flash 0.038 x 0.126)
        heldVisualRoot.transform.localScale = idx == 1 ? new Vector3(1.60f, 1.22f, 1.60f) : Vector3.one;

        heldPinTransform = heldVisualRoot.transform.Find("Pin");
        if (heldPinTransform != null)
            heldPinDefaultLocalPos = heldPinTransform.localPosition;
    }

    private void DestroyHeldVisual()
    {
        if (heldVisualRoot != null)
        {
            Destroy(heldVisualRoot);
            heldVisualRoot = null;
            heldPinTransform = null;
        }
    }

    private void SpawnThrownGrenade(int idx, bool underhand)
    {
        GameObject prefab = GetPrefabForIndex(idx);
        if (prefab == null || worldCam == null) return;

        Transform camT = worldCam.transform;
        Vector3 spawnPos = camT.position + camT.forward * 0.55f + camT.right * 0.14f - camT.up * 0.08f;

        var obj = Instantiate(prefab, spawnPos, camT.rotation);
        obj.name = $"Thrown_{prefab.name}";
        if (idx == 1) obj.transform.localScale = new Vector3(1.60f, 1.22f, 1.60f);
        SetLayerRecursive(obj, 0); // Default world layer

        // Remove pin on thrown grenade
        var pin = obj.transform.Find("Pin");
        if (pin != null) pin.gameObject.SetActive(false);

        // Physics setup
        var col = obj.GetComponent<Collider>();
        if (col == null)
        {
            var sc = obj.AddComponent<SphereCollider>();
            sc.radius = 0.055f;
            col = sc;
        }
        var pmat = new PhysicsMaterial("GrenadeBounce")
        {
            bounciness = 0.36f,
            dynamicFriction = 0.45f,
            staticFriction = 0.5f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        col.material = pmat;

        // Ignore collision with player's own colliders
        foreach (var pCol in GetComponentsInChildren<Collider>(true))
        {
            if (pCol != null && pCol.enabled)
                Physics.IgnoreCollision(col, pCol, true);
        }

        var rb = obj.GetComponent<Rigidbody>();
        if (rb == null) rb = obj.AddComponent<Rigidbody>();
        rb.mass = 0.45f;
        rb.linearDamping = 0.06f;
        rb.angularDamping = 0.35f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        float fwdSpd = underhand ? underhandSpeed : overhandSpeed;
        float upSpd = underhand ? underhandUpBoost : overhandUpBoost;
        rb.linearVelocity = camT.forward * fwdSpd + camT.up * upSpd;
        rb.angularVelocity = camT.right * 9f + camT.up * 4f;

        var tg = obj.AddComponent<ThrownGrenade>();
        tg.grenadeType = (GrenadeType)idx;
        tg.throwerTeam = playerCombatant != null ? playerCombatant.Team : Team.CounterTerrorist;
        tg.fuseTime = idx == 0 ? 2.4f : (idx == 1 ? 1.5f : 1.6f);
        tg.explosionVfxPrefab = explosionVfxPrefab;
    }

    private GameObject GetPrefabForIndex(int idx)
    {
        switch (idx)
        {
            case 0: return rgd5Prefab;
            case 1: return flashPrefab;
            case 2: return smokePrefab;
            default: return rgd5Prefab;
        }
    }

    private void HideEquippedWeapon(bool hide)
    {
        if (character == null) return;
        var inv = character.GetInventory();
        var wep = inv != null ? inv.GetEquipped() : null;
        GameObject wepObj = wep != null ? wep.gameObject : null;

        if (hide)
        {
            if (wepObj != null && wepObj != hiddenWeaponObj)
            {
                RestoreHiddenWeaponRenderers();
                hiddenWeaponObj = wepObj;
                hiddenWeaponRenderers.Clear();
                foreach (var r in wepObj.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null && r.enabled)
                    {
                        r.enabled = false;
                        hiddenWeaponRenderers.Add(r);
                    }
                }
            }
            if (fHolstered != null) fHolstered.SetValue(character, true);
        }
        else
        {
            RestoreHiddenWeaponRenderers();
            if (fHolstered != null) fHolstered.SetValue(character, false);
        }
    }

    private void RestoreHiddenWeaponRenderers()
    {
        for (int i = 0; i < hiddenWeaponRenderers.Count; i++)
        {
            if (hiddenWeaponRenderers[i] != null)
                hiddenWeaponRenderers[i].enabled = true;
        }
        hiddenWeaponRenderers.Clear();
        hiddenWeaponObj = null;
    }

    private static void SetLayerRecursive(GameObject obj, int layer)
    {
        obj.layer = layer;
        for (int i = 0; i < obj.transform.childCount; i++)
            SetLayerRecursive(obj.transform.GetChild(i).gameObject, layer);
    }

    private static void SolveTwoBoneIK(Transform upperArm, Transform lowerArm, Transform hand, Vector3 targetWorld, float weight, Vector3 poleHint)
    {
        Vector3 a = upperArm.position;
        Vector3 b = lowerArm.position;
        Vector3 c = hand.position;
        Vector3 t = Vector3.Lerp(c, targetWorld, weight);

        float lenAB = Vector3.Distance(a, b);
        float lenBC = Vector3.Distance(b, c);
        Vector3 ac = c - a;
        Vector3 at = t - a;
        if (lenAB <= 0.01f || lenBC <= 0.01f || ac.sqrMagnitude <= 0.0001f || at.sqrMagnitude <= 0.0001f)
            return;

        Vector3 dirAT = at.normalized;
        Vector3 planeNormal = Vector3.Cross(dirAT, poleHint);
        if (planeNormal.sqrMagnitude < 1e-6f)
            planeNormal = Vector3.Cross(dirAT, Vector3.down);
        planeNormal.Normalize();

        float minReach = Mathf.Abs(lenAB - lenBC) + 0.005f;
        float maxReach = lenAB + lenBC - 0.005f;
        float d = Mathf.Clamp(at.magnitude, minReach, maxReach);

        float cosA = Mathf.Clamp((lenAB * lenAB + d * d - lenBC * lenBC) / (2f * lenAB * d), -1f, 1f);
        float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;

        Vector3 desiredAB = (Quaternion.AngleAxis(angleA, planeNormal) * dirAT).normalized;
        upperArm.rotation = Quaternion.FromToRotation((b - a).normalized, desiredAB) * upperArm.rotation;

        Vector3 curBC = hand.position - lowerArm.position;
        Vector3 wantBC = t - lowerArm.position;
        if (curBC.sqrMagnitude > 0.0001f && wantBC.sqrMagnitude > 0.0001f)
            lowerArm.rotation = Quaternion.FromToRotation(curBC.normalized, wantBC.normalized) * lowerArm.rotation;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (DominationGameManager.Instance != null &&
            (DominationGameManager.Instance.MatchOver || !DominationGameManager.Instance.TeamSelected || DominationGameManager.Instance.IsPaused))
            return;
        EnsureUITextures();

        // 1. Flashbang white-out blind screen (drawn on top of everything)
        if (flashBlindAlpha > 0.01f && whiteTex != null)
        {
            GUI.depth = -10;
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 0.98f, Mathf.Clamp01(flashBlindAlpha));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), whiteTex);
            GUI.color = prev;
        }

        if (playerCombatant != null && !playerCombatant.IsAlive) return;
        if (DominationGameManager.Instance != null && DominationGameManager.Instance.MatchOver) return;

        // 2. Compact Tactical Grenade Icon Slot Bar (bottom-right)
        GUI.depth = 2;
        float slotW = 76f;
        float slotH = 66f;
        float gap = 8f;
        float totalW = slotW * 3f + gap * 2f;
        float startX = Screen.width - totalW - 22f;
        float startY = Screen.height - slotH - 22f;

        string[] keys = { "4", "5", "6" };
        var keyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = 11,
            fontStyle = FontStyle.Bold
        };
        var countStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.LowerRight,
            fontSize = 15,
            fontStyle = FontStyle.Bold
        };

        for (int i = 0; i < 3; i++)
        {
            Rect r = new Rect(startX + i * (slotW + gap), startY, slotW, slotH);
            bool selected = grenadeEquipped && activeIndex == i;
            bool empty = counts[i] <= 0;

            Color prev = GUI.color;
            GUI.color = selected
                ? new Color(0.16f, 0.50f, 0.90f, 0.88f)
                : new Color(0.03f, 0.04f, 0.06f, empty ? 0.40f : 0.72f);
            GUI.DrawTexture(r, darkPanelTex);

            // Crisp grenade silhouette icon centered inside the slot
            Texture2D icon = (grenadeIcons != null && i < grenadeIcons.Length) ? grenadeIcons[i] : null;
            if (icon != null)
            {
                float iconSize = 46f;
                Rect iconRect = new Rect(r.x + (r.width - iconSize) * 0.5f - 4f, r.y + (r.height - iconSize) * 0.5f, iconSize, iconSize);
                GUI.color = selected
                    ? new Color(1f, 0.95f, 0.60f, 1f)
                    : (empty ? new Color(0.45f, 0.45f, 0.48f, 0.55f) : Color.white);
                GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true);
            }
            GUI.color = prev;

            keyStyle.normal.textColor = empty ? new Color(0.50f, 0.50f, 0.54f) : new Color(0.75f, 0.82f, 0.92f);
            countStyle.normal.textColor = selected ? new Color(1f, 0.92f, 0.45f) : (empty ? new Color(0.5f, 0.5f, 0.5f) : Color.white);

            GUI.Label(new Rect(r.x + 6f, r.y + 4f, 22f, 18f), keys[i], keyStyle);
            GUI.Label(new Rect(r.x, r.y + r.height - 24f, r.width - 6f, 20f), $"x{counts[i]}", countStyle);
        }
    }

    private void OnDisable()
    {
        UnequipGrenade();
        reEnableInventoryNextFrame = -1;
        if (inventoryNextAction != null)
            inventoryNextAction.Enable();
    }

    private static void EnsureUITextures()
    {
        if (whiteTex == null)
        {
            whiteTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var px = new Color32[4];
            for (int i = 0; i < 4; i++) px[i] = new Color32(255, 255, 255, 255);
            whiteTex.SetPixels32(px);
            whiteTex.Apply(false, true);
        }
        if (grenadeIcons == null)
        {
            grenadeIcons = new Texture2D[]
            {
                Resources.Load<Texture2D>("T_UI_GRENADE_RGD5"),
                Resources.Load<Texture2D>("T_UI_GRENADE_FLASH"),
                Resources.Load<Texture2D>("T_UI_GRENADE_SMOKE")
            };
        }
        if (darkPanelTex == null)
        {
            darkPanelTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var px = new Color32[4];
            for (int i = 0; i < 4; i++) px[i] = new Color32(255, 255, 255, 255);
            darkPanelTex.SetPixels32(px);
            darkPanelTex.Apply(false, true);
        }
    }

    private static void EnsureProceduralAudio()
    {
        if (pinPullClip == null)
        {
            int sr = 22050, len = sr / 6;
            var data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 38f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * 2400f * t) * 0.4f + Mathf.Sin(2f * Mathf.PI * 3900f * t) * 0.3f) * env;
            }
            pinPullClip = AudioClip.Create("GrenadePinPull", len, 1, sr, false);
            pinPullClip.SetData(data, 0);
        }
        if (whooshClip == null)
        {
            int sr = 22050, len = sr / 5;
            var data = new float[len];
            var rng = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.2f) * Mathf.PI);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.22f);
                data[i] = lp * env * 0.55f;
            }
            whooshClip = AudioClip.Create("GrenadeWhoosh", len, 1, sr, false);
            whooshClip.SetData(data, 0);
        }
    }
}
