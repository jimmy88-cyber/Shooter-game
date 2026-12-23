using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DominationFPS
{
    /// <summary>
    /// Unscaled-time entrance animation for the Match Over card (runs smoothly while Time.timeScale == 0).
    /// </summary>
    public class MatchOverPanelJuice : MonoBehaviour
    {
        public CanvasGroup canvasGroup;
        public RectTransform cardRect;
        float elapsed;

        void OnEnable()
        {
            elapsed = 0f;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (cardRect != null) cardRect.localScale = Vector3.one * 0.90f;
        }

        void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / 0.28f);
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);
            if (canvasGroup != null) canvasGroup.alpha = easeOut;
            if (cardRect != null) cardRect.localScale = Vector3.one * Mathf.Lerp(0.90f, 1.0f, easeOut);
        }
    }

    /// <summary>
    /// Unscaled-time hover/press/pulse juice for the Match Over button (animates smoothly even when Time.timeScale == 0).
    /// </summary>
    public class MatchOverButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Image fillImage;
        public Image borderImage;
        public Color normalColor = new Color(0.11f, 0.44f, 0.86f, 1f);
        public Color hoverColor  = new Color(0.20f, 0.62f, 1.00f, 1f);
        public Color pressColor  = new Color(0.08f, 0.32f, 0.68f, 1f);
        public Color borderNormalColor = new Color(0.40f, 0.78f, 1f, 1f);
        public Color borderHoverColor  = new Color(0.75f, 0.95f, 1f, 1f);

        bool hovered;
        bool pressed;
        float currentScale = 1f;

        void OnEnable()
        {
            hovered = false;
            pressed = false;
            currentScale = 1f;
            transform.localScale = Vector3.one;
        }

        public void OnPointerEnter(PointerEventData e) => hovered = true;
        public void OnPointerExit(PointerEventData e)  { hovered = false; pressed = false; }
        public void OnPointerDown(PointerEventData e)  => pressed = true;
        public void OnPointerUp(PointerEventData e)    => pressed = false;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.8f);

            float targetScale = pressed ? 0.96f : (hovered ? 1.06f : (1.0f + pulse * 0.015f));
            currentScale = Mathf.Lerp(currentScale, targetScale, 1f - Mathf.Exp(-14f * dt));
            transform.localScale = Vector3.one * currentScale;

            if (fillImage != null)
            {
                Color targetCol = pressed ? pressColor : (hovered ? hoverColor : normalColor);
                fillImage.color = Color.Lerp(fillImage.color, targetCol, 1f - Mathf.Exp(-14f * dt));
            }

            if (borderImage != null)
            {
                float a = hovered ? 1f : Mathf.Lerp(0.55f, 0.95f, pulse);
                Color bc = hovered ? borderHoverColor : borderNormalColor;
                borderImage.color = new Color(bc.r, bc.g, bc.b, a);
            }
        }
    }
    /// <summary>
    /// Counter-Strike style Domination HUD + Tactical Spawn Point Selector + Match End Screen.
    /// Built dynamically with uGUI so it works cleanly at any resolution with zero missing assets.
    /// </summary>
    public class DominationHUD : MonoBehaviour
    {
        public static DominationHUD Instance { get; private set; }

        // Top Scoreboard
        GameObject topScoreboardRoot;
        Text ctScoreText;
        Text tScoreText;
        Text goalText;
        readonly List<ZoneBadgeUI> zoneBadges = new List<ZoneBadgeUI>();

        // Player Zone Capture Bar
        GameObject captureBarRoot;
        Text captureBarLabel;
        RectTransform captureBarFill;
        Image captureBarFillImg;

        // Kill Feed
        GameObject killFeedRoot;
        Text killFeedText;

        // Player Health, Money & Damage Flash
        GameObject healthPanelRoot;
        RectTransform hpFill;
        Text hpText;
        Text playerMoneyText;
        Text playerTeamTagText;
        Image damageFlash;
        bool weaponAmmoHudLifted;

        // Hitmarker (drawn in OnGUI at GUI.depth = 0 so it renders cleanly ABOVE even the M107 PiP sniper scope!)
        float hitmarkerTimer;
        float hitmarkerDuration;
        bool hitmarkerIsKill;
        static Texture2D hitmarkerTex;

        // RGD-5 Proximity Danger Indicator HUD
        static Texture2D rgd5IconTex;
        static Texture2D dangerCircleTex;
        static Texture2D dangerArrowTex;
        static GUIStyle dangerDistStyle;

        // Death Banner
        GameObject deathBannerRoot;
        Text deathBannerText;
        float deathBannerHideTime;

        // Spawn Selector Overlay
        GameObject spawnSelectorRoot;
        readonly List<SpawnButtonUI> spawnButtons = new List<SpawnButtonUI>();
        bool spawnSelectorOpen;

        // Team Selection Overlay (shown at the start of every map)
        GameObject teamSelectRoot;
        Text teamSelectMapLabel;

        // Death / Respawn Weapon Shop Overlay
        GameObject deathShopRoot;
        Text deathShopKillerText;
        Text deathShopBalanceText;
        Text deathShopLoadoutText;
        Button deathShopDeployBtn;
        Image deathShopDeployBg;
        Text deathShopDeployLabel;
        Button deathShopAdBtn;
        GameObject adPopupRoot;
        Text adPopupCountdownText;
        RectTransform adPopupProgressFill;
        bool adWatching;
        float adRemainingTime;
        const float AdDurationSeconds = 3.0f;
        readonly List<ShopCardUI> shopCards = new List<ShopCardUI>();

        class ShopCardUI
        {
            public int catalogIndex;
            public Button buyButton;
            public Image buyBg;
            public Image borderImg;
            public Text buyLabel;
            public Text subInfoLabel;
        }

        // Pause / Controls / Main Menu / Settings Overlays (opened with Key P)
        GameObject pauseMenuRoot;
        GameObject controlsRoot;
        GameObject mainMenuRoot;
        GameObject settingsRoot;
        bool settingsOpenedFromPause;
        Slider settingKillsSlider;
        Text settingKillsValue;
        Slider settingVolSlider;
        Text settingVolValue;
        Slider settingSensSlider;
        Text settingSensValue;
        Slider settingFovSlider;
        Text settingFovValue;

        // Match Over Overlay
        GameObject matchOverRoot;
        readonly List<Image> matchOverBorderEdges = new List<Image>();
        Image matchOverTopAccent;
        Image matchOverBadgeBg;
        Text matchOverBadgeText;
        Text matchOverTitle;
        Text matchOverSubtitle;
        Text matchOverCtScore;
        Text matchOverTScore;
        Text matchOverKillsVal;
        Text matchOverDeathsVal;
        Text matchOverKdVal;
        Text matchOverButtonLabel;

        PlayerCombatant player;

        class ZoneBadgeUI
        {
            public DominationPoint point;
            public Image bg;
            public Image progressFill;
            public Text label;
        }

        class SpawnButtonUI
        {
            public DominationPoint point;
            public Button button;
            public Image bg;
            public Text title;
            public Text status;
            public int hotkeyIndex;
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            player = FindAnyObjectByType<PlayerCombatant>();
            BuildHUD();

            if (DominationGameManager.Instance != null)
            {
                DominationGameManager.Instance.OnScoreChanged += RefreshScores;
                DominationGameManager.Instance.OnEconomyChanged += RefreshMoneyAndShop;
                DominationGameManager.Instance.OnKillFeedAdded += _ => RefreshKillFeed();
                DominationGameManager.Instance.OnPointChanged += (_, __, ___) => RefreshSpawnButtons();
            }

            RefreshScores();
            RefreshKillFeed();
            RefreshPlayerTeamTag();
            RefreshMoneyAndShop();

            if (DominationGameManager.Instance != null && !DominationGameManager.Instance.TeamSelected && !DominationGameManager.Instance.MatchOver)
                ShowTeamSelector();
        }

        void Update()
        {
            UpdateHealthAndFlash();
            UpdateHitmarker();
            UpdateDeathBanner();

            if (teamSelectRoot != null && teamSelectRoot.activeSelf)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                        DominationGameManager.Instance?.SelectPlayerTeam(Team.CounterTerrorist);
                    else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
                        DominationGameManager.Instance?.SelectPlayerTeam(Team.Terrorist);
                }
                return;
            }

            if (matchOverRoot != null && matchOverRoot.activeSelf)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                var kb = Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                {
                    DominationGameManager.Instance?.LoadNextMap();
                }
                return;
            }

            // Key P toggles Pause Menu during active gameplay
            var keyb = Keyboard.current;
            var gm = DominationGameManager.Instance;
            if (keyb != null && keyb.pKey.wasPressedThisFrame && gm != null && gm.TeamSelected && !gm.MatchOver)
            {
                if (!gm.IsPaused)
                    OpenPauseMenu();
                else if (controlsRoot != null && controlsRoot.activeSelf)
                    OpenPauseMenu();
                else if (settingsRoot != null && settingsRoot.activeSelf)
                {
                    if (settingsOpenedFromPause) OpenPauseMenu();
                    else OpenMainMenu();
                }
                else
                    ResumeFromPause();
                return;
            }

            if (gm != null && gm.IsPaused)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            if (deathShopRoot != null && deathShopRoot.activeSelf)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                UpdateAdWatchTimer();
                UpdateDeathShopCountdown();
                var kbShop = Keyboard.current;
                if (!adWatching && kbShop != null && kbShop.spaceKey.wasPressedThisFrame && gm != null && Time.time >= gm.PlayerRespawnReadyTime)
                    gm.ConfirmPlayerDeployFromShop();
            }
        }

        void UpdateHealthAndFlash()
        {
            if (player == null) player = FindAnyObjectByType<PlayerCombatant>();
            if (player == null) return;

            if (hpFill != null)
                hpFill.anchorMax = new Vector2(Mathf.Clamp01(player.Health / player.maxHealth), 1f);
            if (hpText != null)
                hpText.text = $"HP  {Mathf.CeilToInt(player.Health)}";

            if (damageFlash != null)
            {
                Color c = damageFlash.color;
                c.a = player.IsAlive ? player.DamageFlashAlpha * 0.5f : 0f;
                damageFlash.color = c;
            }
        }

        void UpdateZoneBadgesAndCaptureBar()
        {
            DominationPoint playerZone = null;

            for (int i = 0; i < zoneBadges.Count; i++)
            {
                var b = zoneBadges[i];
                if (b.point == null) continue;

                Color c = b.point.IsContested
                    ? Color.Lerp(TeamInfo.CtColor, TeamInfo.TerroristColor, 0.5f + 0.5f * Mathf.Sin(Time.time * 10f))
                    : TeamInfo.GetColor(b.point.Owner);

                b.bg.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.9f);
                b.label.color = Color.white;

                float absProg = Mathf.Abs(b.point.CaptureProgress);
                Color progColor = b.point.CaptureProgress >= 0f ? TeamInfo.CtColor : TeamInfo.TerroristColor;
                b.progressFill.color = progColor;
                b.progressFill.rectTransform.anchorMax = new Vector2(absProg, 1f);

                if (b.point.PlayerInside && !b.point.isHomeBase)
                    playerZone = b.point;
            }

            if (captureBarRoot != null)
            {
                bool show = playerZone != null && player != null && player.IsAlive && !spawnSelectorOpen;
                captureBarRoot.SetActive(show);
                if (show)
                {
                    float absProg = Mathf.Abs(playerZone.CaptureProgress);
                    int pct = Mathf.RoundToInt(absProg * 100f);
                    if (playerZone.IsContested)
                    {
                        captureBarLabel.text = $"{playerZone.displayName}  —  CONTESTED!";
                        captureBarFillImg.color = new Color(1f, 0.72f, 0.15f, 1f);
                    }
                    else if (playerZone.Owner == Team.CounterTerrorist)
                    {
                        captureBarLabel.text = $"{playerZone.displayName}  —  SECURED (CT SPAWN ENABLED)";
                        captureBarFillImg.color = TeamInfo.CtColor;
                    }
                    else
                    {
                        captureBarLabel.text = $"CAPTURING {playerZone.displayName}...  {pct}%";
                        captureBarFillImg.color = playerZone.CaptureProgress >= 0f ? TeamInfo.CtColor : TeamInfo.TerroristColor;
                    }
                    captureBarFill.anchorMax = new Vector2(Mathf.Clamp01(absProg), 1f);
                }
            }

            if (spawnSelectorOpen)
                RefreshSpawnButtons();
        }

        void UpdateHitmarker()
        {
            if (hitmarkerTimer > 0f)
                hitmarkerTimer = Mathf.Max(0f, hitmarkerTimer - Time.deltaTime);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            // Hide all combat HUD icons (Hitmarker X & RGD-5 danger indicator) during menus/overlays
            if ((matchOverRoot != null && matchOverRoot.activeSelf) ||
                (teamSelectRoot != null && teamSelectRoot.activeSelf) ||
                IsAnyPauseMenuOpen())
                return;

            DrawRgd5DangerIndicators();

            if (hitmarkerTimer <= 0f)
                return;

            EnsureHitmarkerTexture();
            if (hitmarkerTex == null) return;

            // GUI.depth = 0 draws ABOVE WeaponScopeZoom (GUI.depth = 10) and all canvases
            GUI.depth = 0;

            float norm = Mathf.Clamp01(hitmarkerTimer / Mathf.Max(0.01f, hitmarkerDuration));
            // Fade out smoothly in the final 45% of duration
            float alpha = norm < 0.45f ? (norm / 0.45f) : 1f;
            // Punchy pop-in scale on impact
            float pop = Mathf.Lerp(1f, hitmarkerIsKill ? 1.32f : 1.18f, Mathf.Pow(norm, 3f));

            float baseSize = Mathf.Clamp(Screen.height * (hitmarkerIsKill ? 0.056f : 0.046f), 32f, 72f);
            float size = baseSize * pop;
            float x = (Screen.width - size) * 0.5f;
            float y = (Screen.height - size) * 0.5f;

            Color prevColor = GUI.color;
            Color tint = hitmarkerIsKill
                ? new Color(1f, 0.14f, 0.14f, alpha)   // Red X on kill
                : new Color(1f, 1f, 1f, alpha);         // White X on non-fatal hit

            GUI.color = tint;
            GUI.DrawTexture(new Rect(x, y, size, size), hitmarkerTex, ScaleMode.StretchToFill, true);
            GUI.color = prevColor;
        }

        void DrawRgd5DangerIndicators()
        {
            if (player == null || !player.IsAlive) return;
            var list = ThrownGrenade.ActiveFragGrenades;
            if (list == null || list.Count == 0) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            EnsureDangerIndicatorAssets();
            if (rgd5IconTex == null || dangerCircleTex == null) return;

            GUI.depth = 1;
            const float warnRadius = 11.5f;
            float sw = Screen.width;
            float sh = Screen.height;
            Vector2 screenCenter = new Vector2(sw * 0.5f, sh * 0.5f);
            float clampRadius = Mathf.Min(sw, sh) * 0.34f;
            float badgeSize = Mathf.Clamp(sh * 0.068f, 44f, 68f);

            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i];
                if (g == null) { list.RemoveAt(i); continue; }

                Vector3 gPos = g.transform.position;
                float dist = Vector3.Distance(cam.transform.position, gPos);
                if (dist > warnRadius) continue;

                float urgency = 1f - Mathf.Clamp01(dist / warnRadius);
                float pulseSpeed = Mathf.Lerp(5f, 14f, urgency);
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * pulseSpeed);
                bool lethal = dist <= g.fragRadius;

                Vector3 vp = cam.WorldToViewportPoint(gPos + Vector3.up * 0.18f);
                bool behind = vp.z < 0f;
                Vector2 screenPos = new Vector2(vp.x * sw, (1f - vp.y) * sh);
                bool onScreen = !behind && vp.x >= 0.06f && vp.x <= 0.94f && vp.y >= 0.08f && vp.y <= 0.92f;

                Vector2 drawPos;
                float arrowAngleDeg = 0f;
                if (onScreen)
                {
                    drawPos = screenPos;
                }
                else
                {
                    Vector2 dir = screenPos - screenCenter;
                    if (behind) dir = -dir;
                    if (dir.sqrMagnitude < 1f) dir = Vector2.down;
                    dir.Normalize();
                    drawPos = screenCenter + dir * clampRadius;
                    arrowAngleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + 90f;
                }

                Color prevCol = GUI.color;

                // Pulsing red/amber warning badge circle
                Color ringColor = lethal
                    ? new Color(0.95f, 0.10f, 0.08f, Mathf.Lerp(0.70f, 0.96f, pulse))
                    : new Color(1.00f, 0.55f, 0.08f, Mathf.Lerp(0.55f, 0.85f, pulse));
                GUI.color = ringColor;
                GUI.DrawTexture(new Rect(drawPos.x - badgeSize * 0.5f, drawPos.y - badgeSize * 0.5f, badgeSize, badgeSize), dangerCircleTex);

                // Crisp RGD-5 icon centered inside the warning badge
                float iconSz = badgeSize * 0.68f;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(drawPos.x - iconSz * 0.5f, drawPos.y - iconSz * 0.5f, iconSz, iconSz), rgd5IconTex);

                // Directional arrow when grenade is off-screen / behind player
                if (!onScreen && dangerArrowTex != null)
                {
                    Matrix4x4 prevMat = GUI.matrix;
                    Vector2 arrowPos = drawPos + (drawPos - screenCenter).normalized * (badgeSize * 0.62f);
                    GUIUtility.RotateAroundPivot(arrowAngleDeg, arrowPos);
                    float aSz = badgeSize * 0.36f;
                    GUI.color = ringColor;
                    GUI.DrawTexture(new Rect(arrowPos.x - aSz * 0.5f, arrowPos.y - aSz * 0.5f, aSz, aSz), dangerArrowTex);
                    GUI.matrix = prevMat;
                }

                // Distance readout directly beneath the icon
                GUI.color = Color.white;
                dangerDistStyle.normal.textColor = lethal ? new Color(1f, 0.85f, 0.85f) : Color.white;
                GUI.Label(new Rect(drawPos.x - 36f, drawPos.y + badgeSize * 0.48f, 72f, 20f), $"{dist:F1}m", dangerDistStyle);

                GUI.color = prevCol;
            }
        }

        static void EnsureDangerIndicatorAssets()
        {
            if (rgd5IconTex == null)
                rgd5IconTex = Resources.Load<Texture2D>("T_UI_GRENADE_RGD5");

            if (dangerDistStyle == null)
            {
                dangerDistStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = 13,
                    fontStyle = FontStyle.Bold
                };
            }

            if (dangerCircleTex == null)
            {
                const int sz = 128;
                const float half = sz * 0.5f;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                var px = new Color[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float dy = (y + 0.5f) - half;
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x + 0.5f) - half;
                        float r = Mathf.Sqrt(dx * dx + dy * dy) / half;
                        if (r > 1f) { px[y * sz + x] = Color.clear; continue; }
                        // Dark translucent center + crisp glowing outer danger border
                        float outerEdge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.0f, r));
                        float ring = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 0.86f, r)) * outerEdge;
                        float fill = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 0.82f, r))) * 0.42f;
                        float lum = Mathf.Lerp(0.18f, 1f, ring);
                        px[y * sz + x] = new Color(lum, lum, lum, Mathf.Max(fill, ring));
                    }
                }
                tex.SetPixels(px);
                tex.Apply(false, true);
                dangerCircleTex = tex;
            }

            if (dangerArrowTex == null)
            {
                const int sz = 64;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                var px = new Color[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float yn = (float)y / (sz - 1); // 0 = bottom, 1 = top tip
                    for (int x = 0; x < sz; x++)
                    {
                        float xn = Mathf.Abs((x - sz * 0.5f) / (sz * 0.5f));
                        // Upward pointing triangle
                        float maxW = (1f - yn) * 0.85f;
                        bool inside = yn >= 0.12f && xn <= maxW;
                        px[y * sz + x] = inside ? Color.white : Color.clear;
                    }
                }
                tex.SetPixels(px);
                tex.Apply(false, true);
                dangerArrowTex = tex;
            }
        }

        static void EnsureHitmarkerTexture()
        {
            if (hitmarkerTex != null) return;

            const int size = 128;
            const float half = size * 0.5f;
            const float innerGap = 13f;   // open center gap around crosshair dot
            const float outerLen = 48f;   // arm reach
            const float halfThick = 3.2f; // crisp arm stroke half-width
            const float outlinePad = 2.0f;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color[size * size];
            const float invSqrt2 = 0.70710678f;

            for (int py = 0; py < size; py++)
            {
                float dy = (py + 0.5f) - half;
                for (int px = 0; px < size; px++)
                {
                    float dx = (px + 0.5f) - half;

                    // Distance to the two 45-degree diagonals
                    float dDiag1 = Mathf.Abs(dx - dy) * invSqrt2;
                    float dDiag2 = Mathf.Abs(dx + dy) * invSqrt2;
                    float perpDist = Mathf.Min(dDiag1, dDiag2);

                    // Radial distance along the diagonal arm
                    float radial = Mathf.Sqrt(dx * dx + dy * dy);

                    // Check if pixel lies within any of the 4 diagonal ticks
                    float inRadial = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(innerGap - 1.2f, innerGap + 1.2f, radial))
                                   * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(outerLen - 1.2f, outerLen + 1.2f, radial)));

                    float coreMask = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfThick - 1.0f, halfThick + 0.8f, perpDist))) * inRadial;

                    float outRadial = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(innerGap - outlinePad - 1.0f, innerGap - outlinePad + 1.0f, radial))
                                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(outerLen + outlinePad - 1.0f, outerLen + outlinePad + 1.0f, radial)));

                    float outlineMask = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfThick + outlinePad - 1.0f, halfThick + outlinePad + 0.8f, perpDist))) * outRadial;

                    if (coreMask > 0.01f || outlineMask > 0.01f)
                    {
                        // White core (tinted Red or White via GUI.color) over dark outline shadow for visibility
                        float shade = coreMask;
                        float outA = Mathf.Max(coreMask, outlineMask * 0.72f);
                        pixels[py * size + px] = new Color(shade, shade, shade, outA);
                    }
                    else
                    {
                        pixels[py * size + px] = Color.clear;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            hitmarkerTex = tex;
        }

        void UpdateDeathBanner()
        {
            if (deathBannerRoot != null && deathBannerRoot.activeSelf && Time.time >= deathBannerHideTime)
                deathBannerRoot.SetActive(false);
        }

        void UpdateSpawnHotkeys()
        {
            if (!spawnSelectorOpen) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            for (int i = 0; i < spawnButtons.Count; i++)
            {
                var sb = spawnButtons[i];
                if (sb.point == null || !sb.button.interactable) continue;

                bool pressed =
                    (i == 0 && kb.digit1Key.wasPressedThisFrame) ||
                    (i == 1 && kb.digit2Key.wasPressedThisFrame) ||
                    (i == 2 && kb.digit3Key.wasPressedThisFrame) ||
                    (i == 3 && kb.digit4Key.wasPressedThisFrame);

                if (pressed)
                {
                    DominationGameManager.Instance.DeployPlayerAt(sb.point);
                    break;
                }
            }
        }

        public void ShowHitmarker(bool isHeadshot, bool isKill)
        {
            hitmarkerIsKill = isKill;
            hitmarkerDuration = isKill ? 0.34f : 0.18f;
            hitmarkerTimer = hitmarkerDuration;
        }

        public void ShowDeathBanner(string killerName, string weaponName, float duration)
        {
            if (deathBannerRoot == null) return;
            deathBannerText.text = $"ELIMINATED BY  <color=#FF4D47>{killerName}</color>  [{weaponName}]\n<size=28>Respawning at base...</size>";
            deathBannerRoot.SetActive(true);
            deathBannerHideTime = Time.time + duration;
        }

        public void OpenSpawnSelector()
        {
            if (spawnSelectorRoot == null) return;
            if (deathBannerRoot != null) deathBannerRoot.SetActive(false);
            spawnSelectorOpen = true;
            spawnSelectorRoot.SetActive(true);
            RefreshSpawnButtons();
        }

        public void CloseSpawnSelector()
        {
            spawnSelectorOpen = false;
            if (spawnSelectorRoot != null) spawnSelectorRoot.SetActive(false);
        }

        void SetGameplayHudVisible(bool visible)
        {
            if (topScoreboardRoot != null) topScoreboardRoot.SetActive(visible);
            if (killFeedRoot != null) killFeedRoot.SetActive(visible);
            if (healthPanelRoot != null) healthPanelRoot.SetActive(visible);
            if (damageFlash != null && !visible) damageFlash.color = new Color(0.85f, 0.05f, 0.05f, 0f);

            // Also hide/restore Infima Games weapon/ammo/crosshair canvas & lift Weapon & Ammo above HealthPanel
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c != null && c.name.StartsWith("P_LPSP_UI_Canvas"))
                {
                    c.enabled = visible;
                    if (!weaponAmmoHudLifted)
                    {
                        var wa = c.transform.Find("Weapon & Ammo") as RectTransform;
                        if (wa != null)
                        {
                            wa.anchoredPosition += new Vector2(0f, 76f);
                            weaponAmmoHudLifted = true;
                        }
                    }
                }
            }
        }

        public void ShowTeamSelector()
        {
            if (teamSelectRoot == null) return;
            SetGameplayHudVisible(false);
            if (teamSelectMapLabel != null && DominationGameManager.Instance != null)
                teamSelectMapLabel.text = $"MAP:  {DominationGameManager.Instance.GetCurrentMapDisplayName()}   •   5v5 TEAM DEATHMATCH";
            teamSelectRoot.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void CloseTeamSelector()
        {
            if (teamSelectRoot != null)
                teamSelectRoot.SetActive(false);
            SetGameplayHudVisible(true);
        }

        public void RefreshPlayerTeamTag()
        {
            if (playerTeamTagText == null) return;
            Team t = DominationGameManager.Instance != null ? DominationGameManager.Instance.PlayerTeam : Team.CounterTerrorist;
            bool isT = t == Team.Terrorist;
            playerTeamTagText.text = isT ? "TERRORIST (T)" : "SWAT (CT)";
            playerTeamTagText.color = isT ? TeamInfo.TerroristColor : TeamInfo.CtColor;
        }

        public bool IsAnyPauseMenuOpen()
        {
            return (pauseMenuRoot != null && pauseMenuRoot.activeSelf) ||
                   (controlsRoot != null && controlsRoot.activeSelf) ||
                   (mainMenuRoot != null && mainMenuRoot.activeSelf) ||
                   (settingsRoot != null && settingsRoot.activeSelf);
        }

        void HideAllPauseMenus()
        {
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(false);
            if (controlsRoot != null) controlsRoot.SetActive(false);
            if (mainMenuRoot != null) mainMenuRoot.SetActive(false);
            if (settingsRoot != null) settingsRoot.SetActive(false);
        }

        public void OpenPauseMenu()
        {
            HideAllPauseMenus();
            SetGameplayHudVisible(false);
            DominationGameManager.Instance?.SetPaused(true);
            if (pauseMenuRoot != null)
            {
                pauseMenuRoot.transform.SetAsLastSibling();
                pauseMenuRoot.SetActive(true);
            }
        }

        public void OpenControlsMenu()
        {
            HideAllPauseMenus();
            SetGameplayHudVisible(false);
            if (controlsRoot != null)
            {
                controlsRoot.transform.SetAsLastSibling();
                controlsRoot.SetActive(true);
            }
        }

        public void OpenMainMenu()
        {
            HideAllPauseMenus();
            SetGameplayHudVisible(false);
            if (mainMenuRoot != null)
            {
                mainMenuRoot.transform.SetAsLastSibling();
                mainMenuRoot.SetActive(true);
            }
        }

        public void OpenSettingsMenu(bool fromPause = false)
        {
            settingsOpenedFromPause = fromPause;
            HideAllPauseMenus();
            SetGameplayHudVisible(false);
            SyncSettingsSlidersFromPrefs();
            if (settingsRoot != null)
            {
                settingsRoot.transform.SetAsLastSibling();
                settingsRoot.SetActive(true);
            }
        }

        public void ResumeFromPause()
        {
            HideAllPauseMenus();
            bool shopOpen = deathShopRoot != null && deathShopRoot.activeSelf;
            SetGameplayHudVisible(!shopOpen);
            DominationGameManager.Instance?.SetPaused(false);
            if (shopOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        void SyncSettingsSlidersFromPrefs()
        {
            if (settingKillsSlider != null)
            {
                settingKillsSlider.SetValueWithoutNotify(GameSettings.TargetKills);
                if (settingKillsValue != null) settingKillsValue.text = $"{GameSettings.TargetKills} KILLS";
            }
            if (settingVolSlider != null)
            {
                settingVolSlider.SetValueWithoutNotify(GameSettings.MasterVolume);
                if (settingVolValue != null) settingVolValue.text = $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100f)}%";
            }
            if (settingSensSlider != null)
            {
                settingSensSlider.SetValueWithoutNotify(GameSettings.MouseSensitivity);
                if (settingSensValue != null) settingSensValue.text = $"{GameSettings.MouseSensitivity:0.00}x";
            }
            if (settingFovSlider != null)
            {
                settingFovSlider.SetValueWithoutNotify(GameSettings.FieldOfView);
                if (settingFovValue != null) settingFovValue.text = $"{Mathf.RoundToInt(GameSettings.FieldOfView)}°";
            }
        }

        public void OpenDeathShop(string killerName, string weaponName, float respawnDelay)
        {
            if (deathShopRoot == null) return;
            if (deathBannerRoot != null) deathBannerRoot.SetActive(false);

            if (deathShopKillerText != null)
                deathShopKillerText.text = $"ELIMINATED BY  <color=#FF4D47>{killerName}</color>  [{weaponName}]";

            RefreshMoneyAndShop();
            UpdateDeathShopCountdown();
            deathShopRoot.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void CloseDeathShop()
        {
            adWatching = false;
            if (adPopupRoot != null) adPopupRoot.SetActive(false);
            if (deathShopRoot != null)
                deathShopRoot.SetActive(false);
        }

        public void StartWatchAdForCash()
        {
            if (adWatching) return;

            // On live Y8.com WebGL builds, trigger the real Y8 Rewarded Ad SDK first!
            // If Y8 ad inventory is notReady / Draft / localhost (not deliberately dismissed), fall back to the 3s rewarded ad popup.
            if (Y8AdsManager.Instance != null &&
                Y8AdsManager.Instance.TryShowLiveY8RewardedAd(
                    onRewarded: () => DominationGameManager.Instance?.GrantAdReward(),
                    onFailed: reason =>
                    {
                        if (!string.Equals(reason, "dismissed", System.StringComparison.OrdinalIgnoreCase))
                            BeginSimulatedAdPopup();
                    }))
            {
                return;
            }

            BeginSimulatedAdPopup();
        }

        void BeginSimulatedAdPopup()
        {
            adWatching = true;
            adRemainingTime = AdDurationSeconds;
            if (adPopupRoot != null)
            {
                adPopupRoot.transform.SetAsLastSibling();
                adPopupRoot.SetActive(true);
            }
            UpdateAdWatchTimer();
        }

        void UpdateAdWatchTimer()
        {
            if (!adWatching) return;
            adRemainingTime -= Time.unscaledDeltaTime;
            float prog = 1f - Mathf.Clamp01(adRemainingTime / AdDurationSeconds);
            if (adPopupProgressFill != null)
                adPopupProgressFill.anchorMax = new Vector2(prog, 1f);
            if (adPopupCountdownText != null)
                adPopupCountdownText.text = $"WATCHING REWARDED AD...  {Mathf.Max(0f, adRemainingTime):0.0}s";

            if (adRemainingTime <= 0f)
            {
                adWatching = false;
                if (adPopupRoot != null) adPopupRoot.SetActive(false);
                DominationGameManager.Instance?.GrantAdReward();
            }
        }

        void UpdateDeathShopCountdown()
        {
            var gm = DominationGameManager.Instance;
            if (gm == null || deathShopDeployBtn == null) return;

            float rem = gm.PlayerRespawnReadyTime - Time.time;
            if (rem > 0.05f)
            {
                deathShopDeployBtn.interactable = false;
                if (deathShopDeployBg != null) deathShopDeployBg.color = new Color(0.14f, 0.16f, 0.20f, 0.92f);
                if (deathShopDeployLabel != null) deathShopDeployLabel.text = $"RESPAWNING IN  {rem:0.0}s ...";
            }
            else
            {
                deathShopDeployBtn.interactable = true;
                if (deathShopDeployBg != null) deathShopDeployBg.color = new Color(0.10f, 0.48f, 0.88f, 1f);
                if (deathShopDeployLabel != null) deathShopDeployLabel.text = "DEPLOY TO BASE   [SPACE]";
            }
        }

        public void RefreshMoneyAndShop()
        {
            var gm = DominationGameManager.Instance;
            int money = gm != null ? gm.PlayerMoney : 0;
            int curPrimary = gm != null ? gm.PlayerPrimaryInventoryIndex : -1;

            if (playerMoneyText != null)
                playerMoneyText.text = $"${money}";

            if (deathShopBalanceText != null)
                deathShopBalanceText.text = $"BALANCE:  ${money}";

            if (deathShopLoadoutText != null)
            {
                string primaryName = "NONE (PISTOL ONLY)";
                for (int i = 0; i < DominationGameManager.ShopCatalog.Length; i++)
                {
                    if (DominationGameManager.ShopCatalog[i].inventoryIndex == curPrimary)
                    {
                        primaryName = DominationGameManager.ShopCatalog[i].displayName;
                        break;
                    }
                }
                deathShopLoadoutText.text = $"LOADOUT (MAX 2):   [1] PRIMARY: <color=#4DA3FF>{primaryName}</color>    •    [2] SECONDARY: <color=#4ADE80>M1911 PISTOL</color>";
            }

            for (int i = 0; i < shopCards.Count; i++)
            {
                var card = shopCards[i];
                var item = DominationGameManager.ShopCatalog[card.catalogIndex];

                if (item.kind == ShopItemKind.Grenade)
                {
                    int ownedCount = gm != null ? gm.GetPlayerGrenadeCount(item.inventoryIndex) : 0;
                    bool canBuy = money >= item.price && ownedCount < 9;
                    if (card.subInfoLabel != null)
                        card.subInfoLabel.text = $"{item.category}  (x{ownedCount})";

                    card.buyButton.interactable = canBuy;
                    card.buyBg.color = canBuy ? new Color(0.12f, 0.56f, 0.28f, 0.98f) : new Color(0.14f, 0.14f, 0.16f, 0.88f);
                    card.borderImg.color = canBuy ? new Color(0.30f, 0.88f, 0.48f, 0.92f) : new Color(0.35f, 0.36f, 0.40f, 0.55f);
                    card.buyLabel.text = ownedCount >= 9 ? "MAX (x9)" : (canBuy ? $"BUY  ${item.price}" : $"${item.price}");
                    card.buyLabel.color = canBuy ? Color.white : new Color(0.60f, 0.62f, 0.66f, 1f);
                    continue;
                }

                if (item.kind == ShopItemKind.PistolAmmo)
                {
                    int ammo = gm != null ? gm.GetPlayerWeaponTotalAmmo(item.inventoryIndex) : 0;
                    bool canAfford = money >= item.price;
                    if (card.subInfoLabel != null)
                        card.subInfoLabel.text = $"OWNED  •  AMMO: {ammo}";

                    card.buyButton.interactable = canAfford;
                    card.buyBg.color = canAfford ? new Color(0.12f, 0.48f, 0.84f, 0.98f) : new Color(0.14f, 0.14f, 0.16f, 0.88f);
                    card.borderImg.color = new Color(0.28f, 0.68f, 1f, 0.90f);
                    card.buyLabel.text = $"AMMO  ${item.price}";
                    card.buyLabel.color = canAfford ? Color.white : new Color(0.60f, 0.62f, 0.66f, 1f);
                    continue;
                }

                // Primary Weapon
                bool equipped = curPrimary == item.inventoryIndex;
                int cost = equipped ? item.ammoRefillPrice : item.price;
                bool affordable = money >= cost;

                if (equipped)
                {
                    int ammo = gm != null ? gm.GetPlayerWeaponTotalAmmo(item.inventoryIndex) : 0;
                    if (card.subInfoLabel != null)
                        card.subInfoLabel.text = $"EQUIPPED  •  AMMO: {ammo}";
                    card.buyButton.interactable = affordable;
                    card.buyBg.color = affordable ? new Color(0.12f, 0.48f, 0.84f, 0.98f) : new Color(0.10f, 0.24f, 0.42f, 0.88f);
                    card.borderImg.color = new Color(0.28f, 0.68f, 1f, 0.95f);
                    card.buyLabel.text = $"AMMO  ${cost}";
                    card.buyLabel.color = affordable ? Color.white : new Color(0.68f, 0.78f, 0.90f, 1f);
                }
                else
                {
                    if (card.subInfoLabel != null)
                        card.subInfoLabel.text = item.category;
                    card.buyButton.interactable = affordable;
                    card.buyBg.color = affordable ? new Color(0.12f, 0.56f, 0.28f, 0.98f) : new Color(0.14f, 0.14f, 0.16f, 0.88f);
                    card.borderImg.color = affordable ? new Color(0.30f, 0.88f, 0.48f, 0.92f) : new Color(0.35f, 0.36f, 0.40f, 0.55f);
                    card.buyLabel.text = affordable ? $"BUY  ${cost}" : $"${cost}";
                    card.buyLabel.color = affordable ? Color.white : new Color(0.60f, 0.62f, 0.66f, 1f);
                }
            }
        }

        public void ShowMatchOver(Team winner)
        {
            CloseDeathShop();
            HideAllPauseMenus();
            CloseTeamSelector();
            CloseSpawnSelector();
            SetGameplayHudVisible(false);
            hitmarkerTimer = 0f;
            if (deathBannerRoot != null) deathBannerRoot.SetActive(false);
            if (matchOverRoot == null) return;

            var gm = DominationGameManager.Instance;
            bool ctWon = winner == Team.CounterTerrorist;
            bool playerWon = gm == null || winner == gm.PlayerTeam;
            Color accent = ctWon
                ? new Color(0.24f, 0.64f, 1.00f, 1f)
                : new Color(0.96f, 0.26f, 0.24f, 1f);

            Color borderCol = new Color(accent.r, accent.g, accent.b, 0.85f);
            for (int i = 0; i < matchOverBorderEdges.Count; i++)
                if (matchOverBorderEdges[i] != null) matchOverBorderEdges[i].color = borderCol;
            if (matchOverTopAccent != null)
                matchOverTopAccent.color = accent;
            if (matchOverBadgeBg != null)
            {
                Color badgeAccent = playerWon
                    ? new Color(0.14f, 0.44f, 0.80f, 0.96f)
                    : new Color(0.68f, 0.14f, 0.14f, 0.96f);
                matchOverBadgeBg.color = badgeAccent;
            }
            if (matchOverBadgeText != null)
            {
                matchOverBadgeText.text = playerWon ? "★  VICTORY  ★" : "✕  DEFEAT  ✕";
                matchOverBadgeText.color = playerWon ? new Color(0.85f, 0.97f, 1f, 1f) : new Color(1f, 0.85f, 0.84f, 1f);
            }

            if (matchOverTitle != null)
            {
                matchOverTitle.text = ctWon ? "COUNTER-TERRORISTS WIN!" : "TERRORISTS WIN!";
                matchOverTitle.color = accent;
            }
            if (matchOverSubtitle != null)
                matchOverSubtitle.text = $"MATCH COMPLETE   •   GOAL: {gm.targetKills} KILLS";

            if (matchOverCtScore != null) matchOverCtScore.text = gm.CtKills.ToString();
            if (matchOverTScore != null) matchOverTScore.text = gm.TKills.ToString();

            if (matchOverKillsVal != null) matchOverKillsVal.text = gm.PlayerKills.ToString();
            if (matchOverDeathsVal != null) matchOverDeathsVal.text = gm.PlayerDeaths.ToString();

            if (matchOverButtonLabel != null)
                matchOverButtonLabel.text = $"NEXT MAP:  {gm.GetNextMapDisplayName()}   [ENTER]";

            matchOverRoot.SetActive(true);
        }

        void RefreshScores()
        {
            var gm = DominationGameManager.Instance;
            if (gm == null) return;
            if (ctScoreText != null) ctScoreText.text = $"CT  {gm.CtKills}";
            if (tScoreText != null) tScoreText.text = $"{gm.TKills}  T";
            if (goalText != null) goalText.text = $"FIRST TO {gm.targetKills} KILLS";
        }

        void RefreshKillFeed()
        {
            if (killFeedText == null || DominationGameManager.Instance == null) return;
            var feed = DominationGameManager.Instance.KillFeed;
            var lines = new List<string>();
            for (int i = Mathf.Max(0, feed.Count - 5); i < feed.Count; i++)
            {
                var e = feed[i];
                string kHex = TeamInfo.GetHexColor(e.KillerTeam);
                string vHex = TeamInfo.GetHexColor(e.VictimTeam);
                string hs = e.IsHeadshot ? " <color=#FFD166>[HS]</color>" : "";
                lines.Add($"<color={kHex}>{e.KillerName}</color>  [{e.WeaponName}]{hs}  ▶  <color={vHex}>{e.VictimName}</color>");
            }
            killFeedText.text = string.Join("\n", lines);
        }

        void RefreshSpawnButtons()
        {
            for (int i = 0; i < spawnButtons.Count; i++)
            {
                var sb = spawnButtons[i];
                if (sb.point == null) continue;

                bool canSpawn = sb.point.isHomeBase || sb.point.Owner == Team.CounterTerrorist;
                sb.button.interactable = canSpawn;

                if (canSpawn)
                {
                    sb.bg.color = new Color(0.11f, 0.34f, 0.65f, 0.95f);
                    sb.title.color = Color.white;
                    sb.status.text = sb.point.isHomeBase
                        ? $"[{sb.hotkeyIndex}]  HOME BASE  —  READY"
                        : $"[{sb.hotkeyIndex}]  CAPTURED BY CT  —  CLICK TO SPAWN";
                    sb.status.color = new Color(0.75f, 0.95f, 1f, 1f);
                }
                else
                {
                    sb.bg.color = new Color(0.16f, 0.16f, 0.19f, 0.78f);
                    sb.title.color = new Color(0.55f, 0.55f, 0.58f, 1f);
                    sb.status.text = sb.point.Owner == Team.Terrorist
                        ? "LOCKED  —  CONTROLLED BY ENEMY"
                        : "LOCKED  —  NEUTRAL (CAPTURE TO SPAWN)";
                    sb.status.color = sb.point.Owner == Team.Terrorist
                        ? new Color(0.95f, 0.4f, 0.4f, 1f)
                        : new Color(0.65f, 0.65f, 0.68f, 1f);
                }
            }
        }

        // ---------------- UI Builder ----------------
        void BuildHUD()
        {
            var old = GameObject.Find("DominationHUDCanvas");
            if (old != null) Destroy(old);

            var root = new GameObject("DominationHUDCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 1. Damage Flash (full screen)
            damageFlash = MakeImg("DamageFlash", root.transform, new Color(0.85f, 0.05f, 0.05f, 0f));
            Stretch(damageFlash.rectTransform);

            // 2. Top Scoreboard Panel (Team Deathmatch — no capture badges)
            var topPanel = MakeImg("TopScoreboard", root.transform, new Color(0.06f, 0.08f, 0.11f, 0.86f));
            topScoreboardRoot = topPanel.gameObject;
            var tpr = topPanel.rectTransform;
            tpr.anchorMin = tpr.anchorMax = tpr.pivot = new Vector2(0.5f, 1f);
            tpr.anchoredPosition = new Vector2(0f, -14f);
            tpr.sizeDelta = new Vector2(560f, 68f);

            ctScoreText = MakeText("CTScore", topPanel.transform, "CT  0", 36, TextAnchor.MiddleLeft);
            ctScoreText.color = TeamInfo.CtColor;
            ctScoreText.fontStyle = FontStyle.Bold;
            SetRect(ctScoreText.rectTransform, new Vector2(0f, 0f), new Vector2(0.35f, 1f), new Vector2(22f, 0f), Vector2.zero);

            tScoreText = MakeText("TScore", topPanel.transform, "0  T", 36, TextAnchor.MiddleRight);
            tScoreText.color = TeamInfo.TerroristColor;
            tScoreText.fontStyle = FontStyle.Bold;
            SetRect(tScoreText.rectTransform, new Vector2(0.65f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-22f, 0f));

            goalText = MakeText("GoalText", topPanel.transform, "FIRST TO 30 KILLS", 16, TextAnchor.MiddleCenter);
            goalText.color = new Color(0.75f, 0.78f, 0.84f, 1f);
            SetRect(goalText.rectTransform, new Vector2(0.3f, 0f), new Vector2(0.7f, 1f), Vector2.zero, Vector2.zero);

            zoneBadges.Clear();
            captureBarRoot = null;

            // 4. Kill Feed (top right)
            killFeedText = MakeText("KillFeed", root.transform, "", 20, TextAnchor.UpperRight);
            killFeedRoot = killFeedText.gameObject;
            killFeedText.supportRichText = true;
            var kfr = killFeedText.rectTransform;
            kfr.anchorMin = kfr.anchorMax = kfr.pivot = new Vector2(1f, 1f);
            kfr.anchoredPosition = new Vector2(-24f, -20f);
            kfr.sizeDelta = new Vector2(540f, 220f);

            // 5. Player Health Bar (bottom left)
            var hpPanel = MakeImg("HealthPanel", root.transform, new Color(0.06f, 0.08f, 0.11f, 0.85f));
            healthPanelRoot = hpPanel.gameObject;
            var hpr = hpPanel.rectTransform;
            hpr.anchorMin = hpr.anchorMax = hpr.pivot = new Vector2(0f, 0f);
            hpr.anchoredPosition = new Vector2(26f, 26f);
            hpr.sizeDelta = new Vector2(360f, 58f);

            playerTeamTagText = MakeText("TeamTag", hpPanel.transform, "SWAT (CT)", 15, TextAnchor.MiddleLeft);
            playerTeamTagText.color = TeamInfo.CtColor;
            playerTeamTagText.fontStyle = FontStyle.Bold;
            SetRect(playerTeamTagText.rectTransform, new Vector2(0.04f, 0.56f), new Vector2(0.42f, 0.96f), Vector2.zero, Vector2.zero);

            playerMoneyText = MakeText("MoneyText", hpPanel.transform, "$0", 20, TextAnchor.MiddleCenter);
            playerMoneyText.color = new Color(0.30f, 0.90f, 0.48f, 1f);
            playerMoneyText.fontStyle = FontStyle.Bold;
            SetRect(playerMoneyText.rectTransform, new Vector2(0.40f, 0.52f), new Vector2(0.68f, 0.98f), Vector2.zero, Vector2.zero);

            hpText = MakeText("HpText", hpPanel.transform, "HP  100", 22, TextAnchor.MiddleRight);
            hpText.fontStyle = FontStyle.Bold;
            SetRect(hpText.rectTransform, new Vector2(0.66f, 0.52f), new Vector2(0.96f, 0.98f), Vector2.zero, Vector2.zero);

            var hpTrack = MakeImg("HpTrack", hpPanel.transform, new Color(0.2f, 0.04f, 0.04f, 1f));
            SetRect(hpTrack.rectTransform, new Vector2(0.04f, 0.14f), new Vector2(0.96f, 0.44f), Vector2.zero, Vector2.zero);
            var hpFillImg = MakeImg("HpFill", hpTrack.transform, new Color(0.18f, 0.78f, 0.36f, 1f));
            hpFill = hpFillImg.rectTransform;
            Stretch(hpFill);

            // 6. Center Hitmarker (rendered procedurally in OnGUI above all cameras & sniper scope)

            // 7. Death Banner (sleek bottom bar so ragdoll & killer cam stay 100% visible!)
            var db = MakeImg("DeathBanner", root.transform, new Color(0.04f, 0.05f, 0.08f, 0.72f));
            SetRect(db.rectTransform, new Vector2(0.18f, 0.06f), new Vector2(0.82f, 0.21f), Vector2.zero, Vector2.zero);
            deathBannerRoot = db.gameObject;
            deathBannerText = MakeText("DeathText", db.transform, "ELIMINATED", 34, TextAnchor.MiddleCenter);
            deathBannerText.supportRichText = true;
            deathBannerText.fontStyle = FontStyle.Bold;
            Stretch(deathBannerText.rectTransform);
            deathBannerRoot.SetActive(false);

            // 8. Match Over Overlay (no spawn selector in Team Deathmatch)
            BuildMatchOver(root.transform);

            // 9. Team Selection Overlay (shown at match start in every map)
            BuildTeamSelector(root.transform);

            // 10. Pause Menu, Game Controls, Main Menu & Settings (opened with Key P)
            BuildPauseAndMainMenus(root.transform);

            // 11. Death / Respawn Weapon Shop Overlay ($50/kill, max 2 weapons: 1 Primary + M1911 Pistol)
            BuildDeathWeaponShop(root.transform);
        }

        void BuildDeathWeaponShop(Transform canvasRoot)
        {
            Color goldAccent = new Color(1.00f, 0.78f, 0.26f, 1f);
            Color greenCash  = new Color(0.30f, 0.92f, 0.50f, 1f);

            var card = MakeGlassOverlayCard(canvasRoot, "DeathShopOverlay", new Vector2(1140f, 650f), goldAccent, out deathShopRoot, out _);

            // Top bar: Killer banner on left, WATCH AD +$100 button & Cash balance on right
            var headerBg = MakeImg("ShopHeader", card, new Color(1f, 1f, 1f, 0.05f));
            SetRect(headerBg.rectTransform, new Vector2(0f, 0.86f), new Vector2(1f, 0.995f), Vector2.zero, Vector2.zero);

            deathShopKillerText = MakeText("KillerText", headerBg.transform, "ELIMINATED", 22, TextAnchor.MiddleLeft);
            deathShopKillerText.supportRichText = true;
            deathShopKillerText.fontStyle = FontStyle.Bold;
            SetRect(deathShopKillerText.rectTransform, new Vector2(0.025f, 0.10f), new Vector2(0.50f, 0.90f), Vector2.zero, Vector2.zero);

            // Watch Ad +$100 button right next to BALANCE
            var adBtnBorder = MakeImg("WatchAdBorder", headerBg.transform, goldAccent);
            var adr = adBtnBorder.rectTransform;
            adr.anchorMin = adr.anchorMax = new Vector2(0.635f, 0.5f);
            adr.sizeDelta = new Vector2(214f, 46f);

            var adBtnBg = MakeImg("WatchAdBtn", adBtnBorder.transform, new Color(0.86f, 0.56f, 0.06f, 1f));
            adBtnBg.raycastTarget = true;
            SetRect(adBtnBg.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

            deathShopAdBtn = adBtnBg.gameObject.AddComponent<Button>();
            deathShopAdBtn.targetGraphic = adBtnBg;
            deathShopAdBtn.onClick.AddListener(StartWatchAdForCash);

            var adBtnLbl = MakeText("WatchAdLabel", adBtnBg.transform, "▶  ADS  +$100", 18, TextAnchor.MiddleCenter);
            adBtnLbl.fontStyle = FontStyle.Bold;
            adBtnLbl.color = Color.white;
            Stretch(adBtnLbl.rectTransform);
            var adSh = adBtnLbl.gameObject.AddComponent<Shadow>();
            adSh.effectColor = new Color(0f, 0f, 0f, 0.65f);
            adSh.effectDistance = new Vector2(1f, -2f);

            deathShopBalanceText = MakeText("BalanceText", headerBg.transform, "BALANCE:  $0", 26, TextAnchor.MiddleRight);
            deathShopBalanceText.fontStyle = FontStyle.Bold;
            deathShopBalanceText.color = greenCash;
            SetRect(deathShopBalanceText.rectTransform, new Vector2(0.74f, 0.10f), new Vector2(0.975f, 0.90f), Vector2.zero, Vector2.zero);

            deathShopLoadoutText = null;
            shopCards.Clear();
            var items = DominationGameManager.ShopCatalog;

            void BuildCard(int i, Vector2 anchorPos, Vector2 size, Vector2 iconSize)
            {
                var item = items[i];
                int capturedIdx = i;

                var border = MakeImg($"ShopCardBorder_{i}", card, new Color(0.35f, 0.36f, 0.40f, 0.65f));
                var br = border.rectTransform;
                br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.5f);
                br.anchoredPosition = anchorPos;
                br.sizeDelta = size;

                var inner = MakeImg("Inner", border.transform, new Color(0.04f, 0.04f, 0.05f, 0.90f));
                SetRect(inner.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

                var iconBox = MakeImg("IconBg", inner.transform, new Color(1f, 1f, 1f, 0.04f));
                SetRect(iconBox.rectTransform, new Vector2(0.05f, 0.54f), new Vector2(0.95f, 0.94f), Vector2.zero, Vector2.zero);

                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                iconGo.transform.SetParent(iconBox.transform, false);
                var raw = iconGo.GetComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>(item.iconResource);
                raw.raycastTarget = false;
                var ir = raw.rectTransform;
                ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0.5f);
                ir.sizeDelta = iconSize;

                var wName = MakeText("Name", inner.transform, item.displayName, 19, TextAnchor.MiddleCenter);
                wName.fontStyle = FontStyle.Bold;
                wName.color = Color.white;
                SetRect(wName.rectTransform, new Vector2(0.04f, 0.38f), new Vector2(0.96f, 0.52f), Vector2.zero, Vector2.zero);

                var wCat = MakeText("Cat", inner.transform, item.category, 12, TextAnchor.MiddleCenter);
                wCat.color = new Color(0.70f, 0.76f, 0.84f, 1f);
                SetRect(wCat.rectTransform, new Vector2(0.04f, 0.27f), new Vector2(0.96f, 0.39f), Vector2.zero, Vector2.zero);

                var buyBg = MakeImg("BuyBtn", inner.transform, new Color(0.12f, 0.56f, 0.28f, 0.98f));
                buyBg.raycastTarget = true;
                SetRect(buyBg.rectTransform, new Vector2(0.08f, 0.06f), new Vector2(0.92f, 0.25f), Vector2.zero, Vector2.zero);

                var buyBtn = buyBg.gameObject.AddComponent<Button>();
                buyBtn.targetGraphic = buyBg;
                buyBtn.onClick.AddListener(() =>
                {
                    DominationGameManager.Instance?.TryBuyShopWeapon(capturedIdx);
                });

                var buyLbl = MakeText("BuyLabel", buyBg.transform, $"BUY  ${item.price}", 17, TextAnchor.MiddleCenter);
                buyLbl.fontStyle = FontStyle.Bold;
                Stretch(buyLbl.rectTransform);

                shopCards.Add(new ShopCardUI
                {
                    catalogIndex = i,
                    buyButton = buyBtn,
                    buyBg = buyBg,
                    borderImg = border,
                    buyLabel = buyLbl,
                    subInfoLabel = wCat
                });
            }

            // Row 1: 5 Weapons (indices 0..4)
            float wCardW = 204f, wCardH = 228f, wGap = 14f;
            float wTotal = 5 * wCardW + 4 * wGap;
            float wStartX = -wTotal * 0.5f + wCardW * 0.5f;
            for (int i = 0; i < 5; i++)
                BuildCard(i, new Vector2(wStartX + i * (wCardW + wGap), 96f), new Vector2(wCardW, wCardH), new Vector2(162f, 58f));

            // Row 2: 3 Grenades (indices 5..7)
            float gCardW = 230f, gCardH = 176f, gGap = 24f;
            float gTotal = 3 * gCardW + 2 * gGap;
            float gStartX = -gTotal * 0.5f + gCardW * 0.5f;
            for (int j = 0; j < 3; j++)
                BuildCard(5 + j, new Vector2(gStartX + j * (gCardW + gGap), -122f), new Vector2(gCardW, gCardH), new Vector2(56f, 56f));

            // Bottom Deploy Button (shows countdown until ready, then DEPLOY TO BASE [SPACE])
            deathShopDeployBg = MakeImg("DeployBtn", card, new Color(0.10f, 0.48f, 0.88f, 1f));
            deathShopDeployBg.raycastTarget = true;
            var dr = deathShopDeployBg.rectTransform;
            dr.anchorMin = dr.anchorMax = new Vector2(0.5f, 0.08f);
            dr.sizeDelta = new Vector2(460f, 56f);

            deathShopDeployBtn = deathShopDeployBg.gameObject.AddComponent<Button>();
            deathShopDeployBtn.targetGraphic = deathShopDeployBg;
            deathShopDeployBtn.onClick.AddListener(() => DominationGameManager.Instance?.ConfirmPlayerDeployFromShop());

            deathShopDeployLabel = MakeText("DeployLabel", deathShopDeployBg.transform, "RESPAWNING...", 22, TextAnchor.MiddleCenter);
            deathShopDeployLabel.fontStyle = FontStyle.Bold;
            Stretch(deathShopDeployLabel.rectTransform);

            // Rewarded Ad Simulation Popup (inside DeathShopOverlay so it sits cleanly on top)
            var adOverlay = MakeImg("AdPopupOverlay", deathShopRoot.transform, new Color(0f, 0f, 0f, 0.88f));
            adOverlay.raycastTarget = true;
            Stretch(adOverlay.rectTransform);
            adPopupRoot = adOverlay.gameObject;

            var adBox = MakeImg("AdBox", adOverlay.transform, new Color(0.06f, 0.06f, 0.08f, 0.98f));
            var abr = adBox.rectTransform;
            abr.anchorMin = abr.anchorMax = new Vector2(0.5f, 0.5f);
            abr.sizeDelta = new Vector2(560f, 240f);

            var adTop = MakeImg("AdTopAccent", adBox.transform, goldAccent);
            SetRect(adTop.rectTransform, new Vector2(0f, 0.96f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

            var adTitle = MakeText("AdTitle", adBox.transform, "SPONSORED REWARD AD  (+$100)", 26, TextAnchor.MiddleCenter);
            adTitle.fontStyle = FontStyle.Bold;
            adTitle.color = goldAccent;
            SetRect(adTitle.rectTransform, new Vector2(0.05f, 0.62f), new Vector2(0.95f, 0.90f), Vector2.zero, Vector2.zero);

            adPopupCountdownText = MakeText("AdCountdown", adBox.transform, "WATCHING REWARDED AD... 3.0s", 20, TextAnchor.MiddleCenter);
            adPopupCountdownText.color = Color.white;
            SetRect(adPopupCountdownText.rectTransform, new Vector2(0.05f, 0.36f), new Vector2(0.95f, 0.60f), Vector2.zero, Vector2.zero);

            var track = MakeImg("AdProgressTrack", adBox.transform, new Color(0.18f, 0.18f, 0.22f, 1f));
            SetRect(track.rectTransform, new Vector2(0.10f, 0.16f), new Vector2(0.90f, 0.28f), Vector2.zero, Vector2.zero);
            var fill = MakeImg("AdProgressFill", track.transform, greenCash);
            adPopupProgressFill = fill.rectTransform;
            Stretch(adPopupProgressFill);
            adPopupProgressFill.anchorMax = new Vector2(0f, 1f);

            adPopupRoot.SetActive(false);
            deathShopRoot.SetActive(false);
        }

        // Procedural aggressive military-tactical UI sprites (chamfered cards, scanlines, hazard stripes)
        static Sprite chamferCardSprite;
        static Sprite chamferBtnSprite;
        static Texture2D diagonalScanlineTex;
        static Texture2D hazardStripeTex;

        static void EnsureTacticalUiAssets()
        {
            if (chamferCardSprite == null)
                chamferCardSprite = BuildChamferSprite(256, 256, 22, 30);
            if (chamferBtnSprite == null)
                chamferBtnSprite = BuildChamferSprite(256, 96, 16, 20);

            if (diagonalScanlineTex == null)
            {
                const int s = 16;
                var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
                var px = new Color[s * s];
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        bool line = ((x + y) % 8 == 0);
                        px[y * s + x] = line ? new Color(1f, 1f, 1f, 0.055f) : Color.clear;
                    }
                t.SetPixels(px);
                t.Apply(false, true);
                diagonalScanlineTex = t;
            }

            if (hazardStripeTex == null)
            {
                const int s = 32;
                var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                var px = new Color[s * s];
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        bool stripe = ((x + y) % 16) < 7;
                        px[y * s + x] = stripe ? new Color(1f, 1f, 1f, 0.22f) : Color.clear;
                    }
                t.SetPixels(px);
                t.Apply(false, true);
                hazardStripeTex = t;
            }
        }

        static Sprite BuildChamferSprite(int w, int h, int cut, int borderSlice)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    // Cut top-left corner and bottom-right corner at 45 degrees for aggressive military silhouette
                    bool cutTopLeft = (x + (h - 1 - y)) < cut;
                    bool cutBotRight = ((w - 1 - x) + y) < cut;
                    px[y * w + x] = (cutTopLeft || cutBotRight) ? Color.clear : Color.white;
                }
            }
            t.SetPixels(px);
            t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(borderSlice, borderSlice, borderSlice, borderSlice));
        }

        RectTransform MakeGlassOverlayCard(Transform canvasRoot, string overlayName, Vector2 cardSize, Color accentColor, out GameObject overlayObj, out Image cardBg)
        {
            EnsureTacticalUiAssets();

            var overlay = MakeImg(overlayName, canvasRoot, new Color(0.01f, 0.01f, 0.015f, 0.78f));
            overlay.raycastTarget = true;
            Stretch(overlay.rectTransform);
            overlayObj = overlay.gameObject;
            var cg = overlay.gameObject.AddComponent<CanvasGroup>();

            var container = new GameObject("CardRoot", typeof(RectTransform));
            container.transform.SetParent(overlay.transform, false);
            var cr = (RectTransform)container.transform;
            cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.sizeDelta = cardSize;

            var pj = overlay.gameObject.AddComponent<MatchOverPanelJuice>();
            pj.canvasGroup = cg;
            pj.cardRect = cr;

            // Aggressive chamfered obsidian glass body
            cardBg = MakeImg("GlassBody", container.transform, new Color(0.025f, 0.028f, 0.036f, 0.86f));
            cardBg.sprite = chamferCardSprite;
            cardBg.type = Image.Type.Sliced;
            Stretch(cardBg.rectTransform);

            // Subtle diagonal tactical carbon scanlines across the card
            var scanGo = new GameObject("CarbonScan", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            scanGo.transform.SetParent(cardBg.transform, false);
            var scanRaw = scanGo.GetComponent<RawImage>();
            scanRaw.texture = diagonalScanlineTex;
            scanRaw.uvRect = new Rect(0f, 0f, cardSize.x / 16f, cardSize.y / 16f);
            scanRaw.raycastTarget = false;
            Stretch(scanRaw.rectTransform);

            // Top aggressive hazard-stripe military header band
            var hazGo = new GameObject("HazardBand", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            hazGo.transform.SetParent(cardBg.transform, false);
            var hazRaw = hazGo.GetComponent<RawImage>();
            hazRaw.texture = hazardStripeTex;
            hazRaw.color = accentColor;
            hazRaw.uvRect = new Rect(0f, 0f, cardSize.x / 32f, 1f);
            hazRaw.raycastTarget = false;
            SetRect(hazRaw.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -14f), new Vector2(-4f, -3f));

            // Bold top & bottom tactical accent rails + glowing L-shaped corner brackets
            Color ec = new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f);
            Color dimEdge = new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f);
            SetRect(MakeImg("RailTop", container.transform, ec).rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(22f, -3f), Vector2.zero);
            SetRect(MakeImg("RailBot", container.transform, ec).rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(-22f, 3f));
            SetRect(MakeImg("EdgeL",   container.transform, dimEdge).rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, -22f));
            SetRect(MakeImg("EdgeR",   container.transform, dimEdge).rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-2f, 22f), Vector2.zero);

            // Heavy corner brackets (Top-Right & Bottom-Left) for armored military look
            SetRect(MakeImg("BrkTR_H", container.transform, ec).rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-38f, -5f), Vector2.zero);
            SetRect(MakeImg("BrkTR_V", container.transform, ec).rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-5f, -38f), Vector2.zero);
            SetRect(MakeImg("BrkBL_H", container.transform, ec).rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(38f, 5f));
            SetRect(MakeImg("BrkBL_V", container.transform, ec).rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(5f, 38f));

            return cr;
        }

        Button MakeMenuButton(Transform parent, string name, string label, Vector2 anchorPos, Vector2 size, Color normalCol, Color hoverCol, Color borderCol, UnityEngine.Events.UnityAction onClick)
        {
            EnsureTacticalUiAssets();

            // Chamfered outer glowing frame
            var border = MakeImg(name + "Border", parent, new Color(borderCol.r, borderCol.g, borderCol.b, 0.90f));
            border.sprite = chamferBtnSprite;
            border.type = Image.Type.Sliced;
            var br = border.rectTransform;
            br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.5f);
            br.anchoredPosition = anchorPos;
            br.sizeDelta = size;

            // Chamfered dark metallic body (aggressive high-contrast gunmetal tinted by accent)
            Color darkNorm = Color.Lerp(new Color(0.05f, 0.06f, 0.08f, 0.96f), normalCol, 0.55f);
            Color darkHov  = Color.Lerp(new Color(0.09f, 0.11f, 0.14f, 0.98f), hoverCol, 0.78f);

            var fill = MakeImg(name + "Fill", border.transform, darkNorm);
            fill.sprite = chamferBtnSprite;
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = true;
            SetRect(fill.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));

            // Thick glowing tactical left power bar (CoD / Battlefield style)
            var leftBar = MakeImg("LeftPowerBar", fill.transform, borderCol);
            SetRect(leftBar.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(9f, -14f));

            // Subtle diagonal hazard stripe accent on right tail
            var tailGo = new GameObject("HazardTail", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            tailGo.transform.SetParent(fill.transform, false);
            var tailRaw = tailGo.GetComponent<RawImage>();
            tailRaw.texture = hazardStripeTex;
            tailRaw.color = borderCol;
            tailRaw.uvRect = new Rect(0f, 0f, 2.5f, 1f);
            tailRaw.raycastTarget = false;
            SetRect(tailRaw.rectTransform, new Vector2(0.84f, 0.14f), new Vector2(0.98f, 0.86f), Vector2.zero, Vector2.zero);

            // Crisp tactical chevron + bold uppercase label
            var txt = MakeText("Label", fill.transform, $"▸  {label}", 23, TextAnchor.MiddleCenter);
            txt.fontStyle = FontStyle.Bold;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 15;
            txt.resizeTextMaxSize = 23;
            SetRect(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(22f, 6f), new Vector2(-22f, -6f));
            var sh = txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sh.effectDistance = new Vector2(2f, -2f);

            var btn = fill.gameObject.AddComponent<Button>();
            btn.targetGraphic = fill;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var juice = border.gameObject.AddComponent<MatchOverButtonJuice>();
            juice.fillImage = fill;
            juice.borderImage = border;
            juice.normalColor = darkNorm;
            juice.hoverColor = darkHov;
            juice.pressColor = darkNorm * 0.65f;
            juice.borderNormalColor = borderCol;
            juice.borderHoverColor = Color.Lerp(borderCol, Color.white, 0.65f);

            var trigger = fill.gameObject.AddComponent<EventTrigger>();
            void AddEvt(EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> cb)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(cb);
                trigger.triggers.Add(entry);
            }
            AddEvt(EventTriggerType.PointerEnter, d => juice.OnPointerEnter((PointerEventData)d));
            AddEvt(EventTriggerType.PointerExit,  d => juice.OnPointerExit((PointerEventData)d));
            AddEvt(EventTriggerType.PointerDown,  d => juice.OnPointerDown((PointerEventData)d));
            AddEvt(EventTriggerType.PointerUp,    d => juice.OnPointerUp((PointerEventData)d));

            return btn;
        }

        Slider MakeSettingsSliderRow(Transform parent, string label, float yOffset, float minVal, float maxVal, bool wholeNumbers, Color accent, out Text valueText)
        {
            var row = MakeImg("Row_" + label, parent, new Color(1f, 1f, 1f, 0.045f));
            var rr = row.rectTransform;
            rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f);
            rr.anchoredPosition = new Vector2(0f, yOffset);
            rr.sizeDelta = new Vector2(660f, 76f);

            var lbl = MakeText("Label", row.transform, label, 19, TextAnchor.MiddleLeft);
            lbl.fontStyle = FontStyle.Bold;
            lbl.color = new Color(0.88f, 0.92f, 0.96f, 1f);
            SetRect(lbl.rectTransform, new Vector2(0.03f, 0.52f), new Vector2(0.66f, 0.96f), Vector2.zero, Vector2.zero);

            valueText = MakeText("Value", row.transform, "", 20, TextAnchor.MiddleRight);
            valueText.fontStyle = FontStyle.Bold;
            valueText.color = accent;
            SetRect(valueText.rectTransform, new Vector2(0.66f, 0.52f), new Vector2(0.97f, 0.96f), Vector2.zero, Vector2.zero);

            // Build clean uGUI Slider
            var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(row.transform, false);
            var sr = (RectTransform)sliderGo.transform;
            SetRect(sr, new Vector2(0.03f, 0.14f), new Vector2(0.97f, 0.48f), Vector2.zero, Vector2.zero);

            var bg = MakeImg("Background", sliderGo.transform, new Color(0.16f, 0.18f, 0.22f, 0.95f));
            SetRect(bg.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), Vector2.zero, Vector2.zero);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            SetRect((RectTransform)fillArea.transform, new Vector2(0f, 0.28f), new Vector2(1f, 0.72f), Vector2.zero, Vector2.zero);

            var fill = MakeImg("Fill", fillArea.transform, accent);
            Stretch(fill.rectTransform);

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            SetRect((RectTransform)handleArea.transform, Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));

            var handle = MakeImg("Handle", handleArea.transform, Color.white);
            handle.raycastTarget = true;
            var hr = handle.rectTransform;
            hr.sizeDelta = new Vector2(20f, 26f);

            var sl = sliderGo.GetComponent<Slider>();
            sl.fillRect = fill.rectTransform;
            sl.handleRect = hr;
            sl.targetGraphic = handle;
            sl.direction = Slider.Direction.LeftToRight;
            sl.minValue = minVal;
            sl.maxValue = maxVal;
            sl.wholeNumbers = wholeNumbers;
            return sl;
        }

        void BuildPauseAndMainMenus(Transform canvasRoot)
        {
            Color blueAccent = new Color(0.24f, 0.64f, 1.00f, 1f);
            Color redAccent  = new Color(0.92f, 0.26f, 0.24f, 1f);
            Color goldAccent = new Color(1.00f, 0.78f, 0.26f, 1f);
            Color cyanAccent = new Color(0.28f, 0.86f, 0.78f, 1f);

            // ========== 1. PAUSE MENU (Key P) ==========
            var pauseCard = MakeGlassOverlayCard(canvasRoot, "PauseMenuOverlay", new Vector2(540f, 540f), blueAccent, out pauseMenuRoot, out _);
            var pTitle = MakeText("Title", pauseCard, "GAME PAUSED", 44, TextAnchor.MiddleCenter);
            pTitle.fontStyle = FontStyle.Bold;
            SetRect(pTitle.rectTransform, new Vector2(0.05f, 0.80f), new Vector2(0.95f, 0.94f), Vector2.zero, Vector2.zero);
            var pSub = MakeText("Sub", pauseCard, "PRESS [P] TO RESUME", 15, TextAnchor.MiddleCenter);
            pSub.color = new Color(0.68f, 0.74f, 0.82f, 1f);
            pSub.fontStyle = FontStyle.Bold;
            SetRect(pSub.rectTransform, new Vector2(0.05f, 0.73f), new Vector2(0.95f, 0.80f), Vector2.zero, Vector2.zero);

            MakeMenuButton(pauseCard, "BtnResume", "RESUME", new Vector2(0f, 88f), new Vector2(390f, 64f),
                new Color(0.10f, 0.44f, 0.84f, 1f), new Color(0.18f, 0.60f, 1.00f, 1f), blueAccent, ResumeFromPause);

            MakeMenuButton(pauseCard, "BtnControls", "GAME CONTROLS", new Vector2(0f, 8f), new Vector2(390f, 64f),
                new Color(0.12f, 0.16f, 0.22f, 0.96f), new Color(0.20f, 0.28f, 0.38f, 1f), cyanAccent, OpenControlsMenu);

            MakeMenuButton(pauseCard, "BtnPauseSettings", "SETTINGS", new Vector2(0f, -72f), new Vector2(390f, 64f),
                new Color(0.18f, 0.15f, 0.07f, 0.96f), new Color(0.34f, 0.27f, 0.10f, 1f), goldAccent, () => OpenSettingsMenu(true));

            MakeMenuButton(pauseCard, "BtnMainMenu", "MAIN MENU", new Vector2(0f, -152f), new Vector2(390f, 64f),
                new Color(0.56f, 0.12f, 0.12f, 0.96f), new Color(0.80f, 0.20f, 0.20f, 1f), redAccent, OpenMainMenu);

            pauseMenuRoot.SetActive(false);

            // ========== 2. GAME CONTROLS ==========
            var ctrlCard = MakeGlassOverlayCard(canvasRoot, "ControlsOverlay", new Vector2(820f, 650f), cyanAccent, out controlsRoot, out _);
            var cTitle = MakeText("Title", ctrlCard, "GAME CONTROLS", 42, TextAnchor.MiddleCenter);
            cTitle.fontStyle = FontStyle.Bold;
            cTitle.color = cyanAccent;
            SetRect(cTitle.rectTransform, new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero);

            string[,] binds = {
                { "W  A  S  D",         "Move Character" },
                { "LEFT SHIFT",         "Sprint" },
                { "SPACE",              "Jump" },
                { "LEFT CLICK",         "Fire Weapon / Throw Grenade (Overhand)" },
                { "RIGHT CLICK",        "Aim Down Sights (ADS) / Lob Grenade (Underhand)" },
                { "R",                  "Reload Weapon" },
                { "Q  /  1 - 3  /  SCROLL", "Switch Weapons / Return to Gun" },
                { "4  /  5  /  6  /  G", "RGD-5 / Flash / Smoke / Cycle Grenade" },
                { "P",                  "Pause Menu" }
            };

            float startY = 200f;
            float rowStep = 47f;
            for (int i = 0; i < binds.GetLength(0); i++)
            {
                var row = MakeImg($"BindRow_{i}", ctrlCard, new Color(1f, 1f, 1f, i % 2 == 0 ? 0.055f : 0.025f));
                var rr = row.rectTransform;
                rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f);
                rr.anchoredPosition = new Vector2(0f, startY - i * rowStep);
                rr.sizeDelta = new Vector2(740f, 40f);

                var keyBadge = MakeImg("KeyBadge", row.transform, new Color(0.10f, 0.24f, 0.36f, 0.90f));
                SetRect(keyBadge.rectTransform, new Vector2(0.02f, 0.12f), new Vector2(0.38f, 0.88f), Vector2.zero, Vector2.zero);

                var kTxt = MakeText("KeyText", keyBadge.transform, binds[i, 0], 17, TextAnchor.MiddleCenter);
                kTxt.fontStyle = FontStyle.Bold;
                kTxt.color = new Color(0.76f, 0.96f, 1f, 1f);
                Stretch(kTxt.rectTransform);

                var aTxt = MakeText("ActionText", row.transform, binds[i, 1], 18, TextAnchor.MiddleLeft);
                aTxt.color = new Color(0.92f, 0.94f, 0.97f, 1f);
                SetRect(aTxt.rectTransform, new Vector2(0.42f, 0f), new Vector2(0.98f, 1f), Vector2.zero, Vector2.zero);
            }

            MakeMenuButton(ctrlCard, "BtnCtrlBack", "BACK", new Vector2(0f, -264f), new Vector2(280f, 58f),
                new Color(0.10f, 0.44f, 0.84f, 1f), new Color(0.18f, 0.60f, 1.00f, 1f), blueAccent, OpenPauseMenu);

            controlsRoot.SetActive(false);

            // ========== 3. MAIN MENU (with full-screen epic key art background) ==========
            var mmCard = MakeGlassOverlayCard(canvasRoot, "MainMenuOverlay", new Vector2(620f, 500f), goldAccent, out mainMenuRoot, out _);

            // Insert full-screen background artwork behind CardRoot
            var bgTex = Resources.Load<Texture2D>("T_UI_MAINMENU_BG");
            if (bgTex != null)
            {
                var bgGo = new GameObject("MainMenuBgArt", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
                bgGo.transform.SetParent(mainMenuRoot.transform, false);
                bgGo.transform.SetAsFirstSibling();
                var rawBg = bgGo.GetComponent<RawImage>();
                rawBg.texture = bgTex;
                rawBg.raycastTarget = false;
                Stretch(rawBg.rectTransform);

                var fitter = bgGo.GetComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = (float)bgTex.width / Mathf.Max(1, bgTex.height);

                // Subtle dark cinematic tint over the background art so the menu card & title pop crisply
                var tint = MakeImg("BgVignette", mainMenuRoot.transform, new Color(0f, 0f, 0f, 0.36f));
                tint.transform.SetSiblingIndex(1);
                Stretch(tint.rectTransform);
            }
            var mmTitle = MakeText("Title", mmCard, "TACTICAL OPS", 54, TextAnchor.MiddleCenter);
            mmTitle.fontStyle = FontStyle.Bold;
            mmTitle.color = Color.white;
            SetRect(mmTitle.rectTransform, new Vector2(0.05f, 0.74f), new Vector2(0.95f, 0.92f), Vector2.zero, Vector2.zero);
            var mmSh = mmTitle.gameObject.AddComponent<Shadow>();
            mmSh.effectColor = new Color(0f, 0f, 0f, 0.75f);
            mmSh.effectDistance = new Vector2(0f, -4f);

            var mmSub = MakeText("Sub", mmCard, "5v5 TEAM DEATHMATCH   •   MAIN MENU", 16, TextAnchor.MiddleCenter);
            mmSub.fontStyle = FontStyle.Bold;
            mmSub.color = goldAccent;
            SetRect(mmSub.rectTransform, new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.74f), Vector2.zero, Vector2.zero);

            MakeMenuButton(mmCard, "BtnPlayGame", "PLAY GAME", new Vector2(0f, 34f), new Vector2(410f, 72f),
                new Color(0.10f, 0.46f, 0.86f, 1f), new Color(0.20f, 0.64f, 1.00f, 1f), blueAccent, () =>
                {
                    DominationGameManager.Instance?.StartFreshGameFromMainMenu();
                });

            MakeMenuButton(mmCard, "BtnSettings", "SETTINGS", new Vector2(0f, -58f), new Vector2(410f, 72f),
                new Color(0.16f, 0.14f, 0.08f, 0.96f), new Color(0.32f, 0.26f, 0.10f, 1f), goldAccent, () => OpenSettingsMenu(false));

            MakeMenuButton(mmCard, "BtnBackToMatch", "RETURN TO MATCH", new Vector2(0f, -150f), new Vector2(410f, 58f),
                new Color(0.10f, 0.12f, 0.16f, 0.92f), new Color(0.18f, 0.22f, 0.28f, 1f), new Color(0.55f, 0.62f, 0.72f, 1f), ResumeFromPause);

            mainMenuRoot.SetActive(false);

            // ========== 4. SETTINGS MENU (First to Kills max 150, Volume, Sensitivity, FOV) ==========
            var setCard = MakeGlassOverlayCard(canvasRoot, "SettingsOverlay", new Vector2(760f, 620f), goldAccent, out settingsRoot, out _);
            var sTitle = MakeText("Title", setCard, "SETTINGS", 44, TextAnchor.MiddleCenter);
            sTitle.fontStyle = FontStyle.Bold;
            sTitle.color = goldAccent;
            SetRect(sTitle.rectTransform, new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero);

            // 1. First to Kills (10..1000)
            settingKillsSlider = MakeSettingsSliderRow(setCard, "FIRST TO KILLS (MAX 1000)", 150f, GameSettings.MinTargetKills, GameSettings.MaxTargetKills, true, goldAccent, out settingKillsValue);
            settingKillsSlider.onValueChanged.AddListener(v =>
            {
                int kills = Mathf.RoundToInt(v);
                GameSettings.TargetKills = kills;
                settingKillsValue.text = $"{kills} KILLS";
                DominationGameManager.Instance?.ApplyTargetKills(kills);
            });

            // 2. Master Volume (0..100%)
            settingVolSlider = MakeSettingsSliderRow(setCard, "MASTER VOLUME", 56f, 0f, 1f, false, cyanAccent, out settingVolValue);
            settingVolSlider.onValueChanged.AddListener(v =>
            {
                GameSettings.MasterVolume = v;
                AudioListener.volume = v;
                settingVolValue.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });

            // 3. Mouse Sensitivity (0.2x..3.0x)
            settingSensSlider = MakeSettingsSliderRow(setCard, "MOUSE SENSITIVITY", -38f, 0.2f, 3.0f, false, blueAccent, out settingSensValue);
            settingSensSlider.onValueChanged.AddListener(v =>
            {
                GameSettings.MouseSensitivity = v;
                settingSensValue.text = $"{v:0.00}x";
                GameSettings.ApplyAll();
            });

            // 4. Field of View (60°..100°)
            settingFovSlider = MakeSettingsSliderRow(setCard, "FIELD OF VIEW (FOV)", -132f, 60f, 100f, true, new Color(0.45f, 0.92f, 0.56f, 1f), out settingFovValue);
            settingFovSlider.onValueChanged.AddListener(v =>
            {
                GameSettings.FieldOfView = v;
                settingFovValue.text = $"{Mathf.RoundToInt(v)}°";
                GameSettings.ApplyAll();
            });

            MakeMenuButton(setCard, "BtnResetDef", "RESET DEFAULT", new Vector2(-165f, -242f), new Vector2(280f, 58f),
                new Color(0.22f, 0.12f, 0.12f, 0.95f), new Color(0.38f, 0.18f, 0.18f, 1f), redAccent, () =>
                {
                    GameSettings.TargetKills = 30;
                    GameSettings.MasterVolume = 1f;
                    GameSettings.MouseSensitivity = 1f;
                    GameSettings.FieldOfView = 75f;
                    GameSettings.ApplyAll();
                    SyncSettingsSlidersFromPrefs();
                });

            MakeMenuButton(setCard, "BtnSettingsBack", "SAVE & BACK", new Vector2(165f, -242f), new Vector2(280f, 58f),
                new Color(0.10f, 0.46f, 0.86f, 1f), new Color(0.20f, 0.64f, 1.00f, 1f), blueAccent, () =>
                {
                    GameSettings.ApplyAll();
                    if (settingsOpenedFromPause) OpenPauseMenu();
                    else OpenMainMenu();
                });

            SyncSettingsSlidersFromPrefs();
            settingsRoot.SetActive(false);
        }

        void BuildTeamSelector(Transform canvasRoot)
        {
            var overlay = MakeImg("TeamSelectOverlay", canvasRoot, new Color(0f, 0f, 0f, 0.72f));
            overlay.raycastTarget = true;
            Stretch(overlay.rectTransform);
            teamSelectRoot = overlay.gameObject;

            var cg = overlay.gameObject.AddComponent<CanvasGroup>();

            // Cinematic top & bottom bars
            var topBar = MakeImg("TopBar", overlay.transform, new Color(0f, 0f, 0f, 0.60f));
            SetRect(topBar.rectTransform, new Vector2(0f, 0.93f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var botBar = MakeImg("BotBar", overlay.transform, new Color(0f, 0f, 0f, 0.60f));
            SetRect(botBar.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.07f), Vector2.zero, Vector2.zero);

            // Centered container for entrance pop-in juice
            var container = new GameObject("TeamSelectContainer", typeof(RectTransform));
            container.transform.SetParent(overlay.transform, false);
            var cRect = (RectTransform)container.transform;
            cRect.anchorMin = cRect.anchorMax = new Vector2(0.5f, 0.5f);
            cRect.sizeDelta = new Vector2(1040f, 700f);

            var panelJuice = overlay.gameObject.AddComponent<MatchOverPanelJuice>();
            panelJuice.canvasGroup = cg;
            panelJuice.cardRect = cRect;

            // Header Title
            var title = MakeText("Title", container.transform, "SELECT YOUR TEAM", 58, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            title.color = Color.white;
            SetRect(title.rectTransform, new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.97f), Vector2.zero, Vector2.zero);
            var ts = title.gameObject.AddComponent<Shadow>();
            ts.effectColor = new Color(0f, 0f, 0f, 0.75f);
            ts.effectDistance = new Vector2(0f, -4f);

            teamSelectMapLabel = MakeText("MapSubtitle", container.transform, "5v5 TEAM DEATHMATCH", 20, TextAnchor.MiddleCenter);
            teamSelectMapLabel.fontStyle = FontStyle.Bold;
            teamSelectMapLabel.color = new Color(0.68f, 0.75f, 0.86f, 0.95f);
            SetRect(teamSelectMapLabel.rectTransform, new Vector2(0.10f, 0.77f), new Vector2(0.90f, 0.84f), Vector2.zero, Vector2.zero);

            // Helper to build each Team Card (Shield for CT, Skull for Terrorist)
            void MakeTeamCard(string name, float offsetX, Team team, string teamTitle, string unitSub, string ctaLabel,
                              string iconResource, Color accent, Color cardNormal, Color cardHover, Color cardPress)
            {
                var border = MakeImg(name + "Border", container.transform, new Color(accent.r, accent.g, accent.b, 0.85f));
                var br = border.rectTransform;
                br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.40f);
                br.anchoredPosition = new Vector2(offsetX, 0f);
                br.sizeDelta = new Vector2(440f, 480f);

                var drop = border.gameObject.AddComponent<Shadow>();
                drop.effectColor = new Color(0f, 0f, 0f, 0.75f);
                drop.effectDistance = new Vector2(0f, -14f);

                var card = MakeImg(name + "Card", border.transform, cardNormal);
                card.raycastTarget = true;
                SetRect(card.rectTransform, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

                // Top glowing accent stripe
                var stripe = MakeImg("TopAccent", card.transform, accent);
                SetRect(stripe.rectTransform, new Vector2(0f, 0.975f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

                // Subtle upper sheen
                var sheen = MakeImg("Sheen", card.transform, new Color(1f, 1f, 1f, 0.045f));
                SetRect(sheen.rectTransform, new Vector2(0f, 0.56f), new Vector2(1f, 0.975f), Vector2.zero, Vector2.zero);

                // Emblem circle backing + Crisp Icon (Shield or Skull)
                var iconBack = MakeImg("IconBack", card.transform, new Color(0.03f, 0.04f, 0.07f, 0.55f));
                var ibr = iconBack.rectTransform;
                ibr.anchorMin = ibr.anchorMax = new Vector2(0.5f, 0.68f);
                ibr.sizeDelta = new Vector2(210f, 210f);

                var iconGo = new GameObject("TeamIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                iconGo.transform.SetParent(iconBack.transform, false);
                var raw = iconGo.GetComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>(iconResource);
                raw.raycastTarget = false;
                var ir = raw.rectTransform;
                ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0.5f);
                ir.sizeDelta = new Vector2(180f, 180f);

                // Team Title
                var lbl = MakeText("TeamTitle", card.transform, teamTitle, 34, TextAnchor.MiddleCenter);
                lbl.fontStyle = FontStyle.Bold;
                lbl.color = accent;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 20;
                lbl.resizeTextMaxSize = 34;
                SetRect(lbl.rectTransform, new Vector2(0.06f, 0.30f), new Vector2(0.94f, 0.42f), Vector2.zero, Vector2.zero);
                var ls = lbl.gameObject.AddComponent<Shadow>();
                ls.effectColor = new Color(0f, 0f, 0f, 0.7f);
                ls.effectDistance = new Vector2(0f, -2f);

                // Unit subtitle
                var sub = MakeText("UnitSub", card.transform, unitSub, 16, TextAnchor.MiddleCenter);
                sub.fontStyle = FontStyle.Bold;
                sub.color = new Color(0.76f, 0.80f, 0.88f, 0.95f);
                SetRect(sub.rectTransform, new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.30f), Vector2.zero, Vector2.zero);

                // Bottom Join Pill
                var pill = MakeImg("JoinPill", card.transform, new Color(accent.r, accent.g, accent.b, 0.92f));
                var pr = pill.rectTransform;
                pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.11f);
                pr.sizeDelta = new Vector2(300f, 52f);

                var pTxt = MakeText("JoinText", pill.transform, ctaLabel, 22, TextAnchor.MiddleCenter);
                pTxt.fontStyle = FontStyle.Bold;
                pTxt.color = Color.white;
                Stretch(pTxt.rectTransform);
                var ps = pTxt.gameObject.AddComponent<Shadow>();
                ps.effectColor = new Color(0f, 0f, 0f, 0.65f);
                ps.effectDistance = new Vector2(1f, -2f);

                // Button & Hover/Press Juice
                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => DominationGameManager.Instance?.SelectPlayerTeam(team));

                var juice = border.gameObject.AddComponent<MatchOverButtonJuice>();
                juice.fillImage = card;
                juice.borderImage = border;
                juice.normalColor = cardNormal;
                juice.hoverColor = cardHover;
                juice.pressColor = cardPress;
                juice.borderNormalColor = accent;
                juice.borderHoverColor = Color.Lerp(accent, Color.white, 0.55f);

                var trigger = card.gameObject.AddComponent<EventTrigger>();
                void AddEvt(EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> cb)
                {
                    var entry = new EventTrigger.Entry { eventID = type };
                    entry.callback.AddListener(cb);
                    trigger.triggers.Add(entry);
                }
                AddEvt(EventTriggerType.PointerEnter, d => juice.OnPointerEnter((PointerEventData)d));
                AddEvt(EventTriggerType.PointerExit,  d => juice.OnPointerExit((PointerEventData)d));
                AddEvt(EventTriggerType.PointerDown,  d => juice.OnPointerDown((PointerEventData)d));
                AddEvt(EventTriggerType.PointerUp,    d => juice.OnPointerUp((PointerEventData)d));
            }

            // Left: Counter-Terrorist (Shield Icon)
            MakeTeamCard(
                "CTTeam", -250f, Team.CounterTerrorist,
                "COUNTER-TERRORIST", "SWAT TACTICAL UNIT", "JOIN CT",
                "T_UI_ICON_SHIELD",
                new Color(0.24f, 0.64f, 1.00f, 1f),
                new Color(0.03f, 0.03f, 0.04f, 0.80f),
                new Color(0.06f, 0.11f, 0.19f, 0.90f),
                new Color(0.02f, 0.03f, 0.06f, 0.92f)
            );

            // Right: Terrorist (Skull Icon)
            MakeTeamCard(
                "TTeam", 250f, Team.Terrorist,
                "TERRORIST", "PHOENIX CONNEXION", "JOIN T",
                "T_UI_ICON_SKULL",
                new Color(0.96f, 0.26f, 0.24f, 1f),
                new Color(0.04f, 0.03f, 0.03f, 0.80f),
                new Color(0.16f, 0.06f, 0.06f, 0.90f),
                new Color(0.06f, 0.02f, 0.02f, 0.92f)
            );

            teamSelectRoot.SetActive(false);
        }

        void BuildSpawnSelector(Transform canvasRoot)
        {
            var overlay = MakeImg("SpawnSelectorOverlay", canvasRoot, new Color(0.04f, 0.06f, 0.10f, 0.90f));
            overlay.raycastTarget = true;
            Stretch(overlay.rectTransform);
            spawnSelectorRoot = overlay.gameObject;

            var title = MakeText("Title", overlay.transform, "SELECT DEPLOYMENT POINT", 56, TextAnchor.MiddleCenter);
            title.color = TeamInfo.CtColor;
            title.fontStyle = FontStyle.Bold;
            SetRect(title.rectTransform, new Vector2(0.1f, 0.76f), new Vector2(0.9f, 0.90f), Vector2.zero, Vector2.zero);

            var sub = MakeText("Sub", overlay.transform, "You can deploy at CT BASE or POINT A once captured by your team (Hotkeys 1-2)", 24, TextAnchor.MiddleCenter);
            sub.color = new Color(0.78f, 0.82f, 0.88f, 1f);
            SetRect(sub.rectTransform, new Vector2(0.1f, 0.68f), new Vector2(0.9f, 0.76f), Vector2.zero, Vector2.zero);

            spawnButtons.Clear();
            var pointsToList = new List<DominationPoint>();
            var gm = DominationGameManager.Instance;
            if (gm != null)
            {
                if (gm.ctBase != null) pointsToList.Add(gm.ctBase);
                pointsToList.AddRange(gm.capturePoints);
            }

            float btnWidth = 340f;
            float btnHeight = 170f;
            float gap = 28f;
            float totalW = pointsToList.Count * btnWidth + Mathf.Max(0, pointsToList.Count - 1) * gap;
            float startX = -totalW * 0.5f + btnWidth * 0.5f;

            for (int i = 0; i < pointsToList.Count; i++)
            {
                DominationPoint pt = pointsToList[i];
                var btnImg = MakeImg($"SpawnBtn_{pt.pointId}", overlay.transform, new Color(0.12f, 0.34f, 0.65f, 0.95f));
                btnImg.raycastTarget = true;
                var br = btnImg.rectTransform;
                br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.45f);
                br.anchoredPosition = new Vector2(startX + i * (btnWidth + gap), 0f);
                br.sizeDelta = new Vector2(btnWidth, btnHeight);

                var btn = btnImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = btnImg;
                var capturedPt = pt;
                btn.onClick.AddListener(() => DominationGameManager.Instance?.DeployPlayerAt(capturedPt));

                var lbl = MakeText("Name", btnImg.transform, pt.displayName, 36, TextAnchor.MiddleCenter);
                lbl.fontStyle = FontStyle.Bold;
                SetRect(lbl.rectTransform, new Vector2(0.05f, 0.45f), new Vector2(0.95f, 0.90f), Vector2.zero, Vector2.zero);

                var st = MakeText("Status", btnImg.transform, "READY", 17, TextAnchor.MiddleCenter);
                SetRect(st.rectTransform, new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.45f), Vector2.zero, Vector2.zero);

                spawnButtons.Add(new SpawnButtonUI
                {
                    point = pt,
                    button = btn,
                    bg = btnImg,
                    title = lbl,
                    status = st,
                    hotkeyIndex = i + 1
                });
            }

            spawnSelectorRoot.SetActive(false);
        }

        void BuildMatchOver(Transform canvasRoot)
        {
            // Full-screen translucent black backdrop (blocks raycasts & cleanly covers crosshair)
            var overlay = MakeImg("MatchOverOverlay", canvasRoot, new Color(0f, 0f, 0f, 0.72f));
            overlay.raycastTarget = true;
            Stretch(overlay.rectTransform);
            matchOverRoot = overlay.gameObject;

            var cg = overlay.gameObject.AddComponent<CanvasGroup>();

            // Subtle cinematic top & bottom bars
            var topLetter = MakeImg("TopBar", overlay.transform, new Color(0f, 0f, 0f, 0.55f));
            SetRect(topLetter.rectTransform, new Vector2(0f, 0.94f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var botLetter = MakeImg("BotBar", overlay.transform, new Color(0f, 0f, 0f, 0.55f));
            SetRect(botLetter.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.06f), Vector2.zero, Vector2.zero);

            // Centered Tactical Glass Card (pure translucent black body + 4 thin glowing edge borders so NO blue bleeds behind!)
            var cardContainer = new GameObject("MatchOverCardBorder", typeof(RectTransform));
            cardContainer.transform.SetParent(overlay.transform, false);
            var cardRect = (RectTransform)cardContainer.transform;
            cardRect.anchorMin = cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.anchoredPosition = Vector2.zero;
            cardRect.sizeDelta = new Vector2(960f, 640f);

            var panelJuice = overlay.gameObject.AddComponent<MatchOverPanelJuice>();
            panelJuice.canvasGroup = cg;
            panelJuice.cardRect = cardRect;

            // Inner translucent black glass panel (shows scene cleanly through dark glass)
            var card = MakeImg("MatchOverCard", cardContainer.transform, new Color(0f, 0f, 0f, 0.68f));
            Stretch(card.rectTransform);

            // 4 crisp 2px glowing outer edge borders (no solid fill behind the translucent card)
            matchOverBorderEdges.Clear();
            Color initBorder = new Color(0.24f, 0.64f, 1f, 0.85f);
            Image AddEdge(string n, Vector2 min, Vector2 max, Vector2 oMin, Vector2 oMax)
            {
                var e = MakeImg(n, cardContainer.transform, initBorder);
                SetRect(e.rectTransform, min, max, oMin, oMax);
                matchOverBorderEdges.Add(e);
                return e;
            }
            AddEdge("BorderTop",   new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -3f), Vector2.zero);
            AddEdge("BorderBot",   new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
            AddEdge("BorderLeft",  new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 0f));
            AddEdge("BorderRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-2f, 0f), Vector2.zero);

            // Glowing top accent bar inside card
            matchOverTopAccent = MakeImg("TopAccent", card.transform, new Color(0.24f, 0.64f, 1f, 1f));
            SetRect(matchOverTopAccent.rectTransform, new Vector2(0f, 0.985f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

            // Subtle upper sheen panel
            var sheen = MakeImg("HeaderSheen", card.transform, new Color(1f, 1f, 1f, 0.04f));
            SetRect(sheen.rectTransform, new Vector2(0f, 0.68f), new Vector2(1f, 0.985f), Vector2.zero, Vector2.zero);

            // Victory / Defeat Badge Pill (large, crisp, high-visibility)
            matchOverBadgeBg = MakeImg("ResultBadge", card.transform, new Color(0.14f, 0.44f, 0.80f, 0.96f));
            var badgeR = matchOverBadgeBg.rectTransform;
            badgeR.anchorMin = badgeR.anchorMax = new Vector2(0.5f, 0.905f);
            badgeR.sizeDelta = new Vector2(380f, 56f);

            matchOverBadgeText = MakeText("BadgeText", matchOverBadgeBg.transform, "★  VICTORY  ★", 32, TextAnchor.MiddleCenter);
            matchOverBadgeText.fontStyle = FontStyle.Bold;
            Stretch(matchOverBadgeText.rectTransform);
            var badgeShadow = matchOverBadgeText.gameObject.AddComponent<Shadow>();
            badgeShadow.effectColor = new Color(0f, 0f, 0f, 0.70f);
            badgeShadow.effectDistance = new Vector2(0f, -2f);

            // Main Winner Title
            matchOverTitle = MakeText("WinnerTitle", card.transform, "COUNTER-TERRORISTS WIN!", 60, TextAnchor.MiddleCenter);
            matchOverTitle.fontStyle = FontStyle.Bold;
            matchOverTitle.resizeTextForBestFit = true;
            matchOverTitle.resizeTextMinSize = 28;
            matchOverTitle.resizeTextMaxSize = 60;
            SetRect(matchOverTitle.rectTransform, new Vector2(0.04f, 0.72f), new Vector2(0.96f, 0.85f), Vector2.zero, Vector2.zero);
            var titleShadow = matchOverTitle.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            titleShadow.effectDistance = new Vector2(0f, -4f);

            // Subtitle (Match Complete • Goal)
            matchOverSubtitle = MakeText("Subtitle", card.transform, "MATCH COMPLETE   •   GOAL: 30 KILLS", 18, TextAnchor.MiddleCenter);
            matchOverSubtitle.color = new Color(0.65f, 0.72f, 0.82f, 0.95f);
            matchOverSubtitle.fontStyle = FontStyle.Bold;
            SetRect(matchOverSubtitle.rectTransform, new Vector2(0.10f, 0.655f), new Vector2(0.90f, 0.715f), Vector2.zero, Vector2.zero);

            // Thin horizontal divider
            var div1 = MakeImg("Divider1", card.transform, new Color(1f, 1f, 1f, 0.10f));
            SetRect(div1.rectTransform, new Vector2(0.06f, 0.640f), new Vector2(0.94f, 0.643f), Vector2.zero, Vector2.zero);

            // Scoreboard Strip (CT vs T)
            var scoreRow = new GameObject("ScoreRow", typeof(RectTransform));
            scoreRow.transform.SetParent(card.transform, false);
            SetRect((RectTransform)scoreRow.transform, new Vector2(0.06f, 0.43f), new Vector2(0.94f, 0.61f), Vector2.zero, Vector2.zero);

            // CT Score Box (left)
            var ctBox = MakeImg("CtScoreBox", scoreRow.transform, new Color(0.08f, 0.18f, 0.32f, 0.80f));
            SetRect(ctBox.rectTransform, new Vector2(0f, 0f), new Vector2(0.43f, 1f), Vector2.zero, Vector2.zero);
            var ctStripe = MakeImg("CtStripe", ctBox.transform, TeamInfo.CtColor);
            SetRect(ctStripe.rectTransform, new Vector2(0f, 0f), new Vector2(0.025f, 1f), Vector2.zero, Vector2.zero);
            var ctLbl = MakeText("CtLabel", ctBox.transform, "SWAT (CT)", 20, TextAnchor.MiddleLeft);
            ctLbl.fontStyle = FontStyle.Bold;
            ctLbl.color = new Color(0.70f, 0.88f, 1f, 1f);
            SetRect(ctLbl.rectTransform, new Vector2(0.08f, 0.10f), new Vector2(0.58f, 0.90f), Vector2.zero, Vector2.zero);
            matchOverCtScore = MakeText("CtValue", ctBox.transform, "30", 54, TextAnchor.MiddleRight);
            matchOverCtScore.fontStyle = FontStyle.Bold;
            matchOverCtScore.color = TeamInfo.CtColor;
            SetRect(matchOverCtScore.rectTransform, new Vector2(0.50f, 0.05f), new Vector2(0.92f, 0.95f), Vector2.zero, Vector2.zero);

            // Center VS Pill
            var vsBg = MakeImg("VsBadge", scoreRow.transform, new Color(0.05f, 0.05f, 0.05f, 0.82f));
            var vsR = vsBg.rectTransform;
            vsR.anchorMin = vsR.anchorMax = new Vector2(0.5f, 0.5f);
            vsR.sizeDelta = new Vector2(68f, 44f);
            var vsTxt = MakeText("VsText", vsBg.transform, "VS", 20, TextAnchor.MiddleCenter);
            vsTxt.fontStyle = FontStyle.Bold;
            vsTxt.color = new Color(0.78f, 0.82f, 0.90f, 1f);
            Stretch(vsTxt.rectTransform);

            // T Score Box (right)
            var tBox = MakeImg("TScoreBox", scoreRow.transform, new Color(0.30f, 0.09f, 0.09f, 0.80f));
            SetRect(tBox.rectTransform, new Vector2(0.57f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            var tStripe = MakeImg("TStripe", tBox.transform, TeamInfo.TerroristColor);
            SetRect(tStripe.rectTransform, new Vector2(0.975f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            matchOverTScore = MakeText("TValue", tBox.transform, "20", 54, TextAnchor.MiddleLeft);
            matchOverTScore.fontStyle = FontStyle.Bold;
            matchOverTScore.color = TeamInfo.TerroristColor;
            SetRect(matchOverTScore.rectTransform, new Vector2(0.08f, 0.05f), new Vector2(0.50f, 0.95f), Vector2.zero, Vector2.zero);
            var tLbl = MakeText("TLabel", tBox.transform, "TERRORISTS", 20, TextAnchor.MiddleRight);
            tLbl.fontStyle = FontStyle.Bold;
            tLbl.color = new Color(1f, 0.76f, 0.74f, 1f);
            SetRect(tLbl.rectTransform, new Vector2(0.42f, 0.10f), new Vector2(0.92f, 0.90f), Vector2.zero, Vector2.zero);

            // Your Stats Section Label
            var statsHdr = MakeText("StatsHeader", card.transform, "YOUR COMBAT PERFORMANCE", 15, TextAnchor.MiddleCenter);
            statsHdr.fontStyle = FontStyle.Bold;
            statsHdr.color = new Color(0.56f, 0.62f, 0.72f, 1f);
            SetRect(statsHdr.rectTransform, new Vector2(0.06f, 0.365f), new Vector2(0.94f, 0.415f), Vector2.zero, Vector2.zero);

            // 3 Stat Cards: KILLS | DEATHS | K/D RATIO
            Text MakeStatCard(string name, float minX, float maxX, string label, Color valueColor)
            {
                var box = MakeImg(name, card.transform, new Color(0.04f, 0.04f, 0.04f, 0.78f));
                SetRect(box.rectTransform, new Vector2(minX, 0.21f), new Vector2(maxX, 0.355f), Vector2.zero, Vector2.zero);
                var topLine = MakeImg("Line", box.transform, new Color(valueColor.r, valueColor.g, valueColor.b, 0.65f));
                SetRect(topLine.rectTransform, new Vector2(0f, 0.93f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

                var val = MakeText("Value", box.transform, "0", 40, TextAnchor.MiddleCenter);
                val.fontStyle = FontStyle.Bold;
                val.color = valueColor;
                SetRect(val.rectTransform, new Vector2(0.05f, 0.34f), new Vector2(0.95f, 0.90f), Vector2.zero, Vector2.zero);

                var lbl = MakeText("Label", box.transform, label, 15, TextAnchor.MiddleCenter);
                lbl.fontStyle = FontStyle.Bold;
                lbl.color = new Color(0.66f, 0.72f, 0.80f, 1f);
                SetRect(lbl.rectTransform, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.34f), Vector2.zero, Vector2.zero);
                return val;
            }

            matchOverKillsVal  = MakeStatCard("StatKills",  0.06f, 0.48f, "KILLS",  new Color(0.32f, 0.92f, 0.56f, 1f));
            matchOverDeathsVal = MakeStatCard("StatDeaths", 0.52f, 0.94f, "DEATHS", new Color(1.00f, 0.44f, 0.42f, 1f));
            matchOverKdVal     = null;

            // Stylized tactical button with pulsing outer glow border, top glossy highlight, hover/press juice & best-fit text
            var borderImg = MakeImg("PlayAgainBtnBorder", card.transform, new Color(0.40f, 0.78f, 1f, 0.85f));
            var bdr = borderImg.rectTransform;
            bdr.anchorMin = bdr.anchorMax = new Vector2(0.5f, 0.105f);
            bdr.sizeDelta = new Vector2(620f, 76f);

            var btnShadow = borderImg.gameObject.AddComponent<Shadow>();
            btnShadow.effectColor = new Color(0f, 0.25f, 0.65f, 0.55f);
            btnShadow.effectDistance = new Vector2(0f, -6f);

            var btnImg = MakeImg("PlayAgainBtn", borderImg.transform, new Color(0.11f, 0.44f, 0.86f, 1f));
            btnImg.raycastTarget = true;
            SetRect(btnImg.rectTransform, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            // Top glossy accent bar
            var gloss = MakeImg("TopGloss", btnImg.transform, new Color(1f, 1f, 1f, 0.16f));
            SetRect(gloss.rectTransform, new Vector2(0f, 0.55f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

            var btn = btnImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = btnImg;
            btn.transition = Selectable.Transition.None; // handled smoothly by MatchOverButtonJuice in unscaled time
            btn.onClick.AddListener(() => DominationGameManager.Instance?.LoadNextMap());

            var juice = borderImg.gameObject.AddComponent<MatchOverButtonJuice>();
            juice.fillImage = btnImg;
            juice.borderImage = borderImg;
            // Forward pointer events from inner button to juice on border
            var trigger = btnImg.gameObject.AddComponent<EventTrigger>();
            void AddEvt(EventTriggerType type, UnityEngine.Events.UnityAction<BaseEventData> cb)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(cb);
                trigger.triggers.Add(entry);
            }
            AddEvt(EventTriggerType.PointerEnter, d => juice.OnPointerEnter((PointerEventData)d));
            AddEvt(EventTriggerType.PointerExit,  d => juice.OnPointerExit((PointerEventData)d));
            AddEvt(EventTriggerType.PointerDown,  d => juice.OnPointerDown((PointerEventData)d));
            AddEvt(EventTriggerType.PointerUp,    d => juice.OnPointerUp((PointerEventData)d));

            matchOverButtonLabel = MakeText("Label", btnImg.transform, "NEXT MAP   [ENTER]", 26, TextAnchor.MiddleCenter);
            matchOverButtonLabel.fontStyle = FontStyle.Bold;
            matchOverButtonLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            matchOverButtonLabel.verticalOverflow = VerticalWrapMode.Truncate;
            matchOverButtonLabel.resizeTextForBestFit = true;
            matchOverButtonLabel.resizeTextMinSize = 16;
            matchOverButtonLabel.resizeTextMaxSize = 26;
            SetRect(matchOverButtonLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(28f, 8f), new Vector2(-28f, -8f));

            var txtShadow = matchOverButtonLabel.gameObject.AddComponent<Shadow>();
            txtShadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            txtShadow.effectDistance = new Vector2(2f, -2f);

            matchOverRoot.SetActive(false);
        }

        static Image MakeImg(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text MakeText(string name, Transform parent, string text, int size, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text;
            t.fontSize = size;
            t.color = Color.white;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        static void SetRect(RectTransform r, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            r.anchorMin = min;
            r.anchorMax = max;
            r.offsetMin = offsetMin;
            r.offsetMax = offsetMax;
        }
    }
}
