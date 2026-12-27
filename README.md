# 轻退 · LightEject

**Windows 提示“设备正在使用”时，查找可能的占用程序，等硬盘空闲，再请求系统安全移除。**

LightEject is a Windows utility for diagnosing busy external drives and requesting safe removal. It never forces a dismount. The interface is in Simplified Chinese.

**2.0 RC1** · Windows 10 / 11 x64 · .NET Framework 4.8 · [GPL-3.0-only](LICENSE)

**[下载安装版（MSI）](https://github.com/ridgelin03-dev/LightEject/releases/download/v2.0.0-rc.1/LightEject-2.0.0-rc.1-Setup-x64.msi)**　·　**[下载免安装版（EXE）](https://github.com/ridgelin03-dev/LightEject/releases/download/v2.0.0-rc.1/LightEject-2.0.0-rc.1-Portable-x64.exe)**　·　[发布说明与校验值](https://github.com/ridgelin03-dev/LightEject/releases/tag/v2.0.0-rc.1)

下载其中一个即可。安装版可从开始菜单启动，免安装版请放在电脑内置盘上运行。当前为未做发布者代码签名的候选版，请在运行前核对 [SHA-256 校验值](https://github.com/ridgelin03-dev/LightEject/releases/download/v2.0.0-rc.1/SHA256SUMS.txt)。

![轻退的设备选择、分区、读写速度和弹出操作界面，使用模拟数据](docs/connected.png)

## 第一次使用

下载上方的 MSI 或 EXE 即可使用，无需安装开发工具。

<details>
<summary>从源码构建（开发者可选）</summary>

请把项目放在电脑的内置盘，在项目根目录打开 PowerShell 构建。

```powershell
git clone https://github.com/ridgelin03-dev/LightEject.git
Set-Location LightEject
.\build.ps1 Release
.\LightEject.exe
```

也可以用 GitHub 页面上的 **Code → Download ZIP** 下载源码并解压，从构建步骤开始。更多命令见[构建与验证](docs/BUILD.md)。

</details>

1. 核对设备型号、容量和所有盘符。弹出会一起移除同一块物理盘上的所有分区。
2. 保存文件，等复制、同步和备份结束。点击 **安全弹出**，应用会检查磁盘活动，再调用 Windows 的正常移除接口。
3. 如果 Windows 拒绝移除，查看 **查找占用**。关闭相关文件后再试。如果任务可能暂停后继续，请先等任务彻底完成。
4. 只有在界面显示 **已安全弹出，可以拔线** 后才断开连接。读写速度为零或未找到占用者都不能替代这一确认。

## 设备仍在使用时

![占用诊断界面示例。画面中的设备、目录和进程号均为演示数据](docs/occupied.png)

| 现象 | 可以怎么做 |
| --- | --- |
| 资源管理器还浏览着盘上的目录 | 确认复制完成，再选择“移开文件夹”。它会尝试把相关窗口切换到“此电脑”，不会移动文件。 |
| 编辑器或播放器打开了文件 | 定位窗口并保存工作。对部分应用，可以确认后向主窗口发送正常关闭请求。 |
| 硬盘仍有短暂活动 | 确认不再需要继续访问这块盘后，选“空闲后弹出”。它最多等待约 2 分钟，连续空闲 8 秒后自动请求移除。 |
| 服务或驱动阻止移除 | 等后台任务完成，按界面提示排查。仍无法移除时，保存工作并正常关机，等电脑完全关闭后再拔线。 |

系统明确报告的阻止程序会单独显示。其他可见连接只用于排查，某个进程打开了文件不代表它一定阻止了弹出。

## 安全范围与隐私

- 优先支持 Windows 能单独移除的 USB 移动硬盘、移动 SSD 和 U 盘，包括常见的 USBSTOR 与 UASP 设备。共享同一接口的多块磁盘、特殊驱动、阵列或复合设备可能需要厂商工具。
- 程序核对设备身份并保护系统盘、启动盘、分页文件所在盘和应用自身所在盘。不会强制卸载、强制关闭其他应用或绕过系统的移除检查。
- 扫描在本机执行，不上传文件或扫描结果。当前账户权限、受保护的进程和扫描超时都可能限制结果。故障恢复功能仅在用户确认后尝试启动异常停止的 Everything 自动服务。
- **此版本为候选版。** 模拟测试不能证明对所有硬件都安全。请保留重要数据的独立备份。

## 反馈和贡献

欢迎[报告问题](https://github.com/ridgelin03-dev/LightEject/issues)或提交改进。请提供系统版本、连接方式、操作步骤、预期和实际结果，以及经过检查的“诊断摘要”。请隐藏用户名、文件路径和设备序列号。

更改弹出逻辑时，请为失败、重试、取消和目标设备变化补充模拟测试。请勿使用包含唯一副本数据的硬盘做测试。

## 许可证

Copyright © 2026 LightEject contributors.

本项目采用 [GNU General Public License version 3 only](LICENSE)，标识符为 `GPL-3.0-only`。分发程序及修改版时，请遵守许可证中的源码提供和声明保留要求。软件按许可证条款提供，不附带担保。
