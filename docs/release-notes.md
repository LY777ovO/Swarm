# Swarm 0.2.0 Preview

Tired of switching Codex accounts every time one hits its limit? Add them to Swarm and work on the same project in parallel, each with its own quota. Got a second PC? Connect with a code and put it to work on the project too.

有几个 Codex 账号，还得额度一用完就来回切？加到 Swarm，一个改接口，一个补测试，各用各的额度。手边还有另一台电脑？用连接码加进来，也能一起做这个项目。

[Windows connection guide](setup.md) · [macOS setup](macos.md)

## Single-device benchmark

![Wall time fell from 26.21 to 15.79 seconds and total tokens from 38,935 to 31,772](https://github.com/user-attachments/assets/f5d2fe37-e140-43da-8681-8a0618d88e6a)

On the same Windows device and invoice validation and totals task, one Codex account working sequentially finished in **26.21 s** and used **38,935 tokens**. Two Codex accounts working in parallel finished in **15.79 s** and used **31,772 tokens**, a **39.7%** reduction in wall time and **18.4%** fewer tokens in this run. Both merged results passed **10/10** independent checks.

| Mode | Wall time | Account A tokens | Account B tokens | Total tokens |
| --- | ---: | ---: | ---: | ---: |
| One account | 26.21 s | 38,935 | — | 38,935 |
| Two accounts | 15.79 s | 19,502 | 12,270 | 31,772 |

Both modes used the same two work orders, gpt-5.6-luna at low reasoning, and the same acceptance suite. The single-worker mode used two fresh sessions serially. Timing runs from workspace creation through acceptance. Codex returned file contents for Swarm to validate and apply. The plan was scripted. Figures cover one successful run per mode and omit retries and model planning.

Both jobs finished after switching workspaces in the desktop app. New jobs still went to the account they were assigned to.

## 中文

![连接码配对与执行端选择](https://github.com/user-attachments/assets/031089da-eb57-4237-ae48-37c6af3ce086)

### 同设备消耗测试

![同任务单 Agent 和双 Agent 的耗时及 token 对照](https://github.com/user-attachments/assets/cec26ede-cd7a-4201-a098-7db9b26f0468)

在同一台 Windows 电脑上完成同一个发票校验与金额计算任务。单 Codex 账号串行耗时 **26.21 秒**，使用 **38,935 token**。双 Codex 账号并行耗时 **15.79 秒**，使用 **31,772 token**，并行时账号 A 用了 **19,502 token**，账号 B 用了 **12,270 token**。本次总耗时减少 **39.7%**，token 减少 **18.4%**，两组均通过 **10/10 项验收**。每种方式仅测一次，由脚本固定分工，重试和模型规划开销未计入。

测试中途切了一次桌面工作区，手上的两个任务都跑完了。换过去的账号也没领到分给别人的新任务。
