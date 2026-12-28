---
name: swarm
description: Start and manage parallel development in the local MergeBees app from a Codex conversation. Use when the user explicitly asks to dispatch work to MergeBees, inspect its progress, revise a MergeBees task, or merge its deliveries.
---
<!-- Managed by Swarm -->

Keep this conversation as the lead. Call `swarm_status` to locate existing workspaces. Call `swarm_workers` to resolve displayed account or computer names to worker IDs and check availability.

- To start a job, read the current thread UUID from `CODEX_THREAD_ID` and resolve the intended repository with `git rev-parse --show-toplevel`. Do not guess a conversation ID or pick another repo. Generate a request UUID and reuse it on retries of this same dispatch.
- Call `swarm_start` with that thread, the absolute repo path, the user’s objective and separately scoped tasks. Use `dependsOn` where a task needs another task’s Git commit.
- For all available local CLI accounts use `team: "local-accounts"`. For the host and all paired online computers use `team: "connected-computers"`. These choices exclude model APIs. For named providers, models or custom concurrency, resolve IDs via `swarm_workers` and set `pool` to the requested per-worker limits (1–8 simultaneous agents). Never silently substitute an unavailable provider.
- For “用我的两个 Codex 账号”, use `team: "two-local-codex"`. For “使用本机和另一台电脑”, use `team: "two-computers"`. Leave individual `worker` fields unset so MergeBees can assign the scoped tasks across the chosen team. For named accounts or PCs, use `pool` with the IDs from `swarm_workers`. Ask which to use when names are ambiguous or the requested team is unavailable. Omit both fields for the default local Codex. Use remote devices and API workers only with the user’s selection.
- Report the returned workspace ID and which tasks are queued. Use `swarm_status` to distinguish queued, running, completed and blocked work. For later changes use the current workspace and `swarm_revise` for directly affected tasks. Use `swarm_integrate` when the user asks for merge or acceptance.

If the MergeBees tools are missing, the desktop app can register them under **协作任务 → Codex 派工**. The local MergeBees host should be running, including when minimized to the tray.
