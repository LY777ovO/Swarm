<p align="center"><img src="https://github.com/user-attachments/assets/5efa2b24-2e43-4e52-977f-33b55f678a0f" width="76" alt="MergeBees"></p>
<h1 align="center">MergeBees</h1>
<p align="center">Multiple Codex accounts and computers, one project.</p>
<p align="center"><a href="https://github.com/SwarmOvo/MergeBees/releases/latest">Download</a> · <a href="docs/media/swarm-launch-30s.mp4">Watch the early demo</a> · <a href="README.md">简体中文</a></p>

## Hit the limit and switch accounts again?

If you keep switching Codex accounts when you hit a limit, bring them into MergeBees. Give one account the API and the other the tests. They can work on the same project at the same time, each with its own quota. You can follow both from one window.

<p align="center"><img width="550" alt="Two Codex accounts work at once on one PC, each with its own quota" src="https://github.com/user-attachments/assets/636af0fb-22e9-4d66-8b39-f2b02a8b6bcc"></p>

Got a second PC? Open MergeBees on both, connect with a code, and work on the same project. Follow the work and review commits from the host.

<p align="center"><img width="550" alt="Two PCs connect with a code, work in parallel, and return commits to the host for review" src="https://github.com/user-attachments/assets/4734d6b6-3d3f-42d7-aa1c-d648cf596310"></p>

Start from a Codex chat and pick who helps out. Use Codex, Claude Code, Cursor, TRAE, Antigravity, an API like DeepSeek, or a local Ollama model. Change of plan? Just say so in the same chat.

## Dispatch from your Codex chat

In MergeBees, open **Tasks → Codex dispatch → Connect Codex**, then reopen your existing chat. Change the example to fit your task and send it.

```text
$swarm Use my two Codex accounts to add order filters. Have one update the API and the other write tests.
$swarm Use this PC and the paired PC. Have one update the API and the other write tests.
```

To pick specific workers, use the account or device names shown in MergeBees. Leave MergeBees running in the system tray and use the same chat to check progress or change the plan. The `$swarm` skill is the chat entry point. The background service connects accounts and dispatches work across devices. [Setup](docs/setup.md#从-codex-对话派工)

<details>
<summary>See a task run in the app</summary>

<p align="center"><img width="550" alt="MergeBees tracks parallel agents, a failed test, and a follow-up in the same task" src="https://github.com/user-attachments/assets/adbbdbc6-145e-4a29-bff9-89ab310b76a2"></p>

</details>

## Download

| Platform | Package |
| --- | --- |
| Windows x64 | [Download for Windows](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-Windows-x64.zip) |
| macOS · Apple Silicon and Intel | [Download for macOS](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-macOS-Universal.zip) · [Setup](docs/macos.md) |

On Windows, extract the full folder and open `MergeBees.exe`. MergeBees can set up missing Node.js, Git and Codex CLI on first connection. Sign in to Codex in the provider window. Upgrading from Swarm? Extract the archive into the existing folder to keep your settings.

**Team up with another PC.** Put both Windows PCs on the same LAN or private network. Choose **Invite device** on the host and **Join host** on the second PC. Once you enter the code, pick an account from each PC when you start a task. [Connection guide](docs/setup.md)

**Keep tests in sync with the API.** Declare the interface task as a dependency of the test task once. MergeBees waits for the new commit, then delivers its code and changed file list while preserving the test worker's checkpoint and session. [Handoff guide](docs/setup.md#接口更新后让测试接着做)

## Single-device benchmark

<p align="center"><img width="520" alt="One account ran in 26.21 seconds with 38,935 tokens. Two accounts took 15.79 seconds and 31,772 tokens." src="https://github.com/user-attachments/assets/dd174cc6-b199-4040-b5c1-c000fcca2069"></p>

The same task went from **26.21 s to 15.79 s (−39.7%)** and **38,935 to 31,772 tokens (−18.4%)**. One run per mode, with the same work orders and model. Both passed 10/10 checks. [Benchmark details](docs/release-notes.md#single-device-benchmark)

Third-party icons from [Lobe Icons](https://github.com/lobehub/lobe-icons). [Icon license](desktop/icons/LICENSE).
