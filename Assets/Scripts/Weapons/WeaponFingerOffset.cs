using UnityEngine;

/// <summary>
/// Applies a subtle per-weapon finger bone offset (e.g. left thumb tilt) in LateUpdate
/// only while this weapon GameObject is active/equipped.
/// </summary>
public class WeaponFingerOffset : MonoBehaviour
{
    public string boneName = "thumb_01_l";
    public string tipBoneName = "thumb_02_l";

    [Tooltip("Positive tilts the thumb base toward the right side of the screen; negative tilts left.")]
    public float tiltRightDegrees = -14f;

    [Tooltip("Positive curves the thumb tip toward the right side of the screen.")]
    public float tipTiltRightDegrees = 5f;

    [Header("Reload Thumb Clearance")]
    [Tooltip("Thumb base tilt during Reload/Reload Empty (negative opens thumb left away from magazine).")]
    public float reloadBaseTiltRightDegrees = 18f;

    [Tooltip("Thumb tip tilt during Reload/Reload Empty (negative opens thumb tip away from magazine).")]
    public float reloadTipTiltRightDegrees = 8f;

    [Header("Idle/ADS Left-Hand Grip IK")]
    [Tooltip("Guides left arm/hand onto a custom handguard grip point (in weapon root local space) during Idle/Walk/ADS.")]
    public bool alignHandToGrip = false;
    [Tooltip("Target point in SKEL_AR_01/root local space (-Y = forward toward muzzle, +Z = up, +X = right).")]
    public Vector3 gripTargetLocalInRoot = new Vector3(-0.025f, -0.34f, -0.015f);
    [Range(0f, 1f)]
    public float gripAlignWeight = 1f;
    [Tooltip("Optional extra Euler rotation on hand_l while cradling the handguard (e.g. palm-up support grip).")]
    public Vector3 gripHandEulerOffset = Vector3.zero;

    [Header("Idle/ADS Right-Hand Pistol Grip IK")]
    [Tooltip("Guides right arm/hand onto the weapon's pistol grip (in SKEL_AR_01/root local space).")]
    public bool alignRightHandToGrip = false;
    [Tooltip("Target point for hand_r in SKEL_AR_01/root local space (-Y = forward toward muzzle, +Z = up, +X = right).")]
    public Vector3 rightGripTargetLocalInRoot = new Vector3(0.010f, -0.145f, 0.012f);
    [Range(0f, 1f)]
    public float rightGripAlignWeight = 1f;
    [Tooltip("Optional extra Euler rotation on hand_r while gripping the pistol grip.")]
    public Vector3 rightGripHandEulerOffset = Vector3.zero;

    [Header("Reload Left-Hand Mag Alignment")]
    [Tooltip("Smoothly guides left forearm/hand onto this magazine object during Reload so the hand grips the mag solidly.")]
    public bool alignHandToMagOnReload = false;
    public string magObjectName = "M4_8_Mag_Animated";
    public float reloadMagAlignWeight = 0.85f;
    public Vector3 reloadMagGrabOffset = new Vector3(-0.02f, -0.02f, 0.0f);

    [Tooltip("Optional extra pitch/yaw offset in bone local Euler degrees.")]
    public Vector3 extraLocalEuler = Vector3.zero;

    Transform targetBone;
    Transform tipBone;
    Transform upperArmL;
    Transform lowerArmL;
    Transform handL;
    Transform upperArmR;
    Transform lowerArmR;
    Transform handR;
    Transform weaponRoot;
    Renderer magRenderer;
    Transform camTransform;
    Animator characterAnimator;
    int actionsLayerIndex = -1;
    float currentReloadBlend = 0f;
    float currentHolsterWeight = 1f;

    void OnEnable()
    {
        currentHolsterWeight = 0f;
        currentReloadBlend = 0f;
        ResolveReferences();
    }

    void ResolveReferences()
    {
        if (targetBone != null && tipBone != null && camTransform != null && characterAnimator != null
            && upperArmL != null && lowerArmL != null && handL != null
            && upperArmR != null && lowerArmR != null && handR != null) return;
        var root = transform.root;
        if (root == null) return;

        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (targetBone == null && t.name == boneName)
                targetBone = t;
            if (tipBone == null && !string.IsNullOrEmpty(tipBoneName) && t.name == tipBoneName)
                tipBone = t;
            if (upperArmL == null && t.name == "upperarm_l")
                upperArmL = t;
            if (lowerArmL == null && t.name == "lowerarm_l")
                lowerArmL = t;
            if (handL == null && t.name == "hand_l")
                handL = t;
            if (upperArmR == null && t.name == "upperarm_r")
                upperArmR = t;
            if (lowerArmR == null && t.name == "lowerarm_r")
                lowerArmR = t;
            if (handR == null && t.name == "hand_r")
                handR = t;
            if (camTransform == null && t.TryGetComponent<Camera>(out var c) && c.CompareTag("MainCamera"))
                camTransform = t;
        }
        if (camTransform == null && Camera.main != null)
            camTransform = Camera.main.transform;

        if (weaponRoot == null)
            weaponRoot = transform.Find("SKEL_AR_01/root");

        if (magRenderer == null && !string.IsNullOrEmpty(magObjectName))
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.name == magObjectName) { magRenderer = r; break; }
        }

        if (characterAnimator == null)
        {
            var ch = root.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Character>(true);
            if (ch != null)
            {
                characterAnimator = ch.GetComponentInChildren<Animator>(true);
                if (characterAnimator != null)
                    actionsLayerIndex = characterAnimator.GetLayerIndex("Layer Actions");
            }
        }
    }

    void LateUpdate()
    {
        if (targetBone == null || tipBone == null || upperArmL == null || lowerArmL == null) ResolveReferences();
        if (targetBone == null || camTransform == null) return;

        bool reloading = false;
        bool otherAction = false;
        float reloadNormTime = 0f;
        if (characterAnimator != null && actionsLayerIndex >= 0)
        {
            var st = characterAnimator.GetCurrentAnimatorStateInfo(actionsLayerIndex);
            if (st.IsName("Reload") || st.IsName("Reload Empty"))
            {
                reloading = true;
                reloadNormTime = st.normalizedTime % 1f;
            }
            else if (!st.IsName("Default") && !st.IsName("Empty"))
                otherAction = true;
        }

        // Blend reload-specific thumb angle across the full pull-out + mag-insert window (0.08..0.88)
        float targetReload = 0f;
        if (reloading)
        {
            float inR = Mathf.InverseLerp(0.08f, 0.18f, reloadNormTime);
            float outR = 1f - Mathf.InverseLerp(0.80f, 0.90f, reloadNormTime);
            targetReload = Mathf.Clamp01(inR * outR);
        }
        currentReloadBlend = Mathf.MoveTowards(currentReloadBlend, targetReload, 12f * Time.deltaTime);

        float targetWeight = otherAction ? 0f : 1f;
        currentHolsterWeight = Mathf.MoveTowards(currentHolsterWeight, targetWeight, 10f * Time.deltaTime);
        if (currentHolsterWeight <= 0.001f) return;

        // Idle/ADS/Reload right-hand pistol grip IK (keeps hand_r glued to compact weapon grips like Uzi)
        if (alignRightHandToGrip && weaponRoot != null && upperArmR != null && lowerArmR != null && handR != null)
        {
            float rWeight = currentHolsterWeight * rightGripAlignWeight;
            if (rWeight > 0.01f)
            {
                Vector3 rGripWorld = weaponRoot.TransformPoint(rightGripTargetLocalInRoot);
                SolveTwoBoneIK(upperArmR, lowerArmR, handR, rGripWorld, rWeight);
                if (rightGripHandEulerOffset.sqrMagnitude > 0.0001f)
                    handR.localRotation *= Quaternion.Euler(rightGripHandEulerOffset * rWeight);
            }
        }

        // Idle/ADS left-hand handguard grip IK (blends out smoothly during Reload / Holster)
        if (alignHandToGrip && weaponRoot != null && upperArmL != null && lowerArmL != null && handL != null)
        {
            float idleWeight = currentHolsterWeight * (1f - currentReloadBlend) * gripAlignWeight;
            if (idleWeight > 0.01f)
            {
                Vector3 gripWorld = weaponRoot.TransformPoint(gripTargetLocalInRoot);
                SolveTwoBoneIK(upperArmL, lowerArmL, handL, gripWorld, idleWeight);
                if (gripHandEulerOffset.sqrMagnitude > 0.0001f)
                    handL.localRotation *= Quaternion.Euler(gripHandEulerOffset * idleWeight);
            }
        }

        // Smoothly guide left arm (2-bone IK on upperarm_l + lowerarm_l) across full pull-out + mag-insert window (0.10..0.91)
        if (alignHandToMagOnReload && reloading && lowerArmL != null && handL != null && magRenderer != null)
        {
            float inBlend = Mathf.InverseLerp(0.10f, 0.20f, reloadNormTime);
            float outBlend = 1f - Mathf.InverseLerp(0.82f, 0.92f, reloadNormTime);
            float magWeight = Mathf.Clamp01(inBlend * outBlend) * reloadMagAlignWeight;
            if (magWeight > 0.01f)
            {
                Vector3 magTarget = magRenderer.bounds.center
                    + camTransform.right * reloadMagGrabOffset.x
                    + camTransform.up * reloadMagGrabOffset.y
                    + camTransform.forward * reloadMagGrabOffset.z;

                if (upperArmL != null)
                    SolveTwoBoneIK(upperArmL, lowerArmL, handL, magTarget, magWeight);
                else
                {
                    Vector3 curDir = handL.position - lowerArmL.position;
                    Vector3 wantDir = magTarget - lowerArmL.position;
                    if (curDir.sqrMagnitude > 0.0001f && wantDir.sqrMagnitude > 0.0001f)
                    {
                        Quaternion delta = Quaternion.FromToRotation(curDir.normalized, wantDir.normalized);
                        lowerArmL.rotation = Quaternion.Slerp(Quaternion.identity, delta, magWeight) * lowerArmL.rotation;
                    }
                }
            }
        }

        float baseDeg = Mathf.Lerp(tiltRightDegrees, reloadBaseTiltRightDegrees, currentReloadBlend) * currentHolsterWeight;
        float tipDeg = Mathf.Lerp(tipTiltRightDegrees, reloadTipTiltRightDegrees, currentReloadBlend) * currentHolsterWeight;

        if (Mathf.Abs(baseDeg) > 0.01f)
            targetBone.rotation = Quaternion.AngleAxis(-baseDeg, camTransform.forward) * targetBone.rotation;

        if (tipBone != null && Mathf.Abs(tipDeg) > 0.01f)
            tipBone.rotation = Quaternion.AngleAxis(-tipDeg, camTransform.forward) * tipBone.rotation;

        if (extraLocalEuler.sqrMagnitude > 0.0001f)
            targetBone.localRotation *= Quaternion.Euler(extraLocalEuler * currentHolsterWeight * (1f - currentReloadBlend));
    }

    void SolveTwoBoneIK(Transform upperArm, Transform lowerArm, Transform hand, Vector3 targetWorld, float weight)
    {
        Quaternion origHandRot = hand.rotation;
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

        Vector3 planeNormal = Vector3.Cross(ac, b - a);
        if (planeNormal.sqrMagnitude < 1e-6f)
            planeNormal = Vector3.Cross(ac, -camTransform.up - camTransform.right);
        planeNormal.Normalize();

        Vector3 dirAT = at.normalized;
        Quaternion swing = Quaternion.FromToRotation(ac.normalized, dirAT);
        Vector3 newPlaneNormal = (swing * planeNormal).normalized;

        float minReach = Mathf.Abs(lenAB - lenBC) + 0.005f;
        float maxReach = lenAB + lenBC - 0.005f;
        float d = Mathf.Clamp(at.magnitude, minReach, maxReach);

        float cosA = Mathf.Clamp((lenAB * lenAB + d * d - lenBC * lenBC) / (2f * lenAB * d), -1f, 1f);
        float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;

        Vector3 desiredAB = (Quaternion.AngleAxis(angleA, newPlaneNormal) * dirAT).normalized;
        upperArm.rotation = Quaternion.FromToRotation((b - a).normalized, desiredAB) * upperArm.rotation;

        Vector3 curBC = hand.position - lowerArm.position;
        Vector3 wantBC = t - lowerArm.position;
        if (curBC.sqrMagnitude > 0.0001f && wantBC.sqrMagnitude > 0.0001f)
            lowerArm.rotation = Quaternion.FromToRotation(curBC.normalized, wantBC.normalized) * lowerArm.rotation;

        hand.rotation = Quaternion.Slerp(hand.rotation, origHandRot, weight * 0.9f);
    }
}
