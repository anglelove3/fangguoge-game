# Live2D 接入说明（GDCubism）

真 Live2D 需要三样东西，缺一不可：

1. **Live2D Cubism SDK for Native**（须同意 Live2D 官方许可后下载）
2. **GDCubism** 预编译插件：https://github.com/MizunagiKB/gd_cubism/releases  
   （Godot 4.3+；本仓为 4.7.2 .NET；预编译包版本须与 Core 对齐，本仓为 **5-r.4.1**）
3. **角色 `.model3.json` + 纹理/动作**（Cubism Editor 导出；不能用普通 JPG 代替）

## 本仓当前状态（v1.49）

| 项 | 状态 |
| --- | --- |
| GDCubism + Cubism Core R4.1 | 已装 |
| 江晚萤 / 陆洵 | 目录已留：`assets/live2d/jie|luxun/`（放 `Jie|Luxun.model3.json` 即用） |
| 三槽 | 冷场旁观者、对白圆头像、同框迷你脸 |
| 样例 Haru/Mao | 仅 F10；正式角色不依赖样例 |
| 回退 | 无模型 → L2 / 静帧 PNG |

入口：`CharacterLive2D` + `Live2DPortraitHost`。交付规范：`docs/Live2D角色交付清单.md`。

### 玩法侧行为

- 纸笺槽 **半身取景**（`adjust_scale` + `adjust_position`）
- 反应用参数轻推（点头/侧耳），**不播 TapBody**（已去掉 Haru Sound 引用）
- 「减弱动效」：极慢速 + 关物理/呼吸，保留眨眼；设置中途切换会立刻生效

## 换正式角色模型

1. 模型放到例如 `assets/live2d/jie/`（含 `.model3.json`）。
2. 改 `Live2DPortraitHost.DefaultHerModel` / `DefaultHimModel`（非 haru/mao 路径会自动启用）。
3. 按 Expression 名调整 `ColdWatchers.ApplyPortraitMood`。
4. 发行前确认 Cubism Core 的 Proprietary 分发条件；导出已排除 `tools/*`。

## 演示口径

「冷场旁观者槽已接 GDCubism；默认水彩 L2。F10 可开官方样例验通路；正式立绘换 `.model3.json` 即自动替换。」
