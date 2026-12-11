# 江晚萤 · Live2D 投放目录

把 Cubism 导出物放到本目录，**主文件必须命名为**：

```text
Jie.model3.json
```

同目录需包含其引用的 `.moc3`、纹理、expressions、motions 等。

放到位后：冷场旁观者 / 对白圆头像（`jie_*`）/ 同框迷你脸会自动改用 Live2D（设置里「角色 Live2D」保持开启）。

表情建议命名（对白 id 会映射到这些名，也可只靠 fallback）：

| 建议 Expression 名 | 对应对白立绘 |
| --- | --- |
| soft | jie_cold_soft |
| smile | jie_smile / jie_cold_smile |
| laugh | jie_laugh |
| shy | jie_shy |
| surprise | jie_surprise |

详见 `docs/Live2D角色交付清单.md`。
