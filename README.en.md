<p align="center"><img src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/logo.png" width="70" alt="MergeBees"></p>
<h1 align="center">MergeBees</h1>
<p align="center">Run accounts side by side on one computer. Bring in more PCs when you need them.</p>
<p align="center"><a href="#download">Download</a> · <a href="#dispatch-from-codex">Dispatch from Codex</a> · <a href="README.md">简体中文</a></p>

## Stop switching Codex accounts

Use your accounts at the same time, each with its own quota. One can update the API while another writes tests.

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/two-accounts-en.gif" alt="Codex accounts A and B working in parallel on one PC"></p>

## Which account has quota left?

On Windows, open **Accounts** and hover over a Codex account to see how much quota remains and when each limit resets. In this example, Lab has 62% left for the 5-hour window and 77% for the 7-day window. When an account hits its limit, it stops taking new tasks.

<p align="center"><img width="720" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@c3f0c9e4788138a44171749b1a2ae11c22de4893/docs/media/quota-en.png" alt="Example accounts including Codex Studio and Lab, Claude Code, Cursor and DeepSeek API, with Lab’s remaining quota and reset times expanded"></p>

Codex supplies the quota data. Claude Code, Cursor, TRAE and Antigravity show connection status. APIs and local models show model details. MergeBees doesn’t display quotas or balances for these other services.

## Bring in other computers

One PC is enough. To use more, choose **Invite device** on the host and join with the code on your other Windows PCs. Pick the devices for this task. Their commits come back to the host for review.

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/two-pc-en.gif" alt="A host, laptop and desktop sharing one project"></p>

## Pick the right tool for each job

Lead from a local Codex chat. Have Claude Code update the API, Cursor build the UI and DeepSeek API write tests. You can also connect TRAE, Antigravity or a local model via Ollama. Model APIs can propose file changes. Assign test execution to a coding agent with command access.

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/team-tree-en.gif" alt="Codex assigns order filters to Claude Code, DeepSeek API and Cursor"></p>

On Windows, choose **Tasks → New task** and start a new chat or continue an existing one. Select workers and click the count beside each one to set its concurrency limit. MergeBees allocates agents as needed.

## Dispatch from Codex

Choose **Tasks → Dispatch from Codex → Connect Codex**. Reopen your conversation and start your message with `$swarm`.

```text
$swarm Use available accounts on this PC to add order filters and write tests.
$swarm Use this PC and connected computers. Run regression tests after the API changes land.
$swarm Have Claude Code update the API, DeepSeek API write tests and Cursor build the filter panel.
```

Use the names shown in MergeBees to select specific workers. Leave the app running in the tray to follow up in the same chat.

## Download

| Platform | Package |
| --- | --- |
| Windows x64 | [Download for Windows](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-Windows-x64.zip) |
| macOS · Apple Silicon and Intel | [Download for macOS](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-macOS-Universal.zip) · [Setup](docs/macos.md) |

On Windows, extract the full folder and open `MergeBees.exe`. MergeBees can set up missing Node.js, Git and Codex CLI on first connection. Sign in to Codex in the provider window. Upgrading from Swarm? Extract the archive into the existing folder to keep your settings.

**Keep tests in sync with the API.** Declare the interface task as a dependency of the test task once. MergeBees waits for the new commit, then delivers its code and changed file list while preserving the test worker's checkpoint and session. [Handoff guide](docs/setup.md#接口更新后让测试接着做)

## Single-device benchmark

<p align="center"><img width="520" alt="One account ran in 26.21 seconds with 38,935 tokens. Two accounts took 15.79 seconds and 31,772 tokens." src="https://github.com/user-attachments/assets/dd174cc6-b199-4040-b5c1-c000fcca2069"></p>

The same task went from **26.21 s to 15.79 s (−39.7%)** and **38,935 to 31,772 tokens (−18.4%)**. One run per mode, with the same work orders and model. Both passed 10/10 checks. Planning and retries were excluded. [Benchmark details](docs/release-notes.md#single-device-benchmark)

Third-party icons from [Lobe Icons](https://github.com/lobehub/lobe-icons). [Icon license](desktop/icons/LICENSE).
