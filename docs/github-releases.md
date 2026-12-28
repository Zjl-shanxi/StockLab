# GitHub Releases 免费发布与应用内更新

StockLab 的版本更新不需要服务器、不需要数据库，也不消耗 GitHub API 配额：
**公开仓库的 GitHub Releases 同时充当安装包托管、版本清单和应用内更新源**；
GitHub Actions 的 `windows-latest` 托管 runner 负责构建、打包、校验和发布。

> 当前代码固定仓库为 `Zjl-shanxi/StockLab`（见 `GitHubReleasesUpdater.DefaultOwner / DefaultRepository`）。
> 仓库已改名或改用其他账号时，需要同时改这两个常量。
> **仓库必须是 Public**：私有仓库的 Release 资产匿名请求会返回 404，既不能给用户下载，也不能被应用内的更新器读取。

## 整体流程

```text
维护者：推送版本 tag v1.0.1（或手动运行 Actions）
          │
          ▼
GitHub Actions（.github/workflows/release.yml）
  dotnet publish 自包含 win-x64绿色版（无需用户装 .NET）
  → StockLab-1.0.1-win-x64.zip
  → 同名 .sha256 文件
  → latest.json（版本、tag、zip 大小、SHA-256、下载地址）
  → 创建 draft Release，上传全部资产，再发布为 Latest Release
          │
          ▼
已安装的 StockLab：设置 →「版本更新」→「检查更新」
  读取 https://github.com/Zjl-shanxi/StockLab/releases/latest/download/latest.json
  ├─ 没有最新版本 → 提示已是最新
  └─ 有最新版本 →「下载并更新到 v1.0.1」
       下载 zip → 对比清单大小 → 校验 SHA-256 → 解压到程序同级 .stocklab-updates
       → 隐藏 PowerShell 等主程序退出 → 备份并替换程序文件 → 保留 Settings / Logs → 启动新版本
          │
          ▼
新版本启动 8 秒仍存活 → 删除旧版本备份；启动失败 → 自动回滚并重新打开旧版本
```

更新器只访问 `releases/latest/download/latest.json` 与 zip 的 Release 下载地址，不调用
`api.github.com`，因此不会碰到未登录 API 的每小时限额。`latest.json` 内同时带 SHA-256，
下载后的文件必须与它匹配才会解压、安装；下载完整性与版本源码都依赖 GitHub 发布的 Release。

## 首次启用（维护者只需做一次）

1. **确保仓库公开**：GitHub 仓库页 → Settings → General → Danger Zone → Change visibility →
   Make public。推送前先检查 `git status` 和待提交内容，不要把 `Settings/`、`keystore/`、签名密码、
   token 等本机数据提交进去；本仓库的 `.gitignore` 已忽略这些目录，发布流程也不会打包 `Settings/` 和 `Logs/`。
2. **把以下新增内容提交并推送到 `master`**：
   - `.github/workflows/release.yml`（本方案唯一的发布自动化配置）
   - `src/StockLab.Core/Updates/`（更新器、模型、内嵌替换脚本）
   - `src/StockLab.UI/SettingsView*`、`SettingsViewModel` 的更新卡片
   - `src/StockLab.Desktop/Program.cs` 的更新服务注册、`StockLab.Desktop.csproj` / `Directory.Build.props` 的版本来源
   - `tests/StockLab.Tests/UpdateTests.cs` 以及本文档、README 的说明
3. **打开 Actions**：仓库 Actions 已在仓库存在，新增 workflow 推到默认分支后即可在 Actions 页看到
   `Release Windows portable`。不要关闭仓库的 Actions；workflow 已声明 `permissions: contents: write`，
   使用自动生成的 `GITHUB_TOKEN` 发布 Release，不需要另外配置 secret。
4. **发布第一个带更新器的版本**。当前源码版本为 `1.0.0`，第一次可推 tag `v1.0.0`：

   ```powershell
   git status
   git add <确认要发布的文件，例如 .github/workflows/release.yml、src/StockLab.Core/Updates、相关 UI / 测试 / 文档改动>
   git commit -m "feat: GitHub Releases auto update"
   git push origin master
   git tag v1.0.0
   git push origin v1.0.0
   ```

   > 本机工作区里可能还有其它未提交改动；上面的 `git add` 只是示意，请只提交你确认的内容，
   > 不要为了发版把无关改动一并提交。当前已有安装目录里的旧程序没有更新器，需要先从 Releases
   > 下载一次 v1.0.0 完整 zip，之后才能使用设置页里的应用内更新。

Actions → `Release Windows portable` 运行结束后，Releases 页面应看到已发布的 Release 和三个资产：
`StockLab-1.0.0-win-x64.zip`、同名 `.sha256`、`latest.json`。把 zip 解压到用户可写的独立文件夹，
运行其中的 `JaSeq 持仓统筹.exe`。

## 以后如何发新版本

只有 tag 的第一个版本号段会触发发布，版本号必须是无前导零的 `MAJOR.MINOR.PATCH`：

```powershell
# 下一个版本：v1.0.1（改代码、提交、推送 master 后）
git tag v1.0.1
git push origin v1.0.1
```

也可以在 GitHub 页面手动发布：Actions → `Release Windows portable` → Run workflow → 输入 `1.0.1`
（不带 v）。workflow 会以当前所选分支的提交为发布目标，自动创建 tag `v1.0.1`。
**不需要手工改 `Directory.Build.props` 的版本号**：CI 会把 `-p:Version=<tag 去掉 v>` 传给整个构建，
把 exe / DLL 的版本号写进产物，应用内显示与更新比较都以它为准。

发版规则：

- 一个 tag 只发布一次；已发布的 tag / Release 不要删除或复用，改代码后递增版本号再发新 tag（workflow 会拒绝覆盖已发布 Release）。
- 先确认 `git push origin master` 成功，再推 tag；tag 要打在新代码的提交上。
- Actions 失败时，在运行记录里展开失败步骤。若失败发生在创建 Release 之前，重新推同一个 tag 前先删远端 tag、
  修复后重发；若 Release 仍是 draft，重新手动触发 workflow 会清理旧 draft 再创建（已正式发布的 Release 不会被覆盖）。
- `.github/workflows/release.yml` 会先在 draft 上上传全部资产，再 `gh release edit --latest` 公开，
  避免用户刚好看到半套资产而下载失败。

## 用户侧怎么用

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
6. 不想自动更新或遇到网络问题：点 `打开发布页`，从 Releases 手动下载 `StockLab-<版本>-win-x64.zip`，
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
- **检查更新正常但没有更新按钮**：确认 `latest.json` 的 `version` 大于程序当前版本；Release 必须标记为 Latest 且非 Pre-release / draft。
- 仅用于本地验证 / 镜像：环境变量 `STOCKLAB_UPDATE_MANIFEST_URL` 可覆盖 `latest.json` 地址（资产地址仍取清单里的 `assets["win-x64"].url`；本次需求的正式流程不需要设置它）。

## latest.json 格式（CI 生成）

```json
{
  "version": "1.0.1",
  "tag": "v1.0.1",
  "releaseUrl": "https://github.com/Zjl-shanxi/StockLab/releases/tag/v1.0.1",
  "publishedAt": "2026-12-28T10:00:00Z",
  "assets": {
    "win-x64": {
      "file": "StockLab-1.0.1-win-x64.zip",
      "size": 123456789,
      "sha256": "<64位小写十六进制>",
      "url": "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.1/StockLab-1.0.1-win-x64.zip"
    }
  }
}
```

应用要求 `version` 与 `tag` 一致、tag 形如 `v1.2.3`、asset 的 `file` 是不含路径的 `.zip`、
有合法 URL / 大小 / SHA-256。当前只有 `win-x64` 一个平台资产，其它平台 / 架构在运行时显示「没有提供当前平台安装包」。
