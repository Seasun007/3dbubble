using System.Collections.Generic;
#if UNITY_WEIXIN
using WeChatWASM;
#endif

namespace SimpleFramework
{
    /// <summary>
    /// 微信原生数据统计打点渠道（支持将内部标准事件名与参数键名映射为微信后台自定义名称）。
    /// </summary>
    public sealed class WeChatTrackingProvider : ITrackingProvider
    {
        public Dictionary<string, string> EventNameMap { get; } = new Dictionary<string, string>();
        public Dictionary<string, string> ParamKeyMap { get; } = new Dictionary<string, string>();

        public void Init()
        {
            Log.Info("[Analytics] WeChatTrackingProvider 初始化完成");
        }

        public void TrackEvent(string eventName, Dictionary<string, object> parameters = null)
        {
#if UNITY_WEIXIN && !UNITY_EDITOR
            string wxEvent = EventNameMap.TryGetValue(eventName, out string mappedEvent) ? mappedEvent : eventName;

            var wxParams = new Dictionary<string, string>();
            if (parameters != null)
            {
                foreach (var kv in parameters)
                {
                    string key = ParamKeyMap.TryGetValue(kv.Key, out string mappedKey) ? mappedKey : kv.Key;
                    wxParams[key] = kv.Value != null ? kv.Value.ToString() : string.Empty;
                }
            }

            WX.ReportEvent(wxEvent, wxParams);
#endif
        }
    }
}
