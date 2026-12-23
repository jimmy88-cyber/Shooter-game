using System.Reflection;
using InfimaGames.LowPolyShooterPack;
using UnityEngine;

/// <summary>
/// Warzone-style Dual-Render Picture-in-Picture (PiP) Sniper Scope for M107:
/// - Renders a dedicated zoomed-in camera (FOV ~20 deg) inside a large circular scope lens (90% screen height),
///   completely unobstructed by the 3D rifle rail.
/// - Keeps the peripheral world camera at a wider FOV (~62 deg) so left/right surroundings stay visible.
/// - Keeps the 3D M107 rifle peeking out cleanly below the scope bezel.
/// - Features a glossy metallic bezel ring, soft optical rim vignette, and razor-thin tactical crosshair.
/// </summary>
public class WeaponScopeZoom : MonoBehaviour
{
    [Header("Dual-Render PiP Zoom")]
    [Tooltip("Zoomed-in Field of View INSIDE the circular sniper lens (~20 = 4.5x zoom).")]
    [SerializeField] private float scopeLensFov = 20f;

    [Tooltip("Peripheral Field of View OUTSIDE the scope ring while aiming (wider = more situational awareness).")]
    [SerializeField] private float aimWorldFov = 62f;

    [Tooltip("FP Weapon Camera FOV while aiming (keeps the M107 rifle visible under the scope bezel).")]
    [SerializeField] private float aimFpFov = 58f;

    [Tooltip("How far (in meters) to pull the M107 rifle closer toward the player while aiming.")]
    [SerializeField] private float aimPullBackDistance = 0.08f;

    [Tooltip("Zoom transition speed (higher = snappier).")]
    [SerializeField] private float zoomSpeed = 12f;

    [Header("Warzone Scope Lens")]
    [Tooltip("Enable Dual-Render PiP sniper scope overlay.")]
    [SerializeField] private bool useScopeOverlay = true;

    [Tooltip("Zoom alpha (0..1) at which the PiP sniper scope lens appears.")]
    [Range(0.25f, 0.85f)]
    [SerializeField] private float overlayThreshold = 0.50f;

    [Tooltip("Outer scope bezel diameter as a fraction of screen height (0.90 = Warzone large scope).")]
    [Range(0.55f, 0.98f)]
    [SerializeField] private float scopeSizeRatio = 0.90f;

    [Tooltip("RenderTexture resolution for the zoomed-in scope lens.")]
    [SerializeField] private int scopeResolution = 1024;

    [Header("Aim Sensitivity")]
    [Tooltip("Mouse sensitivity multiplier at full zoom (1 = unchanged).")]
    [Range(0.1f, 1f)]
    [SerializeField] private float aimSensitivityMultiplier = 0.35f;

    private CharacterBehaviour character;
    private Camera worldCamera;
    private Camera fpCamera;
    private Camera scopeCamera;
    private RenderTexture scopeRT;
    private Material pipMaterial;
    private MonoBehaviour cameraLook;
    private FieldInfo sensitivityField;

    private bool defaultsCaptured;
    private float defaultWorldFov = 90f;
    private float defaultFpFov = 60f;
    private Vector2 defaultSensitivity = Vector2.one;

    private float zoomAlpha;
    private float overlayAlpha;
    private bool scopeMeshHidden;
    private Renderer[] scopeTubeRenderers;
    private Transform weaponVisual;
    private Vector3 defaultVisualLocalPos;
    private bool visualPosCaptured;

    private static Texture2D sharedOverlayTex;

    private void Awake()
    {
        CacheReferences();
        EnsureOverlayTexture();
        EnsurePiPResources();
    }

    private void OnEnable()
    {
        CacheReferences();
        EnsureOverlayTexture();
        EnsurePiPResources();
        zoomAlpha = 0f;
        overlayAlpha = 0f;
        SetScopeMeshHidden(false);
        if (scopeCamera != null) scopeCamera.enabled = false;
    }

    private void CacheReferences()
    {
        if (character == null)
            character = GetComponentInParent<CharacterBehaviour>();

        Transform root = character != null ? character.transform : transform.root;

        if (worldCamera == null)
        {
            if (character != null)
                worldCamera = character.GetCameraWorld();

            if (worldCamera == null)
            {
                foreach (var c in root.GetComponentsInChildren<Camera>(true))
                {
                    if (c.depth <= 0f && c.name != "M107_PiP_ScopeCamera")
                    {
                        worldCamera = c;
                        break;
                    }
                }
            }
        }

        if (fpCamera == null)
        {
            foreach (var c in root.GetComponentsInChildren<Camera>(true))
            {
                if (c != worldCamera && c.depth > 0f && c.name != "M107_PiP_ScopeCamera")
                {
                    fpCamera = c;
                    break;
                }
            }
        }

        if (cameraLook == null)
        {
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null && mb.GetType().Name == "CameraLook")
                {
                    cameraLook = mb;
                    sensitivityField = mb.GetType().GetField(
                        "sensitivity",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    break;
                }
            }
        }

        if (scopeTubeRenderers == null)
        {
            Transform scopeTransform = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "TAN_LR_Scope_01")
                {
                    scopeTransform = t;
                    break;
                }
            }

            if (scopeTransform != null)
                scopeTubeRenderers = scopeTransform.GetComponentsInChildren<Renderer>(true);
        }

        if (weaponVisual == null)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "M107_Visual")
                {
                    weaponVisual = t;
                    break;
                }
            }
        }

        if (weaponVisual != null && !visualPosCaptured)
        {
            defaultVisualLocalPos = weaponVisual.localPosition;
            visualPosCaptured = true;
        }

        if (!defaultsCaptured)
        {
            if (worldCamera != null) defaultWorldFov = worldCamera.fieldOfView;
            if (fpCamera != null) defaultFpFov = fpCamera.fieldOfView;
            if (cameraLook != null && sensitivityField != null)
                defaultSensitivity = (Vector2)sensitivityField.GetValue(cameraLook);
            defaultsCaptured = true;
        }
    }

    private void EnsurePiPResources()
    {
        if (worldCamera == null) return;

        int res = Mathf.Clamp(scopeResolution, 512, 1024);
        if (scopeRT == null || scopeRT.width != res)
        {
            if (scopeRT != null) scopeRT.Release();
            scopeRT = new RenderTexture(res, res, 24, RenderTextureFormat.ARGB32);
            scopeRT.antiAliasing = 2;
            scopeRT.filterMode = FilterMode.Bilinear;
            scopeRT.Create();
        }

        if (scopeCamera == null)
        {
            Transform existing = worldCamera.transform.Find("M107_PiP_ScopeCamera");
            if (existing != null)
            {
                scopeCamera = existing.GetComponent<Camera>();
            }
            else
            {
                var camObj = new GameObject("M107_PiP_ScopeCamera");
                camObj.transform.SetParent(worldCamera.transform, false);
                camObj.transform.localPosition = Vector3.zero;
                camObj.transform.localRotation = Quaternion.identity;
                scopeCamera = camObj.AddComponent<Camera>();
            }

            scopeCamera.CopyFrom(worldCamera);
            // Exclude First Person View layer (9) so the 3D gun never appears inside the lens
            scopeCamera.cullingMask = worldCamera.cullingMask & ~(1 << 9);
            scopeCamera.aspect = 1f;
            scopeCamera.fieldOfView = scopeLensFov;
            scopeCamera.targetTexture = scopeRT;
            scopeCamera.depth = worldCamera.depth - 1f;
            scopeCamera.enabled = false;
        }

        if (pipMaterial == null)
        {
            Shader sh = Shader.Find("Hidden/SniperScopePiP");
            if (sh != null)
            {
                pipMaterial = new Material(sh);
                pipMaterial.SetTexture("_OverlayTex", sharedOverlayTex);
                pipMaterial.SetFloat("_LensRadius", 0.432f);
            }
        }
    }

    private void LateUpdate()
    {
        if (character == null || worldCamera == null)
        {
            CacheReferences();
            EnsurePiPResources();
            if (character == null || worldCamera == null) return;
        }

        bool alive = character.enabled && worldCamera.enabled;
        if (!alive)
        {
            zoomAlpha = 0f;
            overlayAlpha = 0f;
            SetScopeMeshHidden(false);
            if (scopeCamera != null) scopeCamera.enabled = false;
            ApplyZoom(0f);
            return;
        }

        bool isAiming = character.IsAiming();
        float target = isAiming ? 1f : 0f;

        float t = 1f - Mathf.Exp(-zoomSpeed * Time.deltaTime);
        zoomAlpha = Mathf.Lerp(zoomAlpha, target, t);
        if (Mathf.Abs(zoomAlpha - target) < 0.001f)
            zoomAlpha = target;

        bool scopedIn = useScopeOverlay && isAiming && zoomAlpha >= overlayThreshold;
        float overlayTarget = scopedIn ? 1f : 0f;
        float ot = 1f - Mathf.Exp(-22f * Time.deltaTime);
        overlayAlpha = Mathf.Lerp(overlayAlpha, overlayTarget, ot);
        if (Mathf.Abs(overlayAlpha - overlayTarget) < 0.005f)
            overlayAlpha = overlayTarget;

        SetScopeMeshHidden(scopedIn && overlayAlpha > 0.35f);
        ApplyZoom(zoomAlpha);

        if (scopeCamera != null)
        {
            bool needPiP = useScopeOverlay && overlayAlpha > 0.01f;
            scopeCamera.enabled = needPiP;
            if (needPiP)
            {
                scopeCamera.fieldOfView = scopeLensFov;
                scopeCamera.aspect = 1f;
            }
        }
    }

    private void SetScopeMeshHidden(bool hide)
    {
        if (scopeTubeRenderers == null || hide == scopeMeshHidden) return;
        for (int i = 0; i < scopeTubeRenderers.Length; i++)
        {
            if (scopeTubeRenderers[i] != null)
                scopeTubeRenderers[i].enabled = !hide;
        }
        scopeMeshHidden = hide;
    }

    private void ApplyZoom(float alpha)
    {
        if (worldCamera != null)
            worldCamera.fieldOfView = Mathf.Lerp(defaultWorldFov, aimWorldFov, alpha);

        if (fpCamera != null)
            fpCamera.fieldOfView = Mathf.Lerp(defaultFpFov, aimFpFov, alpha);

        if (cameraLook != null && sensitivityField != null)
        {
            float mult = Mathf.Lerp(1f, aimSensitivityMultiplier, alpha);
            sensitivityField.SetValue(cameraLook, defaultSensitivity * mult);
        }

        // Pull M107_Visual closer toward the player along +Y (in root bone space, -Y is forward, +Y is back toward player)
        if (weaponVisual != null && visualPosCaptured)
        {
            weaponVisual.localPosition = defaultVisualLocalPos + new Vector3(0f, aimPullBackDistance * alpha, 0f);
        }
    }

    private void OnGUI()
    {
        if (!useScopeOverlay || overlayAlpha <= 0.01f)
            return;

        if (DominationFPS.DominationGameManager.Instance != null &&
            (DominationFPS.DominationGameManager.Instance.MatchOver || !DominationFPS.DominationGameManager.Instance.TeamSelected || DominationFPS.DominationGameManager.Instance.IsPaused))
            return;

        if (Event.current.type != EventType.Repaint)
            return;

        if (sharedOverlayTex == null) EnsureOverlayTexture();
        if (pipMaterial == null || scopeRT == null) EnsurePiPResources();
        if (pipMaterial == null || scopeRT == null) return;

        // Draw behind DominationHUD (GUI.depth = 0) so scoreboard/killfeed/HP remain cleanly on top
        GUI.depth = 10;

        int sw = Screen.width;
        int sh = Screen.height;
        int scopeSize = Mathf.RoundToInt(Mathf.Min(sw, sh) * scopeSizeRatio);
        int x = (sw - scopeSize) / 2;
        int y = (sh - scopeSize) / 2;

        pipMaterial.SetTexture("_OverlayTex", sharedOverlayTex);
        pipMaterial.SetFloat("_Alpha", overlayAlpha);
        pipMaterial.SetFloat("_LensRadius", 0.432f);

        Graphics.DrawTexture(new Rect(x, y, scopeSize, scopeSize), scopeRT, pipMaterial);
    }

    private void OnDisable()
    {
        zoomAlpha = 0f;
        overlayAlpha = 0f;
        SetScopeMeshHidden(false);
        if (scopeCamera != null) scopeCamera.enabled = false;
        if (defaultsCaptured)
            ApplyZoom(0f);
    }

    private void OnDestroy()
    {
        if (scopeRT != null)
        {
            scopeRT.Release();
            Destroy(scopeRT);
            scopeRT = null;
        }
        if (pipMaterial != null)
        {
            Destroy(pipMaterial);
            pipMaterial = null;
        }
        if (scopeCamera != null)
        {
            Destroy(scopeCamera.gameObject);
            scopeCamera = null;
        }
    }

    /// <summary>
    /// Generates a 1024x1024 Warzone-style scope overlay texture:
    /// - Transparent outside the bezel (so wide-FOV peripheral world + 3D rifle underneath show cleanly)
    /// - Glossy 3D-shaded metallic dark bezel with specular rim highlights
    /// - Soft optical shadow/vignette around the inside perimeter of the glass
    /// - Razor-thin Intervention-style crosshair with subtle outer duplex stadia bars
    /// </summary>
    private static void EnsureOverlayTexture()
    {
        if (sharedOverlayTex != null) return;

        const int size = 1024;
        const float half = size * 0.5f;

        const float lensRadius = size * 0.432f;     // matches _LensRadius in shader
        const float vignetteStart = lensRadius * 0.78f;
        const float innerLipEnd = size * 0.448f;
        const float outerBezelEnd = size * 0.494f;
        const float aa = 2.5f;

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        var pixels = new Color[size * size];

        Color clearCol = new Color(0f, 0f, 0f, 0f);
        Color bezelCore = new Color(0.04f, 0.04f, 0.045f, 1f);
        Color bezelDarkSteel = new Color(0.14f, 0.14f, 0.15f, 1f);
        Color bezelSpecHighlight = new Color(0.46f, 0.47f, 0.49f, 1f); // cool gunmetal steel sheen matching M107

        for (int py = 0; py < size; py++)
        {
            float dy = (py + 0.5f) - half;
            float ady = Mathf.Abs(dy);

            for (int px = 0; px < size; px++)
            {
                float dx = (px + 0.5f) - half;
                float adx = Mathf.Abs(dx);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                // 1. Completely clear outside the scope bezel (peripheral world + 3D rifle show through!)
                if (dist >= outerBezelEnd + aa)
                {
                    pixels[py * size + px] = clearCol;
                    continue;
                }

                // 2. Thick 3D glossy scope bezel ring (Warzone style)
                if (dist >= lensRadius)
                {
                    float ringT = Mathf.InverseLerp(lensRadius, outerBezelEnd, dist);
                    float angle = Mathf.Atan2(dy, dx);

                    // Cylindrical tube profile shading (curved glossy rim)
                    float curve = Mathf.Sin(ringT * Mathf.PI);

                    // Dual specular highlights at top-left & top-right (just like Warzone reference)
                    float spec1 = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle - 2.35f)), 6f);
                    float spec2 = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle - 0.75f)), 6f);
                    float specBottom = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle + 1.57f)), 8f) * 0.35f;
                    float spec = Mathf.Clamp01((spec1 + spec2 + specBottom) * curve);

                    Color ringCol;
                    if (dist < innerLipEnd)
                    {
                        // Deep dark inner lens lip
                        ringCol = Color.Lerp(bezelCore, bezelDarkSteel, ringT * 0.6f);
                    }
                    else
                    {
                        ringCol = Color.Lerp(bezelCore, bezelDarkSteel, curve * 0.75f);
                        ringCol = Color.Lerp(ringCol, bezelSpecHighlight, spec * 0.75f);
                    }
                    ringCol.a = 1f;

                    // Soft drop-shadow anti-alias on the outer edge of the bezel
                    if (dist > outerBezelEnd - aa)
                    {
                        float outT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(outerBezelEnd - aa, outerBezelEnd + aa, dist));
                        ringCol.a = 1f - outT;
                    }

                    pixels[py * size + px] = ringCol;
                    continue;
                }

                // 3. Inside glass lens: soft optical edge shadow + razor-thin Warzone Intervention crosshair
                float alpha = 0f;
                if (dist > vignetteStart)
                {
                    float vigT = Mathf.InverseLerp(vignetteStart, lensRadius, dist);
                    alpha = vigT * vigT * 0.58f;
                }
                if (dist > lensRadius - 3.5f)
                {
                    float edgeT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lensRadius - 3.5f, lensRadius, dist));
                    alpha = Mathf.Max(alpha, edgeT);
                }

                Color col = new Color(0.02f, 0.02f, 0.02f, alpha);

                // Razor-thin center crosshair lines (Warzone Intervention style: ultra-clean!)
                bool isThinLine = (adx < 0.85f || ady < 0.85f);

                // Subtle thicker outer stadia bars starting 60% out toward the rim
                float stadiaStart = lensRadius * 0.60f;
                bool isOuterStadia = (ady < 2.2f && adx > stadiaStart) || (adx < 2.2f && ady > stadiaStart);

                // Tiny precision bullet-drop ticks on the lower vertical axis only (clean & tactical)
                bool isDropTick = false;
                if (dy < 0f && adx < 5.5f)
                {
                    float spacing = lensRadius * 0.14f;
                    for (int k = 1; k <= 3; k++)
                    {
                        if (Mathf.Abs((-dy) - k * spacing) < 0.9f)
                        {
                            isDropTick = true;
                            break;
                        }
                    }
                }

                if (isThinLine || isOuterStadia || isDropTick)
                {
                    float lineA = isOuterStadia ? 0.95f : 0.88f;
                    col = new Color(0.02f, 0.02f, 0.02f, Mathf.Max(col.a, lineA));
                }

                pixels[py * size + px] = col;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        sharedOverlayTex = tex;
    }
}
