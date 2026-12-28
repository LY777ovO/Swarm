<p align="center"><img src="https://github.com/user-attachments/assets/5efa2b24-2e43-4e52-977f-33b55f678a0f" width="76" alt="Swarm"></p>
<h1 align="center">Swarm</h1>
<p align="center">Multiple Codex accounts, one window, one project.</p>
<p align="center"><a href="https://github.com/LY777ovO/Swarm/releases">Download</a> · <a href="docs/media/swarm-launch-30s.mp4">Watch the demo</a> · <a href="README.zh-CN.md">简体中文</a></p>

## Hit the limit and switch accounts again?

If you keep switching Codex accounts when you hit a limit, bring them into Swarm. Give one account the API and the other the tests. They can work on the same project at the same time, each with its own quota. You can follow both from one window.

![Swarm tracks parallel agents, a failed test, and a follow-up in the same task](https://github.com/user-attachments/assets/adbbdbc6-145e-4a29-bff9-89ab310b76a2)

Got a second PC? Open Swarm on both, connect with a code, and work on the same project. Follow the work and review commits from the host.

Start from a Codex chat and pick who helps out. Use Codex, Claude Code, Cursor, TRAE, Antigravity, an API like DeepSeek, or a local Ollama model. Change of plan? Just say so in the same chat.

## Download

| Platform | Package |
| --- | --- |
| Windows x64 | `Swarm-Windows-x64.zip` |
| macOS · Apple Silicon and Intel | `Swarm-macOS-Universal.zip` · [Setup](docs/macos.md) |

On Windows, extract the full folder and open `Swarm.exe`. You’ll need Node.js 24+, Git, .NET Framework 4.8, and a signed-in Codex CLI on the host. Start from a project with at least one Git commit.

**Team up with another PC.** Put both Windows PCs on the same LAN or private network. Choose **Invite device** on the host and **Join host** on the second PC. Once you enter the code, pick an account from each PC when you start a task. [Connection guide](docs/setup.md)

## Single-device benchmark

![Wall time and token usage for one Codex account in sequence versus two accounts in parallel](https://github.com/user-attachments/assets/f5d2fe37-e140-43da-8681-8a0618d88e6a)

The same task went from **26.21 s to 15.79 s (−39.7%)** and **38,935 to 31,772 tokens (−18.4%)**. One run per mode, with the same work orders and model. Both passed 10/10 checks. [Benchmark details](docs/release-notes.md#single-device-benchmark)

Third-party icons from [Lobe Icons](https://github.com/lobehub/lobe-icons). [Icon license](desktop/icons/LICENSE).
