mergeInto(LibraryManager.library, {
  Y8_Init: function (appIdPtr, gameIdPtr, receiverPtr) {
    window.__y8Receiver = UTF8ToString(receiverPtr);
    console.log("[Y8AdsBridge] Connected receiver:", window.__y8Receiver, "sdkReady:", !!window.y8Sdk);
  },

  Y8_IsAdsAvailable: function () {
    return (typeof window.showRewardedAd === "function" && window.y8Sdk && typeof window.y8Sdk.showAd === "function") ? 1 : 0;
  },

  Y8_ShowRewardedAd: function (receiverPtr) {
    var receiver = UTF8ToString(receiverPtr);
    if (typeof window.showRewardedAd === "function") {
      window.showRewardedAd(receiver);
    } else if (window.unityInstance && typeof window.unityInstance.SendMessage === "function") {
      window.unityInstance.SendMessage(receiver, "OnY8RewardedAdFailed", "no_bridge");
    }
  },

  Y8_ShowInterstitialAd: function (receiverPtr) {
    var receiver = UTF8ToString(receiverPtr);
    if (typeof window.showMidgameAd === "function") {
      window.showMidgameAd(receiver);
    } else if (window.unityInstance && typeof window.unityInstance.SendMessage === "function") {
      window.unityInstance.SendMessage(receiver, "OnY8InterstitialComplete", "no_bridge");
    }
  }
});
