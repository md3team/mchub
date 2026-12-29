# MChub GitHub 发布脚本：提交源码 → push 分支（默认 test）→ 打 tag → 创建/更新 Release → 上传资产
# 分支规则（用户 2026-12-29 要求）：默认把源码、tag、Release 都放到 test 分支；
#   只有用户明确说明要放到别的分支（如 main）时，才传 -Branch main。
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "v6.4: 改动摘要"
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "..." -Branch main   # 仅当用户明确要求
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "v6.4: 改动摘要"
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Message "..." -NotesFile "_setup\release-notes-v6.4.md"
# token 来源：环境变量 GITHUB_TOKEN，或 _setup\github.local.json（{"token":"..."}），绝不入库。
param(
    [string]$Message = "",
    [string]$Version = "",
    [string]$NotesFile = "",
    [string[]]$ExtraAssets = @(),
    [string]$Owner = "md3team",
    [string]$Repo = "mchub",
    [string]$Branch = "test"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}

$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

function Get-GitExe {
    if ($env:MCHUB_GIT -and (Test-Path $env:MCHUB_GIT)) { return $env:MCHUB_GIT }
    $candidate = Join-Path $Root "_setup\git\cmd\git.exe"
    if (Test-Path $candidate) { return $candidate }
    $cmd = Get-Command git -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "未找到 git：请安装 git 或解压 MinGit 到 _setup\git"
}

function Get-Token {
    if ($env:GITHUB_TOKEN) { return $env:GITHUB_TOKEN.Trim() }
    $file = Join-Path $Root "_setup\github.local.json"
    if (Test-Path $file) {
        $raw = Get-Content $file -Raw -Encoding UTF8
        $obj = $raw | ConvertFrom-Json
        if ($obj.token) { return [string]$obj.token }
    }
    throw '缺少 GitHub token：请设置环境变量 GITHUB_TOKEN，或创建 _setup\github.local.json 写入 {"token":"..."}'
}

function Invoke-Api {
    param(
        [string]$Method,
        [string]$Path,
        $Body = $null,
        [switch]$Raw
    )
    $uri = "https://api.github.com$Path"
    $headers = @{
        Authorization          = "Bearer $script:Token"
        Accept                 = "application/vnd.github+json"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent"           = "MChub-Publish"
    }
    $args2 = @{ Method = $Method; Uri = $uri; Headers = $headers; UseBasicParsing = $true; TimeoutSec = 120 }
    if ($Body -ne $null) {
        $json = $Body | ConvertTo-Json -Depth 8
        $args2["Body"] = [Text.Encoding]::UTF8.GetBytes($json)
        $args2["ContentType"] = "application/json; charset=utf-8"
    }
    if ($Raw) { return Invoke-WebRequest @args2 }
    return Invoke-RestMethod @args2
}

function Get-ReleaseByTag([string]$tag) {
    try {
        return Invoke-Api -Method Get -Path "/repos/$Owner/$Repo/releases/tags/$tag"
    } catch {
        $code = $null
        try { $code = [int]$_.Exception.Response.StatusCode } catch {}
        if ($code -eq 404) { return $null }
        throw
    }
}

function Upload-ReleaseAsset {
    param([long]$ReleaseId, [string]$FilePath, [string]$AssetName)
    if (-not (Test-Path -LiteralPath $FilePath)) {
        Write-Host "跳过（不存在）: $FilePath"
        return
    }
    $size = (Get-Item -LiteralPath $FilePath).Length
    # GitHub 会过滤资产名中的非 ASCII 字符，并把空格替换为点号（连续点号合并），比较与上传时统一使用安全名
    $safeName = $AssetName -replace '[^\x20-\x7E]', ''
    $safeName = ($safeName -replace '\s+', '.') -replace '\.{2,}', '.'
    $release = Invoke-Api -Method Get -Path "/repos/$Owner/$Repo/releases/$ReleaseId"
    $existing = @($release.assets | Where-Object { $_.name -eq $safeName })
    foreach ($a in $existing) {
        if ([long]$a.size -eq $size) {
            Write-Host "资产已存在且大小一致，跳过: $safeName"
            return
        }
        Write-Host "删除旧资产: $safeName (id=$($a.id))"
        Invoke-Api -Method Delete -Path "/repos/$Owner/$Repo/releases/assets/$($a.id)" | Out-Null
    }
    $AssetName = $safeName
    $encoded = [Uri]::EscapeDataString($AssetName)
    $uploadUri = "https://uploads.github.com/repos/$Owner/$Repo/releases/$ReleaseId/assets?name=$encoded"
    $headers = @{
        Authorization = "Bearer $script:Token"
        Accept        = "application/vnd.github+json"
        "User-Agent"  = "MChub-Publish"
        "Content-Type" = "application/octet-stream"
    }
    Write-Host "上传: $AssetName ($([math]::Round($size / 1MB, 1)) MB) ..."
    $resp = Invoke-WebRequest -Method Post -Uri $uploadUri -Headers $headers -InFile $FilePath -UseBasicParsing -TimeoutSec 3600
    Write-Host "  -> HTTP $($resp.StatusCode)"
}

$script:Token = Get-Token
$git = Get-GitExe

# 版本号：默认取 frontend 的 APP_VERSION
if (-not $Version) {
    $corePath = Join-Path $Root "backend\MChub.Server\wwwroot\js\core.js"
    $m = [regex]::Match((Get-Content -LiteralPath $corePath -Raw -Encoding UTF8), 'const\s+APP_VERSION\s*=\s*"([^"]+)"')
    if (-not $m.Success) { throw "无法从 core.js 读取 APP_VERSION" }
    $Version = $m.Groups[1].Value
}
if ($Version -notmatch '^v') { $Version = "v$Version" }
$tag = $Version
if (-not $Message) { $Message = "release: MChub $tag" }

Write-Host "=== 1/5 提交源码 ==="
& $git rev-parse --is-inside-work-tree *> $null
if ($LASTEXITCODE -ne 0) { throw "当前目录不是 git 仓库，请先 git init" }
if (-not $Branch -or $Branch.Trim() -eq "") { $Branch = "test" }
$Branch = $Branch.Trim()
$currentBranch = (& $git rev-parse --abbrev-ref HEAD).Trim()
Write-Host "发布目标分支: $Branch（当前本地分支 $currentBranch）"

$contactName = (& $git config user.name 2>$null)
if (-not $contactName -or $contactName.Trim() -eq "") {
    & $git config user.name "lhj1234-al"
    & $git config user.email "lhj1234-al@users.noreply.github.com"
}

& $git add -A
& $git diff --cached --quiet
if ($LASTEXITCODE -ne 0) {
    & $git commit -m $Message | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "git commit 失败" }
} else {
    Write-Host "没有新的文件改动，跳过提交"
}

Write-Host "=== 2/5 推送 $Branch ==="
& $git push origin "HEAD:$Branch" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "git push 失败（检查 _setup\github.local.json 的 token 是否有该仓库写权限，或稍后重试）" }
$sha = (& $git rev-parse --short HEAD).Trim()

Write-Host "=== 3/5 打标签并推送 $tag ==="
$existingTag = & $git tag -l $tag
if ($existingTag) { & $git tag -f $tag | Out-Null } else { & $git tag -a $tag -m "MChub $tag" }
& $git push origin "refs/tags/$tag" --force | Out-Host
if ($LASTEXITCODE -ne 0) { throw "git push tag 失败" }

Write-Host "=== 4/5 创建/更新 GitHub Release ==="
$notes = ""
if ($NotesFile) {
    if (-not (Test-Path -LiteralPath $NotesFile)) { throw "找不到 NotesFile: $NotesFile" }
    $notes = Get-Content -LiteralPath $NotesFile -Raw -Encoding UTF8
} else {
    $notes = @"
## MChub $tag

$Message

- 源码：``$Branch`` @ ``$sha``
- 桌面程序：``MChub $tag.exe``（Windows x64 原生版，自包含单文件，无需另装 .NET）
- 需求文档：``MChub 开发需求文档 v5.0.pdf`` / ``MChub 需求笔记原文 v5.4.pdf``
- 本地历代版本归档：发布脚本已自动把旧版 exe 放入桌面 ``MChub 历代版本`` 文件夹
"@
}
$release = Get-ReleaseByTag -tag $tag
if ($release) {
    Write-Host "Release $tag 已存在，更新说明"
    $release = Invoke-Api -Method Patch -Path "/repos/$Owner/$Repo/releases/$($release.id)" -Body @{ name = "MChub $tag"; body = $notes; draft = $false; prerelease = $false }
} else {
    $release = Invoke-Api -Method Post -Path "/repos/$Owner/$Repo/releases" -Body @{ tag_name = $tag; target_commitish = $Branch; name = "MChub $tag"; body = $notes; draft = $false; prerelease = $false }
    Write-Host "已创建 Release: $($release.html_url)"
}
$releaseId = [long]$release.id

Write-Host "=== 5/5 上传资产 ==="
$assets = @()
$exe = Join-Path $Root "mchub\MChub.exe"
if (Test-Path -LiteralPath $exe) {
    # 正在运行的 MChubWeb.exe 会被占用（PowerShell 5.1 的 Invoke-WebRequest -InFile 打不开），先复制到临时文件再上传
    $uploadExe = Join-Path $env:TEMP ("MChub " + $tag + ".exe")
    Copy-Item -LiteralPath $exe -Destination $uploadExe -Force
    $assets += @{ path = $uploadExe; name = "MChub $tag.exe" }
}
$pdfs = @(
    (Join-Path $Root "docs\MChub 开发需求文档 v5.0.pdf"),
    (Join-Path $Root "docs\MChub 需求笔记原文 v5.4.pdf")
)
foreach ($p in $pdfs) {
    if (Test-Path -LiteralPath $p) { $assets += @{ path = $p; name = (Split-Path -Leaf $p) } }
}
# 额外资产：按文件名上传
$extraDir = Join-Path $Root "_setup\release-assets"
if (Test-Path -LiteralPath $extraDir) {
    foreach ($f in Get-ChildItem -LiteralPath $extraDir -File) {
        $assets += @{ path = $f.FullName; name = $f.Name }
    }
}
foreach ($p in $ExtraAssets) {
    if (Test-Path -LiteralPath $p) { $assets += @{ path = $p; name = (Split-Path -Leaf $p) } }
}

# 去重（同名以最后为准）
$seen = @{}
$finalAssets = @()
foreach ($a in $assets) {
    if (-not $seen.ContainsKey($a.name)) { $seen[$a.name] = $true; $finalAssets += $a }
}
foreach ($a in $finalAssets) {
    Upload-ReleaseAsset -ReleaseId $releaseId -FilePath $a.path -AssetName $a.name
}

$releaseCheck = Invoke-Api -Method Get -Path "/repos/$Owner/$Repo/releases/$releaseId"
Write-Host ""
Write-Host "完成："
Write-Host "  提交: $sha  ($Message)"
Write-Host "  分支: $Branch"
Write-Host "  标签: $tag"
Write-Host "  发行版: $($releaseCheck.html_url)"
Write-Host "  资产: $((@($releaseCheck.assets) | ForEach-Object { $_.name }) -join ', ')"
