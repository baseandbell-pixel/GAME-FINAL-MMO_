# ระบบตกปลาครบวงจร (Fishing System)

โฟลเดอร์ `Assets/_Project/Fishing/` รวบรวมโค้ด, Editor Tool และ Catalog ของระบบตกปลาทั้งหมดไว้เป็นสัดส่วน พร้อมนำไปรวม (Merge) กับ branch อื่นโดยไม่แตะไฟล์ `.unity` Scene

## โครงสร้างโฟลเดอร์
- **`Data/`** — ข้อมูลปลา 20 ชนิด, เบ็ด/รอก 4 ระดับ, เหยื่อ, เอฟเฟคเบ็ด 50 แบบ, สถานะกระเป๋าปลา/กาชา/สมุดปลา และ Catalog อ้างอิงพรีแฟบ
  - `FishingCatalog.cs`
  - `FishingRodVfxCatalog.cs`
  - `FishingInventoryState.cs`
  - `FishingAssetCatalog.cs`
- **`Gameplay/`** — ลูปตกปลา 5 ขั้นตอน, ระบบสแกนแหล่งน้ำอัตโนมัติ (รองรับทั้งแมพเก่า/แมพใหม่ทุกชื่อ) และ NPC ลุงไคเกิดริมฝั่งอัตโนมัติ
  - `FishingController.cs`
  - `FishingEnvironment.cs`
  - `AnglerNpcInteractable.cs`
- **`Presentation/`** — UI สมุดลุงไคสไตล์ Grimoire (กระเป๋า/ใบสั่ง, เบ็ด/รอก, เหยื่อ/ปุ่ม, สมุดปลา 3D, ตู้กาชาเบ็ด, สมุดเอฟเฟค 50 แบบ), สตูดิโอพรีวิวปลา 3D และตัวประกอบเอฟเฟค 3D ที่ปลายเบ็ด
  - `FishingUI.cs`
  - `FishpediaPreviewStudio.cs`
  - `FishingRodVfxAssembler.cs`
- **`Editor/`** — สคริปต์ซิงก์พรีแฟบลง `FishingAssetCatalog.asset` อัตโนมัติตอนเปิด Editor และก่อน Build จริง (`Tools -> Fishing -> Sync Fishing Asset Catalog`)
  - `FishingAssetCatalogPopulator.cs`
- **`Prefabs/`** — พรีแฟบ NPC ลุงไค (โมเดลล้วน ไม่มีหมวกฟาง/พร็อพ พร้อมสีและอนิเมชัน ลากวางและขยับตำแหน่งเองใน Scene ได้เลย)
  - `NPC_Angler_Kai.prefab` (สร้าง/อัปเดตอัตโนมัติตอนเปิด Editor หรือกดเมนู `Tools -> Fishing -> Create or Rebuild Uncle Kai Prefab`)
- **`Resources/Fishing/`** — คลังอ้างอิงพรีแฟบสำหรับโหลดใน Standalone Build (`Resources.Load("Fishing/FishingAssetCatalog")`)
  - `FishingAssetCatalog.asset`

## Asset ภายนอกที่ระบบอ้างอิง (ไม่ต้องย้าย)
- โมเดลปลา 20 ชนิด: `Assets/Fish/`
- โมเดลคันเบ็ด: `Assets/Rod/Prefab/rod06.prefab`
- โมเดล NPC ลุงไค: `Assets/Organ/Models/NPC_Qestion/Man 1/Civilian 3.prefab`
- สไปรต์ UI Grimoire (ใช้ร่วมทั้งเกม): `Assets/_Project/Resources/UI/Grimoire/`

## จุดเชื่อมต่อกับระบบหลักของเกม
- `PlayerCombat.cs` — ซิงก์สถานะตกปลา Co-op (Fusion 2) + โบนัส Mastery (Stamina / Boss DMG) + เก็บเบ็ดเมื่อเข้าต่อสู้/ตาย
- `PlayerSaveManager.cs` — เซฟ/โหลดข้อมูลตกปลา (Local JSON + Cloud + SHA-256) และรีเซ็ตเมื่อสลับโปรไฟล์
- `GameStabilityManager.cs` — รีเซ็ตสถานะห้องและจุดเกิดลุงไคตอนเปลี่ยนซีน
- `GameAudioManager.cs` — เสียงเอฟเฟคตกปลา 12 แบบ (`FishingAudioCue`)
- `InventoryManager.cs` / `ItemRegistry.cs` — เพิ่มคันเบ็ดเข้ากระเป๋า/Hotbar
- `InteractionManager.cs` / `PlayerAnimationDriver.cs` / `PlayerCapsule.cs` — โต้ตอบลุงไค, ท่าทางตกปลา และป้องกันกดกระโดด/สกิลชนกันตอนตกปลา

## การทดสอบหลัง Merge เข้า branch อื่น
1. เปิด Unity รอคอมไพล์เสร็จ (ระบบจะรัน `FishingAssetCatalogPopulator` ซิงก์พรีแฟบอัตโนมัติ หรือกดเมนู `Tools -> Fishing -> Sync Fishing Asset Catalog`)
2. กด **Play** แล้วเดินไปริมน้ำ — ลุงไค (`NPC_Angler_Kai`) จะเกิดริมฝั่งอัตโนมัติ และสามารถตกปลา/เปิดสมุด/หมุนกาชาได้ทันทีโดยไม่ต้องวางอะไรใน Scene เพิ่ม
