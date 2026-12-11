# Live2D 角色交付清单（江晚萤 / 陆洵）

工程已按 **1B+C / 2A / 3C / 4C** 接好槽位：**不产模型，换 json 即用**。  
静帧头像与成曲覆盖路径见 `docs/资产投放清单_v149.md`。

## 投放路径

| 角色 | 主文件 |
| --- | --- |
| 江晚萤 | `assets/live2d/jie/Jie.model3.json` |
| 陆洵 | `assets/live2d/luxun/Luxun.model3.json` |

## 会自动挂上的位置

1. **约会冷场旁观者**（`ColdWatchers`）
2. **对白圆头像**（`DialogueBox`，立绘 id 以 `jie_` / `luxun_` 开头）
3. **同框停顿迷你脸**（`SharedFramePause`）

无模型或关闭设置「角色 Live2D」→ 自动回退水彩 L2 / 静帧 PNG。

## Cubism 导出建议

- Cubism Editor 导出 **Cubism 3+**（`.model3.json` + `.moc3` + 纹理）
- 至少：Idle 呼吸/眨眼；Expressions：soft / smile / laugh / shy / surprise（她）；soft / smile（他）
- 纸笺与圆头像以**半身/脸部**为主，全身需在游戏里靠取景裁切
- **不要**在 Idle/反应动作里挂试听语音（冷场无声）
- Core 版本需与本仓 GDCubism 对齐（当前 **Cubism 5 Native R4.1**）

## 本机验证

1. 放入 `Jie.model3.json` / `Luxun.model3.json`
2. 设置确认「角色 Live2D」开启
3. 进 Ch18 对白看圆头像；进冷场看桌角；触发同框看迷你脸
4. 可选 F10：无正式模型时用 Haru/Mao 验通路（会串皮，仅开发）

## 开关

| 设置 / 快捷键 | 作用 |
| --- | --- |
| 角色 Live2D | 有正式模型时启用三槽 |
| F10 样例 Live2D | 仅 Haru/Mao 验技术 |
| 减弱动效 | 减速、关物理，留慢眨眼 |
