# 性能 / 贴图审计（2027-01-02）

> 范围：仓库内贴图像素尺寸、文件体积、Godot `.import` 的 `mipmaps/generate`。  
> 方法：读取 PNG/JPEG 文件头与 `.import`，不启动引擎、不改资产。  
> 对照版本：`project.godot` **1.63.0**，设计分辨率 1920×1080，默认窗口 1280×720，渲染 GL Compatibility。  
> 导出：`export_presets.cfg` 的 Windows 预设会排除 `docs/*`、`美术打磨/*`、`tools/*`，因此商店胶囊和「美术打磨/历史版本」不进玩家包；`assets/` 仍按 `all_resources` 打进包。

本次**没有改任何贴图或 import**。下面只列可执行的后续动作。

---

## 1. 总览

| 项 | 数量 / 体积 |
|---|---|
| `assets/` 贴图 | 294 张，约 164 MB 源文件 |
| `assets/` 总源文件 | 约 283 MB（含音频约 79 MB / 42 个） |
| `assets/` 开启 mipmap | 39 张（对白立绘 `assets/portraits/` 25 张 + 微信头像等 14 张） |
| `assets/` 关闭 mipmap | 255 张 |
| `assets/art/backgrounds/` | 93 张，**全部** `mipmaps/generate=false` |
| 其中边长 ≥ 1280 的背景 | 93 张全部未开 mipmap |

对白立绘已经按 2026-12-30 的打磨开了 mipmap，这条是对的。背景、壁纸、卡面、骑行件仍全部关着。

窗口默认是 1280×720，背景却是 1920×1080。缩放绘制时，无 mipmap 的大图更容易出现闪烁和多余带宽。全屏 1080p 且 1:1 贴图时，关 mipmap 可以保持水彩边缘更锐，这是取舍，不是漏导。

---

## 2. 优先处理（会进玩家包）

### 2.1 体积明显偏大的 PNG

多数章节背景已经是约 400–850 KB 的 1920×1080 JPG。下面这些仍是未压缩倾向的大 PNG：

| 文件 | 尺寸 | 源文件 | mipmap | 运行时引用 |
|---|---|---|---|---|
| `assets/art/backgrounds/wallpaper_cold_v2.png` | 1080×1920 | 3340 KB | 关 | `PhoneShell` 冷色壁纸 |
| `assets/art/backgrounds/wallpaper_day_v2.png` | 1080×1920 | 3092 KB | 关 | `PhoneShell` 日间壁纸 |
| `assets/art/backgrounds/wallpaper_warm_v2.png` | 1080×1920 | 2311 KB | 关 | `PhoneShell` 暖色壁纸 |
| `assets/art/backgrounds/school_gate_autumn_v1.png` | 1792×1024 | 3173 KB | 关 | 第十四章已改用 `ch14_gate_march_v2.jpg`；仅 flavor 注释还提到旧名 |
| `assets/art/backgrounds/beach_day_v1.png` | 1536×1024 | 2777 KB | 关 | `docs/视觉圣经_v1.md` 写明第七章已不再引用 |
| `assets/art/ride/v2_99km/moto_outfit_front_hd.png` | 1728×2304 | 4821 KB | 关 | `RideTrack` 未加载；骑行用的是分帧 `rider_moto_body_f*.png` |
| `assets/art/cards/card_scarf.png` | 1536×1024 | 2119 KB | 关 | 背包 / 商店 / 书桌图标 |
| `assets/art/cards/card_ticket.png` | 1536×1024 | 1971 KB | 关 | 第三章卡面 |
| `assets/art/cards/card_notes.png` | 1536×1024 | 1540 KB | 关 | 第三章卡面 / 书桌 |
| `assets/art/props/our_first_photo.png` | 1024×1024 | 1610 KB | 关 | 纪念物 |
| `assets/art/chat/photo_riverside_*.png` | 1024×1024 | 1.5–1.7 MB | 关 | 微信照片 |

**建议动作**

1. 三张手机壁纸：导出为 1080×1920 JPG（质量 85 左右）或至少压 PNG。手机壳里显示远小于源图像素，3 MB 级 PNG 不划算。壁纸是 UI，可继续关 mipmap。
2. 卡面 / 纪念照片：实际 UI 格子远小于 1536×1024。可降到 768 或 1024 长边，并改 JPG/WebP（无透明需求时）。
3. 确认无引用后，把 `beach_day_v1.png`、`moto_outfit_front_hd.png`、`school_gate_autumn_v1.png` 移出 `assets/` 或加进导出排除。三张合计约 **10.5 MB** 源文件，且 `moto_outfit_front_hd` 是全库最大的运行时目录贴图。
4. 骑行目录里若仍留着 `rider_moto_hd.png` 这类参考件，同样核对其是否被 `RideTrack.EnsureRideArt()` 加载；未加载就不要进玩家包。

### 2.2 背景 mipmap

`assets/art/backgrounds/` 93 张全部关 mipmap，包括全部 1920×1080 章节图、结局 CG、骑行 1080p 远景。

**建议动作**

- 若 Steam 默认窗口仍是 1280×720：给全屏背景打开 mipmap，减少缩小时闪烁。水彩颗粒会略软，需要进游戏看一眼主菜单和第一章。
- 若 Steam 默认改 1920×1080 全屏、且禁止玩家缩小：背景可以继续关 mipmap，保持锐度。
- 无论哪种，**UI 图标、手机壁纸、卡面继续关 mipmap**；对白立绘保持现在的开启状态。

### 2.3 Live2D 样例贴图

| 文件 | 尺寸 | 源文件 | mipmap |
|---|---|---|---|
| `assets/live2d/mao/Mao.2048/texture_00.png` | 2048×2048 | 3058 KB | 关 |
| `assets/live2d/haru/Haru.2048/texture_00.png` | 2048×2048 | 1491 KB | 关 |
| `assets/live2d/haru/Haru.2048/texture_01.png` | 2048×2048 | 1161 KB | 关 |

Haru / Mao 是通路样例，默认不进游玩画面（F10 才开）。正式发行包应排除样例模型和 Cubism 专有库，避免体积和许可证问题。正式江晚萤 / 陆洵模型本来就不在 GitHub 仓里。

---

## 3. 不进玩家包、但仓库里仍偏大

这些被导出排除，不影响 Steam  depot，只影响克隆体积：

- `docs/steam_store_assets/library_hero_3840x1240.png`：3840×1240，5530 KB。这是 Steam 库英雄图的正确尺寸，**不要为了游戏性能去压它**；上传前按 Steam 后台要求检查即可。
- `美术打磨/历史版本/` 里多张 1792×1024 / 1536×1024 PNG，单张 2.7–3.3 MB。导出已排除。

商店胶囊 7 张 mipmap 全关，这对编辑器预览无妨，它们不是运行时场景贴图。

---

## 4. 和旧性能体检的关系

`docs/性能体检_2026-10-22.md` 测的是帧时间，不是贴图。当时 17 个场景平均 120 FPS，尖峰在 Ch13 / Ch12 / Ch06 的逐帧几何，不在 draw call。本次贴图审计不推翻那个结论。

Steam 发行前更值得做的是：

1. 先砍未引用大图和壁纸体积（下载与内存都受益）；
2. 再决定 720p 窗口下背景要不要开 mipmap；
3. 样例 Live2D 不要进正式 depot。

---

## 5. 复测命令

在仓库根目录用任意能读 PNG/JPEG 头的脚本即可。核对点：

- 源文件边长是否大于 2048（运行时 `assets/` 目前没有超过 2048 的边，最大运行时图是 2048 样例 Live2D 与 1920×1080 背景）；
- `.import` 里 `mipmaps/generate`；
- 文件是否仍被 `.cs` / `.tscn` / `.json` 引用。

改完 import 后需要让 Godot 重新导入，再打一次 Windows 包看 `.pck` 体积。
