# ForwardStrike 远程 Fighter：Addressables 与服务端目录

## 已交付代码

Unity 客户端新增两份脚本：

- `Assets/Scripts/ForwardStrike/ForwardStrikeRemoteFighterModels.cs`：服务端目录模型与进度事件数据。
- `Assets/Scripts/ForwardStrike/ForwardStrikeAddressablesFighterService.cs`：授权目录请求、Addressables 目录更新、版本检查、依赖下载进度、缓存命中和 Fighter 实例创建/切换。

`ForwardStrikeFighterGroupController` 已提供远程切换接入口。在目标游戏场景的 Fighter Group Inspector 开启 `Use Addressables Runtime Loading`；如果没指定服务组件，运行时会自动在该组对象添加 `ForwardStrikeAddressablesFighterService`。现有角色继续作为首个 Fighter；远程加载成功后才替换，不会在下载失败时隐藏当前角色。此模式为显式 opt-in，不会改变现有场景默认行为。

进度 UI 可订阅 `ForwardStrikeAddressablesFighterService.ProgressChanged`。事件对象含 `fighterId`、`stage`、0–1 的 `progress`、`downloadedBytes`、`totalBytes` 和本地化提示 `message`。`CatalogRefreshed` 提供服务端返回的完整 Fighter 清单；未授权角色可显示锁定状态，但客户端不会加载它们。

服务默认在场景启动后刷新一次目录；Inspector 可把 `Catalog Refresh Interval Seconds` 设为大于 0 的秒数以轮询拉取目录修订。当前实现是客户端轮询，不是 WebSocket/SSE 主动推送；切换角色时仍会重新向服务器校验权限，因此轮询结果只用于更新列表，不作为授权凭据。若需服务端实时主动推送，需将项目现有后端事件通道接入 `RefreshCatalog()`，当前 Unity 仓库没有该后端实现。

## Addressables 配置和发布

1. Unity Package Manager 安装 `com.unity.addressables`（本项目 manifest 固定使用 `2.3.16`）。打开 Addressables Groups，创建远程内容组；把每个 Fighter Prefab 及其独有动画、材质、音频等依赖放入对应 Fighter 内容组，避免把新角色依赖打进必须随客户端发布的本地包。
2. 为每个 Prefab 设置带版本后缀的 Address，例如 `fighter/kiro/v3`，并确保末尾 `/v3` 与服务端 `contentVersion: 3` 一致。修改 Fighter 内容时递增两者。同一 Address key 在服务端目录中大小写敏感；`fighterId` 是逻辑 ID，建议用稳定小写 ASCII，如 `kiro`。
3. Addressables Settings 开启 **Build Remote Catalog**。远程组设置 `Build Path` 为 `RemoteBuildPath`、`Load Path` 为 `RemoteLoadPath`；按平台部署到 HTTPS 地址。远程 catalog 与 bundle 必须使用同一套一致的 build/load profile，内容构建后上传完整 catalog、hash 与 bundles。
4. 启用唯一 Bundle ID 或使用 Addressables 推荐的 Content Update 工作流，确保更新时 bundle/hash 能区分。每次发布新 Fighter 时递增 `catalogRevision`；修改 Fighter 时递增该角色 `contentVersion`。内容回滚也要递增版本号并发布新的 catalog revision，不要把修订号/角色版本降回旧数值。
5. 服务端 `/api/v1/fighters/catalog` 对用户身份和订阅状态做真实授权。返回 `isEntitled=true` 的角色才允许加载；服务端不应相信客户端的订阅缓存。Addressables catalog 与 bundle 地址应限制为受控 HTTPS 域名，在客户端 `trustedAddressablesHosts` 中逐个填入确切 hostname；不得配置通配符。Authorization Bearer 只会附加给这些可信主机，且请求不允许重定向，避免凭证被转发到其他 CDN 域名。
6. 在场景中配置 API Base URL、目录 endpoint、Addressables Fighter Service 和远程 Fighter 出生点。远程 Fighter prefab 应含 `ForwardStrikeFighterController`，并配置它所需的 Animator/物理组件；缺少控制器时运行时会补加默认控制器，但无法自动创建动画器或动画状态机。
7. Build Addressables Content 并将输出部署到所有目标平台对应的远程目录。新增 Fighter 只上传 Addressables 内容、更新 Addressables catalog/hash 并更新服务端清单，无需重发客户端；客户端会先更新 catalog，再下载指定 Address 的依赖。

## 服务端合同

OpenAPI 草案位于 [openapi.yaml](./openapi.yaml)。客户端请求：

```http
GET /api/v1/fighters/catalog
Authorization: Bearer <access-token>
Accept: application/json
```

服务端根据 access token 确认用户，并对每个 Fighter 计算 `isEntitled`。返回清单应短时有效（建议 1–5 分钟），并且 `catalogRevision` 是全局单调递增的整数。订阅到期应即时将相应 `isEntitled` 设为 false，或返回 `403` + `{"code":"subscription_required"}`。不要把可下载 bundle 的永久凭证放入可公开访问的客户端数据。

对于必须严格即时撤权的场景，应让 API/受控 CDN 对 catalog 和 bundle 请求都校验授权，或者使用短时签名地址，并限制签名有效期。此实现默认给 Addressables 请求配置可信域名范围内的 Bearer token；CDN 域名需加入 `trustedAddressablesHosts`，且远程 catalog/bundle URL 仅能指向这些域名并直接响应，不能依赖 HTTP 重定向。客户端已下载的 Addressables 缓存不会在权限失效时自动删除；它不能绕过本实现的服务端目录授权，但任何脱离应用直接读取本机缓存的攻击面仍需通过平台安全/加密策略控制。

## 缓存、版本和失败策略

- 每次请求 Fighter 前，客户端重新向服务器取授权目录；本地 `SubscriptionActive` 或 PlayerPrefs 不是权限依据。
- `catalogRevision` 与每个 Fighter 的 `contentVersion` 都做防回退检查；不支持的最低客户端版本、过期目录、重复 ID、权限缺失、Address 不存在、下载失败或实例化失败均拒绝切换。
- `GetDownloadSizeAsync` 判断 Addressables 缓存命中；缓存未命中时通过 `DownloadDependenciesAsync` 汇报实际字节进度。Addressables 负责 AssetBundle 版本/hash/CRC 校验及缓存；只释放实例句柄，不主动清理下载缓存。
- 当前 Fighter 保持显示到新 Fighter 完成实例化；成功后才切换并释放由远程服务创建的旧实例。失败时恢复旧 Fighter，不改变其选择状态。
- 初始连接/服务端目录校验失败时按失败关闭处理。已缓存内容不等于仍有订阅权限；离线使用若未来需要，应由服务端签发具备短有效期的离线授权凭证，不能用永久本地布尔值替代。

## 官方 API 参考

实现按 Addressables 2.3 系列 API 编写：Unity 官方[安装指南](https://docs.unity.cn/Packages/com.unity.addressables%402.3/manual/installation-guide.html)说明包安装后需要创建 Addressables Settings；[远程 catalog 运行时管理](https://docs.unity3d.com/Packages/com.unity.addressables@2.3/manual/LoadContentCatalogAsync.html)说明 catalog 检查与更新流程及其请求阻塞影响；[依赖预下载文档](https://docs.unity.cn/Packages/com.unity.addressables%402.3/manual/DownloadDependenciesAsync.html)说明 `GetDownloadSizeAsync` 的缓存命中语义以及 `GetDownloadStatus` 的字节进度用途。工程代码通过 `CheckForCatalogUpdates` 和 `UpdateCatalogs` 更新远程目录，在 `DownloadDependenciesAsync` 完成后再实例化 Addressable Fighter。

## 版本依赖与检查

项目 `Packages/manifest.json` 增加 Addressables 2.3.16 依赖。需在 Unity Package Manager 完成包解析后再运行 Unity 编译检查。服务器、CDN、Addressables Profile 和订阅数据库不在此 Unity 仓库内，因此此交付定义并实现客户端/API 合约，但不会声称已经部署服务器或上传内容。
