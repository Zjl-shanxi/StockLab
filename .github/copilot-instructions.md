# StockLab Agent Instructions

The repository-level default agent configuration and foundational design lives in [AGENTS.md](../AGENTS.md). Read it completely before making changes, building, testing, committing, or releasing.

**Highest-priority publish gate:** Do not create or push version tags, run `.github/workflows/release.yml` (workflow_dispatch / gh workflow run / GitHub API), create or modify a GitHub Release/assets/`latest.json`, or upload PC/Android packages unless the user explicitly asks in the current conversation to publish an update to GitHub. Editing code, bug fixes, builds, tests, documentation/screenshots, commits, or pushing source to master are **not** publish authorization. The only release path is the manual `Release PC and Android` workflow with `version` and `confirm_publish=PUBLISH`; one explicit user request authorizes only that one version, both PC and Android are released together, and the agent must stop after it.

See [AGENTS.md](../AGENTS.md) for full rules, architecture, update-chain invariants, commands, and security constraints.

