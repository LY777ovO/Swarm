import { cpSync, mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { git, root } from '../lib/util.mjs';

export const initial = 'OCR 批处理进度页。提交多页转录样例，逐页显示状态，刷新后恢复。';
export const taskPlan = [
  { id: 'backend', title: '实现逐页转录 API', scope: ['server.mjs'], brief: `在 server.mjs 实现 HTTP API。用 Node.js 标准库，npm start 启动，端口取 PORT。POST /api/jobs 接收 {pages:[{text, failOnce?:boolean}]}，201 返回 {id,pages:[{index,status,text?}]}。GET /api/jobs/:id 返回同一结构，0-based index，状态 queued/running/done/failed。用异步定时器模拟页面处理，failOnce 为 true 的页面首次失败。GET / 提供 public/index.html。首次版本可以用内存存储，浏览器刷新后查询同一运行中的任务。` },
  { id: 'frontend', title: '实现进度与恢复页面', scope: ['public/'], brief: `只修改 public/。构建中文 OCR 批处理进度页，无构建、无依赖。POST /api/jobs 接收 {pages:[{text,failOnce?:boolean}]} 并返回 {id,pages:[{index,status,text?}]}。输入多行，逐行作为模拟转录页，GET /api/jobs/:id 轮询进度。记住 id，刷新后恢复。界面能显示排队、识别中、成功、失败，给页面每个状态行加 data-page-index 属性。` },
];

export function seedRepository(path) {
  if (existsSync(join(path, '.git'))) return git(path, 'rev-parse', 'HEAD');
  mkdirSync(path, { recursive: true });
  cpSync(join(root, 'demo', 'seed'), path, { recursive: true });
  writeFileSync(join(path, 'README.md'), 'OCR progress demo\n\nNode.js 24. Start with npm start. Frontend in public/.\n');
  git(path, 'init', '-b', 'main');
  git(path, 'add', '.');
  git(path, 'commit', '-m', 'Start OCR progress app');
  return git(path, 'rev-parse', 'HEAD');
}
