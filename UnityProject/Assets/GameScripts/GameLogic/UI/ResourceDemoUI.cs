using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cysharp.Threading.Tasks;
using SimpleFramework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GameLogic
{
    /// <summary>
    /// YooAsset 资源加载、对象池复用、网络头像 LRU 缓存与句柄卸载综合交互测试窗口。
    /// </summary>
    [Window(UILayer.UI, location: "ResourceDemoUI", fullScreen: true)]
    public class ResourceDemoUI : UIWindow
    {
        [Serializable]
        private class DemoLevelConfig
        {
            public int chapterId;
            public string chapterName;
            public int bossHp;
            public int dropGold;
            public string preloadTag;
        }

        // 国内直连极速可达的微信官方文档静态测试图标（用于验证 http->https 升级、网络下载与二次点击 LRU 零延迟命中）
        private static readonly string[] TestAvatarUrls =
        {
            "http://res.wx.qq.com/wxdoc/dist/assets/img/0.4cb08bb4.jpg",
            "https://res.wx.qq.com/a/wx_fed/assets/res/NTI4MWU5.ico"
        };

        #region 节点绑定

        private RectTransform _rectContent;
        private Text _textModeInfo;
        private Image _imgPreview;
        private RectTransform _rectSpawnRoot;
        private Text _textLog;

        private Button _btnClose;
        private Button _btnLoadSprite;
        private Button _btnLoadConfig;
        private Button _btnSpawnDirect;
        private Button _btnSpawnPool;
        private Button _btnLoadAvatar;
        private Button _btnUnloadAll;

        protected override void ScriptGenerator()
        {
            _rectContent = FindChildComponent<RectTransform>("m_rectContent");
            _textModeInfo = FindChildComponent<Text>("m_rectContent/m_textModeInfo");
            _imgPreview = FindChildComponent<Image>("m_rectContent/PreviewPanel/m_imgPreview");
            _rectSpawnRoot = FindChildComponent<RectTransform>("m_rectContent/SpawnPanel/m_rectSpawnRoot");
            _textLog = FindChildComponent<Text>("m_rectContent/LogPanel/m_textLog");

            _btnClose = FindChildComponent<Button>("m_rectContent/m_btnClose");
            _btnLoadSprite = FindChildComponent<Button>("m_rectContent/m_btnLoadSprite");
            _btnLoadConfig = FindChildComponent<Button>("m_rectContent/m_btnLoadConfig");
            _btnSpawnDirect = FindChildComponent<Button>("m_rectContent/m_btnSpawnDirect");
            _btnSpawnPool = FindChildComponent<Button>("m_rectContent/m_btnSpawnPool");
            _btnLoadAvatar = FindChildComponent<Button>("m_rectContent/m_btnLoadAvatar");
            _btnUnloadAll = FindChildComponent<Button>("m_rectContent/m_btnUnloadAll");

            BindBtn(_btnClose, Close);
            BindBtn(_btnLoadSprite, () => OnClickLoadSpriteAsync().Forget());
            BindBtn(_btnLoadConfig, () => OnClickLoadConfigAsync().Forget());
            BindBtn(_btnSpawnDirect, () => OnClickSpawnDirectAsync().Forget());
            BindBtn(_btnSpawnPool, () => OnClickSpawnOrRecyclePoolAsync().Forget());
            BindBtn(_btnLoadAvatar, () => OnClickLoadNetworkAvatarAsync().Forget());
            BindBtn(_btnUnloadAll, OnClickUnloadAll);
        }

        private static void BindBtn(Button btn, UnityEngine.Events.UnityAction action)
        {
            if (btn == null) return;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(action);
        }

        #endregion

        private readonly List<GameObject> _directInstances = new List<GameObject>(8);
        private readonly List<GameObject> _pooledInstances = new List<GameObject>(8);
        private Sprite _loadedLocalSprite;
        private TextAsset _loadedConfigAsset;
        private int _spawnSeq;
        private int _poolRoundCount;
        private int _avatarToggleIndex;

        protected override void OnCreate()
        {
            ApplySafeArea(_rectContent);
        }

        protected override void OnRefresh()
        {
            RefreshHeader();
            WriteLog("就绪：可依次点击下方 1~6 按钮验证 YooAsset 异步加载、对象池复用、网络图片 LRU 缓存与句柄自动释放。");
        }

        protected override void OnUpdate()
        {
            // 给挂载区内的实例卡片施加轻量无 GC 呼吸缩放，直观看出实例处于激活态
            float pulse = 1f + Mathf.Sin(GameTime.unscaledTime * 4.2f) * 0.045f;
            Vector3 scale = new Vector3(pulse, pulse, 1f);

            for (int i = 0; i < _directInstances.Count; i++)
            {
                if (_directInstances[i] != null) _directInstances[i].transform.localScale = scale;
            }
            for (int i = 0; i < _pooledInstances.Count; i++)
            {
                if (_pooledInstances[i] != null) _pooledInstances[i].transform.localScale = scale;
            }
        }

        protected override void OnDestroy()
        {
            CleanupAllLoadedResources(silent: true);
        }

        private async UniTaskVoid OnClickLoadSpriteAsync()
        {
            const string spriteLocation = "demo_badge_icon";
            const string soundLocation = "demo_beep";

            var sw = Stopwatch.StartNew();
            if (_loadedLocalSprite != null)
            {
                GameModule.Resource.UnloadAsset(_loadedLocalSprite);
                _loadedLocalSprite = null;
            }

            Sprite sp = await GameModule.Resource.LoadAssetAsync<Sprite>(spriteLocation);
            sw.Stop();

            // 同步测试从 YooAsset 加载并播放 UI 音效
            GameModule.Audio.PlayUISound(soundLocation);

            if (sp != null)
            {
                _loadedLocalSprite = sp;
                if (_imgPreview != null)
                {
                    _imgPreview.sprite = sp;
                    _imgPreview.color = Color.white;
                }
                WriteLog($"[Sprite + Audio 成功] 寻址: \"{spriteLocation}\" ({sp.rect.width}x{sp.rect.height})\n" +
                         $"耗时: {sw.Elapsed.TotalMilliseconds:F2} ms | 已同步触发音效 \"{soundLocation}\" 播放！");
            }
            else
            {
                WriteLog($"[加载失败] 未找到资源 \"{spriteLocation}\"，请确认已运行菜单生成测试资源或已按 F8 打包。");
            }

            RefreshHeader();
        }

        private async UniTaskVoid OnClickLoadConfigAsync()
        {
            const string cfgLocation = "demo_level_cfg";
            bool valid = GameModule.Resource.CheckLocationValid(cfgLocation);

            var sw = Stopwatch.StartNew();
            if (_loadedConfigAsset != null)
            {
                GameModule.Resource.UnloadAsset(_loadedConfigAsset);
                _loadedConfigAsset = null;
            }

            TextAsset txt = await GameModule.Resource.LoadAssetAsync<TextAsset>(cfgLocation);
            sw.Stop();

            if (txt != null)
            {
                _loadedConfigAsset = txt;
                var cfg = JsonUtility.FromJson<DemoLevelConfig>(txt.text);
                WriteLog($"[TextAsset 配置成功] 寻址校验={valid} | 耗时: {sw.Elapsed.TotalMilliseconds:F2} ms\n" +
                         $"章节 #{cfg.chapterId}《{cfg.chapterName}》 | Boss血量={cfg.bossHp} | 掉落金币={cfg.dropGold} | Tag={cfg.preloadTag}");
            }
            else
            {
                WriteLog($"[配置加载失败] 寻址: \"{cfgLocation}\" (CheckLocationValid={valid})");
            }

            RefreshHeader();
        }

        private async UniTaskVoid OnClickSpawnDirectAsync()
        {
            const string cardLocation = "DemoSpinCard";

            // 网格最多摆 8 张，超出时先 Destroy 最早的一张（同时验证 AssetHandleDisposer 自动归还引用计数）
            TrimOverflowIfNeeded();

            var sw = Stopwatch.StartNew();
            GameObject card = await GameModule.Resource.LoadGameObjectAsync(cardLocation, _rectSpawnRoot);
            sw.Stop();

            if (card == null)
            {
                WriteLog($"[实例化失败] 未找到预制体 \"{cardLocation}\"");
                return;
            }

            _spawnSeq++;
            DecorateCard(card, $"直载 #{_spawnSeq}\nAutoFree", Color.HSVToRGB((_spawnSeq * 0.17f) % 1f, 0.68f, 0.90f));
            _directInstances.Add(card);

            GameModule.Audio.PlayUISound("demo_beep");
            WriteLog($"[LoadGameObjectAsync 成功] 生成卡片 #{_spawnSeq} | 耗时: {sw.Elapsed.TotalMilliseconds:F2} ms\n" +
                     $"说明: 实例已自动挂载 AssetHandleDisposer，直接 Object.Destroy 即可自动释放 AB 句柄。");
            RefreshHeader();
        }

        private async UniTaskVoid OnClickSpawnOrRecyclePoolAsync()
        {
            const string cardLocation = "DemoSpinCard";

            // 若当前已有对象池实例在场上，点击则演示整批回收到对象池；再点则从池中零 Instantiate 秒级取出！
            if (_pooledInstances.Count >= 3)
            {
                int recycled = _pooledInstances.Count;
                for (int i = _pooledInstances.Count - 1; i >= 0; i--)
                {
                    GameModule.Pool.Recycle(_pooledInstances[i]);
                }
                _pooledInstances.Clear();

                WriteLog($"[ObjectPool 回收完成] 已将 {recycled} 张卡片归还至隐藏池（未销毁 GameObject）。\n" +
                         $"再次点击【4. 对象池生成】可观察 0.0x ms 零开销复用耗时！");
                RefreshHeader();
                return;
            }

            TrimOverflowIfNeeded();
            _poolRoundCount++;

            var sw = Stopwatch.StartNew();
            GameObject card = await GameModule.Pool.SpawnAsync(cardLocation, _rectSpawnRoot);
            sw.Stop();

            if (card == null)
            {
                WriteLog($"[对象池生成失败] 寻址: \"{cardLocation}\"");
                return;
            }

            DecorateCard(card, $"池化 #{_poolRoundCount}\nPool", new Color(0.92f, 0.56f, 0.16f, 0.96f));
            _pooledInstances.Add(card);

            GameModule.Audio.PlayUISound("demo_beep");
            WriteLog($"[Pool.SpawnAsync 成功] 当前激活池实例: {_pooledInstances.Count}/3 | 耗时: {sw.Elapsed.TotalMilliseconds:F2} ms\n" +
                     $"（攒够 3 张后再次点击本按钮将触发整批 Recycle 回收复用对比）");
            RefreshHeader();
        }

        private async UniTaskVoid OnClickLoadNetworkAvatarAsync()
        {
            string url = TestAvatarUrls[_avatarToggleIndex % TestAvatarUrls.Length];
            _avatarToggleIndex++;

            var sw = Stopwatch.StartNew();
            if (_imgPreview != null) _imgPreview.color = Color.white;

            // 先用 LoadAvatarSpriteAsync 精确测量首次网络下载 vs 二次 LRU 内存缓存命中耗时，再调用 SetAvatar 防串图绑定
            Sprite netSprite = await GameModule.Http.LoadAvatarSpriteAsync(url);
            sw.Stop();

            if (netSprite != null)
            {
                GameModule.Http.SetAvatar(_imgPreview, url, _loadedLocalSprite);
                WriteLog($"[HttpModule 网络图成功] 耗时: {sw.Elapsed.TotalMilliseconds:F2} ms（第 3 次再点同图即命中 LRU 缓存 ~0.01ms）\n" +
                         $"URL: {url} | 校准服务器时间戳: {GameModule.Http.ServerUnixTimeSeconds}");
            }
            else
            {
                WriteLog($"[HttpModule 提示] 网络图片下载未返回（请检查当前网络连通性）\nURL: {url}");
            }
        }

        private void OnClickUnloadAll()
        {
            CleanupAllLoadedResources(silent: false);
            RefreshHeader();
        }

        private void CleanupAllLoadedResources(bool silent)
        {
            int directCount = _directInstances.Count;
            for (int i = _directInstances.Count - 1; i >= 0; i--)
            {
                if (_directInstances[i] != null) Object.Destroy(_directInstances[i]);
            }
            _directInstances.Clear();

            int poolCount = _pooledInstances.Count;
            for (int i = _pooledInstances.Count - 1; i >= 0; i--)
            {
                if (_pooledInstances[i] != null) GameModule.Pool.Recycle(_pooledInstances[i]);
            }
            _pooledInstances.Clear();
            GameModule.Pool.ClearPool("DemoSpinCard");

            if (_loadedLocalSprite != null)
            {
                GameModule.Resource.UnloadAsset(_loadedLocalSprite);
                _loadedLocalSprite = null;
            }

            if (_loadedConfigAsset != null)
            {
                GameModule.Resource.UnloadAsset(_loadedConfigAsset);
                _loadedConfigAsset = null;
            }

            if (_imgPreview != null)
            {
                _imgPreview.sprite = null;
                _imgPreview.color = new Color(1f, 1f, 1f, 0.25f);
            }

            GameModule.Http.ClearAvatarCache();
            GameModule.Resource.UnloadUnusedAssets();

            if (!silent)
            {
                WriteLog($"[卸载与释放完成] 已销毁直载实例 {directCount} 个、清空对象池实例 {poolCount} 个、清理 LRU 网络头像缓存，\n" +
                         $"并已执行 Resource.UnloadUnusedAssets() 回收零引用 AssetBundle！");
            }
        }

        private void TrimOverflowIfNeeded()
        {
            int total = _directInstances.Count + _pooledInstances.Count;
            if (total < 8) return;

            if (_directInstances.Count > 0)
            {
                if (_directInstances[0] != null) Object.Destroy(_directInstances[0]);
                _directInstances.RemoveAt(0);
            }
            else if (_pooledInstances.Count > 0)
            {
                GameModule.Pool.Recycle(_pooledInstances[0]);
                _pooledInstances.RemoveAt(0);
            }
        }

        private static void DecorateCard(GameObject card, string label, Color bgColor)
        {
            card.transform.localScale = Vector3.one;
            var img = card.GetComponent<Image>();
            if (img != null) img.color = bgColor;

            var txt = card.GetComponentInChildren<Text>();
            if (txt != null) txt.text = label;
        }

        private void RefreshHeader()
        {
            if (_textModeInfo == null) return;
            string ver = string.IsNullOrEmpty(GameModule.Resource.PackageVersion) ? "Sim" : GameModule.Resource.PackageVersion;
            string src = GameModule.Resource.PlayMode == YooAsset.EPlayMode.EditorSimulateMode
                ? "EditorSimulate"
                : GameModule.Resource.LoadSource.ToString();
            _textModeInfo.text = $"加载源: {src} ({GameModule.Resource.PlayMode}) | Ver: {ver} | 实例: 直载 {_directInstances.Count} + 池化 {_pooledInstances.Count}";
        }

        private void WriteLog(string msg)
        {
            if (_textLog != null) _textLog.text = msg;
            Log.Info($"[ResourceDemoUI] {msg}");
        }
    }
}
