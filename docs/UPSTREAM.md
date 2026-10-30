# 上游版本与素材

- 源码：https://github.com/HanwenZhang-George/codex-startup-animation
- R16 提交：`1f799814af52c14c8a6a000bee60f1fb238e55dc`
- 源码目录：该提交的 `community-v34/`
- 完整来源沿革：`SOURCE-PROVENANCE.txt`

发布标签 `community-v34-r5` 和文件名被上游复用。同步时以提交 SHA 为依据，不能根据文件名中的 r5 判断版本。

本版本使用上游 46 项媒体、字体和图像素材，包括 6 个 MP4，不重新编码视频。`media-manifest.json` 保存每项素材的相对路径、字节数和 SHA-256，构建时逐项校验。

本次审核对应 R16 完整包：

```text
文件名：CodexDragon-V34-Portable-Windows-x64-r5.zip
字节数：369681871
SHA-256：23243E01A53A80C7B73E5A970160D46556B7A0D727FB7991E5693EAA4268C3FF
```

此摘要仅对应这份 R16 文件。上游若替换下载地址，应重新核对发布说明并验证实际素材，不修改清单来绕过不匹配。

后续同步应在独立分支比较新上游和此固定基线，再运行相关回归。特别注意 `renderer.js`、`NativeHandoff.cs` 和 `NativeRestoreGuard.cs`，直接覆盖可能丢失帧衔接、底部白条或窗口恢复修复。
