using UnityEngine;

namespace HexBubble
{
    /// <summary>
    /// 全局音频管理器（BGM 与 SFX 独立声道 + PlayerPrefs 持久化 + 连消升调 + 落篮防爆音节流）。
    ///
    /// 静态预制体：Assets/Resources/GameAudioManager.prefab
    /// 首次播放任意音频时自动实例化并 DontDestroyOnLoad，无需手动摆进场景；
    /// 可随时在 GameAudioManager.prefab 的 Inspector 里替换任意音频或微调音量。
    /// </summary>
    public class GameAudioManager : MonoBehaviour
    {
        private const string PrefabResourcePath = "GameAudioManager";

        public const string PrefsMusicMuteKey = "HexBubble_MusicMute";
        public const string PrefsSoundMuteKey = "HexBubble_SoundMute";
        public const string PrefsMusicVolKey = "HexBubble_MusicVolume";
        public const string PrefsSoundVolKey = "HexBubble_SoundVolume";

        private static GameAudioManager _instance;
        private static bool _isQuitting;

        [Header("背景音乐（BGM）")]
        [SerializeField] private AudioClip mainMenuBgm;
        [SerializeField] private AudioClip gameplayBgm;
        [SerializeField, Range(0f, 1f)] private float bgmBaseScale = 0.55f;
        [SerializeField, Range(0.2f, 3f)] private float bgmCrossfadeDuration = 1.2f;
        [Tooltip("跳过曲目开头微小静音（秒）")]
        [SerializeField, Range(0f, 3f)] private float bgmLoopStartOffset = 0.25f;
        [Tooltip("提前在曲目结束前若干秒无缝交叉循环，彻底跳过结尾渐弱与空白静音")]
        [SerializeField, Range(0f, 10f)] private float bgmLoopTailTrim = 3.5f;

        [Header("玩法核心音效")]
        [SerializeField] private AudioClip[] shootClips;
        [SerializeField] private AudioClip[] swapClips;
        [SerializeField] private AudioClip[] wallBounceClips;
        [SerializeField] private AudioClip[] bonusBounceClips;
        [SerializeField] private AudioClip[] attachClips;
        [SerializeField] private AudioClip[] matchPopClips;
        [SerializeField] private AudioClip[] pegHitClips;
        [SerializeField] private AudioClip basketPlankClip;
        [SerializeField] private AudioClip basketChimeClip;
        [SerializeField] private AudioClip bonusCollectClip;
        [SerializeField] private AudioClip propActivateClip;
        [SerializeField] private AudioClip errorClip;

        [Header("UI 与过场/结算音效")]
        [SerializeField] private AudioClip[] buttonClickClips;
        [SerializeField] private AudioClip popupOpenClip;
        [SerializeField] private AudioClip popupCloseClip;
        [SerializeField] private AudioClip transitionCoverClip;
        [SerializeField] private AudioClip transitionRevealClip;
        [SerializeField] private AudioClip rewardClip;
        [SerializeField] private AudioClip winClip;
        [SerializeField] private AudioClip loseClip;

        private const int SfxVoiceCount = 6;

        private AudioSource[] _bgmSources;
        private readonly float[] _bgmWeights = new float[2];
        private int _activeBgmIndex;
        private AudioSource[] _sfxPool;
        private int _sfxPoolIndex;

        private bool _musicMuted;
        private bool _soundMuted;
        private float _musicVolume = 1f;
        private float _soundVolume = 1f;

        private AudioClip _desiredBgm;
        private float _lastBasketSfxTime = -10f;
        private int _basketCascadeCount;
        private float _lastPegSfxTime = -10f;
        private int _pegCascadeCount;

        public static bool IsMusicMuted
        {
            get
            {
                GameAudioManager mgr = GetOrCreate();
                return mgr != null ? mgr._musicMuted : PlayerPrefs.GetInt(PrefsMusicMuteKey, 0) == 1;
            }
        }

        public static bool IsSoundMuted
        {
            get
            {
                GameAudioManager mgr = GetOrCreate();
                return mgr != null ? mgr._soundMuted : PlayerPrefs.GetInt(PrefsSoundMuteKey, 0) == 1;
            }
        }

        public static float MusicVolume
        {
            get
            {
                GameAudioManager mgr = GetOrCreate();
                return mgr != null ? mgr._musicVolume : Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsMusicVolKey, 1f));
            }
        }

        public static float SoundVolume
        {
            get
            {
                GameAudioManager mgr = GetOrCreate();
                return mgr != null ? mgr._soundVolume : Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsSoundVolKey, 1f));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _isQuitting = false;
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            _bgmSources = new AudioSource[2];
            for (int i = 0; i < 2; i++)
            {
                AudioSource bgm = gameObject.AddComponent<AudioSource>();
                bgm.loop = false;
                bgm.playOnAwake = false;
                bgm.spatialBlend = 0f;
                _bgmSources[i] = bgm;
                _bgmWeights[i] = 0f;
            }
            _activeBgmIndex = 0;

            _sfxPool = new AudioSource[SfxVoiceCount];
            for (int i = 0; i < SfxVoiceCount; i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.loop = false;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _sfxPool[i] = src;
            }

            LoadSettingsFromPrefs();
            ApplyVolumesImmediate();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (_bgmSources == null)
                return;

            for (int i = 0; i < _bgmSources.Length; i++)
            {
                AudioSource src = _bgmSources[i];
                if (src == null) continue;

                if (paused)
                    src.Pause();
                else if (!_musicMuted && src.clip != null && _bgmWeights[i] > 0.001f)
                    src.UnPause();
            }
        }

        private void Update()
        {
            if (_bgmSources == null || _desiredBgm == null)
                return;

            AudioSource active = _bgmSources[_activeBgmIndex];
            int inactiveIdx = 1 - _activeBgmIndex;
            AudioSource inactive = _bgmSources[inactiveIdx];

#if UNITY_WEBGL && !UNITY_EDITOR
            // 微信小游戏 WebGL 单通道切歌：直接停掉旧声道并满音量 loop 播放新曲，
            // 彻底规避双声道 0 音量交叉淡化切歌时被微信音频桥吞掉静音的问题。
            if (inactive != null && inactive.isPlaying)
                inactive.Stop();
            _bgmWeights[inactiveIdx] = 0f;

            float webBaseVol = (_musicMuted ? 0f : _musicVolume) * bgmBaseScale;
            if (active.clip != _desiredBgm)
            {
                active.Stop();
                if (_desiredBgm.loadState == AudioDataLoadState.Unloaded)
                    _desiredBgm.LoadAudioData();
                active.clip = _desiredBgm;
                active.loop = true;
                active.mute = _musicMuted;
                active.volume = webBaseVol;
                _bgmWeights[_activeBgmIndex] = 1f;
                if (!_musicMuted)
                    active.Play();
            }
            else
            {
                active.loop = true;
                active.mute = _musicMuted;
                active.volume = webBaseVol;
                _bgmWeights[_activeBgmIndex] = 1f;
                if (!_musicMuted && !active.isPlaying)
                {
                    if (_desiredBgm.loadState == AudioDataLoadState.Unloaded)
                        _desiredBgm.LoadAudioData();
                    active.Play();
                }
            }
            return;
#else
            // 情况 1：需要切换到新曲目（主页 <-> 关卡）
            if (active.clip != _desiredBgm)
            {
                StartBgmOnChannel(inactiveIdx, _desiredBgm);
                _activeBgmIndex = inactiveIdx;
                active = _bgmSources[_activeBgmIndex];
                inactiveIdx = 1 - _activeBgmIndex;
                inactive = _bgmSources[inactiveIdx];
            }
            // 情况 2：当前曲目即将进入结尾静音/渐弱段，用另一声道无缝交叉循环
            else if (!_musicMuted)
            {
                float clipLen = active.clip != null ? active.clip.length : 0f;
                bool canSeamlessTrim = clipLen > bgmLoopTailTrim + bgmCrossfadeDuration + 2f;

                if (!active.isPlaying)
                {
                    StartBgmOnChannel(_activeBgmIndex, _desiredBgm);
                }
                else if (canSeamlessTrim && active.time >= clipLen - bgmLoopTailTrim)
                {
                    StartBgmOnChannel(inactiveIdx, _desiredBgm);
                    _activeBgmIndex = inactiveIdx;
                    active = _bgmSources[_activeBgmIndex];
                    inactiveIdx = 1 - _activeBgmIndex;
                    inactive = _bgmSources[inactiveIdx];
                }
            }

            // 双声道平滑交叉淡化（A 渐弱的同时 B 同步渐强，零空白断档）
            float step = Time.unscaledDeltaTime / Mathf.Max(0.1f, bgmCrossfadeDuration);
            _bgmWeights[_activeBgmIndex] = Mathf.MoveTowards(_bgmWeights[_activeBgmIndex], 1f, step);
            _bgmWeights[inactiveIdx] = Mathf.MoveTowards(_bgmWeights[inactiveIdx], 0f, step);

            if (_bgmWeights[inactiveIdx] <= 0.001f && inactive.isPlaying)
                inactive.Stop();

            float baseVol = (_musicMuted ? 0f : _musicVolume) * bgmBaseScale;
            active.mute = _musicMuted;
            active.volume = baseVol * _bgmWeights[_activeBgmIndex];
            inactive.mute = _musicMuted;
            inactive.volume = baseVol * _bgmWeights[inactiveIdx];
#endif
        }

        private void StartBgmOnChannel(int channelIdx, AudioClip clip)
        {
            if (_bgmSources == null || clip == null)
                return;

            AudioSource src = _bgmSources[channelIdx];
            src.Stop();
            src.clip = clip;

#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL/微信小游戏必须使用原生 loop=true，且不对 src.time 强行 seek，避免播完一遍停播或静音
            src.loop = true;
#else
            float clipLen = clip.length;
            bool canSeamlessTrim = clipLen > bgmLoopTailTrim + bgmCrossfadeDuration + 2f;
            src.loop = !canSeamlessTrim;

            float startSec = Mathf.Clamp(bgmLoopStartOffset, 0f, Mathf.Max(0f, clipLen - 0.5f));
            src.time = startSec;
#endif
            _bgmWeights[channelIdx] = 0f;
            src.volume = 0f;
            src.mute = _musicMuted;

            if (!_musicMuted)
                src.Play();
        }

        private static GameAudioManager GetOrCreate()
        {
            if (_instance != null)
                return _instance;

            if (_isQuitting || !Application.isPlaying)
                return null;

            GameObject prefab = Resources.Load<GameObject>(PrefabResourcePath);
            if (prefab != null)
            {
                GameObject go = Instantiate(prefab);
                go.name = "GameAudioManager";
                _instance = go.GetComponent<GameAudioManager>();
                if (_instance != null)
                    return _instance;
            }

            GameObject fallback = new GameObject("GameAudioManager(Fallback)");
            _instance = fallback.AddComponent<GameAudioManager>();
            return _instance;
        }

        private void LoadSettingsFromPrefs()
        {
            _musicMuted = PlayerPrefs.GetInt(PrefsMusicMuteKey, 0) == 1;
            _soundMuted = PlayerPrefs.GetInt(PrefsSoundMuteKey, 0) == 1;
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsMusicVolKey, 1f));
            _soundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefsSoundVolKey, 1f));
        }

        private void ApplyVolumesImmediate()
        {
            AudioListener.volume = 1f;

            if (_bgmSources != null)
            {
                float baseVol = (_musicMuted ? 0f : _musicVolume) * bgmBaseScale;
                for (int i = 0; i < _bgmSources.Length; i++)
                {
                    AudioSource src = _bgmSources[i];
                    if (src == null) continue;
                    src.mute = _musicMuted;
                    src.volume = baseVol * _bgmWeights[i];
                    if (!_musicMuted && i == _activeBgmIndex && src.clip != null && !src.isPlaying)
                        src.Play();
                }
            }

            if (_sfxPool != null)
            {
                for (int i = 0; i < _sfxPool.Length; i++)
                {
                    if (_sfxPool[i] == null) continue;
                    _sfxPool[i].mute = _soundMuted;
                    _sfxPool[i].volume = _soundMuted ? 0f : _soundVolume;
                }
            }
        }

        #region 设置与音量控制

        public static void SetMusicMuted(bool muted)
        {
            PlayerPrefs.SetInt(PrefsMusicMuteKey, muted ? 1 : 0);
            PlayerPrefs.Save();

            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;
            mgr._musicMuted = muted;
            mgr.ApplyVolumesImmediate();
        }

        public static void SetSoundMuted(bool muted)
        {
            PlayerPrefs.SetInt(PrefsSoundMuteKey, muted ? 1 : 0);
            PlayerPrefs.Save();

            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;
            mgr._soundMuted = muted;
            mgr.ApplyVolumesImmediate();
        }

        public static void SetMusicVolume(float volume)
        {
            float v = Mathf.Clamp01(volume);
            bool muted = v <= 0.001f;
            PlayerPrefs.SetFloat(PrefsMusicVolKey, v);
            PlayerPrefs.SetInt(PrefsMusicMuteKey, muted ? 1 : 0);
            PlayerPrefs.Save();

            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;
            mgr._musicVolume = v;
            mgr._musicMuted = muted;
            mgr.ApplyVolumesImmediate();
        }

        public static void SetSoundVolume(float volume)
        {
            float v = Mathf.Clamp01(volume);
            bool muted = v <= 0.001f;
            PlayerPrefs.SetFloat(PrefsSoundVolKey, v);
            PlayerPrefs.SetInt(PrefsSoundMuteKey, muted ? 1 : 0);
            PlayerPrefs.Save();

            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;
            mgr._soundVolume = v;
            mgr._soundMuted = muted;
            mgr.ApplyVolumesImmediate();
        }

        #endregion

        #region BGM 切换

        public static void PlayMainMenuBgm()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr != null && mgr.mainMenuBgm != null)
                mgr._desiredBgm = mgr.mainMenuBgm;
        }

        public static void PlayGameplayBgm()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr != null && mgr.gameplayBgm != null)
                mgr._desiredBgm = mgr.gameplayBgm;
        }

        #endregion

        #region 玩法与 UI 音效播放

        /// <summary>立刻停止当前所有正在播放的音效与连爆协程（例如返回主页时调用）。</summary>
        public static void StopAllSfx()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            mgr.StopAllCoroutines();
            if (mgr._sfxPool != null)
            {
                for (int i = 0; i < mgr._sfxPool.Length; i++)
                {
                    if (mgr._sfxPool[i] != null)
                        mgr._sfxPool[i].Stop();
                }
            }
        }

        public static void PlayShoot()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            // 略微提亮音高，做出轻快干脆的气炮“噗”发射手感
            mgr?.PlayRandom(mgr.shootClips, 0.90f, 1.18f, 1.32f);
        }

        public static void PlaySwap()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayRandom(mgr.swapClips, 0.78f, 0.95f, 1.08f);
        }

        public static void PlayWallBounce()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayRandom(mgr.wallBounceClips, 0.75f, 0.92f, 1.12f);
        }

        public static void PlayBonusBounce()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayRandom(mgr.bonusBounceClips, 0.88f, 1.02f, 1.18f);
        }

        public static void PlayAttach()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayRandom(mgr.attachClips, 0.72f, 0.94f, 1.06f);
        }

        public static void PlayMatchPop(int matchCount = 3)
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            // 多球同色消除时错开极短间隔连爆 2~3 声升调“啵”，并叠加一丝清脆晶莹点缀
            int burstCount = Mathf.Clamp(matchCount >= 5 ? 3 : (matchCount >= 3 ? 2 : 1), 1, 3);
            mgr.StartCoroutine(mgr.PlayMatchPopBurstRoutine(matchCount, burstCount));
        }

        private System.Collections.IEnumerator PlayMatchPopBurstRoutine(int matchCount, int burstCount)
        {
            float baseBoost = Mathf.Clamp((matchCount - 3) * 0.04f, 0f, 0.28f);
            for (int i = 0; i < burstCount; i++)
            {
                if (BubbleGameFlow.IsInMainMenu) yield break;
                float stepPitch = 1.0f + baseBoost + i * 0.09f;
                PlayRandom(matchPopClips, 1.0f, stepPitch - 0.02f, stepPitch + 0.03f);
                if (i == 0 && bonusBounceClips != null && bonusBounceClips.Length > 0)
                    PlayRandom(bonusBounceClips, 0.28f, stepPitch + 0.12f, stepPitch + 0.20f);

                if (i + 1 < burstCount)
                    yield return new WaitForSecondsRealtime(0.055f);
            }
        }

        public static void PlayPegHit()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            float now = Time.unscaledTime;
            // 密集撞桩节流（0.04s）+ 连续弹桩微升调，做出弹珠台清脆节奏
            if (now - mgr._lastPegSfxTime < 0.04f)
                return;

            if (now - mgr._lastPegSfxTime > 0.55f)
                mgr._pegCascadeCount = 0;
            else
                mgr._pegCascadeCount = Mathf.Min(mgr._pegCascadeCount + 1, 8);

            mgr._lastPegSfxTime = now;
            float pitch = 0.98f + mgr._pegCascadeCount * 0.04f;
            mgr.PlayRandom(mgr.pegHitClips, 0.78f, pitch - 0.04f, pitch + 0.05f);
        }

        // 竹筒/木琴五声音阶（纯原木共鸣，连续进篮像敲竹筒木琴一样“咚咚”爬升，零电子音）
        private static readonly float[] BasketPentatonicPitches =
        {
            0.940f, 1.055f, 1.185f, 1.408f, 1.580f, 1.775f
        };

        public static void PlayBasketScore()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            float now = Time.unscaledTime;
            // 密集落篮节流（0.055s）+ 纯木质音阶微升，清脆温润不带电子音
            if (now - mgr._lastBasketSfxTime < 0.055f)
                return;

            if (now - mgr._lastBasketSfxTime > 0.65f)
                mgr._basketCascadeCount = 0;
            else
                mgr._basketCascadeCount = Mathf.Min(mgr._basketCascadeCount + 1, BasketPentatonicPitches.Length - 1);

            mgr._lastBasketSfxTime = now;
            float woodPitch = BasketPentatonicPitches[mgr._basketCascadeCount];

            // 主体：空心木筐/竹筒共鸣声 + 叠加一点实木敲击质感
            mgr.PlayOne(mgr.basketPlankClip, 0.85f, woodPitch);
            if (mgr.basketChimeClip != null)
                mgr.PlayOne(mgr.basketChimeClip, 0.42f, woodPitch * 1.12f);
        }

        public static void PlayPropActivate()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            // 清亮原声风铃/铜铃声（非电子音）
            mgr?.PlayOne(mgr.propActivateClip, 0.72f, 1.48f);
        }

        /// <summary>奖励球结算阶段：金色奖励球脱离球阵爆出时播放。</summary>
        public static void PlayBonusRelease()
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            mgr.PlayRandom(mgr.matchPopClips, 0.85f, 1.08f, 1.22f);
            mgr.PlayRandom(mgr.bonusBounceClips, 0.45f, 1.15f, 1.30f);
        }

        /// <summary>奖励球结算阶段：金色奖励球落篮收集时播放专用奖励音效。</summary>
        public static void PlayBonusCollect(int collectedIndex = 1)
        {
            if (BubbleGameFlow.IsInMainMenu) return;
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null) return;

            AudioClip clip = mgr.bonusCollectClip != null ? mgr.bonusCollectClip : mgr.rewardClip;
            float pitch = 1.0f + Mathf.Clamp(collectedIndex - 1, 0, 6) * 0.035f;
            mgr.PlayOne(clip, 0.90f, pitch);
        }

        public static void PlayError()
        {
            GameAudioManager mgr = GetOrCreate();
            // 低沉原木闷敲声，柔和提示不可操作
            mgr?.PlayOne(mgr.errorClip, 0.72f, 0.85f);
        }

        public static void PlayButtonClick()
        {
            GameAudioManager mgr = GetOrCreate();
            // 轻提音高，做出轻巧温润的竹木按钮“哒！”手感
            mgr?.PlayRandom(mgr.buttonClickClips, 0.72f, 1.22f, 1.34f);
        }

        public static void PlayPopupOpen()
        {
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayOne(mgr.popupOpenClip, 0.75f, 1.0f);
        }

        public static void PlayPopupClose()
        {
            GameAudioManager mgr = GetOrCreate();
            // 略微降一点音高，做出轻木收尾“咚”的关闭感，和亮一点的按钮点击自然区分
            mgr?.PlayOne(mgr.popupCloseClip, 0.68f, 0.90f);
        }

        public static void PlayTransitionCover()
        {
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayOne(mgr.transitionCoverClip, 0.68f, 0.95f);
        }

        public static void PlayTransitionReveal()
        {
            GameAudioManager mgr = GetOrCreate();
            mgr?.PlayOne(mgr.transitionRevealClip, 0.72f, 1.02f);
        }

        public static void PlayReward()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null || mgr.rewardClip == null) return;
            // 原声风铃双音上扬，轻快悦耳
            mgr.StartCoroutine(mgr.PlayBellArpeggioRoutine(mgr.rewardClip, 0.68f, new[] { 1.26f, 1.50f }, 0.09f));
        }

        public static void PlayWin()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null || mgr.winClip == null) return;
            // 原声风铃三音上扬庆祝
            mgr.StartCoroutine(mgr.PlayBellArpeggioRoutine(mgr.winClip, 0.75f, new[] { 1.18f, 1.48f, 1.76f }, 0.11f));
        }

        public static void PlayLose()
        {
            GameAudioManager mgr = GetOrCreate();
            if (mgr == null || mgr.loseClip == null) return;
            // 低沉原木两声下行轻敲，柔和遗憾感
            mgr.StartCoroutine(mgr.PlayBellArpeggioRoutine(mgr.loseClip, 0.70f, new[] { 0.96f, 0.78f }, 0.14f));
        }

        private System.Collections.IEnumerator PlayBellArpeggioRoutine(AudioClip clip, float volumeScale, float[] pitches, float interval)
        {
            for (int i = 0; i < pitches.Length; i++)
            {
                PlayOne(clip, volumeScale, pitches[i]);
                if (i + 1 < pitches.Length)
                    yield return new WaitForSecondsRealtime(interval);
            }
        }

        #endregion

        private void PlayRandom(AudioClip[] clips, float volumeScale, float minPitch, float maxPitch)
        {
            if (clips == null || clips.Length == 0)
                return;

            AudioClip clip = clips[Random.Range(0, clips.Length)];
            PlayOne(clip, volumeScale, Random.Range(minPitch, maxPitch));
        }

        private void PlayOne(AudioClip clip, float volumeScale, float pitch)
        {
            if (_soundMuted || clip == null || _sfxPool == null || _sfxPool.Length == 0 || _soundVolume <= 0.001f)
                return;

            AudioSource src = _sfxPool[_sfxPoolIndex];
            _sfxPoolIndex = (_sfxPoolIndex + 1) % _sfxPool.Length;
            if (src == null)
                return;

            src.mute = false;
            src.volume = _soundVolume;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
        }
    }
}
