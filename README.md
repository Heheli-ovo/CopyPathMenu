# CopyPathMenu（复制路径）

[English](README.en.md)

CopyPathMenu 给 Windows 文件资源管理器添加「复制路径」右键命令，可将单个文件或文件夹的绝对路径复制到剪贴板。粘贴得到的是不带引号的纯文本，例如 `C:\Docs\notes.txt`。

## 安装与使用

现成的安装程序为 1.3.1 版，适用于 x64 Windows，需要 .NET Framework 4.7.2 或更高版本。安装、卸载和调整系统菜单项时需要管理员权限。

1. 在 GitHub 仓库页面选择 **Code → Download ZIP**，解压后将 `CopyPathMenu.exe` 和 `CopyPathMenu.exe.config` 保留在同一目录。
2. 运行 `CopyPathMenu.exe`，点击 **安装**，并确认 Windows 的管理员权限提示。
3. 在文件资源管理器中右键单个文件或文件夹，选择 **复制路径**。如果 Windows 11 显示的是精简菜单，先点 **显示更多选项**。

要移除「复制路径」，重新运行安装程序并点击 **卸载**。安装程序检测到系统自带的「复制文件地址」时，可以用 **删除系统项** 隐藏它，用 **恢复系统项** 重新显示。

## 从源码构建

在 Windows 上安装 Visual Studio 或 Visual Studio Build Tools，并选中 **使用 C++ 的桌面开发** 工作负载及 Windows SDK。在仓库根目录运行以下命令，生成的 `CopyPathMenu.exe` 位于同一目录。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```
