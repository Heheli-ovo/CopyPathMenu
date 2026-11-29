using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class CopyPath
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0)
            return 1;

        try
        {
            var data = new DataObject(DataFormats.UnicodeText, string.Join(Environment.NewLine, args));
            Clipboard.SetDataObject(data, true, 10, 50);
            return 0;
        }
        catch (ExternalException)
        {
            MessageBox.Show("无法写入剪贴板，请稍后重试。", "复制路径",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }
}
