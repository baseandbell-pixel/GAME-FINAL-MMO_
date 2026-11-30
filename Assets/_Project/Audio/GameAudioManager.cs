using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// ศูนย์กลางระบบเสียงของเกม (AudioSystem_Hub.prefab — DontDestroyOnLoad):
///   - เชื่อมตรงกับแถบ Setting (Master / SFX / UI / BGM) ในเมนู [Esc] และบันทึกลง PlayerPrefs อัตโนมัติ
///   - รองรับทั้งการใส่คลิปเสียงใน GameAudioLibrary.asset และการต่อ Unity AudioMixerGroup (Optional) ใน Inspector
///   - มี AudioSource ชัดเจนแยกตามช่อง (BGM_AudioSource, UI_AudioSource, SFX_Pool_0..3) มองเห็นและปรับแต่งใน Prefab ได้ทันที
///   - ทำงานแบบ Safe No-Op เงียบสะอาด (0 Warning / 0 Error) เมื่อยังไม่ได้ใส่ไฟล์เสียง
/// </summary>
public sealed class GameAudioManager : MonoBehaviour
{
    private const string PrefMaster = "MMO_Audio_Master";
    private const string PrefSfx = "MMO_Audio_Sfx";
    private const string PrefUi = "MMO_Audio_Ui";
    private const string PrefBgm = "MMO_Audio_Bgm";
    private const string DefaultLibraryResourcePath = "Audio/GameAudioLibrary";
    private const int SfxPoolSize = 4;
    private const float CueSpamCooldown = 0.045f;

    public static GameAudioManager Instance { get; private set; }

    public static float MasterVolume { get; private set; } = 0.85f;
    public static float SfxVolume { get; private set; } = 0.90f;
    public static float UiVolume { get; private set; } = 0.85f;
    public static float BgmVolume { get; private set; } = 0.65f;

    public static event Action VolumeChanged;

    [Header("Audio Library (Sound Designer — ลากไฟล์เสียงใส่ใน Asset นี้ได้เลย)")]
    [SerializeField] private GameAudioLibrary library;

    [Header("Optional Unity AudioMixer Routing (ปล่อยว่างได้ — ถ้ามี Mixer ค่อยลากมาใส่)")]
    [SerializeField] private AudioMixerGroup bgmMixerGroup;
    [SerializeField] private AudioMixerGroup uiMixerGroup;
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Header("Audio Channel Sources (เชื่อมกับแถบ Setting Master/SFX/UI/BGM อัตโนมัติ)")]
    [SerializeField] private AudioSource _bgmSource;
    [SerializeField] private AudioSource _uiSource;
    [SerializeField] private AudioSource[] _sfxPool;

    private int _sfxCursor;
    private readonly float[] _lastCuePlayTime = new float[24];

    // สถานะ Crossfade BGM อย่างนุ่มนวล
    private AudioClip _pendingBgmClip;
    private float _bgmFadeMultiplier = 1f;
    private float _bgmFadeSpeed;
    private bool _fadingOutBgm;

    public GameAudioLibrary Library => library;
    public AudioSource BgmSource => _bgmSource;
    public AudioSource UiSource => _uiSource;
    public AudioMixerGroup SfxMixerGroup => sfxMixerGroup;

    public static float GetEffectiveSfxVolume() => Mathf.Clamp01(MasterVolume * SfxVolume);
    public static float GetEffectiveUiVolume() => Mathf.Clamp01(MasterVolume * UiVolume);
    public static float GetEffectiveBgmVolume()
    {
        float baseBgm = (Instance != null && Instance.library != null) ? Instance.library.bgmDefaultVolume : 0.45f;
        return Mathf.Clamp01(BgmVolume * baseBgm);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        VolumeChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureExists();
    }

    public static GameAudioManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GameAudioManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("[GameAudioManager]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GameAudioManager>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (transform.parent == null)
            DontDestroyOnLoad(gameObject);

        LoadSavedVolumes();
        if (library == null)
        {
            library = Resources.Load<GameAudioLibrary>(DefaultLibraryResourcePath);
        }

        EnsureInspectorAudioChannels();
        ApplyMixerRouting();
        ApplyVolumesInternal();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (_bgmSource == null || _bgmFadeSpeed <= 0f) return;

        float step = Time.unscaledDeltaTime * _bgmFadeSpeed;
        if (_fadingOutBgm)
        {
            _bgmFadeMultiplier = Mathf.MoveTowards(_bgmFadeMultiplier, 0f, step);
            ApplyBgmSourceVolume();
            if (_bgmFadeMultiplier <= 0.001f)
            {
                _fadingOutBgm = false;
                if (_pendingBgmClip != null)
                {
                    _bgmSource.clip = _pendingBgmClip;
                    _pendingBgmClip = null;
                    _bgmSource.Play();
                }
                else
                {
                    _bgmSource.Stop();
                    _bgmFadeSpeed = 0f;
                }
            }
        }
        else if (_bgmFadeMultiplier < 1f)
        {
            _bgmFadeMultiplier = Mathf.MoveTowards(_bgmFadeMultiplier, 1f, step);
            ApplyBgmSourceVolume();
            if (_bgmFadeMultiplier >= 0.999f)
                _bgmFadeSpeed = 0f;
        }
    }

    /// <summary>
    /// สร้างและผูก AudioSource ประจำช่องเสียง (ใช้ได้ทั้งตอนรันจริงและตอนสร้าง Prefab AudioSystem_Hub)
    /// </summary>
    public void EnsureInspectorAudioChannels()
    {
        if (_uiSource == null) _uiSource = FindOrCreate2DSource("UI_AudioSource", loop: false);
        if (_bgmSource == null) _bgmSource = FindOrCreate2DSource("BGM_AudioSource", loop: true);

        if (_sfxPool == null || _sfxPool.Length != SfxPoolSize)
        {
            var pool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                pool[i] = FindOrCreate2DSource($"SFX_Pool_{i}", loop: false);
            }
            _sfxPool = pool;
        }
        else
        {
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (_sfxPool[i] == null)
                    _sfxPool[i] = FindOrCreate2DSource($"SFX_Pool_{i}", loop: false);
            }
        }
    }

    private AudioSource FindOrCreate2DSource(string childName, bool loop)
    {
        Transform existing = transform.Find(childName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(childName);
        if (existing == null) go.transform.SetParent(transform, false);

        var src = go.GetComponent<AudioSource>();
        if (src == null) src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f;
        return src;
    }

    private void ApplyMixerRouting()
    {
        if (_bgmSource != null && bgmMixerGroup != null) _bgmSource.outputAudioMixerGroup = bgmMixerGroup;
        if (_uiSource != null && uiMixerGroup != null) _uiSource.outputAudioMixerGroup = uiMixerGroup;
        if (_sfxPool != null && sfxMixerGroup != null)
        {
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (_sfxPool[i] != null) _sfxPool[i].outputAudioMixerGroup = sfxMixerGroup;
            }
        }
    }

    public static void SetLibrary(GameAudioLibrary newLibrary)
    {
        EnsureExists().library = newLibrary;
        EnsureExists().ApplyVolumesInternal();
    }

    public static void SetMasterVolume(float value)
    {
        MasterVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefMaster, MasterVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetSfxVolume(float value)
    {
        SfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefSfx, SfxVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetUiVolume(float value)
    {
        UiVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefUi, UiVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetBgmVolume(float value)
    {
        BgmVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefBgm, BgmVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    private static void LoadSavedVolumes()
    {
        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, 0.85f));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, 0.90f));
        UiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefUi, 0.85f));
        BgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgm, 0.65f));
    }

    private void ApplyVolumesInternal()
    {
        // MasterVolume คุมทั้ง AudioListener (กระทบทุก AudioSource 2D/3D) และแจ้งเตือนผ่าน VolumeChanged
        AudioListener.volume = MasterVolume;
        ApplyBgmSourceVolume();
    }

    private void ApplyBgmSourceVolume()
    {
        if (_bgmSource == null) return;
        float baseBgm = library != null ? library.bgmDefaultVolume : 0.45f;
        _bgmSource.volume = Mathf.Clamp01(BgmVolume * baseBgm * _bgmFadeMultiplier);
    }

    /// <summary>
    /// เล่นเสียงตามคิวที่กำหนด (หากยังไม่ได้ใส่ไฟล์เสียงใน GameAudioLibrary.asset จะข้ามแบบเงียบ 0 Warning / 0 Error)
    /// </summary>
    public static void Play(GameSfxCue cue)
    {
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        int cueIdx = (int)cue;
        float now = Time.unscaledTime;
        if (cueIdx >= 0 && cueIdx < mgr._lastCuePlayTime.Length)
        {
            if (now - mgr._lastCuePlayTime[cueIdx] < CueSpamCooldown) return;
            mgr._lastCuePlayTime[cueIdx] = now;
        }

        GameSfxEntry entry = mgr.library.GetEntry(cue);
        if (entry.clip == null) return;

        bool isUi = GameAudioLibrary.IsUiChannel(cue);
        float channelVol = isUi ? UiVolume : SfxVolume;
        float finalVol = Mathf.Clamp01((entry.volume <= 0f ? 1f : entry.volume) * channelVol);
        if (finalVol <= 0.001f) return;

        AudioSource src = isUi ? mgr._uiSource : mgr.NextSfxSource();
        if (src == null) return;

        float minP = entry.pitchMin > 0.1f ? entry.pitchMin : 1f;
        float maxP = entry.pitchMax >= minP ? entry.pitchMax : minP;
        src.pitch = UnityEngine.Random.Range(minP, maxP);
        src.PlayOneShot(entry.clip, finalVol);
    }

    /// <summary>
    /// สลับเพลงพื้นหลัง (BGM) แบบ Smooth Crossfade (หาก clip == null จะไม่ทำอะไร)
    /// </summary>
    public static void CrossfadeBgm(AudioClip clip, float fadeSeconds = 1.0f)
    {
        if (clip == null) return;
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr._bgmSource == null) return;
        if (mgr._bgmSource.clip == clip && mgr._bgmSource.isPlaying && !mgr._fadingOutBgm) return;

        if (!mgr._bgmSource.isPlaying || fadeSeconds <= 0.05f)
        {
            mgr._bgmSource.clip = clip;
            mgr._bgmFadeMultiplier = 1f;
            mgr._fadingOutBgm = false;
            mgr._bgmFadeSpeed = 0f;
            mgr.ApplyBgmSourceVolume();
            mgr._bgmSource.Play();
            return;
        }

        mgr._pendingBgmClip = clip;
        mgr._fadingOutBgm = true;
        mgr._bgmFadeSpeed = 1f / Mathf.Max(0.1f, fadeSeconds * 0.5f);
    }

    public static void PlayBgm(AudioClip clip) => CrossfadeBgm(clip, 0.8f);

    public static void StopBgm()
    {
        if (Instance != null && Instance._bgmSource != null && Instance._bgmSource.isPlaying)
            Instance._bgmSource.Stop();
    }

    private AudioSource NextSfxSource()
    {
        if (_sfxPool == null || _sfxPool.Length == 0) return _uiSource;
        var src = _sfxPool[_sfxCursor % _sfxPool.Length];
        _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
        return src;
    }
}
