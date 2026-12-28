<p align="center"><img src="https://github.com/user-attachments/assets/5efa2b24-2e43-4e52-977f-33b55f678a0f" width="76" alt="MergeBees"></p>
<h1 align="center">MergeBees（开工蜂）</h1>
<p align="center">Codex 多账号并行，多台电脑一起做项目。</p>
<p align="center"><a href="https://github.com/SwarmOvo/MergeBees/releases/latest">下载安装</a> · <a href="docs/media/swarm-launch-30s.mp4">30 秒早期演示</a> · <a href="README.en.md">English</a></p>

## 额度一用完，又得切账号？

手上有好几个 Codex 账号，还得一个用完再切下一个？把它们都加到 MergeBees，同一台电脑上就能一起做一个项目。一个改接口，一个补测试，各用各的额度，进度也在同一个窗口里看。

<p align="center"><img width="550" alt="同一台电脑上的两个 Codex 账号同时开工，各自显示剩余额度" src="https://github.com/user-attachments/assets/e2def5c9-688f-49ba-aea7-b9a1ecd50294"></p>

手边还有一台电脑？两台都打开 MergeBees，用连接码连上，就可以一起做同一个项目。各自改代码，回主机看结果。

<p align="center"><img width="550" alt="双机协作示意：用连接码配对，两台电脑并行改代码，提交回主机验收" src="https://github.com/user-attachments/assets/b098c9fc-bb1c-42fe-b90d-8b2136b99f29"></p>

从一条 Codex 对话开始，挑几个适合的帮手。Codex、Claude Code、Cursor、TRAE、Antigravity、DeepSeek API 和 Ollama 本地模型都可以加入。做到一半想改主意？回原来的对话说一声。

## 在 Codex 里直接派工

在 MergeBees 里点「协作任务 → Codex 派工 → 连接 Codex」，然后重新打开原对话。把下面的任务换成你自己的，发出去就行。

```text
$swarm 使用我的两个 Codex 账号去完成以下任务：给订单列表加筛选，一个改接口，一个补测试。
$swarm 用本机和另一台已配对的电脑，一个改接口，一个补测试。
```

想点名就写 MergeBees 里显示的账号或电脑名称。平时让 MergeBees 在托盘运行即可，补需求和查进度都在原对话里说。`$swarm` 是聊天里的入口，账号连接和跨机器派工由 MergeBees 后台处理。[连接指南](docs/setup.md#从-codex-对话派工)

<details>
<summary>看看实际协作界面</summary>

<p align="center"><img width="550" alt="MergeBees 并行派发任务、跟进测试结果并处理需求变更" src="https://github.com/user-attachments/assets/69555386-1fa5-4b7f-93c1-f5a2191f2fc8"></p>

</details>

## 下载开工

| 平台 | 安装包 |
| --- | --- |
| Windows x64 | [下载 Windows 版](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-Windows-x64.zip) |
| macOS · Apple Silicon 和 Intel | [下载 macOS 版](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-macOS-Universal.zip) · [安装指南](docs/macos.md) |

Windows 解压整个目录后打开 `MergeBees.exe`。首次连接时，缺少 Node.js、Git 或 Codex CLI 可以在 MergeBees 里安装。Codex 登录仍在官方窗口完成。由 Swarm 升级时，解压到原目录，再打开新程序即可继续使用原来的配置。

**两台电脑一起做。** 两台 Windows 电脑连到同一个局域网或私网。主机点「邀请电脑」，另一台点「加入主机」并填连接码。发任务时勾上两台电脑的账号就行。[连接指南](docs/setup.md)

**接口改了，测试自动跟上。** 母蜂只需把测试任务设为依赖接口任务。接口有新提交时，MergeBees 把那版代码和变更文件交给测试工蜂，保留它上次写的测试和会话。[交接说明](docs/setup.md#接口更新后让测试接着做)

## 同一个活儿，能快多少？

<p align="center"><img width="520" alt="单账号 26.21 秒、38,935 token，双账号 15.79 秒、31,772 token" src="https://github.com/user-attachments/assets/8438ea68-3e3c-49b5-aefb-6b34946cb7fd"></p>

双账号并行后，耗时从 **26.21 秒降至 15.79 秒（−39.7%）**，token 从 **38,935 降至 31,772（−18.4%）**。同任务、同模型，每组各跑一次，均通过 10/10 项验收。[测试细节](docs/release-notes.md#同设备消耗测试)

第三方图标来自 [Lobe Icons](https://github.com/lobehub/lobe-icons)。[图标许可](desktop/icons/LICENSE)。
