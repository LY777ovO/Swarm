# MergeBees on a Mac

Apple Silicon and Intel

Unzip the download to get `MergeBees.app`. macOS may ask you to approve the unsigned app the first time you open it.

1. Install Git, Node.js 24+ and a Codex CLI with `app-server` and `queue`.
2. Run `codex login` and pick a project with at least one Git commit.
3. Open MergeBees, choose a chat, and tell it what to do. Pick who should help, then click **Start task**. Use **Refresh** to check in and let the jobs finish before quitting.

Want to bring a second Codex account? Give it its own sign-in folder.

```sh
mkdir -p "$HOME/Library/Application Support/Swarm/profiles/studio"
CODEX_HOME="$HOME/Library/Application Support/Swarm/profiles/studio" codex login
```

## 在 Mac 上开工

下载通用包，解压后打开 `MergeBees.app`。Apple Silicon 和 Intel 都用这个包。应用未签名，第一次打开时 macOS 可能需要你手动确认。

先装好 Node.js 24+、Git 和支持 `app-server`、`queue` 的 Codex CLI，在终端用 `codex login` 登录。进 MergeBees 选个对话，说说这次要做什么，再勾上帮手。想带第二个 Codex 账号一起做？用上面的命令，给它单独建个目录。

看进度时点「刷新」，等手上的活儿跑完再退出。双机连接入口在 Windows 版。

## Bring another tool · 再加个帮手

To add a CLI, a model API or Ollama, create `~/Library/Application Support/Swarm/clients.json`. Use full paths for CLIs and put API keys in environment variables. Restart MergeBees after saving.

想加 Claude、模型 API 或 Ollama？在上面的路径建一个配置文件，照着下面的例子填。CLI 写完整路径，API 写环境变量的名字。保存后重启 MergeBees。

```json
[
  {"id":"design","kind":"claude","label":"Design","executable":"/opt/homebrew/bin/claude","configDir":"/Users/example/.claude-design"},
  {"id":"fast","kind":"deepseek","label":"Fast","keyEnv":"SWARM_KEY_FAST","model":"your-model-id"},
  {"id":"local","kind":"compatible","label":"Ollama","base":"http://127.0.0.1:11434/v1","model":"your-installed-model"}
]
```

Only select model services if sharing the relevant project files is allowed. 启用 API 前请确认项目允许发送相关代码。
