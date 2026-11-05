# 微信、Google、Apple 登录预留

当前三个接口返回 `501 Not Implemented`，只是稳定预留路由，不会伪造第三方登录成功：

```text
POST /api/auth/external/wechat
POST /api/auth/external/google
POST /api/auth/external/apple
```

后续接入时应在服务器端验证第三方的 authorization code / ID token，不要只相信客户端传来的用户 ID。验证成功后：

1. 根据 `(Provider, ProviderUserId)` 查找 `UserExternalLogin`；
2. 已绑定则签发本系统 JWT；
3. 未绑定则要求绑定已有账号或创建用户；
4. 将第三方账号写入 `UserExternalLogin`；
5. 订阅状态仍以本系统 `Subscription` 为准。

不要把第三方 client secret 放进 Unity 客户端或 Git 仓库。
