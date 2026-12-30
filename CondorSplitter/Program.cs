using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Condor UDP Splitter")]
[assembly: AssemblyVersion("1.5.3.0")]
[assembly: AssemblyFileVersion("1.5.3.0")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]

namespace CondorSplitter
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\CondorSplitter-3F9D28AA-7DA6-41D1-9CEE-21F19A309FFD", out first))
            {
                if (!first) { wake.Set(); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool hidden = Array.Exists(args, a => a.Equals("/minimized", StringComparison.OrdinalIgnoreCase));
                using (var form = new MainForm(Application.StartupPath, hidden, wake))
                    Application.Run(form);
            }
        }
    }
}







