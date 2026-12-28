<p align="center"><img src="docs/media/logo.png" width="76" alt="Swarm"></p>
<h1 align="center">Swarm</h1>
<p align="center">让多个编程 Agent 在同一台电脑或两台电脑上，一起完成一个任务。</p>
<p align="center"><a href="https://github.com/LY777ovO/Swarm/releases">下载安装</a> · <a href="docs/media/swarm-launch-30s.mp4">30 秒演示</a> · <a href="README.md">English</a></p>

![Swarm 并行派发任务、跟进测试结果并处理需求变更](docs/media/dispatch.gif)

## Swarm 能做什么？

- **同一台电脑，两个 Codex 账号同时干活。** 一个改接口，一个改页面。各用各的额度，在同一个窗口就能看进度和剩余额度。
- **两台电脑，在同一个项目里协作。** 用连接码加入后，两台电脑上的 Agent 可以并行工作，进度和提交都能在主机上查看。
- **按任务挑执行端。** 从一条 Codex 对话发起协作，由它拆分任务。工蜂可以是 Codex、Claude Code、Cursor、TRAE、Antigravity、DeepSeek 等模型 API，也可以是通过兼容接口接入的 Ollama 本地模型。中途改需求，继续在原对话里说即可。

## 下载

| 平台 | 安装包 |
| --- | --- |
| Windows x64 | `Swarm-Windows-x64.zip` |
| macOS · Apple Silicon 和 Intel | `Swarm-macOS-Universal.zip` · [安装指南](docs/macos.md) |

Windows 解压整个目录后打开 `Swarm.exe`。需要 Node.js 24+、Git 和 .NET Framework 4.8，主机还需登录 Codex CLI。选择至少有一次 Git 提交的项目即可开始。

**双机协作。** 在两台 Windows 电脑上下载 Swarm，并接入同一个局域网或私网。主机点「设备与账号 → 邀请电脑」，另一台点「加入主机」并输入连接码。连接后，就可以把同一个项目里的工作交给两台电脑上的 Agent 并行完成。[连接指南](docs/setup.md)

## 同设备消耗测试

![同一任务下单 Codex 串行和双账号并行的耗时及 token 对照](docs/media/usage-benchmark-zh.png)

双账号并行后，耗时从 **26.21 秒降至 15.79 秒（−39.7%）**，token 从 **38,935 降至 31,772（−18.4%）**。同任务、同模型，每组各跑一次，均通过 10/10 项验收。[测试细节](docs/release-notes.md#同设备消耗测试)

第三方图标来自 [Lobe Icons](https://github.com/lobehub/lobe-icons)。[图标许可](desktop/icons/LICENSE)。
