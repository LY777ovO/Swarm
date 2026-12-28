<p align="center"><img src="docs/media/logo.png" width="76" alt="Swarm"></p>
<h1 align="center">Swarm</h1>
<p align="center">Run your coding agents together, on one PC or across two.</p>
<p align="center"><a href="https://github.com/LY777ovO/Swarm/releases">Download</a> · <a href="docs/media/swarm-launch-30s.mp4">Watch the demo</a> · <a href="README.zh-CN.md">简体中文</a></p>

![Swarm tracks parallel agents, a failed test, and a follow-up in the same task](docs/media/dispatch-en.gif)

## Why Swarm?

- **Run two Codex accounts side by side.** Give one account the API and the other the UI. Each uses its own quota. Check both from one window.
- **Put a second PC to work.** Pair it with a one-time code. Both PCs start from the same Git revision, work in separate checkouts, and return commits to the host for review.
- **Choose your crew.** Start from a Codex chat and let it split the work across Codex, Claude Code, Cursor, TRAE, Antigravity, a model API such as DeepSeek, or a local Ollama model. Follow progress and revise the task in the same chat.

## Download

| Platform | Package |
| --- | --- |
| Windows x64 | `Swarm-Windows-x64.zip` |
| macOS · Apple Silicon and Intel | `Swarm-macOS-Universal.zip` · [Setup](docs/macos.md) |

On Windows, extract the full folder and open `Swarm.exe`. You’ll need Node.js 24+, Git, .NET Framework 4.8, and a signed-in Codex CLI on the host. Start from a project with at least one Git commit.

**Try two Windows PCs.** Connect both machines to the same LAN or private network and run the same Swarm release. On the host, choose **Devices & accounts → Invite device**. On the second PC, choose **Join host**, paste the code, and select a worker. Start a task on the host and include the new worker. [Connection guide](docs/setup.md)

## Single-device benchmark

![Wall time and token usage for one Codex account in sequence versus two accounts in parallel](docs/media/usage-benchmark-en.png)

The same task went from **26.21 s to 15.79 s (−39.7%)** and **38,935 to 31,772 tokens (−18.4%)**. One run per mode, with the same work orders and model. Both passed 10/10 checks. [Benchmark details](docs/release-notes.md#single-device-benchmark)

Third-party icons from [Lobe Icons](https://github.com/lobehub/lobe-icons). [Icon license](desktop/icons/LICENSE).
