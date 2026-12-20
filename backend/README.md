# MChub.Server

MChub 平台后端（Phase 1 第一批最小闭环）：账号注册/登录/刷新、好友请求与列表、私聊消息、举报。

## 技术栈

- ASP.NET Core 11 Minimal API（.NET 11）
- EF Core 11：本地默认 SQLite，生产可切 PostgreSQL（按连接串自动选择 provider）
- 认证：自实现 HS256 JWT（access token 2 小时）+ 数据库 Refresh Token（30 天，刷新时轮换）
- 密码：PBKDF2-SHA256，120k 迭代，每用户随机盐

## 本地开发（SQLite，零依赖）

```powershell
cd backend\MChub.Server
dotnet run
# 默认 http://0.0.0.0:5080，数据库文件 mchub.db
```

环境变量可覆盖：

| 变量 | 说明 |
| --- | --- |
| `ConnectionStrings__Default` | 连接串；默认 `Data Source=mchub.db`；含 `Host=`/`Server=` 时用 PostgreSQL |
| `Jwt__Secret` | JWT 签名密钥，至少 32 字符 |
| `ASPNETCORE_URLS` | 监听地址 |

## Docker / PostgreSQL 部署

```bash
cd backend
export POSTGRES_PASSWORD='替换为强密码'
export JWT_SECRET='替换为至少32字符的随机密钥'
docker compose up -d --build
# API: http://<服务器IP>:5080
```

容器内 API 通过 `Host=db` 连 PostgreSQL，数据存 `pgdata` 卷。首次启动 `EnsureCreated` 自动建表（无迁移脚本；正式迭代建议改用 EF Core Migrations）。

## API 一览

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/health` | 健康检查 |
| POST | `/api/auth/register` | 注册（email/username/password） |
| POST | `/api/auth/login` | 登录，返回 accessToken/refreshToken |
| POST | `/api/auth/refresh` | 用 refreshToken 换新 token 对 |
| GET | `/api/me` | 当前用户（Bearer） |
| GET | `/api/friends` | 好友列表（在线=5 分钟内有活动） |
| GET | `/api/friends/requests` | 收到的好友请求 |
| POST | `/api/friends/requests` | 发送好友请求（按用户名） |
| POST | `/api/friends/requests/{id}/accept` | 接受请求 |
| DELETE | `/api/friends/{userId}` | 删除好友 |
| GET | `/api/messages/{otherUserId}` | 拉取与某好友的消息（limit/before） |
| POST | `/api/messages/{otherUserId}` | 发送私聊消息（1-2000 字符） |
| POST | `/api/reports` | 举报（类别/描述/可选目标用户） |

## 安全与合规说明

- 内测阶段客户端使用 HTTP 直连，**传输未加密**；上线前必须配置域名 + TLS（nginx/caddy 反代）。
- `Jwt__Secret` 与数据库密码只通过环境变量注入，不要写入仓库。
- 离线登录仅生成本地 legacy 会话，不注入 Authlib、不伪造正版认证；微软登录使用 OAuth 2.0 设备代码流，token 仅存本机。
