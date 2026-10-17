# Magic 手动云备份

双击本目录的 `backup_to_drive.cmd`，或在 PowerShell 中执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "E:\game\magic\tools\backup\backup_to_drive.ps1"
```

- 来源：当前脚本所在的 magic 项目根目录。包含整个目录，包括 `.git`、未提交文件、被 Git 忽略的素材、隐藏文件、缓存和空目录；不会按 `.gitignore` 筛选。
- 本地输出：`D:\magic-cloud-backups\magic-yyyyMMdd-HHmmss.zip`，按北京时间命名，ZIP 内保留项目根文件夹。
- 日志：本地同目录、同名 `.log` 文件。上传期间的进度也写入该日志。
- 云端：已配置的 Google Drive 账号 → `magic-backups` 文件夹。上传后自动比较本地与云端的文件大小、MD5。
- 本地压缩包保留；不会删除旧云端备份，也不会创建分享链接。空间不足时停止并保留本地 ZIP。
- 使用 Windows PowerShell 5.1 自带的 .NET ZIP 支持，无需另装压缩工具。大文件通过流处理，ZIP 支持 ZIP64。
- rclone 和账号凭据沿用 `%LOCALAPPDATA%\magic-drive-backup` 下的既有配置。凭据不写入脚本。

运行前保存文件，并在压缩期间暂停编辑、编译和 Git 操作。脚本会检查文件数量、大小、修改时间等变化，发现变化则失败退出；它不是原子文件系统快照。只备份项目目录，不包含项目目录外的游戏存档、编辑器设置或账号凭据；ZIP 不加密，不保留 NTFS 权限/备用数据流。遇到符号链接或目录联接会报错，避免静默遗漏或越界打包。

自定义本地存放目录、云端文件夹：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "E:\game\magic\tools\backup\backup_to_drive.ps1" -Destination "D:\other-backups" -RemoteFolder "magic-backups"
```

只压缩、不上传：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "E:\game\magic\tools\backup\backup_to_drive.ps1" -SkipUpload
```

上传失败后，现有 ZIP 可直接重传，无需重新压缩：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\magic-drive-backup\Upload-ToDrive.ps1" -FilePath "D:\magic-cloud-backups\magic-实际日期时间.zip" -RemoteFolder "magic-backups"
```

退出码：`0` 表示本次请求完成（默认包含上传校验；`-SkipUpload` 时仅代表压缩成功）；`1` 表示失败。此脚本仅手动执行，不新增定时任务，也不改变已有的 `magic-media-backup` 素材备份任务。
