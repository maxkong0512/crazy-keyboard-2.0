当前 Program.cs 使用 Database.EnsureCreatedAsync()，适合第一阶段测试，首次启动会创建 SQLite 数据库和唯一索引。

正式生产环境建议改成 EF Core migrations：

```bash
dotnet ef migrations add InitialAuth
dotnet ef database update
```

数据库文件 `crazy-keyboard.db` 已在 .gitignore 中排除。生产备份时请备份数据库文件，并限制服务器文件权限。
