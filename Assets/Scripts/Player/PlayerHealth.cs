using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Player HP (100). Enemies hurt it through KnightAnimationEvents, explosions through ExplosionBlast.
/// Shows a red health bar (no text) and a red flash when hit. At 0 HP the game freezes, the screen fades to black
/// and a 'YOU DIED' screen with a NEW GAME button appears; the button reloads the scene.
/// The HUD objects are built once with the 'Build HUD' context menu; if they are missing they are created at runtime.
/// </summary>
[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    public static PlayerHealth Instance { get; private set; }

    public float maxHealth = 100f;
    public float fadeToBlackTime = 0.8f;

    [Header("Regeneration")]
    public float regenDelay = 5f;
    public float regenPerSecond = 8f;

    [Header("HUD")]
    public RectTransform healthFill;
    public Image damageFlash;
    public CanvasGroup deathScreen;
    public Button newGameButton;

    public float Health { get; private set; }
    public bool IsDead { get; private set; }

    float flash;
    float lastDamageTime = -999f;

    void Awake()
    {
        Instance = this;
        Health = maxHealth;
        // DominationHUD + PlayerCombatant already provide the modern SWAT HP bar & death screen;
        // skip building/showing the legacy top-left red HealthHUD bar!
        if (GetComponent<DominationFPS.PlayerCombatant>() != null ||
            FindFirstObjectByType<DominationFPS.DominationGameManager>() != null)
        {
            if (healthFill != null && healthFill.root != null)
                healthFill.root.gameObject.SetActive(false);
            var oldHud = GameObject.Find("HealthHUD");
            if (oldHud != null) oldHud.SetActive(false);
            enabled = false;
            return;
        }
        if (healthFill == null || damageFlash == null || deathScreen == null || newGameButton == null) BuildHud();
        newGameButton.onClick.RemoveAllListeners();
        newGameButton.onClick.AddListener(NewGame);
        UpdateBar();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        lastDamageTime = Time.time;
        Health = Mathf.Max(0f, Health - amount);
        flash = Mathf.Clamp01(0.25f + amount / maxHealth);
        UpdateBar();
        if (Health <= 0f) Die();
    }

    void Die()
    {
        IsDead = true;
        foreach (var mb in GetComponents<MonoBehaviour>())
            if (mb != null && mb.GetType().Name == "Movement") mb.enabled = false;
        var ch = GetComponentInChildren<InfimaGames.LowPolyShooterPack.Character>();
        if (ch != null) ch.SetCursorLocked(false);          // free the cursor and block shooting / looking
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        Time.timeScale = 0f;                                 // freeze the world behind the death screen
    }

    /// <summary>Restarts the game by reloading the current scene.</summary>
    public void NewGame()
    {
        Time.timeScale = 1f;
        var s = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        if (s.buildIndex < 0)   // scene not in Build Settings: still works in the editor
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(s.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        SceneManager.LoadScene(Mathf.Max(0, s.buildIndex));
    }

    void Update()
    {
        if (!IsDead && Health < maxHealth && Time.time - lastDamageTime >= regenDelay)
        {
            Health = Mathf.Min(maxHealth, Health + regenPerSecond * Time.deltaTime);
            UpdateBar();
        }

        float dt = Time.unscaledDeltaTime;
        flash = Mathf.MoveTowards(flash, 0f, 2.2f * dt);
        if (damageFlash != null) { var c = damageFlash.color; c.a = IsDead ? 0f : flash * 0.55f; damageFlash.color = c; }

        if (deathScreen != null)
        {
            float target = IsDead ? 1f : 0f;
            deathScreen.alpha = Mathf.MoveTowards(deathScreen.alpha, target, dt / Mathf.Max(0.05f, fadeToBlackTime));
            bool ready = deathScreen.alpha > 0.95f;
            deathScreen.blocksRaycasts = ready; deathScreen.interactable = ready;
        }
    }

    void UpdateBar()
    {
        if (healthFill != null) healthFill.anchorMax = new Vector2(Mathf.Clamp01(Health / maxHealth), 1f);
    }

    // ---------------- HUD ----------------
    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>(); img.color = color; img.raycastTarget = false;
        return img;
    }

    static Text NewText(string name, Transform parent, string text, int size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.text = text; t.fontSize = size; t.color = Color.white; t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform r, float inset = 0f)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
    }

    [ContextMenu("Build HUD")]
    public void BuildHud()
    {
        var old = GameObject.Find("HealthHUD");
        if (old != null) { if (Application.isPlaying) Destroy(old); else DestroyImmediate(old); }

        var root = new GameObject("HealthHUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 0.5f;

        // red bar, top left
        var frame = NewImage("Health Frame", root.transform, new Color(0f, 0f, 0f, 0.85f));
        var fr = frame.rectTransform; fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0f, 1f);
        fr.anchoredPosition = new Vector2(24f, -24f); fr.sizeDelta = new Vector2(448f, 34f);
        var back = NewImage("Health Back", frame.transform, new Color(0.18f, 0.02f, 0.02f, 1f)); Stretch(back.rectTransform, 4f);
        var fill = NewImage("Health Fill", back.transform, new Color(0.86f, 0.08f, 0.08f, 1f)); Stretch(fill.rectTransform);
        healthFill = fill.rectTransform;

        damageFlash = NewImage("Damage Flash", root.transform, new Color(0.9f, 0f, 0f, 0f)); Stretch(damageFlash.rectTransform);

        // YOU DIED screen: black, big title, NEW GAME button
        var screen = NewImage("Death Screen", root.transform, Color.black);
        screen.raycastTarget = true;                         // swallow clicks while it is visible
        Stretch(screen.rectTransform);
        deathScreen = screen.gameObject.AddComponent<CanvasGroup>();
        deathScreen.alpha = 0f; deathScreen.blocksRaycasts = false; deathScreen.interactable = false;

        var title = NewText("Title", screen.transform, "YOU  DIED", 150);
        var tr = title.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.56f); tr.sizeDelta = new Vector2(1400f, 220f);

        var btnImg = NewImage("New Game Button", screen.transform, new Color(0.07f, 0.07f, 0.07f, 1f));
        btnImg.raycastTarget = true;
        var br = btnImg.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0.5f, 0.2f); br.sizeDelta = new Vector2(520f, 92f);
        newGameButton = btnImg.gameObject.AddComponent<Button>();
        newGameButton.targetGraphic = btnImg;
        var cols = newGameButton.colors;
        cols.normalColor = new Color(0.07f, 0.07f, 0.07f, 1f); cols.highlightedColor = new Color(0.2f, 0.2f, 0.2f, 1f);
        cols.pressedColor = new Color(0.35f, 0.35f, 0.35f, 1f); cols.selectedColor = cols.normalColor; cols.colorMultiplier = 1f;
        newGameButton.colors = cols;
        var label = NewText("Label", btnImg.transform, "NEW GAME", 56);
        Stretch(label.rectTransform);
        UpdateBar();
    }

    void Start()
    {
        // the New Game button needs an EventSystem (with the new Input System module)
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }
}
