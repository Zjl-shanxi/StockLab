# GitHub Releases 免费发布与应用内更新

StockLab 的 PC / Android 安装包发布不需要服务器、不需要数据库；两端的应用内更新也不消耗 GitHub API 配额：
**公开仓库的 GitHub Releases 同时充当 PC 绿色包与 Android APK 的安装包托管、版本清单和 PC / Android 应用内更新源**；
GitHub Actions 的 `windows-latest` 托管 runner 负责构建、签名、打包、校验和发布。

> 当前代码固定仓库为 `Zjl-shanxi/StockLab`（见 `GitHubReleasesUpdater.DefaultOwner / DefaultRepository`）。
> 仓库已改名或改用其他账号时，需要同时改这两个常量。
> **仓库必须是 Public**：私有仓库的 Release 资产匿名请求会返回 404，既不能给用户下载，也不能被应用内的更新器读取。

## 整体流程

```text
用户在当前对话中明确要求发布更新到 GitHub
维护者 / 获授权的 agent：Actions 手动 Run workflow（输入 version，confirm_publish=PUBLISH）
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

Android 已安装的 StockLab（v1.0.2+ 内置更新器，v1.0.3+ 自动代理回退）：启动后自动检查一次，也可在设置 →「版本更新」手动检查
  同样读取 latest.json 的 assets["android"]
  ├─ 没有最新版本 → 提示已是最新
  └─ 有最新版本 →「下载并更新到 vX」
       下载 android.apk → 校验大小与 SHA-256 → 缓存到 app cache/updates
       → 未授予「安装未知应用」时打开系统授权设置；授权后返回再点「安装下载好的 vX」
       → FileProvider content:// 交给系统包安装器 → 用户确认安装 → 系统覆盖升级（配置保留）
```

PC / Android 更新器都只访问 `releases/latest/download/latest.json` 与各自 asset 的 Release 下载地址，不调用
`api.github.com`，因此不会碰到未登录 API 的每小时限额。`latest.json` 内同时带 SHA-256，
下载后的文件必须与它匹配才继续安装（PC 解压替换；Android 交给系统安装器）。Windows 桌面版可自动替换并重启；
Android 普通应用无法静默覆盖自己，最后一步必须由系统安装器让用户确认；系统同时校验 APK 签名与已安装版本一致。
Android 安装包文件名以 `android.apk` 结尾，PC 绿色包以 `pc-win-x64.zip` 结尾，两者不会混在一起。

## 首次启用（维护者只需做一次）

1. **确保仓库公开**：GitHub 仓库页 → Settings → General → Danger Zone → Change visibility →
   Make public。推送前先检查 `git status` 和待提交内容，不要把 `Settings/`、`keystore/`、签名密码、
   token 等本机数据提交进去；本仓库的 `.gitignore` 已忽略这些目录，发布流程也不会打包 `Settings/` 和 `Logs/`。
2. **把以下新增内容提交并推送到 `master`**：
   - `AGENTS.md`、`CLAUDE.md`、`.github/copilot-instructions.md`（仓库级基础设计 / 会话默认配置与发布门禁）
   - `.github/workflows/release.yml`（本方案唯一的发布自动化配置）
   - `src/StockLab.Core/Updates/`（更新器、模型、内嵌替换脚本）
   - `src/StockLab.UI/Views/SettingsView*`、`SettingsViewModel` 的更新卡片
   - `src/StockLab.Desktop/Program.cs` 的更新服务注册、`StockLab.Desktop.csproj` / `Directory.Build.props` 的版本来源
   - `src/StockLab.Android/Updates/AndroidAppUpdater.cs`、`Application.cs` / `MainActivity.cs` 的注册，
     `AndroidManifest.xml` 与 `Resources/xml/update_paths.xml` 的 FileProvider / 安装权限配置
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
4. **发布带 Android 应用内更新器的版本**。版本历史：`v1.0.0` 只有 PC；`v1.0.1` 首次同时有 PC / Android 安装包，
   但 Android 端还没有应用内更新器；`v1.0.2` 起 Android 也内置检查 / 下载 / 校验更新；
   **`v1.0.3` 起 Android 直连 GitHub 失败会自动回退公开下载代理**。发布下一个版本（示例 v1.0.4）：

   ```powershell
   git status
   git add <确认要发布的文件，例如 .github/workflows/release.yml、src/StockLab.Core/Updates、相关 UI / 测试 / 文档改动>
   git commit -m "feat: GitHub Releases auto update for PC and Android"
   git push origin master
   ```

   然后在**用户明确要求发布之后**运行手动 workflow：

   ```text
   GitHub Actions → Release PC and Android → Run workflow
     version: 当前要发布的版本（不带 v）
     confirm_publish: PUBLISH
   ```

   也可由维护者或获授权 agent 执行 `gh workflow run release.yml --ref master -f version=1.0.4 -f confirm_publish=PUBLISH`
   或调用同一 GitHub Actions workflow_dispatch API。**推送 tag 不会触发发布；必须显式 dispatch + confirm_publish=PUBLISH**。

   > 本机工作区里可能还有其它未提交改动；上面的 `git add` 只是示意，请只提交你确认的内容，
   > 不要为了发版把无关改动一并提交。旧版程序可能没有更新器：PC 的 v1.0.0 及更早、Android 的 v1.0.1 及更早
   > 需要先从 Releases 手动安装一次带更新器的包（PC 绿色 zip / Android v1.0.2+ APK），之后才能使用应用内更新。
   > Android v1.0.2 还没有代理回退：若该网络直连 GitHub 失败，也要手动安装 v1.0.3+ APK 一次。

Actions → `Release PC and Android` 运行结束后，Releases 页面应看到已发布的 Release、发布说明和五个资产：

- PC：`StockLab-1.0.4-pc-win-x64.zip`、同名 `.sha256`
- Android：`StockLab-1.0.4-android.apk`、同名 `.sha256`
- 共用：`latest.json`

把 PC zip 解压到用户可写的独立文件夹，运行其中的 `JaSeq 持仓统筹.exe`；Android APK 直接传到 Android 14+ 手机安装。

## 以后如何发新版本（必须当次用户明确授权）

**默认禁止发布。** 在新的 agent 会话中，只有用户明确、单独地说“发布更新到 GitHub / 发版 / 发 Release（PC 和 Android）”时，
才可以执行这一节；改代码、修 bug、构建、测试、写文档、更新截图、普通 commit / push master 都**不构成发布授权**。
这条是根目录 `AGENTS.md`（DSH 等 agent 自动加载的默认配置）中的最高优先级规则。

1. 确保要发布的代码已提交并推送到 `master`；版本号是用户指定的版本或无前导零的下一个 `MAJOR.MINOR.PATCH`（不带 v）。
2. Actions → `Release PC and Android` → **Run workflow**：
   - `version` 填例如 `1.0.4`（不带 v）；
   - `confirm_publish` 选 **`PUBLISH`**（默认 `DO_NOT_PUBLISH`，workflow 第一步即拒绝）；
   - ref 选当前要发布的 `master` 提交。

   维护者或获授权 agent 也可以在同一用户授权下调用 API / `gh workflow run release.yml --ref master -f version=1.0.4 -f confirm_publish=PUBLISH`。
   **只 push tag 不再触发本 workflow**；旧设计里的 tag 推送触发已移除。`confirm_publish` 只是防误触的机械闸门，不是用户授权本身——
   没有当前对话里的用户明确指令，不得填写 `PUBLISH`。
3. workflow 以当前 dispatch 提交为发布目标，构建通过后自动创建 `v1.0.4` tag、draft Release 和五个资产，再公开为 Latest。
4. 发布后核验 `latest.json`、PC zip / Android APK 的 SHA-256、Android `versionName/versionCode` 与签名，并汇报 Release 链接。

**不需要手工改 `Directory.Build.props` 的版本号**：CI 通过 `-p:Version=<version 输入>` 传给整个构建，把 exe / DLL 的版本号写进产物；
Android 的 `versionName` 同样取版本号，`versionCode` 自动算成 `major*1000000 + minor*1000 + patch`
（例如 v1.0.3 → `1000003`，只接受 minor / patch ≤ 999、major ≤ 2100）。版本递增后 Android 可直接覆盖安装升级。

发版规则：

- **一次用户明确授权只发布当前这一个版本**，且同时发布 PC + Android 两端；发布完成即停止，不要顺手创建下一个 tag / Release；
  另一个版本需要用户新的明确发布指令。
- 一个 tag 只发布一次；已发布的 tag / Release 不要删除或复用；改代码后递增版本号，再获得用户的新授权（workflow 会拒绝覆盖已发布 Release）。
- Actions 失败时，在运行记录里展开失败步骤。若失败发生在创建 Release 之前，修复后用同一版本重新手动 dispatch workflow（没有 push tag 这一步）；
  若 Release 仍是 draft，重新手动触发 workflow 会清理旧 draft 与对应 tag 再创建（已正式发布的 Release 不会被覆盖）。
- `.github/workflows/release.yml` 会先在 draft 上上传全部资产，再 `gh release edit --latest` 公开，
  避免用户刚好看到半套资产而下载失败。

## 用户侧怎么用：先选对安装包

| 平台 | 在 Releases 下载哪个 | 怎么安装 |
|------|----------------------|----------|
| **PC（Windows 10/11 x64）** | `StockLab-<版本>-pc-win-x64.zip` | 解压整个文件夹到可写目录 → 运行 `JaSeq 持仓统筹.exe`。首次安装后可在设置页应用内更新 |
| **Android 14+** | `StockLab-<版本>-android.apk` | 首次传到手机 → 允许浏览器 / 文件管理器「安装未知应用」→ 点 APK 安装。安装 v1.0.2+ 后：应用自动检查 / 设置里也可手动检查，点「下载并更新到 vX」保存并校验 APK，再按系统安装器提示确认安装；用同一 keystore 签名可直接覆盖升级 |

Android 安装包不需要解压，也不要下载 PC 的 zip（PC zip 里是可执行程序，不是安卓安装包）。
Android 用户也可以用发布页手动下载最新 `android.apk` 覆盖安装（和 PC 一样是同签名升级）；升级前可先 `设置 → 数据备份 → 导出配置`。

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

### Android 应用内更新（v1.0.2+ 内置，v1.0.3+ 自动代理回退）

当前 Android 设置页截图（LuminaUI，深色；已在 Android 14 模拟器验证）：

![Android 设置页 · 版本更新](images/lumina-android-settings.png)

1. **先安装一次带更新器的 APK。** 目前只有 `v1.0.2` 及之后的 Android 包内置应用内更新；`v1.0.1` 及更早的 APK 需要一个手动安装的过渡版本（从 Releases 下载 `StockLab-<版本>-android.apk`）。
2. 打开应用后会自动检查一次 GitHub Releases 的 `latest.json`（只检查，不下载）；也可以在 **设置 → 版本更新** 中点「检查更新」。发现新版本时卡片显示 **「下载并更新到 vX」**。
3. 点击后，应用读取 `assets["android"]`，把 APK 流式下载到 `cache/updates/`，显示下载进度，并校验文件大小与 SHA-256。校验不通过会删除文件，不会交给安装器。
4. 首次更新若还没有「安装未知应用」权限，应用会打开系统的本应用授权页（`MANAGE_UNKNOWN_APP_SOURCES`）。打开「允许来自此来源的应用」，返回后按钮变为 **「安装下载好的 vX」**，再点一次。
5. 系统包安装器随后打开：**必须由您在系统界面点安装 / 更新**。完成后按系统页面提示点「打开」，或稍后重新打开应用即为新版本，持仓和配置保留。普通 Android 应用没有静默覆盖自身或别的应用的权限，这不需要 root；更新器不会尝试绕过系统确认。
6. 如果直连 GitHub 超时 / 连接重置：Android 更新器会**自动依次回退**到公开免费下载代理 `https://ghproxy.net/`、`https://gh-proxy.com/`（把官方 GitHub URL 加在代理前缀后；仅 Android，官方源优先，Windows 不使用第三方代理）。下载器仍校验 `latest.json` 的 SHA-256，APK 最后由 Android 系统安装器校验签名必须与已安装版本一致——第三方代理也无法让不同签名的 APK 覆盖安装。若代理也不可达，可在手机系统开启代理 / VPN 后点「检查更新」重试，或点「打开发布页」手动下载 `android.apk`。

Android 上更新包由系统安装器校验 **包名 + 签名证书** 与已安装版本一致；如果提示签名冲突，请勿关闭系统校验，而是使用同一 keystore 签名的官方 APK。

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
- **Android 点了下载后没有出现安装器**：按提示到「安装未知应用」设置里给 StockLab 开启权限，返回设置页再点「安装下载好的 vX」；若系统安装器被后台清理打断，重新点按钮即可，已下载的 APK 仍保留在缓存中。
- **Android 自动检查失败但应用可正常用**：只影响版本更新提示。v1.0.3+ 直连失败会自动尝试 `ghproxy.net` / `gh-proxy.com`；若仍失败，可在系统开启 VPN / 代理后点「检查更新」，或手动安装新版 APK。v1.0.2 没有代理回退，网络屏蔽 GitHub 时需手动安装 v1.0.3+。
- **Android 下载 / 校验失败**：会删除未通过校验的 APK 并显示原因；重试即可，必要时从发布页手动下载。
- **检查更新正常但没有更新按钮**：确认 `latest.json` 的 `version` 大于程序当前版本；Release 必须标记为 Latest 且非 Pre-release / draft。
- 仅用于本地验证：环境变量 `STOCKLAB_UPDATE_MANIFEST_URL` 可覆盖 `latest.json` 地址（Debug Android 还可用 cache 下的测试 feed 文件，Release 不含这个调试入口）；正式流程不需要设置。PC 下载 `assets["win-x64"]`，Android 下载 `assets["android"]`。

## latest.json 格式（CI 生成）

```json
{
  "version": "1.0.3",
  "tag": "v1.0.3",
  "releaseUrl": "https://github.com/Zjl-shanxi/StockLab/releases/tag/v1.0.3",
  "publishedAt": "2026-12-28T08:04:24Z",
  "assets": {
    "win-x64": {
      "file": "StockLab-1.0.3-pc-win-x64.zip",
      "size": 74398599,
      "sha256": "3d06fe8152eff094b787b900a5f93e67be45554b7266fa3a653d758dc8ffdb88",
      "url": "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.3/StockLab-1.0.3-pc-win-x64.zip"
    },
    "android": {
      "file": "StockLab-1.0.3-android.apk",
      "size": 80961504,
      "sha256": "eb4ee47cb7a20c56ec2589439669c3ac437052141bd19879e5780eda88d00b7b",
      "url": "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.3/StockLab-1.0.3-android.apk",
      "minSdk": 34
    }
  }
}
```

PC 更新器要求 `version` 与 `tag` 一致、tag 形如 `v1.2.3`、`assets["win-x64"].file` 是不含路径的 `.zip`、
有合法 URL / 大小 / SHA-256；Android 更新器要求 `assets["android"].file` 是 `.apk` 并校验相同字段。PC 只选 `win-x64`，
Android 只选 `android`，其它架构在运行时显示「没有提供当前平台安装包」。
