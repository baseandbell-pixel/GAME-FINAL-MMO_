using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หลอดเลือดแบบ World-Space UI ลอยเหนือศีรษะมอนสเตอร์ทั่วไป (World-Space Enemy Health Bar):
///   - แสดงชื่อ + เลเวลของมอนสเตอร์ และแถบเลือดสีแดงเข้มพร้อมแถบ Trailing Damage ที่ลดตามอย่างนุ่มนวล
///   - หันเข้าหากล้องผู้เล่นตลอดเวลาแบบ Billboard Rotation
///   - เปิด/ซ่อนอัจฉริยะ (แสดงเมื่อมอนสเตอร์บาดเจ็บ, กำลังต่อสู้, ถูกล็อกเป้า หรืออยู่ในระยะสายตา 22 เมตร) เพื่อให้หน้าจอสะอาดตา
/// </summary>
[DisallowMultipleComponent]
public class EnemyWorldHealthBar : MonoBehaviour
{
    // ระยะสูงสุดที่จะแสดงหลอดเลือดของมอนสเตอร์ที่ยังไม่บาดเจ็บ
    private const float CombatVisibilityRange = 22f;

    private EnemyNPC _enemy;
    private GameObject _canvasGo;
    private Canvas _canvas;
    private Text _nameLabel;
    private Text _hpText;
    private Image _hpFill;
    private Image _hpTrailFill;
    private GameObject _staggerBanner;
    private GameObject _backstabBanner;
    private GameObject _sunderedBanner;
    private Text _sunderedText;
    private string _cachedSpeciesName;
    private int _lastSunderSec = -1;
    private float _trailFrac = 1f;
    private float _verticalOffset = 1.65f;

    // คุณสมบัติตรวจสอบสถานะสำหรับ Play Mode Verification
    public bool IsBarBuilt => _canvasGo != null && _hpFill != null;
    public bool IsBarVisible => _canvasGo != null && _canvasGo.activeSelf;
    public string DisplayedTitle => _nameLabel != null ? _nameLabel.text : string.Empty;

    /// <summary>
    /// ติดตั้งหลอดเลือด World-Space ให้กับมอนสเตอร์ทั่วไป (ไม่ติดให้บอสเพราะบอสใช้ Top-Center BossHudUI)
    /// </summary>
    public static EnemyWorldHealthBar AttachTo(EnemyNPC enemy)
    {
        if (enemy == null || !enemy.IsSpawned || enemy.Object == null || !enemy.Object.IsValid || enemy.IsBoss || enemy is TrainingDummyNPC) return null;
        var existing = enemy.GetComponent<EnemyWorldHealthBar>();
        if (existing != null) return existing;
        var bar = enemy.gameObject.AddComponent<EnemyWorldHealthBar>();
        bar.Initialize(enemy);
        return bar;
    }

    private void Initialize(EnemyNPC enemy)
    {
        _enemy = enemy;
        if (enemy.HasRiggedModel)
        {
            _verticalOffset = Mathf.Clamp(enemy.RiggedOverheadBarHeight * 0.72f, 2.2f, 3.6f);
        }
        else
        {
            float localTopY = 1.25f;
            if (enemy.BodyCollider != null)
                localTopY = Mathf.Max(localTopY, enemy.BodyCollider.bounds.max.y - enemy.transform.position.y);
            var rends = enemy.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                float top = r.bounds.max.y - enemy.transform.position.y;
                if (top > localTopY && top < 5.0f) localTopY = top;
            }
            float scaleY = Mathf.Max(0.25f, Mathf.Abs(enemy.transform.lossyScale.y));
            _verticalOffset = Mathf.Clamp((localTopY + 0.38f) / scaleY, 1.62f, 4.2f);
        }
        BuildWorldCanvas();
        RefreshImmediate();
    }

    /// <summary>
    /// สร้างโครงสร้าง World-Space uGUI Canvas เหนือศีรษะมอนสเตอร์
    /// </summary>
    private void BuildWorldCanvas()
    {
        if (_canvasGo != null) return;

        _canvasGo = new GameObject("EnemyWorldHealthBarCanvas");
        _canvasGo.transform.SetParent(transform, false);
        _canvasGo.transform.localPosition = new Vector3(0f, _verticalOffset, 0f);
        // ชดเชย Scale เมื่อขยายขนาดบอสเป็น 2x-3x ไม่ให้หลอดเลือดบนหัวขยายยักษ์ตามจนบังจอ
        float parentScale = Mathf.Max(0.25f, Mathf.Abs(transform.lossyScale.x));
        float barScaleComp = parentScale > 1.35f ? (1.35f / parentScale) : 1f;
        _canvasGo.transform.localScale = Vector3.one * (0.011f * barScaleComp);

        _canvas = _canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        _canvas.sortingOrder = UISortOrder.WorldHealthBar;

        var rt = (RectTransform)_canvasGo.transform;
        rt.sizeDelta = new Vector2(180f, 46f);

        Font font = UITheme.GetFont();

        // ป้ายชื่อ + เลเวลของมอนสเตอร์ด้านบนหลอดเลือด
        var nameGo = new GameObject("EnemyTitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        nameGo.transform.SetParent(_canvasGo.transform, false);
        _nameLabel = nameGo.GetComponent<Text>();
        _nameLabel.font = font;
        _nameLabel.fontSize = 16;
        _nameLabel.fontStyle = FontStyle.Bold;
        _nameLabel.alignment = TextAnchor.LowerCenter;
        _nameLabel.color = new Color(0.96f, 0.96f, 0.98f, 1f);
        _nameLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        _nameLabel.raycastTarget = false;
        var nameRt = _nameLabel.rectTransform;
        nameRt.anchorMin = new Vector2(0f, 0.48f);
        nameRt.anchorMax = new Vector2(1f, 1f);
        nameRt.offsetMin = Vector2.zero;
        nameRt.offsetMax = Vector2.zero;
        UITheme.AddShadow(nameGo, 1.4f);

        // กรอบหลอดเลือดทองเหลืองรมดำเข้าธีม Grimoire (Grimoire_EnemyHpThin หรือ Fallback)
        var borderGo = new GameObject("HpBorder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        borderGo.transform.SetParent(_canvasGo.transform, false);
        var borderImg = borderGo.GetComponent<Image>();
        Sprite enemyHpSp = GrimoireTheme.GetEnemyHpThinSprite();
        var borderRt = borderImg.rectTransform;
        if (enemyHpSp != null)
        {
            GrimoireTheme.ApplySliced(borderImg, enemyHpSp, Color.white);
            borderRt.anchorMin = new Vector2(0f, 0.03f);
            borderRt.anchorMax = new Vector2(1f, 0.47f);
        }
        else
        {
            borderImg.color = GrimoireTheme.BrassGoldDark;
            borderRt.anchorMin = new Vector2(0.04f, 0.08f);
            borderRt.anchorMax = new Vector2(0.96f, 0.44f);
        }
        borderImg.raycastTarget = false;
        borderRt.offsetMin = Vector2.zero;
        borderRt.offsetMax = Vector2.zero;

        // พื้นหลังรางหลอดเลือด
        var trackGo = new GameObject("HpTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trackGo.transform.SetParent(borderGo.transform, false);
        var trackImg = trackGo.GetComponent<Image>();
        trackImg.color = enemyHpSp != null ? Color.clear : new Color(0.14f, 0.05f, 0.04f, 0.96f);
        trackImg.raycastTarget = false;
        if (enemyHpSp != null)
        {
            trackImg.rectTransform.anchorMin = new Vector2(0.08f, 0.22f);
            trackImg.rectTransform.anchorMax = new Vector2(0.92f, 0.78f);
            trackImg.rectTransform.offsetMin = Vector2.zero;
            trackImg.rectTransform.offsetMax = Vector2.zero;
        }
        else
        {
            StretchWithPadding(trackImg.rectTransform, 2f);
        }

        // แถบเลือดลดตาม (Damage Trail สีส้มทอง)
        var trailGo = new GameObject("HpTrail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trailGo.transform.SetParent(trackGo.transform, false);
        _hpTrailFill = trailGo.GetComponent<Image>();
        _hpTrailFill.color = new Color(0.98f, 0.65f, 0.22f, 0.90f);
        _hpTrailFill.raycastTarget = false;
        StretchWithPadding(_hpTrailFill.rectTransform, 0f);

        // แถบเลือดหลักสีแดงสด
        var fillGo = new GameObject("HpFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(trackGo.transform, false);
        _hpFill = fillGo.GetComponent<Image>();
        _hpFill.color = new Color(0.88f, 0.16f, 0.16f, 1f);
        _hpFill.raycastTarget = false;
        StretchWithPadding(_hpFill.rectTransform, 0f);

        // ตัวเลขเลือดขนาดกะทัดรัดกลางหลอด
        var hpTextGo = new GameObject("HpText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        hpTextGo.transform.SetParent(trackGo.transform, false);
        _hpText = hpTextGo.GetComponent<Text>();
        _hpText.font = font;
        _hpText.fontSize = 11;
        _hpText.fontStyle = FontStyle.Bold;
        _hpText.alignment = TextAnchor.MiddleCenter;
        _hpText.color = Color.white;
        _hpText.horizontalOverflow = HorizontalWrapMode.Overflow;
        _hpText.raycastTarget = false;
        StretchWithPadding(_hpText.rectTransform, 0f);
        UITheme.AddShadow(hpTextGo, 1.0f);

        // ป้ายสถานะ uGUI เหนือหลอดเลือด (แทน OnGUI เดิมใน EnemyNPC): Sundered, Staggered และ Stealth Backstab
        _sunderedBanner = BuildOverheadPromptPill(_canvasGo.transform, font, "SunderedPrompt",
            "▼ SUNDERED +15% DMG (6s)", 216f, 20f, 32f,
            new Color(0.18f, 0.06f, 0.04f, 0.94f), new Color(0.96f, 0.40f, 0.20f, 1f), new Color(1f, 0.78f, 0.36f, 1f));
        _sunderedText = _sunderedBanner.GetComponentInChildren<Text>();

        _staggerBanner = BuildOverheadPromptPill(_canvasGo.transform, font, "StaggerPrompt",
            "★ STAGGERED (COUNTER CRIT 1.75x)", 246f, 22f, 56f,
            new Color(0.16f, 0.10f, 0.04f, 0.92f), GrimoireTheme.BrassGoldBright, new Color(1f, 0.88f, 0.24f, 1f));
        _backstabBanner = BuildOverheadPromptPill(_canvasGo.transform, font, "BackstabPrompt",
            "[LMB] STEALTH BACKSTAB (2.5x CRIT)", 266f, 22f, 82f,
            new Color(0.16f, 0.04f, 0.05f, 0.94f), new Color(0.95f, 0.28f, 0.22f, 1f), new Color(1f, 0.36f, 0.28f, 1f));
    }

    private static GameObject BuildOverheadPromptPill(Transform parent, Font font, string name, string label,
        float w, float h, float yOffset, Color bgCol, Color borderCol, Color textCol)
    {
        var outer = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        outer.transform.SetParent(parent, false);
        var outerImg = outer.GetComponent<Image>();
        UITheme.ApplySlicedStyle(outerImg, borderCol);
        outerImg.raycastTarget = false;
        var rt = outerImg.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, yOffset);
        rt.sizeDelta = new Vector2(w, h);

        var inner = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        inner.transform.SetParent(outer.transform, false);
        var innerImg = inner.GetComponent<Image>();
        UITheme.ApplySlicedStyle(innerImg, bgCol);
        innerImg.raycastTarget = false;
        StretchWithPadding(innerImg.rectTransform, 1.5f);

        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(inner.transform, false);
        var txt = txtGo.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = 11;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = textCol;
        txt.text = label;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.raycastTarget = false;
        StretchWithPadding(txt.rectTransform, 0f);
        UITheme.AddOutline(txtGo);

        outer.SetActive(false);
        return outer;
    }

    private float _nextHiddenVisCheckAt;

    private void LateUpdate()
    {
        if (_enemy == null)
        {
            _enemy = GetComponent<EnemyNPC>();
            if (_enemy == null) return;
        }
        if (_canvasGo == null) BuildWorldCanvas();

        // เมื่อหลอดเลือดซ่อนอยู่ (มอนไกล/อยู่นอกสายตา) เช็กการมองเห็นแค่ ~6 Hz เพื่อลดภาระ CPU บนมอนหลายสิบตัวข้ามแมป
        if (!_canvasGo.activeSelf)
        {
            if (Time.unscaledTime < _nextHiddenVisCheckAt) return;
            _nextHiddenVisCheckAt = Time.unscaledTime + 0.16f;
        }

        bool shouldShow = ComputeVisibility();
        if (_canvasGo.activeSelf != shouldShow)
        {
            _canvasGo.SetActive(shouldShow);
            if (!shouldShow)
                _nextHiddenVisCheckAt = Time.unscaledTime + 0.16f;
        }

        if (!shouldShow) return;

        // หมุนหน้าป้ายเข้าหากล้องผู้เล่นตลอดเวลา (Billboard Rotation)
        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
        {
            _canvasGo.transform.rotation = cam.transform.rotation;
        }

        RefreshImmediate();
    }

    private static PlayerCombat _cachedLocalCombatRef;
    private static TargetLockSystem _cachedLocalLockSys;
    private int _lastDisplayedHp = -1;
    private int _lastDisplayedMaxHp = -1;
    private int _lastDisplayedLevel = -1;
    private bool _lastDisplayedAlerted;
    private bool _lastDisplayedStaggered;
    private float _lastAppliedTrailFrac = -1f;

    /// <summary>
    /// คำนวณเงื่อนไขการแสดงหลอดเลือด: แสดงเมื่อยังมีชีวิต, ไม่ติดหน้าต่างเมนู และ (บาดเจ็บ / ตื่นตัว / ถูกล็อกเป้า / อยู่ในระยะ 22 เมตร)
    /// </summary>
    private bool ComputeVisibility()
    {
        if (_enemy == null || !_enemy.IsSpawned || !_enemy.IsAlive || _enemy.IsBoss) return false;
        if (GameplayInput.IsBlocked) return false;

        // ตัดมอนสเตอร์ที่อยู่ไกลเกิน 36m ออกทันทีแม้ถูกผู้เล่นคนอื่นตีอยู่ข้ามแมป
        float distSqr = MultiplayerPerformanceManager.GetDistanceSqrToFocus(_enemy.transform.position);
        if (distSqr > 36f * 36f) return false;

        int maxHp = Mathf.Max(1, _enemy.ScaledMaxHealth);
        bool damaged = _enemy.CurrentHealth < maxHp;
        bool inCombat = _enemy.IsAlerted || _enemy.State == NpcState.Returning;
        var local = PlayerCombat.Local;
        if (local != _cachedLocalCombatRef)
        {
            _cachedLocalCombatRef = local;
            _cachedLocalLockSys = local != null ? local.GetComponent<TargetLockSystem>() : null;
        }
        bool isLocked = _cachedLocalLockSys != null && ReferenceEquals(_cachedLocalLockSys.CurrentTarget, _enemy);

        if (damaged || inCombat || isLocked) return true;

        return distSqr <= CombatVisibilityRange * CombatVisibilityRange;
    }

    /// <summary>
    /// อัปเดตชื่อ เลเวล ตัวเลขเลือด และสัดส่วนแถบสีแดง + แถบ Trailing Damage (อัปเดตเฉพาะเมื่อค่าเปลี่ยนเพื่อลด UI Rebuild)
    /// </summary>
    public void RefreshImmediate()
    {
        if (_enemy == null || _hpFill == null) return;

        int curHp = Mathf.Max(0, _enemy.CurrentHealth);
        int maxHp = Mathf.Max(1, _enemy.ScaledMaxHealth);
        float frac = Mathf.Clamp01(curHp / (float)maxHp);

        if (_trailFrac > frac)
            _trailFrac = Mathf.MoveTowards(_trailFrac, frac, Time.deltaTime * 0.75f);
        else
            _trailFrac = frac;

        bool hpChanged = curHp != _lastDisplayedHp || maxHp != _lastDisplayedMaxHp;
        if (hpChanged)
        {
            _lastDisplayedHp = curHp;
            _lastDisplayedMaxHp = maxHp;
            _hpFill.rectTransform.anchorMax = new Vector2(frac, 1f);
            if (_hpText != null)
                _hpText.text = $"{curHp} / {maxHp}";
        }

        if (_hpTrailFill != null && Mathf.Abs(_trailFrac - _lastAppliedTrailFrac) > 0.002f)
        {
            _lastAppliedTrailFrac = _trailFrac;
            _hpTrailFill.rectTransform.anchorMax = new Vector2(_trailFrac, 1f);
        }

        int lvl = _enemy.ScaledLevel;
        bool staggered = _enemy.State == NpcState.Staggered;
        bool alerted = _enemy.IsAlerted;
        if (lvl != _lastDisplayedLevel || staggered != _lastDisplayedStaggered || alerted != _lastDisplayedAlerted)
        {
            _lastDisplayedLevel = lvl;
            _lastDisplayedStaggered = staggered;
            _lastDisplayedAlerted = alerted;
            if (_nameLabel != null)
            {
                string displayName = ResolveSpeciesName(lvl);
                _nameLabel.text = $"Lv.{lvl}  {displayName}";
                _nameLabel.color = staggered
                    ? new Color(1f, 0.88f, 0.22f, 1f)
                    : (alerted ? new Color(1f, 0.76f, 0.62f, 1f) : new Color(0.95f, 0.96f, 0.98f, 1f));
            }
        }

        // อัปเดตป้าย uGUI สถานะ Sundered, Staggered และ Stealth Backstab เหนือหัวมอนสเตอร์ (แทน OnGUI เก่า)
        if (_sunderedBanner != null)
        {
            bool sundered = _enemy.IsSundered;
            if (_sunderedBanner.activeSelf != sundered)
                _sunderedBanner.SetActive(sundered);
            if (sundered && _sunderedText != null)
            {
                int sec = Mathf.CeilToInt(_enemy.SunderedRemainingSeconds);
                if (sec != _lastSunderSec)
                {
                    _lastSunderSec = sec;
                    _sunderedText.text = $"▼ SUNDERED +15% DMG ({sec}s)";
                }
            }
            else if (!sundered)
            {
                _lastSunderSec = -1;
            }
        }

        if (_staggerBanner != null && _staggerBanner.activeSelf != staggered)
            _staggerBanner.SetActive(staggered);

        if (_backstabBanner != null)
        {
            var local = PlayerCombat.Local;
            bool canBackstab = local != null && local.IsSpawned && !local.IsDead && _enemy.CanBeAssassinatedBy(local.transform);
            if (_backstabBanner.activeSelf != canBackstab)
                _backstabBanner.SetActive(canBackstab);
        }
    }

    private string ResolveSpeciesName(int lvl)
    {
        if (!string.IsNullOrEmpty(_cachedSpeciesName)) return _cachedSpeciesName;

        // 1. ดึงชื่อสายพันธุ์จริงจาก MonsterAnimatorBridge (ระบบ MonsterSystem_Manager)
        var bridge = _enemy.GetComponent<MonsterAnimatorBridge>();
        if (bridge != null && bridge.Config != null && !string.IsNullOrWhiteSpace(bridge.Config.monsterName))
        {
            _cachedSpeciesName = bridge.Config.monsterName.Trim();
            return _cachedSpeciesName;
        }

        // 2. ดึงจาก LockName หรือชื่อ GameObject โดยตัดคำนำหน้า/เลขลำดับ
        string raw = (_enemy.Object != null && _enemy.Object.IsValid && !string.IsNullOrWhiteSpace(_enemy.LockName))
            ? _enemy.LockName
            : _enemy.gameObject.name;

        if (!string.IsNullOrWhiteSpace(raw))
        {
            string clean = raw.Replace("(Clone)", "").Replace("Enemy_", "").Replace("Boss_", "").Replace("_", " ").Trim();
            // ตัดเลขระบุลำดับท้ายชื่อ (เช่น "Camp 1 Guard 03" หรือ "Enemy 2") หากเหลือแต่คำกลางๆ ให้ใช้ชื่อมาตรฐาน
            if (!string.IsNullOrEmpty(clean)
                && !clean.Equals("Enemy", System.StringComparison.OrdinalIgnoreCase)
                && !clean.StartsWith("Camp ", System.StringComparison.OrdinalIgnoreCase))
            {
                _cachedSpeciesName = clean;
                return _cachedSpeciesName;
            }
        }

        _cachedSpeciesName = lvl <= 10 ? "Camp Guard" : "Frontier Marauder";
        return _cachedSpeciesName;
    }

    private static void StretchWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private void OnDestroy()
    {
        if (_canvasGo != null) Destroy(_canvasGo);
    }
}
