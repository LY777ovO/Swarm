<p align="center"><img src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/logo.png" width="70" alt="MergeBees"></p>
<h1 align="center">MergeBees（开工蜂）</h1>
<p align="center">多个账号，不用来回切。一台电脑就能开工，多台电脑也能一起做。</p>
<p align="center"><a href="#下载">下载</a> · <a href="#在-codex-里直接派工">用法</a> · <a href="docs/setup.md">连接指南</a> · <a href="README.en.md">English</a></p>

## Codex 有好几个账号，还得排队用？

把账号加进 MergeBees，就能在同一台电脑上同时工作。一个改接口，一个写测试，各用各的额度。

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/two-accounts-zh.gif" alt="同一台电脑上，Codex 账号 A 和账号 B 并行处理接口和分页测试"></p>

## 哪个账号还有额度？

在 Windows 的「账号」页，把鼠标移到 Codex 账号上，就能看到各时段还剩多少额度、什么时候重置。比如图中的 Lab，5 小时额度还剩 62%，7 天额度还剩 77%。额度用完后，这个账号会暂停接新任务。

<p align="center"><img width="720" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@c3f0c9e4788138a44171749b1a2ae11c22de4893/docs/media/quota-zh.png" alt="账号页示例：Codex 的 Studio 和 Lab 账号与 Claude Code、Cursor、DeepSeek API 同屏，展开 Lab 查看额度和重置时间"></p>

图中使用示例账号。额度数据由 Codex 提供。Claude Code、Cursor、TRAE 和 Antigravity 显示连接状态，API 和本地模型显示模型信息，暂不显示这些服务的额度或余额。

## 还有闲着的电脑？

在主机上点「邀请电脑」，其他 Windows 电脑用连接码加入。选好这次参与的设备，改动就会交回主机，方便你一起检查。只用本机可以跳过配对。

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/two-pc-zh.gif" alt="主机改接口，笔记本做筛选面板，台式机跑回归测试"></p>

## 让不同的模型各做一件擅长的事

用本机 Codex 会话带队，把接口交给 Claude Code、界面交给 Cursor、测试代码交给 DeepSeek API。也可以选 TRAE、Antigravity 或 Ollama 本地模型。模型 API 负责生成文件改动，运行测试交给能执行命令的编程助手。

<p align="center"><img width="540" src="https://cdn.jsdelivr.net/gh/SwarmOvo/MergeBees@v0.2.7/docs/media/team-tree-zh.gif" alt="Codex 将订单筛选拆给 Claude Code、DeepSeek API 和 Cursor"></p>

在 Windows 版打开「协作任务 → 新建任务」，选「新建会话」或接着之前的对话做。勾选成员后，点右侧的数量就能设置各自的并行上限。具体开几个 Agent，按任务量决定。

## 在 Codex 里直接派工

在 MergeBees 里点「协作任务 → Codex 派工 → 连接 Codex」，重新打开原来的对话。发消息时在开头加 `$swarm`，比如这样写。

```text
$swarm 用本机的可用账号给订单列表加筛选，一个改接口，一个补测试。
$swarm 让本机和已连接的电脑一起做，改完接口再跑回归测试。
$swarm 用 Claude Code 改接口，DeepSeek API 写测试，Cursor 改筛选面板。
```

想指定成员或数量？用应用里的名字写一句「开发组最多并行 2 个 Agent，测试笔记本只跑 1 个」。让 MergeBees 在托盘运行，补需求、看进度都在原对话继续。[查看连接步骤](docs/setup.md#从-codex-对话派工)

## 下载

| 平台 | 安装包 |
| --- | --- |
| Windows x64 | [下载 Windows 版](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-Windows-x64.zip) |
| macOS · Apple Silicon 和 Intel | [下载 macOS 版](https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-macOS-Universal.zip) · [安装指南](docs/macos.md) |

Windows 解压整个目录后打开 `MergeBees.exe`。首次连接时，缺少 Node.js、Git 或 Codex CLI 可以在 MergeBees 里安装。Codex 登录仍在官方窗口完成。由 Swarm 升级时，解压到原目录，再打开新程序即可继续使用原来的配置。

**接口改了，测试自动跟上。** 母蜂只需把测试任务设为依赖接口任务。接口有新提交时，MergeBees 把那版代码和变更文件交给测试工蜂，保留它上次写的测试和会话。[交接说明](docs/setup.md#接口更新后让测试接着做)

## 用时更短，Token 更少

<p align="center"><img width="520" alt="单账号 26.21 秒、38,935 token，双账号 15.79 秒、31,772 token" src="https://github.com/user-attachments/assets/8438ea68-3e3c-49b5-aefb-6b34946cb7fd"></p>

双账号并行后，耗时从 **26.21 秒降至 15.79 秒（−39.7%）**，token 从 **38,935 降至 31,772（−18.4%）**。同一台电脑、同一模型、同一项任务，每组各跑一次，均通过 10/10 项验收。分工固定，未计入规划和重试。[测试细节](docs/release-notes.md#同设备消耗测试)

第三方图标来自 [Lobe Icons](https://github.com/lobehub/lobe-icons)。[图标许可](desktop/icons/LICENSE)。
