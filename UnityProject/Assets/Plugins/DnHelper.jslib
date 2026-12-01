mergeInto(LibraryManager.library, {
  SF_DnSetOpenId: function (openIdPtr) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.setOpenId(UTF8ToString(openIdPtr));
    }
  },
  SF_DnOnAppStart: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.onAppStart();
    }
  },
  SF_DnOnRegister: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.onRegister();
    }
  },
  SF_DnOnCreateRole: function (roleNamePtr) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.onCreateRole(UTF8ToString(roleNamePtr));
    }
  },
  SF_DnOnReActive: function (backFlowDay) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('RE_ACTIVE', { backFlowDay: backFlowDay });
    }
  },
  SF_DnOnLoadFinish: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('LOAD_FINISH', {});
    }
  },
  SF_DnOnTutorialStart: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('TUTORIAL_START', {});
    }
  },
  SF_DnOnTutorialFinish: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.onTutorialFinish();
    }
  },
  SF_DnOnAddToWishlist: function (wishTypePtr) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('ADD_TO_WISHLIST', { type: UTF8ToString(wishTypePtr) });
    }
  },
  SF_DnOnShare: function (targetPtr) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('SHARE', { target: UTF8ToString(targetPtr) });
    }
  },
  SF_DnOnSubscribe: function () {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('SUBSCRIBE', {});
    }
  },
  SF_DnOnPurchase: function (purchaseValue) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.onPurchase(purchaseValue);
    }
  },
  SF_DnOnLevelEnter: function (levelId) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('LEVEL_ENTER', { level_id: levelId });
    }
  },
  SF_DnOnLevelPass: function (levelId, adCnt, duration) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('LEVEL_PASS', {
        level_id: levelId,
        ad_cnt: adCnt,
        duration: duration
      });
    }
  },
  SF_DnOnLevelLose: function (levelId, adCnt, duration, progress) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('LEVEL_LOSE', {
        level_id: levelId,
        ad_cnt: adCnt,
        duration: duration,
        progress: progress
      });
    }
  },
  SF_DnOnLevelExit: function (levelId, adCnt, duration, progress) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('LEVEL_EXIT', {
        level_id: levelId,
        ad_cnt: adCnt,
        duration: duration,
        progress: progress
      });
    }
  },
  SF_DnOnAdPlacementShow: function (adType) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('AD_PLACEMENT_SHOW', { ad_placement_name: adType });
    }
  },
  SF_DnOnAdClick: function (adType) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('AD_CLICK', { ad_placement_name: adType });
    }
  },
  SF_DnOnAdImpression: function (adType) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('AD_IMPRESSION', { ad_type: adType });
    }
  },
  SF_DnOnAdFinish: function (adType) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      GameGlobal.dnSDK.track('AD_VIDEO_FINISH', { ad_placement_name: adType });
    }
  },
  SF_DnTrackCustom: function (eventNamePtr, paramsJsonPtr) {
    if (typeof GameGlobal !== 'undefined' && GameGlobal.dnSDK) {
      var evt = UTF8ToString(eventNamePtr);
      var obj = {};
      try {
        obj = JSON.parse(UTF8ToString(paramsJsonPtr) || '{}');
      } catch (e) {}
      GameGlobal.dnSDK.track(evt, obj);
    }
  }
});
