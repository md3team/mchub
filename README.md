# MChub

> MD3 团队出品的 Minecraft 启动器与社区客户端 —— 下载、安装、启动、联机、好友与社区，都在一个清爽的界面里。

- GitHub 仓库：<https://github.com/md3team/mchub>
- 最新发行版：<https://github.com/md3team/mchub/releases>
- 当前版本：**v6.3**

## 特性

- **原版游戏**：官方清单优先、BMCLAPI 镜像兜底；按主版本分类（26.4 / 1.21 / 1.20 / 快照 / 愚人节版本…）可展开选择；下载/安装进度、速度、剩余时间与取消。
- **版本管理**：已安装版本列表、Fabric / Forge / NeoForge 注入器安装、版本隔离（隔离 / 共享 / 同组）、设为启动版本。
- **模组 / 数据包 / 光影包 / 整合包**：Modrinth 搜索（支持 CurseForge 源位）、按版本 / 注入器 / 来源 / 排序筛选、刷新与分页（每页 24 条，页码跳转）；**未下载的版本也可以直接下载对应模组/数据包/光影包**（自动创建版本目录）；整合包 ZIP 导入导出与导入导出历史（可复制 ZIP）。
- **收藏夹**：版本、在线模组/光影/数据包/整合包、本地模组都能收藏；登录后与账号云端同步。
- **启动器外壳**：桌面壳为 WinForms + WebView2，无边框窗口；自包含单文件 exe，无需另装 .NET。
- **联机房间**：创建/加入房间、大厅、成员、心跳、离开/关闭、复制游戏地址。
- **游戏频道**：好友（搜索、待处理请求、备注/标签、批量删除、私聊），邮箱 / 贴吧 / 交友广场占位待上线。
- **账号体系**：MChub 平台账号（邮箱注册/登录、多账号切换、头像、改密改邮箱）；MC 离线账号（正版 / 外置登录留接口）。
- **启动页小组件画布**：按手绘草图布局，时钟、日期、社区新闻、收藏夹、整合包等小组件可添加 / 拖动 / 缩放 / 置顶 / 删除。
- **设置**：仿 Windows 10 设置页，账号、Java、组件、好友、社区新闻、隐藏分、主题颜色（12 套预设，默认蓝白；蓝白/青/青紫/蓝紫 4 套免费，其余 Support 可解锁）、语言（中 / 英 UK / 英 US / 俄 / 法）、版本隔离、下载限速、内存占用、标语管理、关于。
- **标语系统**：启动闪屏随机标语；节日 / 民俗 / 日常 / 投稿标语，限流与冷却。
- **Support 与隐藏分**：Support 兑换码解锁标记与权益；隐藏分（分数 ↔ 下一次处罚等级 E/A、恢复与上限扣减、仅号主可见）。

## 技术架构

| 模块 | 位置 | 说明 |
|---|---|---|
| Web 前端 | `backend/MChub.Server/wwwroot/` | 原生 HTML/CSS/JS（无构建步骤），蓝白主题，`js/` 页面逻辑，`js/lang/` 四语词典 |
| 后端 | `backend/MChub.Server/` | ASP.NET Core 11 + EF Core（SQLite 默认，可切 PostgreSQL），JWT 鉴权，端点在 `Endpoints/`，迁移在 `Data/SchemaMigrator.cs` |
| 桌面壳 | `src/MChub.Desktop/` | WinForms + WebView2；`LocalBridge.cs` 负责前端 ↔ 本地（下载、启动、Java、注入器、整合包 ZIP、本地模组、剪贴板/文件复制等） |
| 核心库 | `src/MChub.Core/` | 下载引擎（分片/断点/限速）、版本计划、Java 定位/下载、启动参数、注入器安装、Mod 管理 |
| 旧 WinUI 原型 | `src/MChub/` | 早期原生客户端（保留源码供参考，已不再发布） |
| 测试 | `tests/MChub.Tests/` | xUnit 单元测试 |

## 目录结构

```
mchub/
├─ src/
│  ├─ MChub.Desktop/      桌面壳（WinForms + WebView2）
│  ├─ MChub.Core/         核心库（下载、启动、Java、注入器）
│  └─ MChub/              旧 WinUI 客户端（历史原型）
├─ backend/
│  ├─ MChub.Server/       后端 + Web 前端（wwwroot）
│  └─ docker-compose.yml  PostgreSQL 部署示例
├─ tests/MChub.Tests/     单元测试
├─ tools/                 辅助工具（Verify、GitHub 发布脚本）
├─ docs/                  需求文档、手写原文/原图、开发契约、交付说明
├─ MChub.slnx             解决方案
└─ global.json            .NET SDK 版本（11.0.100，rollForward latestFeature）
```

> `mchub/`、`minecraft/`、`MD3/`、`dist/`、`_setup/` 是本地运行产物/开发工具，已在 `.gitignore` 中忽略，不随源码提交。

## 本地开发

### 环境
- Windows 10/11 x64（桌面壳）；WebView2 Runtime
- .NET SDK 11.0.100+（见 `global.json`）
- 可选：`node`（仅用于 `node --check` 校验前端 JS）

### 启动后端（本地 5080）
```powershell
dotnet run --project backend/MChub.Server/MChub.Server.csproj
# 浏览器打开 http://127.0.0.1:5080/
```
首次启动会在 `backend/MChub.Server/` 生成 `mchub.db`（SQLite）并自动执行表结构迁移；PostgreSQL 可参考 `backend/docker-compose.yml` 与 `backend/README.md`。

### 构建桌面壳（单文件自包含）
```powershell
dotnet publish src/MChub.Desktop/MChub.Desktop.csproj -c Release -o dist/MChubWeb `
  -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

### 运行测试
```powershell
dotnet test tests/MChub.Tests/MChub.Tests.csproj
```

## 发布流程

每次完成一次改动后（用户约定）：

1. 本地验证；更新 `docs/MChub v6.0 开发交付说明.md` 的版本章节；
2. 递增 `backend/MChub.Server/wwwroot/js/core.js` 中的 `APP_VERSION`（如 `v6.4`）；
3. 本机归档历代版本并发布桌面壳：`powershell -NoProfile -ExecutionPolicy Bypass -File _setup\publish-release.ps1 -Publish`；
4. 部署前端到服务器：`powershell -NoProfile -ExecutionPolicy Bypass -File _setup\deploy-wwwroot.ps1`；
5. 上传源码并创建 GitHub Release：`powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "v6.4: ..."`。

`tools/publish-github.ps1` 会自动 `git add -A` → commit → push `main` → 打 tag（= `APP_VERSION`）→ 创建/更新 GitHub Release，并上传桌面 exe、需求文档 PDF 等资产。GitHub token 只保存在本地 `_setup/github.local.json` 或环境变量 `GITHUB_TOKEN`，不会进入仓库。

## 相关文档

- [MChub v6.0 开发交付说明](<docs/MChub v6.0 开发交付说明.md>)（含 v6.1 / v6.2 / v6.3 更新记录与发布说明）
- [MChub 开发需求文档 v5.0](<docs/MChub 开发需求文档 v5.0.pdf>)
- [MChub 需求笔记原文 v5.4](<docs/MChub 需求笔记原文 v5.4.pdf>)（手写笔记逐页转录 + 原图）
- [v6 开发契约](docs/v6-build-contract.md)
- 手写原图：`docs/手写原图/`

## 致谢与说明

- 启动器部分代码与设计遵循 **PCL（龙腾猫跃）** 的开源协议；MChub 启动器绝大部分由 AI 生成（使用 DeepSeek API）。
- 游戏资源来自 Mojang 官方 / BMCLAPI 镜像；模组数据来自 Modrinth；版权归 Mojang / Microsoft 所有，请使用正版账号游玩。
- MD3 团队：美术 HLYOYO、开发 MRRKY、宣发 xiaoxiao_maodie、文案 一定是米**干的、开发 铝合金、老大 kuaite15。
