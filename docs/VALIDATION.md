# 验证范围

34.16.0.1 于 2026-10-31 通过 24 组回归及 `Launch.exe --check`。这里只保存不含个人环境信息的结果摘要，原始日志、报告和截图不进入仓库。

| 范围 | 已通过的测试 |
| --- | --- |
| 启动与窗口 | MinimizedReplay、NativeRestoreVisibility、EarlyAnimationDismissal、ExistingClientStartup、StartupLifecycleRecovery、SlowStartupCompatibility、EarlyRevealHost、InitialVisibilityRecovery、ResourceProtectionRecovery、OfficialRegisteredPath、OfficialIdentityTransitions |
| 页面与媒体 | RendererLayout、RendererShellRoutes、RendererTransitions、RendererAsyncLifecycle、RendererMemory、RendererMediaCycles、RendererClipSwitch、RendererFooter、RendererPixels |
| 诊断 | EarlyDismissalDiagnostics、StartupHistoryDiagnostics、WarmStartDiagnostics、LayoutGeometryDiagnostics |

重点结果：最小化重播与恢复 422 项检查；原窗口恢复 124 项；动画关闭/跳过 315 项；底部白条 32 项；防闪烁截图 17 项。双向视频切换的加载空档中，像素最大通道差为 1/255。

随后真实重启确认整合版宿主运行、动画交接成功、壁纸实际出帧。用户目视确认窗口大小正常，白条和切片闪烁均已消失。这些结果不代表所有硬件或未来客户端更新自动兼容。

## 运行选定测试

原生测试使用 Windows PowerShell 5.1，通常通过自建窗口、独立非输入桌面或模拟会话进行。先阅读测试源码中的边界说明，输出目录选在仓库之外。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-MinimizedReplay.ps1 -OutputDirectory "$env:TEMP\Ripple-Minimized-Test"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-NativeRestoreVisibility.ps1 -OutputDirectory "$env:TEMP\Ripple-Restore-Test"
```

浏览器测试需要 Node.js、Playwright 和 Chromium 系浏览器；像素截图测试还需要 `sharp`。`CHROME_BIN` 指向本机测试浏览器，模块须能被 Node.js 正常解析。测试使用独立页面，不连接真实 Codex 会话。

```powershell
node .\tests\Test-RendererFooter.cjs "$env:TEMP\Ripple-Footer-Test" .\renderer.js
node .\tests\Test-RendererPixels.cjs "$env:TEMP\Ripple-Pixels-Test" 'D:\CodexDragon-Media' .\renderer.js
```

`D:\CodexDragon-Media` 是完整素材包解压目录的示例。测试通过不能代替真实客户端启动后的画面确认。
