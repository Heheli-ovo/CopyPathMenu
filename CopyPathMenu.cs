using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows.Forms;

[assembly: AssemblyTitle("复制路径")]
[assembly: AssemblyVersion("1.3.1.0")]
[assembly: AssemblyFileVersion("1.3.1.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

internal sealed class CopyPathWindow : Form
{
    private const string AppName = "复制路径";
    private readonly Label status = new Label { AutoSize = true };
    private readonly Button install = new Button { Text = "安装", AutoSize = true, MinimumSize = new Size(96, 44), TabIndex = 0 };
    private readonly Button uninstall = new Button { Text = "卸载", AutoSize = true, MinimumSize = new Size(96, 44), TabIndex = 1 };
    private readonly Label systemStatus = new Label { AutoSize = true };
    private readonly Button removeSystem = new Button { Text = "删除系统项", AutoSize = true, MinimumSize = new Size(108, 44), TabIndex = 0 };
    private readonly Button restoreSystem = new Button { Text = "恢复系统项", AutoSize = true, MinimumSize = new Size(108, 44), TabIndex = 1 };

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        MenuChange change;
        if (args.Length == 2 && args[0] == "--change" && Enum.TryParse(args[1], out change)
            && Enum.IsDefined(typeof(MenuChange), change))
        {
            try
            {
                ShellChange.Apply(change);
                return 0;
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        Application.Run(new CopyPathWindow());
        return 0;
    }

    private CopyPathWindow()
    {
        SuspendLayout();
        Text = AppName;
        Font = SystemFonts.MessageBoxFont;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        var heading = new Label
        {
            Text = AppName,
            Font = new Font(Font.FontFamily, 18, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
        var versionLabel = new Label { Text = "版本 " + version, AutoSize = true, Margin = new Padding(0, 0, 0, 20) };
        var description = new Label
        {
            Text = "右键单个文件或文件夹，直接选择「复制路径」。\n若菜单有「显示更多选项」，可在其中找到此命令。",
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 16)
        };
        status.Margin = new Padding(0, 0, 0, 16);

        var systemHeading = new Label
        {
            Text = "系统自带的「复制文件地址」",
            Font = new Font(Font, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 20, 0, 8)
        };
        systemStatus.Margin = new Padding(0, 0, 0, 12);

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(24)
        };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(versionLabel, 0, 1);
        layout.Controls.Add(description, 0, 2);
        layout.Controls.Add(status, 0, 3);
        layout.Controls.Add(CreateButtons(install, uninstall), 0, 4);
        layout.Controls.Add(systemHeading, 0, 5);
        layout.Controls.Add(systemStatus, 0, 6);
        layout.Controls.Add(CreateButtons(removeSystem, restoreSystem), 0, 7);
        Controls.Add(layout);

        install.Click += delegate { ApplyChange(() => MenuInstallation.RequestChange(true), "安装失败"); };
        uninstall.Click += delegate { ApplyChange(() => MenuInstallation.RequestChange(false), "卸载失败"); };
        removeSystem.Click += delegate { ApplyChange(() => ShellChange.Request(MenuChange.HideBuiltIn), "删除系统项失败"); };
        restoreSystem.Click += delegate { ApplyChange(() => ShellChange.Request(MenuChange.RestoreBuiltIn), "恢复系统项失败"); };
        RefreshStatus();
        ResumeLayout(true);
    }

    private static FlowLayoutPanel CreateButtons(Button first, Button second)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            WrapContents = false,
            Margin = Padding.Empty
        };
        first.Margin = new Padding(0, 0, 8, 0);
        second.Margin = Padding.Empty;
        panel.Controls.AddRange(new Control[] { first, second });
        return panel;
    }

    private void ApplyChange(Action change, string errorTitle)
    {
        try
        {
            change();
        }
        catch (Exception error)
        {
            MessageBox.Show(this, errorTitle + "。\n" + error.Message, AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        MenuInstallation.State state = MenuInstallation.GetState();
        status.Text = state == MenuInstallation.State.Installed ? "状态　已安装"
            : state == MenuInstallation.State.Partial ? "状态　待安装或升级"
            : "状态　未安装";
        install.Enabled = state != MenuInstallation.State.Installed;
        uninstall.Enabled = state != MenuInstallation.State.Missing;

        BuiltInCopyPath.State native = BuiltInCopyPath.GetState();
        switch (native)
        {
            case BuiltInCopyPath.State.Visible: systemStatus.Text = "状态　已显示"; break;
            case BuiltInCopyPath.State.Hidden: systemStatus.Text = "状态　已从右键菜单移除"; break;
            default: systemStatus.Text = "状态　未检测到系统项"; break;
        }
        removeSystem.Enabled = native == BuiltInCopyPath.State.Visible;
        restoreSystem.Enabled = native == BuiltInCopyPath.State.Hidden;
    }
}
