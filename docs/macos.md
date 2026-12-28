# Swarm for macOS · Universal preview

Apple Silicon + Intel · macOS 12+ launcher · Node.js 24+ · Git · Codex CLI

The universal archive includes an AppKit launcher for both Apple Silicon and Intel. The app is unsigned. macOS may prompt you to approve it before opening.

1. Install Git, Node.js 24+ and Codex CLI with `app-server` and `queue`. The launcher checks Homebrew, `/usr/local/bin`, `~/.local/bin` and `~/.npm-global/bin`.
2. Run `codex login` and start a conversation in a committed Git project. For an additional workspace, use the commands below.
3. Extract the archive and open Swarm.app. Choose a workspace, select a chat, enter a goal and pick the workers. Swarm dispatches jobs automatically, up to four per selected account. Use Refresh to check progress. Quit only after tasks finish.

```sh
mkdir -p "$HOME/Library/Application Support/Swarm/profiles/studio"
CODEX_HOME="$HOME/Library/Application Support/Swarm/profiles/studio" codex login
```

## 中文说明

下载通用包并解压即可获得 Swarm.app，支持 Apple Silicon 和 Intel。请先安装 Node.js 24+、Git 和支持 `app-server`、`queue` 的 Codex CLI。应用未签名，首次打开时系统可能拦截。

在终端用 `codex login` 登录主工作区。用上面的命令添加第二个，目录名 studio 可换成小写字母、数字或连字符。已有对话的项目需有 Git 提交。打开应用后点工作区、选对话、写目标、勾选执行端。Swarm 自动派发，每账号最多同时执行 4 个任务。刷新查看进度，等任务结束后再退出。Mac 暂未移植 Windows 的 Skills 管理、设备配对向导和图形化密钥编辑器。

## Extra profiles · 更多账号

Optional file at `~/Library/Application Support/Swarm/clients.json`. Use trusted absolute CLI paths and distinct signed-in profiles. API keys come from launcher environment variables. Restart after edits. Keep the file private. 只填写可信的 CLI 路径。API 密钥从启动环境读取，配置文件只写变量名。修改后重启。可在已配置环境变量的终端直接启动 `Swarm.app/Contents/MacOS/Swarm`。

```json
[
  {"id":"design","kind":"claude","label":"Design","executable":"/opt/homebrew/bin/claude","configDir":"/Users/example/.claude-design"},
  {"id":"fast","kind":"deepseek","label":"Fast","keyEnv":"SWARM_KEY_FAST","model":"your-model-id"},
  {"id":"local","kind":"compatible","label":"Ollama","base":"http://127.0.0.1:11434/v1","model":"your-installed-model"}
]
```

Only select model services if sharing the relevant project files is allowed. 启用 API 前请确认项目允许发送相关代码。
