using UnityEngine;

namespace SimpleFramework
{
    /// <summary>
    /// 帧时间缓存，每帧由 UpdateDriver 采样一次，减少 WebGL WASM 跨界访问开销。
    /// </summary>
    public static class GameTime
    {
        public static float deltaTime { get; private set; }
        public static float unscaledDeltaTime { get; private set; }
        public static float fixedDeltaTime { get; private set; }
        public static float time { get; private set; }
        public static float unscaledTime { get; private set; }
        public static float realtimeSinceStartup { get; private set; }
        public static int frameCount { get; private set; }

        internal static void SampleFrame()
        {
            deltaTime = Time.deltaTime;
            unscaledDeltaTime = Time.unscaledDeltaTime;
            time = Time.time;
            unscaledTime = Time.unscaledTime;
            realtimeSinceStartup = Time.realtimeSinceStartup;
            frameCount = Time.frameCount;
        }

        internal static void SampleFixedFrame()
        {
            fixedDeltaTime = Time.fixedDeltaTime;
        }
    }
}
