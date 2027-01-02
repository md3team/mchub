# MChub v6.0 开发交付说明

> 日期：2026-12-20 ｜ 依据：《MChub 开发需求文档 v5.0》P0 全量 ｜ 契约：`docs/v6-build-contract.md`

## 1. 本次交付了什么

按 v5.0 开发文档把 MChub 从「Phase 1 本地闭环」推进到 **v6.0**：界面重做（蓝白亮色主题、无边框自定义顶栏、侧栏按文档重排）、启动页小组件画布、下载中心（原版/光影/整合包/MOD·数据包）、版本管理与注入器、游戏频道·好友（QQ 风格）、联机房间、设置 13 分类（仿 Win10 设置）、关于页、标语系统、隐藏分、Support、版本隔离、下载限速、内存调节、四国语言（中/英 UK/英 US/俄/法）。

### 交付物位置

| 内容 | 路径 |
|---|---|
| 桌面启动器 exe（单文件自包含，124 MB） | `G:\MChub\mchub\MChubWeb.exe`（桌面快捷方式「MChub Web」已指向此处；构建产物同步在 `G:\mchub\dist\MChubWeb\`） |
| 公网地址（后端 + Web 前端） | http://189.24.77.6:8099/ （服务器 `/opt/mchub`，systemd `mchub-api.service`，已更新） |
| 启动器运行目录（根） | `G:\MChub\`（= 仓库目录 `G:\mchub`，Windows 不区分大小写） |
| ├ 启动器程序文件 | `G:\MChub\mchub\` |
| ├ MChub 个人数据与设置 | `G:\MChub\MD3\`（首次运行时自动创建，作为壳的数据根；当前壳配置在 `%LOCALAPPDATA%\MChubDesktop\config.json`，Java 复用旧 `G:\MChubData\java\microsoft-21`，日志在 `G:\MChub\minecraft\logs` 与 `versions\<id>\logs`） |
| └ 游戏文件（versions/libraries/assets/saves/mods…） | `G:\MChub\minecraft\`（当前已装 1.20.6） |
| 后端源码 | `G:\mchub\backend\MChub.Server\` |
| 前端源码（完全重写） | `G:\mchub\backend\MChub.Server\wwwroot\`（index.html + style.css + js/ 13 个 + js/lang/ 12 个） |
| 桌面壳源码 | `G:\mchub\src\MChub.Desktop\`（LocalBridge.cs 62 KB、MainForm.cs 15 KB、ModpackImporter.cs 17 KB 等） |
| 核心库 | `G:\mchub\src\MChub.Core\`（DownloadEngine 限速、JavaLocator/Downloader、NeoForgeInstaller 等） |
| 开发契约 | `G:\mchub\docs\v6-build-contract.md` |

> 说明：旧数据 `G:\mc\.minecraft`、`G:\MChubData` 按决定**未迁移、未删除**，只作为 Java 扫描等后备；新下载一律进 `G:\MChub\minecraft`。

## 2. 怎么用

1. 双击桌面「MChub Web」→ 打开 v6.0 启动页（默认连公网 `http://189.24.77.6:8099/`）。
2. 启动页：看标语、拖动/添加/缩放小组件（时钟/日期真实运行；社区新闻/收藏夹/整合包占位）、左下 MC 账号（离线，可改用户名）、版本区选择 `1.20.6` → 点「启动游戏」。
3. 下载：原版游戏（官方清单优先、BMCLAPI 镜像兜底；分类：全部/正式版/测试版/愚人节版/旧版；安装进度+速度/剩余时间+取消）→ 安装后进度 100% 写入 `G:\MChub\minecraft`。
4. 版本管理：已安装版本 + Fabric/Forge/NeoForge 注入器 + 打开目录 + 设为启动版本。
5. 设置：账号（头像上传、改邮箱/密码、退出、记住账号/多账号切换、6 套背景）、Java 管理、组件管理、好友管理（备注/标签/批量删除）、社区新闻偏好、查看隐藏分、主题颜色（12 套预设，默认蓝白；蓝白/青/青紫/蓝紫 4 套免费，其余 Support 专用，兑换码 `mchub-md3-support` 解锁全部）、语言（5 项）、版本隔离、下载限速、内存占用（0.1~100，KB/MB/GB 校验）、标语管理（投稿 1~20 字，限流 1 秒 3 次/每日 15 次/96 分钟冷却）、关于。
6. 游戏频道：好友（搜索/添加/待处理请求/接受/忽略、备注与标签 免打扰·正常·特别关注、批量删除、3 秒轮询、私聊气泡）；邮箱/贴吧/交友广场为「即将上线」占位页。
7. 联机房间：创建（模式/暗号/游戏地址/最大人数/仅正版）、大厅、我的房间、成员、30 秒心跳、离开/关闭、复制地址。

## 3. 本轮主要变更

### 前端（完全重写，`backend\MChub.Server\wwwroot\`）
- 结构：`index.html`（49 行）+ `style.css`（99 KB）+ `js/` 13 个（core.js / i18n.js / start.js / vanilla.js / versions.js / store.js / channel.js / rooms.js / settings.js / about.js / chrome.js / widgets.js / app.js）+ `js/lang/` 12 个语言包（zh-CN、en-GB、en-US、ru、fr）。
- 路由：#/start、#/download/{vanilla|versions|shaders|modpacks|mods}、#/rooms、#/channel/{mail|forum|friends|plaza}、#/settings/{account|java|widgets|friends|news|score|theme|language|isolation|download|memory|terms|about}、#/about。
- i18n：5 套语言即时切换、localStorage 持久化并同步服务端；en-US 与 en-GB 共享大部分。
- 桌面桥：`window.chrome.webview` 收发按契约 B 节；浏览器模式下降级提示「请在桌面客户端中使用」/「当前浏览器预览不可用」。
- 无壳浏览器下全 25 条路由渲染通过，`console.error` / 未捕获异常为空。

### 后端（`backend\MChub.Server\`）
- 新增 5 个端点文件：`MeEndpoints.cs`（/api/me、头像、密码、邮箱、settings GET/PUT）、`SupportEndpoints.cs`（/api/support/redeem）、`HiddenScoreEndpoints.cs`（/api/hidden-score）、`TermEndpoints.cs`（/api/terms/random、/api/terms/submissions）、`ModrinthEndpoints.cs`（/api/modrinth/search、/api/modrinth/project/{id}/versions）。
- 新增 `Services/LunarCalendar.cs`（1900–2100 农历 + 节日/节气/优先级）、`ChinaTime.cs`、`SupportConfig.cs`、`ClientIp.cs`、`Data/TermSeeder.cs`（19 条官方标语种子）、`Data/SchemaMigrator.cs`（SQLite / PostgreSQL 幂等迁移）。
- 好友扩展：`GET /api/friends` 增加 remark/tag、`PUT /api/friends/{id}/tag`、`POST /api/friends/bulk-delete`。
- 认证/注册/登录/refresh/联机房间/私聊等原有 API 全部兼容保留；`User` 增 `IsSupport/AvatarUrl/SettingsJson/RegisterIp`；新增 `HiddenScore`、`Term`、`TermSubmission`、`FriendSetting` 表。
- 旧库 `mchub.db` 已实测迁移（旧用户保留）。

### 桌面壳（`src\MChub.Desktop\` + Core）
- `ServerConfig.cs`：`RootDir=G:\MChub`、`DataRoot=G:\MChub\MD3`、`MinecraftDir=G:\MChub\minecraft`、`VersionIsolation=isolated`，启动时自动建 `root\{mchub,MD3,minecraft}`；旧 config 兼容。
- `MainForm.cs`：无边框窗口（`FormBorderStyle.None`、WM_NCHITTEST 八方向缩放、自绘顶栏 36px；去掉 WinForms 菜单栏/状态栏；保留 F5/F12、窗口 bounds）；修复标题重复（页面标题已以 MChub 开头时不再加前缀）。
- `LocalBridge.cs` 重写（62 KB）：保留旧桥命令并新增 `window`、`set-config`、`open-dir`、`ensure-dir`、`download-file`、`java-set`、`pick-java`、`java-download`、`list-versions`、`install-loader`、`import-modpack`、`import-version-zip`、`export-version-zip`；`status` 返回 `rootDir/mchubDir/dataRoot/minecraftDir/isolation/totalMemoryMb/launcherMemoryMb/gameMemoryMb/javaPath/javaMajor/…`。
- 新增 `SyncProgress.cs`、`SystemMemoryInfo.cs`、`ModpackImporter.cs`（.mrpack）、`VersionArchive.cs`（版本 ZIP 导入导出）。
- Core：`DownloadEngine` 新增可选限速（`BandwidthLimiter` 令牌桶）、`JavaDownloader.EnsureAsync(force)`、`JavaLocator` 扫描 `PATH/Known/J:\MChub\MD3\java` 等、`McPaths.DefaultDataRoot=G:\MChub\MD3`、新增 `NeoForgeInstaller.cs`。

## 4. 验收与测试证据（已实测）

| 项目 | 结果 |
|---|---|
| 后端构建 | 0 警告 0 错误 |
| 桌面壳构建 | 0 错误 1 警告（MSB3277：WebView2.Wpf 的 WindowsBase 版本统一，既有） |
| 后端 API 自动化测试（本地 5091） | **103 PASS / 0 FAIL**（脚本 `_setup\test-v6-api.ps1`） |
| 前端浏览器全路由巡检（25 条，含 13 设置分类） | 无异常、无 console.error；900×600 无横向溢出 |
| 桌面壳内「下载 1.20.6」 | 成功：3922 文件、约 3 分钟，写入 `G:\MChub\minecraft`；进度条/速度/阶段正常 |
| 桌面壳内「启动 1.20.6」 | 成功：java 进程 + 「Minecraft 1.20.6」窗口，日志显示 `Setting user: Player`、LWJGL 3.3.3+5，游戏进到主菜单（隔离目录 `versions\1.20.6` 生效） |
| 桌面壳内「停止游戏」 | 成功：状态「游戏已停止」，java 进程退出 |
| 桌面壳内登录（公网 deploy1） | 成功：头像/状态栏/Lv.1，toast「欢迎回来，deploy1」 |
| 公网后端部署（189.24.77.6:8099） | 已更新：服务 active、/api/health 200、标语/Modrinth 接口正常、DB 已迁移 |
| 公网冒烟（临时账号，已清理） | 注册/登录/me/settings 默认/festival/隐藏分 150/redeem Support/主题+签名 200 全通过 |

> 测试截图在 `G:\mchub\_setup\`：`v6-start.png`、`v6-vanilla.png`、`v6-settings-theme.png`、`v6-shell-start.png`、`v6-shell-public.png`、`v6-game-win.png` 等。

## 5. 已知限制 / 未完成

- 社区新闻、收藏夹、整合包导入导出小组件在启动页为占位卡（添加/拖动/缩放/删除/置顶可用）。
- 邮箱/贴吧/交友广场为「即将上线」占位页（本轮按要求先做 UI，好友页已完整）。
- CurseForge 仅占位（无 API key，不发请求）；MOD/数据包筛选里 CF 选项显示占位说明。
- 正版微软验证登录、外置登录为入口占位（提示即将上线）；离线登录真实可用。
- 整合包导入仅支持 Modrinth `.mrpack`；版本 ZIP 导入/导出已实现但未做逐个手工实测。
- `install-loader` 里 NeoForge 走安装器流程已实现，但服务器网络源此前不通；Fabric/Forge 已在旧环境实测过；本轮仅对 1.20.6 原版做了端到端实测。
- 游戏日志文件在 `G:\MChub\minecraft\versions\<id>\logs\latest.log`（MChub 自己的 `logs\mchub-*.log` 为 0 字节，日志主要看 latest.log 与壳内日志面板）。
- 公网目前仍是 HTTP 内测（无域名/证书）；后端 `appsettings.json` 的 `Urls` 为 5080，但 systemd 用 `--urls http://0.0.0.0:8099` 覆盖，实际监听 8099。
- 本轮在公网库留下过一次临时测试账号 `v6smoke090516` 已删除；本地测试库里的测试账号保留（`ci_*`、`cj_*`、`ui_*`、`v6t*` 等），如需可清。
- 运行目录 `G:\MChub` 与仓库目录 `G:\mchub` 是同一个文件夹（Windows 大小写不敏感），`mchub/minecraft/MD3` 建在仓库根下；`dist\` 里仍保留一份 exe 构建产物。

## 6. 与需求的对照（R1–R16）

| 需求 | 状态 |
|---|---|
| R1 主界面与启动页（小组件画布、版本区、账号区、启动按钮） | 已做（画布时钟/日期真实，其余占位） |
| R2 账号与登录（离线/正版预留/外置预留、多账号、记住账号） | 已做（离线真实，正版/外置占位） |
| R3 下载中心（原版/光影/整合包/MOD·数据包、分类、进度动效、限速） | 已做（原版真实下载；光影/整合包/MOD 走 Modrinth+本地桥；CF 占位） |
| R4 收藏夹与整合包导入导出 | 部分：ZIP 导入导出已实现；收藏夹小组件占位 |
| R5 版本管理、版本隔离、注入器 | 已做（隔离 isolated/shared；注入器桥接 Fabric/Forge/NeoForge） |
| R6 内存占用显示与调节 | 已做（系统/启动器/游戏占用、单位校验、越界提示） |
| R7 标语（加载标语）系统 | 已做（节日农历+日常随机、投稿限流、开关） |
| R8 设置（玩家版，仿 Win10 设置） | 已做 13 分类 |
| R9 好友、频道与社交（好友页 + 4 个模块占位） | 部分：好友完整；邮箱/贴吧/交友广场占位 |
| R10 隐藏分机制 | 已做（规则读取、每日恢复、上限扣减、E~A 等级） |
| R11 Support 支持者体系 | 已做（兑换码/账号标记、主题与签名权限、隐藏分可见） |
| R12 管理后台 | 未做（本轮 P0 不含；待下阶段） |
| R13 关于 MChub 与 MD3 团队 | 已做（含招人彩蛋） |
| R14 插件与小组件体系 | 部分：小组件管理已做；插件系统未做 |
| R15 语言与喵语彩蛋 | 部分：5 语言已做；喵语彩蛋未做 |
| R16 启动目录约定 | 已做（G:\MChub\{mchub,MD3,minecraft} 自动创建） |

## 7. 后续建议（下一轮）

1. 补正版微软验证登录（设备代码流已在旧版 Core 有实现，接入桥接/前端）。
2. 插件体系（按手写 12.jpg 的「插件相关原则」）与管理后台（R12）。
3. 邮件/贴吧/交友广场（需数据模型）、邮件通知。
4. 服务端 HTTPS + 域名、换更稳定服务器。
5. 补 NeoForge 源可用性、补 CurseForge key 后真实接入。
6. 整合包导入导出与版本 ZIP 的手工回归。

## 6. v6.1 更新（2026-12-20 下午）：蓝白主题 + 新图标 + 配色开放

- **图标**：按用户上传的原图（`docs/logo原图.jpg`）严格制作——透明底浅蓝字原样用于 exe/窗口/任务栏/快捷方式（`Resources\mchub.ico`）与 favicon（16/32/192）；顶栏小 logo 用同一张图的形状做蒙版染成蓝色渐变（原图浅蓝在白底不可读）。
- **蓝白亮色主题**：全站 `style.css` 由深色改为蓝白（白/浅蓝底 + 蓝色主色 `#2563eb` / `#60a5fa`），设置页、下载页、联机、频道、弹窗、帮助条等全部跟随；窗口背景/5 套背景图同步转浅色。
- **配色开放**：预设由 11 套增至 12 套（新增「蓝白」，作为默认）；免费 4 套 = 蓝白 / 青 / 青紫 / 蓝紫；其余 8 套仍需 Support（兑换码 `mchub-md3-support` 解锁全部）。后端 `MeEndpoints` 同步放宽校验（免费配色可保存，其他 403），匿名/非 Support 的生效主题回退为蓝白。
- **默认与迁移**：新用户默认蓝白；旧用户（本地 + 服务端）一次性迁移：本地 `localStorage` 旗标 `mchub.theme.v2` 把 `cyan` 改为 `bluewhite`；服务端 `SchemaMigrator` 新增 `AppMeta` 表与 `ThemeV2Done` 标记，迁移时把已存设置中非蓝白的 `themeColor` 置为 `bluewhite`。
- **部署**：后端重新发布到 `189.24.77.6:8099`（含新前端与迁移，已重启验证：首页/健康 200，主题接口 403/200 规则正确，迁移日志 0 位用户需切换）；桌面 exe 无需重发（加载公网前端），重启后已显示蓝白主题与新 logo。
- 文案：四国语言补 `theme.bluewhite`、更新主题说明与 Support 提示（免费 4 套）；`theme.cyan` 去掉「（默认）」。

## 7. v6.2 更新（2026-12-20 晚）：启动页严格按手绘草图布局

依据用户手绘 `界面ui 1.jpg`（「启动游戏的页面是否可以这样做」），启动页与外壳按草图重排：

- **顶栏**：只保留 logo + `MChub` + 版本号；去掉面包屑「MChub > 页面」；桌面壳保留窗口控制按钮。
- **侧栏**：导航保持「启动 / 下载（原版游戏、版本管理、光影包、整合包、MOD·数据包）/ 联机房间 / 游戏频道（邮箱、贴吧、好友、交友广场）」；**底部改为「登录/注册」+「设置」**（「关于」移入设置分类列表，侧栏不再单列）。
- **启动页主区 = 小组件画布**：整块主区域就是可编辑画布（虚线边框 + 网格），组件可添加/拖动/缩放/置顶/删除（添加与删除入口在 设置 → 组件管理，草图上无「添加组件」按钮）。
- **画布右下角（画布内）**：当前版本行 = 版本图标 + `minecraft <版本号>` + 下拉箭头（点开已装版本列表；无版本显示「暂无可用版本」）；下面是「版本管理 ≡」按钮（进入版本管理页）。
- **底部一行（画布外）**：左侧 = 头像（Steve 像素脸，之后可换皮肤头像）+ 账号 ID（按草图默认 `Player`）+ 下拉箭头 + 账号类型标签（离线 / 正版 / 外置登录）；点账号弹出：修改离线用户名、正版登录（即将上线）、外置登录（即将上线）。右侧 = ▷ 启动游戏 大按钮；无可用版本时按钮变为「下载游戏」，点击跳到原版游戏页。
- **标语**：草图上无标语栏，改为启动加载界面（boot splash）显示一条标语（带 logo，约 0.9 秒后淡出）；设置里「关闭标语」仍会生效（启动页不再显示标语条）。
- **状态栏**：启动页隐藏（与草图一致），其他页面保留。
- **账号标签**：离线 = 离线；正版 = 正版；外置登录 = 外置登录（i18n 四语已补 `start.officialTag` / `start.authlibTag`）。
- **改动文件**：`wwwroot/js/start.js`（重写）、`wwwroot/js/chrome.js`（顶栏去面包屑、侧栏底部登录/注册+设置、`body[data-route]`）、`wwwroot/js/app.js`（boot splash 标语）、`wwwroot/index.html`（boot-splash、默认 bluewhite、浅色 color-scheme）、`wwwroot/style.css`（末尾追加启动页草图布局样式）、`wwwroot/js/i18n.js`、`wwwroot/js/lang/*-a/b/c.js`、`wwwroot/js/core.js`（版本 v6.2）。
- **部署**：wwwroot 打包上传到 `189.24.77.6:8099`（`/opt/mchub/wwwroot`，31 文件），公网页面已是 v6.2 新布局；桌面 exe 无需重发（加载公网前端），重启后启动页显示已装 `minecraft 1.20.6` 与「启动游戏」。本地预览用 5080 已停止。

## 8. 收藏夹 + 整合包导入导出历史（2026-12-20）

按用户要求（收藏夹可收藏本地模组与联网下载的模组、去掉好友；整合包组件留下导入导出历史并可复制 ZIP）：

- **收藏夹（免费、无需 Support）**：
  - 可收藏对象：版本（原版游戏详情、版本管理侧栏的 ★）、在线模组/光影/数据包/整合包（MOD·数据包、光影包、整合包页面卡片上的 ★）、本地模组（MOD 页面底部「本地模组」列表中的 ★，或「选择本地文件…」把本地文件复制到 `G:\MChub\MD3\favorites\mods\`）。
  - 原本「收藏好友」的占位需求已按要求去除。
  - 存储：本机 `localStorage["mchub.favorites.v1"]`（items/folders/updatedAt）；登录后自动与 `GET/PUT /api/me/favorites` 同步（整份 JSON Last-Write-Wins，后端 `UserFavorites` 表，2MB 上限，未登录 401）。
  - 启动页「收藏」小组件：显示已收藏数量与列表，支持「添加本地模组」；点击版本 → 设为启动版本；点击在线模组 → 跳到对应页面；本地模组 → 打开所在位置；可逐项移除。
- **整合包导入导出历史**：
  - 在整合包页面导入版本 ZIP、导出当前版本 ZIP、安装 Modrinth 整合包成功后自动记一条历史（`kind=import/export/modpack`、版本名、ZIP 路径、版本目录、时间），存 `localStorage["mchub.packhistory.v1"]`（最多 80 条）。
  - 启动页「整合包」小组件 + 整合包页面「导入导出历史」卡片：显示每条记录；**复制 ZIP**（桌面壳弹出文件夹选择后复制，生成不重名文件）、打开位置、复制路径、删除、清空。
- **后端新增**：`Endpoints/FavoritesEndpoints.cs`（GET/PUT `/api/me/favorites`，需登录）；`UserFavorites` 实体与表（SQLite/PostgreSQL 由 `SchemaMigrator` 自动建表）。
- **桌面壳新增桥接命令**：`pick-local-mod`、`install-local-mod`、`list-local-files`、`copy-file`、`copy-text`、`reveal-file`、`upload-begin`/`upload-chunk`/`upload-end`/`upload-cancel`；`version-imported` 增加 `versionDir`/`zipPath`，`version-exported` 增加 `versionDir`。桌面壳已重新发布：`G:\mchub\mchub\MChubWeb.exe`（124,598,729 字节，2026-12-20 14:15）。
- **前端改动文件**：新增 `wwwroot/js/favorites.js`；修改 `core.js`（import/export/modpack 事件回填历史）、`widgets.js`（收藏/整合包组件接真实数据）、`store.js`（星标、本地模组列表、历史卡片）、`vanilla.js`/`versions.js`（版本星标）、`index.html`（引入 favorites.js）、`style.css`、四语词典（新增 fav.*/store.fav 等 40 键，更新收藏/整合包组件描述）。
- **部署**：后端与 wwwroot 已重新发布并部署到 `189.24.77.6:8099`（`/opt/mchub`，服务 `mchub-api` 已重启并验证：健康 200、`/api/me/favorites` 未登录 401、`/js/favorites.js` 200）。桌面壳已更新为含新桥接命令的版本。
- **验证**：本地 5080 + 桌面壳 + 公网 8099 均实测通过：收藏同步（PUT/GET 往返）、版本星标、Modrinth 模组星标、本地模组列表与星标、收藏小组件、整合包历史小组件与「复制 ZIP」按钮渲染。
- 测试账号（可自行删除/忽略）：本地 `favtest@test.com`、公网 `favpub@test.com`（密码 `Passw0rd!`）。

## 9. 历代版本归档（2026-12-20）

- 桌面归档文件夹：`D:\Users\LHJ20\Desktop\MChub 历代版本`
  - 每个版本一个 exe：`MChubWeb v6.2.exe` 等；同名同内容跳过，同名不同内容追加时间戳。
  - `versions.json`：记录当前安装版本、hash 与全部归档记录；`README.txt`：使用说明。
- 归档脚本：`G:\mchub\_setup\publish-release.ps1`
  - `publish-release.ps1`（不带参数）：只检查并补齐当前已安装 exe 的归档。
  - `publish-release.ps1 -Publish`：停掉运行中的壳 → 先归档旧版本 → `dotnet publish` 桌面壳 → 复制到 `G:\mchub\mchub\MChubWeb.exe` → 新版本归档 → 更新 `versions.json` → 重新打开壳。
  - 新版本号取自前端 `wwwroot/js/core.js` 里的 `APP_VERSION`（当前 v6.2）。
- 从 v6.2 开始归档；更早的版本 exe 已被覆盖，未留存。

## 10. v6.3 更新（2026-12-20 晚）：原版分组 + 商店分页/刷新 + 未安装版本下载

按用户要求（原版游戏分类可展开选择；模组/整合包/数据包页面支持刷新与翻页；即使未下载版本也可下载对应模组/整合包）：

- **原版游戏分组**：版本列表按主版本分组（26.4 / 26.3 / 1.21 / 1.20 / 2026 快照 / 愚人节版本…），点组标题展开/收起；默认展开含已安装或当前选中版本的分组。展开分组共享最多 300 项渲染预算，超出部分显示"还有 N 个，可用搜索缩小范围"；底部统计改为实际显示数，文案改为"展开分组后最多显示 300 个版本"。
- **商店分页与刷新**：模组 / 数据包 / 光影包 / 整合包页新增「刷新」按钮与分页器（上一页 / 下一页 / 页码输入跳转 / 第 X / Y 页，每页 24 条，走 Modrinth offset/limit 分页）；搜索、筛选或切换目标版本后自动回到第 1 页。
- **未安装版本也可下载**：MOD / 数据包 / 光影包页的目标版本下拉改为列出「已安装版本」+「全部版本（可选未安装）」+「快照/测试版本」；选择未安装版本时显示提示"目标版本 X 尚未安装：可以直接下载，安装时会自动创建该版本目录"，下载走 `ensure-dir` 直接创建 `versions\<id>\mods|datapacks|shaderpacks`；整合包安装本身不依赖目标版本。
- **验证**：本地 5080 浏览器、桌面壳（CDP 9222）、公网 8099 均通过。壳内选未安装版本 1.21.1 → 安装 Fabric API 成功：`G:\MChub\minecraft\versions\1.21.1\mods\fabric-api-0.116.19+1.21.1.jar`（2,453,994 字节），toast"已将 Fabric API 安装到 1.21.1"。截图 `_setup/v6.3-vanilla-121b.png`、`_setup/v6.3-shell-vanilla.png`。
- **改动文件**：`wwwroot/js/core.js`（版本 v6.3、`MC.catalog` 共享版本清单）、`wwwroot/js/vanilla.js`（分组渲染、`S.shown` 统计）、`wwwroot/js/store.js`（分页 / 刷新 / 目标版本未安装提示 / 版本选项）、`wwwroot/js/lang/{zh-c,en-c,fr-c,ru-c}.js`（分页/分组/未安装提示等键）、`wwwroot/style.css`（分页器/分组样式、`.vn-group` flex 修复）。
- **发布**：wwwroot 已重新部署到 `189.24.77.6:8099`；桌面壳重新发布并归档到 `D:\Users\LHJ20\Desktop\MChub 历代版本\`（`MChubWeb v6.3.exe`，由 `_setup\publish-release.ps1 -Publish` 完成，脚本同时归档旧版 v6.2 并更新 `versions.json`）。

## 11. GitHub 发布流程（2026-12-20 晚，用户要求：每次改动都上传源码并创建发行版）

- 仓库：<https://github.com/md3team/mchub>（Private，`main` 分支）；发行版页面：<https://github.com/md3team/mchub/releases>
- 每次完成改动后的固定流程：
  1. 本地验证（构建 / 单测 / 实机启动）；
  2. 更新本文档（追加版本小节）；
  3. 递增 `backend/MChub.Server/wwwroot/js/core.js` 的 `APP_VERSION`；
  4. `powershell -NoProfile -ExecutionPolicy Bypass -File _setup\publish-release.ps1 -Publish`（本机归档 + 发布桌面壳）；
  5. `powershell -NoProfile -ExecutionPolicy Bypass -File _setup\deploy-wwwroot.ps1`（部署前端；后端按第 7 节服务器步骤）；
  6. `powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "vX.Y: 改动摘要"`（`git add -A` → commit → push `main` → 打标签 = `APP_VERSION` → 创建/更新 GitHub Release → 上传 `MChubWeb vX.Y.exe` 与需求文档 PDF）。
- `AGENTS.md`：给后续维护者 / AI Agent 的发布约定与代码约定。
- 仓库内容：源码（`src/`、`backend/`、`tests/`、`tools/`、`docs/`）+ `README.md` + `AGENTS.md` + 项目文件；`.gitignore` 排除构建产物（`bin/`、`obj/`、`dist/`、`publish/`）、本地运行数据（`mchub/`、`minecraft/`、`MD3/`）、`_setup/`、`*.db*`、`*.log`。
- token 安全：GitHub token 仅存于本机 `_setup\github.local.json`（已被 `.gitignore` 忽略）与 `%USERPROFILE%\.git-credentials`（`credential.helper store`），不进入仓库、脚本或文档；git 使用 MinGit 2.56.1（`_setup\git\cmd\git.exe`），来源为 npmmirror 镜像（直连 GitHub 下载极慢）。
- 本机历代版本归档：`D:\Users\LHJ20\Desktop\MChub 历代版本\`（自 v6.2 起，包含 v6.2 / v6.3）。
- **v6.3 发布结果（2026-12-21）**：`main` 分支首发提交 `a1164a2`（139 个源码/文档文件，已排除构建产物与本地数据；随后为交付说明与发布脚本的少量同步提交，以 `git log` 为准）；标签 `v6.3` 指向最新 `main`；Release <https://github.com/md3team/mchub/releases/tag/v6.3>，资产：`MChubWeb.v6.3.exe`（124,598,729 bytes）、`MChub.v5.0.pdf`（1,016,561 bytes）、`MChub.v5.4.pdf`（7,873,942 bytes）。首次 push 因账号 `lhj1234-al` 仅有 pull 权限被 GitHub 403 拒绝；组织为账号开通 Write/Admin 后重试成功。
- 注意事项：GitHub Release 资产名中的空格会被平台替换成点号（如 `MChubWeb.v6.3.exe`）；推送时若 `git` 使用 MinGit 自带的 git-credential-manager 会挂起，需保证 `credential.helper` 为 `store`（凭据在 `%USERPROFILE%\.git-credentials`）；经本机 Steam++ 加速器的 hosts 映射（github 域名 → 127.0.0.1）时需 `http.schannelCheckRevoke=false`（已写入仓库本地 git 配置）。

## 12. v6.4 更新（2026-12-22）：锁定 MChub 官方服务器

按用户要求「让 MChub 只能连接我们的服务器」：客户端（Web 前端 + WebView2 桌面壳）不再允许连接任何非官方服务器，普通用户无任何入口修改服务器地址。

- **锁定目标**：官方服务器 `http://189.24.77.6:8099`（桌面壳 `ServerConfig.OfficialOrigin` 与前端 `LOCKED_BASE` 一致）。
- **前端（`backend/MChub.Server/wwwroot/`）**：
  - `js/core.js`：新增 `LOCKED_BASE`（优先 `location.origin`，非 http(s) 时回退官方地址）；`getBase()` 恒返回官方地址；`setBase()` 忽略参数、清除 `localStorage["mchub.base"]`；`apiUrl(path)` 恒返回同源相对路径；启动时清除旧的 `mchub.base` 覆盖；`APP_VERSION = "v6.4"`。
  - `js/app.js`：登录浮层的「服务器地址」输入框替换为只读展示 `#auth-base-fixed`（带绿点状态与说明文字），提交时不再调用 `setBase`。
  - 四语词典：`i18n.js` 中文、`lang/en-a.js`、`lang/fr-a.js`、`lang/ru-a.js` 新增 `login.baseHint`（「已锁定为 MChub 官方服务器，无法修改。」及译文）；删除 `login.basePlaceholder`；`err.network` 文案改为不提示检查服务器地址。
  - `style.css`：追加 `.auth-server-fixed` 只读服务器展示样式。
- **桌面壳（`src/MChub.Desktop/`）**：
  - `ServerConfig.cs`：新增 `OfficialOrigin` / `OfficialServerUrl` / `IsOfficialUri(Uri)`；`ServerUrl` 的 setter 忽略任何外部写入（旧 `config.json` 中的自定义 ServerUrl 在加载时被忽略，保存时写回官方）；`HomeUri()` 固定返回官方地址。
  - `MainForm.cs`：`NavigationStarting` 拦截一切非官方来源的导航（仅放行官方源与 `about:blank`）；`NewWindowRequested` 中官方链接在应用内打开、其它 http(s) 链接交给系统浏览器、其它 scheme 忽略；`NavigateTo` 仅允许官方源；删除 `ChangeServerAddress()` 方法；删除仅用于服务器地址修改的 `PromptForm.cs`。
- **发布脚本**：`_setup\publish-release.ps1` 兼容当前归档目录名（桌面 `MChub` 文件夹，内含 `versions.json` 时直接作为归档目录；否则回退新建 `MChub 历代版本`）；`-Publish` 停止壳后清理残留的 `msedgewebview2.exe`（命令行含 `MChubDesktop`）进程，避免强制结束壳后新壳白屏/停在 about:blank。
- **构建与部署**：`dotnet build src/MChub.Desktop/MChub.Desktop.csproj -c Release` 0 错误（仅既有 WindowsBase MSB3277 警告）；`node --check` 校验全部改动的 JS 通过；`_setup\deploy-wwwroot.ps1` 已部署到 `189.24.77.6:8099`（公网 `core.js` 已是 v6.4）；`_setup\publish-release.ps1 -Publish` 已发布并归档 `MChubWeb v6.4.exe`（124,598,729 字节，sha256 `ab894a51a33bf711c4193af076742057be412ee3582ecbc0d8f0dd2a72f69994`）。
- **验证（桌面壳实测）**：
  - 把 `%LOCALAPPDATA%\MChubDesktop\config.json` 的 `ServerUrl` 篡改为 `http://127.0.0.1:9/` 后启动新壳：壳内 `location.origin` 与 `MC.getBase()` 仍为 `http://189.24.77.6:8099`，CDP 页面目标为官方地址，窗口标题「MChub · 启动」；关闭后 `config.json` 已被写回 `"ServerUrl": "http://189.24.77.6:8099/"`。
  - `MC.setBase("http://evil.example/")` 返回官方地址，`localStorage.mchub.base` 保持为空；预先写入 `localStorage["mchub.base"]="http://evil.example"` 后刷新页面 → 值被清除，`MC.getBase()` 仍为官方地址。
  - 在壳内 `location.href="http://example.com/"` 被拦截，3 秒后 CDP 目标仍为 `http://189.24.77.6:8099/`；同源 `#/download/vanilla` 跳转正常（标题变为「MChub · 原版游戏」）。
  - 登录浮层截图：`_setup/v6.4-login-locked.png`（只读服务器 `http://189.24.77.6:8099` +「已锁定为 MChub 官方服务器，无法修改。」）；用测试账号 `deploy1@test.com` 在锁定地址下登录成功（`_setup/v6.4-loggedin.png`，侧栏显示 deploy1）；随后已退出登录。
  - 截图：`_setup/v6.4-login-locked.png`、`_setup/v6.4-loggedin.png`、`_setup/v6.4-final-desktop.png`（正常重启后 v6.4 启动页）。
- **改动文件**：`wwwroot/js/core.js`、`wwwroot/js/app.js`、`wwwroot/js/i18n.js`、`wwwroot/js/lang/{en-a,fr-a,ru-a}.js`、`wwwroot/style.css`、`src/MChub.Desktop/MainForm.cs`、`src/MChub.Desktop/ServerConfig.cs`、`src/MChub.Desktop/PromptForm.cs`（删除）、本交付说明。
- **未改动**：`LocalBridge.cs`（桥命令不涉及服务器地址）、后端 API、`MC.setBase` 导出名仍保留（兼容旧调用，但行为为锁定）。
- **归档位置更正**：历代版本归档目录现为 `D:\Users\LHJ20\Desktop\MChub`（即 `D:\Users\LHJ20\Desktop\mchub`，含 `MChubWeb v6.2.exe`、`MChubWeb v6.3.exe`、`MChubWeb v6.4.exe`、`README.txt`、`versions.json`）；本文第 9 节写的 `MChub 历代版本` 已改为兼容回退名。
- **GitHub 发布结果（2026-12-22）**：`main` 提交 `8080ab2`（锁定官方服务器 + 后端文档）与 `90f5bbc`（发布脚本修复：上传运行中 exe 先复制到临时文件、恢复脚本 UTF-8 BOM）；标签 `v6.4` 指向最新 `main`；Release <https://github.com/md3team/mchub/releases/tag/v6.4>，资产：`MChubWeb.v6.4.exe`（124,598,729 bytes）、`MChub.v5.0.pdf`（1,016,561 bytes）、`MChub.v5.4.pdf`（7,873,942 bytes）。其余归档文件：`D:\Users\LHJ20\Desktop\MChub\MChubWeb v6.4.exe` 与 `versions.json`。
- **说明**：`_setup\publish-release.ps1` 修改后需保持 UTF-8 BOM（Windows PowerShell 5.1 读取含中文的无 BOM 脚本会乱码报语法错误）；`tools\publish-github.ps1` 同理，已恢复 BOM。
---

## 13. v7.0 原生桌面版（2026-12-25）：全部界面改为 WinForms 原生，并修复 GitHub Issues #1/#2/#4/#5

用户指令：GitHub Issues（<https://github.com/md3team/mchub/issues>，#3 家长控制暂不做）经 5 轮提问确认方案后，用户明确「软件不要网页内嵌套！」，项目从 WebView2 壳 + Web 前端整体切换为 **纯 WinForms 原生客户端**。

### 13.1 架构变化
- 新增 src/MChub.App/（程序集名 MChub，
et11.0-windows WinForms，ProjectReference MChub.Core；输出 MChub.exe，自包含单文件约 115.5 MB）。入口 Program.cs；MainForm.cs（无边框单窗口 + 自绘顶栏 + 自绘侧栏 + 页面路由缓存）；BridgeService.cs（由 src/MChub.Desktop/LocalBridge.cs 移植，与 WebView2 解耦，事件经 BridgeClient 派发）；BridgeClient.cs、AppState.cs（本地存储 / 账号 / 设置 / 收藏 / 整合包历史 / 每日登录经验 / 离线头像）、ApiClient、I18n.cs、Theme.cs（12 套主题色，蓝白为默认；5 张背景预设）、Ui.cs（自绘控件库）、AvatarPainter.cs、WidgetStore.cs（%LOCALAPPDATA%\MChubDesktop\widgets.json）、ShellParts.cs（TopBar/NavSidebar/ToastPanel/ConfirmDialog/InputDialog）、Pages/（StartPage、VanillaPage、VersionsPage、StorePage、RoomsPage、FriendsPage、ChannelPages、SettingsPage、ProfilePage、AboutPage、LoginDialog）。
- 四语词典由前端 i18n.js + lang/*.js 抽取为 src/MChub.App/Resources/lang/{zh-CN,en-GB,en-US,ru,fr}.json（866 个原始键，v7.0 增补至约 1002 个键；非中文语言缺失键回退 zh-CN）。
- 原生桌面壳默认 ServerUrl = http://189.24.77.6:8099/（沿用 v6.4 官方锁定逻辑，ServerConfig.cs 复制进 MChub.App）。
- Web 版下线：后端只保留 API，/ 返回纯文本「MChub 原生客户端专用服务」；wwwroot 仅保留 avatars/、offline-avatars/ 头像目录，网页前端静态文件不再对外提供。

### 13.2 后端（v7.0）改动
- 新增：Services/AdminConfig.cs（管理员用户名 LuHongJian、Kuaite_15、HcYOYO，大小写不敏感）；Services/DailyExp.cs（每日首次登录经验：普通 +10、Support +15，User.LastExpGrantDate 按自然日防重复；登录/刷新/GET /api/me 触发）；Services/ImageDataHelper.cs（dataURL 图片解码与校验）；Endpoints/ProfileEndpoints.cs（GET/POST/DELETE /api/me/offline-avatars[/{name}]、GET /api/users/{username} 公开主页）；Endpoints/AdminEndpoints.cs（GET/POST/PUT/DELETE /api/admin/terms[/{id}]，管理员 401/403 校验；标语新增/编辑/删除，tag = ""|"religion"|"folk"，weight 1..100，active）。
- 修改：Entities.cs（User.LastExpGrantDate、Term.Tag、新实体 OfflineAvatar）；AppDbContext.cs；SchemaMigrator.cs（SQLite/PostgreSQL 兼容迁移：LastExpGrantDate、Terms.Tag、OfflineAvatars 表）；Contracts.cs（UserDto + CreatedAt/IsAdmin、SettingsDto.ShowReligionTerms、TermDto + Tag/Weight/Active、AdminTermRequest、OfflineAvatarRequest/Dto、PublicProfileDto）；AuthEndpoints.cs（登录/刷新发经验）；MeEndpoints.cs（showReligionTerms 设置读写）；TermEndpoints.cs（/api/terms/random 支持 includeReligion，/api/terms 过滤宗教/民俗类；TermDto 带 tag 等）；Program.cs（根路径提示文案、移除 UseDefaultFiles、映射新端点）。
- 数据：3 个管理员账号通过 POST /api/auth/register 创建（凭据存 _setup\admin-accounts.txt，不入库；邮箱 <用户名小写>@mchub.local）；v7.0 部署到服务器 /opt/mchub（publish-linux 自包含 → tar → Posh-SSH 解压 → chmod +x → systemctl restart mchub-api），/api/health 200、根路径 200 纯文本、/api/admin/terms 对三名管理员 200、匿名 401、/api/users/LuHongJian 200、/api/terms/random 200。

### 13.3 问题修复（Issues #1 #2 #4 #5）
- **#1 离线账号默认头像**：移除固定 Steve SVG；原生版 AvatarPainter.DrawOfflineFace 按离线用户名哈希稳定生成像素脸（同名同脸）；设置 → 账号管理 → 「Minecraft 账号」卡片可改离线用户名、更换离线头像（选择本地图片，自动裁剪缩放 256×256 PNG 存 %LOCALAPPDATA%\MChubDesktop\offline-avatars\）、恢复默认头像。
- **#2 去掉底部状态栏 + 个人主页**：原生版无 #statusbar 状态栏（v6.x 的 statusbar 及其内容不再存在）；新建独立「个人主页」页：GET /api/users/{username} 公开资料（头像、用户名、Lv. 等级、经验值、注册时间、Support 徽章、个性签名；自己看自己时可改头像/签名，签名仍仅 Support 可修改）；入口：启动页左下角账号菜单「个人主页」、侧栏账号菜单「个人主页」、个人主页页内「输入用户名查看主页」/「看自己的主页」。
- **#4 宗教/民俗标语开关**：Terms.Tag 标注「宗教/民俗」（管理员可维护）；GET /api/terms/random 默认不返回 tag=religion/folk 的标语；设置 → 标语管理 新增独立开关「显示宗教/民俗类标语」（默认关，随账号设置同步 showReligionTerms）；管理员可见「标语管理」区（新增/编辑/删除/标注标签）。
- **#5 小组件去掉标题栏**：原生启动页小组件卡片不再显示常驻标题栏；悬停时右上角浮出「置顶 / 移除」小按钮，按住卡片拖动，右下角可缩放；标题/描述显示在卡片内容中（时钟/日期/收藏/整合包/社区新闻）。支持「+ 添加组件」「重置」，布局持久化。
- 每日登录经验：普通 +10 EXP / Support +15 EXP，每日首次登录自动到账；不做升级公式和进度条（按用户确认）。
- 原生版功能：启动页（自定义小组件画布 + 账号区 + 版本选择/版本管理 + 启动/下载按钮）、下载（原版游戏按主版本分组展开 + 分类筛选/搜索/刷新、版本管理、光影包、整合包、MOD/数据包，含分页/跳页/刷新/未安装版本可直接下载）、联机房间、邮箱/贴吧（占位）、好友与私聊（已登录时可用）、交友广场（占位）、设置 13 项、关于页、登录/注册（锁定官方服务器地址）。

### 13.4 验证（2026-12-25 本机）
- 编译：dotnet build src/MChub.App/MChub.App.csproj -c Release → 0 错误；dotnet publish ... -r win-x64 --self-contained true -p:PublishSingleFile=true → dist\MChub\MChub.exe（115,529,834 bytes）。后端 Release 构建 0 错误 0 警告。
- 原生界面实测（截图存 _setup/v7-*.png）：启动页（时钟/日期小组件、账号行、版本选择、启动按钮）、版本管理、原版游戏（分组 26.4/1.21/1.20…，展开 1.21 显示 58 个版本）、光影包（共 1150 条，24 卡片/页）、联机房间（未登录提示）、好友与私聊（登录前后）、邮箱/贴吧/交友广场占位页、设置·账号管理（13 项分类 + 离线账号卡片）、设置·关于、登录对话框（锁定服务器地址只读）、个人主页（deploy1，经验值 10 EXP，随机像素头像）。
- 登录联调：POST /api/auth/login 200；原生登录对话框填 deploy1@test.com / Passw0rd! 登录成功，侧栏显示账号，GET /api/me 经验值 +10。

### 13.5 发布与归档
- 归档：D:\Users\LHJ20\Desktop\mchub\MChub v7.0.exe（115,529,834 bytes，sha256 bb06278b4a5dec9bcc6c13ca352603f7a89d9953ac8caafd53805d55e389a459）；versions.json 记录 v6.2/6.3/6.4/7.0；旧 MChubWeb v6.2/6.3/6.4.exe 保留。安装位 G:\mchub\mchub\MChub.exe；桌面快捷方式 MChub.lnk → G:\mchub\mchub\MChub.exe。
- _setup/publish-release.ps1 与 tools/publish-github.ps1 已适配 v7.0（MChub.exe / MChub.App / 资产名 MChub.v7.0.exe）。
- **GitHub 发布结果（2026-12-25）**：`main` 提交 `e2ce26c`（v7.0 原生版全部源码）；标签 `v7.0`；Release <https://github.com/md3team/mchub/releases/tag/v7.0>，资产：`MChub.v7.0.exe`（115,529,834 bytes）、`MChub.v5.0.pdf`（1,016,561 bytes）、`MChub.v5.4.pdf`（7,873,942 bytes）。说明：发布脚本按 `wwwroot/js/core.js` 的 `APP_VERSION` 取 tag；v7.0 首次执行时因 `APP_VERSION` 仍为 v6.4 误改了 v6.4 标签/资产，已还原 v6.4 标签至 `cd5c4ed`、删除误传的 `MChub.v6.4.exe` 并恢复 v6.4 Release 说明；随后把 `APP_VERSION` 同步为 `v7.0`（原生版版本号写在 `MainForm.AppVersion`）。
---

## 14. v7.1（2026-12-26）：窗口控制按钮顺序调整

- 按用户要求把最小化与关闭按钮位置互换：顶栏右上角从左到右改为 **最小化 — 最大化/还原 — 关闭**（原为 关闭 — 最大化 — 最小化）；关闭按钮悬停红色高亮与白色图标同步移到最右按钮。
- 改动：src/MChub.App/ShellParts.cs 的 TopBar.BtnRect 注释、OnMouseUp 点击分发（1=最小化、2=最大化、3=关闭）、OnPaint 的悬停底色/前景色/图标映射。
- 版本号升至 v7.1：MainForm.AppVersion、ShellParts.TopBar.Version 默认值、AboutPage/SettingsPage 关于文案、MChub.App.csproj（7.1.0）、backend/MChub.Server/wwwroot/js/core.js 的 APP_VERSION（发布脚本据此取 tag）。
- 验证：dotnet build 0 错误；_setup/publish-release.ps1 -Publish 发布 dist\MChub\MChub.exe → G:\mchub\mchub\MChub.exe（115,529,834 bytes，sha256 f0242d38be336b6d…），归档 D:\Users\LHJ20\Desktop\mchub\MChub v7.1.exe，versions.json 记录 v7.1 为当前安装版；重启客户端后截图 _setup/v7.1-topbar.png 确认右上角为「— □ ×」。
- **GitHub 发布结果（2026-12-26）**：`main` 提交 `4e55fb7`；标签 `v7.1`；Release <https://github.com/md3team/mchub/releases/tag/v7.1>，资产：`MChub.v7.1.exe`（115,529,834 bytes）、`MChub.v5.0.pdf`、`MChub.v5.4.pdf`。

---

## 15. v7.2（2026-12-26）：管理员管理站 + 客户端邮箱公告/通知

- 管理站地址：https://189.24.77.6:8100/admin/（自签 10 年证书，SAN=IP:189.24.77.6，首次访问在浏览器确认继续）；仅管理员可登录（非管理员 403；登录失败限流：同一 IP 连续 10 次失败锁 15 分钟）。3 个管理员账号（LuHongJian / Kuaite_15 / HcYOYO，邮箱为 <用户名小写>@mchub.local，密码为随机强密码）只记录在内部文件 _setup/admin-accounts.txt，**不写入仓库**。管理站前端代码在 backend/MChub.Server/admin/（index.html / admin.css / admin.js），蓝白风、仅中文。
- 后端新增：Services/AccountGuard.cs、Services/AdminLoginLimiter.cs、AdminContracts.cs、Endpoints/AdminConsoleEndpoints.cs（管理站登录、用户列表/详情/搜索、封禁/解封、禁言/解除、Support 手动开通/取消（限时）、等级/经验调整、重置密码（随机 12 位）、软删除/恢复、好友列表查看、操作日志、举报处理（含封禁/禁言/通知举报人）、标语投稿审核通过/拒绝、房间列表/强制关闭、管理端隐藏分查看、审计日志）、Endpoints/AdminScoreEndpoints.cs（管理员加/减分、设定目标分数、调整记录）、Endpoints/AdminNotifyEndpoints.cs（Support 兑换码生成/列表/作废、系统公告发布/删除、用户通知列表/标为已读/全部已读、公开公告列表）。
- 数据与安全：JWT 增加 tv（TokenVersion）；封禁/软删除/改密/重置密码后旧会话立即失效（中间件校验 TokenVersion、封禁、软删除）；禁言拦私聊与好友请求；隐藏分调整记录与审计日志入库；Support 到期自动失效，旧固定兑换码 mchub-md3-support 作废，只认新兑换码（一次性、可设兑换截止与 Support 时长）；SchemaMigrator 自动迁移新列/新表（Users 增 TokenVersion/IsBanned/BannedUntil/BanReason/IsMuted/MutedUntil/MuteReason/DeletedAt/SupportExpiresAt；新增 AdminAuditLogs / HiddenScoreAdjustments / SupportCodes / AppNotifications / Announcements 表；Reports/TermSubmissions/Rooms 增处理字段）。
- 部署：管理站 8100 HTTPS（Kestrel 用 X509Certificate2.CreateFromPemFile(...).Export(Pkcs12) 后 UseHttps(cert)；Admin:Port/Admin:CertPath/Admin:KeyPath 可配置）；8099 继续只提供客户端 API + 根路径「MChub 原生客户端专用服务」，/admin 在 8099 返回 404；/admin/ 在 8100 返回管理页。服务器证书位于 /opt/mchub/certs/admin-console.crt|key（自签）；ufw 放行 8100/tcp。
- 客户端（v7.2）：邮箱页改为真实「系统公告 + 我的通知」：GET /api/announcements（items）与 GET /api/notifications；支持「标为已读」「全部标为已读」，侧栏邮箱项显示未读小圆点（src/MChub.App/Pages/ChannelPages.cs）。版本号升至 v7.2（MainForm.AppVersion、ShellParts、AboutPage、SettingsPage、core.js APP_VERSION）。
- 验证：本地 dotnet build 0 错误；_setup/deploy-v72.ps1 部署后 systemd mchub-api active、/api/health 200、根路径 200、8099 与 8100 均在监听；_setup/admin-api-test.py 63 项断言 55 PASS，其余 9 项为测试脚本断言口径问题（撤销码取错列表、设定分数 160 超上限 0~150、+15 在 150 封顶、201 被当失败、测试用户本身有两条通知所以未读为 1 等），产品行为核对符合设计；测试数据已清理并重启服务解除限流。
- 客户端联调：v7.2 壳登录 deploy1 成功 → 邮箱页显示管理站发布的公告「MChub 原生版 v7.2 上线公告」（期间修复 ChannelPages.cs:69 公告 {items} 解析问题）；重新发布 G:\mchub\mchub\MChub.exe（115,542,122 bytes，sha256 4c6979ae4a3bfb159fb91fe73dc468048bb3d7738a5317932b2d8f6b54899292），归档 D:\Users\LHJ20\Desktop\MChub\MChub v7.2.exe，versions.json 已更新。
- **GitHub 发布结果（2026-12-26）**：main 提交 8457c3e（v7.2：管理员管理站 + 客户端邮箱公告通知，28 files changed，+4156/-30）；标签 v7.2（指向 8457c3e）；Release <https://github.com/md3team/mchub/releases/tag/v7.2>，资产：MChub.v7.2.exe（115,542,122 bytes）、MChub.v5.0.pdf、MChub.v5.4.pdf。

---

## 16. v8.0.0（2026-12-27）：阶段一 —— S1 收尾 + 处罚与合规 + 社交基础

> 背景：用户要求「做 MChub 开发计划 2 的第二阶段开发」（m10072：「对我提问，直到完全理解意思并进行开发」）。经 3 轮问答确认：按三阶段推进（阶段一 = S1 收尾 + 处罚与合规 + 社交基础；阶段二 = 成长与玩法 + 联机与叠加页；阶段三 = 后台与多端），四段式版本号，本轮阶段一发布 **v8.0.0**，#3 家长控制暂不做，公开群/站内邮箱/群组/真 P2P/真叠加层/贴吧+MC 新闻/TOTP 等按确认结论分批落地（P1/P2 细则下一轮再问）。

### 16.1 S1 收尾
- Issue 台账：#1、#2、#4、#5 在 GitHub 留言并关闭（已在 v7.0–v7.2 实现）；#3 家长控制留 open 并注明「待细化方案后开发」；#6 已关闭。
- README 重写为 v8.0.0 原生架构（WinForms 原生客户端 + ASP.NET Core 后端 + 独立管理站；构建/发布/部署命令；v6.3 WebView2 描述移除）。
- 版本号：`core.js` APP_VERSION、`MainForm.AppVersion`、`ShellParts`、`AboutPage`、`SettingsPage` 统一为 `v8.0.0`（四段式）；发布脚本继续读 `wwwroot/js/core.js` 的 APP_VERSION。
- NeoForge 安装源：`NeoForgeInstaller` 官方 maven 失败时自动回退镜像源（官方 + 镜像双源）。
- 管理站来源 IP 白名单：`/opt/mchub/admin-allowlist.json`（`{"items":["1.2.3.4"],"enabled":true}`；文件不存在/空列表时不启用）；管理站「安全 · IP 白名单」页签可增删并保存（`/api/admin/allowlist`），管理员登录、审计日志记录客户端 IP。
- 服务端数据库定时备份：`/opt/mchub/backup-db.sh`（sqlite3 在线 backup + gzip，保留 14 份）+ root crontab `0 4 * * *` 每日自动执行；备份目录 `/opt/mchub/backups/`。

### 16.2 处罚与合规（后端）
- 新表/字段（Entities / AppDbContext / SchemaMigrator，SQLite/PostgreSQL 双迁移）：
  - `Users` 增加 `Uid`（注册递增，唯一展示号）、`Nickname`（可改昵称，2–16 字，全局唯一不区分大小写，30 天限改 1 次）、`NicknameChangedAt`、`OnlineRestricted`/`OnlineRestrictedAt`/`OnlineRestrictedReason`、`RulesAcceptedVersion`/`RulesAcceptedAt`、`LastIp`、`IsSystem`、`OnlineStatus`/`OnlineStatusAt`。
  - `ChatMessages.IsDeleted`；`Reports` 增加 `MessageId`/`MessageKind`/`MessageText`/`GroupId`。
  - 新表：`Punishments`、`IpBans`、`OverseasStrikes`、`ChatGroups`、`GroupMembers`、`GroupMessages`、`MailMessages`。
  - `SchemaMigrator.BackfillV8`：旧用户按注册时间补 `Uid` 1..N、`Nickname = Username`、`LastIp = RegisterIp`；创建系统账号「MD3官方」（Uid 0，`md3-0@mchub.local`）与「交友广场」全员群（全员默认加入、免打扰，群主 MD3官方）。
- 新服务：`GeoIp`（ip2region 离线库 `Data/ip2region_v4.xdb` 11MB，内网/回环豁免）、`LegalContent`（《MD3 MChub 社区规则》《MD3 MChub 隐私协议》2026-12-26 版）、`Compliance`（A/B/C/D 四级处罚：A 永久封号+留档，B 停用在线功能（加好友除外）累计 2 次自动升 A，C 临时禁言 1/7/30 天/永久，D 警告累计 3 次自动转 C（默认 1 天）；撤销处罚后重算状态；IP 封禁自动触发（同 IP 关联账号 2 个 A 或 3 个 B；短时请求过多临时封 15 分钟）；境外 IP 三振（1 次警告 → 2 次停用在线功能 → 3 次 A 类封号并封 IP）；系统审计）、`OfficialAccount`、`AccountDeletion`（清除数据 / 永久注销两种）、`IpRateLimiter`（公开 API 200 次/分钟/IP）。
- 新端点：`/api/legal`、`/api/me/rules/accept`、`/api/me/punishments`、`/api/me/nickname`、`/api/me/online-status`、`/api/me/delete`、`/api/users/find`、`/api/groups*`（列表/详情/创建/加入/退出/解散/成员/角色/禁言/解除/转让/公告/群聊/已读/免打扰）、`/api/mail*`（收件箱/发件箱/未读/发信/已读/全部已读/删除）、`/api/reports/message`、`/api/admin/punishments`（处罚/撤销）、`/api/admin/ip-bans`、`/api/admin/official-mail`（申诉邮件列表/回复）、`/api/admin/users/{id}/notify`、`/api/admin/allowlist`。
- 改动：`AuthEndpoints`（注册分配 Uid/昵称、登录校验封禁/注销/在线限制、记录 LastIp、境外判定、规则同意、`/api/me` 返回新字段）、`ProfileEndpoints`（按 UID/用户名/昵称查主页、六态在线状态）、`SocialEndpoints`（在线状态、消息发送前在线功能停用检查、举报消息）、`AdminConsoleEndpoints`（用户搜索支持 UID/昵称、处罚/IP 封禁/申诉邮件/删消息等）、`Program.cs`（公开端口限流、IP 记录、允许名单中间件）。
- 管理站前端（`admin/admin.js`、`admin/index.html`）：新增「处罚与合规」页签（处罚/撤销、IP 封禁增删、官方邮箱申诉回复、用户站内通知、举报处理勾选「同时删除违规消息」）、「安全 · IP 白名单」页签、用户详情显示 UID/昵称/在线限制/处罚记录。

### 16.3 社交基础（客户端 v8.0.0）
- 侧栏「游戏频道」改为：邮箱 / 贴吧 / 社交 / MC 新闻（`ShellParts.NavSidebar`；贴吧、MC 新闻为占位页，P2 实装）。
- 账号与规则：`AuthUser` 增加 Uid/Nickname/OnlineRestricted/IsMuted/RulesAccepted；启动页底部显示「昵称 #UID」；登录后若未同意当前版本规则 → 弹出 `RulesDialog`（社区规则 + 隐私协议 两个页签，必须勾选「我已阅读并同意」后「同意并继续」）；拒绝则退出登录；设置页与账号菜单提供「查看社区规则与隐私协议」。
- 在线状态：`AppState.ReportOnlineStatusAsync()` 每 35s 上报（游戏运行中 → single，否则空），服务端 30 分钟内显示 single/multi/lan/minigame，5 分钟内 online，否则 offline；好友列表与个人主页显示。
- 个人主页（ProfilePage）：按 UID / 用户名 / 昵称搜索；展示 昵称、@用户名、#UID、等级/经验、Support、注册时间、签名、在线状态。
- 设置页（SettingsPage）：账号卡显示 `昵称 #UID Lv`；新增「昵称与 UID」卡（保存昵称 → POST /api/me/nickname → 刷新资料）、「注销账号」卡（清除所有数据 / 永久注销，二次确认 + 密码验证）；修复账号卡头部与注销卡布局。
- 新 `Pages/MailPage.cs`：完整站内邮箱 —— 收件箱 / 发件箱 / 写邮件 / 系统公告与通知 四个页签；显示我的邮箱 `md3-<UID>@mchub.local` 与官方地址 `md3-0@mchub.local`；发信（给 UID / `md3-N@mchub.local` / 官方）、回复、标为已读、全部已读、删除；公告与通知页签含未读数。
- `Pages/FriendsPage.cs`：保留好友与私聊，新增「群组」页签 —— 我的群组 / 发现公开群 / 创建群组 / 刷新；群详情（成员、身份、免打扰开关、群公告、群主/管理员管理：设管理员、禁言、踢人、转让、解散）；群聊消息发送与轮询；群聊发送「【我 #1】12-27 00:14 大家好，这是 deploy1 从 MChub v8.0.0 群聊发的第一条消息。」已实测显示。
- 私聊消息/群聊消息支持举报（`/api/reports/message`）；被禁言时拦截发言并提示；在线功能停用时拦截发消息但允许加好友。
- `ChannelPages.cs` 重写：贴吧 / 交友广场（占位） / MC 新闻（占位）。

### 16.4 部署与验证
- 部署：`_setup/deploy-v80.ps1`（上传 `_setup/mchub-v80.tar`、`backup-db.sh` → `/tmp`；生成/沿用证书；升级前 sqlite3 备份；systemctl stop → 覆盖 `/opt/mchub`（含 admin、data/ip2region_v4.xdb）→ 清理旧 wwwroot 静态 → start → 健康检查 8099/8100 → 安装备份定时任务）。
- 首次部署时 `BackfillV8` 中 `db.Users.Select(u => u.Uid).DefaultIfEmpty(0).Max()` 无法翻译成 SQL（被 try/catch 吞掉，导致 Uid/Nickname 未回填）→ 改为 `(int?)u.Uid` 可空 Max + `?? 0`；清理 2 个旧测试账号后重新部署，回填成功：7 个旧用户 Uid 1..7、MD3官方 Uid 0（IsSystem）、交友广场群成员 8（群主 MD3官方）。
- 线上核对：8099 与 8100 监听正常；`/api/legal`、`/api/me`、`/api/groups`、`/api/mail`、`/api/admin/allowlist` 等返回正确；`/opt/mchub/backups/` 有升级前备份与首次定时备份（gz ~20KB）。
- 自动化验证：`dotnet build` 0 错误；`dotnet test` 96 通过；本地干净库（`ConnectionStrings__Default=Data Source=G:\mchub\_setup\v8test.db`，端口 5090）运行 `_setup/v8-api-test.py` **81/81 PASS**（覆盖：健康检查/规则文本/注册 UID 递增+默认昵称/规则同意/改名唯一性与 30 天限制/搜索 UID·昵称/公开主页/交友广场全员群/群创建/站内邮箱收发已读回复官方信/好友请求按 UID/在线状态/私聊与举报/管理员登录与用户详情/处罚与撤销/自动升级 B→A/D→C/封禁与登录限制/在线功能停用/举报删消息/IP 封禁增删查/官方邮件回复/审计日志/自注销）。
- 真机验证（G:\mchub\mchub\MChub.exe，v8.0.0）：规则弹窗（未同意时）→ 勾选同意 → 启动页（deploy1 #1，v8.0.0）；邮箱页（收件箱空态、系统公告与通知：v7.2 上线公告）；社交页 → 群组 → 进入交友广场（8 人、群主 MD3官方 #0）→ 发送群聊消息成功并显示；设置页（账号卡 `deploy1 #1 Lv.1`、昵称与 UID、社区规则入口、注销账号）正常。
- 桌面壳发布：`_setup/publish-release.ps1 -Publish` → `G:\mchub\mchub\MChub.exe` 115,612,778 bytes，sha256 `fa9f6270ed0d…`；归档 `D:\Users\LHJ20\Desktop\MChub\MChub v8.0.0.exe`（含时间戳副本）与 `versions.json` 更新；重启后 v8.0.0 正常运行。

### 16.5 GitHub 发布结果（2026-12-27）
- main 提交 `4bad9a2`（36 files changed，+5910 / -349）；标签 `v8.0.0`；Release <https://github.com/md3team/mchub/releases/tag/v8.0.0>，资产：`MChub.v8.0.0.exe`（115,612,778 bytes）、`MChub.v5.0.pdf`、`MChub.v5.4.pdf`。
- Issue 台账：#1、#2、#4、#5 已留言并关闭；#3（家长控制）已留言说明待细化需求，保持 open。
- 归档：`D:\Users\LHJ20\Desktop\MChub\` 含 `MChub v8.0.0.exe`（及时间戳副本）、v7.0/v7.1/v7.2 与 MChubWeb v6.2/v6.3/v6.4、versions.json。

## 17. v9.0.0（2026-12-27）：阶段二 —— 成长与玩法 + 联机与叠加页；修复 Issue #8 / #9

### 17.1 Issue 修复
- **#8 无法登录账号**：后端 `AuthEndpoints.cs` 登录失败原先返回空 body 的 401（`Results.Unauthorized()`），客户端 `AppState` 对空 401 回落 `err.unauthorized`「登录状态已失效，请重新登录。」，误导用户（截图中邮箱还误输入了空格 `kuaite 15@mchub.local`）。修复：登录失败改为 `401 {"error":"邮箱或密码不正确。请检查邮箱拼写与密码（管理员邮箱为 用户名@mchub.local）。"}`；刷新令牌失效返回「登录已过期，请重新登录。」/「登录状态已失效，请重新登录。」。已在线上验证：错误密码返回 401 + 上述错误体，正确账号登录正常。
- **#9 画面模糊**：根因一是客户端使用 `DpiUnaware`（125%/150% 缩放下 Windows 位图拉伸），根因二是窗口变窄后页面未按新宽度重排导致右侧裁切。修复：`Program.cs` 改为 `HighDpiMode.PerMonitorV2`，`MChub.App.csproj` 的 `ApplicationHighDpiMode=PerMonitorV2`；`MainForm` 按 `DeviceDpi/96` 放大窗口默认/保存尺寸（保存时再除回逻辑尺寸），`PageBase.OnResize` 防抖重建页面按新宽度适配（`MainForm.Resize` 刷新顶栏/闪屏）。本机 125% 缩放下实测：窗口 1600px 物理宽、文字清晰不糊；把窗口缩到 1300px 后设置页与 Java 管理面板自动重排、按钮不再被裁。

### 17.2 阶段二功能（v9.0.0）
- **成长与成就（后端 `GrowthService.cs` / `GrowthEndpoints.cs`，新表 `ExpGrants`、`UserAchievements`、`AchievementEvents`，`Users` 新增 `GameLaunches`、`WorldMinutesToday`、`WorldDateKey` / `LastWorldGrantDate` 语义）**
  - 等级：初始 Lv.1；升级所需经验 `y = 50x+10（x≤9）`、`y = 100（x≥9）`；`GET /api/growth` 返回等级/经验/升级进度/今日活跃/今日好友消息数/今日世界分钟/成就列表（12 项）等。
  - 经验来源：每日活跃（首次请求自动发放，按登录/刷新/拉取接口走，+10~20，Support 额外 +15%）；每天与好友互发 10 条消息 +10；每天打开世界（运行游戏）满 5 分钟 +10；成为 Support（兑换码）+200。
  - 12 项成就：`hub_guardian`（累计登录 30 天）、`rising_star`（Hub 等级达到 10 级）、`friend_power`（10 个好友）、`social_master`（与 50 个好友互发 100 条消息）、`superman`（100 个好友）、`big_star`（超过 200 条好友申请）、`idle_master`（任意界面连点 100 次）、`new_world`（打开游戏内叠加界面）、`thanks`（累计启动 50 次）、`poor_youth`（累计启动 300 次）、`support_fan`（绑定 Support 支持者）、`blue_boring`（隐藏：多次更换主题色）。接口：`POST /api/growth/event {key:"click"|"overlay"|"theme"}`、`POST /api/growth/launch`、`POST /api/growth/world {minutes}`；解锁即发站内通知（type `achievement`）。
- **联机与 P2P 中转（`Services/TunnelRelay.cs` 等 + `RoomEndpoints` 扩展）**
  - 新表 `RoomTunnels`（或内存态 + 表记录），Kestrel 额外监听 `8101`（`Tunnel:Port`，`Tunnel:PublicHost=189.24.77.6`，`Tunnel:LocalJoinPort=25566`）；`POST /api/rooms/{id}/tunnel/start {lanPort}`（房主，返回 `{ok,roomId,lanPort,host,port,localJoinPort,secret}`）与 `/tunnel/stop`；`RoomDto` 新增 `lanPort/tunnelEnabled/tunnelHost/tunnelPort/tunnelOnline/tunnelLocalPort`；`GET /api/rooms?scope=friends` 返回好友房间；加入房间返回 `joinAddress/tunnelHint`。协议：房主客户端 `TunnelClient` 连 `189.24.77.6:8101` → 发送 `H <secret>` → 收到 `OK` 后开始转发（`C <token>` 新访客到达、`D <token>` 断开）；朋友用「中转加入」拿到 `token` 后发送 `J <token>` → 收到 `OK`，然后原始字节双向透传（TCP 中继，不经解析）。**说明：这是服务器 TCP 中继版 P2P（非 NAT 打洞），任何一端都不需要公网端口；可随时停止；中转受 8101 端口约束。**
  - 客户端：`TunnelClient.cs`（主机/加入两角色、`TcpListener` 本地监听/连本地 LAN 端口）、`RoomsPage.cs` 重写为五个子页：**联机大厅**（公开房间、按房间名/号码筛选、刷新、加入）、**好友联机**（好友的公开/可加入房间）、**创建房间**（房间名/公开或密码房/密码/最大人数/游戏版本/世界存档名/游戏地址/允许正版玩家/创建）、**本地联机**（本机局域网房间探测与说明）、**联机设置**（默认正版限制、默认允许 P2P 中转、默认开启局域网联机、默认最大人数，`AppSettings` 持久化）；房间详情卡新增「联机与 P2P 中转」区（房主开启/关闭中转、中转地址 `host:port`、本地加入端口、在线人数、`tunnelOnline`）。
- **游戏内叠加页 v2（`OverlayForm.cs`）**：全局热键 `Shift+Tab`（两个热键 id：`Shift+Tab` 与备用 `Ctrl+Shift+O`）呼出/关闭；无边框置顶深色半透明窗口（居中 900×620）；显示时钟/日期/在线状态/昵称 `#UID`、Lv·EXP、今日成长进度条（活跃天/好友互发 0/10/世界 0/5）、成就进度、未读消息三类（系统通知/站内邮件/群组消息）、`打开主界面`、`关闭叠加层(Esc)`；Esc 关闭。
- **其它客户端改动**：`AppState` 新增 `Growth`/`GrowthChanged`/`AchievementUnlocked` 事件、`FetchGrowthAsync`/`ReportGrowthEventAsync`/`ReportLaunchAsync`/`ReportWorldAsync`；`AppSettings` 新增 `DownloadMotion`、联机默认项；`MainForm` 窗口过程：点击计数（用于「俺可真闲」成就，过滤拖动/按钮）、游戏启动上报与退出结算、世界分钟定时器（运行游戏时每 30 秒上报）、`Shift+Tab` 全局热键、启动时上报 launch；`ProfilePage` 新增「成长与成就」卡（Lv/EXP 进度条、3 个今日进度、12 项成就网格与隐藏成就占位）；`SettingsPage` 新增「下载 UI 动效」四档（OFF 默认 / low 10FPS / high 30FPS / MAX 60FPS，随设置保存）；版本号统一 `v9.0.0`（`MainForm.AppVersion`、`ShellParts`、`AboutPage`、`SettingsPage`、`wwwroot/js/core.js`）。
- **版本**：v9.0.0（四段式版本号第一次使用：`v9.0.0`）。

### 17.3 验证与发布（2026-12-27）
- 后端：`dotnet build backend/MChub.Server` 0 错误；`dotnet test tests/MChub.Tests` 96 通过；本地干净库（`_setup\v9test.db`，端口 5090）运行 `_setup/v9-api-test.py` **62/62 PASS**（健康、注册/登录/活跃经验、`GET /api/growth`、12 成就键、点击×100→`idle_master`、叠加→`new_world`、主题×3→`blue_boring`、启动×50→`thanks`、×300→`poor_youth`、世界 5 分钟→+10 经验且不重复、好友请求/接受、互发 10 条消息→+10 经验、100 条→`social_master`、Support 兑换码 +200 与 `support_fan`、等级一致性、房间创建（mode=public/friend/password 校验）、`/tunnel/start` 字段、非房主 403、房主 H→OK、访客 `tunnelOnline` 变化、C 到达、双端数据透传、`ERR` 错密钥、`/tunnel/stop`）。
- 部署：`_setup/deploy-v80.ps1` 复用于 v9 后端（重新 publish-linux → `_setup/mchub-v80.tar` 57.9MB → 上传 `/tmp` → `deploy-v80.sh`）：service=active；health=200；root=200；legal=200；admin-https=200；admin-js=200；admin-me=401；terms=200；listen `*:8099 *:8100 *:8101`；`ufw allow 8101/tcp` 已放行；`growth-anon=401`；备份任务正常（`/opt/mchub/backups/mchub-20261227-004618.db.gz`）。
- 线上验证：#8 错误密码 → `401 {"error":"邮箱或密码不正确。请检查邮箱拼写与密码（管理员邮箱为 用户名@mchub.local）。"}`；deploy1 正常登录（uid=1、nickname=deploy1）；`GET /api/growth` → level 1、experience 41、need 60、成就目录 12 项；`/api/legal` 200。
- 客户端真机（125% DPI 屏）：`dotnet build`/`dotnet publish` 0 错误；DPI 感知后首屏 1600px 宽清晰；联机房间五子页正常（联机大厅空态、联机设置面板、创建房间表单、联机设置默认 P2P 中转开）；`Shift+Tab` 呼出叠加层成功（08:51:38 / 2026-12-27 星期日 / 空闲在线 / deploy1 #1 Lv.1 经验 41 EXP / 今日成长 41→60 / 活跃天已领取 / 好友互发 0/10 / 世界 0/5 / 成就 0/12 / 未读消息三类 / 打开主界面 / 关闭叠加层）。
- 发布：`_setup/publish-release.ps1 -Publish` → `G:\mchub\mchub\MChub.exe` 115,674,218 bytes，sha256 `c077e53523299efcaee67a998f3baec372f569f682b883666a6b2fef45bac800`；归档 `D:\Users\LHJ20\Desktop\MChub\MChub v9.0.0.exe`；`versions.json` 更新；新版本自动重启运行中。
- 已知限制：P2P 为服务器 TCP 中继（未做 NAT 打洞）；叠加页为桌面置顶窗（非注入游戏内）；部分隐藏成就条件按手写稿可辨识内容实现；「成为 Support」只发 200 经验一次（`SupportFirstExp` 类事件表控制）。

## 18. v9.1.1（2026-12-27）：修复本地整合包导入（Qute15 反馈）+ 仓库源码补全

### 18.1 问题（Qute15 反馈「导入整合包无法导入」）
用户在「整合包」页选择本地整合包文件后提示导入失败。排查确认是四个问题叠加：
1. **下载请求没有 User-Agent**：`BridgeService` 的 HttpClient 与 `DownloadEngine` 未带 UA；BMCLAPI 重定向到的 CERNET / USTC 等镜像对空 UA 返回 403，NeoForge 安装器与其依赖下载失败。
2. **NeoForge 安装器直连 maven.neoforged.net**：安装器自行下载 70 个库，国内网络大量超时，最终报 "These libraries failed to download. Try again."。
3. **桥接请求被进度消息提前完成**：`BridgeClient.Handle` 只按消息 `id` 匹配待处理请求，而同一 `id` 的 `modpack-progress` 消息被当作 `modpack-done` 响应 → 导入约 1 秒后 UI 就收到 `ok=false, error=""` 并提示「整合包导入失败：」，后台其实仍在导入。
4. **NeoForge 版本目录 ID 不一致**：安装器实际生成 `versions\neoforge-21.1.218`，代码按 `1.21.1-neoforge-21.1.218` 判定 → 退出码 0 仍判失败。

### 18.2 修复内容
- **本地整合包导入（v9.1.x 新增功能，随本版发布）**：「整合包」页新增「本地整合包导入」卡片：支持 Modrinth `.mrpack` 与 PCL 等启动器导出的「导入包」zip（`ModpackImporter.ResolveModrinthPack` 自动解出其中的 `*.mrpack`）。新桥接消息 `import-modpack-file`（`BridgeService.ImportModpackFileAsync` → `RunModpackImportAsync`）：自动准备对应原版版本、加载器（Fabric/Forge/NeoForge）、下载清单文件、解压 overrides；完成后 Toast 显示版本号，启动页「整合包」小组件出现历史记录；`VersionArchive` 的 ZIP 导入错误提示也更友好。
- **User-Agent**：`BridgeService.CreateHttp()` 设置 `MChub/9.1`；`DownloadEngine` 默认 UA 同样为 `MChub/9.1`。
- **安装器库镜像预取**：`ForgeInstaller.cs` 新增 `InstallerSupport.PrefetchLibrariesFromInstallerAsync`：运行安装器前读取安装器 jar 内 `version.json` / `install_profile.json` 的 `libraries[].downloads.artifact`，缺失的逐个从 BMCLAPI 镜像（`https://bmclapi2.bangbang93.com/maven/`）补齐并做 SHA1 校验；Forge / NeoForge 安装流程均先预取再运行安装器。
- **Bridge 响应按类型匹配**：`BridgeClient.Handle` 只在消息 `type` 属于请求期望的 `types`（或调用方未限定）时才完成请求，进度消息不再误触发。
- **NeoForge 版本 ID 判定**：`NeoForgeInstaller` 同时探测 `neoforge-<ver>` 与 `<mc>-neoforge-<ver>` 两个版本目录。
- **异常兜底**：`modpack-done` 的 `error` 为空时回退为 `导入失败（异常类型）`，不再显示空白原因。
- **版本号**：`MainForm.AppVersion`、`ShellParts.Version`、`wwwroot/js/core.js` 的 `APP_VERSION` 统一为 `v9.1.1`。

### 18.3 验证与发布（2026-12-27）
- 构建/测试：`dotnet build backend/MChub.Server` 0 错误；`dotnet test tests/MChub.Tests` 96 通过；`dotnet build src/MChub.App` 0 错误。
- 真机导入实测（`D:\Users\LHJ20\Desktop\【v0.4 】奥特宇宙100天（导入包）.zip`，PCL 导入包 65.4MB）：启动 → 整合包 → 本地整合包导入 → 选择文件 → 约 2 分 40 秒完成（原版 1.21.1 → NeoForge 21.1.218 → 74 个 mod → overrides）。产物 `G:\MChub\minecraft\versions\neoforge-21.1.218\`：mods 74 个、config 188 个文件、resourcepacks 22、defaultconfigs 1、CustomSkinLoader 1、essential 4、PCL 2、shaderpacks 1，共 173.1 MB；版本 json id `neoforge-21.1.218`（inheritsFrom 1.21.1，47 libraries）。启动页「整合包」小组件显示 1 条记录（`[v0.4 ] 奥…`）。
- 发布：`_setup/publish-release.ps1 -Publish` → `G:\mchub\mchub\MChub.exe` 115,686,506 bytes，sha256 `5998246104a8eea13a26429d3cf6d4dfd58c48069b15f1c3f5df4729cc412c72`；归档 `D:\Users\LHJ20\Desktop\MChub\MChub v9.1.1.exe`；`versions.json` 更新为 installedVersion v9.1.1。
- **仓库修复**：`.gitignore` 的 `mchub/`、`minecraft/`、`MD3/` 未锚定到仓库根目录，导致 `src/MChub.Core/Minecraft/`（12 个核心源码文件：ForgeInstaller / FabricInstaller / GameLauncher / VersionInstaller / VersionPlanner 等）与旧 `src/MChub/`（WinUI 原型 25 个文件）被误忽略；已改为 `/mchub/`、`/minecraft/`、`/MD3/` 并随本版提交，GitHub 源码补全。
### 18.4 GitHub 发布结果（2026-12-27）
- main 提交 `1b9d10a`，标签 `v9.1.1`，Release <https://github.com/md3team/mchub/releases/tag/v9.1.1>；资产：`MChub.v9.1.1.exe`（115,686,506 bytes）、`MChub.v5.0.pdf`、`MChub.v5.4.pdf`。
- 本版同时把此前被 `.gitignore` 误忽略的 `src/MChub.Core/Minecraft/`（12 文件）与旧 `src/MChub/`（WinUI 原型 25 文件）纳入仓库，源码首次与可执行文件一致。
- 说明：「导入整合包」为 Qute15 在群内反馈的问题（非 GitHub issue），修复说明仅记录于本节。

## 19. v9.1.2（2026-12-27）：整合包导入适配 PCL「启动器导入包」+ 下载健壮性

### 19.1 问题（用户反馈：桌面上的「启动器导入包（拖进去PCL下载）」「测试版v01.ZIP」「1.19-Forge_41.1.0.zip」「1.21.1-NeoForge_21.1.220.zip」导入不了）
排查了用户桌面上的 5 个 PCL 导入包，确认 v9.1.1 只支持「Modrinth 整合包（zip 内 modrinth.index.json 或内层 *.mrpack）」，另有三个问题：
1. **「版本文件夹」型导入包不支持**：`测试版v01.ZIP` 是 PCL 导出的版本文件夹（`YG\YG.json` + `YG\libraries\` + `YG\mods\` + `YG\saves\`…，无 `modrinth.index.json`）。v9.1.1 直接报「不是有效的 Modrinth 整合包」。
2. **下载卡住无超时、无镜像回退**：Modrinth 整合包里的 61.7MB 物理模组 `[真实物理] physics-mod-3.0.26-mc-1.21.1-neoforge.jar` 走 `cdn.modrinth.com` 下载 44/59 个分片后连接不再返回数据；`DownloadEngine` 的 HttpClient `Timeout=InfiniteTimeSpan`，`ModpackImporter` 只取 `downloads[0]` 且未使用 `Mirrors` → 整个导入一直停在 files 0.72 不动。`1.21.1-NeoForge_21.1.220.zip` 同。
3. Forge 1.19 等其它 PCL 导入包在 v9.1.1 预取逻辑下可以正常导入（本次实测通过），无需改动。

### 19.2 修复内容
- **新增「版本文件夹」型导入**（`ModpackImporter.TryImportVersionFolderAsync`）：zip 顶层为单个目录 `<name>/` 且含同名 `<name>/<name>.json` 时：解压到 `versions/<id>/`（跳过 `logs/`），`libraries/**` 合并进公共 `libraries/`；再用 `VersionInstaller.InstallAsync(id, versionJson, downloadAssets: true)` 补全缺失的库、客户端 jar、资源索引与资源对象；`Loader` 记为 `version-folder`。结构不符时返回 null 继续原 Modrinth 流程。新增 `NormalizeZipPath` 统一 `\`、`./`、首尾斜杠。
- **下载超时**（`DownloadEngine`）：默认 HttpClient `Timeout` 由无限改为 8 分钟；`DownloadRangeAsync` 增加分片级 90 秒超时（`CancellationTokenSource.CancelAfter(90s)`），超时抛 `TimeoutException("分片下载超时（90 秒无进展）")`，`DownloadFileAsync` 自动换下一个镜像并在原 `.part` + `.mchub.json` 分片状态上续传。
- **镜像优先**（`ModpackImporter` files 步）：收集 `downloads` 的所有候选地址，`cdn.modrinth.com` 为主地址，其余（mediafilez.forgecdn.net、edge.forgecdn.net 等）全部放入 `DownloadTaskItem.Mirrors` 作为回退。
- 版本号：`MainForm.AppVersion`、`ShellParts.Version`、`wwwroot/js/core.js` 的 `APP_VERSION` → `v9.1.2`。

### 19.3 验证（真机 harness `G:\mchub\_setup\v9test-import` 直接调用 `ModpackImporter.ImportAsync`）
| 导入包 | 类型 | 结果 |
|---|---|---|
| `1.19-Forge_41.1.0.zip` | Modrinth（PCL 导入包，Forge 41.1.0） | Success，`VersionId=1.19-forge-41.1.0`，`Loader=forge`，约 4 分钟 |
| `测试版v01.ZIP`（38MB，YG） | 版本文件夹（Forge 1.20.1） | Success，`VersionId=YG`，`Loader=version-folder`，约 2 分 45 秒 |
| `1.21.1-NeoForge_21.1.220.zip` | Modrinth（NeoForge 21.1.220，含 61.7MB 物理模组） | Success，`VersionId=neoforge-21.1.220`，`Loader=neoforge`（分片超时→镜像续传后完成） |
| `【v0.4 】奥特宇宙100天（导入包）.zip` | Modrinth（NeoForge 21.1.218） | v9.1.1 实测已通过 |
- YG 产物 `versions\YG\`：`YG.jar` 23,028,853 B、`YG.json` 79,524 B（id=YG）、`mods/` 1、`saves/` 1、config、natives、options.txt 等；`libraries\EMC\1.20.1\Aristois.jar` 等已合并到公共 libraries。
- NeoForge 21.1.220 产物 `versions\neoforge-21.1.220\`：mods 4 个（embeddium 1.05MB、epic-terrain 669KB、worldgenfeaturefix 13.9KB、physics-mod 61.7MB），config、PCL；`neoforge-21.1.220.json` id=neoforge-21.1.220，共 60.8MB。
- 构建/测试：后端 build 0 错误；`dotnet test` 96 通过；客户端 `dotnet build src/MChub.App -c Release` 0 错误。

### 19.4 发布
- 发布：`_setup/publish-release.ps1 -Publish` → `G:\mchub\mchub\MChub.exe` 115,695,210 bytes，sha256 `996dd2ace2275b75e1b18581b5b42a0aaecbd8b71659047cc26fd2e64ba408bb`；归档 `D:\Users\LHJ20\Desktop\MChub\MChub v9.1.2.exe`；`versions.json` 更新为 installedVersion v9.1.2。


## 20. 发布分支调整（2026-12-29）：默认发布到 test 分支

用户要求：仓库有新的 `test` 分支；**除非用户明确说明，创建的发行版和上传的源代码都放到 `test` 分支**。

- 分支现状：`origin/main` 与 `origin/test` 此前都指向 `1dcba69`（v9.1.2）。GitHub 仓库默认分支仍为 `main`，但按用户要求不再主动向 `main` 推送；本地工作分支切到 `test`（tracking `origin/test`）。
- `tools/publish-github.ps1`：新增 `-Branch` 参数，**默认 `test`**；`git push origin HEAD:$Branch`；创建 Release 时 `target_commitish = $Branch`；Release 说明写「源码：`$Branch` @ `$sha`」（原写死 `main`）。只有用户明确说明要发到别的分支时，才传 `-Branch main`。
- `AGENTS.md` 发布规则、`README.md` 发布流程同步更新为「默认发布到 `test` 分支」。
- 本次仅调整发布流程、脚本与文档，不涉及客户端/后端代码，不递增 `APP_VERSION`、不新建 Release；自下一次改动起，源码推送、tag 与 GitHub Release 均走 `test` 分支（在用户另行说明前）。


## 21. v9.2.0（2026-12-31）：注册改为邀请码制 + 公开内容不再提及内部后台

### 21.1 需求
- 用户（2026-12-31）：「在上传的时候不要提到管理后台，加一个更新，只有有邀请码的用户允许注册账号，邀请码用一次失效，可以在管理后台添加邀请码」。

### 21.2 后端
- 新表 `InviteCodes`（Id、Code 唯一、Note、ExpiresAt?、UsedByUserId?、UsedAt?、RevokedAt?、CreatedByAdminId?、CreatedAt）；`SchemaMigrator` 的 SQLite / PostgreSQL 双迁移同步追加。
- `POST /api/auth/register` 新增 `inviteCode`（必填）：空 → 400「注册需要邀请码，请填写管理员提供的邀请码。」；无效 → 400「邀请码无效，请检查后重试。」；已作废 → 400「该邀请码已作废。」；已使用 → 400「该邀请码已被使用。」；过期 → 400「该邀请码已过期。」。占用用 `ExecuteUpdateAsync` 条件更新（`UsedAt == null && RevokedAt == null`，0 行 → 回滚并提示「该邀请码已被使用或已失效。」）；建用户后回填 `UsedByUserId`，同一事务提交；`RegisterRequest` 增加 `string? InviteCode = null`。
- 内部接口：`GET /api/admin/invite-codes?status=&q=&page=&pageSize=`（状态 all/unused/used/revoked/expired，q 匹配 Code/Note）、`POST /api/admin/invite-codes`（count 1..50、expiresInDays 1..3650 可选、note ≤ 100；码格式 `MCHUB-INV-XXXX-XXXX`）、`POST /api/admin/invite-codes/{id}/revoke`（已用不可作废；必填原因）；均写审计（invite.generate / invite.revoke）。
- 既有注册流程（UID 分配、默认昵称、交友广场入群等）保持不变。

### 21.3 客户端（v9.2.0）
- `src/MChub.App/Pages/LoginDialog.cs` 重写：登录 / 注册两模式；注册模式新增「邀请码」输入框（标签、占位 `MCHUB-INV-XXXX-XXXX`、提示），对话框加高并按中心重新定位；邀请码为空时前端提示「请输入邀请码」；注册请求体带 `inviteCode`；密码 / 用户名 / 邀请码回车均可提交。
- `src/MChub.Core/Social/ServerClient.cs`：`RegisterAsync` 增加可选参数 `inviteCode`（兼容旧调用）。
- zh-CN 词典新增 `login.inviteLabel / invitePlaceholder / inviteHint / needInvite` 四键（其他语言按既有机制回落 zh-CN）。
- 内部页面新增「邀请码」页签（列表 / 状态筛选 / 搜索 / 分页；生成弹窗：数量、有效期天数、备注；生成后展示可复制的码；作废）。

### 21.4 公开内容清理
- `README.md`：移除「独立管理站 / 管理站 / admin/ 前端 / 管理后台」等表述；「账号与合规」改为「邀请码注册（凭一次性邀请码）/ 邮箱登录」；版本号更新为 v9.2.0；「社区规则与隐私协议」改为指向 `/api/legal`。
- `AGENTS.md`：新增约定——公开上传内容（README / commit message / GitHub Release 说明）不提及内部后台；涉及注册只写「邀请码注册（凭一次性邀请码）」。
- 本次 commit message 与 GitHub Release 说明使用中性措辞，不含内部后台字样。

### 21.5 验证
- 后端 `dotnet build` 0 错误；`dotnet test` 96 通过；客户端 `dotnet build src/MChub.App -c Release` 0 错误。
- 线上（189.24.77.6）接口联调：无邀请码注册 400；未知码注册 400「邀请码无效…」；有效码注册 201（新用户 UID 8）；同码再次注册 400「该邀请码已被使用。」；内部列表显示 used + 使用人；作废未使用码 200 → 该码注册 400「该邀请码已作废。」；已用码不可作废 400。
- 客户端真机（v9.2.0）：设置→退出登录→登录/注册→切到「注册」页签，四个输入框（邮箱 / 密码 / 用户名 / 邀请码）与提示均在；填入有效邀请码提交 → 注册成功并自动登录（新用户 `invui183931 #9`），弹出《社区规则与隐私协议》确认框（首次登录正常流程）。

### 21.6 发布与归档
- `_setup/publish-release.ps1 -Publish` → `G:\mchub\mchub\MChub.exe` 115,695,722 bytes，sha256 `0a59be6a266e83185911ce1545e7a08e82714ebc3890ee8dc499c3e3aedead5b`；归档 `D:\Users\LHJ20\Desktop\MChub\MChub v9.2.0.exe`；`versions.json` 更新 installedVersion v9.2.0。
- 服务端：`publish-linux` → `mchub-v92.tar`（135,257,088 bytes）→ `_setup/deploy-v92.ps1` 部署 `/opt/mchub`；health=200、root=200、legal=200、内部页面 200；监听 8099 / 8100 / 8101。
- GitHub：`test` 分支提交 `fb5091b`，标签 `v9.2.0`，Release <https://github.com/md3team/mchub/releases/tag/v9.2.0>；资产 `MChub.v9.2.0.exe`（115,695,722 bytes）、`MChub.v5.0.pdf`、`MChub.v5.4.pdf`；Release 说明与 commit message 已核对不含内部后台字样。
- 联调产生的测试数据：管理员在内部后台生成 4 枚测试邀请码（3 枚已使用/已作废，1 枚 UI 注册用已使用）；线上新增用户 `inv712932`（API 联调）与 `invui183931`（客户端 UI 联调），邀请码测试记录保留用于核对。

## 22. v9.3.0（2027-01-02）：三期 A-S1 收尾 —— 本体 P0 小修 10 条（A01–A10）

### 22.1 需求
用户 2027-01-02 确认三期文档（《MChub 三期需求整理与排序》第四版）A 线 P0（A-S1）10 条小修并开始实施：A01 8/14「MD3 成立」纪念标语；A02 成就调整（朋友就是力量 → 高朋满座、删除「超人」、莫欺少年穷 → 你的世界（条件不变：启动 300 次 Minecraft，无小字））；A04 新增「Hub 协助者」成就（在 MChub 的 GitHub 反馈 issue 并被标记完成 → 提交 issue 链接 → 管理员审核 → 授予）；A05 去掉启动页底部状态栏，启动按钮改为画布右下方浮动（版本胶囊上方）；A06 离线默认头像由随机像素脸改为史蒂夫；A07 游戏内语言默认简体中文；A08「贴吧」改名「贴子广场」；A09 侧栏新增「hub 广场」入口直达交友广场大群；A10 原版游戏页新增「快速安装」按钮（打开 MC 百科模组页，后续再支持一键安装）。

### 22.2 后端
- `Data/Entities.cs`：新增 `HubClaim`（Id、UserId、IssueUrl、Note、Status=pending|approved|rejected、CreatedAt、ReviewedAt?、ReviewedByAdminId?、ReviewNote?）；`Data/AppDbContext.cs` 新增 `HubClaims` 及索引；`SchemaMigrator` 的 SQLite / PostgreSQL 迁移同步建表。
- `Data/TermSeeder.cs`：新增 `EnsureExtraTerms(db)`（按 Text 幂等补种，老库也能补上）—— 8 月 14 日节日标语「你知道么？今天 MD3 成立啦！！」（festival / 节日名「MD3纪念日」）。
- `Services/LunarCalendar.cs`：公历节日表加入 `(8, 14, "MD3纪念日")` 并设置优先级，`/api/terms/random?category=auto` 在 8/14 会命中该标语。
- `Services/GrowthService.cs`：`friend_power` 显示名改「高朋满座」；移除 `superman`（超人）；新增 `hub_helper`（「Hub 协助者」，`metric = "manual"`，不参与自动评估，仅 `GrantManualAsync` 授予）。
- 新 `Endpoints/HubClaimEndpoints.cs`：
  - `GET /api/growth/hub-claim`：返回当前用户最近一条申请；`POST /api/growth/hub-claim`（`issueUrl`、`note` 可选）：要求 `github.com` 且路径含 `/issues/`（否则 400）；已是 approved / 有 pending → 409；被驳回可修改后重新提交；提交成功 200 `{ok, claim}`。
  - `GET /api/admin/hub-claims`（管理员）：列表（含用户名、昵称、UID、issue 链接、状态、审核人、审核备注）。
  - `POST /api/admin/hub-claims/{id}/review`：`action = approve|reject`、`note ≤ 200`；approve → `GrowthService.GrantManualAsync(…, "hub_helper")` 并写审计 `hub-claim.approve`；reject → 站内通知「「Hub 协助者」申请未通过」（含原因）+ 审计 `hub-claim.reject`；非 pending → 409。
- `Program.cs`：`app.MapHubClaimEndpoints()`。

### 22.3 管理站
- `admin/index.html` 侧栏新增「🏅 Hub 协助者」；`admin.js` 新增 `renderHubClaims`（申请列表、状态、issue 链接、通过/驳回弹窗、驳回原因经站内通知告知用户）。

### 22.4 客户端（v9.3.0）
- `Pages/StartPage.cs`：删除整条底栏（离线头像 / 账号按钮 / 账号标签 / 启动提示），画布区加高；「启动游戏」按钮改为浮动在画布右下角（版本胶囊上方），随游戏状态更新文案与图标。
- `AvatarPainter.cs`：离线默认头像改为固定史蒂夫像素脸（棕发、肤色、蓝眼、胡须）；设置 → Minecraft 账号等处的离线头像随之生效。
- `BridgeService.cs`（`LaunchGameAsync`）：启动前若 `options.txt` 不存在或无 `lang:` 行 → 追加 `lang:zh_cn`；已有设置不覆盖。
- `Pages/ChannelPages.cs` + `zh-CN.json`：贴吧 → 贴子广场（`nav.forum`、`channel.forumSub`）。
- `Pages/FriendsPage.cs`：新增 `FriendsPage(host, hub: true)` 与 `OpenHubAsync()`（自动切到「群组」并打开交友广场大群详情）；`ShellParts.cs` 侧栏在「联机房间」后新增「hub 广场」；`MainForm.cs` 路由 `hub` 与面包屑；`zh-CN.json` 新增 `nav.hub = "hub 广场"`。
- `Pages/VanillaPage.cs`：头部工具行新增「快速安装」按钮 → 打开 `https://www.mcmod.cn/class/`（MC 百科）。
- `Pages/ProfilePage.cs`：成长卡后新增「Hub 协助者」卡（未提交 / 审核中 / 已通过 / 已驳回 + 原因；粘贴 issue 链接提交或重新提交）。
- 版本号更新为 v9.3.0（`MainForm.AppVersion`、`ShellParts`、`wwwroot/js/core.js`）。

### 22.5 验证
- 后端 `dotnet build` 0 错误；`dotnet test` 96 通过。
- 本地独立库 API 冒烟（`_setup/v93-api-test.py`，28 项全过）：成就 12 项、含「高朋满座」「Hub 协助者」、无「超人」；非管理员访问审核接口 403；非法 issue 链接 400；提交 → 列表 → 通过 → 成就解锁 + 站内通知；重复提交 409；驳回 → 通知 + 原因 → 可重新提交；重复审核 409；8/14 标语存在。
- 线上部署 `189.24.77.6`：8099 / 8100 / 8101 正常监听；管理接口返回 200；admin.js 含 Hub 协助者审核页；标语 20 条含 MD3 纪念标语。
- 客户端发布 v9.3.0（`MChub v9.3.0.exe`，115,708,010 B；归档 `D:\Users\LHJ20\Desktop\MChub\`）；实机截图核对：启动页无底栏、启动按钮右下浮动、侧栏含「hub 广场 / 贴子广场」、设置 → Minecraft 账号离线头像为史蒂夫、原版游戏页「快速安装」按钮存在、hub 广场直达交友广场大群。
