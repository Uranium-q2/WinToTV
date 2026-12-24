using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("WinToTV")]
[assembly: AssemblyProduct("WinToTV")]
[assembly: AssemblyDescription("Show your Windows PC screen on a TV over your home network")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace WinToTV
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "WinToTV.SingleInstance", out first))
            {
                if (!first) { MessageBox.Show("WinToTV is already open.", "WinToTV"); return; }
                Application app = new Application();
                MainController c = new MainController();
                app.Run(c.Window);
            }
        }
    }

    sealed class Choice<T>
    {
        public readonly string Text; public readonly T Value;
        public Choice(string text, T value) { Text = text; Value = value; }
        public override string ToString() { return Text; }
    }

    /// <summary>Remembers the last TV and choices. The MAC and device ID stay valid when the IP address changes.</summary>
    sealed class Settings
    {
        static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinToTV", "settings.txt");
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public Settings()
        {
            try
            {
                foreach (string line in System.IO.File.ReadAllLines(File))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) values[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        public string Get(string key) { string v; return values.TryGetValue(key, out v) ? v : ""; }
        public void Set(string key, string value) { values[key] = value; }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> p in values) lines.Add(p.Key + "=" + p.Value);
                System.IO.File.WriteAllLines(File, lines.ToArray());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    sealed class MainController
    {
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        public readonly Window Window;
        readonly TextBlock heading, status, liveText;
        readonly System.Windows.Controls.Image preview;
        readonly Border live;
        readonly Button go, refresh, miracast;
        readonly ComboBox tvs, screens, quality;
        readonly CheckBox sound;
        readonly Settings settings = new Settings();
        readonly DispatcherTimer timer = new DispatcherTimer();
        Streamer streamer;
        Television playing;
        DateTime lastViewer;
        bool busy, watched;

        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }

        public MainController()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml")) Window = (Window)XamlReader.Load(s);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                Window.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            heading = Get<TextBlock>("Heading"); status = Get<TextBlock>("Status"); liveText = Get<TextBlock>("LiveText");
            preview = Get<System.Windows.Controls.Image>("Preview"); live = Get<Border>("Live");
            go = Get<Button>("Go"); refresh = Get<Button>("Refresh"); miracast = Get<Button>("Miracast");
            tvs = Get<ComboBox>("Tvs"); screens = Get<ComboBox>("Screens"); quality = Get<ComboBox>("Quality"); sound = Get<CheckBox>("Sound");

            int n = 1;
            foreach (Forms.Screen s in Forms.Screen.AllScreens)
            {
                screens.Items.Add(new Choice<Rectangle>("Screen " + n++ + (s.Primary ? " (main)" : "") + ", " + s.Bounds.Width + " × " + s.Bounds.Height, s.Bounds));
                if (s.Primary) screens.SelectedIndex = screens.Items.Count - 1;
            }
            AddQuality("Full HD, sharp", 1920, 1080, 30, 14);
            AddQuality("Full HD, smooth motion", 1920, 1080, 60, 20);
            AddQuality("HD, for weak Wi-Fi", 1280, 720, 30, 5);
            int saved;
            quality.SelectedIndex = int.TryParse(settings.Get("quality"), out saved) && saved >= 0 && saved < quality.Items.Count ? saved : 0;
            sound.IsChecked = settings.Get("sound") != "off";

            go.Click += delegate { if (streamer == null) Start(); else Stop("Stopped. Your screen is no longer on the TV."); };
            refresh.Click += delegate { Search(); };
            miracast.Click += delegate { OpenCastPanel(); };
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.Tick += delegate { Tick(); };
            Window.Loaded += delegate { timer.Start(); Tick(); Search(); };
            Window.Closing += delegate { timer.Stop(); if (streamer != null) Shutdown(streamer, playing); };
        }

        void AddQuality(string name, int w, int h, int fps, int megabits)
        {
            quality.Items.Add(new Choice<StreamOptions>(name, new StreamOptions { Width = w, Height = h, Fps = fps, Bitrate = megabits * 1000000 }));
        }

        void Search()
        {
            if (busy || streamer != null) return;
            busy = true;
            tvs.Items.Clear();
            status.Text = "Looking for TVs on your home network…";
            Update();
            string id = settings.Get("tv.id"), mac = settings.Get("tv.mac"), location = settings.Get("tv.location");
            Task.Factory.StartNew(delegate ()
            {
                List<Television> list = Television.Find(3000);
                if (mac != "" && location != "" && !list.Exists(delegate (Television t) { return t.Id == id || t.Mac == mac; }))
                {
                    Television known = Television.FindByMac(mac, location);
                    if (known != null) list.Insert(0, known);
                }
                return list;
            }).ContinueWith(delegate (Task<List<Television>> t)
            {
                busy = false;
                if (t.Exception != null) status.Text = "The search failed: " + t.Exception.GetBaseException().Message;
                else
                {
                    foreach (Television tv in t.Result)
                    {
                        tvs.Items.Add(new Choice<Television>(tv.Name.Replace("[TV] ", ""), tv));
                        if (tvs.SelectedIndex < 0 || tv.Id == id || tv.Mac == mac) tvs.SelectedIndex = tvs.Items.Count - 1;
                    }
                    status.Text = tvs.Items.Count > 0
                        ? "Ready. The TV will show exactly what you see in the preview."
                        : "No TV found. Turn the TV on, check that it uses the same network as this PC, then search again.";
                }
                Update();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Update()
        {
            bool on = streamer != null;
            tvs.IsEnabled = screens.IsEnabled = quality.IsEnabled = sound.IsEnabled = refresh.IsEnabled = miracast.IsEnabled = !on && !busy;
            go.IsEnabled = !busy && (on || tvs.SelectedItem != null);
            go.Content = on ? "Stop showing" : "Show my screen";
            go.Background = new SolidColorBrush(on ? System.Windows.Media.Color.FromRgb(0x17, 0x21, 0x2B) : System.Windows.Media.Color.FromRgb(0x1D, 0x5F, 0xD1));
            live.Visibility = on && watched ? Visibility.Visible : Visibility.Collapsed;
            heading.Text = on && watched ? "You're on the big screen" : "Your PC, on the big screen";
        }

        void Start()
        {
            Television tv = ((Choice<Television>)tvs.SelectedItem).Value;
            StreamOptions q = ((Choice<StreamOptions>)quality.SelectedItem).Value;
            StreamOptions o = new StreamOptions { Monitor = ((Choice<Rectangle>)screens.SelectedItem).Value, Width = q.Width, Height = q.Height, Fps = q.Fps, Bitrate = q.Bitrate, Audio = sound.IsChecked == true };
            busy = true;
            status.Text = "Connecting to the TV. If the TV or Windows asks for permission, choose Allow.";
            Update();
            Task.Factory.StartNew(delegate ()
            {
                Streamer s = new Streamer(o, tv.LocalAddress, tv.Address);
                try { s.Start(); tv.Play(s.Output.Url); return s; }
                catch { s.Dispose(); throw; }
            }).ContinueWith(delegate (Task<Streamer> t)
            {
                busy = false;
                if (t.Exception != null) status.Text = "Couldn't start. " + t.Exception.GetBaseException().Message;
                else
                {
                    streamer = t.Result; playing = tv; watched = false; lastViewer = DateTime.UtcNow;
                    settings.Set("tv.id", tv.Id); settings.Set("tv.mac", tv.Mac); settings.Set("tv.location", tv.Location);
                    settings.Set("quality", quality.SelectedIndex.ToString()); settings.Set("sound", o.Audio ? "on" : "off");
                    settings.Save();
                    SetThreadExecutionState(0x80000003); // Keep the PC and its screen awake while showing.
                }
                Update();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        static void Shutdown(Streamer s, Television tv)
        {
            try { tv.Stop(); } catch (WebException) { } catch (InvalidOperationException) { }
            s.Dispose();
        }

        void Stop(string message)
        {
            Streamer s = streamer; Television tv = playing;
            streamer = null; busy = true;
            status.Text = "Stopping…";
            SetThreadExecutionState(0x80000000);
            Update();
            Task.Factory.StartNew(delegate () { Shutdown(s, tv); }).ContinueWith(delegate (Task t)
            {
                busy = false; status.Text = message; Update();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Tick()
        {
            if (Window.WindowState != WindowState.Minimized) DrawPreview();
            if (streamer == null) return;
            if (streamer.Error != null) { Stop("Showing stopped because of an error: " + streamer.Error.Message); return; }
            if (streamer.Output.ViewerCount > 0)
            {
                lastViewer = DateTime.UtcNow;
                if (!watched) { watched = true; status.Text = "The picture runs a few seconds behind your PC, so this suits films, photos and slides better than games."; Update(); }
                liveText.Text = "On TV  " + streamer.Elapsed.ToString(streamer.Elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
            }
            else if (!watched && DateTime.UtcNow - lastViewer > TimeSpan.FromSeconds(20))
                Stop("The TV didn't open the picture. Allow WinToTV in Windows Firewall for private networks, then try again.");
            else if (watched && DateTime.UtcNow - lastViewer > TimeSpan.FromSeconds(8))
                Stop("The TV stopped watching. Select “Show my screen” to start again.");
        }

        void DrawPreview()
        {
            if (screens.SelectedItem == null) return;
            Rectangle r = ((Choice<Rectangle>)screens.SelectedItem).Value;
            try
            {
                using (Bitmap full = new Bitmap(r.Width, r.Height)) using (Graphics g = Graphics.FromImage(full))
                {
                    g.CopyFromScreen(r.Location, System.Drawing.Point.Empty, r.Size);
                    using (Bitmap small = new Bitmap(full, 960, Math.Max(1, 960 * r.Height / r.Width)))
                    {
                        IntPtr h = small.GetHbitmap();
                        try { preview.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
                        finally { DeleteObject(h); }
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception) { } // Capture is blocked on the lock screen.
        }

        static void OpenCastPanel()
        {
            foreach (byte k in new byte[] { 0x5B, 0x4B }) keybd_event(k, 0, 0, UIntPtr.Zero);
            foreach (byte k in new byte[] { 0x4B, 0x5B }) keybd_event(k, 0, 2, UIntPtr.Zero);
        }
    }
}
