# 维护说明

## 推送标签并自动发布

1. 把 `build-inputs/RuntimeMetadata.cs` 中的 `RippleRelease.Number` 改成高于最新正式版的四段版本号。在 `CHANGELOG.md` 中按原有格式添加这一版的变更。提交并推送到 `main`，确认当前提交就是要发布的版本。
2. 在仓库根目录用 PowerShell 执行以下命令。最后一行会触发**公开发布**，每次只推一个新标签。

```powershell
. .\packaging\PackageTools.ps1
$tag = 'v' + (Get-RippleReleaseVersion (Get-Location).Path)
git tag -a $tag -m "Dragon Ripple $tag"
if ($LASTEXITCODE -eq 0) { git push origin "refs/tags/$tag" }
```

3. 在 [Build and publish portable release](https://github.com/Efaroar/codex-dragon-ripple/actions/workflows/portable-release.yml) 查看结果。只接受新建的 `vA.B.C.D` 标签。普通分支推送、移动或删除标签、预发布后缀都不会发布。在 Actions 中选择 `main` 手动运行只会演练构建和验证，跳过上传、正式发布及文档提交。

### 构建与校验

Windows 构建机从固定的 [v34.16.0.12 完整包](https://github.com/Efaroar/codex-dragon-ripple/releases/tag/v34.16.0.12) 读取素材。请保留原附件。脚本先验证整个 ZIP 的 SHA-256，再只提取 `media-manifest.json` 指定的 46 项素材，逐项检查大小及 SHA-256。程序、Astra 头像、壁纸脚本和说明来自本次标签。构建后会重新解压，检查清单、6 段视频、4 个程序的版本与头像、下载文档和署名。云端无需安装或启动 Codex。

若以后更换素材，先准备经过验证的公开素材来源，同时更新 `packaging/Build-PortableRelease.ps1` 的来源与哈希、素材清单和相应测试。素材缺失或校验失败时构建会停止。切勿把运行目录、登录信息或个人配置提交到 Git。

本地也可在干净的检出目录中使用 Windows PowerShell 5.1 执行 `.\packaging\Build-PortableRelease.ps1 -WorkDirectory <新目录>`，加 `-MediaArchive <固定版本的完整ZIP路径>` 可跳过下载。原来的 `.\Build.ps1 -MediaRoot <完整素材目录>` 仍可独立构建。

### 发布与重试

构建任务只有读取权限。发布任务重新核对标签、提交和版本，再向草稿上传完整 ZIP 和同名 `.sha256`。两个附件的大小和 GitHub 摘要必须全部匹配，才能发布为最新版。随后工作流会匿名下载并校验，同时直接调用文档同步。整个流程使用 GitHub 自带的临时令牌，无需保存个人令牌。

- 上传中断时，在临时构建产物保留的 1 天内选择 **Re-run failed jobs**。相同提交和包哈希的自动草稿可以补传缺失附件。遇到手工草稿、不同哈希或损坏附件时先检查草稿，流程不会覆盖已有文件。
- 正式发布后，下载验证失败不会撤销已经发布的版本。先检查附件与校验值，再重跑失败的任务。不要移动已发布标签。
- 文档任务需要默认分支的写入权限。可以在 [Sync portable release documentation](https://github.com/Efaroar/codex-dragon-ripple/actions/workflows/sync-release-docs.yml) 选择 `main` 重新同步最新版。手工发布正式版时，仍要先把标准 ZIP 和校验文件上传到草稿再发布。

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
