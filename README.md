# 龙娘涟漪 · Codex

Codex 启动动画与动态壁纸个性化版本，由 Efaroar 维护。

当前版本：**34.16.0.12**。基于 HanwenZhang-George 社区 R16，保留 Astra 头像，并整合窗口恢复、视频切换防闪烁和底部输入区透明度修复。

## 保留和改进

- **Astra 头像**：`build-inputs/astra-avatar.ico`，编译到四个程序组件中。
- **窗口恢复**：动画结束后恢复原窗口的位置、尺寸和最大化状态；最小化重播恢复最小化之前的显示状态。
- **切换视频防闪烁**：保留上一段的最后一帧，等待下一段真实出帧后淡入；统一应用透明度，避免过渡时忽亮忽暗。
- **底部白条修复**：兼容移除了 `inset-x-0` 的客户端输入区背景结构，保持输入框尺寸、点击和输入行为。
- **R16 稳定性改进**：提前关闭动画时继续准备壁纸；区分已有客户端、后台进程和重复启动；改善慢启动等待、页面适配及诊断。

## 下载完整便携版

在新电脑上使用时，请从 [GitHub 发布页](https://github.com/Efaroar/codex-dragon-ripple/releases/tag/v34.16.0.12) 下载 **`CodexDragon-Ripple-34.16.0.12-Windows-x64-full.zip`**。

完整包包含四个已编译程序、全部 46 项媒体与字体资源（含 6 段视频）、Astra 头像及对应源码，无需另行收集视频或编译。GitHub 自动生成的 `Source code` 压缩包只含源码。

1. 在 Windows 10/11 x64 新电脑上安装 .NET Framework 4.8+ 和官方 Microsoft Store Codex，先确认官方客户端正常运行。
2. 将完整 ZIP **全部解压**到准备长期保留的可写目录；正常完整退出 Codex，再双击最外层 `Launch.exe`。
3. 首次运行自动识别这台电脑上的官方客户端，使用包内通用默认配置；账号登录和个人偏好在新电脑上自行设置。

详细步骤、头像快捷方式和校验方法见 [QUICK-START.txt](QUICK-START.txt)。Releases 同时提供 ZIP 的 SHA-256 校验文件；本仓库的 Git 历史仍只保存源码与文档。

## 素材与构建

仓库包含源码、头像、构建脚本、通用配置模板和测试。原始视频、字体等大素材在完整 Release ZIP 中提供，不存入 Git；素材来源和原始哈希保持上游完整包一致。

1. 安装 Windows 10/11 x64、.NET Framework 4.8+，确认官方 Microsoft Store Codex 可以正常运行。
2. 从本仓库 Releases 或[上游发布页](https://github.com/HanwenZhang-George/codex-startup-animation/releases/tag/community-v34-r5)获取包含匹配素材的完整包并解压。Source code ZIP 不含完整媒体，不能代替完整包。
3. 在 **Windows PowerShell 5.1** 中进入本仓库，执行以下命令。`D:\CodexDragon-Media` 是示例路径，请替换成实际解压目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -MediaRoot 'D:\CodexDragon-Media'
```

默认产物位于 `dist`，文件名使用本页列出的完整 ZIP 名称。构建会逐项验证 `media-manifest.json` 中全部 46 项素材的大小和 SHA-256，编译四个程序，并生成发行清单和 ZIP。输出目录必须尚不存在；仅构建目录时可加 `-SkipZip`。

维护者推送与程序版本一致的新标签 `vA.B.C.D` 后，GitHub Actions 会自动构建并验证完整便携包，发布 ZIP 和 SHA-256 校验文件，再同步 README 和快速入门。手动运行构建工作流只做演练。详见[发布与重试说明](docs/MAINTENANCE.md)。

`launcher.config.xml` 是不含账号、密钥或本机安装路径的通用模板，官方客户端身份由启动器自动识别。

## 使用与维护

正常完整退出 Codex，然后启动构建目录中的 `Launch.exe`。已有普通客户端仍在运行时，按提示完整退出再重试；启动器不会强行结束它。

快捷方式可命名为 **龙娘涟漪 · Codex**，目标使用 `Launch.exe`，图标使用同目录的 `astra-avatar.ico`。更改入口后应在首次真实重启后检查整个开始菜单，避免重复 ChatGPT 项。

- [版本记录](CHANGELOG.md)
- [验证范围](docs/VALIDATION.md)
- [上游版本与素材来源](docs/UPSTREAM.md)
- [维护说明](docs/MAINTENANCE.md)

支持已验证的官方 Store Codex Electron 客户端。框架、协议或页面结构发生较大变化时，仍可能需要适配。

## 来源和署名

- 原项目：[mytjxs/codex-startup-animation](https://github.com/mytjxs/codex-startup-animation)
- 社区修复和发布打包：[HanwenZhang-George/codex-startup-animation](https://github.com/HanwenZhang-George/codex-startup-animation)
- 本仓库：Efaroar 的「龙娘涟漪」个性化维护版；本地修复与整理使用 Codex 辅助完成。

本项目不是 OpenAI 官方发行版。原始来源说明和字体许可保留在 [SOURCE-PROVENANCE.txt](SOURCE-PROVENANCE.txt) 与 [FONT-LICENSE.txt](FONT-LICENSE.txt)。上游未明确授予整体项目代码和全部媒体的发行许可，本仓库不自行替上游添加 MIT 等许可证；详见 [NOTICE.md](NOTICE.md)。

仓库不包含运行日志、诊断报告、备份、个人配置、账号数据、聊天记录或壁纸会话文件。
