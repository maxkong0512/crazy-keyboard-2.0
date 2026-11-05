# Crazy Keyboard API

这是 Crazy Keyboard 的第一阶段 ASP.NET Core 后端：

- 手机号 + 邮箱 + 密码注册，手机号和邮箱均必填；
- 注册时检查手机号和邮箱唯一性，并由数据库唯一索引兜底；
- 手机号或邮箱 + 密码登录；
- SQLite 数据库；
- JWT 登录令牌；
- `/api/auth/me` 会话恢复；
- `/api/subscription/status` 订阅状态；
- 微信、Google、Apple 第三方登录预留接口；
- `PhoneVerifiedAt` 为后续短信验证预留字段。
- 文章目录、文集目录、文章搜索、文集搜索和文章元数据 API；
- 从服务器内容目录读取 `catalog.json`、文集 JSON 和文章 JSON。
- 用户累计通过字符数、累计完成文章轮数和服务器计算的头像等级；
- 打字统计增量事件使用 `clientEventId` 做幂等去重。
- 开始练习前读取服务器推荐的 Fighter；PlayScene 再使用现有 Addressables 服务下载资源。

## 本地运行

先修改 `appsettings.json` 中的 `Jwt:Key`，或通过环境变量覆盖：

```bash
export Jwt__Key='至少32字节的随机密钥'
dotnet restore
dotnet run
```

首次启动会自动创建 `crazy-keyboard.db`。正式环境建议改为 EF Core migrations，不要把生产数据库提交到 Git。

## ECS 部署

在本地发布：

```bash
dotnet publish -c Release -o publish
```

将 `publish/` 内容上传到服务器，例如：

```text
/var/www/crazy-keyboard-api/CrazyKeyboard.Api/publish
```

服务器上设置生产密钥（不要写入 Git）：

```bash
sudo systemctl edit crazy-keyboard-api
```

加入：

```ini
[Service]
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=Jwt__Key=替换为至少32字节随机密钥
Environment=Content__RootPath=/var/www/crazy-keyboard-content
Environment=Content__CatalogPath=/var/www/crazy-keyboard-content/catalog.json
Environment=Content__ArticlesPath=/var/www/crazy-keyboard-content/articles
Environment=Content__CollectionsPath=/var/www/crazy-keyboard-content/collections
Environment=Content__AudioPath=/var/www/crazy-keyboard-content/audio
Environment=Content__MenuBackgroundsPath=/var/www/crazy-keyboard-content/menu-backgrounds
Environment=Fighters__DefaultRecommendationId=Hero_Kiro
Environment=Fighters__CatalogRevision=1
```

systemd 的 `ExecStart` 应指向：

```ini
/usr/bin/dotnet /var/www/crazy-keyboard-api/CrazyKeyboard.Api/publish/CrazyKeyboard.Api.dll
```

然后：

```bash
sudo systemctl daemon-reload
sudo systemctl restart crazy-keyboard-api
sudo systemctl status crazy-keyboard-api
```

Nginx 的 HTTPS `location /` 继续反向代理到本机 ASP.NET Core 端口，例如 `http://127.0.0.1:5000`。重新加载前执行：

```bash
sudo nginx -t && sudo systemctl reload nginx
```

## 接口

```text
GET  /health
POST /api/auth/register
POST /api/auth/login
GET  /api/auth/me
POST /api/auth/logout
GET  /api/subscription/status
POST /api/auth/external/wechat
POST /api/auth/external/google
POST /api/auth/external/apple
GET  /api/v1/menu/collections
GET  /api/v1/search/articles?q=关键词
GET  /api/v1/search/collections?q=关键词
GET  /api/v1/collections/{collectionId}
GET  /api/v1/articles/metadata?ids=articleId1,articleId2
GET  /api/v1/articles/{articleId}/content
GET  /api/v1/articles/{articleId}/audio/catalog
GET  /api/v1/articles/{articleId}/audio/{voiceId}/manifest
GET  /api/v1/articles/{articleId}/audio/{voiceId}/{fileName}
GET  /api/v1/profile/typing-statistics
POST /api/v1/profile/typing-statistics/events
GET  /api/v1/menu/background
GET  /api/v1/menu/background/image/{fileName}
GET  /api/v1/fighters/recommendation
```

`/api/v1/fighters/recommendation` 需要登录并通过有效订阅验证，返回 `fighterId` 和
`catalogRevision`。修改服务器推荐角色时，只需更新 systemd 环境变量或发布目录中的
`appsettings.json` 后重启 API；Unity 在点击开始练习时读取该 ID。若接口不可用、未返回
ID 或请求失败，客户端依次使用上一次成功使用的 Fighter，最后回退到 `Hero_Kiro`。

打字统计接口需要登录并通过有效订阅验证。客户端每次提交验证通过字符数时上传增量；文章完成时再上传一次 `articleCompleted: true`、`acceptedCharacters: 0` 的事件。服务器累加统计并根据总通过字符数计算头像等级：0-999 为 1 级，1000-9999 为 2 级，10000-99999 为 3 级，100000 及以上为 4 级。

菜单背景目录为服务器内容目录下的 `menu-backgrounds/`。目录中放置 `menu-background.json` 和对应图片，例如：

```json
{
  "backgroundId": "main_menu",
  "version": "2026-11-05-01",
  "fileName": "main-menu.png"
}
```

菜单背景接口同样要求登录和有效订阅。Unity 进入 Menu 和点击开始练习时会后台检查，不等待下载完成；未配置、版本未更新或下载失败时继续使用 Inspector 中绑定的默认背景。

## 第一阶段内容目录

在服务器上创建独立的内容目录，不要把文章资源放进 API 发布目录：

```text
/var/www/crazy-keyboard-content/
├── catalog.json
├── articles/
├── collections/
├── covers/
├── audio/
└── menu-backgrounds/
```

将现有客户端资源中的以下文件复制到服务器对应位置：

```text
Assets/StreamingAssets/ForwardStrike/catalog.json       -> catalog.json
Assets/StreamingAssets/ForwardStrike/articles/*.json   -> articles/
Assets/StreamingAssets/ForwardStrike/collections/*.json -> collections/
```

第一阶段接口要求携带登录后的 JWT：

```bash
curl -i https://api.crazykeyboard.cn/api/v1/menu/collections \
  -H "Authorization: Bearer YOUR_TOKEN"
```

当前阶段只完成接口和文件读取，不要求立即删除 Unity 客户端内置资源；待 Unity 客户端切换到 `RemoteServer` 并完成联调后，再删除本地完整目录。

注册：

```bash
curl -i -X POST https://api.crazykeyboard.cn/api/auth/register \
  -H 'Content-Type: application/json' \
  -d '{"phone":"13800138000","email":"test@example.com","password":"Test123456!"}'
```

登录：

```bash
curl -i -X POST https://api.crazykeyboard.cn/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"account":"13800138000","password":"Test123456!"}'
```

携带 Token 查询当前用户：

```bash
curl -i https://api.crazykeyboard.cn/api/auth/me \
  -H "Authorization: Bearer YOUR_TOKEN"
```

## 唯一性与错误码

- 重复手机号：`409 phone_already_registered`；
- 重复邮箱：`409 email_already_registered`；
- 格式错误：`400`；
- 密码错误或账号不存在：`401`。

## 未来增加短信验证的改动范围

不会推翻当前用户表或登录接口。当前已经保留 `PhoneVerifiedAt`，后续主要增加：

1. `PhoneVerificationChallenge` 表：手机号、验证码哈希、过期时间、尝试次数、用途；
2. 短信供应商适配器，例如 `ISmsSender`；
3. `POST /api/auth/send-phone-code`；
4. `POST /api/auth/verify-phone-code`；
5. 注册流程增加“验证码验证成功”条件；
6. Unity 注册 UI 增加验证码输入框和倒计时；
7. 防刷限制、IP/手机号频率限制和验证码错误次数限制。

如果以后只要求“注册时验证手机号”，改动中等；如果还要求登录时短信验证码、找回密码和换绑手机号，则需要扩展认证流程，但数据库基础不需要推翻。
