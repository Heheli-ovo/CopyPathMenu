using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class MenuInstallation
{
    internal enum State { Missing, Partial, Installed }

    private const string PayloadName = "CopyPath.exe";
    private const string HandlerResource = "CopyPathShell.dll";
    private const string HandlerId = "{6aa8e20a-08dd-49ab-a13d-a1f9b2eb855b}";
    private const string HandlerKey = @"Software\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers\CopyPathMenu";
    private const string HandlerClassKey = @"Software\Classes\CLSID\" + HandlerId;
    private const string InprocSubKey = @"\InprocServer32";
    private const string PreviousHandlerClassKey = @"Software\Classes\CLSID\{36e81430-7541-4cbe-b55e-da76462efc44}";
    private const string HandlerFilePrefix = "CopyPathShell.";
    private const string OldVerbKey = @"Software\Classes\AllFilesystemObjects\shell\CopyPathMenu.CopyAbsolutePath";
    private const int DeleteOnRestart = 4;
    private const string PackagedLegacySuffix = @"\LocalCache\Local\CopyPathMenu\CopyPath.exe";
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CopyPathMenu");
    private static readonly string PayloadPath = Path.Combine(DirectoryPath, PayloadName);
    private static readonly string LegacyDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopyPathMenu");
    private static readonly string LegacyPayload = Path.Combine(LegacyDirectory, PayloadName);
    private static readonly string PackagesPrefix = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages") + "\\";
    private static readonly string LegacyShortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "复制路径.lnk");

    internal static State GetState()
    {
        State machine = GetMachineState();
        return File.Exists(LegacyPayload) || GetLegacyShortcutTarget() != null ? State.Partial : machine;
    }

    internal static void RequestChange(bool install)
    {
        if (install || GetMachineState() != State.Missing)
        {
            if (!ShellChange.Request(install ? MenuChange.Install : MenuChange.Uninstall))
                return;
        }

        RemoveLegacyInstallation();
    }

    internal static void ChangeRegistration(bool install)
    {
        string oldHandler = GetRegisteredHandlerPath(HandlerClassKey);
        if (!install)
        {
            Registry.LocalMachine.DeleteSubKeyTree(HandlerKey, false);
            Registry.LocalMachine.DeleteSubKeyTree(HandlerClassKey, false);
            Registry.LocalMachine.DeleteSubKeyTree(OldVerbKey, false);
            RemoveHandler(oldHandler);
            RemovePreviousHandler();
            RemovePayload(DirectoryPath, PayloadPath);
            return;
        }

        InstallPayload(PayloadName, PayloadPath);
        // Explorer can still have the previous DLL loaded during an upgrade.
        string newHandler = Path.Combine(DirectoryPath, HandlerFilePrefix + Guid.NewGuid().ToString("N") + ".dll");
        InstallPayload(HandlerResource, newHandler);
        bool registered = false;
        try
        {
            using (RegistryKey inproc = Registry.LocalMachine.CreateSubKey(HandlerClassKey + InprocSubKey))
            {
                inproc.SetValue("ThreadingModel", "Apartment");
                inproc.SetValue("", newHandler);
                registered = true;
            }
            using (RegistryKey handler = Registry.LocalMachine.CreateSubKey(HandlerKey))
                handler.SetValue("", HandlerId);
            Registry.LocalMachine.DeleteSubKeyTree(OldVerbKey, false);
            RemovePreviousHandler();
        }
        finally
        {
            RemoveHandler(registered ? oldHandler : newHandler);
        }
    }

    private static State GetMachineState()
    {
        bool hasPayload = File.Exists(PayloadPath);
        string handlerPath = GetRegisteredHandlerPath(HandlerClassKey);
        using (RegistryKey oldVerb = Registry.LocalMachine.OpenSubKey(OldVerbKey))
        using (RegistryKey handler = Registry.LocalMachine.OpenSubKey(HandlerKey))
        {
            if (oldVerb == null && hasPayload && File.Exists(handlerPath) && handler != null
                && string.Equals(handler.GetValue("") as string, HandlerId, StringComparison.OrdinalIgnoreCase))
                return State.Installed;

            return oldVerb != null || hasPayload || handlerPath != null || handler != null
                || GetRegisteredHandlerPath(PreviousHandlerClassKey) != null ? State.Partial : State.Missing;
        }
    }

    private static void RemovePreviousHandler()
    {
        string path = GetRegisteredHandlerPath(PreviousHandlerClassKey);
        Registry.LocalMachine.DeleteSubKeyTree(PreviousHandlerClassKey, false);
        RemoveHandler(path);
    }

    private static string GetRegisteredHandlerPath(string classKey)
    {
        using (RegistryKey inproc = Registry.LocalMachine.OpenSubKey(classKey + InprocSubKey))
        {
            string path = inproc == null ? null : inproc.GetValue("") as string;
            if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetDirectoryName(path), DirectoryPath, StringComparison.OrdinalIgnoreCase))
                return null;

            string name = Path.GetFileNameWithoutExtension(path);
            Guid version;
            if (name.StartsWith(HandlerFilePrefix, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase)
                && Guid.TryParseExact(name.Substring(HandlerFilePrefix.Length), "N", out version))
                return path;
            return null;
        }
    }

    private static void InstallPayload(string resource, string destination)
    {
        Directory.CreateDirectory(DirectoryPath);
        string stagedPath = Path.Combine(DirectoryPath, Path.GetRandomFileName());
        try
        {
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (FileStream output = File.Open(stagedPath, FileMode.CreateNew))
                payload.CopyTo(output);

            if (File.Exists(destination))
                File.Replace(stagedPath, destination, null);
            else
                File.Move(stagedPath, destination);
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }

    private static void RemoveHandler(string path)
    {
        if (path == null)
            return;

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            ScheduleHandlerRemoval(path);
        }
        catch (UnauthorizedAccessException)
        {
            ScheduleHandlerRemoval(path);
        }
    }

    private static void ScheduleHandlerRemoval(string path)
    {
        if (!MoveFileEx(path, null, DeleteOnRestart))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileEx(string existingFile, string newFile, int flags);

    private static void RemoveLegacyInstallation()
    {
        string target = GetLegacyShortcutTarget();
        if (target != null)
        {
            File.Delete(LegacyShortcut);
            if (!string.Equals(target, LegacyPayload, StringComparison.OrdinalIgnoreCase))
                RemovePayload(Path.GetDirectoryName(target), target);
        }
        RemovePayload(LegacyDirectory, LegacyPayload);
    }

    private static string GetLegacyShortcutTarget()
    {
        if (!File.Exists(LegacyShortcut))
            return null;

        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic shortcut = shell.CreateShortcut(LegacyShortcut);
        string target = shortcut.TargetPath;
        if (string.Equals(target, LegacyPayload, StringComparison.OrdinalIgnoreCase))
            return target;

        // Windows can redirect an older installation launched by a packaged app.
        if (!string.IsNullOrEmpty(target)
            && string.Equals((string)shortcut.Description, "复制文件或文件夹的绝对路径", StringComparison.Ordinal)
            && target.StartsWith(PackagesPrefix, StringComparison.OrdinalIgnoreCase)
            && target.EndsWith(PackagedLegacySuffix, StringComparison.OrdinalIgnoreCase)
            && target.IndexOf('\\', PackagesPrefix.Length) == target.Length - PackagedLegacySuffix.Length
            && string.Equals(Path.GetFullPath(target), target, StringComparison.OrdinalIgnoreCase))
            return target;

        return null;
    }

    private static void RemovePayload(string directory, string payload)
    {
        if (Directory.Exists(directory))
        {
            File.Delete(payload);
            if (Directory.GetFileSystemEntries(directory).Length == 0)
                Directory.Delete(directory);
        }
    }

}

internal static class BuiltInCopyPath
{
    internal enum State { Unavailable, Visible, Hidden }

    private const string Handler = "{f3d06e7c-1e45-4a26-847e-f9fcdee59be0}";
    private const string HandlerKey = @"Software\Classes\AllFilesystemObjects\shellex\ContextMenuHandlers\CopyAsPathMenu";
    private const string SavedDefault = "CopyPathMenuSavedDefault";

    internal static State GetState()
    {
        using (RegistryKey key = Registry.LocalMachine.OpenSubKey(HandlerKey))
            return GetState(key);
    }

    internal static void SetHidden(bool hidden)
    {
        using (RegistryKey key = Registry.LocalMachine.OpenSubKey(HandlerKey, true))
        {
            State state = GetState(key);
            if (hidden && state == State.Visible)
            {
                key.SetValue(SavedDefault, key.GetValue(""), key.GetValueKind(""));
                key.DeleteValue("");
            }
            else if (!hidden && state == State.Hidden)
            {
                key.SetValue("", key.GetValue(SavedDefault), key.GetValueKind(SavedDefault));
                key.DeleteValue(SavedDefault);
            }
        }
    }

    private static State GetState(RegistryKey key)
    {
        if (key == null)
            return State.Unavailable;

        object current = key.GetValue("");
        if (string.Equals(current as string, Handler, StringComparison.OrdinalIgnoreCase))
            return State.Visible;
        if (current == null && string.Equals(key.GetValue(SavedDefault) as string, Handler, StringComparison.OrdinalIgnoreCase))
            return State.Hidden;
        return State.Unavailable;
    }
}

internal enum MenuChange { Install, Uninstall, HideBuiltIn, RestoreBuiltIn }

internal static class ShellChange
{
    private const int AssociationChanged = 0x08000000;
    private const uint FlushIdListNotification = 0x1000;

    internal static bool Request(MenuChange change)
    {
        if (IsAdministrator())
        {
            Apply(change);
            return true;
        }

        var info = new ProcessStartInfo(Application.ExecutablePath, "--change " + change)
        {
            UseShellExecute = true,
            Verb = "runas"
        };
        using (Process elevated = Process.Start(info))
        {
            elevated.WaitForExit();
            return elevated.ExitCode == 0;
        }
    }

    internal static void Apply(MenuChange change)
    {
        if (!IsAdministrator())
            throw new UnauthorizedAccessException("修改右键菜单需要管理员权限。");

        using (var guard = new Mutex(false, @"Global\CopyPathMenu.Registration"))
        {
            try
            {
                guard.WaitOne();
            }
            catch (AbandonedMutexException)
            {
                // The abandoned mutex is acquired by the waiting thread.
            }

            try
            {
                switch (change)
                {
                    case MenuChange.Install: MenuInstallation.ChangeRegistration(true); break;
                    case MenuChange.Uninstall: MenuInstallation.ChangeRegistration(false); break;
                    case MenuChange.HideBuiltIn: BuiltInCopyPath.SetHidden(true); break;
                    case MenuChange.RestoreBuiltIn: BuiltInCopyPath.SetHidden(false); break;
                }
            }
            finally
            {
                guard.ReleaseMutex();
                SHChangeNotify(AssociationChanged, FlushIdListNotification, IntPtr.Zero, IntPtr.Zero);
            }
        }
    }

    private static bool IsAdministrator()
    {
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
