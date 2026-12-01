using System.Collections.Generic;

namespace SimpleFramework
{
    public enum AdTrackType
    {
        VideoAd = 1,
        InsertAd = 2,
    }

    /// <summary>
    /// 买量与游戏行为打点标准事件及参数常量。
    /// </summary>
    public static class TrackConst
    {
        // 事件名
        public const string EVENT_APP_START = "app_start";
        public const string EVENT_SET_OPEN_ID = "set_open_id";
        public const string EVENT_REGISTER = "register";
        public const string EVENT_CREATE_ROLE = "create_role";
        public const string EVENT_RE_ACTIVE = "re_active";
        public const string EVENT_SUBSCRIBE = "subscribe";
        public const string EVENT_ADD_TO_WISHLIST = "add_to_wishlist";
        public const string EVENT_SHARE = "share";

        public const string EVENT_LOAD_START = "load_start";
        public const string EVENT_LOAD_END = "load_end";

        public const string EVENT_TUTORIAL_START = "tutorial_start";
        public const string EVENT_TUTORIAL_FINISH = "tutorial_finish";

        public const string EVENT_LEVEL_START = "level_start";
        public const string EVENT_LEVEL_SUCCESS = "level_success";
        public const string EVENT_LEVEL_FAIL = "level_fail";
        public const string EVENT_LEVEL_QUIT = "level_quit";

        public const string EVENT_USE_ITEM = "use_item";

        public const string EVENT_AD_PLACEMENT_SHOW = "ad_placement_show";
        public const string EVENT_AD_CLICK = "ad_click";
        public const string EVENT_AD_IMPRESSION = "ad_impression";
        public const string EVENT_AD_FINISH = "ad_finish";

        // 参数名
        public const string PARAM_OPEN_ID = "open_id";
        public const string PARAM_ROLE_NAME = "role_name";
        public const string PARAM_BACK_FLOW_DAY = "back_flow_day";
        public const string PARAM_SCENE_NAME = "scene_name";
        public const string PARAM_DURATION = "duration";
        public const string PARAM_LEVEL_ID = "level_id";
        public const string PARAM_REASON = "reason";
        public const string PARAM_PROGRESS = "progress";
        public const string PARAM_AD_COUNT = "ad_count";
        public const string PARAM_ITEM_ID = "item_id";
        public const string PARAM_ITEM_TYPE = "item_type";
        public const string PARAM_ITEM_COUNT = "item_count";
        public const string PARAM_TYPE = "type";
        public const string PARAM_TARGET = "target";
    }

    /// <summary>
    /// 打点渠道提供者插件接口。
    /// </summary>
    public interface ITrackingProvider
    {
        void Init();
        void TrackEvent(string eventName, Dictionary<string, object> parameters = null);
    }
}
