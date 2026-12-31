# MChub 开发约定（给后续维护者 / AI Agent）

## 发布规则（必须遵守）

用户要求：**每次完成一次改动，都要把源代码上传到 GitHub（<https://github.com/md3team/mchub>）并创建一个发行版（Release）。**

**分支（用户 2026-12-29 明确要求）：默认把「上传的源代码、git tag、GitHub Release」都放到 `test` 分支；除非用户明确说明要发到别的分支（例如 main），一律用 `test`。** `tools\publish-github.ps1` 默认 `-Branch test`；本地工作分支保持在 `test`（tracking `origin/test`）；只有用户明确说明时才可 `-Branch main`。

**公开上传内容不提内部后台（用户 2026-12-31 要求）：README、commit message、GitHub Release 说明等对外可见的内容里，不要提及「管理后台 / 管理站 / admin 面板」及其入口或地址；涉及注册只写「邀请码注册（凭一次性邀请码）」。** 邀请码由内部后台生成、查看与作废（`/api/admin/invite-codes`）。

每次改动完成后按顺序执行：

1. **本地验证**：后端 `dotnet build backend/MChub.Server/MChub.Server.csproj` / `dotnet test tests/MChub.Tests/MChub.Tests.csproj`；前端可用 `node --check` 校验；桌面壳改动需 `dotnet publish` 并实机启动验证。
2. **更新交付文档**：在 `docs/MChub v6.0 开发交付说明.md` 追加/更新版本小节（改动点、涉及文件、验证结果、发布与归档）。
3. **递增版本号**：`backend/MChub.Server/wwwroot/js/core.js` 中的 `APP_VERSION`（如 `"v6.3"` → `"v6.4"`）。版本号即 git tag 与 Release 标题。
4. **本机归档历代版本并发布桌面壳**：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File G:\mchub\_setup\publish-release.ps1 -Publish
   ```
   脚本会：停止运行中的 MChubWeb → 把当前 exe 归档到 `D:\Users\LHJ20\Desktop\MChub 历代版本\` → `dotnet publish` 新版桌面壳 → 复制到 `G:\mchub\mchub\MChubWeb.exe` → 更新 `versions.json` → 重启壳。若只改前端/后端、未改壳，exe 内容不变时归档脚本不会重复生成同名文件。
5. **部署到服务器**（前端 / 后端改动都需要上线验证）：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File G:\mchub\_setup\deploy-wwwroot.ps1
   ```
   后端改动按交付说明中的服务器发布步骤（`dotnet publish backend/MChub.Server -c Release -r linux-x64 --self-contained true -o _setup/publish-linux` → tar → Posh-SSH → `/opt/mchub` → `chmod +x MChub.Server` → `systemctl restart mchub-api`）。服务器公网地址 `http://189.24.77.6:8099/`。
6. **上传 GitHub 并创建 Release**：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File G:\mchub\tools\publish-github.ps1 -Message "v6.4: 本次改动摘要"
   ```
   脚本自动：`git add -A` → commit → push `test`（默认 `-Branch test`；仅当用户明确要求时才可 `-Branch main`）→ 打标签（`APP_VERSION`）→ 创建/更新 GitHub Release（`target_commitish` 设为发布分支，附加 `MChub.exe`、需求文档 PDF 等资产）。
   - token 只保存在 `_setup\github.local.json`（`{"token":"..."}`，已被 `.gitignore` 忽略）或环境变量 `GITHUB_TOKEN`；**绝不**写进仓库、脚本或文档。
   - `git` 位于 `_setup\git\cmd\git.exe` (MinGit 2.56.1)；Windows 凭据存于 `%USERPROFILE%\.git-credentials`（`credential.helper store`）。
7. **绝不提交**：`_setup/`、`mchub/`、`minecraft/`、`MD3/`、`dist/`、`publish/`、`publish-linux/`、`**/bin/`、`**/obj/`、`*.db*`、`*.log`、`_doc.txt`、`_read_docx.py`。

## 代码约定

- 前端在 `backend/MChub.Server/wwwroot/`：无构建步骤的纯原生 JS + CSS；页面逻辑在各 `js/*.js`，四语词典 `js/lang/{zh-c,en-c,fr-c,ru-c}.js` 加键时四份同步；新 JS 文件需在 `index.html` 中按依赖顺序引入。
- 桌面壳在 `src/MChub.Desktop/`（WinForms + WebView2；`LocalBridge.cs` 是前后端桥）；核心库在 `src/MChub.Core/`；旧 WinUI 原型在 `src/MChub/`（不再发布，仅保留参考）。
- 后端 ASP.NET Core 11 + EF Core：入口 `backend/MChub.Server/Program.cs`，端点 `Endpoints/*.cs`，表结构与迁移 `Data/SchemaMigrator.cs`，实体 `Data/Entities.cs`。改数据库结构后必须补迁移并兼容旧库。
- 不要移除已有功能；改 UI 布局以手写草图 `docs/手写原图/` 与 `docs/MChub 开发需求文档 v5.0.pdf` 为准。
- `docs/` 与 `_setup/` 中的测试账号、服务器地址、兑换码属于内部信息：仓库保持 Private，勿外传。

## 常用验证命令

```powershell
# 后端构建
dotnet build G:\mchub\backend\MChub.Server\MChub.Server.csproj
# 单元测试
dotnet test G:\mchub\tests\MChub.Tests\MChub.Tests.csproj
# 前端语法检查（node 路径示例）
& "C:\Users\lhj\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe" --check G:\mchub\backend\MChub.Server\wwwroot\js\store.js
```
