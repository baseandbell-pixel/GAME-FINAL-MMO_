using System;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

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
    private const string PrefAudioCalVersion = "MMO_Audio_CalV2";
    private const string DefaultLibraryResourcePath = "Audio/GameAudioLibrary";
    private const int SfxPoolSize = 4;
    private const int SpatialSfxPoolSize = 4;
    private const float CueSpamCooldown = 0.045f;

    // ค่าเริ่มต้นที่ฟังสบายหูตั้งแต่เปิดเกมครั้งแรก + เพดาน Headroom ป้องกันเสียงดังเกินแม้ปรับสไลเดอร์สุด 100%
    public const float DefaultMasterVolume = 0.50f;
    public const float DefaultSfxVolume = 0.60f;
    public const float DefaultUiVolume = 0.55f;
    public const float DefaultBgmVolume = 0.45f;
    public const float MaxMasterGainHeadroom = 0.55f;
    private const float PerceptualCurvePower = 1.45f;

    public static GameAudioManager Instance { get; private set; }

    public static float MasterVolume { get; private set; } = DefaultMasterVolume;
    public static float SfxVolume { get; private set; } = DefaultSfxVolume;
    public static float UiVolume { get; private set; } = DefaultUiVolume;
    public static float BgmVolume { get; private set; } = DefaultBgmVolume;

    public static float ComputePerceptualGain(float sliderValue)
    {
        float v = Mathf.Clamp01(sliderValue);
        return v <= 0.001f ? 0f : Mathf.Pow(v, PerceptualCurvePower);
    }

    public static float ComputeListenerVolume(float masterSlider)
    {
        return Mathf.Clamp01(ComputePerceptualGain(masterSlider) * MaxMasterGainHeadroom);
    }

    public static float GetChannelSfxGain()
    {
        EnsureLoaded();
        return ComputePerceptualGain(SfxVolume);
    }

    public static float GetChannelUiGain()
    {
        EnsureLoaded();
        return ComputePerceptualGain(UiVolume);
    }

    private static bool _volumesLoaded;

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
    private AudioSource[] _spatialSfxPool;

    private AudioSource _fishingCueSource;
    private AudioSource _fishingTickSource;
    private int _sfxCursor;
    private int _spatialCursor;
    private readonly float[] _lastCuePlayTime = new float[Enum.GetValues(typeof(GameSfxCue)).Length];

    // สถานะ Crossfade BGM อย่างนุ่มนวล
    private AudioClip _pendingBgmClip;
    private float _bgmFadeMultiplier = 1f;
    private float _bgmFadeSpeed;
    private bool _fadingOutBgm;

    public GameAudioLibrary Library => library;
    public AudioSource BgmSource => _bgmSource;
    public AudioSource UiSource => _uiSource;
    public AudioMixerGroup SfxMixerGroup => sfxMixerGroup;

    public static float GetEffectiveSfxVolume()
    {
        EnsureLoaded();
        return Mathf.Clamp01(ComputeListenerVolume(MasterVolume) * ComputePerceptualGain(SfxVolume));
    }

    public static float GetEffectiveUiVolume()
    {
        EnsureLoaded();
        return Mathf.Clamp01(ComputeListenerVolume(MasterVolume) * ComputePerceptualGain(UiVolume));
    }

    public static float GetEffectiveBgmVolume()
    {
        EnsureLoaded();
        float baseBgm = (Instance != null && Instance.library != null) ? Instance.library.bgmDefaultVolume : 0.45f;
        return Mathf.Clamp01(ComputePerceptualGain(BgmVolume) * baseBgm);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        _volumesLoaded = false;
        VolumeChanged = null;
        s_critHitClip = null;
        s_uiHoverClip = null;
        s_sharedMenuBgmClip = null;
        Array.Clear(s_proceduralClips, 0, s_proceduralClips.Length);
        Array.Clear(s_fishingClips, 0, s_fishingClips.Length);
    }

    public static void EnsureLoaded()
    {
        if (_volumesLoaded) return;
        _volumesLoaded = true;
        LoadSavedVolumes();
        AudioListener.volume = ComputeListenerVolume(MasterVolume);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureExists();
    }

    public static GameAudioManager EnsureExists()
    {
        EnsureLoaded();
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GameAudioManager>();
        if (existing != null)
        {
            Instance = existing;
            existing.ApplyVolumesInternal();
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
        if (transform.parent != null)
            transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);

        EnsureLoaded();
        if (library == null)
        {
            library = Resources.Load<GameAudioLibrary>(DefaultLibraryResourcePath);
        }

        EnsureInspectorAudioChannels();
        ApplyMixerRouting();
        ApplyVolumesInternal();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        VolumeChanged?.Invoke();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureLoaded();
        EnsureInspectorAudioChannels();
        ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public void SyncVolumesNow()
    {
        EnsureLoaded();
        ApplyVolumesInternal();
        VolumeChanged?.Invoke();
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

    private AudioSource _footstepLeftSource;
    private AudioSource _footstepRightSource;
    private int _footstepAltIndex;
    private static AudioClip s_rawGroundFootstepRef;
    private static AudioClip s_cleanGroundFootstepClip;
    private static AudioClip s_rawGrassFootstepRef;
    private static AudioClip s_cleanGrassFootstepClip;

    /// <summary>
    /// สร้างและผูก AudioSource ประจำช่องเสียง (ใช้ได้ทั้งตอนรันจริงและตอนสร้าง Prefab AudioSystem_Hub)
    /// </summary>
    public void EnsureInspectorAudioChannels()
    {
        if (_uiSource == null) _uiSource = FindOrCreate2DSource("UI_AudioSource", loop: false);
        if (_bgmSource == null) _bgmSource = FindOrCreate2DSource("BGM_AudioSource", loop: true);
        if (_footstepLeftSource == null) _footstepLeftSource = FindOrCreate2DSource("Footstep_L_AudioSource", loop: false);
        if (_footstepRightSource == null) _footstepRightSource = FindOrCreate2DSource("Footstep_R_AudioSource", loop: false);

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

        if (_spatialSfxPool == null || _spatialSfxPool.Length != SpatialSfxPoolSize)
        {
            _spatialSfxPool = new AudioSource[SpatialSfxPoolSize];
            for (int i = 0; i < SpatialSfxPoolSize; i++)
                _spatialSfxPool[i] = FindOrCreate3DSource($"SFX_Spatial_{i}");
        }
    }

    private AudioSource FindOrCreate3DSource(string childName)
    {
        var src = FindOrCreate2DSource(childName, loop: false);
        src.spatialBlend = 0.80f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 3f;
        src.maxDistance = 34f;
        return src;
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
        if (_spatialSfxPool != null && sfxMixerGroup != null)
        {
            for (int i = 0; i < _spatialSfxPool.Length; i++)
            {
                if (_spatialSfxPool[i] != null) _spatialSfxPool[i].outputAudioMixerGroup = sfxMixerGroup;
            }
        }
        if (_fishingCueSource != null && sfxMixerGroup != null) _fishingCueSource.outputAudioMixerGroup = sfxMixerGroup;
        if (_fishingTickSource != null && sfxMixerGroup != null) _fishingTickSource.outputAudioMixerGroup = sfxMixerGroup;
    }

    public static void SetLibrary(GameAudioLibrary newLibrary)
    {
        EnsureExists().library = newLibrary;
        EnsureExists().ApplyVolumesInternal();
    }

    public static void SetMasterVolume(float value)
    {
        EnsureLoaded();
        MasterVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefMaster, MasterVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetSfxVolume(float value)
    {
        EnsureLoaded();
        SfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefSfx, SfxVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetUiVolume(float value)
    {
        EnsureLoaded();
        UiVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefUi, UiVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    public static void SetBgmVolume(float value)
    {
        EnsureLoaded();
        BgmVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(PrefBgm, BgmVolume);
        PlayerPrefs.Save();
        EnsureExists().ApplyVolumesInternal();
        VolumeChanged?.Invoke();
    }

    private static void LoadSavedVolumes()
    {
        bool migrated = PlayerPrefs.GetInt(PrefAudioCalVersion, 0) >= 2;
        if (!migrated)
        {
            bool hasOld = PlayerPrefs.HasKey(PrefMaster);
            float oldM = PlayerPrefs.GetFloat(PrefMaster, 0.85f);
            float oldS = PlayerPrefs.GetFloat(PrefSfx, 0.90f);
            float oldU = PlayerPrefs.GetFloat(PrefUi, 0.85f);
            float oldB = PlayerPrefs.GetFloat(PrefBgm, 0.65f);
            bool wasLegacyDefault = !hasOld || (Mathf.Approximately(oldM, 0.85f) && Mathf.Approximately(oldS, 0.90f) && Mathf.Approximately(oldU, 0.85f) && Mathf.Approximately(oldB, 0.65f));
            if (wasLegacyDefault)
            {
                MasterVolume = DefaultMasterVolume;
                SfxVolume = DefaultSfxVolume;
                UiVolume = DefaultUiVolume;
                BgmVolume = DefaultBgmVolume;
                PlayerPrefs.SetFloat(PrefMaster, MasterVolume);
                PlayerPrefs.SetFloat(PrefSfx, SfxVolume);
                PlayerPrefs.SetFloat(PrefUi, UiVolume);
                PlayerPrefs.SetFloat(PrefBgm, BgmVolume);
            }
            else
            {
                MasterVolume = Mathf.Clamp01(oldM);
                SfxVolume = Mathf.Clamp01(oldS);
                UiVolume = Mathf.Clamp01(oldU);
                BgmVolume = Mathf.Clamp01(oldB);
            }
            PlayerPrefs.SetInt(PrefAudioCalVersion, 2);
            PlayerPrefs.Save();
            return;
        }

        MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, DefaultMasterVolume));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, DefaultSfxVolume));
        UiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefUi, DefaultUiVolume));
        BgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgm, DefaultBgmVolume));
    }

    private void ApplyVolumesInternal()
    {
        // ใช้ perceptual curve + headroom cap เพื่อให้ 100% ดังพอดีไม่แสบหู และค่าเริ่มต้น 50% สบายหูทันที
        AudioListener.volume = ComputeListenerVolume(MasterVolume);
        ApplyBgmSourceVolume();
    }

    private void ApplyBgmSourceVolume()
    {
        if (_bgmSource == null) return;
        float baseBgm = library != null ? library.bgmDefaultVolume : 0.45f;
        _bgmSource.volume = Mathf.Clamp01(ComputePerceptualGain(BgmVolume) * baseBgm * _bgmFadeMultiplier);
    }

    /// <summary>
    /// เล่นเสียงตามคิวที่กำหนด (หากยังไม่ได้ใส่ไฟล์เสียงใน GameAudioLibrary.asset จะข้ามแบบเงียบ 0 Warning / 0 Error)
    /// </summary>
    public static void Play(GameSfxCue cue)
    {
        EnsureLoaded();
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
        AudioClip realClip = entry.PickRandomClip();
        AudioClip clipToPlay = realClip != null ? realClip : GetOrCreateProceduralClip(cue);
        if (clipToPlay == null) return;

        bool isUi = GameAudioLibrary.IsUiChannel(cue);
        float channelVol = isUi ? ComputePerceptualGain(UiVolume) : ComputePerceptualGain(SfxVolume);
        float fallbackScale = realClip != null ? 1f : 0.72f;
        float finalVol = Mathf.Clamp01((entry.volume <= 0f ? 1f : entry.volume) * channelVol * fallbackScale);
        if (finalVol <= 0.001f) return;

        AudioSource src = isUi ? mgr._uiSource : mgr.NextSfxSource();
        if (src == null) return;

        float minP = entry.pitchMin > 0.1f ? entry.pitchMin : 1f;
        float maxP = entry.pitchMax >= minP ? entry.pitchMax : minP;
        src.pitch = UnityEngine.Random.Range(minP, maxP);
        src.PlayOneShot(clipToPlay, finalVol);
    }

    private float _lastUiHoverPlayTime = -10f;
    private float _lastSpatialPlayTime = -10f;

    /// <summary>เล่นเสียงแบบ 3D Spatial Audio ณ ตำแหน่งในโลกจริง (สำหรับระเบิด/การโจมตีระยะไกล/Co-op)</summary>
    public static void PlayAtPoint(GameSfxCue cue, Vector3 worldPos, float spatialBlend = 0.80f, float volumeScale = 1f)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        float now = Time.unscaledTime;
        if (now - mgr._lastSpatialPlayTime < CueSpamCooldown) return;
        mgr._lastSpatialPlayTime = now;

        GameSfxEntry entry = mgr.library.GetEntry(cue);
        AudioClip realClip = entry.PickRandomClip();
        AudioClip clipToPlay = realClip != null ? realClip : GetOrCreateProceduralClip(cue);
        if (clipToPlay == null) return;

        PlayClipAtPointInternal(mgr, clipToPlay, entry, worldPos, spatialBlend, volumeScale);
    }

    public static void PlaySkill3(bool isMage)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        GameSfxEntry specialized = isMage ? mgr.library.skill3AstralBlink : mgr.library.skill3SolarBastion;
        AudioClip clip = specialized.PickRandomClip();
        if (clip != null)
        {
            PlayEntry2D(mgr, specialized, clip, isUi: false);
            return;
        }
        Play(GameSfxCue.Skill3Cast);
    }

    public static void PlayCometImpact(Vector3 worldPos)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        // ลดความดังเสียงอันติสำหรับผู้เล่นคนอื่นที่อยู่ห่างออกไป และใช้ 3D Spatial เต็ม 1.0 (ไม่ดังลั่นทั้งแมพ!)
        float volScale = 0.85f;
        var local = PlayerCombat.Local;
        if (local != null)
        {
            float dist = Vector3.Distance(local.transform.position, worldPos);
            if (dist > 28f) return;
            if (dist > 8f) volScale = Mathf.Lerp(0.50f, 0.16f, (dist - 8f) / 20f);
        }

        GameSfxEntry entry = mgr.library.cometImpact;
        AudioClip clip = entry.PickRandomClip();
        if (clip != null)
        {
            PlayClipAtPointInternal(mgr, clip, entry, worldPos, 1.0f, volScale);
            return;
        }
        PlayAtPoint(GameSfxCue.MageCometCast, worldPos, 1.0f, volScale * 0.85f);
    }

    /// <summary>
    /// เล่นเสียงฝีเท้าแบบนุ่มนวลตรงจังหวะ 0ms Latency:
    /// - ตัดช่วงเงียบต้นคลิป MP3 และตัดหางเสียงซ้ำของ GrassWalk.MP3 ให้เหลือ 1 ก้าวคมๆ พร้อม Fade-In/Fade-Out เนียนๆ
    /// - สลับช่องซ้าย/ขวา (2 AudioSource) เพื่อไม่ให้ตัดหางเสียงก้าวเก่าจนเกิดเสียงแกรก และแยกโทนซ้าย-ขวาให้เป็นธรรมชาติ
    /// </summary>
    public static void PlayFootstep(bool isSprinting, bool isGrass = false, int stepSide = 0, bool isCrouching = false)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        GameSfxEntry entry = isGrass ? mgr.library.footstepGrass : mgr.library.footstep;
        AudioClip rawClip = entry.PickRandomClip();
        if (rawClip == null)
        {
            isGrass = false;
            entry = mgr.library.footstep;
            rawClip = entry.PickRandomClip() ?? GetOrCreateProceduralClip(GameSfxCue.Footstep);
        }
        if (rawClip == null) return;

        AudioClip clip = GetOrBuildCleanFootstepClip(rawClip, isGrass);

        float baseVol = entry.volume <= 0f ? 0.45f : entry.volume;
        float stanceVol = isCrouching ? 0.58f : (isSprinting ? 1.12f : 0.84f);
        float sideJitter = UnityEngine.Random.Range(0.94f, 1.05f);
        float finalVol = Mathf.Clamp01(baseVol * SfxVolume * stanceVol * sideJitter);
        if (finalVol <= 0.001f) return;

        // เลือกช่องซ้าย/ขวาสลับกันให้หางเสียง fade-out นุ่มนวลไม่ถูก Stop ตัดกลางอากาศ
        bool useLeft = stepSide < 0 || (stepSide == 0 && (mgr._footstepAltIndex++ & 1) == 0);
        AudioSource src = useLeft
            ? (mgr._footstepLeftSource ?? mgr.NextSfxSource())
            : (mgr._footstepRightSource ?? mgr.NextSfxSource());
        if (src == null) return;

        // แยกโทน Pitch ซ้ายต่ำกว่าขวานิดๆ + วิ่งเร็วสูงขึ้นเล็กน้อย ฟังลื่นเป็นธรรมชาติไม่เหมือนเครื่องจักร
        float sidePitch = useLeft ? UnityEngine.Random.Range(0.955f, 0.995f) : UnityEngine.Random.Range(1.005f, 1.045f);
        float stancePitch = isCrouching ? -0.07f : (isSprinting ? 0.055f : 0f);
        src.pitch = Mathf.Clamp(sidePitch + stancePitch, 0.80f, 1.25f);
        src.volume = 1f;
        src.PlayOneShot(clip, finalVol);
    }

    private static AudioClip GetOrBuildCleanFootstepClip(AudioClip raw, bool isGrass)
    {
        if (raw == null) return null;
        if (isGrass && s_rawGrassFootstepRef == raw && s_cleanGrassFootstepClip != null)
            return s_cleanGrassFootstepClip;
        if (!isGrass && s_rawGroundFootstepRef == raw && s_cleanGroundFootstepClip != null)
            return s_cleanGroundFootstepClip;

        if (raw.loadState == AudioDataLoadState.Unloaded)
            raw.LoadAudioData();

        AudioClip built = raw;
        if (raw.loadState == AudioDataLoadState.Loaded && raw.loadType == AudioClipLoadType.DecompressOnLoad && raw.samples > 64)
        {
            int channels = Mathf.Max(1, raw.channels);
            int freq = Mathf.Max(8000, raw.frequency);
            int totalFrames = raw.samples;
            float[] data = new float[totalFrames * channels];
            if (raw.GetData(data, 0))
            {
                float peak = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    float a = Mathf.Abs(data[i]);
                    if (a > peak) peak = a;
                }

                if (peak > 0.005f)
                {
                    // หาจุดเริ่มเสียงจริง (ข้าม MP3 encoder silence เพื่อให้ลงจังหวะ 0ms ทันทีที่เท้าแตะพื้น)
                    float startThresh = peak * (isGrass ? 0.16f : 0.12f);
                    int firstFrame = 0;
                    for (int f = 0; f < totalFrames; f++)
                    {
                        float frameAmp = 0f;
                        int baseIdx = f * channels;
                        for (int c = 0; c < channels; c++)
                        {
                            float a = Mathf.Abs(data[baseIdx + c]);
                            if (a > frameAmp) frameAmp = a;
                        }
                        if (frameAmp >= startThresh)
                        {
                            firstFrame = f;
                            break;
                        }
                    }

                    int preRollFrames = Mathf.RoundToInt(freq * (isGrass ? 0.008f : 0.004f));
                    int startFrame = Mathf.Max(0, firstFrame - preRollFrames);

                    // ตัดความยาวให้เหลือ 1 ก้าวคมๆ (GrassWalk.MP3 มีเสียงสวบซ้ำ 2-3 ครั้ง ตัดเหลือ 0.165 วิให้นุ่มและตรงจังหวะ!)
                    float maxDurSec = isGrass ? 0.165f : 0.185f;
                    int outFrames = Mathf.Clamp(totalFrames - startFrame, 64, Mathf.RoundToInt(freq * maxDurSec));
                    float[] trimmed = new float[outFrames * channels];
                    int fadeInFrames = Mathf.Clamp(Mathf.RoundToInt(freq * (isGrass ? 0.012f : 0.004f)), 1, outFrames / 4);
                    int fadeOutFrames = Mathf.Clamp(Mathf.RoundToInt(freq * (isGrass ? 0.072f : 0.055f)), 1, outFrames / 2);

                    // Normalize ระดับเบา-ดังระหว่างหญ้ากับพื้นให้สมูทกลมกลืนกัน
                    float normGain = isGrass ? Mathf.Clamp(0.68f / peak, 0.55f, 1.35f) : Mathf.Clamp(0.78f / peak, 0.55f, 1.35f);

                    for (int f = 0; f < outFrames; f++)
                    {
                        float env = 1f;
                        if (f < fadeInFrames)
                        {
                            float t = f / (float)fadeInFrames;
                            env *= 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);
                        }
                        int fromEnd = outFrames - 1 - f;
                        if (fromEnd < fadeOutFrames)
                        {
                            float t = fromEnd / (float)fadeOutFrames;
                            env *= 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI);
                        }

                        int srcBase = (startFrame + f) * channels;
                        int dstBase = f * channels;
                        float g = env * normGain;
                        for (int c = 0; c < channels; c++)
                            trimmed[dstBase + c] = Mathf.Clamp(data[srcBase + c] * g, -0.98f, 0.98f);
                    }

                    var cleanClip = AudioClip.Create(isGrass ? "CleanFootstep_Grass" : "CleanFootstep_Ground", outFrames, channels, freq, false);
                    cleanClip.SetData(trimmed, 0);
                    built = cleanClip;
                }
            }
        }

        if (isGrass) { s_rawGrassFootstepRef = raw; s_cleanGrassFootstepClip = built; }
        else { s_rawGroundFootstepRef = raw; s_cleanGroundFootstepClip = built; }
        return built;
    }

    public static void PlayLowHpHeartbeat()
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        AudioClip clip = mgr.library.lowHpHeartbeat.PickRandomClip();
        if (clip != null)
            PlayEntry2D(mgr, mgr.library.lowHpHeartbeat, clip, isUi: false, volumeScale: 1.0f);
    }

    private static void PlayEntry2D(GameAudioManager mgr, GameSfxEntry entry, AudioClip clip, bool isUi, float volumeScale = 1f)
    {
        if (mgr == null || clip == null) return;
        float channelVol = isUi ? UiVolume : SfxVolume;
        float finalVol = Mathf.Clamp01((entry.volume <= 0f ? 1f : entry.volume) * channelVol * volumeScale);
        if (finalVol <= 0.001f) return;

        AudioSource src = isUi ? mgr._uiSource : mgr.NextSfxSource();
        if (src == null) return;

        float minP = entry.pitchMin > 0.1f ? entry.pitchMin : 1f;
        float maxP = entry.pitchMax >= minP ? entry.pitchMax : minP;
        src.pitch = UnityEngine.Random.Range(minP, maxP);
        src.PlayOneShot(clip, finalVol);
    }

    private static void PlayClipAtPointInternal(GameAudioManager mgr, AudioClip clip, GameSfxEntry entry, Vector3 worldPos, float spatialBlend, float volumeScale)
    {
        if (mgr == null || clip == null) return;
        float finalVol = Mathf.Clamp01((entry.volume <= 0f ? 1f : entry.volume) * SfxVolume * volumeScale);
        if (finalVol <= 0.001f) return;

        AudioSource src = mgr.NextSpatialSfxSource();
        if (src == null) return;
        src.transform.position = worldPos;
        src.spatialBlend = Mathf.Clamp01(spatialBlend);
        float minP = entry.pitchMin > 0.1f ? entry.pitchMin : 1f;
        float maxP = entry.pitchMax >= minP ? entry.pitchMax : minP;
        src.pitch = UnityEngine.Random.Range(minP, maxP);
        src.PlayOneShot(clip, finalVol);
    }

    /// <summary>เล่นเสียงโจมตีมอนสเตอร์แบบหนักแน่นสไตล์ MMORPG (แยกเสียงตีธรรมดา vs คริติคอลหนัก พร้อม Spam Guard)</summary>
    public static void PlayCombatHit(bool isCrit)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr.library == null) return;

        float now = Time.unscaledTime;
        if (now - mgr._lastCuePlayTime[(int)GameSfxCue.SwordHit] < CueSpamCooldown) return;
        mgr._lastCuePlayTime[(int)GameSfxCue.SwordHit] = now;

        GameSfxEntry entry = mgr.library.GetEntry(GameSfxCue.SwordHit);
        AudioClip realHit = entry.PickRandomClip();
        if (realHit != null)
        {
            AudioSource s = mgr.NextSfxSource();
            if (s == null) return;
            float v = Mathf.Clamp01((entry.volume <= 0f ? 1f : entry.volume) * SfxVolume * (isCrit ? 1.12f : 0.95f));
            if (v <= 0.001f) return;
            s.pitch = isCrit ? UnityEngine.Random.Range(0.84f, 0.92f) : UnityEngine.Random.Range(0.95f, 1.05f);
            s.PlayOneShot(realHit, v);
            return;
        }

        if (isCrit && s_critHitClip == null)
            s_critHitClip = BuildFleshSlashHitClip("Proc_CritHit", ProcSampleRate, 0.25f, 118f, 34f, 0.92f, true);

        AudioClip clip = isCrit ? s_critHitClip : GetOrCreateProceduralClip(GameSfxCue.SwordHit);
        if (clip == null) return;
        float finalVol = Mathf.Clamp01(SfxVolume * (isCrit ? 0.85f : 0.78f));
        if (finalVol <= 0.001f) return;

        AudioSource src = mgr.NextSfxSource();
        if (src == null) return;
        src.pitch = isCrit ? UnityEngine.Random.Range(0.92f, 1.00f) : UnityEngine.Random.Range(0.94f, 1.06f);
        src.PlayOneShot(clip, finalVol);
    }

    /// <summary>เล่นเสียง Hover เมนูเบาๆ แบบนุ่มนวล (พร้อม Spam Guard)</summary>
    public static void PlayUiHover()
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null || mgr._uiSource == null) return;

        float now = Time.unscaledTime;
        if (now - mgr._lastUiHoverPlayTime < 0.055f) return;
        mgr._lastUiHoverPlayTime = now;

        AudioClip realHover = mgr.library != null ? mgr.library.uiHover.PickRandomClip() : null;
        if (realHover != null)
        {
            PlayEntry2D(mgr, mgr.library.uiHover, realHover, isUi: true, volumeScale: 1.0f);
            return;
        }

        float finalVol = Mathf.Clamp01(UiVolume * 0.22f);
        if (finalVol <= 0.001f) return;

        if (s_uiHoverClip == null)
            s_uiHoverClip = BuildWarmUiTone("Proc_UiHover", ProcSampleRate, 0.042f, 390f, 440f, 0.35f);

        mgr._uiSource.pitch = UnityEngine.Random.Range(0.98f, 1.03f);
        mgr._uiSource.PlayOneShot(s_uiHoverClip, finalVol);
    }

    private const int ProcSampleRate = 44100;
    private static readonly AudioClip[] s_proceduralClips = new AudioClip[32];
    private static AudioClip s_critHitClip;
    private static AudioClip s_uiHoverClip;
    private static AudioClip s_sharedMenuBgmClip;

    public static void SetSharedMenuBgm(AudioClip clip)
    {
        if (clip != null) s_sharedMenuBgmClip = clip;
    }

    public static AudioClip GetSharedMenuBgm() => s_sharedMenuBgmClip;

    /// <summary>
    /// สร้างเสียงสังเคราะห์ PCM 44.1kHz สไตล์ MMORPG ผจญภัยที่ผ่าน Low-Pass / Band-Pass Filter และ Soft Saturation
    /// เพื่อให้โทนเสียงหนักแน่น อบอุ่น สมจริง ไม่มีเสียงแหลมแสบหูหรือเสียงซ่าเหมือน AI แบบเดิม
    /// </summary>
    private static AudioClip GetOrCreateProceduralClip(GameSfxCue cue)
    {
        int idx = (int)cue;
        if (idx < 0 || idx >= s_proceduralClips.Length) return null;
        if (s_proceduralClips[idx] != null) return s_proceduralClips[idx];

        const int sr = ProcSampleRate;
        AudioClip clip = cue switch
        {
            GameSfxCue.UiClick => BuildWarmUiTone("Proc_UiClick", sr, 0.055f, 420f, 310f, 0.45f),
            GameSfxCue.UiOpen => BuildWarmLuteChord("Proc_UiOpen", sr, 0.14f, new[] { 330f, 440f }, 0.42f),
            GameSfxCue.UiClose => BuildWarmUiTone("Proc_UiClose", sr, 0.09f, 390f, 245f, 0.42f),
            GameSfxCue.ItemLock => BuildWarmUiTone("Proc_ItemLock", sr, 0.08f, 360f, 280f, 0.42f),
            GameSfxCue.Warning => BuildWarmUiTone("Proc_Warning", sr, 0.20f, 220f, 165f, 0.52f),
            GameSfxCue.ShopBuy => BuildWarmLuteChord("Proc_ShopBuy", sr, 0.24f, new[] { 392f, 493.88f, 587.33f }, 0.48f),
            GameSfxCue.ShopSell => BuildWarmLuteChord("Proc_ShopSell", sr, 0.20f, new[] { 349.23f, 440f }, 0.45f),
            GameSfxCue.ShopBuyback => BuildWarmLuteChord("Proc_ShopBuyback", sr, 0.20f, new[] { 329.63f, 440f }, 0.45f),
            GameSfxCue.ForgeAttempt => BuildForgedMetalClip("Proc_ForgeAttempt", sr, 0.22f, 240f, new[] { 1.0f, 1.48f, 2.12f }, 0.56f),
            GameSfxCue.ForgeSuccess => BuildWarmLuteChord("Proc_ForgeSuccess", sr, 0.38f, new[] { 329.63f, 392f, 493.88f, 659.25f }, 0.55f),
            GameSfxCue.ForgeFail => BuildHeavySlamClip("Proc_ForgeFail", sr, 0.26f, 145f, 68f, 0.52f),
            GameSfxCue.SafeZoneWarp => BuildWarmLuteChord("Proc_Warp", sr, 0.36f, new[] { 293.66f, 440f, 587.33f }, 0.48f),
            GameSfxCue.SwordSwing => BuildBladeSlashClip("Proc_Swing", sr, 0.18f, 980f, 240f, 0.76f),
            GameSfxCue.SwordHit => BuildFleshSlashHitClip("Proc_Hit", sr, 0.19f, 148f, 42f, 0.88f, false),
            GameSfxCue.BlockHit => BuildForgedMetalClip("Proc_Block", sr, 0.18f, 185f, new[] { 1.0f, 1.52f, 2.05f }, 0.65f),
            GameSfxCue.PerfectParry => BuildForgedMetalClip("Proc_Parry", sr, 0.34f, 293.66f, new[] { 1.0f, 1.50f, 2.02f, 2.98f }, 0.68f),
            GameSfxCue.DodgeRoll => BuildAirWhooshClip("Proc_Dodge", sr, 0.19f, 460f, 175f, 92f, 48f, 0.52f),
            GameSfxCue.LevelUp => BuildWarmLuteChord("Proc_LevelUp", sr, 0.54f, new[] { 329.63f, 440f, 523.25f, 659.25f }, 0.58f),
            GameSfxCue.PlayerDeath => BuildHeavySlamClip("Proc_Death", sr, 0.48f, 125f, 42f, 0.62f),
            GameSfxCue.Skill1Swing => BuildBladeSlashClip("Proc_Skill1", sr, 0.25f, 1140f, 220f, 0.86f),
            GameSfxCue.Skill2Slam => BuildHeavySlamClip("Proc_Skill2", sr, 0.34f, 115f, 34f, 0.88f),
            GameSfxCue.SkillEmpoweredCast => BuildForgedMetalClip("Proc_Empowered", sr, 0.28f, 261.63f, new[] { 1.0f, 1.50f, 2.00f }, 0.60f),
            GameSfxCue.ValorFullReady => BuildWarmLuteChord("Proc_ValorReady", sr, 0.32f, new[] { 349.23f, 440f, 587.33f }, 0.55f),
            GameSfxCue.SunderApply => BuildFleshSlashHitClip("Proc_Sunder", sr, 0.23f, 132f, 38f, 0.88f, true),
            GameSfxCue.MageBoltCast => BuildWarmLuteChord("Proc_MageBolt", sr, 0.16f, new[] { 440f, 659.25f }, 0.44f),
            GameSfxCue.MageBoltHit => BuildForgedMetalClip("Proc_MageHit", sr, 0.17f, 220f, new[] { 1.0f, 1.45f, 2.2f }, 0.56f),
            GameSfxCue.MageNovaCast => BuildWarmLuteChord("Proc_MageNova", sr, 0.30f, new[] { 349.23f, 523.25f, 698.46f }, 0.58f),
            GameSfxCue.MageCometCast => BuildHeavySlamClip("Proc_MageComet", sr, 0.38f, 165f, 44f, 0.78f),
            GameSfxCue.Skill3Cast => BuildForgedMetalClip("Proc_Skill3", sr, 0.28f, 311.13f, new[] { 1.0f, 1.50f, 2.00f }, 0.62f),
            GameSfxCue.Footstep => BuildWarmUiTone("Proc_Footstep", sr, 0.055f, 125f, 75f, 0.28f),
            _ => BuildWarmUiTone("Proc_Default", sr, 0.08f, 380f, 290f, 0.4f)
        };

        s_proceduralClips[idx] = clip;
        return clip;
    }

    private static float NextPinkishNoise(ref uint rng, ref float b0, ref float b1, ref float b2)
    {
        rng = rng * 1664525u + 1013904223u;
        float white = ((rng >> 16) / 32768f) - 1f;
        b0 = 0.99765f * b0 + white * 0.0990460f;
        b1 = 0.96300f * b1 + white * 0.2965164f;
        b2 = 0.57000f * b2 + white * 1.0526913f;
        return Mathf.Clamp((b0 + b1 + b2 + white * 0.1848f) * 0.22f, -1f, 1f);
    }

    private static float ApplyDynamicLowPass(float input, ref float prevOut, float cutoffHz, int sr)
    {
        float rc = 1f / (2f * Mathf.PI * Mathf.Max(40f, cutoffHz));
        float dt = 1f / sr;
        float alpha = dt / (rc + dt);
        prevOut += alpha * (input - prevOut);
        return prevOut;
    }

    /// <summary>เสียงฟันดาบเฉือนเนื้อมอนสเตอร์แบบสมจริง: รวมแรงเฉือนคมดาบ + เสียงฉับของเนื้อ + แรงกระแทกอก/กระดูก</summary>
    private static AudioClip BuildFleshSlashHitClip(string clipName, int sr, float duration, float bodyStartHz, float bodyEndHz, float amp, bool heavyCrit)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float bodyPhase = 0f;
        float steelPhase = 0f;
        float lpSlice = 0f;
        float hpSlice = 0f;
        float lastLpSlice = 0f;
        float lpWet = 0f;
        float lpMaster = 0f;
        float b0 = 0f, b1 = 0f, b2 = 0f;
        float w0 = 0f, w1 = 0f, w2 = 0f;
        uint rng = (uint)clipName.GetHashCode() | 9187u;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float timeSec = i / (float)sr;

            // 1. คมดาบเฉือนอากาศและผ่าผิวเนื้อช่วงแรก (0..35ms): Shhk-Slice Sweep 2100Hz -> 580Hz
            float sliceEnv = Mathf.Sin(Mathf.Min(1f, t * 90f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * (heavyCrit ? 11.5f : 15f));
            float pink1 = NextPinkishNoise(ref rng, ref b0, ref b1, ref b2);
            float sliceCutoff = Mathf.Lerp(2150f, 520f, Mathf.Clamp01(t * 3.4f));
            float slp = ApplyDynamicLowPass(pink1, ref lpSlice, sliceCutoff, sr);
            hpSlice = 0.88f * (hpSlice + slp - lastLpSlice);
            lastLpSlice = slp;
            float bladeSlice = hpSlice * 2.25f * sliceEnv;

            // 2. เนื้อ/เส้นใยฉีกขาด ("ฉับ!" แบบหนึบและมีน้ำหนัก) ด้วย Band-limited squelch noise + micro-pulses
            float pink2 = NextPinkishNoise(ref rng, ref w0, ref w1, ref w2);
            float squelchEnv = Mathf.Sin(Mathf.Min(1f, t * 42f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * (heavyCrit ? 9.5f : 13.5f));
            float wetRipples = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * 195f * timeSec * (1f - t * 0.4f));
            float fleshRip = ApplyDynamicLowPass(pink2, ref lpWet, Mathf.Lerp(1180f, 340f, t), sr) * squelchEnv * wetRipples * 1.45f;

            // 3. แรงกระแทกตัวมอนสเตอร์ทึบหนัก (Sub + Chest Thud)
            float pitchDrop = Mathf.Pow(1f - t, 3.1f);
            float freq = Mathf.Lerp(bodyEndHz, bodyStartHz, pitchDrop);
            bodyPhase += 2f * Mathf.PI * freq / sr;
            float bodyEnv = Mathf.Sin(Mathf.Min(1f, t * 55f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, heavyCrit ? 1.85f : 2.3f);
            float meatThud = (Mathf.Sin(bodyPhase) * 0.78f + Mathf.Sin(bodyPhase * 1.52f) * 0.28f) * bodyEnv * (heavyCrit ? 0.92f : 0.72f);

            // 4. เสียงคมเหล็กขบสั้นมากๆ (<28ms) ไม่แหลมบาดหู
            steelPhase += 2f * Mathf.PI * Mathf.Lerp(740f, 490f, t) / sr;
            float steelBite = (Mathf.Sin(steelPhase) + 0.4f * Mathf.Sin(steelPhase * 1.61f)) * Mathf.Exp(-t * 36f) * 0.22f;

            float mixed = (bladeSlice + fleshRip + meatThud + steelBite) * amp * (heavyCrit ? 1.55f : 1.42f);
            float warmed = ApplyDynamicLowPass(mixed, ref lpMaster, Mathf.Lerp(2600f, 650f, t), sr);
            data[i] = Mathf.Clamp((float)Math.Tanh(warmed), -0.95f, 0.95f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>เสียงตวัดดาบแหวกอากาศพร้อมประกายเหล็ก (น้ำหนักพอดี ไม่แหลมหรือทื่อเกินไป)</summary>
    private static AudioClip BuildBladeSlashClip(string clipName, int sr, float duration, float airHighHz, float airLowHz, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float bodyPhase = 0f;
        float lpState = 0f;
        float hpState = 0f;
        float lastLp = 0f;
        float lpMaster = 0f;
        float b0 = 0f, b1 = 0f, b2 = 0f;
        uint rng = (uint)clipName.GetHashCode() | 5150u;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float arcEnv = Mathf.Sin(Mathf.Pow(t, 0.75f) * Mathf.PI) * Mathf.Pow(1f - t * 0.45f, 1.25f);
            float pink = NextPinkishNoise(ref rng, ref b0, ref b1, ref b2);

            float centerHz = Mathf.Lerp(airHighHz, airLowHz, Mathf.Pow(t, 0.65f));
            float lp = ApplyDynamicLowPass(pink, ref lpState, centerHz * 1.65f, sr);
            hpState = 0.92f * (hpState + lp - lastLp);
            lastLp = lp;

            float armHz = Mathf.Lerp(135f, 58f, t);
            bodyPhase += 2f * Mathf.PI * armHz / sr;
            float armWeight = Mathf.Sin(bodyPhase) * 0.30f * Mathf.Pow(1f - t, 1.5f);

            float raw = (hpState * 1.95f * arcEnv + armWeight) * amp;
            float warm = ApplyDynamicLowPass(raw, ref lpMaster, 2400f, sr);
            data[i] = Mathf.Clamp((float)Math.Tanh(warm), -0.92f, 0.92f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildWeightyHitClip(string clipName, int sr, float duration, float freqStart, float freqEnd, float bodyMix, float transientCutoffHz, float transientMix, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float phase = 0f;
        float lpNoise = 0f;
        float lpMaster = 0f;
        float b0 = 0f, b1 = 0f, b2 = 0f;
        uint rng = (uint)clipName.GetHashCode() | 1337u;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float pitchCurve = Mathf.Pow(1f - t, 2.8f);
            float freq = Mathf.Lerp(freqEnd, freqStart, pitchCurve);
            phase += 2f * Mathf.PI * freq / sr;

            float bodyEnv = Mathf.Sin(Mathf.Min(1f, t * 45f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 2.1f);
            float subBody = (Mathf.Sin(phase) + 0.32f * Mathf.Sin(phase * 1.5f)) * bodyEnv * bodyMix;

            // Short meaty/leather transient impact (fades cleanly by t=0.22, no endless white hiss)
            float crackEnv = Mathf.Sin(Mathf.Min(1f, t * 80f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 18f);
            float pink = NextPinkishNoise(ref rng, ref b0, ref b1, ref b2);
            float filteredCrack = ApplyDynamicLowPass(pink, ref lpNoise, transientCutoffHz, sr) * crackEnv * transientMix;

            float mixed = (subBody + filteredCrack) * amp * 1.45f;
            float warmed = ApplyDynamicLowPass(mixed, ref lpMaster, Mathf.Lerp(1600f, 380f, t), sr);
            data[i] = Mathf.Clamp((float)Math.Tanh(warmed), -0.94f, 0.94f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildAirWhooshClip(string clipName, int sr, float duration, float airFreqStart, float airFreqEnd, float bodyStart, float bodyEnd, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float phase = 0f;
        float lpState = 0f;
        float hpState = 0f;
        float lastLp = 0f;
        float b0 = 0f, b1 = 0f, b2 = 0f;
        uint rng = (uint)clipName.GetHashCode() | 4242u;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float whooshEnv = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(1f - t * 0.65f, 1.3f);
            float sweep = Mathf.Sin(Mathf.Min(1f, t * 1.15f) * Mathf.PI * 0.5f);

            float centerHz = Mathf.Lerp(airFreqStart, airFreqEnd, sweep);
            float pink = NextPinkishNoise(ref rng, ref b0, ref b1, ref b2);
            float lp = ApplyDynamicLowPass(pink, ref lpState, centerHz * 1.55f, sr);
            hpState = 0.94f * (hpState + lp - lastLp);
            lastLp = lp;

            float bodyFreq = Mathf.Lerp(bodyStart, bodyEnd, t);
            phase += 2f * Mathf.PI * bodyFreq / sr;
            float chest = Mathf.Sin(phase) * 0.35f * Mathf.Pow(1f - t, 1.7f);

            float s = (hpState * 1.6f * whooshEnv + chest) * amp;
            data[i] = Mathf.Clamp((float)Math.Tanh(s), -0.90f, 0.90f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildHeavySlamClip(string clipName, int sr, float duration, float bassStart, float bassEnd, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float phase = 0f;
        float rumblePhase = 0f;
        float lpNoise = 0f;
        float b0 = 0f, b1 = 0f, b2 = 0f;
        uint rng = (uint)clipName.GetHashCode() | 777u;

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float env = Mathf.Sin(Mathf.Min(1f, t * 35f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.65f);
            float freq = Mathf.Lerp(bassEnd, bassStart, Mathf.Pow(1f - t, 2.2f));
            phase += 2f * Mathf.PI * freq / sr;
            rumblePhase += 2f * Mathf.PI * (freq * 1.48f) / sr;

            float sub = (Mathf.Sin(phase) * 0.85f + Mathf.Sin(rumblePhase) * 0.30f) * env;
            float pink = NextPinkishNoise(ref rng, ref b0, ref b1, ref b2);
            float earth = ApplyDynamicLowPass(pink, ref lpNoise, Mathf.Lerp(620f, 160f, t), sr) * Mathf.Exp(-t * 9.5f) * 0.65f;

            float s = (sub + earth) * amp * 1.4f;
            data[i] = Mathf.Clamp((float)Math.Tanh(s), -0.94f, 0.94f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildForgedMetalClip(string clipName, int sr, float duration, float baseFreq, float[] ratios, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float impactPhase = 0f;
        float lpMaster = 0f;
        float invCount = 1f / Mathf.Max(1, ratios.Length);

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float timeSec = i / (float)sr;

            // Low shield/anvil thump for immediate physical weight
            float thumpFreq = Mathf.Lerp(55f, 130f, Mathf.Pow(1f - t, 3.0f));
            impactPhase += 2f * Mathf.PI * thumpFreq / sr;
            float thump = Mathf.Sin(impactPhase) * Mathf.Exp(-t * 14f) * 0.55f;

            // Damped bronze/steel ring (kept warm below 900Hz, never screeching)
            float ringSum = 0f;
            for (int r = 0; r < ratios.Length; r++)
            {
                float decay = Mathf.Exp(-t * (4.2f + r * 2.2f));
                ringSum += Mathf.Sin(2f * Mathf.PI * (baseFreq * ratios[r]) * timeSec) * decay;
            }
            float raw = (thump + ringSum * invCount * 0.75f) * Mathf.Sin(Mathf.Min(1f, t * 50f) * Mathf.PI * 0.5f) * amp * 1.35f;
            float warm = ApplyDynamicLowPass(raw, ref lpMaster, Mathf.Lerp(1500f, 550f, t), sr);
            data[i] = Mathf.Clamp((float)Math.Tanh(warm), -0.92f, 0.92f);
        }

        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildWarmUiTone(string clipName, int sr, float duration, float freqStart, float freqEnd, float amp)
    {
        int samples = Mathf.Max(256, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float phase = 0f;
        float lpState = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float env = Mathf.Sin(Mathf.Min(1f, t * 28f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.9f);
            float freq = Mathf.Lerp(freqStart, freqEnd, t);
            phase += 2f * Mathf.PI * freq / sr;
            float tone = (Mathf.Sin(phase) + 0.25f * Mathf.Sin(phase * 2f)) * 0.8f;
            float filtered = ApplyDynamicLowPass(tone * env * amp, ref lpState, 1100f, sr);
            data[i] = Mathf.Clamp(filtered, -0.90f, 0.90f);
        }
        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildWarmLuteChord(string clipName, int sr, float duration, float[] freqs, float amp)
    {
        int samples = Mathf.Max(512, Mathf.RoundToInt(sr * duration));
        var data = new float[samples];
        float lpState = 0f;
        float invCount = 1f / Mathf.Max(1, freqs.Length);
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float env = Mathf.Sin(Mathf.Min(1f, t * 20f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.6f);
            float sum = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float noteDelay = f * 0.045f;
                if (t < noteDelay) continue;
                float lt = (i / (float)sr) - noteDelay * duration;
                float w = 2f * Mathf.PI * freqs[f] * lt;
                sum += Mathf.Sin(w) + 0.22f * Mathf.Sin(w * 2f) * Mathf.Exp(-lt * 8f);
            }
            float filtered = ApplyDynamicLowPass(sum * invCount * env * amp, ref lpState, 1400f, sr);
            data[i] = Mathf.Clamp(filtered, -0.90f, 0.90f);
        }
        var clip = AudioClip.Create(clipName, samples, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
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
        if (Instance == null) return;
        Instance._pendingBgmClip = null;
        Instance._fadingOutBgm = false;
        Instance._bgmFadeSpeed = 0f;
        Instance._bgmFadeMultiplier = 1f;
        if (Instance._bgmSource != null && Instance._bgmSource.isPlaying)
            Instance._bgmSource.Stop();
    }

    public enum FishingAudioCue
    {
        Cast = 0,
        Splash = 1,
        Bite = 2,
        ReelTick = 3,
        LineSnap = 4,
        CatchNormal = 5,
        CatchRare = 6,
        CastCharge = 7,
        PerfectCast = 8,
        SurgeCounter = 9,
        FishEscape = 10,
        BountyTurnIn = 11
    }

    private static readonly AudioClip[] s_fishingClips = new AudioClip[12];

    /// <summary>เล่นเสียงระบบตกปลาแบบสังเคราะห์เฉพาะทาง (แยก Channel + ใช้ SfxVolume ตรงไม่คูณ MasterVolume ซ้ำซ้อน)</summary>
    public static void PlayFishingSfx(FishingAudioCue cue, float volumeScale = 1f)
    {
        PlayFishingSfx(cue, volumeScale, 1f);
    }

    /// <summary>เล่นเสียงระบบตกปลาพร้อมกำหนดตัวคูณความสูงเสียง (pitchScale) ตามจังหวะแรงตึงสาย</summary>
    public static void PlayFishingSfx(FishingAudioCue cue, float volumeScale, float pitchScale)
    {
        EnsureLoaded();
        var mgr = Instance ?? EnsureExists();
        if (mgr == null) return;
        // AudioListener.volume คุม MasterVolume แล้ว จึงคูณเฉพาะ SfxVolume เหมือน Play()/PlayCombatHit()
        float finalVol = Mathf.Clamp01(SfxVolume * volumeScale);
        if (finalVol <= 0.001f) return;

        int idx = (int)cue;
        if (idx < 0 || idx >= s_fishingClips.Length) return;
        if (s_fishingClips[idx] == null)
        {
            const int sr = ProcSampleRate;
            s_fishingClips[idx] = cue switch
            {
                FishingAudioCue.Cast => BuildAirWhooshClip("Proc_FishCast", sr, 0.24f, 680f, 220f, 120f, 55f, 0.62f),
                FishingAudioCue.Splash => BuildAirWhooshClip("Proc_FishSplash", sr, 0.28f, 920f, 340f, 180f, 70f, 0.72f),
                FishingAudioCue.Bite => BuildWarmLuteChord("Proc_FishBite", sr, 0.22f, new[] { 587.33f, 880f }, 0.68f),
                FishingAudioCue.ReelTick => BuildWarmUiTone("Proc_FishReelTick", sr, 0.036f, 760f, 520f, 0.34f),
                FishingAudioCue.LineSnap => BuildHeavySlamClip("Proc_FishSnap", sr, 0.26f, 195f, 52f, 0.68f),
                FishingAudioCue.CatchNormal => BuildWarmLuteChord("Proc_FishCatch", sr, 0.42f, new[] { 392f, 493.88f, 587.33f, 783.99f }, 0.58f),
                FishingAudioCue.CatchRare => BuildWarmLuteChord("Proc_FishRare", sr, 0.68f, new[] { 440f, 554.37f, 659.25f, 880f, 1108.73f }, 0.66f),
                FishingAudioCue.CastCharge => BuildWarmUiTone("Proc_FishCastCharge", sr, 0.055f, 360f, 520f, 0.28f),
                FishingAudioCue.PerfectCast => BuildWarmLuteChord("Proc_FishPerfectCast", sr, 0.34f, new[] { 587.33f, 880f, 1174.66f }, 0.56f),
                FishingAudioCue.SurgeCounter => BuildWarmLuteChord("Proc_FishSurge", sr, 0.28f, new[] { 523.25f, 783.99f, 1046.5f }, 0.72f),
                FishingAudioCue.FishEscape => BuildWarmLuteChord("Proc_FishEscape", sr, 0.36f, new[] { 392f, 349.23f, 293.66f }, 0.52f),
                FishingAudioCue.BountyTurnIn => BuildWarmLuteChord("Proc_FishBounty", sr, 0.44f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.60f),
                _ => null
            };
        }
        AudioClip clip = s_fishingClips[idx];
        if (clip == null) return;

        AudioSource src = cue == FishingAudioCue.ReelTick ? mgr.EnsureFishingTickSource() : mgr.EnsureFishingCueSource();
        if (src == null) return;
        float baseJitter = cue == FishingAudioCue.ReelTick ? UnityEngine.Random.Range(0.92f, 1.12f) : UnityEngine.Random.Range(0.97f, 1.03f);
        src.pitch = Mathf.Clamp(baseJitter * pitchScale, 0.65f, 1.65f);
        src.PlayOneShot(clip, finalVol);
    }

    private AudioSource EnsureFishingCueSource()
    {
        if (_fishingCueSource == null)
        {
            _fishingCueSource = FindOrCreate2DSource("FishingCue_AudioSource", loop: false);
            if (_fishingCueSource != null && sfxMixerGroup != null)
                _fishingCueSource.outputAudioMixerGroup = sfxMixerGroup;
        }
        return _fishingCueSource;
    }

    private AudioSource EnsureFishingTickSource()
    {
        if (_fishingTickSource == null)
        {
            _fishingTickSource = FindOrCreate2DSource("FishingTick_AudioSource", loop: false);
            if (_fishingTickSource != null && sfxMixerGroup != null)
                _fishingTickSource.outputAudioMixerGroup = sfxMixerGroup;
        }
        return _fishingTickSource;
    }

    private AudioSource NextSfxSource()
    {
        if (_sfxPool == null || _sfxPool.Length == 0) return _uiSource;
        var src = _sfxPool[_sfxCursor % _sfxPool.Length];
        _sfxCursor = (_sfxCursor + 1) % _sfxPool.Length;
        return src;
    }

    private AudioSource NextSpatialSfxSource()
    {
        if (_spatialSfxPool == null || _spatialSfxPool.Length == 0) return NextSfxSource();
        var src = _spatialSfxPool[_spatialCursor % _spatialSfxPool.Length];
        _spatialCursor = (_spatialCursor + 1) % _spatialSfxPool.Length;
        return src;
    }
}
