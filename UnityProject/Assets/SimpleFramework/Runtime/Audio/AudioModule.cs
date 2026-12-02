using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace SimpleFramework
{
    public enum AudioChannel
    {
        Music = 0,
        Sound = 1,
        UISound = 2,
    }

    /// <summary>
    /// 轻量音频模块：内置 BGM / 音效 / UI 音效三通道开关与音量自动持久化，音效播放器对象池复用。
    /// </summary>
    public sealed class AudioModule : Singleton<AudioModule>, IUpdate
    {
        private const string KeyMusicEnable = "SF_Audio_MusicEnable";
        private const string KeySoundEnable = "SF_Audio_SoundEnable";
        private const string KeyUISoundEnable = "SF_Audio_UISoundEnable";
        private const string KeyMusicVolume = "SF_Audio_MusicVolume";
        private const string KeySoundVolume = "SF_Audio_SoundVolume";
        private const string KeyUISoundVolume = "SF_Audio_UISoundVolume";

        private sealed class ActiveSfx
        {
            public AudioSource Source;
            public AudioChannel Channel;
            public float VolumeScale;
        }

        private GameObject _audioRoot;
        private AudioSource _musicSource;
        private string _currentMusicLocation;
        private AudioClip _currentMusicClip;

        private readonly Stack<AudioSource> _freeSources = new Stack<AudioSource>(16);
        private readonly List<ActiveSfx> _playingSfx = new List<ActiveSfx>(16);
        private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>(32);

        private bool _musicEnable = true;
        private bool _soundEnable = true;
        private bool _uiSoundEnable = true;
        private float _musicVolume = 1f;
        private float _soundVolume = 1f;
        private float _uiSoundVolume = 1f;

        public bool MusicEnable
        {
            get => _musicEnable;
            set
            {
                if (_musicEnable == value) return;
                _musicEnable = value;
                if (_musicSource != null) _musicSource.mute = !value;
                GameModule.Save.SetBool(KeyMusicEnable, value);
                GameModule.Save.Save();
            }
        }

        public bool SoundEnable
        {
            get => _soundEnable;
            set
            {
                if (_soundEnable == value) return;
                _soundEnable = value;
                RefreshActiveSfxState();
                GameModule.Save.SetBool(KeySoundEnable, value);
                GameModule.Save.Save();
            }
        }

        public bool UISoundEnable
        {
            get => _uiSoundEnable;
            set
            {
                if (_uiSoundEnable == value) return;
                _uiSoundEnable = value;
                RefreshActiveSfxState();
                GameModule.Save.SetBool(KeyUISoundEnable, value);
                GameModule.Save.Save();
            }
        }

        public float MusicVolume
        {
            get => _musicVolume;
            set
            {
                _musicVolume = Mathf.Clamp01(value);
                if (_musicSource != null) _musicSource.volume = _musicVolume;
                GameModule.Save.SetFloat(KeyMusicVolume, _musicVolume);
            }
        }

        public float SoundVolume
        {
            get => _soundVolume;
            set
            {
                _soundVolume = Mathf.Clamp01(value);
                RefreshActiveSfxState();
                GameModule.Save.SetFloat(KeySoundVolume, _soundVolume);
            }
        }

        public float UISoundVolume
        {
            get => _uiSoundVolume;
            set
            {
                _uiSoundVolume = Mathf.Clamp01(value);
                RefreshActiveSfxState();
                GameModule.Save.SetFloat(KeyUISoundVolume, _uiSoundVolume);
            }
        }

        protected override void OnInit()
        {
            _audioRoot = new GameObject("[AudioModule]");
            Object.DontDestroyOnLoad(_audioRoot);

            // 确保场景中至少有一个 AudioListener（若主相机已有则不重复挂载）
            if (Object.FindObjectOfType<AudioListener>() == null)
            {
                _audioRoot.AddComponent<AudioListener>();
            }

            _musicSource = _audioRoot.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = true;

            // 自动从本地持久化还原音量与静音设置
            var save = GameModule.Save;
            _musicEnable = save.GetBool(KeyMusicEnable, true);
            _soundEnable = save.GetBool(KeySoundEnable, true);
            _uiSoundEnable = save.GetBool(KeyUISoundEnable, true);
            _musicVolume = save.GetFloat(KeyMusicVolume, 1f);
            _soundVolume = save.GetFloat(KeySoundVolume, 1f);
            _uiSoundVolume = save.GetFloat(KeyUISoundVolume, 1f);

            _musicSource.mute = !_musicEnable;
            _musicSource.volume = _musicVolume;
        }

        public void Play(AudioChannel channel, string location, float volumeScale = 1f)
        {
            if (string.IsNullOrEmpty(location)) return;
            switch (channel)
            {
                case AudioChannel.Music:
                    PlayMusic(location);
                    break;
                case AudioChannel.Sound:
                    PlaySound(location, volumeScale);
                    break;
                case AudioChannel.UISound:
                    PlayUISound(location, volumeScale);
                    break;
            }
        }

        public void PlayMusic(string location, bool loop = true)
        {
            if (string.IsNullOrEmpty(location)) return;
            if (_currentMusicLocation == location && _musicSource.isPlaying) return;
            PlayMusicInternalAsync(location, loop).Forget();
        }

        public void StopMusic()
        {
            if (_musicSource != null) _musicSource.Stop();
            _currentMusicLocation = null;
        }

        public void PauseMusic()
        {
            if (_musicSource != null && _musicSource.isPlaying) _musicSource.Pause();
        }

        public void ResumeMusic()
        {
            if (_musicSource != null) _musicSource.UnPause();
        }

        public void PlaySound(string location, float volumeScale = 1f)
        {
            if (!_soundEnable || string.IsNullOrEmpty(location)) return;
            PlaySfxInternalAsync(AudioChannel.Sound, location, volumeScale).Forget();
        }

        public void PlayUISound(string location, float volumeScale = 1f)
        {
            if (!_uiSoundEnable || string.IsNullOrEmpty(location)) return;
            PlaySfxInternalAsync(AudioChannel.UISound, location, volumeScale).Forget();
        }

        public void OnUpdate()
        {
            for (int i = _playingSfx.Count - 1; i >= 0; i--)
            {
                var item = _playingSfx[i];
                if (item.Source == null || !item.Source.isPlaying)
                {
                    if (item.Source != null)
                    {
                        item.Source.clip = null;
                        _freeSources.Push(item.Source);
                    }
                    int last = _playingSfx.Count - 1;
                    if (i != last) _playingSfx[i] = _playingSfx[last];
                    _playingSfx.RemoveAt(last);
                }
            }
        }

        public void ClearCache()
        {
            foreach (var kv in _clipCache)
            {
                if (kv.Value != null) GameModule.Resource.UnloadAsset(kv.Value);
            }
            _clipCache.Clear();
        }

        /// <summary>
        /// 响应系统音频中断开始（如来电、语音、有声广告弹出）。
        /// </summary>
        public void PauseAllForInterruption()
        {
            AudioListener.pause = true;
            if (_musicSource != null && _musicSource.isPlaying)
            {
                _musicSource.Pause();
            }
        }

        /// <summary>
        /// 响应系统音频中断结束或小游戏切回前台：修复 iOS WebGL WebAudio 断流后 BGM 彻底静音的问题。
        /// </summary>
        public void RecoverAudioAfterInterruption()
        {
            if (GameModule.HasDriver && GameModule.Driver.IsGamePaused) return;

            AudioListener.pause = false;
            if (_musicSource != null && _currentMusicClip != null && _musicEnable)
            {
                _musicSource.mute = false;
                _musicSource.volume = _musicVolume;
                if (!_musicSource.isPlaying)
                {
                    _musicSource.UnPause();
                    if (!_musicSource.isPlaying)
                    {
                        _musicSource.Play();
                    }
                }
            }
        }

        protected override void OnRelease()
        {
            StopMusic();
            if (_currentMusicClip != null)
            {
                GameModule.Resource.UnloadAsset(_currentMusicClip);
                _currentMusicClip = null;
            }
            ClearCache();
            _playingSfx.Clear();
            _freeSources.Clear();
            if (_audioRoot != null)
            {
                Object.Destroy(_audioRoot);
                _audioRoot = null;
            }
        }

        private async UniTaskVoid PlayMusicInternalAsync(string location, bool loop)
        {
            _currentMusicLocation = location;
            var clip = await GameModule.Resource.LoadAssetAsync<AudioClip>(location);
            if (clip == null || _musicSource == null || _currentMusicLocation != location)
            {
                if (clip != null) GameModule.Resource.UnloadAsset(clip);
                return;
            }

            if (_currentMusicClip != null && _currentMusicClip != clip)
            {
                GameModule.Resource.UnloadAsset(_currentMusicClip);
            }

            _currentMusicClip = clip;
#if UNITY_EDITOR
            if (!EnsureEditorCanPlayClip(clip, location)) return;
#endif
            _musicSource.clip = clip;
            _musicSource.loop = loop;
            _musicSource.mute = !_musicEnable;
            _musicSource.volume = _musicVolume;
            _musicSource.Play();
        }

        private async UniTaskVoid PlaySfxInternalAsync(AudioChannel channel, string location, float volumeScale)
        {
            if (!_clipCache.TryGetValue(location, out var clip) || clip == null)
            {
                clip = await GameModule.Resource.LoadAssetAsync<AudioClip>(location);
                if (clip == null) return;
                _clipCache[location] = clip;
            }

            if (_audioRoot == null) return;
            bool enabled = channel == AudioChannel.UISound ? _uiSoundEnable : _soundEnable;
            if (!enabled) return;

#if UNITY_EDITOR
            if (!EnsureEditorCanPlayClip(clip, location)) return;
#endif
            var source = _freeSources.Count > 0 ? _freeSources.Pop() : _audioRoot.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.clip = clip;
            source.mute = false;
            float baseVol = channel == AudioChannel.UISound ? _uiSoundVolume : _soundVolume;
            source.volume = Mathf.Clamp01(baseVol * volumeScale);
            source.Play();

            _playingSfx.Add(new ActiveSfx
            {
                Source = source,
                Channel = channel,
                VolumeScale = volumeScale
            });
        }

        private void RefreshActiveSfxState()
        {
            for (int i = 0; i < _playingSfx.Count; i++)
            {
                var item = _playingSfx[i];
                if (item.Source == null) continue;
                bool isUi = item.Channel == AudioChannel.UISound;
                item.Source.mute = isUi ? !_uiSoundEnable : !_soundEnable;
                item.Source.volume = Mathf.Clamp01((isUi ? _uiSoundVolume : _soundVolume) * item.VolumeScale);
            }
        }

#if UNITY_EDITOR
        private static bool EnsureEditorCanPlayClip(AudioClip clip, string location)
        {
            if (clip == null) return false;
            if (clip.loadState == AudioDataLoadState.Loaded) return true;
            if (clip.loadState == AudioDataLoadState.Unloaded && clip.LoadAudioData() && clip.loadState != AudioDataLoadState.Failed)
            {
                return true;
            }

            Log.Warning($"[AudioModule] 跳过在桌面编辑器内解码 WebGL 专用 AAC 音频 \"{location}\"（浏览器/微信真机正常播放；短音效可在 AudioImporter 设为 PCM）。");
            return false;
        }
#endif
    }
}
