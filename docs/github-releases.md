# GitHub Releases 免费发布与应用内更新

StockLab 的 PC / Android 安装包发布不需要服务器、不需要数据库；PC 的应用内更新也不消耗 GitHub API 配额：
**公开仓库的 GitHub Releases 同时充当 PC 绿色包与 Android APK 的安装包托管、版本清单和 PC 应用内更新源**；
GitHub Actions 的 `windows-latest` 托管 runner 负责构建、签名、打包、校验和发布。

> 当前代码固定仓库为 `Zjl-shanxi/StockLab`（见 `GitHubReleasesUpdater.DefaultOwner / DefaultRepository`）。
> 仓库已改名或改用其他账号时，需要同时改这两个常量。
> **仓库必须是 Public**：私有仓库的 Release 资产匿名请求会返回 404，既不能给用户下载，也不能被应用内的更新器读取。

## 整体流程

```text
维护者：推送版本 tag v1.0.1（或手动运行 Actions）
          │
          ▼
GitHub Actions（.github/workflows/release.yml，名字 Release PC and Android）
  PC：dotnet publish 自包含 win-x64 绿色版（无需用户装 .NET）
    → StockLab-1.0.1-pc-win-x64.zip + 同名 .sha256
  Android 14+：用仓库 Secrets 中的个人 keystore 签名 release APK
    → StockLab-1.0.1-android.apk + 同名 .sha256
  → latest.json（版本、tag、两个平台的资产大小、SHA-256、下载地址）
  → 创建 draft Release，上传全部资产与发布说明，再发布为 Latest Release
          │
          ▼
PC 已安装的 StockLab：设置 →「版本更新」→「检查更新」
  读取 https://github.com/Zjl-shanxi/StockLab/releases/latest/download/latest.json
  ├─ 没有最新版本 → 提示已是最新
  └─ 有最新版本 →「下载并更新到 v1.0.1」
       下载 zip → 对比清单大小 → 校验 SHA-256 → 解压到程序同级 .stocklab-updates
       → 隐藏 PowerShell 等主程序退出 → 备份并替换程序文件 → 保留 Settings / Logs → 启动新版本
          │
          ▼
新版本启动 8 秒仍存活 → 删除旧版本备份；启动失败 → 自动回滚并重新打开旧版本

Android 14+ 用户：从 Releases 下载 StockLab-1.0.1-android.apk → 允许安装未知应用 → 安装 / 覆盖升级
（Android 端暂不支持应用内自动更新；文件名带 android.apk 或 pc-win-x64.zip，页面不会混在一起）
```

PC 更新器只访问 `releases/latest/download/latest.json` 与 `assets["win-x64"]` 指向的 zip 的 Release 下载地址，不调用
`api.github.com`，因此不会碰到未登录 API 的每小时限额。`latest.json` 内同时带 SHA-256，
下载后的文件必须与它匹配才会解压、安装；下载完整性与版本源码都依赖 GitHub 发布的 Release。Android 端目前只走发布页下载 APK。

## 首次启用（维护者只需做一次）

1. **确保仓库公开**：GitHub 仓库页 → Settings → General → Danger Zone → Change visibility →
   Make public。推送前先检查 `git status` 和待提交内容，不要把 `Settings/`、`keystore/`、签名密码、
   token 等本机数据提交进去；本仓库的 `.gitignore` 已忽略这些目录，发布流程也不会打包 `Settings/` 和 `Logs/`。
2. **把以下新增内容提交并推送到 `master`**：
   - `.github/workflows/release.yml`（本方案唯一的发布自动化配置）
   - `src/StockLab.Core/Updates/`（更新器、模型、内嵌替换脚本）
   - `src/StockLab.UI/Views/SettingsView*`、`SettingsViewModel` 的更新卡片
   - `src/StockLab.Desktop/Program.cs` 的更新服务注册、`StockLab.Desktop.csproj` / `Directory.Build.props` 的版本来源
   - `tests/StockLab.Tests/UpdateTests.cs` 以及本文档、README 的说明
3. **打开 Actions 并配置 Android 签名 Secrets**：新增 workflow 推到默认分支后即可在 Actions 页看到
   `Release PC and Android`。不要关闭仓库的 Actions；workflow 声明 `permissions: contents: write`，
   发布 Release 使用自动生成的 `GITHUB_TOKEN`。Android APK 另需仓库级 Actions secrets（Settings →
   Secrets and variables → Actions → New repository secret）：

   | Secret 名 | 值 |
   |-----------|-----|
   | `ANDROID_KEYSTORE_BASE64` | `keystore\stocklab.jks` 整个文件的 Base64（单行） |
   | `ANDROID_KEY_ALIAS` | `keystore\keystore-secrets.txt` 里的 `alias` |
   | `ANDROID_KEY_PASSWORD` | 同文件的 `keypass` |
   | `ANDROID_STORE_PASSWORD` | 同文件的 `storepass` |

   PowerShell 生成 Base64（只用于贴进 GitHub secret，不要写进仓库）：

   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes('keystore\stocklab.jks'))
   ```

   workflow 只在 Windows runner 的临时工作区还原 `keystore/stocklab.jks` 与 `keystore-secrets.txt`，构建结束即删除；
   Secrets 内容不会进入 artifact，也不要提交这两个文件。当前仓库已经配置好这 4 个 secrets；换 keystore 时需同步更新，
   否则已安装用户无法覆盖升级（`INSTALL_FAILED_UPDATE_INCOMPATIBLE`）。
4. **发布两个平台都有的版本**。当前已发布的 `v1.0.0` 是最初的 PC 单平台包；更新 workflow 后发 `v1.0.1`（或下一个版本）：

   ```powershell
   git status
   git add <确认要发布的文件，例如 .github/workflows/release.yml、src/StockLab.Core/Updates、相关 UI / 测试 / 文档改动>
   git commit -m "feat: GitHub Releases auto update for PC and Android"
   git push origin master
   git tag v1.0.1
   git push origin v1.0.1
   ```

   > 本机工作区里可能还有其它未提交改动；上面的 `git add` 只是示意，请只提交你确认的内容，
   > 不要为了发版把无关改动一并提交。当前已有安装目录里的旧程序没有更新器，需要先从 Releases
   > 下载一次带更新器的 PC 完整 zip，之后才能使用设置页里的应用内更新。

Actions → `Release PC and Android` 运行结束后，Releases 页面应看到已发布的 Release、发布说明和五个资产：

- PC：`StockLab-1.0.1-pc-win-x64.zip`、同名 `.sha256`
- Android：`StockLab-1.0.1-android.apk`、同名 `.sha256`
- 共用：`latest.json`

把 PC zip 解压到用户可写的独立文件夹，运行其中的 `JaSeq 持仓统筹.exe`；Android APK 直接传到 Android 14+ 手机安装。

## 以后如何发新版本

只有 tag 的第一个版本号段会触发发布，版本号必须是无前导零的 `MAJOR.MINOR.PATCH`：

```powershell
# 下一个版本：v1.0.1（改代码、提交、推送 master 后）
git tag v1.0.1
git push origin v1.0.1
```

也可以在 GitHub 页面手动发布：Actions → `Release PC and Android` → Run workflow → 输入 `1.0.1`
（不带 v）。workflow 会以当前所选分支的提交为发布目标，自动创建 tag `v1.0.1`。
**不需要手工改 `Directory.Build.props` 的版本号**：CI 会把 `-p:Version=<tag 去掉 v>` 传给整个构建，
把 exe / DLL 的版本号写进产物，PC 应用内显示与更新比较都以它为准。Android 的 `versionName` 同样取版本号，
`versionCode` 自动算成 `major*1000000 + minor*1000 + patch`（例如 v1.0.1 → `1000001`，只接受 minor / patch ≤ 999、major ≤ 2100）；
版本递增后 Android 可直接覆盖安装升级。

发版规则：

- 一个 tag 只发布一次；已发布的 tag / Release 不要删除或复用，改代码后递增版本号再发新 tag（workflow 会拒绝覆盖已发布 Release）。
- 先确认 `git push origin master` 成功，再推 tag；tag 要打在新代码的提交上。
- Actions 失败时，在运行记录里展开失败步骤。若失败发生在创建 Release 之前，重新推同一个 tag 前先删远端 tag、
  修复后重发；若 Release 仍是 draft，重新手动触发 workflow 会清理旧 draft 再创建（已正式发布的 Release 不会被覆盖）。
- `.github/workflows/release.yml` 会先在 draft 上上传全部资产，再 `gh release edit --latest` 公开，
  避免用户刚好看到半套资产而下载失败。

## 用户侧怎么用：先选对安装包

| 平台 | 在 Releases 下载哪个 | 怎么安装 |
|------|----------------------|----------|
| **PC（Windows 10/11 x64）** | `StockLab-<版本>-pc-win-x64.zip` | 解压整个文件夹到可写目录 → 运行 `JaSeq 持仓统筹.exe`。首次安装后可在设置页应用内更新 |
| **Android 14+** | `StockLab-<版本>-android.apk` | 传到手机 → 允许浏览器 / 文件管理器「安装未知应用」→ 点 APK 安装。用同一 keystore 签名，与旧版本可覆盖升级；暂不支持应用内自动更新 |

Android 安装包不需要解压，也不要下载 PC 的 zip（PC zip 里是可执行程序，不是安卓安装包）。
Android 用户更新版本时重新从 Releases 下载最新 `android.apk` 覆盖安装即可；升级前可先 `设置 → 数据备份 → 导出配置`。

### PC 应用内自动更新

设置页里的「版本更新」卡片（当前 LuminaUI 截图）：

![StockLab 设置页 · 版本更新](images/lumina-desktop-settings.png)

1. 解压绿色 zip 到有写入权限的文件夹（不要在 `Program Files` 等只读目录，也不要放到 `bin\Debug`）。
2. 打开 `设置` → 找到 `版本更新` 卡片，显示当前如 `当前 v1.0.0`。
3. 点 `检查更新`。读取最新 Release 的 `latest.json` 后：
   - 已是最新 / 当前版本更新：显示绿色提示，不下载任何东西。
   - 有新版本：按钮变成 `下载并更新到 v1.0.1`。点击后显示下载百分比、校验、解压；完整走完后应用自动退出、
     后台替换并重新打开新版本。整个过程不要求用户手动关闭、复制或覆盖文件。
4. `Settings`（配置）与 `Logs`（日志）会从旧目录复制到新目录，持仓、自选、快捷键等不丢。
5. 下载后校验失败会停止并清理暂存，不会替换程序；启动失败时脚本会自动回滚旧版本并重新打开它。
6. 不想自动更新或遇到网络问题：点 `打开发布页`，从 Releases 手动下载 `StockLab-<版本>-pc-win-x64.zip`，
   解压后保留原文件夹里的 `Settings` 与 `Logs` 即可。应用内下载和手动下载得到的是同一个包装包。

哪些情况不会自动替换：开发构建（`bin\Debug` / `bin\Release`）、只读目录、磁盘根目录、非 Windows 平台，
或当前程序文件不完整。此时卡片会说明原因，主按钮变成 `打开发布页下载`，走手动下载即可。

## 更新缓存与排障

- 暂存和脚本在程序目录同级的隐藏文件夹 `.stocklab-updates\v<版本>\`（与程序同卷，保证目录切换可靠）。
  解压成功后的 `package.zip` 已删除；只剩很小的 `apply-update.ps1` 和 `apply-update.log`。
- 更新后旧版本目录在成功后删除；若被占用未能删除，名字是 `<程序文件夹>.old-<时间戳>`，可关闭应用后手删。
- **卡片报 HTTP 404**：最常见是仓库仍为 Private，或还没有已发布（非 draft）且带 `latest.json` 的 Release。
- **连接超时 / 重置**：本机到 GitHub 的网络或代理问题；用浏览器能否打开 Releases 页面验证，或手动下载安装包。
- **点更新后程序退出但没有重启**：查看 `.stocklab-updates\v<版本>\apply-update.log`。常见原因是解压到无写权限目录、
  有进程占住文件，或新版本启动后立即退出；脚本会尝试回滚并重启旧版本，并在日志里留下原因。
- **Windows 提示未知发布者**：本项目没有购买代码签名证书，这是免费发布方案的限制，不是更新器错误。
- **Android 提示签名不一致 / `INSTALL_FAILED_UPDATE_INCOMPATIBLE`**：安装的旧 APK 不是用当前仓库 secret 对应的 keystore 签名（例如把本地 debug 包装到已有 release 手机上）。请换回同密钥签名的 APK；或先卸载旧包再安装（会清掉该应用本地配置）。
- **检查更新正常但没有更新按钮**：确认 `latest.json` 的 `version` 大于程序当前版本；Release 必须标记为 Latest 且非 Pre-release / draft。
- 仅用于本地验证 / 镜像：环境变量 `STOCKLAB_UPDATE_MANIFEST_URL` 可覆盖 `latest.json` 地址（资产地址仍取清单里的 `assets["win-x64"].url`；本次需求的正式流程不需要设置它）。

## latest.json 格式（CI 生成）

```json
{
  "version": "1.0.1",
  "tag": "v1.0.1",
  "releaseUrl": "https://github.com/Zjl-shanxi/StockLab/releases/tag/v1.0.1",
  "publishedAt": "2026-12-28T04:55:32Z",
  "assets": {
    "win-x64": {
      "file": "StockLab-1.0.1-pc-win-x64.zip",
      "size": 74392498,
      "sha256": "623f32177726173aac9e6931b8fd8c23ea2f4ca66a18f693831accb62fcb0fc2",
      "url": "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.1/StockLab-1.0.1-pc-win-x64.zip"
    },
    "android": {
      "file": "StockLab-1.0.1-android.apk",
      "size": 80879433,
      "sha256": "594b04e5c98b15f8fe832257fec77622ec6d3c0797fbfe52fa8c591992f6a2ad",
      "url": "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.1/StockLab-1.0.1-android.apk",
      "minSdk": 34
    }
  }
}
```

PC 应用要求 `version` 与 `tag` 一致、tag 形如 `v1.2.3`、`assets["win-x64"].file` 是不含路径的 `.zip`、
有合法 URL / 大小 / SHA-256。Android 的 `assets["android"]` 目前供发布页与后续安卓端使用，PC 更新器会忽略；
当前 PC 仅构建 `win-x64`，其它 PC 架构在运行时显示「没有提供当前平台安装包」。
