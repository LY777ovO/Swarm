# 测试记录与边界

## 派发延迟

工蜂先发出领取请求，协调器最多保留 9 秒。新任务进入队列后唤醒相应执行端，空闲请求超时再续。主机通过回环 HTTP 工作，跨机通过 HTTPS 和独立配对密钥传输。主机发出选定提交的 Git 快照，执行端回传相对起始提交的增量 Git bundle。单包上限约 12 MiB。

Windows · Node.js v24.17.0。每种传输先预热 3 次，再连续测 20 次。从提交一条子任务计划开始，到已有等待请求收到任务为止。分位数使用最近秩。

| 单机回环 | P50 | P95 | 最大值 |
| --- | ---: | ---: | ---: |
| HTTP | 19.09 ms | 20.15 ms | 20.75 ms |
| HTTPS，验证本地测试证书 | 18.80 ms | 19.62 ms | 20.10 ms |

同机数字只描述队列唤醒，未测跨机网络、完整仓库传输、模型生成和屏幕刷新。两组的微小差异不足以判断哪一种更快。桌面端另外定时更新状态。

## 可以复现的检查

- `npm.cmd test` 运行账号识别、配对、隔离、修订、合并、HTTP 样例验收与模拟 API 测试。测试使用临时目录和测试身份，无需真实 API Key。
- `test/providers.test.mjs` 让本地模拟 Chat Completions 接口和文件工蜂同时领取任务，实际写入两个不同文件，提交、回传、合并，并检查合并后的内容。另测越界写入、未选择 API 的派发拒绝和用量字段。
- `test/pairing.test.mjs` 验证 HTTPS 连接码、一次性兑换、远端客户端类型、登录身份及远端 API 工蜂的实际 Git 交付。模型服务使用本地测试响应。
- `node test/latency.mjs` 测 HTTP。测 HTTPS 时先设置 `NODE_EXTRA_CA_CERTS` 指向受信的测试证书，再运行 `node test/latency.mjs <测试证书> <测试私钥>`。测试证书应覆盖 127.0.0.1。
- OCR 样例有专门的 HTTP 验收用例。普通 Git 项目合并后运行 `git diff --check` 并标记待验收，仍需运行项目本身的测试。

配对和交付测试在一台 Windows 电脑上用独立进程运行。两台实体电脑联测及真实第三方 CLI 和付费 API 的跨机运行尚未验证。真实 Codex 同设备对照的口径和结果在[发布说明](release-notes.md)。

## 重新录制界面演示

```powershell
New-Item -ItemType Directory -Force .swarm
.\desktop\Build.cmd Swarm-grid.exe preview
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-showcase-dark.gif showcase-dark' -WindowStyle Hidden -Wait
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-dispatch.gif dispatch' -WindowStyle Hidden -Wait
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-showcase-en-dark.gif showcase-en-dark' -WindowStyle Hidden -Wait
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-dispatch-en.gif dispatch-en' -WindowStyle Hidden -Wait
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-pairing.gif pairing-dark' -WindowStyle Hidden -Wait
Start-Process -FilePath .\Swarm-grid.exe -ArgumentList '--snapshot .swarm/launch-pairing-en.gif pairing-en-dark' -WindowStyle Hidden -Wait
node test/demo-media.mjs
```

预览构建使用虚构的账户、任务和连接码。各演示入口均在连接协调器前启动。导出脚本合并完全相同的连续帧并保留停留时间。正式版不编译这些演示场景。

## 本地打包

在 Windows 上准备 PowerShell 7、Python 3 和 Zig 0.14.1，确保 zig 在 PATH 内，运行 `pwsh -File Pack.ps1`。打包仅从发布清单复制文件，输出三份 ZIP 和校验值。

- 身份回归测试模拟同一邮箱的两个工作区、无权切换、返回身份不一致和切换后领错任务。没有对真实用户执行切换。
- macOS 测试检查两种架构、可执行权限和本地服务的鉴权与资源。仍需在 Mac 上验证系统窗口、真实 CLI 和项目交付。
