# CopyPathMenu

[简体中文](README.md)

CopyPathMenu adds a command to the Windows File Explorer context menu. It copies the absolute path of one file or folder to the clipboard as unquoted text, such as `C:\Docs\notes.txt`. The installer and context menu command use Simplified Chinese.

## Install and use

The included installer is version 1.3.1 for x64 Windows and requires .NET Framework 4.7.2 or later. Installing, uninstalling, and changing the built-in menu item require administrator privileges.

1. On GitHub, choose **Code → Download ZIP** and extract the archive. Keep `CopyPathMenu.exe` and `CopyPathMenu.exe.config` in the same folder.
2. Run `CopyPathMenu.exe`, click **安装** (Install), and approve the Windows administrator prompt.
3. In File Explorer, right-click a single file or folder and choose **复制路径** (Copy Path). If Windows 11 opens the compact context menu, choose **Show more options** first.

To remove CopyPathMenu, run the installer again and click **卸载** (Uninstall). If the installer detects Windows' built-in **Copy as path** command, use **删除系统项** (Hide built-in item) to hide it or **恢复系统项** (Restore built-in item) to show it again.

## Build from source

On Windows, install Visual Studio or Visual Studio Build Tools with the **Desktop development with C++** workload and a Windows SDK. Run this command from the repository root to build `CopyPathMenu.exe` in the same directory.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
```
