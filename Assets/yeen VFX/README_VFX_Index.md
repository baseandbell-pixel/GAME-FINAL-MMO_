# คู่มือโครงสร้างโฟลเดอร์ `Assets/yeen VFX`

ไฟล์ทั้งหมดเกี่ยวกับ VFX, สคริปต์ควบคุม, เมนูตัวสร้าง (Editor Tools), และไฟล์ Prefab/Texture/Mesh/Material ถูกรวมไว้ในโฟลเดอร์ `Assets/yeen VFX/` เพียงที่เดียวครับ

---

## 1. สคริปต์ฝั่งผู้เล่น (`01_Player_VFX_Scripts/`)
| โฟลเดอร์ | หน้าที่ |
| :--- | :--- |
| `01_SwordSlash_AttachToPlayer` | คลื่นดาบ / ลมฟันดาบผู้เล่น |
| `02_Sprint_AttachToPlayer` | เส้นลมวิ่งเร็ว / รอยเท้าลม |
| `03_BlockAndDodge_AttachToPlayer` | โล่ป้องกัน, กลิ้งหลบ, Guard Break |
| `04_PotionsAndLevelUp_AttachToPlayer` | ขวดเลือด (หิ่งห้อย), ขวดสตามิน่า (ผีเสื้อ), เสาแสงอัปเลเวล |
| `05_ComboUI_AttachToPlayer` | UI คอมโบและจังหวะหัวใจ |
| `06_MageFireball_AttachToPlayer` | ลูกไฟจอมเวทย์ |

---

## 2. สคริปต์การต่อสู้และบอส (`02_Combat_And_World_Scripts/`)
| โฟลเดอร์ | สคริปต์ | บอส / ระบบ | ท่าที่ซิงก์ | ปุ่มทดสอบ |
| :--- | :--- | :--- | :--- | :--- |
| `01_CriticalHit_AutoOnEnemyHit` | `MMOCriticalHitVFX.cs` | คริติคอลแดง | อัตโนมัติ | — |
| `02_DeathBlood_AutoOnEnemyDeath` | `MMOMonsterDeathBloodVFX.cs` | เลือดมอนสเตอร์ตาย | อัตโนมัติ | — |
| `03_TreasureChest_AttachToChest` | `MMOTreasureChestController.cs` | หีบสมบัติแสงทอง | อัตโนมัติ | — |
| `04_WeaponHitImpact_OnMonsterHit` | `MMOWeaponHitImpactVFX.cs` | เอฟเฟกต์ฟันโดนมอน | อัตโนมัติ | — |
| `05_MonsterAnimAttack_SyncVFX` | `MMOMonsterAnimAttackVFX.cs` | ฟันโจมตีมอนสเตอร์ทั่วไป | Attack Rules | `G` |
| `06_Boss_DragonUsurper` | `MMODragonBreathVFX.cs` | มังกรแดง (Usurper) พ่นไฟ | `Flame Attack` | `F` (ค้าง) |
| `06_Boss_DragonUsurper` | `MMOLeapClawRockSlamVFX.cs` | มังกรแดง กระโดดตบหินแตก | `Claw Attack` | `T` |
| `06_Boss_DragonUsurper` | `MMOMeteorShowerVFX.cs` | มังกรแดง ฝนอุกกาบาตลาวา | `Fly Flame Attack` | `M` |
| `07_Boss_DragonSoulEater` | `MMODragonCrystalWindBreathVFX.cs` | มังกร SoulEater ลูกไฟวิญญาณ 3 ลูก | `Fireball Shoot` | `B` |
| `07_Boss_DragonSoulEater` | `MMODragonSoulEaterTailVFX.cs` | มังกร SoulEater สะบัดหาง+หินกระเด้ง | `Tail Attack` | `V` |
| `08_Boss_Minotaur` | `MMOMinotaurStompShockwaveVFX.cs` | มิโนทอร์ กระทืบเท้าคลื่นทองแดง | `attack4_kick`, `attack5_kick` | `K` |
| `08_Boss_Minotaur` | `MMOMinotaurChargeRushVFX.cs` | มิโนทอร์ วิ่งพุ่งชนสายลม | `run`, `run_strafe_*` | `C` (ค้าง) |
| `09_Boss_LordOfTheDeath` | `LordOfDeathAnimTester.cs` | ตัวทดสอบแอนิเมชัน Lord of the Death | ทุกท่า | `1`–`7` |
| `09_Boss_LordOfTheDeath` | `MMOLordOfDeathNecroPillarVFX.cs` | วงเวทย์หัวกะโหลกเขียว + เสาแสงพุ่งขึ้นฟ้า + แสงเคียว | `Casting Attack` | `N` |
| `09_Boss_LordOfTheDeath` | `MMOOrbitingGreenScythesVFX.cs` | เคียวพลังงานสีเขียว 3 เล่มหมุนรอบตัว | `Casting Attack` | `H` (ค้าง) |
| `10_Boss_TheUnknownTrio` | `MMOToxicPoisonBreathVFX.cs` | พ่นก้อนพิษสีม่วงเขียวตกลงพื้น + บ่อกรดเดือด | `Rage` | `P` (ค้าง) + `Q/E` |
| `10_Boss_TheUnknownTrio` | `MMOUnknownTrioClawBloodVFX.cs` | กรงเล็บข่วนอากาศพลังงาน 3 นิ้ว (ไม่มีเลือด) | `attack1`–`attack4` | `J` |

---

## 3. เครื่องมือสร้างเอฟเฟกต์ใน Unity (`Editor/`)
- `01_Player_VFX_Tools/` — เมนู `Tool_01` ถึง `Tool_15` (เอฟเฟกต์ฝั่งผู้เล่น)
- `02_Combat_And_World_Tools/` — เมนู `Tool_08`–`10`, `Tool_16`–`17` (เอฟเฟกต์ต่อสู้/หีบสมบัติ)
- `03_Boss_VFX_Tools/` — เมนู `Tool_22` ถึง `Tool_33` (เอฟเฟกต์บอสทั้ง 5 ตัว)

---

## 4. ไฟล์ Assets ที่ถูกสร้าง (`03_VFX_Prefabs_And_Assets/`)
- ทุกครั้งที่กดเมนู `VFX Mentor > ...` ใน Unity ไฟล์ Prefab, Texture, Mesh และ Material ที่สร้างขึ้นจะถูกเก็บไว้ใน `03_VFX_Prefabs_And_Assets/Generated_VFX/` โดยอัตโนมัติ ไม่กระจายออกมานอกโฟลเดอร์ `yeen VFX`
