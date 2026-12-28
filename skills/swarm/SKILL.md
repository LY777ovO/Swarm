---
name: swarm
description: Start and manage parallel development in the local Swarm app from a Codex conversation. Use when the user explicitly asks to dispatch work to Swarm, inspect its progress, revise a Swarm task, or merge its deliveries.
---
<!-- Managed by Swarm -->

Keep this conversation as the lead. Call `swarm_status` to check the local hub and discover existing workspaces and workers.

- To start a job, read the current thread UUID from `CODEX_THREAD_ID` and resolve the intended repository with `git rev-parse --show-toplevel`. Do not guess a conversation ID or pick another repo. Generate a request UUID and reuse it on retries of this same dispatch.
- Call `swarm_start` with that thread, the absolute repo path, the user’s objective and small, separately scoped tasks. Use `dependsOn` for tasks that need a producer’s Git commit. Omit `pool` for the local Codex default. Include remote devices, API workers or extra accounts only when selected by the user.
- Report the returned workspace ID and which tasks are queued. Use `swarm_status` to distinguish queued, running, completed and blocked work. For later changes use the current workspace and `swarm_revise` for directly affected tasks. Use `swarm_integrate` when the user asks for merge or acceptance.

If the Swarm tools are missing, the desktop app can register them under **协作任务 → Codex 派工**. The local Swarm host should be running, including when minimized to the tray.
