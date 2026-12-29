# MChub

> MD3 团队出品的 Minecraft 启动器与社区客户端 —— 下载、安装、启动、联机、好友、群组、邮箱与社区，都在这一个原生客户端里。

- GitHub 仓库：<https://github.com/md3team/mchub>
- 最新发行版：<https://github.com/md3team/mchub/releases>
- 当前版本：**v8.0.0**（纯原生 WinForms 客户端 + ASP.NET Core 后端 + 独立管理站）

## 特性

### 原生客户端（`src/MChub.App`，单一 `MChub.exe`，自包含 win-x64）

- **启动页**：小组件画布（时钟 / 日期 / 社区新闻 / 收藏 / 整合包），可添加、拖动、缩放、置顶、移除；右下角版本选择 + 版本管理；底部账号区（头像 / 昵称 / #UID / 离线或在线状态）+ 启动游戏按钮。
- **原版游戏**：官方清单优先、BMCLAPI 镜像兜底；按主版本分组（26.4 / 1.21 / 1.20 / 快照 / 愚人节版本 / 旧版…）可展开；全部 / 正式版 / 测试版 / 愚人节版 / 旧版筛选 + 搜索 + 右侧详情 + 收藏 + 安装到本地。
- **版本管理**：已安装版本、Fabric / Forge / NeoForge 注入器安装（NeoForge 官方源失败自动回退 BMCLAPI 镜像）、设为启动版本、打开目录、版本隔离（isolated / shared / same）、导入版本 ZIP / 导出当前版本 ZIP。
- **商店**：光影包 / 整合包 / MOD·数据包三页，Modrinth 搜索（目标版本含未安装版本、注入器、来源、排序、刷新、24 条分页与跳页）；整合包安装 / 导入导出与历史；本地模组列表与选择本地文件；未安装版本也可直接下载安装（自动创建版本目录）。
- **联机房间**：公开房间列表、创建 / 加入 / 离开 / 关闭、成员、口令、人数上限、版本校验、复制游戏地址。
- **社交**：好友（搜索 / 请求 / 备注 / 标签 / 批量删除 / 私聊）、群组（交友广场全员大群 + 公开群 / 私密群，群主 / 管理员 / 成员角色，踢人、禁言、公告、转让、解散，免打扰）、**消息级举报**（每条私聊与群消息都可举报）。
- **站内邮箱**：`md3-<UID>@mchub.local` 站内地址，收件箱 / 发件箱 / 写邮件 / 回复 / 未读与全部已读；可与任意站内用户互发，也可写信给系统账号「MD3官方」（申诉渠道）。
- **社区频道**：贴吧（发帖 / 评论 / 图片）、MC 新闻（官方号「MChub官方」蓝标发布）等页面骨架（按路线图分阶段上线，见交付说明）。
- **个人主页（仿 osu! 风格）**：按 UID / 用户名 / 昵称搜索查看；头像、昵称、@用户名 #UID、等级与经验、在线状态、Support 徽章、个性签名、离线头像；可改昵称（2–16 字，全局唯一，30 天限改 1 次）与头像。
- **账号与合规**：邮箱注册 / 登录、多账号、改密改邮箱、注销账号（清除所有数据 / 永久注销）；登录后需阅读并同意《MD3 MChub 社区规则》《MD3 MChub 隐私协议》；六态在线状态（在线 / 离线 / 单人游戏 / 多人游戏 / 局域网 / 小游戏）；处罚告知与申诉入口。
- **设置（13 类）**：账号管理、Java 管理、组件管理、好友管理、社区新闻、查看隐藏分、主题颜色（12 套，4 套免费，其余 Support 解锁）、语言（zh-CN / en-GB / en-US / ru / fr）、版本隔离、下载管理、内存占用、标语管理（含「显示宗教 / 民俗类标语」开关，默认关闭）、关于。

### 后端（`backend/MChub.Server`，ASP.NET Core 11 + EF Core）

- 公开端口 **8099**：玩家 API（`/api/*`）+ 头像静态资源（`/avatars`、`/offline-avatars`）；根路径返回固定文案。
- 数据：SQLite（默认 `mchub.db`，可切 PostgreSQL）；表结构迁移由 `Data/SchemaMigrator.cs` 自动完成（SQLite / PostgreSQL 双实现，兼容旧库）。
- 安全：PBKDF2 密码哈希；JWT 访问令牌（含 `tv` 令牌版本，封禁 / 重置密码 / 注销后旧令牌立即失效）；登录限流；IP 封禁中间件；离线 IP 归属地库 `data/ip2region_v4.xdb`（缺失时自动降级为不判定境外）。

## 技术架构

| 模块 | 位置 | 说明 |
|---|---|---|
| 原生客户端 | `src/MChub.App/` | WinForms + 自绘控件（无 WebView2）；`MainForm.cs` 外壳与路由、`AppState.cs` 全局状态、`BridgeClient/BridgeService` 进程内桥、`Pages/*.cs` 页面、`ShellParts.cs` 顶栏/侧栏/弹窗、`Theme.cs` 主题、`I18n.cs` 五语词典 |
| 核心库 | `src/MChub.Core/` | 下载引擎（分片/断点/限速）、版本计划、Java 定位/下载、启动参数、注入器安装（Fabric / Forge / NeoForge）、Mod 管理、整合包导入导出 |
| 后端 | `backend/MChub.Server/` | ASP.NET Core 11 + EF Core；`Endpoints/` 端点、`Services/` 领域服务（合规、处罚、账号、邮箱、群组、JWT 等）、`Data/` 实体与迁移、`admin/` 管理站前端（原生 HTML/CSS/JS） |
| 旧 Web 前端 | `backend/MChub.Server/wwwroot/` | **v7.0 起已下线**，仅保留 `js/`、`index.html` 等历史文件供参考；线上 wwwroot 只保留头像静态目录 |
| 旧 WebView2 壳 | `src/MChub.Desktop/` | v7.0 前的 WinForms + WebView2 壳（历史版本 v6.x 使用，不再发布） |
| 旧 WinUI 原型 | `src/MChub/` | 早期原生原型（保留源码供参考，不再发布） |
| 测试 | `tests/MChub.Tests/` | xUnit 单元测试（96 项） |

## 目录结构

```
mchub/
├─ src/
│  ├─ MChub.App/          原生客户端（WinForms，发布为 MChub.exe）
│  ├─ MChub.Core/         核心库（下载、启动、Java、注入器、整合包）
│  ├─ MChub.Desktop/      旧 WebView2 壳（v6.x，历史）
│  └─ MChub/              旧 WinUI 原型（历史）
├─ backend/
│  ├─ MChub.Server/       后端 API + 管理站（admin/）+ 迁移
│  └─ docker-compose.yml  PostgreSQL 部署示例
├─ tests/MChub.Tests/     单元测试
├─ tools/                 辅助工具（Verify、GitHub 发布脚本）
├─ docs/                  需求文档、手写原文/原图、交付说明（v6.0 → v8.0）
├─ MChub.slnx             解决方案
└─ global.json            .NET SDK 版本（11.0.100，rollForward latestFeature）
```

> `mchub/`、`minecraft/`、`MD3/`、`dist/`、`publish/`、`_setup/`、`certs/`、`*.db*` 等为本地运行产物 / 开发工具 / 敏感文件，已在 `.gitignore` 中忽略，不随源码提交。

## 本地开发

### 环境
- Windows 10/11 x64（原生客户端）；.NET SDK 11.0.100+（见 `global.json`）
- 可选：`node`（仅用于 `node --check` 校验管理站 JS）

### 启动后端（本地 5080）
```powershell
dotnet run --project backend/MChub.Server/MChub.Server.csproj
# 玩家 API：http://127.0.0.1:5080/
```
首次启动会在工作目录生成 `mchub.db`（SQLite）并自动执行表结构迁移（含 UID / 昵称 / 处罚 / 群组 / 邮箱等 v8 表）；PostgreSQL 可参考 `backend/docker-compose.yml` 与 `backend/README.md`。

### 构建原生客户端（单文件自包含）
```powershell
dotnet publish src/MChub.App/MChub.App.csproj -c Release -r win-x64 --self-contained true -o dist/MChub `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none
# 产物：dist/MChub/MChub.exe（约 115 MB，免装 .NET；发布前先关闭正在运行的 MChub.exe）
```
客户端锁定官方服务器地址（`http://189.24.77.6:8099/`），本地开发请让后端监听该地址或使用测试配置。

### 运行测试
```powershell
dotnet test tests/MChub.Tests/MChub.Tests.csproj
```

## 发布流程

每次完成一次改动后（用户约定）：

1. 本地验证（后端 `dotnet build` / `dotnet test`；客户端 `dotnet publish` 并实机启动验证）；在 `docs/MChub v6.0 开发交付说明.md` 追加版本小节；
2. 同步版本号：`src/MChub.App/ShellParts.cs` 的 `Version`、`MainForm.AppVersion`、`backend/MChub.Server/wwwroot/js/core.js` 的 `APP_VERSION`（当前 `v8.0.0`；发布脚本读 `core.js` 的 `APP_VERSION` 作为 tag 名）；
3. 本机归档并发布桌面壳：`powershell -NoProfile -ExecutionPolicy Bypass -File _setup\publish-release.ps1 -Publish`；
4. 部署后端到服务器（`_setup\deploy-v72.ps1` / `deploy-server.ps1`：publish linux-x64 → tar → Posh-SSH 上传 `/opt/mchub` → `systemctl restart mchub-api`）；
5. 上传源码并创建 GitHub Release（默认发布到 `test` 分支）：`powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "v8.0.0: ..."`；只有用户明确说明时才加 `-Branch main`。

`tools/publish-github.ps1` 会自动 `git add -A` → commit → push 发布分支（**默认 `test`**；仅当用户明确说明时才用 `-Branch main`）→ 打 tag（= `APP_VERSION`）→ 创建/更新 GitHub Release，并上传桌面 exe、需求文档 PDF 等资产。GitHub token 只保存在本地 `_setup/github.local.json` 或环境变量 `GITHUB_TOKEN`，不会进入仓库。含中文的 `.ps1` 请保存为 UTF-8 with BOM（Windows PowerShell 5.1 要求）。

## 相关文档

- [MChub v6.0 开发交付说明](<docs/MChub v6.0 开发交付说明.md>)（v6.0 → v8.0.0 各版本更新记录与发布说明）
- [MChub 开发需求文档 v5.0](<docs/MChub 开发需求文档 v5.0.pdf>)
- [MChub 需求笔记原文 v5.4](<docs/MChub 需求笔记原文 v5.4.pdf>)（第一册手写笔记逐页转录 + 原图）
- [MChub 全项目总结](<G:/设计原稿/MChub 全项目总结.docx>) / [MChub 设计原稿 2 总结](<G:/设计原稿/2/MChub 设计原稿 2 总结.docx>)（v8 路线图来源）
- 手写原图：`docs/手写原图/`
- 开发约定：`AGENTS.md`

## 致谢与说明

- 启动器部分代码与设计遵循 **PCL（龙腾猫跃）** 的开源协议；MChub 启动器绝大部分由 AI 生成（使用 DeepSeek API）。
- 游戏资源来自 Mojang 官方 / BMCLAPI 镜像；模组数据来自 Modrinth；版权归 Mojang / Microsoft 所有，请使用正版账号游玩。
- 社区规则与隐私协议见客户端「关于」及管理站 `GET /api/legal`；最终解释权归 MD3 团队所有。
- MD3 团队：美术 HLYOYO、开发 MRRKY、宣发 xiaoxiao_maodie、文案 一定是米**干的、开发 铝合金、老大 kuaite15。
