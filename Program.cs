
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace BraveTweaker
{
    internal static class Program
    {
        private const string MachinePolicyOperation = "--internal-brave-machine-policies";

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0)
            {
                if (args[0] != MachinePolicyOperation || !TweakEngine.IsRunningAsAdministrator())
                    return 2;

                var catalog = TweakCatalog.GetAll();
                var selected = new HashSet<string>(args.Skip(1), StringComparer.Ordinal);
                if (selected.Except(catalog.Select(item => item.Id), StringComparer.Ordinal).Any())
                    return 2;

                var activity = new List<string>();
                if (TweakEngine.ApplyPolicies(catalog, selected, true, activity.Add))
                    return 0;

                MessageBox.Show(string.Join(Environment.NewLine, activity), "Brave machine policies",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            bool created;
            using (var singleInstance = new Mutex(true, @"Local\Armamentarium.Desktop", out created))
            {
                if (!created) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            return 0;
        }

        internal static bool RunMachinePolicies(IWin32Window owner, HashSet<string> selected, Action<string> log)
        {
            if (TweakEngine.IsRunningAsAdministrator())
                return TweakEngine.ApplyPolicies(TweakCatalog.GetAll(), selected, true, log);

            var start = new ProcessStartInfo(Application.ExecutablePath,
                MachinePolicyOperation + " " + string.Join(" ", selected))
            {
                UseShellExecute = true,
                Verb = "runas",
                ErrorDialogParentHandle = owner.Handle
            };
            try
            {
                using (var process = Process.Start(start))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                    {
                        log("[ERROR] Machine-wide Brave policies could not be updated.");
                        return false;
                    }
                }
                log("[OK] Updated machine-wide Brave policies.");
                return true;
            }
            catch (Win32Exception ex)
            {
                log(ex.NativeErrorCode == 1223
                    ? "[INFO] Machine-wide Brave changes canceled."
                    : "[ERROR] Could not update Brave machine policies: " + ex.Message);
                return false;
            }
        }

        internal static Image LoadBraveLogo()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BraveTweaker.png"))
            {
                if (stream == null) return null;
                using (Image image = Image.FromStream(stream))
                    return new Bitmap(image);
            }
        }
    }
}
