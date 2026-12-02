# In-Game UI System — สารบัญไฟล์และโครงสร้างระบบ (TMRKKxOG)

โฟลเดอร์นี้รวมสคริปต์ระบบ UI ในเกมที่สร้างขึ้นใหม่ทั้งหมด แบ่งหมวดหมู่ให้ทีมค้นหาและดูแลต่อได้ง่าย (ไม่ย้ายไฟล์เดิมของโปรเจกต์เพื่อลด Merge Conflict และคง `Resources/` path เดิมไว้ครบ)

---

## 1. สคริปต์ใหม่ในโฟลเดอร์นี้ (`Assets/_Project/InGameUI_System/`)

### `Core/` — ระบบภาษา การตั้งค่ากลาง และตัวช่วย Scrollbar
| ไฟล์ | หน้าที่หลัก |
|---|---|
| `Core/GameLocalization.cs` | ระบบสลับภาษา **English ↔ ภาษาไทย** ยกชุดทั้งเกม + โหลด Dynamic OS Thai Fallback Font ให้ TMP (`HideFlags.DontSave`) และ `EnsureThaiVerticalSafe` |
| `Core/GameUserSettings.cs` | จัดเก็บและ Apply ค่าตั้งค่าเกมทั้งหมดลง `PlayerPrefs`: Mouse Sensitivity, Camera FOV, Camera Shake, Invert Y, Hold RMB Look, Display Mode, VSync, Damage Numbers, Low-HP Vignette, Controls Hint, Directional Markers, World Loot Labels |
| `Core/GrimoireScrollHelper.cs` | ตัวช่วยห่อ Container ของหน้าต่าง UI ใดๆ ด้วย `ScrollRect + RectMask2D + Scrollbar` สีทองเหลืองธีม Grimoire เพื่อให้รายการยาว (เสาวาร์ป 10 จุด, รายชื่อผู้เล่น 10 คน ฯลฯ) เลื่อนได้ไม่ล้นจอ |

### `Grimoire/` — แท็บใหม่ในสมุด Adventurer's Grimoire
| ไฟล์ | หน้าที่หลัก |
|---|---|
| `Grimoire/GrimoireQuestJournalView.cs` | แท็บที่ 5 **Quests / ภารกิจ** ในสมุด Grimoire รองรับเควสต์ต่อเนื่อง `questChain` ทั้ง 11 เควสต์ (6 เควสต์หลัก + 5 เควสต์บอสโลก), สถานะล็อก/ปลดล็อก, รางวัล Gold+EXP+Item, Scrollbar ทองเหลือง และปุ่มปักหมุดหา NPC |

### `HUD/` — ระบบช่วยเล่นและ HUD บนหน้าจอ
| ไฟล์ | หน้าที่หลัก |
|---|---|
| `HUD/CombatFeedbackOverlayUI.cs` | แถบแดงชี้ทิศทางผู้โจมตีเมื่อโดนตี (Damage Direction Arcs) + ข้อความเตือนสั้นกลางจอเมื่อสตามิน่าหมด/สกิลติดคูลดาวน์ |
| `HUD/CoopChatUI.cs` | แชท Co-op ในเกม `[Enter]` (สลับช่อง Room / Party ผ่าน Photon Fusion 2 RPC ขนาด 264 bytes) + แถบ Quick Ping 4 ปุ่ม `[T]` + ปุ่มมุมซ้ายล่างที่หรี่แสงอัตโนมัติขณะสู้บอส |
| `HUD/DirectionalMarkerUI.cs` | หมุดชี้ทิศขอบจอสำหรับเพื่อนที่ล้ม (Revive!), หมุดแผนที่ Waypoint, NPC ส่งเควสต์ที่ครบแล้ว และบอสโลก (ซ่อนอัตโนมัติสำหรับบอสที่กำลังสู้อยู่) |
| `HUD/WorldLootLabelUI.cs` | ป้ายชื่อไอเทมดรอปบนพื้นแบบ Pooled uGUI (แยกสีตาม Tier + ระดับตีบวก + จำนวน) |
| `HUD/ZoneDiscoveryBannerUI.cs` | ป้ายประกาศชื่อพื้นที่แบบ Souls/Wuxia เมื่อเดินเข้าเขตปลอดภัย, แท่นวาร์ป หรือลานบอส (ซ่อนทันทีเมื่อ Boss HUD หรือ Modal เปิด) |

---

## 2. รูปโปรไฟล์ตัวละคร 10 รูป (เปลี่ยนได้เฉพาะหน้า Lobby เท่านั้น)
- **โฟลเดอร์**: `Assets/_Project/Resources/Avatars/Avatar_0.png` ถึง `Avatar_9.png` (Sprite 2D and UI, 256×256, ปิด MipMap, Clamp ขอบ)
- **ไฟล์ที่เชื่อมต่อ**:
  - `Assets/Code/Net/LobbyNetwork.cs` (`AvatarCount = 10`)
  - `Assets/Code/Game/AvatarPalette.cs` (ชื่อฮีโร่และสีประจำตัว 0–9)
  - `Assets/_Project/Code/HudIcons.cs` (โหลด Sprite 0–9)
  - `Assets/Code/UI/LobbyPanelUI.cs` & `Assets/Code/UI/EditPlayerPanelUI.cs` (หน้าเลือกโปรไฟล์ใน Lobby)
  - `Assets/_Project/Code/PlayerStatusHud.cs`, `Assets/_Project/UI/PartyHudUI.cs`, `Assets/_Project/Code/PlayerSaveManager.cs`

---

## 3. ไฟล์เดิมของโปรเจกต์ที่อัปเดตเชื่อมกับระบบนี้

### สมุด Grimoire & ระบบตั้งค่า
- `Assets/_Project/Inventory/InventoryUI.cs` — เพิ่มแท็บที่ 5 (Quests), เชื่อม `GameLocalization` ทั้งสมุด, เพิ่ม `[F8]` เปิดตรงไปหน้า Graphics
- `Assets/_Project/Inventory/GrimoireSystemMenuView.cs` — แบ่งหน้าตั้งค่าเป็น 3 หน้าย่อยโปร่งๆ (`GENERAL`, `GRAPHICS [F8]`, `GAMEPLAY`) + ปุ่มสลับภาษา `English / ภาษาไทย` (ตัดตัวเปลี่ยนรูปโปรไฟล์ในเกมออกตามกติกา)
- `Assets/_Project/Inventory/GrimoireWorldMapView.cs` — แปล 2 ภาษา + รองรับหมุดเพื่อนล้ม (`DownedAlly`)
- `Assets/_Project/UI/PerformanceSettingsUI.cs` & `Assets/_Project/UI/GameSystemMenuUI.cs` — ส่ง `[F8]`/`[Esc]` เข้าสมุด Grimoire + แปลหน้าต่างเน็ตหลุด 2 ภาษา

### Combat HUD, Boss Fight & Co-op
- `Assets/_Project/Code/CombatHud.cs` — ซ่อนกากบาทกลางจอเมื่อล็อกเป้า (เหลือเป้าเพชร `TargetLockSystem` ชั้นเดียว) + แปล Popup ปัดป้อง/เกราะแตก
- `Assets/_Project/Code/BossHudUI.cs` & `Assets/_Project/Code/CombatAnnouncementUI.cs` — แปล 2 ภาษา + จัดกลางข้อความบนริบบิ้นแดง + % ดาเมจบอส + แจ้งเตือนเมื่อเพื่อนวิ่งมาใกล้ตอนล้ม
- `Assets/_Project/Code/PlayerStatusHud.cs` — แปล 2 ภาษา + จัดกลางป้ายนับถอยหลังบอส + ขยายป้ายบัฟรองรับภาษาไทย + เชื่อมตัวเลือก Low-HP Vignette
- `Assets/_Project/UI/AureliaSkillHudUI.cs` — ไอคอนสกิลวาดมือ + Hover Tooltip 2 ภาษา + แปลสถานะ Valor
- `Assets/_Project/UI/ControlsGuideUI.cs` — แก้เส้นขอบลอย + ปุ่ม `[×]` พับเก็บเป็นปุ่มจิ๋ว `[H]` + พับอัตโนมัติขณะสู้บอส
- `Assets/_Project/UI/PartyHudUI.cs` & `Assets/_Project/Code/PartyManager.cs` — รูปโปรไฟล์เพื่อนทั้ง 10 แบบ + Kick / Promote หัวหน้า + ระบบ Ready Check 15 วินาที + แปล 2 ภาษา
- `Assets/_Project/Code/PlayerCombat.cs` — เพิ่ม `RPC_BroadcastCoopChat(NetworkString<_64>, int)` (264 bytes)
- `Assets/_Project/Code/PlayerFollowCamera.cs` — เชื่อมค่า Mouse Sensitivity, FOV, Camera Shake, Invert Y, Hold RMB Look

### ร้านค้า, ตีบวก, เควสต์, แผนที่, ไอเทม
- `Assets/_Project/UI/ShopPanelUI.cs` — เปรียบเทียบค่าพลังกับของที่ใส่อยู่ (Stat Delta) + ปุ่มซื้อ `x1 / x5` + แปล 2 ภาษา
- `Assets/_Project/UI/BlacksmithPanelUI.cs` — แปล 2 ภาษา + จัดป้ายช่องย่อยไม่ให้ล้น
- `Assets/_Project/Inventory/HotbarUI.cs` — Hover Tooltip + Cooldown Sweep + แปล 2 ภาษา
- `Assets/Code/Quest/QuestNPC.cs` — ซ่อน Quest Tracker อัตโนมัติขณะสู้บอส + แปล 2 ภาษาครบทั้ง Dialog, Tracker และแจ้งเตือน
- `Assets/_Project/Map/MapManager.cs` & `Assets/_Project/Map/MinimapUI.cs` — หมุดเพื่อนล้ม + แปล 2 ภาษา
- `Assets/_Project/UI/WaystoneFastTravelUI.cs`, `Assets/_Project/UI/InteractionPromptUI.cs`, `Assets/_Project/Enemy/EnemyWorldHealthBar.cs`

---

## 4. คีย์ลัดหลักในเกม (Quick Reference)
- **`[I / Tab]`** เปิดสมุด Grimoire (ตัวละคร & กระเป๋า / คู่มือ / แผนที่ / ภารกิจ / ตั้งค่า)
- **`[M]`** แผนที่โลก • **`[P]`** ปาร์ตี้ & Ready Check • **`[H]`** คู่มือปุ่มควบคุม
- **`[Enter]`** เปิดแชท Co-op (คลิกปุ่มสลับช่อง ห้องรวม/ปาร์ตี้) • **`[T]`** ส่งสัญญาณด่วน 4 ปุ่ม (`1–4`)
- **`[F8]`** เปิดหน้าตั้งค่ากราฟิกในสมุดทันที • **`[Esc]`** เปิดหน้าตั้งค่าในสมุด / ปิดหน้าต่าง
- **`[คลิกกลาง]`** ล็อกเป้าหมาย (เหลือเป้าเดียวสะอาดๆ)
