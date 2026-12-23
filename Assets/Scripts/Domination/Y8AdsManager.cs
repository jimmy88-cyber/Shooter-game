using System;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace DominationFPS
{
    /// <summary>
    /// Official Y8 Minimal SDK 2.0 WebGL Ads Manager.
    /// - Game ID: 304549
    /// - App ID:  6b27c26cc2a9778a466f0358
    /// - Rewarded ads (+$100 in Shop) and Interstitial ("next" / "level-complete") ads between maps.
    /// - Automatically falls back to the local 3s simulated ad in Unity Editor / offline builds.
    /// </summary>
    public class Y8AdsManager : MonoBehaviour
    {
        public static Y8AdsManager Instance { get; private set; }

        [Header("Y8 Minimal SDK 2.0 Credentials")]
        public string y8AppId = "6b27c26cc2a9778a466f0358";
        public string y8GameId = "304549";

        [Tooltip("Show Y8 'next' midgame ad break when transitioning to the next map on WebGL.")]
        public bool showInterstitialBetweenMaps = true;

        Action pendingRewardedSuccess;
        Action<string> pendingRewardedFail;
        Action pendingInterstitialComplete;
        bool adInProgress;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void Y8_Init(string appId, string gameId, string receiverObjectName);

        [DllImport("__Internal")]
        private static extern int Y8_IsAdsAvailable();

        [DllImport("__Internal")]
        private static extern void Y8_ShowRewardedAd(string receiverObjectName);

        [DllImport("__Internal")]
        private static extern void Y8_ShowInterstitialAd(string receiverObjectName);
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureInstance()
        {
            if (Instance != null) return;
            var go = new GameObject("Y8AdsManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<Y8AdsManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                Y8_Init(y8AppId ?? "", y8GameId ?? "", gameObject.name);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Y8AdsManager] WebGL Y8_Init skipped: {e.Message}");
            }
#endif
        }

        /// <summary>
        /// Triggers Y8 Rewarded Ad ("reward" / "shop-cash-100") for +$100 in the Weapon Shop.
        /// Returns true if the live Y8 WebGL SDK handled it; false to run the Editor simulated ad.
        /// </summary>
        public bool TryShowLiveY8RewardedAd(Action onRewarded, Action<string> onFailed = null)
        {
            if (adInProgress) return true;

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                if (Y8_IsAdsAvailable() == 1)
                {
                    adInProgress = true;
                    pendingRewardedSuccess = onRewarded;
                    pendingRewardedFail = onFailed;
                    AudioListener.pause = true;
                    Time.timeScale = 0f;
                    Y8_ShowRewardedAd(gameObject.name);
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Y8AdsManager] Rewarded ad fallback: {e.Message}");
            }
#endif
            return false;
        }

        /// <summary>
        /// Triggers Y8 Interstitial Ad ("next" / "level-complete") between maps on WebGL.
        /// Immediately calls onComplete in Editor or if Y8 SDK is unavailable.
        /// </summary>
        public void ShowInterstitialIfEnabled(Action onComplete)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (showInterstitialBetweenMaps && !adInProgress)
            {
                try
                {
                    if (Y8_IsAdsAvailable() == 1)
                    {
                        adInProgress = true;
                        pendingInterstitialComplete = onComplete;
                        AudioListener.pause = true;
                        Time.timeScale = 0f;
                        Y8_ShowInterstitialAd(gameObject.name);
                        return;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Y8AdsManager] Interstitial skipped: {e.Message}");
                }
            }
#endif
            onComplete?.Invoke();
        }

        // ---- Callbacks invoked from Y8AdsBridge.jslib via SendMessage ----
        public void OnY8RewardedAdSuccess(string _)
        {
            adInProgress = false;
            AudioListener.pause = false;
            Time.timeScale = 1f;
            var cb = pendingRewardedSuccess;
            pendingRewardedSuccess = null;
            pendingRewardedFail = null;
            cb?.Invoke();
        }

        public void OnY8RewardedAdFailed(string reason)
        {
            adInProgress = false;
            AudioListener.pause = false;
            Time.timeScale = 1f;
            Debug.LogWarning($"[Y8AdsManager] Rewarded ad not completed: {reason}");
            var cb = pendingRewardedFail;
            pendingRewardedSuccess = null;
            pendingRewardedFail = null;
            cb?.Invoke(reason ?? "failed");
        }

        public void OnY8InterstitialComplete(string _)
        {
            adInProgress = false;
            AudioListener.pause = false;
            Time.timeScale = 1f;
            var cb = pendingInterstitialComplete;
            pendingInterstitialComplete = null;
            cb?.Invoke();
        }
    }
}
