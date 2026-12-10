# 维护说明

## 发布版本与下载说明

1. 准备新版时，在 `build-inputs/RuntimeMetadata.cs` 的 `RippleRelease.Number` 填入四段版本号。程序版本和标准便携包名使用这个数值。用于诊断的描述后缀在同文件的 `AssemblyInformationalVersion` 中。
2. 在 Windows PowerShell 5.1 中运行 `.\Build.ps1 -MediaRoot <完整素材目录>`。默认构建在 `dist` 中生成与版本对应的完整 ZIP 和同名 `.sha256`。构建会在计算发行清单前生成包内说明。显式指定 `-OutputDirectory` 时，本地 ZIP 仍沿用所选目录的名称。
3. 在对应提交上创建带 `v` 前缀的版本标签，发布正式 Release。先将标准名称的 ZIP 和校验文件传到草稿，然后发布为最新版。GitHub Actions 会根据最新版标签和这两个附件，把对应的 README 和快速入门同步到默认分支。
4. 如果发布后才上传附件，或由另一个工作流使用 `GITHUB_TOKEN` 发布，可以在 Actions 的 **Sync portable release documentation** 中从默认分支手动重跑。工作流需要向默认分支写入文档的权限。

下载说明的正文维护在 `packaging/templates/README.md.in` 与 `packaging/templates/QUICK-START.txt.in`。保留版本和 ZIP 名的占位符。要在本地预览，运行 `.\packaging\Sync-ReleaseDocs.ps1 -Version <四段版本号>`；用 `-DestinationDirectory` 可指定已有的预览目录。

## 本机启动入口

1. 备份正在使用的完整安装目录与快捷方式，备份保存在仓库之外。
2. 在新目录构建，验证发行清单和相关回归，不覆盖正在使用的程序。
3. 保留 Astra 头像、原窗口恢复、最小化重播恢复、跨视频帧衔接和底部透明规则。
4. 更新已有「龙娘涟漪 · Codex」快捷方式。其他动画入口若不存在，不擅自补建；已有入口保持不变。
5. 正常完整退出 Codex，从更新入口启动，确认实际宿主版本、画面和窗口状态。

## 开始菜单核查

修改启动方式后及第一次真实重启后，都检查整个开始菜单。

官方注册入口通常是 `OpenAI.Codex_2p2nqsd0c76g0!App`。额外的 `ChatGPT.lnk` 可能形成重复显示，必须读取当前目标与参数，核实确为重复后再处理。

先备份并验证哈希，再移除已确认的重复项；保留官方入口及其他动画入口。不能凭文件名删除任意同名快捷方式，也不应卸载应用或修改聊天数据。出现时间与重启相近不能单独证明创建者。

以上是维护流程；本版本没有后台常驻清理程序，也不会在每次启动时自动删除快捷方式。

## 仓库边界

纳入源码、头像、通用配置模板、构建脚本、测试、来源和维护说明。

排除运行日志、诊断输出、备份、快捷方式、构建产物、媒体下载缓存、账号配置、会话文件、聊天数据、凭据和本机路径。

测试源码中的 `SECRET`、`PRIVATE_SENTRY`、`example.invalid` 等是上游检验隐私过滤使用的合成数据，不是真实账号或凭据。
