using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Qing;
[assembly:System.Reflection.AssemblyVersion("1.1.1.0")]
internal static class PublicUpdateClient
{
    [STAThread] static int Main(string[] args)
    {
        if (args.Length != 3 || args[0] == "--data-dir") { Application.Run(new ApplicationContext()); return 0; }
        try {
            UpdateClient.Launch(args[0], args[1], args[2], Process.GetCurrentProcess().Id);
            File.WriteAllText(Path.Combine(args[1], "ready.txt"), "ready");
            return 0;
        } catch(Exception ex) { File.WriteAllText(Path.Combine(args[1], "client-error.txt"), ex.ToString()); return 1; }
    }
}
