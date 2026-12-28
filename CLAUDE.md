# StockLab — Agent 会话入口

本仓库的完整基础设计、会话默认配置与发布门禁在根目录 [AGENTS.md](AGENTS.md)。开始任何工作前必须先完整读取 AGENTS.md；本文件只是入口，不替代它。

**最高优先级 · 发布门禁：** 除非用户在当前对话中明确、单独地要求“发布更新到 GitHub”，否则禁止创建或推送版本 tag、运行 `.github/workflows/release.yml`（含 workflow_dispatch / gh workflow run / GitHub API）、创建或修改 GitHub Release / 资产 / `latest.json`。普通改代码、修 bug、构建、测试、更新文档截图、提交或推送源码到 master 都不构成发布授权。发布只能用 `.github/workflows/release.yml` 的 Run workflow（`confirm_publish=PUBLISH`）；一次授权只发当前这一个版本，PC 与 Android 两端同时发布，完成即停止。

详细规则、环境命令、架构与安全不变量见 [AGENTS.md](AGENTS.md)。

