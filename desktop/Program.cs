using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("MergeBees")]
[assembly: AssemblyProduct("MergeBees")]
[assembly: AssemblyDescription("MergeBees - 开工蜂")]
[assembly: AssemblyVersion("0.2.6.0")]
[assembly: AssemblyFileVersion("0.2.6.0")]

namespace SwarmDesktop
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            var snapshot = args.Length >= 2 && args[0] == "--snapshot" ? Path.GetFullPath(args[1]) : null;
            var page = snapshot != null && args.Length == 3 ? args[2] : "workspace";
            using (var instance = new Mutex(false, "Local\\SwarmDesktopWorkspace"))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\SwarmDesktopShow"))
            {
                if (snapshot == null)
                {
                    try { if (!instance.WaitOne(0)) { show.Set(); return; } }
                    catch (AbandonedMutexException) { }
                }
                var runtime = new Runtime(AppDomain.CurrentDomain.BaseDirectory, snapshot == null);
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                Board.StyleTooltips(app);
                var window = new Board(runtime, snapshot, page);
                if (snapshot != null) { Environment.ExitCode = app.Run(window); return; }
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location))
                using (var menu = new System.Windows.Forms.ContextMenuStrip())
                using (var tray = new System.Windows.Forms.NotifyIcon { Text = Ui.T("MergeBees（开工蜂）","MergeBees"), Icon = icon, ContextMenuStrip = menu })
                {
                    bool quitting = false;
                    Action open = delegate {
                        if (!window.IsVisible) window.Show();
                        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                        window.Activate();
                    };
                    var openItem = menu.Items.Add("Open MergeBees");
                    var quitItem = menu.Items.Add("Quit MergeBees");
                    menu.Opening += delegate { openItem.Text = Ui.T("打开开工蜂","Open MergeBees"); quitItem.Text = Ui.T("退出开工蜂","Quit MergeBees"); };
                    openItem.Click += delegate { open(); };
                    quitItem.Click += delegate { quitting = true; window.Close(); };
                    tray.DoubleClick += delegate { open(); };
                    app.SessionEnding += delegate { quitting = true; };
                    window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                        if (quitting || e.Cancel) return;
                        e.Cancel = true;
                        window.Hide();
                    };
                    var activation=ThreadPool.RegisterWaitForSingleObject(show,delegate { app.Dispatcher.BeginInvoke(open); },null,Timeout.Infinite,false);
                    tray.Visible = true;
                    try { Environment.ExitCode = app.Run(window); }
                    finally { activation.Unregister(null); tray.Visible = false; }
                }
            }
        }
    }
}
