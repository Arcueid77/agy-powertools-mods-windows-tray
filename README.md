# Antigravity Windows Tray

给 Windows x64 上的 Antigravity 增加可选的最小化到托盘。手动启动 `AgyWindowsTray.exe` 后，点 Antigravity 的最小化按钮，窗口会从任务栏隐藏。左键点托盘图标恢复原窗口，右键可以退出助手并恢复它隐藏的窗口。

适用于 Windows 10 22H2 或 Windows 11 x64，使用系统自带的 .NET Framework 4.8（或更新版本）。助手以普通用户权限运行，每个 Windows 会话与用户配置目录只启动一个实例。窗口已经最小化时启动助手，会等它恢复并再次最小化后才接管。启动助手、隐藏和恢复都在原客户端进程之外完成。

## 安装、停用与卸载

解压 ZIP 后可直接运行 `AgyWindowsTray.exe`。如果希望让 Powertools 扫描并展示它，从解压后的目录运行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\manage.ps1 -Action Install
```

安装位置为 `%USERPROFILE%\.gemini\config\plugins\agy-powertools-mods-windows-tray\`，与 `agy-powertools\` 并排。到该目录手动运行 EXE。Powertools 只读扫描 `plugin.json`，不启动或管理助手。

停用时从托盘菜单选择「退出托盘助手」。助手被强杀、托盘图标不可用或需要从命令行停用时，用同一个 EXE 恢复。正在运行的助手会先停止接管，再恢复它隐藏的窗口。

```powershell
$result = Start-Process .\AgyWindowsTray.exe -ArgumentList '--restore' -Wait -PassThru
$result.ExitCode
```

退出码 `0` 表示恢复已完成，或剩余记录均已失效。非零表示恢复尚未确认，记录保留供重试。恢复会核对可执行文件路径、进程创建时间、PID、窗口线程和窗口生命周期标记。进程重启、窗口失效或句柄复用时跳过该记录。记录的有效期由原窗口和进程的生命周期决定。

从已安装目录运行以下命令卸载。脚本先调用 `--restore`，再删除伴生插件的安装文件和空状态目录。解压后直接运行的副本可在恢复成功后删除解压目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\manage.ps1 -Action Uninstall
```

默认识别用户安装目录和 Program Files 中的 Antigravity。自定义安装可用 `--antigravity-exe "D:\Apps\Antigravity.exe"` 指定，仍会检查可执行文件的产品名和实际进程路径。隔离验收可用 `--home "C:\Test Home"`，恢复时用同一个 `--home`。安装脚本的对应参数是 `-HomeDirectory`。

## 读写与权限

| 范围 | 行为 |
| --- | --- |
| Antigravity 程序文件 | 只读核验候选 EXE 的路径和产品元数据。 |
| 当前 Windows 会话 | 每 650 毫秒读取顶层窗口状态和候选进程的身份元数据。仅操作已核验的主窗口及其恢复标记。 |
| 独立状态 | 仅向 `%USERPROFILE%\.gemini\antigravity\plugin_data\agy-powertools-mods-windows-tray\` 写入当前会话的 `recovery-*.json` 及原子替换用的临时文件。记录含窗口身份和显示状态，恢复后清理。 |
| 并排安装 | 管理脚本仅复制或删除本伴生插件的文件。 |

零网络请求，零凭据读取。无 MCP、Sidecar、Hook、开机启动项、全局键鼠钩子或运行时 C# 编译。客户端安装目录、`app.asar`、Powertools 主包及其配置文件均在写入范围之外。托盘注册成功后才会隐藏窗口。收到 Explorer 的 `TaskbarCreated` 广播时会补注册图标。

## 构建和验收

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
```

构建脚本使用 Windows 自带的 Framework64 C# 编译器生成 x64 WinForms EXE。ZIP 和 SHA-256 输出到 `dist\`，构建过程不下载依赖。框架编译器的 PE 元数据可能随构建改变，SHA-256 对应各次生成的 ZIP。测试脚本需要 Python 3.8 或更新版本，从 ZIP 解包并使用隔离配置目录和可控的测试窗口。

`registry-entry.json` 是 beta 精选目录的双语条目草稿，里面的地址用于仓库公开后的提交。

## English quick start

Run `AgyWindowsTray.exe` manually, then minimize Antigravity. Click the tray icon to restore the original window. The right-click menu exits the helper and restores its windows. Run the same EXE with `--restore` to recover after a forced stop.

`manage.ps1 -Action Install` installs the companion beside Powertools, which only discovers its manifest. `manage.ps1 -Action Uninstall` restores windows before removing the companion. With a custom test profile, pass the same `--home` to the EXE for start and recovery. The standard-user helper makes zero network requests, reads no credentials, and writes only its own window recovery journal.

## 署名

功能源自 Arcueid77 提交的 [Agy Powertools PR #385](https://github.com/WhiteBr1ck/agy-powertools/pull/385)。本项目按[伴生插件规范](https://github.com/WhiteBr1ck/agy-powertools/blob/beta/docs/COMPANION_PLUGINS.md)重新实现，使用 Windows 提供的系统图标。原仓库和本项目均采用 MIT 许可证。[原仓库许可证](https://github.com/WhiteBr1ck/agy-powertools/blob/main/LICENSE)
