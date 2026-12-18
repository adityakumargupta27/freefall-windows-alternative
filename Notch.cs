using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Speech.Recognition;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using Microsoft.Win32;
using System.Collections.Generic;
class Notch
{
    static string data =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Freefall");
    static string dir =
        File.Exists(Path.Combine(data, @"bin\freefall-windows.exe"))
            ? data
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Freefall");
    static string cfg = Path.Combine(data, "notch.dat"),
                  log = Path.Combine(Environment.CurrentDirectory, "notch-test.txt");
    static string[] providers = { "Offline", "OpenAI", "Gemini", "Anthropic", "OpenRouter" },
                    defaults = { "", "gpt-4.1", "gemini-2.5-flash", "claude-sonnet-4-6",
                                 "anthropic/claude-sonnet-4.6" };
    const string reg = @"SoftwareMicrosoftWindowsCurrentVersionRun";
    Window w;
    TextBox task, model;
    ComboBox provider, mode, target;
    PasswordBox secret;
    int vendor;
    string key = "", id = "";
    bool autoRun = true, readAloud;
    string spokenReply;
    System.Speech.Synthesis.SpeechSynthesizer narrator;
    bool open, busy, listening, testing, hot;
    SpeechRecognitionEngine speech;
    Process brain, client;
    volatile bool cancel;
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr h, int n, uint mods, uint vk);
    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr h, uint flags);
    T C<T>(string n)
        where T : FrameworkElement
    {
        return (T)w.FindName(n);
    }
    void Show(string n, bool v)
    {
        C<FrameworkElement>(n).Visibility = v ? Visibility.Visible : Visibility.Collapsed;
    }
    void Click(string n, Action a)
    {
        C<Button>(n).Click += (s, e) => a();
    }
    void Say(string s)
    {
        C<TextBlock>("status").Text = s;
    }
    void Expand(bool b)
    {
        open = b;
        w.Width = b ? 408 : 164;
        w.Left = Math.Round((SystemParameters.PrimaryScreenWidth - w.Width) / 2);
        w.Top = SystemParameters.WorkArea.Top;
        Show("panel", b);
        if (b)
        {
            w.Activate();
            if (!busy)
                Apps();
        }
    }
    void Apps()
    {
        var old = target.SelectedItem as string;
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero && p.Id != Process.GetCurrentProcess().Id &&
                    Regex.IsMatch(p.ProcessName, @"^[\w .-]+$") &&
                    !Regex.IsMatch(p.ProcessName, "^(WindowsTerminal|ApplicationFrameHost)$", RegexOptions.IgnoreCase))
                    names.Add(p.ProcessName);
            }
            catch
            {
            }
            finally
            {
                p.Dispose();
            }
        target.ItemsSource = names;
        target.SelectedItem = old;
    }
    void Home()
    {
        Show("prefs", false);
        Show("main", true);
        Show("options", vendor > 0);
        Show("demo", vendor == 0);
        C<TextBlock>("hint").Text =
            (vendor == 0 ? "Offline  ·  Try “open calculator”, “open notepad” or “what time is it”. Add an API key " +
                               "in Settings for AI tasks."
                         : providers[vendor] + "  ·  " + id + "\nSelect a running app. Press Esc twice to stop.");
        Say((hot ? "Ctrl + Alt + F to speak. " : "Click Speak. ") +
            (autoRun ? "Clear commands run after a pause." : "Review, then run."));
    }
    void Prefs()
    {
        Show("main", false);
        Show("prefs", true);
        provider.SelectedIndex = vendor;
        model.Text = id;
        secret.Password = key;
        C<CheckBox>("auto").IsChecked = autoRun;
        C<CheckBox>("read").IsChecked = readAloud;
        using (var r = Registry.CurrentUser.OpenSubKey(reg)) C<CheckBox>("startup").IsChecked =
            r != null && r.GetValue("FreefallNotch") != null;
        Say("English dictation uses your Windows microphone.");
    }
    void Save()
    {
        int n = provider.SelectedIndex;
        string m = model.Text.Trim(), k = secret.Password.Trim();
        if (n > 0 && (!Regex.IsMatch(m, @"^[a-zA-Z0-9./:_-]+$") || k.Length == 0))
        {
            Say("Enter a model ID and an API key.");
            return;
        }
        if (n == 0)
            m = k = "";
        autoRun = C<CheckBox>("auto").IsChecked == true;
        readAloud = C<CheckBox>("read").IsChecked == true;
        Directory.CreateDirectory(data);
        File.WriteAllBytes(cfg, ProtectedData.Protect(
                                    Encoding.UTF8.GetBytes(n + "\n" + m + "\n" + k + "\n" + autoRun + "\n" + readAloud),
                                    null, DataProtectionScope.CurrentUser));
        using (var r = Registry.CurrentUser.CreateSubKey(reg))
        {
            if (C<CheckBox>("startup").IsChecked == true)
                r.SetValue("FreefallNotch", "\"" + Assembly.GetExecutingAssembly().Location + "\"");
            else
                r.DeleteValue("FreefallNotch", false);
        }
        vendor = n;
        id = m;
        key = k;
        secret.Clear();
        Home();
        Say("Settings saved.");
    }
    void Listen(bool on)
    {
        listening = on;
        C<TextBlock>("micLabel").Text = on ? "Cancel" : "Speak";
        C<TextBlock>("brand").Text = on ? "Listening" : "Freefall";
        foreach (string n in new[] { "settings", "run", "demo" })
            C<Button>(n).IsEnabled = !on;
    }
    static Grammar Commands()
    {
        return new Grammar(
            new Choices("open calculator", "open notepad", "what time is it", "open settings", "open file explorer"));
    }
    void Speak(string text)
    {
        if (!readAloud || testing || string.IsNullOrWhiteSpace(text))
            return;
        try
        {
            if (narrator == null)
                narrator = new System.Speech.Synthesis.SpeechSynthesizer();
            narrator.SpeakAsyncCancelAll();
            narrator.SpeakAsync(text.Substring(0, Math.Min(text.Length, 600)));
        }
        catch
        {
            Say(text + " (Voice playback unavailable.)");
        }
    }
    void Mic()
    {
        if (busy)
            return;
        if (listening)
        {
            speech.RecognizeAsyncCancel();
            return;
        }
        if (narrator != null)
            narrator.SpeakAsyncCancelAll();
        Expand(true);
        Home();
        try
        {
            if (speech == null)
            {
                speech = new SpeechRecognitionEngine(new System.Globalization.CultureInfo("en-US"));
                speech.LoadGrammar(Commands());
                speech.LoadGrammar(new DictationGrammar());
                speech.InitialSilenceTimeout = TimeSpan.FromSeconds(7);
                speech.EndSilenceTimeout = TimeSpan.FromMilliseconds(950);
                speech.RecognizeCompleted += (s, e) => w.Dispatcher.BeginInvoke(
                    new Action(() =>
                               {
                                   Listen(false);
                                   speech.SetInputToNull();
                                   if (e.Cancelled)
                                   {
                                       Say("Listening stopped.");
                                       return;
                                   }
                                   if (e.Error != null || e.Result == null)
                                   {
                                       Say("I didn’t catch that. Check your microphone and try again.");
                                       return;
                                   }
                                   task.Text = e.Result.Text;
                                   if (autoRun && e.Result.Confidence >= 0.72f)
                                       Run();
                                   else
                                       Say("Check the words, then press Run command.");
                               }));
            }
            speech.SetInputToDefaultAudioDevice();
            Listen(true);
            Say("Listening… speak now, then pause.");
            speech.RecognizeAsync(RecognizeMode.Single);
        }
        catch (Exception e)
        {
            if (speech != null)
            {
                speech.Dispose();
                speech = null;
            }
            Listen(false);
            Say("Microphone unavailable. " + e.Message);
        }
    }
    void Run()
    {
        string t = task.Text.Trim();
        if (t == "")
        {
            Say("Click Speak or type a command first.");
            return;
        }
        string app = null;
        switch (t.TrimEnd('.', '?', '!').ToLowerInvariant())
        {
        case "open notepad":
            app = "notepad.exe";
            break;
        case "open calculator":
            app = "calc.exe";
            break;
        case "open file explorer":
            app = "explorer.exe";
            break;
        case "open settings":
            Prefs();
            return;
        case "what time is it":
            Say(DateTime.Now.ToShortTimeString());
            Speak(DateTime.Now.ToShortTimeString());
            return;
        }
        if (app != null)
        {
            Process.Start(
                Path.Combine(Environment.GetFolderPath(app == "explorer.exe" ? Environment.SpecialFolder.Windows
                                                                             : Environment.SpecialFolder.System),
                             app));
            Expand(false);
            return;
        }
        if (vendor == 0)
        {
            Say("That needs a model. Add your provider and key in Settings.");
            return;
        }
        if (target.SelectedItem == null)
        {
            Apps();
            Say("Choose an open app to share, then run again.");
            return;
        }
        Work(false);
    }
    string token, url;
    Process Start(string path, string args, bool ai)
    {
        var i = new ProcessStartInfo(Path.Combine(dir, path), args) { WorkingDirectory = dir,
                                                                      UseShellExecute = false,
                                                                      CreateNoWindow = true,
                                                                      RedirectStandardOutput = true,
                                                                      RedirectStandardError = true,
                                                                      RedirectStandardInput = true,
                                                                      StandardOutputEncoding = Encoding.UTF8,
                                                                      StandardErrorEncoding = Encoding.UTF8 };
        foreach (var k in i.EnvironmentVariables.Keys.Cast<string>().ToArray())
            if (Regex.IsMatch(k, "^(FREEFALL_|OPENAI_|ANTHROPIC_|GEMINI_|OPENROUTER_|GOOGLE_API_KEY|CLAUDE_API_KEY)",
                              RegexOptions.IgnoreCase))
                i.EnvironmentVariables.Remove(k);
        i.EnvironmentVariables["FREEFALL_OWNER_TOKEN"] = token;
        i.EnvironmentVariables["FREEFALL_OWNER_BRAIN"] = url;
        if (ai)
            i.EnvironmentVariables[providers[vendor].ToUpperInvariant() + "_API_KEY"] = key;
        return Process.Start(i);
    }
    void Kill(Process p)
    {
        try
        {
            if (p != null && !p.HasExited)
                p.Kill();
        }
        catch
        {
        }
    }
    void Stop()
    {
        cancel = true;
        Kill(client);
        Kill(brain);
    }
    string Client(string args)
    {
        if (cancel)
            throw new OperationCanceledException();
        client = Start(@"bin\freefall-windows.exe", "--brain " + url + " " + args, false);
        var a = client.StandardOutput.ReadToEndAsync();
        var b = client.StandardError.ReadToEndAsync();
        if (cancel)
            Kill(client);
        if (!client.WaitForExit(95000))
            throw new Exception("Task timed out.");
        string output = a.Result + "\n" + b.Result;
        if (client.ExitCode != 0)
            throw new Exception(output.Trim());
        return output;
    }
    static string Quote(string t)
    {
        return "\"" +
               Regex.Replace(t, @"(\\*)(\""|$)",
                             m => new string('\\', m.Groups[1].Length * 2) + (m.Groups[2].Length > 0 ? "\\\"" : "")) +
               "\"";
    }
    string Execute(bool demo, string text, string app, bool act)
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        url = "ws://127.0.0.1:" + port + "/v1/session";
        byte[] bytes = new byte[32];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        brain = Start(
            @"brain\python\python.exe",
            "-I -B -m freefall.cli serve --host 127.0.0.1 --port " + port + " --only-named-hosted --provider " +
                (demo ? "fake:demo --decider fake --stt fake:search" : providers[vendor].ToLowerInvariant() + ":" + id),
            !demo);
        var err = brain.StandardError.ReadToEndAsync();
        brain.BeginOutputReadLine();
        for (int j = 0; j < 160; j++)
        {
            if (cancel)
                throw new OperationCanceledException();
            if (brain.HasExited)
                throw new Exception(err.Result);
            try
            {
                using (var c = new TcpClient("127.0.0.1", port)) break;
            }
            catch
            {
                Thread.Sleep(100);
            }
        }
        // Verify the owner proof and discover recipients before allowing real capture.
        string probe = Client("--fake");
        if (!probe.Contains("brain verified:"))
            throw new Exception("Could not verify the local Freefall service.");
        string services = probe.Split('\n').First(x => x.StartsWith("hosted services"));

        if (!demo)
        {
            if (services.StartsWith("hosted services: none"))
                throw new Exception("Check your provider configuration.");
            bool yes = w.Dispatcher.Invoke(
                () => MessageBox.Show(w,
                                      services + "\n\nShare screenshots and app text from " + app +
                                          (" and your command with these services? Freefall targets the topmost " +
                                           "instance of this app.\n\n") +
                                          (act ? "Allow clicks and typing in " + app + " for this task?"
                                               : "Preview only. No clicks or typing.") +
                                          "\n\n" + text,
                                      "Freefall • Confirm task", MessageBoxButton.YesNo, MessageBoxImage.Question,
                                      MessageBoxResult.No) == MessageBoxResult.Yes);
            if (!yes || cancel || brain.HasExited)
                return "Cancelled. No screen shared.";
            w.Dispatcher.Invoke(() =>
                                {
                                    Say("Running… press Esc twice to stop.");
                                    Expand(false);
                                });
        }
        var output =
            Client((demo ? "--fake" : "--yes --private " + Quote(app) + " --mode " + (act ? "background" : "dry-run")) +
                   " --seconds 80 --text " + Quote(text));
        var lines = output.Split('\n')
                        .Where(x => x.StartsWith("say: ") || x.StartsWith("stopped:"))
                        .Select(x => Regex.Replace(x, "^say: ", ""));
        spokenReply = string.Join(" ", lines);
        return (demo ? "Offline demo complete. " : "") + (lines.Any() ? string.Join("\n", lines) : output.Trim());
    }
    async void Work(bool demo)
    {
        if (busy)
            return;
        if (!File.Exists(Path.Combine(dir, @"bin\freefall-windows.exe")) ||
            !File.Exists(Path.Combine(dir, @"brain\python\python.exe")))
        {
            Say("Install Freefall for Windows first. See the README for setup.");
            if (testing)
            {
                File.AppendAllText(log, "Missing Freefall");
                w.Close();
            }
            return;
        }
        busy = true;
        cancel = false;
        C<TextBlock>("brand").Text = "Working";
        Show("stop", true);
        foreach (string n in new[] { "settings", "mic", "run", "demo", "options", "task" })
            C<FrameworkElement>(n).IsEnabled = false;
        Say("Starting Freefall…");
        string text = demo ? "Show me a dry run" : task.Text.Trim(), app = target.SelectedItem as string;
        bool act = mode.SelectedIndex == 1;
        string result;
        spokenReply = null;
        try
        {
            result = await Task.Run(() => Execute(demo, text, app, act));
        }
        catch (Exception e)
        {
            result = "Freefall could not finish. " + e.Message;
            if (key.Length > 0)
                result = result.Replace(key, "[hidden]");
        }
        finally
        {
            Kill(client);
            Kill(brain);
        }
        busy = false;
        C<TextBlock>("brand").Text = "Freefall";
        Show("stop", false);
        foreach (string n in new[] { "settings", "mic", "run", "demo", "options", "task" })
            C<FrameworkElement>(n).IsEnabled = true;
        Expand(true);
        Say(cancel ? "Stopped." : result);
        if (!cancel)
            Speak(spokenReply);
        if (testing)
        {
            File.AppendAllText(log, result);
            w.Close();
        }
    }
    void StyleMode()
    {
        foreach (var n in new[] { "dry", "act" })
            C<Button>(n).Background =
                (System.Windows.Media.Brush) new System.Windows.Media.BrushConverter().ConvertFromString(
                    (mode.SelectedIndex == 0) == (n == "dry") ? "#353740" : "#15161B");
        C<TextBlock>("explain").Text = mode.SelectedIndex == 0
                                           ? "Previews actions without clicking or typing."
                                           : "Works inside the selected app. Your pointer stays put.";
    }
    void Init()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ui.xaml")) w =
            (Window)XamlReader.Load(s);
        task = C<TextBox>("task");
        task.TextChanged += (s, e) => Show("placeholder", task.Text.Length == 0);
        provider = C<ComboBox>("provider");
        mode = C<ComboBox>("mode");
        target = C<ComboBox>("target");
        model = C<TextBox>("model");
        secret = C<PasswordBox>("secret");
        provider.ItemsSource = providers;
        provider.SelectionChanged += (s, e) =>
        {
            if (provider.SelectedIndex >= 0)
            {
                model.Text = defaults[provider.SelectedIndex];
                secret.Clear();
            }
        };
        mode.ItemsSource = new[] { "Dry-run", "Background" };
        mode.SelectedIndex = 0;
        StyleMode();
        Click("dry", () =>
                     {
                         mode.SelectedIndex = 0;
                         StyleMode();
                     });
        Click("act", () =>
                     {
                         mode.SelectedIndex = 1;
                         StyleMode();
                     });
        target.DropDownOpened += (s, e) => Apps();
        if (!testing && File.Exists(cfg))
            try
            {
                var data = Encoding.UTF8
                               .GetString(ProtectedData.Unprotect(File.ReadAllBytes(cfg), null,
                                                                  DataProtectionScope.CurrentUser))
                               .Split('\n');
                id = data[1];
                key = data[2];
                vendor = int.Parse(data[0]);
                autoRun = data.Length < 4 || data[3] == "True";
                readAloud = data.Length >= 5 && data[4] == "True";
            }
            catch
            {
                vendor = 0;
            }
        Click("toggle", () => Expand(!open));
        Click("hide", () => Expand(false));
        Click("mic", Mic);
        Click("run", Run);
        Click("demo", () => Work(true));
        Click("stop", Stop);
        Click("settings", Prefs);
        Click("save", Save);
        Click("back", Home);
        Click("quit", () => w.Close());
        task.KeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter && !busy && !listening)
            {
                e.Handled = true;
                Run();
            }
        };
        w.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                if (listening)
                    Mic();
                else if (busy)
                    Stop();
                else
                    Expand(false);
            }
        };
        w.Closed += (s, e) =>
        {
            Stop();
            if (speech != null)
                speech.Dispose();
            if (narrator != null)
                narrator.Dispose();
        };
        w.SourceInitialized += (s, e) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            SetWindowDisplayAffinity(h, 17);
            hot = !testing && RegisterHotKey(h, 79, 0x4003, 70);
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr a, int msg, IntPtr wp, IntPtr lp, ref bool handled) {
                if (msg == 0x312)
                {
                    handled = true;
                    Mic();
                }
                return IntPtr.Zero;
            });
            Expand(false);
            Home();
        };
        // Offline smoke test uses synthetic speech and the bundled fake provider.
        if (testing)
            w.Loaded += async (s, e) =>
            {
                await Task.Delay(400);
                Expand(true);
                Prefs();
                Home();
                if (testing)
                {
                    vendor = 1;
                    id = defaults[1];
                    Home();
                    await Task.Delay(450);
                    w.UpdateLayout();

                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        408, 530, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bmp.Render(w);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var fs = File.Create(Path.Combine(Environment.CurrentDirectory, "notch-preview.png")))
                        enc.Save(fs);
                    vendor = 0;
                    id = "";
                    Home();
                }
                task.Text = "what time is it";
                Run();
                File.WriteAllText(log, "Shortcut " + hot + " UI " + w.Width + " " + C<TextBlock>("status").Text + "\n");
                try
                {
                    using (var sp = new SpeechRecognitionEngine(new System.Globalization.CultureInfo("en-US")))
                    {
                        sp.LoadGrammar(new DictationGrammar());
                        using (var stream = new MemoryStream()) using (
                            var synth = new System.Speech.Synthesis.SpeechSynthesizer())
                        {
                            synth.SetOutputToWaveStream(stream);
                            synth.Speak("open calculator");
                            synth.SetOutputToNull();
                            stream.Position = 0;
                            sp.LoadGrammar(Commands());
                            sp.SetInputToWaveStream(stream);
                            var result = sp.Recognize();
                            File.AppendAllText(log, "Voice: " + (result == null ? "unrecognized" : result.Text) + "\n");
                        }
                        File.AppendAllText(log, "Synthetic speech test finished\n");
                    }
                }
                catch (Exception ex)
                {
                    File.AppendAllText(log, ex.Message + "\n");
                }
                Work(true);
            };
    }
    [STAThread]
    static void Main(string[] args)
    {
        bool test = args.Contains("--test");
        bool first;
        using (var mutex = new Mutex(true, "Local\\FreefallNotch" + (test ? "Test" : ""), out first))
        {
            if (!first)
            {
                if (!test)
                    try
                    {
                        EventWaitHandle.OpenExisting("Local\\FreefallShow").Set();
                    }
                    catch
                    {
                    }
                return;
            }
            try
            {
                var app = new Application();
                var n = new Notch { testing = test };
                n.Init();
                if (!test)
                {
                    var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\FreefallShow");
                    ThreadPool.RegisterWaitForSingleObject(
                        signal, (o, t) => n.w.Dispatcher.BeginInvoke(new Action(() => n.Expand(true))), null, -1,
                        false);
                }
                app.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    n.Say(e.Exception.Message);
                };
                app.Run(n.w);
            }
            catch (Exception e)
            {
                if (test)
                    File.WriteAllText(log, e.ToString());
                else
                    MessageBox.Show(e.Message, "Freefall Notch");
            }
        }
    }
}
