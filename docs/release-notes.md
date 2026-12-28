# MergeBees 0.2.7

- 从新会话或历史对话发起协作，按成员设置并行 Agent 上限。
- 在 Codex 中用 `$swarm` 选择本机账号、多台电脑或指定模型。

## MergeBees 0.2.6

Swarm 现已更名为 MergeBees（开工蜂）。原来的账号、协作配置和 Codex 对话里的 `$swarm` 用法继续可用。

Swarm is now MergeBees. Your existing configuration and `$swarm` commands still work.

## Swarm 0.2.5

- 在 Codex 消息前加 `$swarm`，可以直接指定「两个 Codex 账号」「本机和另一台电脑」，也可以点名。派工弹窗带有可编辑、可复制的提示词。
- 调整标题栏操作按钮里的字形位置，加号、文字和窗口控件沿同一条中心线。

- 在「协作任务 → Codex 派工」连接一次，再回原来的对话用 `$swarm` 发任务、看进度和验收。
- 统一各页标题栏的按钮中心线和间距。窄窗时次要操作收成图标，账号卡片里的图标和文字保持对齐。

- 测试可以依赖接口任务。接口交付后，Swarm 自动带上对应 Git 提交和变更文件，下游保留自己的检查点和会话。已有协作任务也能补上依赖。

- 第一次配置时，Swarm 会检查 Node.js 和 Git，缺少就从安装弹窗补齐。首次用 Codex 加入时，也可以直接安装 CLI 并继续登录。
- 加入主机时，连接失败会说明是主机没响应、网络不通还是连接码过期。重试时连接码会留在当前窗口里。

- 主机生成一串连接码，5 分钟内最多可邀请 8 台电脑。每台加入后单独显示。
- Windows 剪贴板忙时，Swarm 会先重试。复制暂时失败，连接码仍留在弹窗里。

Tired of switching Codex accounts every time one hits its limit? Add them to Swarm and work on the same project in parallel, each with its own quota.

<p align="center"><img width="550" alt="Two Codex accounts work at once on the same PC" src="https://github.com/user-attachments/assets/636af0fb-22e9-4d66-8b39-f2b02a8b6bcc"></p>

手边还有另一台电脑？用连接码加进来，也能一起做这个项目。[连接指南](setup.md)

[Windows connection guide](setup.md) · [macOS setup](macos.md)

## Single-device benchmark

<p align="center"><img width="520" alt="Wall time fell from 26.21 to 15.79 seconds and total tokens from 38,935 to 31,772" src="https://github.com/user-attachments/assets/dd174cc6-b199-4040-b5c1-c000fcca2069"></p>

On the same Windows device and invoice validation and totals task, one Codex account working sequentially finished in **26.21 s** and used **38,935 tokens**. Two Codex accounts working in parallel finished in **15.79 s** and used **31,772 tokens**, a **39.7%** reduction in wall time and **18.4%** fewer tokens in this run. Both merged results passed **10/10** independent checks.

| Mode | Wall time | Account A tokens | Account B tokens | Total tokens |
| --- | ---: | ---: | ---: | ---: |
| One account | 26.21 s | 38,935 | — | 38,935 |
| Two accounts | 15.79 s | 19,502 | 12,270 | 31,772 |

Both modes used the same two work orders, gpt-5.6-luna at low reasoning, and the same acceptance suite. The single-worker mode used two fresh sessions serially. Timing runs from workspace creation through acceptance. Codex returned file contents for Swarm to validate and apply. The plan was scripted. Figures cover one successful run per mode and omit retries and model planning.

Both jobs finished after switching workspaces in the desktop app. New jobs still went to the account they were assigned to.

## 中文

有几个 Codex 账号，还得额度一用完就来回切？把它们加进 Swarm，两边可以一起做同一个项目，各用各的额度。

<p align="center"><img width="550" alt="同一台电脑上的两个 Codex 账号同时开工，各自显示剩余额度" src="https://github.com/user-attachments/assets/e2def5c9-688f-49ba-aea7-b9a1ecd50294"></p>

<p align="center"><img width="550" alt="连接码配对、并行改代码、交回主机验收" src="https://github.com/user-attachments/assets/b098c9fc-bb1c-42fe-b90d-8b2136b99f29"></p>

### 同设备消耗测试

<p align="center"><img width="520" alt="单账号 26.21 秒、38,935 token，双账号 15.79 秒、31,772 token" src="https://github.com/user-attachments/assets/8438ea68-3e3c-49b5-aefb-6b34946cb7fd"></p>

在同一台 Windows 电脑上完成同一个发票校验与金额计算任务。单 Codex 账号串行耗时 **26.21 秒**，使用 **38,935 token**。双 Codex 账号并行耗时 **15.79 秒**，使用 **31,772 token**，并行时账号 A 用了 **19,502 token**，账号 B 用了 **12,270 token**。本次总耗时减少 **39.7%**，token 减少 **18.4%**，两组均通过 **10/10 项验收**。每种方式仅测一次，由脚本固定分工，重试和模型规划开销未计入。

测试中途切了一次桌面工作区，手上的两个任务都跑完了。换过去的账号也没领到分给别人的新任务。
