using System.Collections.Generic;
using System.Text;

namespace SimpleFramework
{
    /// <summary>
    /// Editor / Development 调试控制台打点渠道。
    /// </summary>
    public sealed class DebugTrackingProvider : ITrackingProvider
    {
        public void Init()
        {
            Log.Info("[Analytics] DebugTrackingProvider 已启用");
        }

        public void TrackEvent(string eventName, Dictionary<string, object> parameters = null)
        {
            if (parameters == null || parameters.Count == 0)
            {
                Log.DebugLog($"[Track] {eventName}");
                return;
            }

            var sb = new StringBuilder(64);
            sb.Append("[Track] ").Append(eventName).Append(" { ");
            bool first = true;
            foreach (var kv in parameters)
            {
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(kv.Key).Append('=').Append(kv.Value ?? "null");
            }
            sb.Append(" }");
            Log.DebugLog(sb.ToString());
        }
    }
}
