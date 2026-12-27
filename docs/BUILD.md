# 构建与验证

在 Windows 10 或 11 x64 上使用 .NET Framework 4.8、Windows PowerShell 或 PowerShell 7。构建脚本使用系统自带的 64 位 C# 编译器、WPF 和 Windows 管理接口。请在内置盘上操作。

## 构建与模拟测试

在仓库根目录运行下列命令。

```powershell
.\build.ps1 Release
.\build.ps1 Check
.\Check.exe
```

程序入口为 `LightEject.exe`。测试用模拟设备检查弹出状态机、保护逻辑、读写计数、设备切换、取消和重试、各类否决原因、报告脱敏和部分界面状态。模拟测试不调用真实的设备弹出操作。退出码为 0 表示通过。

## 可选的本机只读检查

```powershell
.\build.ps1 Integration
.\Integration.exe .\LightEject.exe
```

这组检查会枚举真实设备，并在有合适设备时读取可见的进程连接信息。不会点击“安全弹出”。反馈问题时请勿直接粘贴可能包含个人信息的完整输出。

## 安装包和离线指南

```powershell
.\build.ps1 Package
.\build.ps1 Render
.\Render.exe
.\Guide.ps1
```

先构建 Release，再生成 MSI。打包过程使用 MakeCAB 和 Windows Installer，输出 `LightEject.msi`，不会自动在当前机器上安装。安装目标是当前用户本地应用目录，开始菜单提供启动入口。此候选版没有跨版本迁移逻辑。

界面渲染器使用模拟设备，不需要连接硬盘。生成的截图保存在项目根目录，供 `Guide.ps1` 嵌入 `Guide.html`。仓库内的文档截图单独保存在 `docs` 下。

## 代码导航

| 文件 | 内容 |
| --- | --- |
| `Main.cs`、`Desk.cs`、`Desk.xaml` | WPF 窗口、状态展示与用户操作 |
| `Disk.cs`、`Flow.cs` | 设备枚举、目标核对、读写检查、移除与结果确认 |
| `Owners.cs`、`Assist.cs` | 本地占用扫描、窗口操作和诊断摘要 |
| `Check.cs`、`Integration.cs` | 模拟测试与本机只读检查 |
| `Package.cs`、`Icon.cs`、`Render.cs` | 安装包、图标和演示截图生成 |
| `Guide.template.html`、`Guide.ps1` | 离线使用指南 |

## 发版前的设备测试

请在可恢复的环境中检查安装和卸载、标准用户权限、不同 DPI、USBSTOR 和 UASP、NTFS 和 exFAT、多分区、复制中的拒绝行为、切换设备后的中止逻辑，以及正常保存和关闭应用的流程。仅使用已备份的测试数据。
