using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DominationFPS
{
    /// <summary>
    /// Orchestrates Counter-Strike style Domination match:
    /// - Two teams: Counter-Terrorist (Player + SWAT allies) vs Terrorist (Enemies).
    /// - Capture points (A, B, C) allow the owning team to spawn there.
    /// - First team to reach targetKills wins the match!
    /// </summary>
    [Serializable]
    public struct BotWeaponLoadout
    {
        public string weaponName;
        public GameObject weaponPrefab;
        public float fireRate;
        public float bulletDamage;
        public float spreadAngleDeg;
        public int pelletsPerShot;
        public int magSize;
        public float engageDistance;
        public float reloadTime;
        public bool heavySound;
    }

    /// <summary>
    /// Persistent player settings shared across all 4 maps (saved via PlayerPrefs).
    /// </summary>
    public static class GameSettings
    {
        const string KeyTargetKills = "FPS_TargetKills";
        const string KeyVolume      = "FPS_MasterVolume";
        const string KeySens        = "FPS_MouseSens";
        const string KeyFov         = "FPS_FOV";

        public const int MinTargetKills = 10;
        public const int MaxTargetKills = 1000;

        public static int TargetKills
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(KeyTargetKills, 30), MinTargetKills, MaxTargetKills);
            set { PlayerPrefs.SetInt(KeyTargetKills, Mathf.Clamp(value, MinTargetKills, MaxTargetKills)); PlayerPrefs.Save(); }
        }

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(KeyVolume, 1f));
            set { PlayerPrefs.SetFloat(KeyVolume, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        public static float MouseSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(KeySens, 1f), 0.2f, 3.0f);
            set { PlayerPrefs.SetFloat(KeySens, Mathf.Clamp(value, 0.2f, 3.0f)); PlayerPrefs.Save(); }
        }

        public static float FieldOfView
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(KeyFov, 75f), 60f, 100f);
            set { PlayerPrefs.SetFloat(KeyFov, Mathf.Clamp(value, 60f, 100f)); PlayerPrefs.Save(); }
        }

        public static void ApplyAll(DominationGameManager gm = null)
        {
            AudioListener.volume = MasterVolume;

            if (gm == null) gm = DominationGameManager.Instance;
            if (gm != null)
                gm.ApplyTargetKills(TargetKills);

            // Apply mouse sensitivity to Infima Games CameraLook
            var camLook = UnityEngine.Object.FindAnyObjectByType<InfimaGames.LowPolyShooterPack.CameraLook>(FindObjectsInactive.Include);
            if (camLook != null)
            {
                var fSens = typeof(InfimaGames.LowPolyShooterPack.CameraLook).GetField(
                    "sensitivity",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (fSens != null)
                {
                    float s = MouseSensitivity;
                    fSens.SetValue(camLook, new Vector2(s, s));
                }
            }

            // Apply FOV to main world camera (skip FP weapon camera & PiP scope camera)
            var mainCam = Camera.main;
            if (mainCam != null)
                mainCam.fieldOfView = FieldOfView;
        }
    }

    public enum ShopItemKind { PrimaryWeapon, PistolAmmo, Grenade }

    [Serializable]
    public struct ShopWeaponItem
    {
        public string displayName;
        public string category;
        public int price;
        public int ammoRefillPrice;
        public int inventoryIndex; // weapon inventory index OR grenade index (0=RGD-5, 1=Flash, 2=Smoke)
        public ShopItemKind kind;
        public string iconResource;
    }

    public class DominationGameManager : MonoBehaviour
    {
        public static DominationGameManager Instance { get; private set; }

        [Header("Match Rules")]
        public int targetKills = 30;
        public int ctBotCount = 4;      // + 1 player = 5v5
        public int tBotCount = 5;
        public float botRespawnDelay = 4.5f;
        public float playerRespawnDelay = 3.8f;

        [Header("Prefabs (from model_enemy)")]
        public GameObject[] ctBotPrefabs;
        public GameObject[] tBotPrefabs;

        [Header("Bot Weapon Variety")]
        public BotWeaponLoadout[] ctWeaponPool;
        public BotWeaponLoadout[] tWeaponPool;

        [Header("Bot Impact VFX")]
        public GameObject botImpactVfxPrefab;

        [Header("Bot Tactical Grenades")]
        public GameObject botRgd5Prefab;
        public GameObject botFlashPrefab;
        public GameObject botSmokePrefab;
        public GameObject botExplosionVfxPrefab;

        [Header("Map Zones")]
        public DominationPoint ctBase;
        public DominationPoint tBase;
        public List<DominationPoint> capturePoints = new List<DominationPoint>();

        public const int KillRewardMoney = 50;
        public const int AdRewardMoney = 100;

        public static readonly ShopWeaponItem[] ShopCatalog =
        {
            // Row 1: Weapons (exact requested prices; already-owned guns let you buy Ammo Refill!)
            new ShopWeaponItem { displayName = "M1911",       category = "PISTOL / AMMO",  price = 30,  ammoRefillPrice = 30, inventoryIndex = 2, kind = ShopItemKind.PistolAmmo,    iconResource = "WeaponIcons/T_UI_WEP_M1911" },
            new ShopWeaponItem { displayName = "AK-74",       category = "ASSAULT RIFLE",  price = 150, ammoRefillPrice = 50, inventoryIndex = 0, kind = ShopItemKind.PrimaryWeapon, iconResource = "WeaponIcons/T_UI_WEP_AK74" },
            new ShopWeaponItem { displayName = "M4_8",        category = "CARBINE RIFLE",  price = 250, ammoRefillPrice = 50, inventoryIndex = 3, kind = ShopItemKind.PrimaryWeapon, iconResource = "WeaponIcons/T_UI_WEP_M4_8" },
            new ShopWeaponItem { displayName = "M249",        category = "MACHINE GUN",    price = 370, ammoRefillPrice = 50, inventoryIndex = 5, kind = ShopItemKind.PrimaryWeapon, iconResource = "WeaponIcons/T_UI_WEP_M249" },
            new ShopWeaponItem { displayName = "M107 SNIPER", category = "SNIPER RIFLE",   price = 450, ammoRefillPrice = 50, inventoryIndex = 4, kind = ShopItemKind.PrimaryWeapon, iconResource = "WeaponIcons/T_UI_WEP_M107" },

            // Row 2: Tactical Grenades ($50 each)
            new ShopWeaponItem { displayName = "RGD-5",       category = "FRAG GRENADE",   price = 50,  ammoRefillPrice = 50, inventoryIndex = 0, kind = ShopItemKind.Grenade,       iconResource = "T_UI_GRENADE_RGD5" },
            new ShopWeaponItem { displayName = "FLASH",       category = "FLASHBANG",      price = 50,  ammoRefillPrice = 50, inventoryIndex = 1, kind = ShopItemKind.Grenade,       iconResource = "T_UI_GRENADE_FLASH" },
            new ShopWeaponItem { displayName = "SMOKE",       category = "SMOKE GRENADE",  price = 50,  ammoRefillPrice = 50, inventoryIndex = 2, kind = ShopItemKind.Grenade,       iconResource = "T_UI_GRENADE_SMOKE" }
        };

        public int CtKills { get; private set; }
        public int TKills { get; private set; }
        public int PlayerKills { get; private set; }
        public int PlayerDeaths { get; private set; }
        public int PlayerMoney { get; private set; }
        public int PlayerPrimaryInventoryIndex { get; private set; } = -1;
        public bool PlayerWaitingToDeploy { get; private set; }
        public float PlayerRespawnReadyTime { get; private set; }
        public bool MatchOver { get; private set; }
        public bool TeamSelected { get; private set; }
        public bool IsPaused { get; private set; }
        public Team PlayerTeam { get; private set; } = Team.CounterTerrorist;
        public Team WinningTeam { get; private set; } = Team.Neutral;

        public readonly List<ICombatant> AllCombatants = new List<ICombatant>();
        public readonly List<KillFeedEntry> KillFeed = new List<KillFeedEntry>();

        public event Action OnScoreChanged;
        public event Action OnEconomyChanged;
        public event Action<KillFeedEntry> OnKillFeedAdded;
        public event Action<DominationPoint, Team, Team> OnPointChanged;
        public event Action<Team> OnMatchOver;

        PlayerCombatant player;
        GameObject botPistolPrefab;
        int ctBotBank;
        int tBotBank;

        static readonly string[] CtCallsigns =
        {
            "Ghost", "Viper", "Soap", "Price", "Frost", "Hawk", "Nomad", "Echo",
            "Striker", "Titan", "Raptor", "Blaze", "Kestrel", "Apex", "Falcon", "Ranger",
            "Spectre", "Orion", "Delta", "Warden"
        };

        static readonly string[] TCallsigns =
        {
            "Kobra", "Jackal", "Venom", "Scorpion", "Wolf", "Bane", "Dagger", "Raven",
            "Phantom", "Rogue", "Kraken", "Wraith", "Fury", "Vortex", "Reaper", "Mantis",
            "Shadow", "Vulture", "Havoc", "Onyx"
        };

        string PickRandomBotName(Team team)
        {
            string[] pool = team == Team.CounterTerrorist ? CtCallsigns : TCallsigns;
            var used = new HashSet<string>();
            for (int i = 0; i < AllCombatants.Count; i++)
            {
                if (AllCombatants[i] != null && AllCombatants[i].IsAlive)
                    used.Add(AllCombatants[i].DisplayName);
            }

            var available = new List<string>(pool.Length);
            for (int i = 0; i < pool.Length; i++)
                if (!used.Contains(pool[i])) available.Add(pool[i]);

            if (available.Count > 0)
                return available[UnityEngine.Random.Range(0, available.Count)];

            return pool[UnityEngine.Random.Range(0, pool.Length)];
        }

        void Awake()
        {
            Instance = this;
            targetKills = GameSettings.TargetKills;
            botPistolPrefab = Resources.Load<GameObject>("Bot_M1911");
            if (botImpactVfxPrefab != null)
                BulletHoleManager.SetImpactVfxPrefab(botImpactVfxPrefab);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
                AudioListener.pause = false;
            }
        }

        void Start()
        {
            player = FindAnyObjectByType<PlayerCombatant>();

            // Collect home bases if not wired (capture points disabled for Team Deathmatch)
            capturePoints.Clear();
            var found = FindObjectsByType<DominationPoint>(FindObjectsSortMode.None);
            foreach (var p in found)
            {
                if (p.isHomeBase)
                {
                    if (p.initialOwner == Team.CounterTerrorist && ctBase == null) ctBase = p;
                    else if (p.initialOwner == Team.Terrorist && tBase == null) tBase = p;
                }
            }

            // Freeze world & player until the player chooses Counter-Terrorist or Terrorist
            TeamSelected = false;
            if (player != null)
            {
                player.SetControlLocked(true, true);
                var camLook = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.CameraLook>(true);
                if (camLook != null) camLook.enabled = false;
                var grenCtrl = player.GetComponent<PlayerGrenadeController>();
                if (grenCtrl != null) grenCtrl.enabled = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;

            if (DominationHUD.Instance != null)
                DominationHUD.Instance.ShowTeamSelector();

            GameSettings.ApplyAll(this);
            OnScoreChanged?.Invoke();
        }

        public void ApplyTargetKills(int newGoal)
        {
            targetKills = Mathf.Clamp(newGoal, GameSettings.MinTargetKills, GameSettings.MaxTargetKills);
            OnScoreChanged?.Invoke();
        }

        public void SetPaused(bool paused)
        {
            if (MatchOver || !TeamSelected) return;
            IsPaused = paused;

            if (player != null)
            {
                player.SetControlLocked(paused, paused);
                var camLook = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.CameraLook>(true);
                if (camLook != null) camLook.enabled = !paused;
                var grenCtrl = player.GetComponent<PlayerGrenadeController>();
                if (grenCtrl != null) grenCtrl.enabled = !paused;
            }

            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
        }

        public void StartFreshGameFromMainMenu()
        {
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;

            string firstPath = MapRotationPaths[0];
            int buildIdx = UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(firstPath);
#if UNITY_EDITOR
            if (buildIdx < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                    firstPath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                return;
            }
#endif
            UnityEngine.SceneManagement.SceneManager.LoadScene(buildIdx);
        }

        public DominationPoint GetPlayerHomeBase()
        {
            return PlayerTeam == Team.Terrorist ? tBase : ctBase;
        }

        public void SelectPlayerTeam(Team chosenTeam)
        {
            if (TeamSelected || MatchOver) return;
            if (chosenTeam != Team.CounterTerrorist && chosenTeam != Team.Terrorist)
                chosenTeam = Team.CounterTerrorist;

            PlayerTeam = chosenTeam;
            TeamSelected = true;

            if (player != null)
            {
                player.SetTeam(chosenTeam);
                var camLook = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.CameraLook>(true);
                if (camLook != null) camLook.enabled = true;
                var grenCtrl = player.GetComponent<PlayerGrenadeController>();
                if (grenCtrl != null) grenCtrl.enabled = true;
            }

            Time.timeScale = 1f;
            AudioListener.pause = false;

            // Keep 5v5 balanced regardless of which team the player picks
            int teamSize = Mathf.Max(ctBotCount + 1, tBotCount);
            int spawnCt = chosenTeam == Team.CounterTerrorist ? Mathf.Max(0, teamSize - 1) : teamSize;
            int spawnT  = chosenTeam == Team.Terrorist ? Mathf.Max(0, teamSize - 1) : teamSize;

            for (int i = 0; i < spawnCt; i++)
                SpawnBot(Team.CounterTerrorist, i);

            for (int i = 0; i < spawnT; i++)
                SpawnBot(Team.Terrorist, i);

            if (player != null)
                DeployPlayerAt(GetPlayerHomeBase());

            if (DominationHUD.Instance != null)
            {
                DominationHUD.Instance.CloseTeamSelector();
                DominationHUD.Instance.RefreshPlayerTeamTag();
            }

            OnScoreChanged?.Invoke();
        }

        public void RegisterCombatant(ICombatant c)
        {
            if (c != null && !AllCombatants.Contains(c))
                AllCombatants.Add(c);
        }

        public void UnregisterCombatant(ICombatant c)
        {
            if (c != null)
                AllCombatants.Remove(c);
        }

        public List<DominationPoint> GetSpawnablePoints(Team team)
        {
            var result = new List<DominationPoint>();
            if (team == Team.CounterTerrorist && ctBase != null) result.Add(ctBase);
            if (team == Team.Terrorist && tBase != null) result.Add(tBase);
            return result;
        }

        public DominationPoint PickBotSpawnPoint(Team team)
        {
            return team == Team.CounterTerrorist ? ctBase : tBase;
        }

        public void SpawnBot(Team team, int slotIndex = 0)
        {
            if (MatchOver) return;

            GameObject[] pool = team == Team.CounterTerrorist ? ctBotPrefabs : tBotPrefabs;
            if (pool == null || pool.Length == 0) return;

            GameObject prefab = pool[slotIndex % pool.Length];
            if (prefab == null) return;

            DominationPoint spawnPt = PickBotSpawnPoint(team);
            Vector3 pos = spawnPt != null ? spawnPt.GetSafeSpawnPosition() : Vector3.zero;
            DominationPoint enemyBase = team == Team.CounterTerrorist ? tBase : ctBase;
            Vector3 lookTarget = enemyBase != null ? enemyBase.transform.position : new Vector3(10f, 0f, 15f);
            Vector3 dir = lookTarget - pos; dir.y = 0f;
            Quaternion rot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir) : Quaternion.identity;

            var go = Instantiate(prefab, pos, rot);
            var bot = go.GetComponent<SoldierBot>();
            if (bot != null)
            {
                bot.team = team;
                bot.displayName = PickRandomBotName(team);
                bot.weaponName = team == Team.CounterTerrorist ? "M4A1" : "AK-74";

                // Economy & 2-weapon loadout for bots: start with M1911 Pistol, upgrade to a Primary once team earns $50+/kill
                int teamBank = team == Team.CounterTerrorist ? ctBotBank : tBotBank;
                BotWeaponLoadout[] wepPool = team == Team.CounterTerrorist ? ctWeaponPool : tWeaponPool;
                bool canAffordPrimary = teamBank >= 50 && wepPool != null && wepPool.Length > 0;

                if (!canAffordPrimary && botPistolPrefab != null)
                {
                    bot.weaponName = "M1911";
                    bot.fireRate = 3.2f;
                    bot.bulletDamage = 15f;
                    bot.spreadAngleDeg = 2.6f;
                    bot.pelletsPerShot = 1;
                    bot.magSize = 12;
                    bot.engageDistance = 28f;
                    bot.reloadTime = 1.6f;
                    var rig = go.GetComponentInChildren<BotWeaponRig>();
                    if (rig != null)
                    {
                        rig.weaponPrefab = botPistolPrefab;
                        rig.isTerroristWeapon = false;
                    }
                }
                else if (wepPool != null && wepPool.Length > 0)
                {
                    // Spend $50 from bot team bank to equip a bought primary weapon
                    if (team == Team.CounterTerrorist) ctBotBank = Mathf.Max(0, ctBotBank - 50);
                    else tBotBank = Mathf.Max(0, tBotBank - 50);

                    int idx = (slotIndex + UnityEngine.Random.Range(0, wepPool.Length)) % wepPool.Length;
                    var loadout = wepPool[idx];
                    if (loadout.weaponPrefab != null)
                    {
                        bot.weaponName = loadout.weaponName;
                        bot.fireRate = loadout.fireRate;
                        bot.bulletDamage = loadout.bulletDamage;
                        bot.spreadAngleDeg = loadout.spreadAngleDeg;
                        bot.pelletsPerShot = Mathf.Max(1, loadout.pelletsPerShot);
                        bot.magSize = Mathf.Max(4, loadout.magSize);
                        bot.engageDistance = loadout.engageDistance;
                        bot.reloadTime = loadout.reloadTime;

                        var rig = go.GetComponentInChildren<BotWeaponRig>();
                        if (rig != null)
                        {
                            rig.weaponPrefab = loadout.weaponPrefab;
                            rig.isTerroristWeapon = loadout.heavySound;
                        }
                    }
                }

                bot.InitializeBot(slotIndex);
            }
        }

        public void ReportKill(Team killerTeam, string killerName, Team victimTeam, string victimName, string weaponName, bool isHeadshot, bool killerIsPlayer, bool victimIsPlayer)
        {
            if (MatchOver) return;

            if (killerTeam == Team.CounterTerrorist) CtKills++;
            else if (killerTeam == Team.Terrorist) TKills++;

            if (killerIsPlayer)
            {
                PlayerKills++;
                PlayerMoney += KillRewardMoney;
                OnEconomyChanged?.Invoke();
            }
            else
            {
                if (killerTeam == Team.CounterTerrorist) ctBotBank += KillRewardMoney;
                else if (killerTeam == Team.Terrorist) tBotBank += KillRewardMoney;
            }
            if (victimIsPlayer) PlayerDeaths++;

            var entry = new KillFeedEntry
            {
                KillerTeam = killerTeam,
                KillerName = string.IsNullOrEmpty(killerName) ? TeamInfo.GetShortName(killerTeam) : killerName,
                VictimTeam = victimTeam,
                VictimName = string.IsNullOrEmpty(victimName) ? TeamInfo.GetShortName(victimTeam) : victimName,
                WeaponName = string.IsNullOrEmpty(weaponName) ? "Rifle" : weaponName,
                IsHeadshot = isHeadshot,
                Timestamp = Time.time
            };

            KillFeed.Add(entry);
            if (KillFeed.Count > 6) KillFeed.RemoveAt(0);

            OnKillFeedAdded?.Invoke(entry);
            OnScoreChanged?.Invoke();

            // Check Kill-Goal Win Condition!
            if (CtKills >= targetKills)
            {
                EndMatch(Team.CounterTerrorist);
                return;
            }
            if (TKills >= targetKills)
            {
                EndMatch(Team.Terrorist);
                return;
            }

            // Queue respawn
            if (victimIsPlayer)
            {
                StartCoroutine(OpenPlayerSpawnSelectorAfterDelay(killerName, weaponName));
            }
            else
            {
                StartCoroutine(RespawnBotAfterDelay(victimTeam));
            }
        }

        IEnumerator RespawnBotAfterDelay(Team team)
        {
            yield return new WaitForSeconds(botRespawnDelay);
            if (!MatchOver)
                SpawnBot(team, UnityEngine.Random.Range(0, 100));
        }

        public void GrantAdReward()
        {
            PlayerMoney += AdRewardMoney;
            OnEconomyChanged?.Invoke();
        }

        public bool TryBuyShopWeapon(int shopIdx)
        {
            if (shopIdx < 0 || shopIdx >= ShopCatalog.Length) return false;
            var item = ShopCatalog[shopIdx];

            if (item.kind == ShopItemKind.Grenade)
            {
                if (PlayerMoney < item.price) return false;
                var gren = player != null ? player.GetComponent<PlayerGrenadeController>() : null;
                if (gren == null || gren.GetGrenadeCount(item.inventoryIndex) >= 9) return false;
                PlayerMoney -= item.price;
                gren.AddGrenade(item.inventoryIndex, 1);
                OnEconomyChanged?.Invoke();
                return true;
            }

            if (item.kind == ShopItemKind.PistolAmmo)
            {
                if (PlayerMoney < item.price) return false;
                PlayerMoney -= item.price;
                AddPlayerWeaponAmmo(item.inventoryIndex);
                OnEconomyChanged?.Invoke();
                return true;
            }

            // Primary weapon: if already equipped, buy stackable unlimited Ammo; otherwise buy & equip weapon!
            bool alreadyEquipped = PlayerPrimaryInventoryIndex == item.inventoryIndex;
            int cost = alreadyEquipped ? item.ammoRefillPrice : item.price;
            if (PlayerMoney < cost) return false;

            PlayerMoney -= cost;
            if (!alreadyEquipped)
            {
                PlayerPrimaryInventoryIndex = item.inventoryIndex;
                ApplyPlayerPrimaryWeapon(item.inventoryIndex);
                RefillPlayerWeaponAmmo(item.inventoryIndex);
            }
            else
            {
                AddPlayerWeaponAmmo(item.inventoryIndex);
            }
            OnEconomyChanged?.Invoke();
            return true;
        }

        public void AddPlayerWeaponAmmo(int inventoryIdx)
        {
            if (player == null || inventoryIdx < 0) return;
            var inv = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Inventory>(true);
            if (inv == null || inventoryIdx >= inv.transform.childCount) return;
            var wep = inv.transform.GetChild(inventoryIdx).GetComponent<InfimaGames.LowPolyShooterPack.Weapon>();
            if (wep != null) wep.AddReserveAmmo();
        }

        public void RefillPlayerWeaponAmmo(int inventoryIdx)
        {
            if (player == null || inventoryIdx < 0) return;
            var inv = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Inventory>(true);
            if (inv == null || inventoryIdx >= inv.transform.childCount) return;
            var wep = inv.transform.GetChild(inventoryIdx).GetComponent<InfimaGames.LowPolyShooterPack.Weapon>();
            if (wep != null) wep.RefillFullAmmo();
        }

        public int GetPlayerWeaponTotalAmmo(int inventoryIdx)
        {
            if (player == null || inventoryIdx < 0) return 0;
            var inv = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Inventory>(true);
            if (inv == null || inventoryIdx >= inv.transform.childCount) return 0;
            var wep = inv.transform.GetChild(inventoryIdx).GetComponent<InfimaGames.LowPolyShooterPack.Weapon>();
            if (wep == null) return 0;
            return wep.GetAmmunitionCurrent() + wep.GetReserveAmmo();
        }

        public int GetPlayerGrenadeCount(int grenadeIdx)
        {
            var gren = player != null ? player.GetComponent<PlayerGrenadeController>() : null;
            return gren != null ? gren.GetGrenadeCount(grenadeIdx) : 0;
        }

        void ApplyPlayerPrimaryWeapon(int inventoryIdx)
        {
            if (player == null || inventoryIdx < 0) return;
            var inv = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Inventory>(true);
            if (inv == null) return;

            inv.SetPrimaryWeaponIndex(inventoryIdx);
            inv.Equip(inventoryIdx);

            // Sync Character.equippedWeapon & Animator via RefreshWeaponSetup
            var ch = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.Character>(true);
            if (ch != null)
            {
                var m = typeof(InfimaGames.LowPolyShooterPack.Character).GetMethod(
                    "RefreshWeaponSetup",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                m?.Invoke(ch, null);
            }
        }

        IEnumerator OpenPlayerSpawnSelectorAfterDelay(string killerName, string weaponName)
        {
            PlayerWaitingToDeploy = true;
            PlayerRespawnReadyTime = Time.time + playerRespawnDelay;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (DominationHUD.Instance != null)
                DominationHUD.Instance.OpenDeathShop(killerName, weaponName, playerRespawnDelay);

            yield return null;
        }

        public void ConfirmPlayerDeployFromShop()
        {
            if (MatchOver || !PlayerWaitingToDeploy) return;
            if (Time.time < PlayerRespawnReadyTime) return;

            PlayerWaitingToDeploy = false;
            if (DominationHUD.Instance != null)
                DominationHUD.Instance.CloseDeathShop();

            DeployPlayerAt(GetPlayerHomeBase());

            // Ensure newly purchased primary weapon is equipped right on respawn
            if (PlayerPrimaryInventoryIndex >= 0)
                ApplyPlayerPrimaryWeapon(PlayerPrimaryInventoryIndex);
        }

        public void DeployPlayerAt(DominationPoint point)
        {
            if (MatchOver || player == null) return;

            if (point == null)
                point = GetPlayerHomeBase();

            Vector3 spawnPos = point != null ? point.GetSafeSpawnPosition() : new Vector3(0f, 0.05f, -12f);
            DominationPoint enemyBase = PlayerTeam == Team.Terrorist ? ctBase : tBase;
            Vector3 mapCenter = enemyBase != null ? enemyBase.transform.position : new Vector3(10f, 0f, 15f);
            Vector3 look = mapCenter - spawnPos; look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;

            player.RespawnAt(spawnPos, rot);

            if (DominationHUD.Instance != null)
                DominationHUD.Instance.CloseSpawnSelector();
        }

        public void NotifyPointOwnerChanged(DominationPoint point, Team oldOwner, Team newOwner)
        {
            OnPointChanged?.Invoke(point, oldOwner, newOwner);
        }

        void EndMatch(Team winner)
        {
            MatchOver = true;
            WinningTeam = winner;

            if (player != null)
            {
                player.SetControlLocked(true, true);
                var camLook = player.GetComponentInChildren<InfimaGames.LowPolyShooterPack.CameraLook>(true);
                if (camLook != null) camLook.enabled = false;
                var grenCtrl = player.GetComponent<PlayerGrenadeController>();
                if (grenCtrl != null) grenCtrl.enabled = false;
            }

            // Freeze all bots, physics, animations, particles, and audio completely while on Match Over screen
            var bots = FindObjectsByType<SoldierBot>(FindObjectsSortMode.None);
            foreach (var b in bots)
            {
                if (b != null) b.enabled = false;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;

            OnMatchOver?.Invoke(winner);
            if (DominationHUD.Instance != null)
                DominationHUD.Instance.ShowMatchOver(winner);
        }

        public static readonly string[] MapRotationPaths =
        {
            "Assets/Scenes/LowPolyFPS_Lite_Map.unity",
            "Assets/DungeonModularPack/Scenes/DemoScene.unity",
            "Assets/Barking_Dog/3D Free Modular Kit/Test_Map.unity",
            "Assets/MarpaStudio/Scene/DemoScene.unity"
        };

        public static readonly string[] MapDisplayNames =
        {
            "DESERT VILLAGE",
            "DUNGEON",
            "SCI-FI BASE",
            "ARENA STADIUM"
        };

        public int GetCurrentMapIndex()
        {
            var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string curPath = active.path;
            for (int i = 0; i < MapRotationPaths.Length; i++)
            {
                if (!string.IsNullOrEmpty(curPath) &&
                    MapRotationPaths[i].Equals(curPath, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            if (active.buildIndex >= 0 && active.buildIndex < MapRotationPaths.Length)
                return active.buildIndex;
            return 0;
        }

        public string GetCurrentMapDisplayName()
        {
            return MapDisplayNames[GetCurrentMapIndex()];
        }

        public int GetNextMapIndex()
        {
            return (GetCurrentMapIndex() + 1) % MapRotationPaths.Length;
        }

        public string GetNextMapDisplayName()
        {
            return MapDisplayNames[GetNextMapIndex()];
        }

        public void LoadNextMap()
        {
            if (Y8AdsManager.Instance != null)
            {
                Y8AdsManager.Instance.ShowInterstitialIfEnabled(DoLoadNextMapImmediate);
                return;
            }
            DoLoadNextMapImmediate();
        }

        void DoLoadNextMapImmediate()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;

            int nextIdx = GetNextMapIndex();
            string nextPath = MapRotationPaths[nextIdx];
            int buildIdx = UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(nextPath);

#if UNITY_EDITOR
            if (buildIdx < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                    nextPath, new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
                return;
            }
#endif
            // Load by exact buildIndex so DungeonModularPack/DemoScene and MarpaStudio/DemoScene never collide!
            UnityEngine.SceneManagement.SceneManager.LoadScene(buildIdx);
        }

        public void RestartMatch()
        {
            LoadNextMap();
        }
    }
}
