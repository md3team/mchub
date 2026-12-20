# MChub v6 改造契约（2026-12-20，按 v5.0 开发文档，P0 全量）

用户已确认的关键决策（不要自行改动）：
- 范围：v5.0 的 P0（R1/R2/R3/R5/R7/R8/R13/R16）全做；下载中心按「全做」深度：原版真实下载 + Modrinth 真实 + CurseForge 占位（无 key）+ 整合包导入导出 + 下载动效 + 下载限速。
- 技术：继续 WebView2 壳（WinForms）+ Web 前端（ASP.NET Core 后端同源托管 wwwroot）。不重写 WinUI。
- 目录：新建 `G:\MChub\`，其中 `mchub`=启动器程序文件、`MD3`=MChub 个人数据与设置（配置/Java/日志/头像）、`minecraft`=游戏文件（versions/libraries/assets/saves/mods...）。旧 `G:\mc\.minecraft`、`G:\MChubData` 不迁、保留但不作为默认。游戏目录默认 `G:\MChub\minecraft`。
- 启动：程序内直接启动（Core GameLauncher），**界面不再提供 PCL 启动按钮**；PCL 探测保留（兼容提示）与协议致谢保留。
- 布局：自定义顶栏（无边框）+ 侧栏按文档：启动 / 下载（原版游戏、版本管理、光影包、整合包、MOD / 数据包）/ 联机房间 / 游戏频道（邮箱、贴吧、好友、交友广场）/ 设置；关于页可放侧栏底部或设置内。默认主页=启动页。
- 账号两套：MChub 平台账号（邮箱/用户名/密码，社区用：现有 API）+ MC 游戏账号（离线真实、正版/外置登录入口可见但提示即将上线）。启动页左下显示 MC 账号（头像/ID/类型标签 离线/正版/外置）。
- 启动页：小组件画布（可添加/拖动/缩放/删除/置顶，布局 localStorage 持久化）；内置组件：时钟（真实运行）、日期（真实）、社区新闻（占位）、收藏夹（占位）、整合包导入导出（占位）。画布下方/右侧：版本区（版本图标+版本名+「版本管理」按钮；点击版本名打开版本选择）+「启动游戏」大按钮（无可用版本时变「下载」→ 跳原版游戏页）+ 账号区。顶部显示一条「标语」（可关闭）。
- 设置页仿 Win10 设置：左分类列表 + 右内容区。分类与要求：
  1) 账号管理（平台账号：头像上传、改名/邮箱/改密码、退出登录；记住账号/多账号切换/免登录项-本地；背景图官方预设 6 套；数据导入/导出 JSON）
  2) Java 管理（列出本机 Java、下载 Java 21、添加本地 Java、选择优先 Java、自动下载开关）
  3) 组件管理（启动页小组件 添加/删除/重置布局）
  4) 好友管理（批量删除好友；好友备注/标签：免打扰/正常/特别关注）
  5) 社区新闻（仅保存「每日发送到个人邮箱」开关偏好，后端预留，不真发邮件；UI 注明）
  6) 查看隐藏分（本人可见分数+规则；初始 150、每日 +1 到上限、上限=max(150-扣减)；按同 IP 注册账号数扣减 >3 -20、>5 -30、>10 -50；不做处罚联动/管理后台）
  7) 主题颜色（预设色板，仅 Support 可用；普通用户置灰 + 可输入兑换码；后端有 support 标记）
  8) 语言（中文/English (UK)/English (US)/Русский/Français，默认中文；四语全翻译）
  9) 版本隔离（所有版本隔离=各版本 versions/<id>/ 下独立 saves/mods/config；所有版本不隔离=共享 minecraft 根下 saves/mods/config）
  10) 下载管理（下载限速：KB/s 或 MB/s，0=不限）
  11) 内存占用（显示系统总内存/启动器占用/游戏占用；游戏内存输入 0.1~100，单位可选 KB/MB/GB，默认 4 GB → -Xmx；选 KB 或 <0.1/>100 时拒绝并弹「很抱歉无法做到这样的优化，但 MD3 团队会努力的。」）
  12) 标语管理（开关显示标语；投稿标语：上限 20 字，1 秒最多 3 次，每天最多 15 次，96 分钟恢复一次机会；服务端限流）
  13) 关于 MChub 与 MD3 团队（跳关于页）
- 关于页：MChub 简介（AI 生成、遵循 PCL 开源协议、GitHub 开源、DeepSeek API）；MD3 方针「发现·提问·解决·免费·开源」；愿望；「关于 MD3 团队领导者表明：这是世界上最好的团队之一」；成员（v5.0 整理版）：美术 HLYOYO—一个人干三个人的活（画画人的）；开发 MRRKY—最不会写代码之人；宣发 xiaoxiao_maodie—喜欢搞事的吉祥物；文案 一定是米**干的；开发 铝合金—负责 MChub 开发；老大 kuaite15—从开发一线退下来，领导 MD3 团队；彩蛋：招人广告（目前在招人！美术（活多）宣发（更牢）开发（会被kt15压力），月工资高达 100000000 元（欠几个月了，付费上班这一块），请于工作日 2月22号 找 kuaite15 投简历 (｡･ω･｡)）。
- 好友=游戏频道→好友（QQ 风格：左好友列表+标签/备注/在线、待处理请求、添加好友；右私聊气泡+输入发送）。邮箱/贴吧/交友广场先做页面占位（「即将上线」+ 说明）。联机房间保留现有功能（创建/加入/成员/心跳/离开/关闭）。
- 文案统一「标语」（不要写「术语」）。
- 注意：v5.0 与手写原文冲突处已按用户答案处理；不确定的地方不要臆断，记录到完成报告。

## A. 目录与桌面壳配置（Shell）
- ServerConfig 字段新增/调整：`RootDir` 默认 `G:\MChub`；`DataRoot` 默认 `G:\MChub\MD3`；`MinecraftDir` 默认 `G:\MChub\minecraft`；保留 `ServerUrl`/`OfflineUsername`(默认 "Player")/`MemoryMb`(默认 4096)/`AutoDownloadJava`/`JavaPathOverride`/窗口 bounds。ResolveMinecraftDir：非空用配置；否则 `RootDir\minecraft`（不再跟随 PCL）。
- 启动时确保 `RootDir\{mchub,minecraft,MD3}` 存在；McPaths 数据根（Java/日志）走 `DataRoot`（`McPaths.DefaultDataRoot` 可改为读配置或传参；旧 `G:\MChubData\java` 仍作为 Java 扫描的后备）。
- 主窗体改无边框（FormBorderStyle.None、自定义标题栏高度 36px；顶部页面负责显示按钮；保留边缘缩放能力——可用 WM_NCHITTEST 处理或用 `WndProc`；最小尺寸 900x600；支持最大化/还原；记住 bounds；去掉 MenuStrip 与 StatusStrip（页面里已有状态栏），保留 F5 刷新 / F12 DevTools 快捷键。双击顶栏最大化由页面发 drag/最大化命令处理。
- 保留现有 WebView2 初始化/服务器地址配置/导航。

## B. 桥消息协议（页面 → 壳，JSON `{cmd:...}`；壳 → 页面 `{type:...}`）
现有消息全部保留：`status`、`install{versionId}`、`cancel-install`、`launch{versionId,username,memoryMb}`、`stop-game`、`java-info`、`launch-pcl`、`open-pcl-dir`，以及现有回包 type（status/install-start/install-phase/install-progress/install-done/install-cancelled/launch-start/launch-phase/game-started/game-stopping/game-exited/game-log/launch-error/java-info/pcl-launched/error）。新增/调整：
1) `{cmd:"window", action:"minimize"|"maximize"|"close"|"drag"}`：无边框窗口控制；drag 用 ReleaseCapture + WM_NCLBUTTONDOWN(HTCAPTION) 实现拖动（把页面顶栏按下区域交回壳）。最大化按钮切换最大化/还原。
2) `status` 回包 data 扩展（向后兼容原字段）：`rootDir, mchubDir, dataRoot, minecraftDir, isInstalling, isDesktop:true, gameRunning, gameVersion, gamePid, offlineUsername, memoryMb, autoDownloadJava, pclDetected, pclPath, totalMemoryMb（系统物理内存 MB）, launcherMemoryMb（进程 WorkingSet MB）, gameMemoryMb（游戏进程占用 MB 或 0）, javaPath（当前生效的 java.exe 或 null）, javaMajor`。
3) `{cmd:"set-config", offlineUsername?, memoryMb?, isolation?("isolated"|"shared"), autoDownloadJava?, javaPathOverride?}` → 保存并回 `status`（isolation 存 ServerConfig.VersionIsolation）。
4) `{cmd:"open-dir", kind:"minecraft"|"md3"|"root"|"version"|"mods"|"shaderpacks"|"datapacks", versionId?}` → explorer 打开（不存在则创建）；回 `{type:"dir-opened", path}` 或 `{type:"error", message}`。
5) `{cmd:"ensure-dir", kind:"mods"|"shaderpacks"|"datapacks"|"saves"|"version", versionId?, isolation?}` → 创建对应目录并回 `{type:"dir", kind, path}`。规则：version → `<minecraftDir>\versions\<versionId>`；isolated（默认）时 mods/shaderpacks/datapacks/saves 在 `<minecraftDir>\versions\<versionId>\<folder>`；shared 时在 `<minecraftDir>\<folder>`。
6) `{cmd:"download-file", url, dir, fileName, sha1?}` → 壳用 HttpClient 下载到 dir/fileName（需校验 sha1 若给），回 `{type:"download-done", ok, path, error?, bytes?}`；下载过程可选回 `{type:"download-progress", id?, fraction, speedBps}`（若实现）。
7) `{cmd:"java-set", path}` 设置 JavaPathOverride；`{cmd:"pick-java"}` 弹 OpenFileDialog 选 java.exe → Probe → 设置 override → 回 `{type:"java-info", javas:[...], override:path}`；`{cmd:"java-download", major:21}` 用 JavaDownloader 下载到 DataRoot（可先扫描已有）→ 回 `{type:"java-info", ...}` 或 `{type:"error"}`；`java-info` 回包统一 `{type:"java-info", javas:[{path, major, vendor}], override}`（兼容旧字段）。
8) `{cmd:"list-versions"}` → 扫描 `<minecraftDir>\versions\*\*.json` 回 `{type:"versions", versions:[{id, type, installed:true, loader?}]}`（type 可用 VersionClassifier：release/snapshot/april/old；loader 以 id 含 fabric-/forge-/neoforge- 判断）。
9) `{cmd:"install-loader", versionId, loader:"fabric"|"forge"|"neoforge"}` → 用 Core FabricInstaller/ForgeInstaller 在 `<minecraftDir>` 安装对应注入器（基于 versionId）；回 `{type:"loader-start"/"loader-progress"/"loader-done", versionId, loader, ok, versionIdResult?, error?}`；Fabric/Forge 用现有 Core 实现；NeoForge 若不稳定可回明确错误（占位提示）。安装成功回 `versionIdResult`（例如 1.20.6-fabric-0.16.x / 1.20.6-forge-47.x）。
10) `{cmd:"import-modpack", url, fileName?, sha1?, packName?}` → 下载 .mrpack，解析 modrinth.index.json：确保 minecraft 版本已安装（缺失则自动调用现有 VersionInstaller 安装），按 dependencies 安装 loader（fabric-loader：FabricInstaller；forge/neoforge 尽力），把 files 下载到 `<loaderVersionDir>/<path>`，把 overrides 解压进去（服务器文件按路径），回 `{type:"modpack-done", ok, versionId, error?}`（进度事件可选）。若某步失败回明确 error。
11) `{cmd:"import-version-zip", path?}` / `{cmd:"export-version-zip", versionId}`：整合包/版本 ZIP 导入导出（导入：选 zip → 解压到 versions/<zip 名>/（若含版本 json）；导出：把 versions/<id> 打成 zip 到 `<minecraftDir>\exports\`，回路径）。可弹 OpenFileDialog/SaveFileDialog（或固定目录）。
12) `{cmd:"import-legacy-?"}` 不做。
13) 限速：`install` 与 `launch` 的桥命令带可选 `speedLimitKb`（0=不限）；`download-file` 也带 `speedLimitKb`；Core DownloadEngine 增加可选每秒字节上限（令牌桶/按块 sleep 即可），不改公开兼容签名。

## C. HTTP API 契约（后端，`/api` 前缀，Bearer 鉴权不变）
现有：auth register/login/refresh、me、friends*、messages*、reports、rooms* 全部保留兼容。
1) `/api/me` 的 UserDto 扩展字段：`isSupport: bool`、`avatarUrl: string|null`（其余 id/email/username/level/experience 不变）。
2) `POST /api/me/avatar` body `{dataUrl:"data:image/png;base64,..."}`（限 2MB，png/jpg/webp/gif）→ `{avatarUrl:"/avatars/<file>"}` 保存到 wwwroot/avatars/；`GET /api/me` 返回该 url。
3) `POST /api/me/password` body `{currentPassword,newPassword}`（newPassword ≥8）→ `{status:"ok"}`；错误 400/401 中文 message。
4) `POST /api/me/email` body `{password,newEmail}` → `{email}`；校验格式/重复（409）。
5) `GET /api/me/settings` → SettingsDto；`PUT /api/me/settings`（任意子集）→ 更新后 SettingsDto。SettingsDto 字段与默认：
   `language:"zh-CN"`（zh-CN|en-GB|en-US|ru|fr）、`themeColor:"cyan"`、`backgroundId:"default"`、`showTerms:true`、`newsEmail:false`、`versionIsolation:"isolated"`（isolated|shared）、`downloadSpeedLimitKb:0`、`memoryGb:4`、`signature:""`（Support 专属）。校验：themeColor 非 "cyan" 或 signature 非空且非 Support → 403 `{message:"该设置仅 Support 可用。"}`。字段存 User.SettingsJson（JSON 列/文本）；兼容现有 DB（EnsureCreated 不会迁移 → 启动时对 SQLite/Postgres 执行容错 ALTER TABLE 加新列）。
6) Support：`POST /api/support/redeem` body `{code}` → 成功 `{isSupport:true}`；失败 400。代码来源 appsettings `Support:Codes`（数组/逗号串，默认 ["mchub-md3-support"]）；`Support:Usernames` 中的用户名在登录/me 时自动标记 Support（默认空数组或 ["kuaite15"]）。User 加 `IsSupport` 列。
7) `GET /api/hidden-score`（需登录）→ `{score, cap, baseCap:150, recoveryPerDay:1, nextPenalty:{level:"E".."A", min, max}, deductions:[{reason, amount}], rules:{levels:[{min,max,penalty}], penalties:[{level,min,max}], notes:[...]}}`。实现：HiddenScore 表（UserId 唯一、Score 默认150、LastRecoveryDate）；读取时按天数每日 +1 到上限；上限=150-同IP注册账号数扣减（User.RegisterIp 列，注册时记录；现有用户无 IP 不扣）；`>3 -20`、`>5 -30`、`>10 -50`（取最大命中档）。规则按 v5.0 整理版：150~100→E、100~75→D、75~50→C、50~20→B、20~0→A；处罚对应分数 E 1~50、D 10~50、C 20~50、B 50~100、A 100~150。
8) 标语：`GET /api/terms/random?category=auto|daily|festival|all` → `{id,text,category:"festival"|"daily",festivalName?}`；auto=今天若是节日返回该节日官方标语（若该节日无官方标语则回日常），否则日常；随机。`POST /api/terms/submissions`（需登录）body `{text}`：1~20 字（去空白；连续空白合并；拒绝纯空白/超长），服务端限流（同一用户）：1 秒内最多 3 次、每天最多 15 次（UTC+8 日界）、每次投稿后 96 分钟内不再允许（即每天最多 15 次，每次消耗一个机会）；超限返回 429 中文 message 并带 `retryAfterSeconds`；成功 201 `{id,status:"pending"}`。数据表 Term(Id,Text,Category "festival"|"daily",FestivalName?,Weight,Active,Official bool,CreatedAt)、TermSubmission(Id,UserId,Text,Status,Category,CreatedAt)。
   - 农历算法：C# 实现 1900–2100 农历（经典 lunarInfo 表），支持春节(正月初一)、元宵(正月十五)、龙抬头(二月初二)、上巳(三月初三)?、端午(五月初五)、七夕(七月初七)、中元(七月十五)、中秋(八月十五)、重阳(九月初九)、腊八(腊月初八)、小年(腊月廿三)、除夕(腊月最后一天)；公历：元旦1/1、情人节2/14、愚人节4/1、劳动节5/1、青年节5/4、儿童节6/1、建党节7/1、建军节8/1、教师节9/10、国庆节10/1、万圣夜10/31、光棍节11/11、平安夜12/24、圣诞节12/25；节气：清明（公式或表）。节日命中多个取优先级（春节>除夕>中秋>端午>清明>国庆>…）。
   - 种子官方标语（启动时若 Term 表空则写入）：春节「老师们新年快乐呀！」、五一「劳动光荣」、端午「端午安康」、清明「清明时节雨纷纷，路上行人欲断魂。」、中秋「中秋快乐！团团圆圆！」、愚人节「给二傻子买两个瓜子去」、国庆「国庆快乐」、六一「童真是世界给我们的第二份礼物。」；日常：「核电站，轻而易举」「朋友是游戏的最高配置」「小知识：末地烛可以合成」「君临天下」「饮食均衡」「今天的红石也在发光」「愿你今天挖到钻石」等 10+ 条。
9) 好友扩展：`GET /api/friends` 项增 `remark:string, tag:"normal"|"mute"|"special"`（默认 "" 和 "normal"）；`PUT /api/friends/{friendId}/tag` body `{tag?, remark?}`（校验 tag 枚举、remark ≤20 字）；`POST /api/friends/bulk-delete` body `{userIds:[...]}` 删除双向 accepted 好友关系（含 FriendSetting），返回 `{removed:n}`。FriendSetting 表(UserId,FriendUserId,Remark,Tag)。
10) Modrinth 代理（避免浏览器 CORS）：`GET /api/modrinth/search?query=&projectType=mod|shader|datapack|modpack|resourcepack&gameVersion=&loader=&limit=20&offset=0&sort=relevance|downloads|newest` → `{hits:[{projectId,slug,title,description,iconUrl,downloads,author,categories,projectType}], totalHits, offset, limit}`；`GET /api/modrinth/project/{idOrSlug}/versions?gameVersion=&loader=` → `[{id,name,versionNumber,gameVersions,loaders,files:[{filename,url,sha1,size,primary}]}]`；后端转发 api.modrinth.com/v2（带 User-Agent: MChub/1.0 或 config），结果做字段归一；失败返回 502 `{message}`。
   注意：`projectType` 传 datapack 时 Modrinth facets 用 `project_type:datapack`；shader 用 `project_type:shader`；modpack 用 `project_type:modpack`。
11) `appsettings.json` 增加 `Support{Codes,Usernames}`、`Modrinth{BaseUrl:"https://api.modrinth.com/v2"}`。

## D. 前端（wwwroot，完全重写）
文件：index.html + style.css + js/*.js（可拆分：i18n.js、core.js、start.js、downloads.js、versions.js、channel.js、rooms.js、settings.js、about.js、app.js；纯静态、无构建）。
- 页面骨架：自定义顶栏（拖动区=顶栏空白处、mousedown 发 `{cmd:"window",action:"drag"}`；双击顶栏发 maximize；右侧 — □ × 按钮发 window minimize/maximize/close；非桌面壳（浏览器）时隐藏窗口按钮）；左侧侧栏（启动、下载▾[原版游戏、版本管理、光影包、整合包、MOD / 数据包]、联机房间、游戏频道▾[邮箱、贴吧、好友、交友广场]、底部：设置、关于）；主内容区；底部状态栏（MChub 账号状态、MC 账号（离线: xxx）、AI 提示「资讯内容由 AI 辅助生成，请仔细甄别。」）；toast；登录/注册浮层（保留现有 serverUrl/email/password/username 登录注册流程与「切换为注册/登录」；未登录可浏览本地页面，社区/好友/房间/投稿/隐藏分等需登录时提示）。桌面壳通过 `window.chrome.webview` 收发消息（安全判断存在性，浏览器环境降级：无壳时下载/启动等按钮禁用或隐藏，显示提示「请在桌面客户端中使用」）。
- 启动页：标语条；小组件画布（默认时钟+日期，支持 添加/拖动/缩放/删除/置顶；布局存 localStorage `mchub.widgets.v1`）；底部：MC 账号区（头像/ID/类型标签，点击可改离线用户名=调用 set-config）、版本区（图标+版本名、版本管理按钮、启动游戏按钮；无版本→「下载」跳原版游戏）、启动游戏调用桥 launch（带 username/memoryMb/isolation/speedLimitKb）；运行中显示停止按钮+日志？可保留游戏日志折叠区（可选）。启动加载时显示标语（来自 /api/terms/random，失败回退本地默认）。
- 下载页：原版游戏（分类筛选 全部/正式版/测试版/愚人节版/旧版，搜索，列表含安装按钮、已安装标记；选中版本后「安装到本地」；进度条流动动效+百分比+速度+剩余时间；取消；安装后状态刷新）；版本管理（本地已安装版本列表 + 注入器安装 Fabric/Forge/NeoForge + 打开目录 + 启动/设为启动版本；安装新版本链接）；光影包（Modrinth 搜索+筛选 版本/名称；目标版本选择；安装到 shaderpacks）；MOD / 数据包（tab：MOD | 数据包；筛选 版本/注入器/名称/来源 Modrinth|CurseForge；CurseForge 占位说明；安装到对应目录）；整合包（Modrinth 整合包搜索 + 安装 mrpack；版本 ZIP 导入/导出按钮）；下载动效：进度条 CSS 流动、图标动画、悬浮显示进度/剩余时间/速度（例 98%、3MB/s）。所有下载按钮根据桌面壳/登录/选中版本状态禁用提示。
- 游戏频道：好友（QQ 风格：左列表 搜索/添加好友/待处理请求/好友项含备注+标签+在线状态+标签切换 免打扰/正常/特别关注、批量删除；右私聊气泡、输入框、发送、自动刷新 3s）；邮箱/贴吧/交友广场：占位页（标题+「即将上线」说明+可返回）。
- 联机房间：沿用现有创建/大厅/我的房间/成员/心跳/离开/关闭/复制地址；布局适配新侧栏。
- 设置页：仿 Win10 左右分栏，13 个分类如上；每个分类右侧真实交互；设置读写：登录→ /api/me/settings，未登录→localStorage `mchub.settings.v1`；本地/壳设置同步（language、主题色、背景、版本隔离、内存、限速、离线用户名、Java 选择、自动下载 Java）。主题：`data-theme-color` 应用到 CSS 变量（cyan/blue/purple/pink/gold/green/red 等）；背景预设应用到启动页/整体。语言：i18n 字典四语，`data-i18n` 或 t() 渲染全部文案（含按钮/title/placeholder/提示）。记忆账号/多账号/免登录：localStorage 存 account 列表与 token；登录页显示已记账号可一键登录（免登录项直接进入）。
- 关于页：按上方文案；成员列表；彩蛋招人广告；开源致谢（PCL 协议/DeepSeek API）。
- 兼容浏览器测试：无 `window.chrome.webview` 时页面主体（登录/好友/私聊/联机/下载列表/版本库/设置/关于/标语）仍可渲染与操作，需要壳的命令显示提示。i18n 四语、主题色、背景、键盘 Esc 关弹窗等基础体验。
- 验收：`http://127.0.0.1:5080/` 浏览器与桌面 exe 均可打开；截图核对启动页/下载/版本/设置/好友/私聊/联机/关于 全部渲染无错。

## E. 分工与边界（写作用域）
- frontend-dev：只写 `G:\mchub\backend\MChub.Server\wwwroot\**`（index.html、style.css、js/*）。不改后端 C#、不改桌面壳。
- backend-dev：只写 `G:\mchub\backend\MChub.Server\**` 除 `wwwroot\**`（Program.cs、Data/Entities.cs、Data/AppDbContext.cs、Endpoints/*.cs、Contracts.cs、appsettings.json、新增文件如 Services/LunarCalendar.cs、Endpoints/TermEndpoints.cs、SettingsEndpoints.cs、ModrinthEndpoints.cs、HiddenScoreEndpoints.cs、SupportEndpoints.cs）。可运行 `dotnet build` 与临时 `dotnet run --urls http://127.0.0.1:5091` + curl 自测（不要占 5080）。
- shell-dev：只写 `G:\mchub\src\MChub.Desktop\**`、`G:\mchub\src\MChub.Core\**`（按需：DownloadEngine 限速、McPaths/Config 路径、Fabric/Forge installer 暴露方法）；可编译 `dotnet build src/MChub.Desktop/MChub.Desktop.csproj`；发布到 `G:\mchub\dist\MChubWeb`（`dotnet publish ... -o dist\MChubWeb -c Release`，保持现有发布方式与文件夹名；仅在需要时）。
- 不改 `G:\mchub\docs\**`、`_setup\**`、`tools\**`、`tests\**`（集成测试由 lead 做）。
- 完成后在任务里写：改了哪些文件、构建结果、已知问题/未完成项。
