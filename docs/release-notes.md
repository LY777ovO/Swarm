# Swarm 0.2.0 Preview

- **Two accounts on one PC.** Run both Codex accounts in parallel with independent quotas.
- **One code to connect a second PC.** Start from the same Git revision, run jobs on both machines, and review the returned commits on the host.
- **Bring your own workers.** Continue a Codex chat and pick among coding agents, model APIs, or a local model.

[Windows connection guide](setup.md) · [macOS setup](macos.md)

## Single-device benchmark

![Wall time fell from 26.21 to 15.79 seconds and total tokens from 38,935 to 31,772](media/usage-benchmark-en.png)

On the same Windows device and invoice validation and totals task, one Codex account working sequentially finished in **26.21 s** and used **38,935 tokens**. Two Codex accounts working in parallel finished in **15.79 s** and used **31,772 tokens**, a **39.7%** reduction in wall time and **18.4%** fewer tokens in this run. Both merged results passed **10/10** independent checks.

| Mode | Wall time | Account A tokens | Account B tokens | Total tokens |
| --- | ---: | ---: | ---: | ---: |
| One account | 26.21 s | 38,935 | — | 38,935 |
| Two accounts | 15.79 s | 19,502 | 12,270 | 31,772 |

Both modes used the same two work orders, gpt-5.6-luna at low reasoning, and the same acceptance suite. The single-worker mode used two fresh sessions serially. Timing runs from workspace creation through acceptance. Codex returned file contents for Swarm to validate and apply. The plan was scripted. Figures cover one successful run per mode and omit retries and model planning.

Both workers delivered after a desktop workspace switch. The coordinator rejected a new claim from the wrong workspace.

## 中文

![连接码配对与执行端选择](media/pairing.gif)

### 同设备消耗测试

![同任务单 Agent 和双 Agent 的耗时及 token 对照](media/usage-benchmark-zh.png)

在同一台 Windows 电脑上完成同一个发票校验与金额计算任务。单 Codex 账号串行耗时 **26.21 秒**，使用 **38,935 token**。双 Codex 账号并行耗时 **15.79 秒**，使用 **31,772 token**，并行时账号 A 用了 **19,502 token**，账号 B 用了 **12,270 token**。本次总耗时减少 **39.7%**，token 减少 **18.4%**，两组均通过 **10/10 项验收**。每种方式仅测一次，由脚本固定分工，重试和模型规划开销未计入。

切换桌面工作区后，两个进行中的任务均正常交付。协调器拒绝了错误工作区领取新任务。
