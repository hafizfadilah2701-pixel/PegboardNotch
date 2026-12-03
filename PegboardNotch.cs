// Pegboard Notch - floating notch ringan (WinForms native, tanpa WebView2).
// Build: lihat Build-dan-Uji.ps1 (csc.exe bawaan Windows, C# 5).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Devices.Radios;

namespace PegboardNotch
{
    public class WifiNetItem
    {
        public string Ssid { get; set; }
        public int Signal { get; set; }
        public bool Secured { get; set; }
        public bool Saved { get; set; }
        public bool Connected { get; set; }
    }

    public class BtDevItem
    {
        public string Name { get; set; }
        public ulong Mac { get; set; }
        public bool Connected { get; set; }
        public int Battery { get; set; }
    }
    public class TaskItem
    {
        public string Text { get; set; }
        public bool Done { get; set; }
    }

    public class NotchState
    {
        public string Theme { get; set; }
        public string Pet { get; set; }
        public string Notes { get; set; }
        public List<TaskItem> Tasks { get; set; }
        public List<string> Files { get; set; }
        public string ShutdownAt { get; set; }
        public bool AutoHideLine { get; set; }
        public bool Pinned { get; set; }
        public bool ShowNetSpeed { get; set; }
        public bool FloatingIsland { get; set; }
        public List<string> ClipHistory { get; set; }
        public string SsWatchDir { get; set; }
        public List<string> SsPresets { get; set; }
        public int SsAutoSec { get; set; }

        public NotchState()
        {
            Theme = "industrial";
            Pet = "calico";
            Notes = "";
            Tasks = new List<TaskItem>();
            Files = new List<string>();
            ShutdownAt = "";
            AutoHideLine = true;
            ShowNetSpeed = true;
            ClipHistory = new List<string>();
            SsWatchDir = "";
            SsPresets = new List<string>();
            SsAutoSec = 15;
        }
    }

    public static class Core
    {
        public static int ParseMinutesToSeconds(string text)
        {
            int m;
            string t = text == null ? "" : text.Trim();
            if (!int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out m) || m < 1 || m > 5256000)
                throw new FormatException("Isi angka menit saja, minimal 1 (contoh: 30).");
            return m * 60;
        }

        public static int TargetDelaySeconds(string text, DateTime now, out DateTime target)
        {
            string t = text == null ? "" : text.Trim().Replace('.', ':');
            DateTime parsed;
            if (!DateTime.TryParseExact(t, new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                throw new FormatException("Tulis jam pakai titik dua, contoh: 23:30.");
            target = now.Date.Add(parsed.TimeOfDay);
            if (target <= now) target = target.AddDays(1);
            return Math.Max(1, (int)Math.Ceiling((target - now).TotalSeconds));
        }

        public static string FormatHms(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)Math.Floor(t.TotalHours), t.Minutes, t.Seconds);
        }

        public static readonly string[] Themes = { "industrial", "retro", "sakura", "lavender", "peach", "matcha" };

        public static void Normalize(NotchState s)
        {
            if (Array.IndexOf(Themes, s.Theme) < 0) s.Theme = "industrial";
            if (s.Pet != "calico" && s.Pet != "cat" && s.Pet != "bot") s.Pet = "calico";
            if (s.Notes == null) s.Notes = "";
            if (s.ShutdownAt == null) s.ShutdownAt = "";
            if (s.Tasks == null) s.Tasks = new List<TaskItem>();
            s.Tasks.RemoveAll(x => x == null || string.IsNullOrEmpty(x.Text));
            if (s.Files == null) s.Files = new List<string>();
            s.Files.RemoveAll(string.IsNullOrEmpty);
            if (s.ClipHistory == null) s.ClipHistory = new List<string>();
            s.ClipHistory.RemoveAll(x => string.IsNullOrEmpty(x) || x.Trim().Length == 0);
            if (s.ClipHistory.Count > 15) s.ClipHistory.RemoveRange(15, s.ClipHistory.Count - 15);
            if (s.SsWatchDir == null) s.SsWatchDir = "";
            if (s.SsPresets == null) s.SsPresets = new List<string>();
            s.SsPresets.RemoveAll(string.IsNullOrEmpty);
            if (s.SsAutoSec < 3 || s.SsAutoSec > 120) s.SsAutoSec = 15;
        }

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr pPath);

        public static string DefaultSsWatchDir()
        {
            string kf = "";
            try
            {
                Guid g = new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F"); // Windows Screenshots Known Folder
                IntPtr p;
                if (SHGetKnownFolderPath(ref g, 0, IntPtr.Zero, out p) == 0 && p != IntPtr.Zero)
                {
                    kf = Marshal.PtrToStringUni(p) ?? "";
                    Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(kf) && Directory.Exists(kf)) return kf;
                }
            }
            catch { }

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            try
            {
                foreach (string d in Directory.GetDirectories(home, "OneDrive*"))
                {
                    string cand = Path.Combine(d, "Pictures", "Screenshots");
                    if (Directory.Exists(cand)) return cand;
                }
            }
            catch { }

            string pic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            if (Directory.Exists(pic)) return pic;
            return !string.IsNullOrEmpty(kf) ? kf : pic;
        }

        public static bool IsImageFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".webp";
        }

        public static string SanitizeFileName(string name)
        {
            string clean = (name ?? "").Trim();
            foreach (char ch in Path.GetInvalidFileNameChars()) clean = clean.Replace(ch.ToString(), "");
            return clean.Length > 0 ? clean : "Screenshot";
        }

        public static string UniqueDestPath(string destDir, string baseName, string ext)
        {
            string clean = SanitizeFileName(baseName);
            string cand = Path.Combine(destDir, clean + ext);
            for (int i = 1; File.Exists(cand); i++)
                cand = Path.Combine(destDir, string.Format("{0} ({1}){2}", clean, i, ext));
            return cand;
        }

        public static NotchState Load(string path)
        {
            if (!File.Exists(path)) return new NotchState();
            try
            {
                var s = new JavaScriptSerializer().Deserialize<NotchState>(File.ReadAllText(path, Encoding.UTF8)) ?? new NotchState();
                Normalize(s);
                return s;
            }
            catch
            {
                // Keep a copy of the unreadable file so notes are never silently lost.
                try { File.Copy(path, path + ".rusak.json", true); } catch { }
                return new NotchState();
            }
        }

        public static void Save(NotchState s, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch { File.Copy(tmp, path, true); File.Delete(tmp); }
        }

        public static int ClearDone(NotchState s) { return s.Tasks.RemoveAll(x => x.Done); }

        public static bool AddFile(NotchState s, string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (s.Files.Any(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase))) return false;
            s.Files.Add(path);
            return true;
        }

        public static bool AddClip(NotchState s, string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string clean = text.Trim();
            if (clean.Length == 0) return false;
            if (text.Length > 4000) text = text.Substring(0, 4000);
            if (s.ClipHistory.Count > 0 && s.ClipHistory[0] == text) return false;
            s.ClipHistory.RemoveAll(x => x == text);
            s.ClipHistory.Insert(0, text);
            if (s.ClipHistory.Count > 15) s.ClipHistory.RemoveRange(15, s.ClipHistory.Count - 15);
            return true;
        }

        public static string FormatSpeed(long bytesPerSec)
        {
            if (bytesPerSec <= 0) return "0K";
            if (bytesPerSec < 1024) return "1K";
            if (bytesPerSec < 1048576) return (bytesPerSec / 1024) + "K";
            return (bytesPerSec / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + "M";
        }

        public static bool ParseWlanInterface(string output, out string ssid, out int signal)
        {
            ssid = ""; signal = 0;
            if (string.IsNullOrEmpty(output)) return false;
            string state = "";
            foreach (var raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = raw.IndexOf(':');
                if (colon <= 0) continue;
                string k = raw.Substring(0, colon).Trim();
                string v = raw.Substring(colon + 1).Trim();
                if (string.Equals(k, "State", StringComparison.OrdinalIgnoreCase)) state = v;
                else if (string.Equals(k, "SSID", StringComparison.OrdinalIgnoreCase) && ssid.Length == 0) ssid = v;
                else if (string.Equals(k, "Signal", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(v.TrimEnd('%', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out signal);
            }
            return string.Equals(state, "connected", StringComparison.OrdinalIgnoreCase) && ssid.Length > 0;
        }

        public static string ParseWlanStatus(string output)
        {
            string ssid; int sig;
            if (!ParseWlanInterface(output, out ssid, out sig)) return "";
            return sig > 0 ? (ssid + " · " + sig + "%") : ssid;
        }

        public static HashSet<string> ParseWlanProfiles(string output)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(output)) return set;
            foreach (var raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = raw.IndexOf(':');
                if (colon <= 0) continue;
                string k = raw.Substring(0, colon).Trim();
                string v = raw.Substring(colon + 1).Trim();
                if (v.Length > 0 && (k.IndexOf("Profile", StringComparison.OrdinalIgnoreCase) >= 0 || k.IndexOf("Profil", StringComparison.OrdinalIgnoreCase) >= 0))
                    set.Add(v);
            }
            return set;
        }

        public static List<WifiNetItem> ParseWlanNetworks(string output, string connectedSsid, int connectedSignal, HashSet<string> savedProfiles)
        {
            var bySsid = new Dictionary<string, WifiNetItem>(StringComparer.OrdinalIgnoreCase);
            WifiNetItem cur = null;
            if (!string.IsNullOrEmpty(output))
            {
                foreach (var raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = raw.IndexOf(':');
                    if (colon <= 0) continue;
                    string k = raw.Substring(0, colon).Trim();
                    string v = raw.Substring(colon + 1).Trim();
                    if (k.StartsWith("SSID ", StringComparison.OrdinalIgnoreCase))
                    {
                        if (v.Length == 0) { cur = null; continue; }
                        if (!bySsid.TryGetValue(v, out cur))
                        {
                            cur = new WifiNetItem
                            {
                                Ssid = v,
                                Saved = savedProfiles != null && savedProfiles.Contains(v),
                                Connected = !string.IsNullOrEmpty(connectedSsid) && string.Equals(v, connectedSsid, StringComparison.OrdinalIgnoreCase)
                            };
                            if (cur.Connected) cur.Saved = true;
                            bySsid[v] = cur;
                        }
                    }
                    else if (cur != null && (string.Equals(k, "Authentication", StringComparison.OrdinalIgnoreCase) || string.Equals(k, "Autentikasi", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (!string.Equals(v, "Open", StringComparison.OrdinalIgnoreCase) && !string.Equals(v, "Terbuka", StringComparison.OrdinalIgnoreCase))
                            cur.Secured = true;
                    }
                    else if (cur != null && (string.Equals(k, "Signal", StringComparison.OrdinalIgnoreCase) || string.Equals(k, "Sinyal", StringComparison.OrdinalIgnoreCase)))
                    {
                        int sig;
                        if (int.TryParse(v.TrimEnd('%', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out sig) && sig > cur.Signal)
                            cur.Signal = sig;
                    }
                }
            }
            if (!string.IsNullOrEmpty(connectedSsid))
            {
                WifiNetItem conn;
                if (!bySsid.TryGetValue(connectedSsid, out conn))
                {
                    conn = new WifiNetItem { Ssid = connectedSsid, Signal = connectedSignal > 0 ? connectedSignal : 80, Secured = true, Saved = true, Connected = true };
                    bySsid[connectedSsid] = conn;
                }
                else
                {
                    conn.Connected = true;
                    conn.Saved = true;
                    if (conn.Signal <= 0 && connectedSignal > 0) conn.Signal = connectedSignal;
                }
            }
            return bySsid.Values
                .OrderByDescending(x => x.Connected)
                .ThenByDescending(x => x.Saved)
                .ThenByDescending(x => x.Signal)
                .ThenBy(x => x.Ssid, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static int RunShutdown(string args)
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
        }

        public static void ScheduleShutdown(int seconds)
        {
            RunShutdown("/a"); // clear old schedule, otherwise /s fails with 1190
            int c = RunShutdown("/s /t " + seconds);
            if (c != 0) throw new InvalidOperationException("Gagal memasang timer (kode " + c + ").");
        }

        public static bool CancelShutdown()
        {
            int c = RunShutdown("/a");
            if (c == 0) return true;
            if (c == 1116) return false;
            throw new InvalidOperationException("Gagal membatalkan timer (kode " + c + ").");
        }
    }

    public class Pal
    {
        public Color Board, Hole, Chassis, Inset, Btn, Border, BorderDark, Accent, Warn, Danger, Red, Green, Text, Muted, Lcd;

        static Color H(string h) { return ColorTranslator.FromHtml(h); }

        public static Pal For(string theme)
        {
            var p = new Pal();
            if (theme == "retro")
            {
                p.Board = H("#D59A3F"); p.Hole = H("#8C5A18"); p.Chassis = H("#FBF6EC"); p.Inset = H("#F2EADC");
                p.Btn = H("#EFE5D3"); p.Border = H("#8B6B4F"); p.BorderDark = H("#3A2719"); p.Accent = H("#DF5B4F");
                p.Warn = H("#C26D1F"); p.Danger = H("#B91C1C"); p.Red = H("#DC2626"); p.Green = H("#4E7A51");
                p.Text = H("#2A1E16"); p.Muted = H("#6C594B"); p.Lcd = H("#D95B43");
            }
            else if (theme == "matcha")
            {
                p.Board = H("#5E7D65"); p.Hole = H("#334738"); p.Chassis = H("#F4F7F2"); p.Inset = H("#E5ECE1");
                p.Btn = H("#E3EBE0"); p.Border = H("#6E8773"); p.BorderDark = H("#243628"); p.Accent = H("#2E7D57");
                p.Warn = H("#C26D1F"); p.Danger = H("#B91C1C"); p.Red = H("#DC2626"); p.Green = H("#2E7D57");
                p.Text = H("#1D2B20"); p.Muted = H("#566B5A"); p.Lcd = H("#2E7D57");
            }
            else if (theme == "lavender")
            {
                p.Board = H("#9D8BB8"); p.Hole = H("#63527E"); p.Chassis = H("#F8F5FC"); p.Inset = H("#EDE6F7");
                p.Btn = H("#EAE2F5"); p.Border = H("#8673A1"); p.BorderDark = H("#37284D"); p.Accent = H("#8B5CF6");
                p.Warn = H("#C26D1F"); p.Danger = H("#B91C1C"); p.Red = H("#DC2626"); p.Green = H("#4E7A51");
                p.Text = H("#2A1F3D"); p.Muted = H("#6B5B82"); p.Lcd = H("#7C3AED");
            }
            else if (theme == "peach")
            {
                p.Board = H("#E3967E"); p.Hole = H("#9C5642"); p.Chassis = H("#FFF7F4"); p.Inset = H("#FBE9E2");
                p.Btn = H("#F7E1D9"); p.Border = H("#B07361"); p.BorderDark = H("#4A2419"); p.Accent = H("#E05A47");
                p.Warn = H("#C26D1F"); p.Danger = H("#B91C1C"); p.Red = H("#DC2626"); p.Green = H("#4E7A51");
                p.Text = H("#381D16"); p.Muted = H("#825B51"); p.Lcd = H("#D94E3B");
            }
            else if (theme == "sakura")
            {
                p.Board = H("#C97B84"); p.Hole = H("#86444C"); p.Chassis = H("#FDF4F5"); p.Inset = H("#F5E5E7");
                p.Btn = H("#F3DFE2"); p.Border = H("#9E646C"); p.BorderDark = H("#471D23"); p.Accent = H("#DB2777");
                p.Warn = H("#C26D1F"); p.Danger = H("#B91C1C"); p.Red = H("#DC2626"); p.Green = H("#4E7A51");
                p.Text = H("#33191D"); p.Muted = H("#7A565C"); p.Lcd = H("#DB2777");
            }
            else
            {
                p.Board = H("#2F3B33"); p.Hole = H("#131715"); p.Chassis = H("#22242A"); p.Inset = H("#111310");
                p.Btn = H("#2B2E36"); p.Border = H("#464C58"); p.BorderDark = H("#0D0E11"); p.Accent = H("#EA580C");
                p.Warn = H("#B45309"); p.Danger = H("#991B1B"); p.Red = H("#EF4444"); p.Green = H("#7FA884");
                p.Text = H("#F2EFE9"); p.Muted = H("#A3AAB8"); p.Lcd = H("#F59E0B");
            }
            return p;
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr pNotify);
    }

    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
        int GetChannelCount(out uint pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr AudioVolume);
        int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
    }

    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        int GetCount(out int SessionCount);
        int GetSession(int SessionCount, out IAudioSessionControl Session);
    }

    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl
    {
        int GetState(out int pRetVal);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
    }

    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        int GetState(out int pRetVal);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        int GetGroupingParam(out Guid pRetVal);
        int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        int RegisterAudioSessionNotification(IntPtr NewNotifications);
        int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        int GetProcessId(out int pRetVal);
        int IsSystemSoundsSession();
    }

    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        int SetMasterVolume(float fLevel, ref Guid EventContext);
        int GetMasterVolume(out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    public class NotchForm : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);
        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO psfi, uint cb, uint flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr hwndParent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr devInfoSet, uint memberIndex, ref SP_DEVINFO_DATA devInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceRegistryProperty(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, uint prop, out uint regDataType, byte[] propBuffer, uint propBufferSize, out uint requiredSize);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDevicePropertyW(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, ref DEVPROPKEY propKey, out uint propType, byte[] propBuffer, uint propBufferSize, out uint requiredSize, uint flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr devInfoSet, ref SP_DEVINFO_DATA devInfoData, StringBuilder deviceInstanceId, int deviceInstanceIdSize, out int requiredSize);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfoSet);
        [DllImport("bthprops.cpl", SetLastError = true)] static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO pbtdi, ref Guid pGuidService, uint dwServiceFlags);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct SYSTEMTIME { public ushort Y, M, DW, D, H, Min, S, Ms; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        const int LineW = 116, LineH = 6, CompactH = 34, MaxCompactW = 340, MaxCompactNetW = 412, ExpandedW = 420, ExpandedH = 390;
        const int CtrlTab = 0, OffTab = 1, TaskTab = 2, NoteTab = 3, FileTab = 4, ClipTab = 5, SsTab = 6;

        readonly string statePath;
        readonly bool noSave;
        readonly string[] shotArgs; // theme, view, path
        NotchState state;
        Pal pal;
        bool expanded, slimLine, pinned, hiddenByFull, userHidden, offActiveShown;
        int modal, tab, step, idleTicks;
        DateTime shutdownAt = DateTime.MinValue;
        bool offStatusErr;
        TextureBrush pegBrush;
        readonly Dictionary<string, SolidBrush> brushCache = new Dictionary<string, SolidBrush>();
        readonly StringBuilder classBuf = new StringBuilder(64);
        CultureInfo idCulture;

        System.Windows.Forms.Timer tick, saveDebounce, animTimer;
        int animFromW, animFromH, animToW, animToH, animStep;
        Action animDone;
        NotifyIcon tray;

        readonly Font fUi = new Font("Segoe UI", 9f, FontStyle.Bold);
        readonly Font fUiReg = new Font("Segoe UI", 9.5f);
        readonly Font fUiStrike = new Font("Segoe UI", 9.5f, FontStyle.Strikeout);
        readonly Font fSmall = new Font("Segoe UI", 8.5f);
        readonly Font fTitle = new Font("Segoe UI", 10f, FontStyle.Bold);
        readonly Font fMono = new Font("Consolas", 10.5f, FontStyle.Bold);
        readonly Font fHero = new Font("Consolas", 20f, FontStyle.Bold);
        readonly Font fHeroActive = new Font("Consolas", 16.5f, FontStyle.Bold);

        readonly List<Control> chrome = new List<Control>();
        Button btnSettings, btnPin, btnCollapse;
        ContextMenuStrip settingsMenu;
        Button[] tabBtns;
        Panel[] pages;

        sealed class FlatSlider : Control
        {
            public int Value = 50;
            public bool Muted;
            public string Kind = "vol"; // "bri", "vol", "app"
            public string Title = "";
            public Bitmap AppIcon;
            public Action<int> ValueChanged;
            public Action IconClicked;
            bool dragging;
            readonly NotchForm host;

            public FlatSlider(NotchForm host)
            {
                this.host = host;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                TabStop = false;
            }

            int TrackX { get { return Title.Length > 0 ? 132 : 36; } }
            int TrackW { get { return Math.Max(30, Width - TrackX - 46); } }

            int PctFromX(int x)
            {
                return Math.Max(0, Math.Min(100, (int)Math.Round((x - TrackX) * 100.0 / TrackW)));
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                if (e.X < 32 && IconClicked != null) { IconClicked(); Invalidate(); return; }
                if (e.X >= TrackX - 4)
                {
                    dragging = true;
                    Value = PctFromX(e.X);
                    if (ValueChanged != null) ValueChanged(Value);
                    Invalidate();
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!dragging) return;
                int v = PctFromX(e.X);
                if (v != Value)
                {
                    Value = v;
                    if (ValueChanged != null) ValueChanged(Value);
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                dragging = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var pal = host.pal;
                using (var bg = new SolidBrush(pal.Inset)) g.FillRectangle(bg, 0, 0, Width, Height);
                using (var bd = new Pen(pal.Border)) g.DrawRectangle(bd, 0, 0, Width - 1, Height - 1);

                int cy = Height / 2;
                if (Kind == "app" && AppIcon != null)
                {
                    g.DrawImage(AppIcon, 10, cy - 8, 16, 16);
                    if (Muted)
                    {
                        using (var mp = new Pen(pal.Red, 2f)) g.DrawLine(mp, 9, cy - 8, 27, cy + 8);
                    }
                }
                else
                {
                    int cx = 18;
                    using (var pen = new Pen(Muted ? pal.Red : pal.Text, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        if (Kind == "bri")
                        {
                            g.DrawEllipse(pen, cx - 3, cy - 3, 6, 6);
                            for (int a = 0; a < 8; a++)
                            {
                                double r = a * Math.PI / 4.0;
                                g.DrawLine(pen, cx + (float)(Math.Cos(r) * 5.0), cy + (float)(Math.Sin(r) * 5.0), cx + (float)(Math.Cos(r) * 7.2), cy + (float)(Math.Sin(r) * 7.2));
                            }
                        }
                        else
                        {
                            g.DrawLines(pen, new[] { new Point(cx - 6, cy - 2), new Point(cx - 3, cy - 2), new Point(cx + 1, cy - 6), new Point(cx + 1, cy + 6), new Point(cx - 3, cy + 2), new Point(cx - 6, cy + 2), new Point(cx - 6, cy - 2) });
                            if (Muted || Value <= 0) { g.DrawLine(pen, cx + 4, cy - 3, cx + 8, cy + 3); g.DrawLine(pen, cx + 8, cy - 3, cx + 4, cy + 3); }
                            else { g.DrawArc(pen, cx + 1, cy - 4, 5, 8, -55, 110); if (Value >= 45) g.DrawArc(pen, cx + 2, cy - 7, 8, 14, -55, 110); }
                        }
                    }
                }

                const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                if (Title.Length > 0)
                    TextRenderer.DrawText(g, Title, host.fUi, new Rectangle(32, 0, 96, Height), Muted ? pal.Muted : pal.Text, tf);

                var tr = new Rectangle(TrackX, cy - 5, TrackW, 10);
                using (var tb = new SolidBrush(pal.Chassis)) g.FillRectangle(tb, tr);
                using (var tp = new Pen(pal.Border)) g.DrawRectangle(tp, tr);
                int fw = (int)Math.Round((tr.Width - 2) * Math.Max(0, Math.Min(100, Muted ? 0 : Value)) / 100.0);
                if (fw > 0)
                    using (var fb = new SolidBrush(pal.Accent)) g.FillRectangle(fb, tr.X + 1, tr.Y + 1, fw, tr.Height - 2);

                string pctTxt = Muted ? "Mute" : (Value + "%");
                TextRenderer.DrawText(g, pctTxt, host.fSmall, new Rectangle(Width - 42, 0, 38, Height), Muted ? pal.Red : pal.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        sealed class ToggleSwitch : Control
        {
            public bool Checked;
            public bool Busy;
            public Action<bool> Toggled;
            readonly NotchForm host;

            public ToggleSwitch(NotchForm host)
            {
                this.host = host;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                TabStop = false;
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button != MouseButtons.Left || Busy) return;
                Checked = !Checked;
                Invalidate();
                if (Toggled != null) Toggled(Checked);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var pal = host.pal;
                using (var ch = new SolidBrush(pal.Chassis)) g.FillRectangle(ch, 0, 0, Width, Height);
                int d = Height - 1;
                using (var path = new GraphicsPath())
                {
                    path.AddArc(0, 0, d, d, 90, 180);
                    path.AddArc(Width - 1 - d, 0, d, d, -90, 180);
                    path.CloseFigure();
                    using (var bg = new SolidBrush(Checked ? pal.Accent : pal.Btn)) g.FillPath(bg, path);
                    using (var bd = new Pen(pal.BorderDark)) g.DrawPath(bd, path);
                }
                int r = Height - 8;
                int tx = Checked ? (Width - r - 4) : 4;
                using (var tb = new SolidBrush(Busy ? pal.Muted : (Checked ? Color.White : pal.Text)))
                    g.FillEllipse(tb, tx, 4, r, r);
            }
        }

        sealed class NetBtRow : Control
        {
            public bool IsWifi;
            public string Title = "";
            public string Status = "";
            public bool Connected;
            public bool Saved;
            public int Signal;
            public Action Clicked;
            bool hover;
            readonly NotchForm host;

            public NetBtRow(NotchForm host)
            {
                this.host = host;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                TabStop = false;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button == MouseButtons.Left && Clicked != null) Clicked();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var pal = host.pal;
                using (var bg = new SolidBrush((hover || Connected) ? pal.Btn : pal.Chassis))
                    g.FillRectangle(bg, 0, 0, Width, Height);
                using (var bd = new Pen(Connected ? pal.Accent : pal.Border))
                    g.DrawRectangle(bd, 0, 0, Width - 1, Height - 1);

                if (IsWifi)
                {
                    int bars = Signal >= 75 ? 4 : (Signal >= 50 ? 3 : (Signal >= 25 ? 2 : 1));
                    for (int b = 0; b < 4; b++)
                    {
                        int bh = 4 + b * 3;
                        using (var sb = new SolidBrush(b < bars ? (Connected ? pal.Accent : pal.Text) : pal.Border))
                            g.FillRectangle(sb, 10 + b * 4, 25 - bh, 3, bh);
                    }
                }
                else
                {
                    int cx = 18, cy = Height / 2;
                    using (var ip = new Pen(Connected ? pal.Accent : pal.Text, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(ip, new[] { new Point(cx - 3, cy - 3), new Point(cx + 3, cy + 3), new Point(cx, cy + 6), new Point(cx, cy - 6), new Point(cx + 3, cy - 3), new Point(cx - 3, cy + 3) });
                }

                const TextFormatFlags tfL = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                const TextFormatFlags tfR = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g, Title, host.fUi, new Rectangle(34, 0, Width - 156, Height), pal.Text, tfL);
                Color stCol = Connected ? pal.Green : (Saved ? pal.Text : pal.Muted);
                TextRenderer.DrawText(g, Status, host.fSmall, new Rectangle(Width - 120, 0, 110, Height), stCol, tfR);
            }
        }

        sealed class AppAudioEntry
        {
            public string Name;
            public string ExePath;
            public int Pct;
            public bool Muted;
            public readonly List<ISimpleAudioVolume> Vols = new List<ISimpleAudioVolume>();
        }

        Panel pnlControlView, pnlMixerView, pnlMixerList, pnlWifiView, pnlWifiList, pnlBtView, pnlBtList, pnlWifiCard, pnlBtCard, pnlQuickCard;
        Label lblWifiStatus, lblBtStatus;
        ToggleSwitch tglWifi, tglBt;
        Button btnCtrlTimer;
        Button[] quickJumpBtns;
        FlatSlider sldBri, sldVol;
        string ctrlWifiSub = "Memeriksa...", ctrlBtSub = "Siap · Klik atur";
        int curBriPct = 50;
        bool wlanBusy, wifiScanBusy, btScanBusy;
        readonly List<AppAudioEntry> activeAudioApps = new List<AppAudioEntry>();

        Label lblHero, lblHeroSub, lblOffStatus, lblCustomUnit;
        TextBox txtCustomTime;
        Button btnModeDurasi, btnModeJam, btnStartCustom, btnCancel, btnNow;
        bool customByTime;
        string lastMinText = "45", lastJamText = "23:00";

        TextBox txtTask;
        ListBox lstTasks;
        Label lblTaskCount;

        TextBox txtNote;
        Label lblNotePlaceholder;

        ListBox lstFiles;
        Label lblFileHint;
        ToolTip fileTip, clipTip;
        int lastFileTipIdx = -1, fileDragIdx = -1, lastClipTipIdx = -1;
        Point fileDragStart;
        bool draggingOutFile, ignoringClip, clipListenerAdded;
        readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        ListBox lstClips;
        Label lblClipHint;

        long prevNetRx = -1, prevNetTx = -1, netDown, netUp;

        string hudKind = "", hudLabel = "";
        int hudPct = -1;
        bool hudRestoreSlim, volDragging;
        DateTime hudUntil = DateTime.MinValue;
        System.Windows.Forms.Timer hudTimer, btTimer;
        IAudioEndpointVolume audioVol;
        AudioVolCallback audioCb;
        int lastAudioPct = -1;
        bool lastAudioMute;
        ManagementEventWatcher briWatcher;
        readonly HashSet<string> btConnected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string btPendingFollowup;

        FileSystemWatcher ssWatcher;
        readonly Queue<string> ssQueue = new Queue<string>();
        string ssCurrent;
        int ssRemSec;
        bool ssPaused, ssAutoOpened, ssLoading;
        PictureBox picSsPreview;
        TextBox txtSsName;
        FlowLayoutPanel flowSsPresets;
        Button btnSsSave, btnSsFolder, btnSsCopy, btnSsDiscard;
        Label lblSsStatus;

        public NotchForm(string[] args)
        {
            statePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PegboardNotch", "state.json");
            if (args.Length >= 4 && args[0] == "--screenshot")
            {
                shotArgs = new[] { args[1], args[2], args[3] };
                noSave = true;
                state = SampleState(args[1]);
            }
            else
            {
                state = Core.Load(statePath);
            }
            try { idCulture = new CultureInfo("id-ID"); } catch { idCulture = CultureInfo.InvariantCulture; }
            pinned = state.Pinned;

            DateTime sd;
            if (DateTime.TryParse(state.ShutdownAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out sd) && sd > DateTime.Now)
                shutdownAt = sd;
            else
                state.ShutdownAt = "";

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            AllowDrop = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Pegboard Notch";

            saveDebounce = new System.Windows.Forms.Timer { Interval = 800 };
            saveDebounce.Tick += (s, e) => { saveDebounce.Stop(); SaveNow(); };

            if (string.IsNullOrEmpty(state.SsWatchDir) || !Directory.Exists(state.SsWatchDir))
            {
                string def = Core.DefaultSsWatchDir();
                if (!string.IsNullOrEmpty(def) && (string.IsNullOrEmpty(state.SsWatchDir) || Directory.Exists(def)))
                    state.SsWatchDir = def;
            }

            pal = Pal.For(state.Theme);
            RebuildPegBrush();
            BuildUi();
            ApplyTheme(this);
            RefreshTasks();
            RefreshFiles();
            RefreshClips();
            RefreshSsPresets();
            txtNote.Text = state.Notes;
            UpdateNotePlaceholder();
            saveDebounce.Stop();
            WireDragDrop(this);

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += OnAnimTick;

            hudTimer = new System.Windows.Forms.Timer { Interval = 200 };
            hudTimer.Tick += OnHudTick;

            btTimer = new System.Windows.Forms.Timer { Interval = 1100 };
            btTimer.Tick += OnBtTimerTick;

            Size = new Size(CalcCompactWidth(), CompactH);
            ApplyShape();

            tick = new System.Windows.Forms.Timer { Interval = 1000 };
            tick.Tick += OnTick;
            tick.Start();

            if (shotArgs == null)
            {
                BuildTray();
                StartSsWatcher();
                StartSystemWatchers();
            }
        }

        static NotchState SampleState(string theme)
        {
            var s = new NotchState();
            s.Theme = Array.IndexOf(Core.Themes, theme) >= 0 ? theme : "industrial";
            s.Tasks.Add(new TaskItem { Text = "Kirim tugas sem 5", Done = true });
            s.Tasks.Add(new TaskItem { Text = "Beli kopi susu" });
            s.Tasks.Add(new TaskItem { Text = "Rapikan folder Downloads" });
            s.Notes = "Ide project:\r\nbuat timer matiin laptop yang simpel.";
            s.Files.Add(@"C:\Users\hafiz\Documents\tubes_ae_SAWIT_rapi.docx");
            s.Files.Add(@"C:\Users\hafiz\Documents\Modul_4_DNS.pdf");
            s.Files.Add(@"C:\PROJECT\pegboard-desk\foto");
            s.ClipHistory.Add("https://github.com/hafizfadilah2701-pixel/PegboardNotch");
            s.ClipHistory.Add("git push -u origin main");
            s.ClipHistory.Add("SELECT id, email FROM users WHERE active = 1;");
            return s;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: hide from Alt+Tab
                return cp;
            }
        }

        // ---------- UI construction ----------
        Button Btn(Control parent, string text, int x, int y, int w, int h, string role)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, y, w, h), Tag = role, Font = fUi, Cursor = Cursors.Hand, TabStop = false };
            b.FlatStyle = FlatStyle.Flat;
            parent.Controls.Add(b);
            return b;
        }

        Label Lbl(Control parent, string text, int x, int y, int w, int h, Font f, string role)
        {
            var l = new Label { Text = text, Bounds = new Rectangle(x, y, w, h), Font = f, Tag = role, AutoSize = false };
            parent.Controls.Add(l);
            return l;
        }

        TextBox Tb(Control parent, int x, int y, int w, Font f, string cue)
        {
            var t = new TextBox { Bounds = new Rectangle(x, y, w, 24), Font = f, BorderStyle = BorderStyle.FixedSingle };
            parent.Controls.Add(t);
            if (cue != null) t.HandleCreated += (s, e) => SendMessage(t.Handle, 0x1501, (IntPtr)1, cue); // EM_SETCUEBANNER
            return t;
        }

        void BuildUi()
        {
            btnSettings = Btn(this, "⚙ Atur", 258, 10, 62, 26, "head");
            btnPin = Btn(this, "Pin", 324, 10, 46, 26, pinned ? "head-on" : "head");
            btnCollapse = Btn(this, "▲", 374, 10, 34, 26, "head");
            chrome.AddRange(new Control[] { btnSettings, btnPin, btnCollapse });

            settingsMenu = new ContextMenuStrip();
            settingsMenu.Opened += (s, e) => modal++;
            settingsMenu.Closed += (s, e) => { if (modal > 0) modal--; };
            btnSettings.Click += (s, e) => ShowSettingsMenu();
            btnPin.Click += (s, e) =>
            {
                pinned = !pinned;
                state.Pinned = pinned;
                idleTicks = 0;
                ssAutoOpened = false;
                btnPin.Tag = pinned ? "head-on" : "head";
                Style(btnPin);
                SaveNow();
                if (!pinned) Collapse();
            };
            btnCollapse.Click += (s, e) => Collapse();

            string[] names = { "Kontrol", "Matikan", "Tugas", "Catatan", "Titip File", "Clipboard" };
            var tabTip = new ToolTip { InitialDelay = 250, ReshowDelay = 100 };
            tabBtns = new Button[6];
            pages = new Panel[7];
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                tabBtns[i] = Btn(this, "", 52 + i * 54, 52, 46, 28, "tab");
                tabTip.SetToolTip(tabBtns[i], names[i]);
                tabBtns[i].Paint += (s, e) => DrawTabIcon(e.Graphics, (Button)s, idx);
                tabBtns[i].Click += (s, e) => SelectTab(idx);
                chrome.Add(tabBtns[i]);
                pages[i] = new Panel { Bounds = new Rectangle(12, 88, 396, 290), Tag = "content", Visible = false };
                Controls.Add(pages[i]);
            }
            pages[SsTab] = new Panel { Bounds = new Rectangle(12, 54, 396, 324), Tag = "content", Visible = false };
            Controls.Add(pages[SsTab]);

            BuildControlPage(pages[CtrlTab]);
            BuildOffPage(pages[OffTab]);
            BuildTaskPage(pages[TaskTab]);
            BuildNotePage(pages[NoteTab]);
            BuildFilePage(pages[FileTab]);
            BuildClipPage(pages[ClipTab]);
            BuildSsPage(pages[SsTab]);
        }

        void BuildControlPage(Panel p)
        {
            pnlControlView = new Panel { Bounds = new Rectangle(0, 0, 396, 290), Tag = "content" };
            pnlMixerView = new Panel { Bounds = new Rectangle(0, 0, 396, 290), Tag = "content", Visible = false };
            pnlWifiView = new Panel { Bounds = new Rectangle(0, 0, 396, 290), Tag = "content", Visible = false };
            pnlBtView = new Panel { Bounds = new Rectangle(0, 0, 396, 290), Tag = "content", Visible = false };
            p.Controls.Add(pnlControlView);
            p.Controls.Add(pnlMixerView);
            p.Controls.Add(pnlWifiView);
            p.Controls.Add(pnlBtView);

            // Row 1: Wi-Fi & Bluetooth Bento Cards
            pnlWifiCard = new Panel { Bounds = new Rectangle(8, 8, 186, 52), Cursor = Cursors.Hand };
            pnlWifiCard.Paint += (s, e) => DrawStatusCard(e.Graphics, pnlWifiCard, true, "Wi-Fi", ctrlWifiSub);
            pnlWifiCard.Click += (s, e) => ShowCtrlSubView("wifi");
            pnlControlView.Controls.Add(pnlWifiCard);

            pnlBtCard = new Panel { Bounds = new Rectangle(202, 8, 186, 52), Cursor = Cursors.Hand };
            pnlBtCard.Paint += (s, e) => DrawStatusCard(e.Graphics, pnlBtCard, false, "Bluetooth", ctrlBtSub);
            pnlBtCard.Click += (s, e) => ShowCtrlSubView("bt");
            pnlControlView.Controls.Add(pnlBtCard);

            // Row 2: Power Bento Card + Media Bento Card
            var pwrCard = new Panel { Bounds = new Rectangle(8, 66, 186, 46), Tag = "lcd" };
            pwrCard.Paint += PaintCardBorder;
            pnlControlView.Controls.Add(pwrCard);
            var bLock = Btn(pwrCard, "Kunci", 6, 8, 52, 30, "");
            bLock.Click += (s, e) => { Collapse(); LockWorkStation(); };
            var bSleep = Btn(pwrCard, "Sleep", 62, 8, 52, 30, "");
            bSleep.Click += (s, e) => SleepNow();
            btnCtrlTimer = Btn(pwrCard, "Timer", 118, 8, 62, 30, "accent");
            btnCtrlTimer.Click += (s, e) => SelectTab(OffTab);

            var medCard = new Panel { Bounds = new Rectangle(202, 66, 186, 46), Tag = "lcd" };
            medCard.Paint += PaintCardBorder;
            pnlControlView.Controls.Add(medCard);
            byte[] vks = { 0xB1, 0xB3, 0xB0 }; // Prev, Play/Pause, Next
            for (int m = 0; m < 3; m++)
            {
                int mi = m;
                byte vk = vks[m];
                var mb = Btn(medCard, "", 8 + m * 58, 8, 54, 30, "");
                mb.Paint += (s, e) => DrawMediaIcon(e.Graphics, (Button)s, mi);
                mb.Click += (s, e) => SendMediaKey(vk);
            }

            // Row 3: Brightness Slider + Volume Slider & Mixer Button
            sldBri = new FlatSlider(this) { Bounds = new Rectangle(8, 120, 380, 36), Kind = "bri", Value = curBriPct };
            sldBri.ValueChanged = v => SetBrightnessPct(v, false);
            pnlControlView.Controls.Add(sldBri);

            sldVol = new FlatSlider(this) { Bounds = new Rectangle(8, 162, 338, 36), Kind = "vol", Value = 50 };
            sldVol.ValueChanged = v => SetVolumePct(v, false);
            sldVol.IconClicked = ToggleMasterMute;
            pnlControlView.Controls.Add(sldVol);

            var btnMix = Btn(pnlControlView, "", 352, 162, 36, 36, "");
            var mixTip = new ToolTip { InitialDelay = 200 };
            mixTip.SetToolTip(btnMix, "Volume per Aplikasi");
            btnMix.Paint += (s, e) => DrawMixerBtnIcon(e.Graphics, (Button)s);
            btnMix.Click += (s, e) => ShowCtrlSubView("mixer");

            // Row 4: Quick Overview & Badge Shortcuts Bento Card
            pnlQuickCard = new Panel { Bounds = new Rectangle(8, 206, 380, 76), Cursor = Cursors.Hand };
            pnlQuickCard.Paint += PaintQuickCard;
            pnlQuickCard.MouseClick += (s, e) =>
            {
                if (e.X < 212) SelectTab(shutdownAt > DateTime.Now ? OffTab : TaskTab);
            };
            pnlControlView.Controls.Add(pnlQuickCard);

            int[] jumpTabs = { TaskTab, FileTab, ClipTab };
            quickJumpBtns = new Button[3];
            for (int q = 0; q < 3; q++)
            {
                int qt = jumpTabs[q];
                var qb = Btn(pnlQuickCard, "", 218 + q * 52, 14, 46, 48, "");
                qb.Paint += (s, e) => DrawQuickJumpBtn(e.Graphics, (Button)s, qt);
                qb.Click += (s, e) => SelectTab(qt);
                quickJumpBtns[q] = qb;
            }

            // Per-App Volume Mixer sub-view
            var bBack = Btn(pnlMixerView, "", 8, 8, 30, 28, "");
            bBack.Paint += (s, e) => DrawNavBtnIcon(e.Graphics, (Button)s, true);
            bBack.Click += (s, e) => ShowCtrlSubView("");
            Lbl(pnlMixerView, "Volume per Aplikasi", 46, 12, 230, 20, fTitle, "text");
            var bRef = Btn(pnlMixerView, "Segarkan", 296, 8, 92, 28, "");
            bRef.Click += (s, e) => PopulateMixerApps(false);

            pnlMixerList = new Panel { Bounds = new Rectangle(8, 42, 380, 240), AutoScroll = true, Tag = "lcd" };
            pnlMixerList.Paint += PaintCardBorder;
            pnlMixerView.Controls.Add(pnlMixerList);

            // Wi-Fi sub-view
            var wBack = Btn(pnlWifiView, "", 8, 8, 30, 28, "");
            wBack.Paint += (s, e) => DrawNavBtnIcon(e.Graphics, (Button)s, true);
            wBack.Click += (s, e) => ShowCtrlSubView("");
            Lbl(pnlWifiView, "Wi-Fi", 46, 12, 84, 20, fTitle, "text");
            lblWifiStatus = Lbl(pnlWifiView, "", 132, 14, 168, 18, fSmall, "muted");
            lblWifiStatus.TextAlign = ContentAlignment.MiddleRight;
            var wRef = Btn(pnlWifiView, "", 308, 8, 30, 28, "");
            wRef.Paint += (s, e) => DrawNavBtnIcon(e.Graphics, (Button)s, false);
            wRef.Click += (s, e) => RefreshWifiViewAsync();
            tglWifi = new ToggleSwitch(this) { Bounds = new Rectangle(344, 10, 44, 24), Checked = true };
            tglWifi.Toggled = on => OnToggleRadio(true, on);
            pnlWifiView.Controls.Add(tglWifi);

            pnlWifiList = new Panel { Bounds = new Rectangle(8, 42, 380, 208), AutoScroll = true, Tag = "lcd" };
            pnlWifiList.Paint += PaintCardBorder;
            pnlWifiView.Controls.Add(pnlWifiList);

            var wSet = Btn(pnlWifiView, "Pengaturan Wi-Fi ↗", 8, 256, 154, 27, "");
            wSet.Font = fSmall;
            wSet.Click += (s, e) => OpenUri("ms-settings:network-wifi");
            var wHint = Lbl(pnlWifiView, "Klik jaringan untuk sambung/putus", 168, 261, 220, 18, fSmall, "muted");
            wHint.TextAlign = ContentAlignment.MiddleRight;

            // Bluetooth sub-view
            var btBack = Btn(pnlBtView, "", 8, 8, 30, 28, "");
            btBack.Paint += (s, e) => DrawNavBtnIcon(e.Graphics, (Button)s, true);
            btBack.Click += (s, e) => ShowCtrlSubView("");
            Lbl(pnlBtView, "Bluetooth", 46, 12, 96, 20, fTitle, "text");
            lblBtStatus = Lbl(pnlBtView, "", 144, 14, 156, 18, fSmall, "muted");
            lblBtStatus.TextAlign = ContentAlignment.MiddleRight;
            var btRef = Btn(pnlBtView, "", 308, 8, 30, 28, "");
            btRef.Paint += (s, e) => DrawNavBtnIcon(e.Graphics, (Button)s, false);
            btRef.Click += (s, e) => RefreshBtViewAsync();
            tglBt = new ToggleSwitch(this) { Bounds = new Rectangle(344, 10, 44, 24), Checked = true };
            tglBt.Toggled = on => OnToggleRadio(false, on);
            pnlBtView.Controls.Add(tglBt);

            pnlBtList = new Panel { Bounds = new Rectangle(8, 42, 380, 208), AutoScroll = true, Tag = "lcd" };
            pnlBtList.Paint += PaintCardBorder;
            pnlBtView.Controls.Add(pnlBtList);

            var btSet = Btn(pnlBtView, "Pengaturan Bluetooth ↗", 8, 256, 170, 27, "");
            btSet.Font = fSmall;
            btSet.Click += (s, e) => OpenUri("ms-settings:bluetooth");
            var btHint = Lbl(pnlBtView, "Klik perangkat untuk sambung/putus", 180, 261, 208, 18, fSmall, "muted");
            btHint.TextAlign = ContentAlignment.MiddleRight;
        }

        void BuildOffPage(Panel p)
        {
            var lcd = new Panel { Bounds = new Rectangle(8, 8, 380, 62), Tag = "lcd" };
            p.Controls.Add(lcd);
            lblHero = Lbl(lcd, "Laptop Aktif", 4, 4, 372, 34, fHero, "hero");
            lblHero.TextAlign = ContentAlignment.MiddleCenter;
            lblHeroSub = Lbl(lcd, "", 4, 38, 372, 20, fSmall, "muted");
            lblHeroSub.TextAlign = ContentAlignment.MiddleCenter;

            Lbl(p, "Matikan otomatis dalam (tinggal klik):", 8, 74, 380, 16, fSmall, "muted");
            string[] labels = { "15 Menit", "30 Menit", "1 Jam", "2 Jam" };
            int[] mins = { 15, 30, 60, 120 };
            for (int i = 0; i < 4; i++)
            {
                int m = mins[i];
                var b = Btn(p, labels[i], 8 + i * 97, 92, 89, 28, "");
                b.Click += (s, e) => ScheduleFromMinutes(m.ToString(CultureInfo.InvariantCulture));
            }

            btnModeDurasi = Btn(p, "Durasi (menit)", 8, 126, 188, 24, "tab-on");
            btnModeJam = Btn(p, "Jam tertentu", 200, 126, 188, 24, "tab");
            btnModeDurasi.Click += (s, e) => SetCustomMode(false);
            btnModeJam.Click += (s, e) => SetCustomMode(true);

            txtCustomTime = Tb(p, 8, 156, 100, fMono, null);
            txtCustomTime.Text = lastMinText;
            txtCustomTime.TextAlign = HorizontalAlignment.Center;
            lblCustomUnit = Lbl(p, "menit", 114, 159, 118, 20, fSmall, "muted");
            btnStartCustom = Btn(p, "Mulai Timer", 238, 154, 150, 28, "accent");
            btnStartCustom.Click += (s, e) => { if (customByTime) ScheduleAtTime(txtCustomTime.Text); else ScheduleFromMinutes(txtCustomTime.Text); };
            EnterClicks(txtCustomTime, btnStartCustom);

            btnCancel = Btn(p, "Batalkan Timer", 8, 188, 380, 28, "warn");
            btnCancel.Visible = false;
            btnCancel.Click += (s, e) => CancelTimer();
            btnNow = Btn(p, "Matikan Sekarang", 8, 220, 380, 28, "danger");
            btnNow.Click += (s, e) => ShutdownNow();

            lblOffStatus = Lbl(p, "Aman. Pilih tombol di atas kalau mau laptop mati sendiri.", 8, 252, 380, 32, fSmall, "statusbox");
            lblOffStatus.Padding = new Padding(6, 4, 6, 4);
        }

        void SetCustomMode(bool byTime)
        {
            if (byTime == customByTime) return;
            string cur = txtCustomTime.Text.Trim();
            if (!string.IsNullOrEmpty(cur))
            {
                if (customByTime) lastJamText = cur;
                else lastMinText = cur;
            }
            customByTime = byTime;
            btnModeDurasi.Tag = byTime ? "tab" : "tab-on";
            btnModeJam.Tag = byTime ? "tab-on" : "tab";
            Style(btnModeDurasi);
            Style(btnModeJam);
            txtCustomTime.Text = byTime ? lastJamText : lastMinText;
            lblCustomUnit.Text = byTime ? "format HH:MM" : "menit";
            txtCustomTime.Focus();
            txtCustomTime.SelectAll();
        }

        void BuildTaskPage(Panel p)
        {
            txtTask = Tb(p, 8, 8, 320, fUiReg, "Ketik tugas lalu tekan Enter...");
            var add = Btn(p, "+", 334, 7, 54, 26, "accent");
            add.Click += (s, e) => AddTask();
            EnterClicks(txtTask, add);

            lstTasks = new ListBox { Bounds = new Rectangle(8, 40, 380, 206), IntegralHeight = false, Font = fUiReg, BorderStyle = BorderStyle.FixedSingle, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26 };
            lstTasks.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= state.Tasks.Count) return;
                var t = state.Tasks[e.Index];
                using (var bg = new SolidBrush(pal.Inset)) e.Graphics.FillRectangle(bg, e.Bounds);

                var box = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 6, 14, 14);
                using (var cb = new SolidBrush(t.Done ? pal.Accent : pal.Chassis)) e.Graphics.FillRectangle(cb, box);
                using (var cp = new Pen(t.Done ? pal.Accent : pal.Border)) e.Graphics.DrawRectangle(cp, box);
                if (t.Done)
                {
                    using (var chk = new Pen(Color.White, 2f))
                    {
                        e.Graphics.DrawLine(chk, box.X + 3, box.Y + 7, box.X + 6, box.Y + 10);
                        e.Graphics.DrawLine(chk, box.X + 6, box.Y + 10, box.X + 11, box.Y + 4);
                    }
                }

                var tr = new Rectangle(e.Bounds.X + 28, e.Bounds.Y, e.Bounds.Width - 34, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, t.Text, t.Done ? fUiStrike : fUiReg, tr, t.Done ? pal.Muted : pal.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
            lstTasks.MouseDown += (s, e) =>
            {
                int idx = lstTasks.IndexFromPoint(e.Location);
                if (idx >= 0 && idx < state.Tasks.Count)
                {
                    state.Tasks[idx].Done = !state.Tasks[idx].Done;
                    SaveNow();
                    lstTasks.Invalidate(lstTasks.GetItemRectangle(idx));
                    UpdateTaskCount();
                }
                lstTasks.ClearSelected();
            };
            lstTasks.SelectedIndexChanged += (s, e) => { if (lstTasks.SelectedIndex >= 0) lstTasks.ClearSelected(); };
            p.Controls.Add(lstTasks);

            lblTaskCount = Lbl(p, "", 8, 258, 236, 20, fSmall, "muted");
            var clear = Btn(p, "Hapus yang selesai", 248, 252, 140, 28, "");
            clear.Click += (s, e) => { if (Core.ClearDone(state) > 0) { RefreshTasks(); SaveNow(); } };
        }

        void UpdateNotePlaceholder()
        {
            if (lblNotePlaceholder != null) lblNotePlaceholder.Visible = string.IsNullOrEmpty(txtNote.Text);
        }

        void BuildNotePage(Panel p)
        {
            txtNote = new TextBox { Bounds = new Rectangle(8, 8, 380, 250), Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Font = fUiReg, BorderStyle = BorderStyle.FixedSingle };
            txtNote.TextChanged += (s, e) => { UpdateNotePlaceholder(); state.Notes = txtNote.Text; saveDebounce.Stop(); saveDebounce.Start(); };
            p.Controls.Add(txtNote);

            lblNotePlaceholder = Lbl(txtNote, "Ketik catatan cepat di sini...", 4, 3, 350, 22, fUiReg, "note-ph");
            lblNotePlaceholder.Cursor = Cursors.IBeam;
            lblNotePlaceholder.Click += (s, e) => txtNote.Focus();

            Lbl(p, "Tersimpan otomatis waktu kamu mengetik.", 8, 264, 380, 20, fSmall, "muted");
        }

        void BuildFilePage(Panel p)
        {
            var drop = new Panel { Bounds = new Rectangle(8, 8, 380, 44), Tag = "drop" };
            drop.Paint += (s, e) =>
            {
                using (var pen = new Pen(pal.Border) { DashStyle = DashStyle.Dash })
                    e.Graphics.DrawRectangle(pen, 0, 0, drop.Width - 1, drop.Height - 1);
            };
            p.Controls.Add(drop);
            var dl = Lbl(drop, "Tarik file / folder ke sini buat dititip", 3, 3, 374, 38, fUi, "muted");
            dl.TextAlign = ContentAlignment.MiddleCenter;

            lstFiles = new ListBox { Bounds = new Rectangle(8, 58, 380, 176), IntegralHeight = false, Font = fUiReg, BorderStyle = BorderStyle.FixedSingle, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 26 };
            lstFiles.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= lstFiles.Items.Count) return;
                bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using (var bg = new SolidBrush(sel ? pal.Btn : pal.Inset)) e.Graphics.FillRectangle(bg, e.Bounds);
                if (sel) { using (var bar = new SolidBrush(pal.Accent)) e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 2, 3, e.Bounds.Height - 4); }
                if (e.Index < state.Files.Count)
                {
                    var ico = GetFileIcon(state.Files[e.Index]);
                    if (ico != null) e.Graphics.DrawImage(ico, e.Bounds.X + 8, e.Bounds.Y + (e.Bounds.Height - 16) / 2, 16, 16);
                }
                TextRenderer.DrawText(e.Graphics, lstFiles.Items[e.Index].ToString(), fUiReg, new Rectangle(e.Bounds.X + 28, e.Bounds.Y, e.Bounds.Width - 32, e.Bounds.Height), pal.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
            fileTip = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 8000 };
            lstFiles.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { fileDragStart = e.Location; fileDragIdx = lstFiles.IndexFromPoint(e.Location); }
            };
            lstFiles.MouseUp += (s, e) => { fileDragIdx = -1; };
            lstFiles.MouseMove += (s, e) =>
            {
                int idx = lstFiles.IndexFromPoint(e.Location);
                if (idx != lastFileTipIdx)
                {
                    lastFileTipIdx = idx;
                    fileTip.SetToolTip(lstFiles, (idx >= 0 && idx < state.Files.Count) ? state.Files[idx] : "");
                }
                if ((e.Button & MouseButtons.Left) != 0 && fileDragIdx >= 0 && fileDragIdx < state.Files.Count)
                {
                    var ds = SystemInformation.DragSize;
                    if (Math.Abs(e.X - fileDragStart.X) >= ds.Width || Math.Abs(e.Y - fileDragStart.Y) >= ds.Height)
                        StartFileDrag(fileDragIdx);
                }
            };
            lstFiles.MouseLeave += (s, e) => { lastFileTipIdx = -1; fileTip.SetToolTip(lstFiles, ""); };
            lstFiles.DoubleClick += (s, e) => OpenSelectedFile();
            p.Controls.Add(lstFiles);

            var pick = Btn(p, "+ Pilih", 8, 240, 92, 28, "accent");
            pick.Click += (s, e) => PickFiles();
            var open = Btn(p, "Buka", 106, 240, 88, 28, "");
            open.Click += (s, e) => OpenSelectedFile();
            var copy = Btn(p, "Salin File", 200, 240, 88, 28, "");
            copy.Click += (s, e) => CopySelectedFile();
            var rem = Btn(p, "Lepas", 294, 240, 94, 28, "");
            rem.Click += (s, e) => RemoveSelectedFile();

            lblFileHint = Lbl(p, "File tidak dipindah, cuma dicatat alamatnya.", 8, 272, 380, 18, fSmall, "muted");
        }

        static string ShortFolder(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return "";
            string clean = dir.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(clean);
            if (string.IsNullOrEmpty(leaf)) return clean;
            if (clean.Length <= 28) return clean;
            return "...\\" + leaf;
        }

        string SsDestHint()
        {
            return "Simpan ke: " + ShortFolder(state.SsWatchDir) + "\r\nEnter: Simpan  ·  Ctrl+C: Salin  ·  Esc: Buang";
        }

        void PauseSsAutoSave()
        {
            if (ssCurrent != null && !ssPaused)
            {
                ssPaused = true;
                UpdateSsButtons();
            }
        }

        void BuildClipPage(Panel p)
        {
            Lbl(p, "15 teks terakhir yang di-copy (klik buat salin ulang):", 8, 8, 380, 18, fSmall, "muted");
            lstClips = new ListBox { Bounds = new Rectangle(8, 30, 380, 212), IntegralHeight = false, Font = fUiReg, BorderStyle = BorderStyle.FixedSingle, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28 };
            lstClips.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= state.ClipHistory.Count) return;
                bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using (var bg = new SolidBrush(sel ? pal.Btn : pal.Inset)) e.Graphics.FillRectangle(bg, e.Bounds);
                string raw = state.ClipHistory[e.Index].Replace("\r", " ").Replace("\n", " ↵ ").Trim();
                TextRenderer.DrawText(e.Graphics, (e.Index + 1) + ". ", fSmall, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, 24, e.Bounds.Height), pal.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(e.Graphics, raw, fUiReg, new Rectangle(e.Bounds.X + 28, e.Bounds.Y, e.Bounds.Width - 34, e.Bounds.Height), pal.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            };
            clipTip = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 10000 };
            lstClips.MouseMove += (s, e) =>
            {
                int idx = lstClips.IndexFromPoint(e.Location);
                if (idx == lastClipTipIdx) return;
                lastClipTipIdx = idx;
                string tip = (idx >= 0 && idx < state.ClipHistory.Count) ? state.ClipHistory[idx] : "";
                if (tip.Length > 500) tip = tip.Substring(0, 500) + "...";
                clipTip.SetToolTip(lstClips, tip);
            };
            lstClips.MouseLeave += (s, e) => { lastClipTipIdx = -1; clipTip.SetToolTip(lstClips, ""); };
            lstClips.MouseClick += (s, e) =>
            {
                int idx = lstClips.IndexFromPoint(e.Location);
                if (idx >= 0 && idx < state.ClipHistory.Count) CopyClipAt(idx);
                lstClips.ClearSelected();
            };
            p.Controls.Add(lstClips);

            lblClipHint = Lbl(p, "Otomatis mencatat teks yang di-copy.", 8, 255, 258, 22, fSmall, "muted");
            var clear = Btn(p, "Bersihkan", 274, 250, 114, 28, "");
            clear.Click += (s, e) =>
            {
                if (state.ClipHistory.Count == 0) return;
                state.ClipHistory.Clear();
                RefreshClips();
                SaveNow();
                lblClipHint.Text = "Riwayat clipboard dibersihkan.";
            };
        }

        void BuildSsPage(Panel p)
        {
            picSsPreview = new PictureBox { Bounds = new Rectangle(8, 8, 380, 140), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
            p.Controls.Add(picSsPreview);

            Lbl(p, "Nama", 8, 159, 44, 20, fUiReg, "muted");
            txtSsName = Tb(p, 56, 156, 332, fUiReg, "Nama file screenshot...");
            txtSsName.MouseDown += (s, e) => PauseSsAutoSave();
            txtSsName.Enter += (s, e) => { if (!ssLoading) PauseSsAutoSave(); };
            txtSsName.TextChanged += (s, e) => { if (!ssLoading) PauseSsAutoSave(); };

            var addPre = Btn(p, "+ Preset", 8, 187, 68, 26, "");
            addPre.Click += (s, e) => AddSsPreset();
            btnSsFolder = Btn(p, "Folder...", 80, 187, 70, 26, "");
            btnSsFolder.Click += (s, e) => ChooseFolderAndSaveSs();
            flowSsPresets = new FlowLayoutPanel { Bounds = new Rectangle(154, 186, 234, 28), WrapContents = false, AutoScroll = false };
            p.Controls.Add(flowSsPresets);

            btnSsSave = Btn(p, "Simpan", 8, 222, 178, 32, "accent");
            btnSsSave.Click += (s, e) => SaveCurrentSs(state.SsWatchDir);
            EnterClicks(txtSsName, btnSsSave);
            btnSsCopy = Btn(p, "Salin", 192, 222, 94, 32, "");
            btnSsCopy.Click += (s, e) => CopyCurrentSs();
            btnSsDiscard = Btn(p, "Buang", 292, 222, 96, 32, "danger");
            btnSsDiscard.Click += (s, e) => DiscardCurrentSs();

            lblSsStatus = Lbl(p, SsDestHint(), 8, 262, 380, 52, fSmall, "muted");
            UpdateSsButtons();
        }

        static void DrawTabIcon(Graphics g, Button b, int idx)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = b.Width / 2, cy = b.Height / 2;
            using (var pen = new Pen(b.ForeColor, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (idx == CtrlTab) // Sliders / Kontrol
                {
                    g.DrawLine(pen, cx - 7, cy - 4, cx + 7, cy - 4);
                    g.DrawEllipse(pen, cx - 2, cy - 6, 4, 4);
                    g.DrawLine(pen, cx - 7, cy + 4, cx + 7, cy + 4);
                    g.DrawEllipse(pen, cx + 1, cy + 2, 4, 4);
                }
                else if (idx == OffTab) // Power / Matikan
                {
                    g.DrawArc(pen, cx - 6, cy - 5, 12, 12, -55, 290);
                    g.DrawLine(pen, cx, cy - 7, cx, cy - 1);
                }
                else if (idx == TaskTab) // Checklist / Tugas
                {
                    g.DrawLines(pen, new[] { new Point(cx - 7, cy - 3), new Point(cx - 5, cy - 1), new Point(cx - 2, cy - 5) });
                    g.DrawLine(pen, cx + 1, cy - 3, cx + 7, cy - 3);
                    g.DrawRectangle(pen, cx - 7, cy + 2, 4, 4);
                    g.DrawLine(pen, cx + 1, cy + 4, cx + 7, cy + 4);
                }
                else if (idx == NoteTab) // Note / Catatan
                {
                    g.DrawRectangle(pen, cx - 6, cy - 7, 12, 14);
                    g.DrawLine(pen, cx - 3, cy - 3, cx + 3, cy - 3);
                    g.DrawLine(pen, cx - 3, cy, cx + 3, cy);
                    g.DrawLine(pen, cx - 3, cy + 3, cx + 1, cy + 3);
                }
                else if (idx == FileTab) // Folder / Titip File
                {
                    g.DrawLines(pen, new[]
                    {
                        new Point(cx - 7, cy + 6),
                        new Point(cx - 7, cy - 6),
                        new Point(cx - 2, cy - 6),
                        new Point(cx, cy - 3),
                        new Point(cx + 7, cy - 3),
                        new Point(cx + 7, cy + 6),
                        new Point(cx - 7, cy + 6)
                    });
                }
                else // Clipboard
                {
                    g.DrawRectangle(pen, cx - 6, cy - 5, 12, 12);
                    using (var bg = new SolidBrush(b.BackColor)) g.FillRectangle(bg, cx - 3, cy - 7, 6, 3);
                    g.DrawRectangle(pen, cx - 3, cy - 7, 6, 3);
                    g.DrawLine(pen, cx - 3, cy - 1, cx + 3, cy - 1);
                    g.DrawLine(pen, cx - 3, cy + 3, cx + 2, cy + 3);
                }
            }
        }

        void EnterClicks(TextBox t, Button b)
        {
            t.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; b.PerformClick(); } };
        }

        void ShowSettingsMenu()
        {
            settingsMenu.Items.Clear();

            var themeOpts = new[]
            {
                new[] { "industrial", "Tema: Gelap (Industrial)" },
                new[] { "retro", "Tema: Krem (Retro)" },
                new[] { "sakura", "Tema: Pink (Sakura)" },
                new[] { "lavender", "Tema: Ungu (Lavender)" },
                new[] { "peach", "Tema: Peach (Pastel)" },
                new[] { "matcha", "Tema: Hijau (Matcha)" }
            };
            foreach (var opt in themeOpts)
            {
                string key = opt[0];
                var mi = new ToolStripMenuItem(opt[1]) { Checked = state.Theme == key };
                mi.Click += (s, e) => { state.Theme = key; ThemeChanged(); SaveNow(); };
                settingsMenu.Items.Add(mi);
            }
            settingsMenu.Items.Add(new ToolStripSeparator());

            var miCal = new ToolStripMenuItem("Maskot: Kaliko") { Checked = state.Pet == "calico" };
            miCal.Click += (s, e) => { state.Pet = "calico"; Invalidate(); SaveNow(); };
            var miCat = new ToolStripMenuItem("Maskot: Kucing Hitam") { Checked = state.Pet == "cat" };
            miCat.Click += (s, e) => { state.Pet = "cat"; Invalidate(); SaveNow(); };
            var miBot = new ToolStripMenuItem("Maskot: Robot") { Checked = state.Pet == "bot" };
            miBot.Click += (s, e) => { state.Pet = "bot"; Invalidate(); SaveNow(); };

            var miIsland = new ToolStripMenuItem("Bentuk: Floating Island") { Checked = state.FloatingIsland };
            miIsland.Click += (s, e) => { state.FloatingIsland = !state.FloatingIsland; ApplyShape(); Invalidate(); SaveNow(); };

            var miAuto = new ToolStripMenuItem("Standby otomatis jadi garis tipis") { Checked = state.AutoHideLine };
            miAuto.Click += (s, e) => { state.AutoHideLine = !state.AutoHideLine; idleTicks = 0; SaveNow(); };

            var miNet = new ToolStripMenuItem("Tampilkan kecepatan internet") { Checked = state.ShowNetSpeed };
            miNet.Click += (s, e) => { state.ShowNetSpeed = !state.ShowNetSpeed; SyncCompactSize(); Invalidate(); SaveNow(); };

            var miExit = new ToolStripMenuItem("Keluar (0 MB)");
            miExit.Click += (s, e) => ExitApp();

            settingsMenu.Items.AddRange(new ToolStripItem[]
            {
                miCal, miCat, miBot, new ToolStripSeparator(),
                miIsland, miAuto, miNet, new ToolStripSeparator(),
                miExit
            });
            settingsMenu.Show(btnSettings, new Point(0, btnSettings.Height + 2));
        }

        // ---------- theme ----------
        void RebuildPegBrush()
        {
            if (pegBrush != null) pegBrush.Dispose();
            using (var tile = new Bitmap(18, 18))
            {
                using (var g = Graphics.FromImage(tile))
                {
                    g.Clear(pal.Board);
                    using (var hb = new SolidBrush(pal.Hole)) g.FillRectangle(hb, 7, 7, 3, 3);
                    using (var hi = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) g.FillRectangle(hi, 8, 10, 2, 1);
                }
                pegBrush = new TextureBrush(tile);
            }
        }

        void ThemeChanged()
        {
            pal = Pal.For(state.Theme);
            RebuildPegBrush();
            ApplyTheme(this);
            offActiveShown = !offActiveShown;
            UpdateOff();
            Invalidate(true);
        }

        void ApplyTheme(Control root)
        {
            foreach (Control c in root.Controls)
            {
                Style(c);
                if (c.HasChildren) ApplyTheme(c);
            }
        }

        void Style(Control c)
        {
            string role = c.Tag as string ?? "";
            var b = c as Button;
            if (b != null)
            {
                Color bg = pal.Btn, fg = pal.Text;
                if (role == "accent" || role == "tab-on" || role == "head-on") { bg = pal.Accent; fg = Color.White; }
                else if (role == "warn") { bg = pal.Warn; fg = Color.White; }
                else if (role == "danger") { bg = pal.Danger; fg = Color.White; }
                b.BackColor = bg;
                b.ForeColor = fg;
                b.FlatAppearance.BorderColor = pal.BorderDark;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = bg.GetBrightness() > 0.6f ? ControlPaint.Dark(bg, 0.05f) : ControlPaint.Light(bg, 0.25f);
                b.FlatAppearance.MouseDownBackColor = bg;
                return;
            }
            if (c is TextBox || c is ListBox)
            {
                c.BackColor = pal.Inset;
                c.ForeColor = pal.Text;
                return;
            }
            var l = c as Label;
            if (l != null)
            {
                if (role == "statusbox") { l.BackColor = pal.Inset; l.ForeColor = offStatusErr ? pal.Red : pal.Green; }
                else if (role == "note-ph") { l.BackColor = pal.Inset; l.ForeColor = pal.Muted; }
                else
                {
                    l.BackColor = Color.Transparent;
                    l.ForeColor = role == "muted" ? pal.Muted : role == "hero" ? pal.Lcd : pal.Text;
                }
                return;
            }
            if (c is FlowLayoutPanel) { c.BackColor = pal.Chassis; return; }
            if (c is PictureBox) { c.BackColor = pal.Inset; return; }
            if (c is Panel) c.BackColor = role == "content" ? pal.Chassis : pal.Inset;
        }

        // ---------- layout ----------
        static GraphicsPath ShapePath(Rectangle r, int c, bool island)
        {
            var p = new GraphicsPath();
            if (!island)
            {
                p.AddLine(r.X, r.Y, r.Right, r.Y);
                p.AddLine(r.Right, r.Y, r.Right, r.Bottom - c);
                p.AddLine(r.Right, r.Bottom - c, r.Right - c, r.Bottom);
                p.AddLine(r.Right - c, r.Bottom, r.X + c, r.Bottom);
                p.AddLine(r.X + c, r.Bottom, r.X, r.Bottom - c);
            }
            else
            {
                p.AddLine(r.X + c, r.Y, r.Right - c, r.Y);
                p.AddLine(r.Right - c, r.Y, r.Right, r.Y + c);
                p.AddLine(r.Right, r.Y + c, r.Right, r.Bottom - c);
                p.AddLine(r.Right, r.Bottom - c, r.Right - c, r.Bottom);
                p.AddLine(r.Right - c, r.Bottom, r.X + c, r.Bottom);
                p.AddLine(r.X + c, r.Bottom, r.X, r.Bottom - c);
                p.AddLine(r.X, r.Bottom - c, r.X, r.Y + c);
            }
            p.CloseFigure();
            return p;
        }

        void ApplyShape()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int topY = state.FloatingIsland ? (wa.Top + (slimLine ? 6 : 10)) : wa.Top;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, topY);
            var old = Region;
            using (var path = ShapePath(new Rectangle(0, 0, Width, Height), expanded ? 8 : (slimLine ? 2 : 6), state.FloatingIsland))
                Region = new Region(path);
            if (old != null) old.Dispose();
        }

        void AnimateTo(int w, int h, Action onDone)
        {
            if (shotArgs != null || (Width == w && Height == h))
            {
                animTimer.Stop();
                Size = new Size(w, h);
                ApplyShape();
                if (onDone != null) onDone();
                Invalidate();
                return;
            }
            animFromW = Width; animFromH = Height;
            animToW = w; animToH = h;
            animStep = 0;
            animDone = onDone;
            animTimer.Start();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            animStep++;
            const int total = 10;
            double p = Math.Min(1.0, (double)animStep / total);
            double ease = 1.0 - Math.Pow(1.0 - p, 3.0);
            int w = animFromW + (int)Math.Round((animToW - animFromW) * ease);
            int h = animFromH + (int)Math.Round((animToH - animFromH) * ease);
            Size = new Size(w, h);
            ApplyShape();
            Invalidate();
            if (animStep >= total)
            {
                animTimer.Stop();
                var cb = animDone;
                animDone = null;
                if (cb != null) cb();
            }
        }

        internal static void GetCompactParts(NotchState s, DateTime shutdownAt, DateTime now, out string timerText, out string taskText, out string suffixText)
        {
            if (shutdownAt > now)
            {
                var rem = shutdownAt - now;
                string cd = rem.TotalHours >= 1 ? Core.FormatHms(rem) : string.Format("{0:00}:{1:00}", (int)rem.TotalMinutes, rem.Seconds);
                timerText = "⏳ " + cd;
            }
            else timerText = "";

            var pending = s.Tasks.Where(t => !t.Done).ToList();
            taskText = pending.Count > 0 ? ("• " + pending[0].Text) : "";
            string remPart = pending.Count > 1 ? (" (+" + (pending.Count - 1) + ")") : "";
            string filePart = s.Files.Count > 0 ? (s.Files.Count + " file") : "";
            suffixText = taskText != "" ? (remPart + (filePart != "" ? (" · " + filePart) : "")) : filePart;
        }

        int MeasureUi(string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, f, new Size(int.MaxValue, CompactH), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        }

        string NetSpeedText()
        {
            return "↓" + Core.FormatSpeed(netDown) + " ↑" + Core.FormatSpeed(netUp);
        }

        int CalcCompactWidth()
        {
            if (hudKind != "")
            {
                int hw = 40 + MeasureUi(hudLabel, fUi) + (hudPct >= 0 ? 96 : 16);
                return Math.Max(190, Math.Min(360, hw));
            }

            string timerText, taskText, suffixText;
            GetCompactParts(state, shutdownAt, DateTime.Now, out timerText, out taskText, out suffixText);
            int netExtra = state.ShowNetSpeed ? (MeasureUi(NetSpeedText(), fSmall) + 10) : 0;
            if (timerText == "" && taskText == "" && suffixText == "")
                return Math.Max(120, 46 + MeasureUi("Pegboard ▾", fUi) + netExtra + 14);

            int w = 46;
            if (timerText != "") w += MeasureUi(timerText, fUi) + (taskText != "" || suffixText != "" ? 10 : 0);
            w += MeasureUi(taskText, fUi) + MeasureUi(suffixText, fUi) + netExtra;
            return Math.Max(120, Math.Min(state.ShowNetSpeed ? MaxCompactNetW : MaxCompactW, w + 14));
        }

        void SyncCompactSize()
        {
            if (expanded || slimLine || animTimer == null || animTimer.Enabled) return;
            int w = CalcCompactWidth();
            if (Width != w || Height != CompactH)
            {
                Size = new Size(w, CompactH);
                ApplyShape();
            }
        }

        void Collapse()
        {
            expanded = false;
            slimLine = false;
            hudKind = "";
            idleTicks = 0;
            ssAutoOpened = false;
            ssCurrent = null;
            if (picSsPreview != null && picSsPreview.Image != null) { var old = picSsPreview.Image; picSsPreview.Image = null; old.Dispose(); }
            foreach (Control c in Controls) c.Visible = false;
            AnimateTo(CalcCompactWidth(), CompactH, null);
        }

        void SetSlimLine()
        {
            expanded = false;
            slimLine = true;
            hudKind = "";
            prevNetRx = -1;
            foreach (Control c in Controls) c.Visible = false;
            AnimateTo(LineW, LineH, null);
        }

        void Expand(int tabIndex)
        {
            expanded = true;
            slimLine = false;
            hudKind = "";
            idleTicks = 0;
            if (shotArgs == null) Activate();
            AnimateTo(ExpandedW, ExpandedH, () =>
            {
                if (!expanded) return;
                foreach (var c in chrome) c.Visible = true;
                SelectTab(tabIndex);
                Invalidate();
            });
        }

        void SelectTab(int i)
        {
            bool isSs = i == SsTab;
            if (!isSs) { tab = i; ssAutoOpened = false; }
            for (int k = 0; k < 6; k++)
            {
                tabBtns[k].Visible = !isSs;
                pages[k].Visible = !isSs && k == i;
                tabBtns[k].Tag = k == i ? "tab-on" : "tab";
                Style(tabBtns[k]);
            }
            pages[SsTab].Visible = isSs;
            if (i == CtrlTab) RefreshControlPage();
            if (i == OffTab) UpdateOff();
            if (i == TaskTab) txtTask.Focus();
            if (i == NoteTab) { txtNote.Focus(); txtNote.SelectionStart = txtNote.TextLength; }
            if (isSs) ActiveControl = null;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            idleTicks = 0;
            if (!expanded && slimLine) Collapse();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!expanded && e.Button == MouseButtons.Left)
            {
                if (hudKind == "vol" && e.X >= Width - 94)
                {
                    volDragging = true;
                    SetVolumePct(VolPctFromX(e.X));
                    return;
                }
                Expand(tab);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (volDragging && !expanded) SetVolumePct(VolPctFromX(e.X));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            volDragging = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (expanded || slimLine) return;
            if (lastAudioPct < 0) InitAudioWatcher();
            int cur = lastAudioPct >= 0 ? lastAudioPct : 50;
            SetVolumePct(cur + (e.Delta > 0 ? 4 : -4));
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (expanded && !pinned && modal == 0 && !ssAutoOpened) BeginInvoke((Action)Collapse);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (expanded && pages[SsTab].Visible && ssCurrent != null)
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; DiscardCurrentSs(); return; }
                if (e.Control && e.KeyCode == Keys.C && !(ActiveControl == txtSsName && txtSsName.SelectionLength > 0))
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    CopyCurrentSs();
                    return;
                }
                if (e.KeyCode == Keys.Enter && ActiveControl != txtSsName)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    SaveCurrentSs(state.SsWatchDir);
                    return;
                }
            }
            if (e.KeyCode == Keys.Escape && expanded) Collapse();
        }

        // ---------- painting ----------
        SolidBrush Br(string hex)
        {
            SolidBrush b;
            if (!brushCache.TryGetValue(hex, out b)) { b = new SolidBrush(ColorTranslator.FromHtml(hex)); brushCache[hex] = b; }
            return b;
        }

        Graphics pg; float px, py, ps; bool pflip;
        void R(string hex, float rx, float ry, float rw, float rh)
        {
            float x = pflip ? px + (24 - rx - rw) * ps : px + rx * ps;
            pg.FillRectangle(Br(hex), x, py + ry * ps, rw * ps, rh * ps);
        }

        void DrawPet(Graphics g, float x, float y, float scale)
        {
            bool sleeping = shutdownAt > DateTime.Now;
            pg = g; px = x; py = y; ps = scale; pflip = false;
            int leg = step % 2;
            if (state.Pet == "calico")
            {
                if (sleeping)
                {
                    R("#FAF6EE", 4, 12, 15, 6); R("#E67E35", 6, 12, 5, 3); R("#2A211C", 12, 13, 4, 3);
                    R("#FAF6EE", 3, 10, 7, 6); R("#E67E35", 3, 8, 2, 2); R("#2A211C", 8, 8, 2, 2);
                    R("#3A2719", 4, 12, 2, 1); R("#3A2719", 7, 12, 2, 1); R("#E67E35", 18, 14, 4, 2);
                }
                else
                {
                    R("#FAF6EE", 5, 9, 12, 6); R("#E67E35", 7, 9, 5, 4); R("#2A211C", 12, 10, 4, 3);
                    R("#FAF6EE", 14, 5, 6, 6); R("#E67E35", 14, 3, 2, 2); R("#2A211C", 18, 3, 2, 2);
                    R("#2A211C", 15.5f, 7, 1.5f, 1.5f); R("#2A211C", 18.5f, 7, 1.5f, 1.5f); R("#F29CB0", 17, 8.5f, 1.5f, 1);
                    R("#E67E35", 2, 6, 2, 5);
                    R("#FAF6EE", 6 + leg, 15, 2, 4); R("#2A211C", 10 - leg, 15, 2, 4); R("#FAF6EE", 14 + leg, 15, 2, 4);
                }
            }
            else if (state.Pet == "cat")
            {
                if (sleeping)
                {
                    R("#141518", 4, 12, 15, 6); R("#1B1D22", 3, 10, 7, 6); R("#1B1D22", 3, 8, 2, 2);
                    R("#1B1D22", 8, 8, 2, 2); R("#F59E0B", 4, 12, 2, 1); R("#F59E0B", 7, 12, 2, 1); R("#141518", 18, 14, 4, 2);
                }
                else
                {
                    R("#16181D", 5, 9, 12, 6); R("#1B1D22", 14, 5, 6, 6); R("#1B1D22", 14, 3, 2, 2);
                    R("#1B1D22", 18, 3, 2, 2); R("#F59E0B", 16, 7, 1.5f, 1.5f); R("#F59E0B", 18.5f, 7, 1.5f, 1.5f);
                    R("#16181D", 2, 6, 2, 5);
                    R("#111216", 6 + leg, 15, 2, 4); R("#111216", 10 - leg, 15, 2, 4); R("#111216", 14 + leg, 15, 2, 4);
                }
            }
            else
            {
                if (sleeping)
                {
                    R("#6B7280", 11, 4, 2, 3); R("#EA580C", 10, 3, 4, 1.5f); R("#2B2E36", 5, 7, 14, 9);
                    R("#111310", 6, 8, 12, 5); R("#F59E0B", 8, 10, 3, 1); R("#F59E0B", 13, 10, 3, 1); R("#18191D", 4, 16, 16, 3);
                }
                else
                {
                    R("#9CA3AF", 11, 1, 2, 3); R("#EA580C", 10, 0, 4, 1.5f); R("#2E323B", 5, 4, 14, 10);
                    R("#EA580C", 4, 7, 1, 4); R("#EA580C", 19, 7, 1, 4); R("#101310", 7, 6, 10, 5);
                    R("#F59E0B", 8.5f, 7.5f, 2.2f, 2.2f); R("#F59E0B", 13.3f, 7.5f, 2.2f, 2.2f);
                    R("#18191D", 6 + leg, 14, 4, 5); R("#18191D", 14 - leg, 14, 4, 5);
                }
            }
            pg = null;
        }

        void DrawHud(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = 20, cy = Height / 2;
            Color icCol = pal.Board.GetBrightness() < 0.45f ? pal.Lcd : pal.Accent;
            using (var pen = new Pen(icCol, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (hudKind == "vol")
                {
                    g.DrawLines(pen, new[] { new Point(cx - 6, cy - 2), new Point(cx - 3, cy - 2), new Point(cx + 1, cy - 6), new Point(cx + 1, cy + 6), new Point(cx - 3, cy + 2), new Point(cx - 6, cy + 2), new Point(cx - 6, cy - 2) });
                    if (hudPct <= 0) { g.DrawLine(pen, cx + 4, cy - 3, cx + 8, cy + 3); g.DrawLine(pen, cx + 8, cy - 3, cx + 4, cy + 3); }
                    else { g.DrawArc(pen, cx + 1, cy - 4, 6, 8, -55, 110); if (hudPct >= 45) g.DrawArc(pen, cx + 2, cy - 7, 9, 14, -55, 110); }
                }
                else if (hudKind == "bri")
                {
                    g.DrawEllipse(pen, cx - 3, cy - 3, 6, 6);
                    for (int a = 0; a < 8; a++)
                    {
                        double rad = a * Math.PI / 4.0;
                        g.DrawLine(pen, cx + (float)(Math.Cos(rad) * 5.2), cy + (float)(Math.Sin(rad) * 5.2), cx + (float)(Math.Cos(rad) * 7.5), cy + (float)(Math.Sin(rad) * 7.5));
                    }
                }
                else // bt
                {
                    g.DrawLines(pen, new[] { new Point(cx - 4, cy - 4), new Point(cx + 4, cy + 4), new Point(cx, cy + 7), new Point(cx, cy - 7), new Point(cx + 4, cy - 4), new Point(cx - 4, cy + 4) });
                }
            }

            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            int barSpace = hudPct >= 0 ? 94 : 12;
            TextRenderer.DrawText(g, hudLabel, fUi, new Rectangle(36, 0, Math.Max(20, Width - 36 - barSpace), Height), pal.Text, flags);

            if (hudPct >= 0)
            {
                var track = new Rectangle(Width - 88, (Height - 6) / 2, 76, 6);
                using (var tb = new SolidBrush(pal.Inset)) g.FillRectangle(tb, track);
                using (var tp = new Pen(pal.Border)) g.DrawRectangle(tp, track);
                int fillW = (int)Math.Round(74 * Math.Max(0, Math.Min(100, hudPct)) / 100.0);
                if (fillW > 0)
                    using (var fb = new SolidBrush(pal.Accent)) g.FillRectangle(fb, track.X + 1, track.Y + 1, fillW, 4);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (slimLine)
            {
                using (var bg = new SolidBrush(pal.Chassis)) g.FillRectangle(bg, ClientRectangle);
                using (var path = ShapePath(new Rectangle(0, 0, Width - 1, Height - 1), 2, state.FloatingIsland))
                using (var pen = new Pen(pal.Border, 1))
                    g.DrawPath(pen, path);
                Color barCol = shutdownAt > DateTime.Now ? pal.Accent : pal.Muted;
                using (var pill = new SolidBrush(barCol)) g.FillRectangle(pill, 26, 2, Width - 52, 2);
                return;
            }

            g.FillRectangle(pegBrush, ClientRectangle);
            using (var path = ShapePath(new Rectangle(0, 0, Width - 1, Height - 1), expanded ? 8 : 6, state.FloatingIsland))
            using (var pen = new Pen(pal.Border, 1))
                g.DrawPath(pen, path);

            if (!expanded)
            {
                if (hudKind != "") { DrawHud(g); return; }

                DrawPet(g, 10, 4, 1.3f);
                string timerText, taskText, suffixText;
                GetCompactParts(state, shutdownAt, DateTime.Now, out timerText, out taskText, out suffixText);
                const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

                int rightReserve = 12;
                if (state.ShowNetSpeed)
                {
                    string nt = NetSpeedText();
                    int nw = MeasureUi(nt, fSmall);
                    Color nc = (netDown >= 1024 || netUp >= 1024) ? pal.Text : pal.Muted;
                    TextRenderer.DrawText(g, nt, fSmall, new Rectangle(Width - 10 - nw, 0, nw + 4, Height), nc, flags);
                    rightReserve = nw + 18;
                }

                if (timerText == "" && taskText == "" && suffixText == "")
                {
                    TextRenderer.DrawText(g, "Pegboard ▾", fUi, new Rectangle(46, 0, Math.Max(20, Width - 46 - rightReserve), Height), pal.Text, flags);
                    return;
                }

                int x = 46;
                if (timerText != "")
                {
                    int tw = MeasureUi(timerText, fUi);
                    Color tCol = (shutdownAt - DateTime.Now).TotalSeconds <= 60 ? pal.Red : (pal.Board.GetBrightness() < 0.45f ? pal.Lcd : pal.Accent);
                    TextRenderer.DrawText(g, timerText, fUi, new Rectangle(x, 0, tw + 4, Height), tCol, flags);
                    x += tw + 10;
                }

                int avail = Math.Max(0, Width - rightReserve - x);
                if (avail <= 0) return;
                if (taskText != "" && suffixText != "")
                {
                    int sw = MeasureUi(suffixText, fUi);
                    int taskAvail = Math.Max(20, avail - sw);
                    TextRenderer.DrawText(g, taskText, fUi, new Rectangle(x, 0, taskAvail, Height), pal.Text, flags | TextFormatFlags.EndEllipsis);
                    int drawnTaskW = Math.Min(MeasureUi(taskText, fUi), taskAvail);
                    TextRenderer.DrawText(g, suffixText, fUi, new Rectangle(x + drawnTaskW, 0, sw + 4, Height), pal.Text, flags);
                }
                else if (taskText != "")
                {
                    TextRenderer.DrawText(g, taskText, fUi, new Rectangle(x, 0, avail, Height), pal.Text, flags | TextFormatFlags.EndEllipsis);
                }
                else if (suffixText != "")
                {
                    TextRenderer.DrawText(g, suffixText, fUi, new Rectangle(x, 0, avail, Height), pal.Text, flags);
                }
            }
            else
            {
                DrawPet(g, 12, 6, 2f);
                TextRenderer.DrawText(g, "Pegboard Notch", fTitle, new Point(66, 8), pal.Text);
                TextRenderer.DrawText(g, DateTime.Now.ToString("HH:mm  ·  dddd, d MMM", idCulture), fSmall, new Point(67, 28), pal.Text);
            }
        }

        // ---------- tick ----------
        void OnTick(object sender, EventArgs e)
        {
            step ^= 1;
            if (shutdownAt != DateTime.MinValue && shutdownAt <= DateTime.Now)
            {
                shutdownAt = DateTime.MinValue;
                state.ShutdownAt = "";
                SaveNow();
            }
            CheckFullscreen();
            PollSsFolder();
            if (ssCurrent != null && !ssPaused && modal == 0)
            {
                if (--ssRemSec <= 0) SaveCurrentSs(state.SsWatchDir);
                else UpdateSsButtons();
            }
            if (!Visible) return;
            if (!expanded)
            {
                if (state.ShowNetSpeed && !slimLine && hudKind == "" && shotArgs == null) UpdateNetSpeed();
                if (state.AutoHideLine && !pinned && !slimLine && hudKind == "" && modal == 0)
                {
                    var pt = PointToClient(Cursor.Position);
                    if (new Rectangle(-6, -2, Width + 12, Height + 8).Contains(pt)) idleTicks = 0;
                    else if (++idleTicks >= 3) { SetSlimLine(); return; }
                }
                if (!slimLine) { SyncCompactSize(); Invalidate(); }
            }
            else
            {
                Invalidate(new Rectangle(0, 0, 196, 50));
                if (tab == OffTab) UpdateOff();
                if (tab == CtrlTab) UpdateCtrlTimerBtn();
                if (state.AutoHideLine && !pinned && modal == 0 && !ssAutoOpened && !(ActiveControl is TextBox))
                {
                    var pt = PointToClient(Cursor.Position);
                    if (new Rectangle(-6, -2, Width + 12, Height + 8).Contains(pt)) idleTicks = 0;
                    else if (++idleTicks >= 3) Collapse();
                }
            }
        }

        internal static bool IsShellOverlay(string cls, IntPtr hwnd)
        {
            if (cls == "MultitaskingViewFrame" || cls == "XamlExplorerHostIslandWindow" || cls == "ForegroundStaging")
                return true;
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                int pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid <= 0) return false;
                using (var p = Process.GetProcessById(pid))
                {
                    string n = p.ProcessName;
                    return string.Equals(n, "explorer", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(n, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(n, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(n, "SearchHost", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(n, "SearchApp", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        void CheckFullscreen()
        {
            if (userHidden || shotArgs != null) return;
            bool full = false;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != Handle)
            {
                classBuf.Length = 0;
                GetClassName(fg, classBuf, classBuf.Capacity);
                string cls = classBuf.ToString();
                RECT r;
                if (cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd" && GetWindowRect(fg, out r))
                {
                    int style = GetWindowLong(fg, -16); // GWL_STYLE; normal maximized apps keep WS_CAPTION (0xC00000)
                    var scr = Screen.FromHandle(fg);
                    var b = scr.Bounds;
                    bool borderlessFull = (style & 0x00C00000) == 0 && scr.Primary && r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
                    full = borderlessFull && !IsShellOverlay(cls, fg);
                }
            }
            if (full && Visible) { hiddenByFull = true; Hide(); }
            else if (!full && hiddenByFull) { hiddenByFull = false; Show(); }
        }

        // ---------- matikan ----------
        void UpdateOff()
        {
            bool active = shutdownAt > DateTime.Now;
            if (active)
            {
                var rem = shutdownAt - DateTime.Now;
                string cd = rem.TotalHours >= 1 ? Core.FormatHms(rem) : string.Format("{0:00}:{1:00}", (int)rem.TotalMinutes, rem.Seconds);
                lblHero.Font = fHeroActive;
                lblHero.Text = "Mati dalam " + cd;
                lblHero.ForeColor = rem.TotalSeconds <= 60 ? pal.Red : pal.Lcd;
                lblHeroSub.Text = "Laptop mati otomatis jam " + shutdownAt.ToString("HH:mm");
            }
            else
            {
                lblHero.Font = fHero;
                lblHero.Text = "Laptop Aktif";
                lblHero.ForeColor = pal.Green;
                lblHeroSub.Text = "Sekarang jam " + DateTime.Now.ToString("HH:mm");
            }
            if (active == offActiveShown) return;
            offActiveShown = active;
            btnCancel.Visible = active;
        }

        void OffStatus(string msg, bool err)
        {
            offStatusErr = err;
            lblOffStatus.Text = msg;
            lblOffStatus.ForeColor = err ? pal.Red : pal.Green;
        }

        void ApplySchedule(int seconds, string msgFormat)
        {
            Core.ScheduleShutdown(seconds);
            shutdownAt = DateTime.Now.AddSeconds(seconds);
            state.ShutdownAt = shutdownAt.ToString("o");
            SaveNow();
            UpdateOff();
            OffStatus(string.Format(msgFormat, shutdownAt.ToString("HH:mm"), (int)Math.Ceiling(seconds / 60.0)), false);
            SyncCompactSize();
            Invalidate();
        }

        void ScheduleFromMinutes(string text)
        {
            try { ApplySchedule(Core.ParseMinutesToSeconds(text), "Timer jalan! Laptop mati jam {0} ({1} menit lagi)."); }
            catch (Exception ex) { OffStatus(ex.Message, true); }
        }

        void ScheduleAtTime(string text)
        {
            try
            {
                DateTime target;
                ApplySchedule(Core.TargetDelaySeconds(text, DateTime.Now, out target), "Timer jalan! Laptop mati jam {0} (~{1} menit lagi).");
            }
            catch (Exception ex) { OffStatus(ex.Message, true); }
        }

        void CancelTimer()
        {
            try
            {
                bool ok = Core.CancelShutdown();
                shutdownAt = DateTime.MinValue;
                state.ShutdownAt = "";
                SaveNow();
                UpdateOff();
                OffStatus(ok ? "Timer dibatalkan. Laptop tetap nyala." : "Belum ada timer yang aktif.", false);
                SyncCompactSize();
                Invalidate();
            }
            catch (Exception ex) { OffStatus(ex.Message, true); }
        }

        void ShutdownNow()
        {
            DialogResult r;
            modal++;
            try { r = MessageBox.Show(this, "Yakin mau matikan laptop sekarang juga?", "Matikan Laptop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning); }
            finally { modal--; }
            if (r != DialogResult.Yes) return;
            try
            {
                state.ShutdownAt = "";
                SaveNow();
                Core.ScheduleShutdown(0);
            }
            catch (Exception ex) { OffStatus(ex.Message, true); }
        }

        // ---------- tugas ----------
        void RefreshTasks()
        {
            lstTasks.BeginUpdate();
            lstTasks.Items.Clear();
            foreach (var t in state.Tasks) lstTasks.Items.Add(t.Text);
            lstTasks.EndUpdate();
            UpdateTaskCount();
        }

        void UpdateTaskCount()
        {
            int done = state.Tasks.Count(t => t.Done);
            lblTaskCount.Text = string.Format("{0} belum  ·  {1} selesai", state.Tasks.Count - done, done);
            if (!expanded) { SyncCompactSize(); Invalidate(); }
        }

        void AddTask()
        {
            string t = txtTask.Text.Trim();
            if (t.Length == 0) return;
            if (t.Length > 200) t = t.Substring(0, 200);
            state.Tasks.Add(new TaskItem { Text = t });
            txtTask.Clear();
            RefreshTasks();
            SaveNow();
        }

        // ---------- titip file ----------
        void RefreshFiles()
        {
            lstFiles.BeginUpdate();
            lstFiles.Items.Clear();
            foreach (var f in state.Files)
            {
                bool isDir = Directory.Exists(f);
                string name = Path.GetFileName(f.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(name)) name = f;
                if (isDir) name = "[Folder] " + name;
                else if (!File.Exists(f)) name += "  (sudah tidak ada)";
                lstFiles.Items.Add(name);
            }
            lstFiles.EndUpdate();
            if (!expanded) { SyncCompactSize(); Invalidate(); }
        }

        string SelectedFile()
        {
            int i = lstFiles.SelectedIndex;
            if (i < 0 || i >= state.Files.Count) { lblFileHint.Text = "Pilih dulu salah satu file di daftar."; return null; }
            return state.Files[i];
        }

        void OpenSelectedFile()
        {
            string f = SelectedFile();
            if (f == null) return;
            if (!File.Exists(f) && !Directory.Exists(f)) { lblFileHint.Text = "File sudah dipindah atau dihapus."; return; }
            try { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); }
            catch (Exception ex) { lblFileHint.Text = "Gagal membuka: " + ex.Message; }
        }

        void CopySelectedFile()
        {
            string f = SelectedFile();
            if (f == null) return;
            var sc = new StringCollection();
            sc.Add(f);
            try { Clipboard.SetFileDropList(sc); lblFileHint.Text = "Disalin! Tinggal Ctrl+V di folder tujuan."; }
            catch (Exception ex) { lblFileHint.Text = "Gagal menyalin: " + ex.Message; }
        }

        void RemoveSelectedFile()
        {
            int i = lstFiles.SelectedIndex;
            if (i < 0 || i >= state.Files.Count) { lblFileHint.Text = "Pilih dulu salah satu file di daftar."; return; }
            state.Files.RemoveAt(i);
            RefreshFiles();
            SaveNow();
            lblFileHint.Text = "Dilepas dari rak (file aslinya tetap aman).";
        }

        void PickFiles()
        {
            using (var dlg = new OpenFileDialog { Multiselect = true, Title = "Pilih file untuk dititip" })
            {
                DialogResult r;
                modal++;
                try { r = dlg.ShowDialog(this); }
                finally { modal--; }
                if (r == DialogResult.OK) AddFiles(dlg.FileNames);
            }
        }

        void AddFiles(IEnumerable<string> paths)
        {
            int added = paths.Count(p => Core.AddFile(state, p));
            RefreshFiles();
            SaveNow();
            lblFileHint.Text = added > 0 ? added + " file dititip." : "File itu sudah ada di rak.";
        }

        void WireDragDrop(Control root)
        {
            root.AllowDrop = true;
            root.DragEnter += OnDragEnterFiles;
            root.DragDrop += OnDragDropFiles;
            foreach (Control c in root.Controls)
                if (!(c is TextBox)) WireDragDrop(c);
        }

        public static Bitmap LoadShellIcon(string path, bool isDir)
        {
            var shfi = new SHFILEINFO();
            bool exact = !isDir && (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) && File.Exists(path);
            uint flags = exact ? 0x101u : 0x111u; // SHGFI_ICON | SHGFI_SMALLICON | (SHGFI_USEFILEATTRIBUTES)
            uint attr = isDir ? 0x10u : 0x80u;
            IntPtr res = SHGetFileInfo(path, attr, ref shfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero) return null;
            try { using (var ic = Icon.FromHandle(shfi.hIcon)) return ic.ToBitmap(); }
            finally { DestroyIcon(shfi.hIcon); }
        }

        Bitmap GetFileIcon(string path)
        {
            bool isDir = Directory.Exists(path);
            string ext = isDir ? "<dir>" : Path.GetExtension(path).ToLowerInvariant();
            string key = (ext == ".exe" || ext == ".lnk" || ext == ".ico") && File.Exists(path) ? path : (isDir ? "<dir>" : (ext.Length > 0 ? ext : "<file>"));
            Bitmap bmp;
            if (!iconCache.TryGetValue(key, out bmp))
            {
                bmp = LoadShellIcon(key == "<dir>" ? "folder" : (key == "<file>" ? "file" : path), isDir);
                iconCache[key] = bmp;
            }
            return bmp;
        }

        void StartFileDrag(int idx)
        {
            string path = state.Files[idx];
            fileDragIdx = -1;
            if (!File.Exists(path) && !Directory.Exists(path)) { lblFileHint.Text = "File sudah dipindah atau dihapus."; return; }
            modal++;
            draggingOutFile = true;
            DragDropEffects res = DragDropEffects.None;
            try { res = lstFiles.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Move); }
            catch (Exception ex) { lblFileHint.Text = "Gagal seret: " + ex.Message; }
            finally { draggingOutFile = false; if (modal > 0) modal--; }
            if (res == DragDropEffects.Move && !File.Exists(path) && !Directory.Exists(path))
            {
                state.Files.Remove(path);
                SaveNow();
                RefreshFiles();
                lblFileHint.Text = "File dipindahkan dari rak.";
            }
        }

        void OnDragEnterFiles(object sender, DragEventArgs e)
        {
            if (draggingOutFile || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effect = DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Copy;
            if (!expanded) { expanded = true; slimLine = false; Size = new Size(ExpandedW, ExpandedH); ApplyShape(); foreach (var c in chrome) c.Visible = true; }
            if (tab != FileTab || !pages[FileTab].Visible) SelectTab(FileTab);
        }

        void OnDragDropFiles(object sender, DragEventArgs e)
        {
            var arr = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (arr == null) return;
            AddFiles(arr);
            Activate();
        }

        // ---------- screenshot sorter (SS) ----------
        string ssIgnorePath;
        readonly HashSet<string> ssSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void StartSsWatcher()
        {
            try
            {
                if (!Directory.Exists(state.SsWatchDir)) return;
                foreach (string f in Directory.GetFiles(state.SsWatchDir))
                    if (Core.IsImageFile(f)) ssSeen.Add(f);

                ssWatcher = new FileSystemWatcher(state.SsWatchDir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite
                };
                FileSystemEventHandler onNew = (s, e) => OnSsFsEvent(e.FullPath);
                RenamedEventHandler onRen = (s, e) => OnSsFsEvent(e.FullPath);
                ssWatcher.Created += onNew;
                ssWatcher.Changed += onNew;
                ssWatcher.Renamed += onRen;
                ssWatcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        void PollSsFolder()
        {
            if (shotArgs != null || string.IsNullOrEmpty(state.SsWatchDir) || !Directory.Exists(state.SsWatchDir)) return;
            try
            {
                foreach (string f in Directory.GetFiles(state.SsWatchDir))
                {
                    if (!Core.IsImageFile(f) || ssSeen.Contains(f)) continue;
                    string name = Path.GetFileName(f);
                    if (name.StartsWith(".") || name.StartsWith("~")) continue;
                    if (string.Equals(f, ssIgnorePath, StringComparison.OrdinalIgnoreCase)) { ssSeen.Add(f); continue; }
                    try { if (new FileInfo(f).Length == 0) continue; } catch { continue; }
                    ssSeen.Add(f);
                    EnqueueSs(f);
                }
                if (ssWatcher == null) StartSsWatcher();
            }
            catch { }
        }

        void OnSsFsEvent(string fullPath)
        {
            if (!Core.IsImageFile(fullPath)) return;
            string name = Path.GetFileName(fullPath);
            if (name.StartsWith(".") || name.StartsWith("~")) return;
            if (string.Equals(fullPath, ssIgnorePath, StringComparison.OrdinalIgnoreCase)) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(350);
                if (!IsDisposed && IsHandleCreated)
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (!ssSeen.Contains(fullPath) && File.Exists(fullPath))
                            {
                                try { if (new FileInfo(fullPath).Length == 0) return; } catch { return; }
                                ssSeen.Add(fullPath);
                                EnqueueSs(fullPath);
                            }
                        }));
                    }
                    catch { }
            });
        }

        void EnqueueSs(string path)
        {
            if (!File.Exists(path)) return;
            if (string.Equals(path, ssCurrent, StringComparison.OrdinalIgnoreCase) || ssQueue.Contains(path)) return;
            ssQueue.Enqueue(path);
            if (ssCurrent == null) ShowNextSs(true);
        }

        void ShowNextSs(bool autoOpen)
        {
            if (picSsPreview.Image != null) { var old = picSsPreview.Image; picSsPreview.Image = null; old.Dispose(); }
            ssCurrent = null;
            while (ssQueue.Count > 0)
            {
                string cand = ssQueue.Dequeue();
                if (File.Exists(cand)) { ssCurrent = cand; break; }
            }
            if (ssCurrent == null)
            {
                ssLoading = true;
                try { txtSsName.Text = ""; }
                finally { ssLoading = false; }
                lblSsStatus.Text = "Siap. Tekan Win+Shift+S atau PrtSc untuk SS, otomatis muncul di sini.";
                UpdateSsButtons();
                if (ssAutoOpened) Collapse();
                return;
            }
            try
            {
                using (var ms = new MemoryStream(File.ReadAllBytes(ssCurrent)))
                using (var img = Image.FromStream(ms))
                    picSsPreview.Image = new Bitmap(img);
            }
            catch { }
            ssLoading = true;
            try { txtSsName.Text = Path.GetFileNameWithoutExtension(ssCurrent); }
            finally { ssLoading = false; }
            ssPaused = false;
            ssRemSec = state.SsAutoSec;
            lblSsStatus.Text = SsDestHint();
            UpdateSsButtons();
            if (autoOpen)
            {
                ssAutoOpened = !expanded;
                if (!Visible) { userHidden = false; hiddenByFull = false; Show(); }
                Expand(SsTab);
            }
        }

        void UpdateSsButtons()
        {
            bool has = ssCurrent != null;
            btnSsSave.Enabled = has;
            btnSsFolder.Enabled = has;
            btnSsCopy.Enabled = has;
            btnSsDiscard.Enabled = has;
            txtSsName.Enabled = has;
            btnSsSave.Text = has ? (ssPaused ? "Simpan" : string.Format("Simpan ({0}s)", ssRemSec)) : "Simpan";
        }

        void RefreshSsPresets()
        {
            flowSsPresets.SuspendLayout();
            flowSsPresets.Controls.Clear();
            foreach (string dir in state.SsPresets)
            {
                string d = dir;
                string label = Path.GetFileName(d.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(label)) label = d;
                var b = new Button { Text = label, AutoSize = true, Height = 24, FlatStyle = FlatStyle.Flat, Font = fSmall, Cursor = Cursors.Hand, TabStop = false, Margin = new Padding(0, 1, 4, 1) };
                Style(b);
                b.Click += (s, e) => { if (ssCurrent != null) SaveCurrentSs(d); else lblSsStatus.Text = "Preset: " + d; };
                b.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtons.Right)
                    {
                        state.SsPresets.Remove(d);
                        SaveNow();
                        RefreshSsPresets();
                    }
                };
                flowSsPresets.Controls.Add(b);
            }
            flowSsPresets.ResumeLayout();
        }

        void AddSsPreset()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Pilih folder preset SS", SelectedPath = state.SsWatchDir })
            {
                DialogResult r;
                modal++;
                try { r = dlg.ShowDialog(this); }
                finally { modal--; }
                if (r != DialogResult.OK || string.IsNullOrEmpty(dlg.SelectedPath)) return;
                if (!state.SsPresets.Any(p => string.Equals(p, dlg.SelectedPath, StringComparison.OrdinalIgnoreCase)))
                {
                    state.SsPresets.Add(dlg.SelectedPath);
                    SaveNow();
                    RefreshSsPresets();
                }
            }
        }

        void SaveCurrentSs(string destDir)
        {
            if (ssCurrent == null) return;
            string src = ssCurrent;
            string ext = Path.GetExtension(src);
            if (picSsPreview.Image != null) { var old = picSsPreview.Image; picSsPreview.Image = null; old.Dispose(); }
            try
            {
                Directory.CreateDirectory(destDir);
                string dst = Core.UniqueDestPath(destDir, txtSsName.Text, ext);
                if (!string.Equals(src, dst, StringComparison.OrdinalIgnoreCase))
                {
                    ssIgnorePath = dst;
                    File.Move(src, dst);
                }
                lblSsStatus.Text = "Tersimpan: " + Path.GetFileName(dst);
                ShowNextSs(false);
            }
            catch (Exception ex)
            {
                lblSsStatus.Text = "Gagal simpan: " + ex.Message;
                ssPaused = true;
                UpdateSsButtons();
            }
        }

        void ChooseFolderAndSaveSs()
        {
            if (ssCurrent == null) return;
            using (var dlg = new FolderBrowserDialog { Description = "Simpan screenshot ke folder mana?", SelectedPath = state.SsWatchDir })
            {
                DialogResult r;
                modal++;
                try { r = dlg.ShowDialog(this); }
                finally { modal--; }
                if (r == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    SaveCurrentSs(dlg.SelectedPath);
            }
        }

        void CopyCurrentSs()
        {
            if (ssCurrent == null || !File.Exists(ssCurrent)) return;
            try
            {
                using (var ms = new MemoryStream(File.ReadAllBytes(ssCurrent)))
                using (var img = Image.FromStream(ms))
                    Clipboard.SetImage(img);
                lblSsStatus.Text = "Gambar disalin ke Clipboard!";
            }
            catch (Exception ex) { lblSsStatus.Text = "Gagal salin: " + ex.Message; }
        }

        void DiscardCurrentSs()
        {
            if (ssCurrent == null) return;
            string src = ssCurrent;
            if (picSsPreview.Image != null) { var old = picSsPreview.Image; picSsPreview.Image = null; old.Dispose(); }
            try { if (File.Exists(src)) File.Delete(src); } catch { }
            lblSsStatus.Text = "Screenshot dibuang.";
            ShowNextSs(false);
        }

        // ---------- clipboard / network / hud / bluetooth ----------
        sealed class AudioVolCallback : IAudioEndpointVolumeCallback
        {
            readonly NotchForm owner;
            public AudioVolCallback(NotchForm owner) { this.owner = owner; }
            public int OnNotify(IntPtr pNotify)
            {
                if (pNotify == IntPtr.Zero || !owner.IsHandleCreated || owner.IsDisposed) return 0;
                try
                {
                    bool muted = Marshal.ReadInt32(pNotify, 16) != 0;
                    byte[] fb = new byte[4];
                    Marshal.Copy(new IntPtr(pNotify.ToInt64() + 20), fb, 0, 4);
                    int pct = (int)Math.Round(Math.Max(0f, Math.Min(1f, BitConverter.ToSingle(fb, 0))) * 100f);
                    owner.BeginInvoke((Action)(() => owner.OnAudioChanged(pct, muted)));
                }
                catch { }
                return 0;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (shotArgs == null && !clipListenerAdded)
            {
                try { clipListenerAdded = AddClipboardFormatListener(Handle); } catch { }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x031D && shotArgs == null && !ignoringClip) // WM_CLIPBOARDUPDATE
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string t = Clipboard.GetText();
                        if (Core.AddClip(state, t)) { RefreshClips(); SaveNow(); }
                    }
                }
                catch { }
            }
            else if (m.Msg == 0x0219 && shotArgs == null && (int)m.WParam == 0x0007) // WM_DEVICECHANGE / DBT_DEVNODES_CHANGED
            {
                if (btTimer != null) { btTimer.Stop(); btTimer.Start(); }
            }
            base.WndProc(ref m);
        }

        void RefreshClips()
        {
            if (lstClips == null) return;
            lstClips.BeginUpdate();
            lstClips.Items.Clear();
            for (int i = 0; i < state.ClipHistory.Count; i++) lstClips.Items.Add(state.ClipHistory[i]);
            lstClips.EndUpdate();
        }

        void CopyClipAt(int idx)
        {
            if (idx < 0 || idx >= state.ClipHistory.Count) return;
            string text = state.ClipHistory[idx];
            ignoringClip = true;
            try
            {
                Clipboard.SetText(text);
                Core.AddClip(state, text);
                RefreshClips();
                SaveNow();
                lblClipHint.Text = "Disalin ulang ke Clipboard!";
            }
            catch (Exception ex) { lblClipHint.Text = "Gagal menyalin: " + ex.Message; }
            finally { BeginInvoke((Action)(() => { ignoringClip = false; })); }
        }

        void UpdateNetSpeed()
        {
            try
            {
                long rx = 0, tx = 0;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    var nt = ni.NetworkInterfaceType;
                    if (nt == NetworkInterfaceType.Loopback || nt == NetworkInterfaceType.Tunnel) continue;
                    string desc = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    if (desc.Contains("vmware") || desc.Contains("virtualbox") || desc.Contains("vethernet") || desc.Contains("hyper-v") || desc.Contains("loopback")) continue;
                    var st = ni.GetIPv4Statistics();
                    rx += st.BytesReceived;
                    tx += st.BytesSent;
                }
                if (prevNetRx >= 0 && rx >= prevNetRx && tx >= prevNetTx)
                {
                    netDown = rx - prevNetRx;
                    netUp = tx - prevNetTx;
                }
                else { netDown = 0; netUp = 0; }
                prevNetRx = rx;
                prevNetTx = tx;
            }
            catch { netDown = 0; netUp = 0; }
        }

        void TriggerHud(string kind, string label, int pct, int durationMs)
        {
            if (expanded) return;
            if (hudKind == "") hudRestoreSlim = slimLine;
            hudKind = kind;
            hudLabel = label;
            hudPct = pct;
            hudUntil = DateTime.Now.AddMilliseconds(durationMs);
            slimLine = false;
            idleTicks = 0;
            if (!Visible && !hiddenByFull && !userHidden) Show();
            AnimateTo(CalcCompactWidth(), CompactH, null);
            Invalidate();
            hudTimer.Start();
        }

        void OnHudTick(object sender, EventArgs e)
        {
            if (volDragging || hudKind == "" || DateTime.Now < hudUntil) return;
            hudTimer.Stop();
            hudKind = "";
            if (expanded) return;
            if (hudRestoreSlim && state.AutoHideLine && !pinned) SetSlimLine();
            else Collapse();
        }

        int VolPctFromX(int x)
        {
            return Math.Max(0, Math.Min(100, (int)Math.Round((x - (Width - 88)) * 100.0 / 76.0)));
        }

        void SetVolumePct(int pct) { SetVolumePct(pct, true); }

        void SetVolumePct(int pct, bool showHud)
        {
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            try
            {
                if (audioVol == null) InitAudioWatcher();
                if (audioVol != null)
                {
                    Guid g = Guid.Empty;
                    audioVol.SetMasterVolumeLevelScalar(pct / 100f, ref g);
                    if (pct > 0 && lastAudioMute) audioVol.SetMute(false, ref g);
                }
            }
            catch { }
            lastAudioPct = pct;
            if (pct > 0) lastAudioMute = false;
            if (sldVol != null) { sldVol.Value = pct; sldVol.Muted = lastAudioMute; sldVol.Invalidate(); }
            if (showHud) TriggerHud("vol", "Volume " + pct + "%", pct, 2000);
        }

        void ToggleMasterMute()
        {
            bool next = !lastAudioMute;
            try
            {
                if (audioVol == null) InitAudioWatcher();
                if (audioVol != null)
                {
                    Guid g = Guid.Empty;
                    audioVol.SetMute(next, ref g);
                }
            }
            catch { }
            lastAudioMute = next;
            if (sldVol != null) { sldVol.Muted = next; sldVol.Invalidate(); }
        }

        void OnAudioChanged(int pct, bool muted)
        {
            if (pct == lastAudioPct && muted == lastAudioMute) return;
            lastAudioPct = pct;
            lastAudioMute = muted;
            if (sldVol != null) { sldVol.Value = pct; sldVol.Muted = muted; sldVol.Invalidate(); }
            TriggerHud("vol", muted ? "Mute" : ("Volume " + pct + "%"), muted ? 0 : pct, 2000);
        }

        int ReadCurrentBrightness()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (var col = s.Get())
                {
                    foreach (ManagementObject m in col)
                        return Math.Max(0, Math.Min(100, Convert.ToInt32(m["CurrentBrightness"])));
                }
            }
            catch { }
            return curBriPct;
        }

        void SetBrightnessPct(int pct, bool showHud)
        {
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            curBriPct = pct;
            if (sldBri != null) { sldBri.Value = pct; sldBri.Invalidate(); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    using (var col = s.Get())
                    {
                        foreach (ManagementObject m in col)
                            m.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)pct });
                    }
                }
                catch { }
            });
            if (showHud) TriggerHud("bri", "Layar " + pct + "%", pct, 2000);
        }

        void StartSystemWatchers()
        {
            InitAudioWatcher();
            curBriPct = ReadCurrentBrightness();
            if (sldBri != null) sldBri.Value = curBriPct;
            try
            {
                briWatcher = new ManagementEventWatcher(new ManagementScope("root\\WMI"), new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
                briWatcher.EventArrived += (s, e) =>
                {
                    try
                    {
                        int pct = Convert.ToInt32(e.NewEvent.Properties["Brightness"].Value);
                        if (IsHandleCreated && !IsDisposed)
                            BeginInvoke((Action)(() =>
                            {
                                curBriPct = pct;
                                if (sldBri != null) { sldBri.Value = pct; sldBri.Invalidate(); }
                                TriggerHud("bri", "Layar " + pct + "%", pct, 2000);
                            }));
                    }
                    catch { }
                };
                briWatcher.Start();
            }
            catch { briWatcher = null; }

            try
            {
                var initBt = ScanConnectedBluetooth();
                foreach (var kv in initBt) btConnected.Add(kv.Key);
            }
            catch { }
        }

        void InitAudioWatcher()
        {
            try
            {
                if (audioVol != null && audioCb != null) { try { audioVol.UnregisterControlChangeNotify(audioCb); } catch { } }
                audioVol = null;
                var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDevice dev;
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object obj;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return;
                audioVol = (IAudioEndpointVolume)obj;
                float lv;
                if (audioVol.GetMasterVolumeLevelScalar(out lv) == 0)
                    lastAudioPct = (int)Math.Round(Math.Max(0f, Math.Min(1f, lv)) * 100f);
                bool mt;
                if (audioVol.GetMute(out mt) == 0) lastAudioMute = mt;
                if (sldVol != null && lastAudioPct >= 0) { sldVol.Value = lastAudioPct; sldVol.Muted = lastAudioMute; sldVol.Invalidate(); }
                audioCb = new AudioVolCallback(this);
                audioVol.RegisterControlChangeNotify(audioCb);
            }
            catch { audioVol = null; }
        }

        // ---------- bento control center & per-app mixer ----------
        void PaintCardBorder(object sender, PaintEventArgs e)
        {
            var c = (Control)sender;
            using (var pen = new Pen(pal.Border)) e.Graphics.DrawRectangle(pen, 0, 0, c.Width - 1, c.Height - 1);
        }

        void DrawStatusCard(Graphics g, Panel card, bool isWifi, string title, string sub)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(pal.Inset)) g.FillRectangle(bg, 0, 0, card.Width, card.Height);
            using (var bd = new Pen(pal.Border)) g.DrawRectangle(bd, 0, 0, card.Width - 1, card.Height - 1);

            bool active = !sub.StartsWith("Offline", StringComparison.OrdinalIgnoreCase)
                && !sub.StartsWith("Nonaktif", StringComparison.OrdinalIgnoreCase)
                && !sub.StartsWith("Siap", StringComparison.OrdinalIgnoreCase)
                && !sub.StartsWith("Aktif · Pilih", StringComparison.OrdinalIgnoreCase)
                && !sub.StartsWith("Memeriksa", StringComparison.OrdinalIgnoreCase);
            var badge = new Rectangle(10, 12, 28, 28);
            using (var bb = new SolidBrush(active ? pal.Accent : pal.Btn)) g.FillRectangle(bb, badge);
            using (var bp = new Pen(pal.BorderDark)) g.DrawRectangle(bp, badge);

            int cx = badge.X + 14, cy = badge.Y + 14;
            using (var ip = new Pen(active ? Color.White : pal.Text, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (isWifi)
                {
                    g.DrawArc(ip, cx - 7, cy - 5, 14, 14, -135, 90);
                    g.DrawArc(ip, cx - 4, cy - 2, 8, 8, -135, 90);
                    using (var db = new SolidBrush(active ? Color.White : pal.Text)) g.FillEllipse(db, cx - 1.5f, cy + 2.5f, 3f, 3f);
                }
                else
                {
                    g.DrawLines(ip, new[] { new Point(cx - 3, cy - 3), new Point(cx + 3, cy + 3), new Point(cx, cy + 6), new Point(cx, cy - 6), new Point(cx + 3, cy - 3), new Point(cx - 3, cy + 3) });
                }
            }

            const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, title, fUi, new Rectangle(46, 8, card.Width - 64, 18), pal.Text, tf);
            TextRenderer.DrawText(g, sub, fSmall, new Rectangle(46, 26, card.Width - 64, 18), pal.Muted, tf);
            TextRenderer.DrawText(g, "›", fTitle, new Rectangle(card.Width - 18, 0, 14, card.Height), pal.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        static void DrawMediaIcon(Graphics g, Button b, int kind)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = b.Width / 2, cy = b.Height / 2;
            using (var br = new SolidBrush(b.ForeColor))
            using (var pen = new Pen(b.ForeColor, 1.8f))
            {
                if (kind == 0) // Prev
                {
                    g.DrawLine(pen, cx - 5, cy - 5, cx - 5, cy + 5);
                    g.FillPolygon(br, new[] { new Point(cx - 3, cy), new Point(cx + 5, cy - 5), new Point(cx + 5, cy + 5) });
                }
                else if (kind == 1) // Play/Pause
                {
                    g.FillPolygon(br, new[] { new Point(cx - 6, cy - 5), new Point(cx + 1, cy), new Point(cx - 6, cy + 5) });
                    g.FillRectangle(br, cx + 3, cy - 5, 2, 10);
                    g.FillRectangle(br, cx + 7, cy - 5, 2, 10);
                }
                else // Next
                {
                    g.FillPolygon(br, new[] { new Point(cx - 5, cy - 5), new Point(cx + 3, cy), new Point(cx - 5, cy + 5) });
                    g.DrawLine(pen, cx + 5, cy - 5, cx + 5, cy + 5);
                }
            }
        }

        static void DrawNavBtnIcon(Graphics g, Button b, bool isBack)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = b.Width / 2, cy = b.Height / 2;
            using (var pen = new Pen(b.ForeColor, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (isBack)
                {
                    g.DrawLines(pen, new[] { new Point(cx + 2, cy - 5), new Point(cx - 3, cy), new Point(cx + 2, cy + 5) });
                }
                else
                {
                    g.DrawArc(pen, cx - 5, cy - 5, 10, 10, -45, 285);
                    g.DrawLines(pen, new[] { new Point(cx + 1, cy - 5), new Point(cx + 5, cy - 5), new Point(cx + 5, cy - 1) });
                }
            }
        }

        static void DrawMixerBtnIcon(Graphics g, Button b)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = b.Width / 2, cy = b.Height / 2;
            using (var pen = new Pen(b.ForeColor, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, cx - 6, cy - 6, cx - 6, cy + 6);
                g.DrawLine(pen, cx - 8, cy - 2, cx - 4, cy - 2);
                g.DrawLine(pen, cx, cy - 6, cx, cy + 6);
                g.DrawLine(pen, cx - 2, cy + 2, cx + 2, cy + 2);
                g.DrawLine(pen, cx + 6, cy - 6, cx + 6, cy + 6);
                g.DrawLine(pen, cx + 4, cy - 3, cx + 8, cy - 3);
            }
        }

        void PaintQuickCard(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(pal.Inset)) g.FillRectangle(bg, 0, 0, pnlQuickCard.Width, pnlQuickCard.Height);
            using (var bd = new Pen(pal.Border)) g.DrawRectangle(bd, 0, 0, pnlQuickCard.Width - 1, pnlQuickCard.Height - 1);

            string head, body;
            Color bodyCol = pal.Text;
            if (shutdownAt > DateTime.Now)
            {
                var rem = shutdownAt - DateTime.Now;
                string cd = rem.TotalHours >= 1 ? Core.FormatHms(rem) : string.Format("{0:00}:{1:00}", (int)rem.TotalMinutes, rem.Seconds);
                head = "Timer Shutdown Aktif";
                body = "⏳ Mati dalam " + cd;
                bodyCol = pal.Board.GetBrightness() < 0.45f ? pal.Lcd : pal.Accent;
            }
            else
            {
                var pending = state.Tasks.Where(t => !t.Done).ToList();
                head = pending.Count > 0 ? ("Tugas Berikutnya (" + pending.Count + " belum)") : " Fokus & Rak Cepat";
                body = pending.Count > 0 ? ("• " + pending[0].Text) : "Semua tugas beres! Klik buat tambah.";
                if (pending.Count == 0) bodyCol = pal.Muted;
            }
            const TextFormatFlags tf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, head, fSmall, new Rectangle(12, 12, 198, 18), pal.Muted, tf);
            TextRenderer.DrawText(g, body, fUi, new Rectangle(12, 34, 198, 24), bodyCol, tf);
        }

        void DrawQuickJumpBtn(Graphics g, Button b, int targetTab)
        {
            DrawTabIcon(g, b, targetTab);
            int cnt = targetTab == TaskTab ? state.Tasks.Count(t => !t.Done) : (targetTab == FileTab ? state.Files.Count : state.ClipHistory.Count);
            if (cnt <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string s = cnt > 99 ? "99" : cnt.ToString(CultureInfo.InvariantCulture);
            var pill = new Rectangle(b.Width - 18, 2, 16, 14);
            using (var ab = new SolidBrush(pal.Accent)) g.FillEllipse(ab, pill);
            using (var bf = new Font("Segoe UI", 7f, FontStyle.Bold))
                TextRenderer.DrawText(g, s, bf, pill, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void UpdateCtrlTimerBtn()
        {
            if (btnCtrlTimer == null) return;
            if (shutdownAt > DateTime.Now)
            {
                var rem = shutdownAt - DateTime.Now;
                btnCtrlTimer.Text = rem.TotalHours >= 1 ? string.Format("{0}j{1:00}m", (int)rem.TotalHours, rem.Minutes) : string.Format("{0:00}:{1:00}", (int)rem.TotalMinutes, rem.Seconds);
            }
            else btnCtrlTimer.Text = "Timer";
            if (pnlQuickCard != null && pnlControlView.Visible) pnlQuickCard.Invalidate(new Rectangle(0, 0, 214, pnlQuickCard.Height));
        }

        void RefreshControlPage()
        {
            if (pnlControlView != null && !pnlControlView.Visible) ShowCtrlSubView("");
            if (lastAudioPct < 0 && shotArgs == null) InitAudioWatcher();
            if (sldVol != null && lastAudioPct >= 0) { sldVol.Value = lastAudioPct; sldVol.Muted = lastAudioMute; sldVol.Invalidate(); }
            if (shotArgs == null)
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    int b = ReadCurrentBrightness();
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)(() => { curBriPct = b; if (sldBri != null) { sldBri.Value = b; sldBri.Invalidate(); } }));
                });
                RefreshWifiBtCardsAsync();
            }
            UpdateCtrlTimerBtn();
            if (pnlQuickCard != null) pnlQuickCard.Invalidate();
            if (quickJumpBtns != null) foreach (var qb in quickJumpBtns) qb.Invalidate();
        }

        static string RunNetsh(string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo("netsh", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    return output ?? "";
                }
            }
            catch { return ""; }
        }

        void RefreshWifiBtCardsAsync()
        {
            if (wlanBusy) return;
            wlanBusy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool wOn = GetRadioOn(RadioKind.WiFi, true);
                bool bOn = GetRadioOn(RadioKind.Bluetooth, true);
                string wifi = wOn ? "Aktif · Pilih jaringan" : "Nonaktif";
                string bt = bOn ? "Aktif · Pilih perangkat" : "Nonaktif";
                if (wOn)
                {
                    string parsed = Core.ParseWlanStatus(RunNetsh("wlan show interfaces", 1500));
                    if (parsed.Length > 0) wifi = parsed;
                    else
                    {
                        try
                        {
                            bool anyUp = NetworkInterface.GetAllNetworkInterfaces().Any(ni => ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback && ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel);
                            if (anyUp) wifi = "Ethernet · Aktif";
                        }
                        catch { }
                    }
                }
                else
                {
                    try
                    {
                        bool anyUp = NetworkInterface.GetAllNetworkInterfaces().Any(ni => ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback && ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel);
                        if (anyUp) wifi = "Ethernet · Aktif";
                    }
                    catch { }
                }
                if (bOn)
                {
                    try
                    {
                        var curBt = ScanConnectedBluetooth();
                        foreach (var kv in curBt)
                        {
                            bt = kv.Value >= 0 ? (kv.Key + " · " + kv.Value + "%") : (kv.Key + " · Aktif");
                            break;
                        }
                    }
                    catch { }
                }
                wlanBusy = false;
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() =>
                    {
                        ctrlWifiSub = wifi;
                        ctrlBtSub = bt;
                        if (pnlWifiCard != null) pnlWifiCard.Invalidate();
                        if (pnlBtCard != null) pnlBtCard.Invalidate();
                    }));
            });
        }

        void OpenUri(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
        }

        void SleepNow()
        {
            DialogResult r;
            modal++;
            try { r = MessageBox.Show(this, "Tidurkan (Sleep) laptop sekarang?", "Sleep Laptop", MessageBoxButtons.YesNo, MessageBoxIcon.Question); }
            finally { modal--; }
            if (r == DialogResult.Yes) { Collapse(); SetSuspendState(false, false, false); }
        }

        static void SendMediaKey(byte vk)
        {
            try
            {
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                keybd_event(vk, 0, 2, UIntPtr.Zero); // KEYEVENTF_KEYUP
            }
            catch { }
        }

        void ClearMixerComObjects()
        {
            foreach (var app in activeAudioApps)
                foreach (var v in app.Vols)
                    if (v != null && Marshal.IsComObject(v)) { try { Marshal.ReleaseComObject(v); } catch { } }
            activeAudioApps.Clear();
        }

        internal static List<string> ProbeAudioSessionNames()
        {
            var names = new List<string>();
            var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
            IMMDevice dev;
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return names;
            try
            {
                Guid iid = typeof(IAudioSessionManager2).GUID;
                object obj;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return names;
                var mgr = (IAudioSessionManager2)obj;
                try
                {
                    IAudioSessionEnumerator se;
                    if (mgr.GetSessionEnumerator(out se) != 0 || se == null) return names;
                    try
                    {
                        int cnt;
                        se.GetCount(out cnt);
                        for (int i = 0; i < cnt; i++)
                        {
                            IAudioSessionControl sc;
                            if (se.GetSession(i, out sc) != 0 || sc == null) continue;
                            try
                            {
                                var sc2 = sc as IAudioSessionControl2;
                                int pid = 0;
                                if (sc2 != null) sc2.GetProcessId(out pid);
                                names.Add(pid.ToString(CultureInfo.InvariantCulture));
                            }
                            finally { if (Marshal.IsComObject(sc)) Marshal.ReleaseComObject(sc); }
                        }
                    }
                    finally { if (Marshal.IsComObject(se)) Marshal.ReleaseComObject(se); }
                }
                finally { if (Marshal.IsComObject(mgr)) Marshal.ReleaseComObject(mgr); }
            }
            finally { if (Marshal.IsComObject(dev)) Marshal.ReleaseComObject(dev); }
            return names;
        }

        void ShowCtrlSubView(string mode)
        {
            pnlControlView.Visible = mode == "";
            pnlMixerView.Visible = mode == "mixer";
            pnlWifiView.Visible = mode == "wifi";
            pnlBtView.Visible = mode == "bt";
            if (mode == "mixer") PopulateMixerApps(false);
            else ClearMixerComObjects();
            if (mode == "wifi" && shotArgs == null) RefreshWifiViewAsync();
            if (mode == "bt" && shotArgs == null) RefreshBtViewAsync();
        }

        void RenderRadioOffState(Panel list, bool isWifi)
        {
            var badge = new Panel { Bounds = new Rectangle(170, 26, 40, 40), BackColor = pal.Btn };
            badge.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bp = new Pen(pal.BorderDark)) e.Graphics.DrawRectangle(bp, 0, 0, 39, 39);
                int cx = 20, cy = 20;
                using (var ip = new Pen(pal.Muted, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    if (isWifi)
                    {
                        e.Graphics.DrawArc(ip, cx - 9, cy - 6, 18, 18, -135, 90);
                        e.Graphics.DrawArc(ip, cx - 5, cy - 2, 10, 10, -135, 90);
                        using (var db = new SolidBrush(pal.Muted)) e.Graphics.FillEllipse(db, cx - 2f, cy + 4f, 4f, 4f);
                    }
                    else
                    {
                        e.Graphics.DrawLines(ip, new[] { new Point(cx - 4, cy - 4), new Point(cx + 4, cy + 4), new Point(cx, cy + 8), new Point(cx, cy - 8), new Point(cx + 4, cy - 4), new Point(cx - 4, cy + 4) });
                    }
                }
            };
            list.Controls.Add(badge);

            var lTitle = Lbl(list, isWifi ? "Wi-Fi Nonaktif" : "Bluetooth Nonaktif", 20, 76, 340, 22, fTitle, "text");
            lTitle.TextAlign = ContentAlignment.MiddleCenter;
            Style(lTitle);

            var lSub = Lbl(list, isWifi ? "Nyalakan Wi-Fi untuk melihat jaringan sekitar." : "Nyalakan Bluetooth untuk menyambungkan perangkat.", 20, 100, 340, 18, fSmall, "muted");
            lSub.TextAlign = ContentAlignment.MiddleCenter;
            Style(lSub);

            var cta = Btn(list, isWifi ? "Nyalakan Wi-Fi" : "Nyalakan Bluetooth", 112, 130, 156, 32, "accent");
            Style(cta);
            cta.Click += (s, e) => OnToggleRadio(isWifi, true);
        }

        void OnToggleRadio(bool isWifi, bool targetOn)
        {
            var tgl = isWifi ? tglWifi : tglBt;
            var lbl = isWifi ? lblWifiStatus : lblBtStatus;
            tgl.Checked = targetOn;
            tgl.Busy = true;
            tgl.Invalidate();
            lbl.Text = targetOn ? "Menyalakan..." : "Mematikan...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = SetRadioOn(isWifi ? RadioKind.WiFi : RadioKind.Bluetooth, targetOn);
                Thread.Sleep(550);
                bool actual = GetRadioOn(isWifi ? RadioKind.WiFi : RadioKind.Bluetooth, ok ? targetOn : !targetOn);
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() =>
                    {
                        tgl.Busy = false;
                        tgl.Checked = actual;
                        tgl.Invalidate();
                        if (!ok && actual != targetOn)
                            OpenUri(isWifi ? "ms-settings:network-wifi" : "ms-settings:bluetooth");
                        if (isWifi) RefreshWifiViewAsync();
                        else RefreshBtViewAsync();
                        RefreshWifiBtCardsAsync();
                    }));
            });
        }

        void RefreshWifiViewAsync()
        {
            if (wifiScanBusy) return;
            wifiScanBusy = true;
            lblWifiStatus.Text = "Memindai...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = GetRadioOn(RadioKind.WiFi, true);
                List<WifiNetItem> items = new List<WifiNetItem>();
                if (on)
                {
                    string connSsid; int connSig;
                    Core.ParseWlanInterface(RunNetsh("wlan show interfaces", 1500), out connSsid, out connSig);
                    var saved = Core.ParseWlanProfiles(RunNetsh("wlan show profiles", 1500));
                    items = Core.ParseWlanNetworks(RunNetsh("wlan show networks mode=bssid", 2200), connSsid, connSig, saved);
                }
                wifiScanBusy = false;
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() => PopulateWifiUI(on, items)));
            });
        }

        void PopulateWifiUI(bool radioOn, List<WifiNetItem> items)
        {
            tglWifi.Checked = radioOn;
            tglWifi.Invalidate();
            pnlWifiList.SuspendLayout();
            pnlWifiList.Controls.Clear();
            if (!radioOn)
            {
                lblWifiStatus.Text = "Nonaktif";
                RenderRadioOffState(pnlWifiList, true);
            }
            else if (items == null || items.Count == 0)
            {
                lblWifiStatus.Text = "0 jaringan";
                var empty = Lbl(pnlWifiList, "Tidak ada jaringan ditemukan.", 20, 88, 340, 24, fUiReg, "muted");
                empty.TextAlign = ContentAlignment.MiddleCenter;
                Style(empty);
            }
            else
            {
                lblWifiStatus.Text = items.Count + " jaringan";
                int rw = items.Count > 4 ? 348 : 366;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    string st = it.Connected ? ("Terhubung · " + it.Signal + "%")
                        : (it.Saved ? ("Tersimpan · " + it.Signal + "%")
                        : ((it.Secured ? "Terkunci · " : "Terbuka · ") + it.Signal + "%"));
                    var row = new NetBtRow(this)
                    {
                        Bounds = new Rectangle(6, 6 + i * 42, rw, 38),
                        IsWifi = true,
                        Title = it.Ssid,
                        Status = st,
                        Connected = it.Connected,
                        Saved = it.Saved,
                        Signal = it.Signal
                    };
                    row.Clicked = () => OnWifiRowClick(it);
                    pnlWifiList.Controls.Add(row);
                }
            }
            pnlWifiList.ResumeLayout();
        }

        void OnWifiRowClick(WifiNetItem item)
        {
            if (item.Connected)
            {
                lblWifiStatus.Text = "Memutus...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    RunNetsh("wlan disconnect", 1800);
                    Thread.Sleep(600);
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)(() => { RefreshWifiViewAsync(); RefreshWifiBtCardsAsync(); }));
                });
            }
            else if (item.Saved)
            {
                string safe = (item.Ssid ?? "").Replace("\"", "");
                if (safe.Length == 0) return;
                lblWifiStatus.Text = "Menyambungkan...";
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    RunNetsh("wlan connect name=\"" + safe + "\"", 2500);
                    Thread.Sleep(1300);
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)(() => { RefreshWifiViewAsync(); RefreshWifiBtCardsAsync(); }));
                });
            }
            else
            {
                if (!pinned) Collapse();
                OpenUri("ms-availablenetworks:");
            }
        }

        void RefreshBtViewAsync()
        {
            if (btScanBusy) return;
            btScanBusy = true;
            lblBtStatus.Text = "Memeriksa...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = GetRadioOn(RadioKind.Bluetooth, true);
                List<BtDevItem> items = on ? ScanAllBluetooth() : new List<BtDevItem>();
                btScanBusy = false;
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() => PopulateBtUI(on, items)));
            });
        }

        void PopulateBtUI(bool radioOn, List<BtDevItem> items)
        {
            tglBt.Checked = radioOn;
            tglBt.Invalidate();
            pnlBtList.SuspendLayout();
            pnlBtList.Controls.Clear();
            if (!radioOn)
            {
                lblBtStatus.Text = "Nonaktif";
                RenderRadioOffState(pnlBtList, false);
            }
            else if (items == null || items.Count == 0)
            {
                lblBtStatus.Text = "0 perangkat";
                var empty = Lbl(pnlBtList, "Belum ada perangkat Bluetooth tersimpan.", 20, 88, 340, 24, fUiReg, "muted");
                empty.TextAlign = ContentAlignment.MiddleCenter;
                Style(empty);
            }
            else
            {
                int connCnt = items.Count(x => x.Connected);
                lblBtStatus.Text = connCnt > 0 ? (connCnt + " aktif · " + items.Count + " tersimpan") : (items.Count + " tersimpan");
                int rw = items.Count > 4 ? 348 : 366;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    string st = it.Connected ? (it.Battery >= 0 ? ("Terhubung · " + it.Battery + "%") : "Terhubung") : "Tersimpan";
                    var row = new NetBtRow(this)
                    {
                        Bounds = new Rectangle(6, 6 + i * 42, rw, 38),
                        IsWifi = false,
                        Title = it.Name,
                        Status = st,
                        Connected = it.Connected
                    };
                    row.Clicked = () => OnBtRowClick(it);
                    pnlBtList.Controls.Add(row);
                }
            }
            pnlBtList.ResumeLayout();
        }

        void OnBtRowClick(BtDevItem item)
        {
            bool wantConnect = !item.Connected;
            lblBtStatus.Text = wantConnect ? "Menyambungkan..." : "Memutus...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = ToggleBtAudioServices(item.Mac, wantConnect);
                if (ok) Thread.Sleep(900);
                var after = ScanConnectedBluetooth();
                bool nowConn = after.ContainsKey(item.Name);
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((Action)(() =>
                    {
                        if (!ok || nowConn != wantConnect)
                        {
                            if (!pinned) Collapse();
                            OpenUri("ms-settings:bluetooth");
                        }
                        RefreshBtViewAsync();
                        RefreshWifiBtCardsAsync();
                    }));
            });
        }

        void PopulateMixerApps(bool sampleMode)
        {
            ClearMixerComObjects();
            pnlMixerList.SuspendLayout();
            pnlMixerList.Controls.Clear();

            if (sampleMode)
            {
                activeAudioApps.Add(new AppAudioEntry { Name = "Spotify", ExePath = "app.exe", Pct = 85 });
                activeAudioApps.Add(new AppAudioEntry { Name = "Google Chrome", ExePath = "chrome.exe", Pct = 60 });
                activeAudioApps.Add(new AppAudioEntry { Name = "Discord", ExePath = "discord.exe", Pct = 100 });
                activeAudioApps.Add(new AppAudioEntry { Name = "System Sounds", ExePath = "", Pct = 40 });
            }
            else
            {
                try
                {
                    var byKey = new Dictionary<string, AppAudioEntry>(StringComparer.OrdinalIgnoreCase);
                    var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                    IMMDevice dev;
                    if (enumerator.GetDefaultAudioEndpoint(0, 1, out dev) == 0 && dev != null)
                    {
                        Guid iid = typeof(IAudioSessionManager2).GUID;
                        object obj;
                        if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) == 0 && obj != null)
                        {
                            var mgr = (IAudioSessionManager2)obj;
                            IAudioSessionEnumerator se;
                            if (mgr.GetSessionEnumerator(out se) == 0 && se != null)
                            {
                                int cnt;
                                se.GetCount(out cnt);
                                for (int i = 0; i < cnt; i++)
                                {
                                    IAudioSessionControl sc;
                                    if (se.GetSession(i, out sc) != 0 || sc == null) continue;
                                    var sc2 = sc as IAudioSessionControl2;
                                    var sv = sc as ISimpleAudioVolume;
                                    if (sc2 == null || sv == null) { if (Marshal.IsComObject(sc)) Marshal.ReleaseComObject(sc); continue; }
                                    int st;
                                    sc2.GetState(out st);
                                    if (st == 2) { Marshal.ReleaseComObject(sc); continue; } // AudioSessionStateExpired

                                    bool isSys = sc2.IsSystemSoundsSession() == 0;
                                    int pid;
                                    sc2.GetProcessId(out pid);
                                    string key = isSys ? "<sys>" : "";
                                    string disp = isSys ? "System Sounds" : "";
                                    string exe = "";
                                    if (!isSys && pid > 0)
                                    {
                                        try
                                        {
                                            using (var pr = Process.GetProcessById(pid))
                                            {
                                                key = pr.ProcessName;
                                                disp = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(pr.ProcessName);
                                                try { exe = pr.MainModule.FileName; } catch { }
                                            }
                                        }
                                        catch { Marshal.ReleaseComObject(sc); continue; }
                                    }
                                    if (key.Length == 0) { Marshal.ReleaseComObject(sc); continue; }

                                    float v = 1f; bool m = false;
                                    sv.GetMasterVolume(out v);
                                    sv.GetMute(out m);

                                    AppAudioEntry ent;
                                    if (!byKey.TryGetValue(key, out ent))
                                    {
                                        ent = new AppAudioEntry { Name = disp, ExePath = exe, Pct = (int)Math.Round(v * 100f), Muted = m };
                                        byKey[key] = ent;
                                        activeAudioApps.Add(ent);
                                    }
                                    ent.Vols.Add(sv);
                                }
                                Marshal.ReleaseComObject(se);
                            }
                            Marshal.ReleaseComObject(mgr);
                        }
                        Marshal.ReleaseComObject(dev);
                    }
                }
                catch { }
            }

            if (activeAudioApps.Count == 0)
            {
                var empty = Lbl(pnlMixerList, "Belum ada aplikasi yang memutar suara.", 12, 16, 350, 28, fUiReg, "muted");
                Style(empty);
            }
            else
            {
                for (int i = 0; i < activeAudioApps.Count; i++)
                {
                    var app = activeAudioApps[i];
                    Bitmap ico = !string.IsNullOrEmpty(app.ExePath) ? GetFileIcon(app.ExePath) : GetFileIcon("sound.wav");
                    var row = new FlatSlider(this)
                    {
                        Bounds = new Rectangle(8, 8 + i * 44, 344, 38),
                        Kind = "app",
                        Title = app.Name,
                        AppIcon = ico,
                        Value = app.Pct,
                        Muted = app.Muted
                    };
                    row.ValueChanged = val =>
                    {
                        app.Pct = val;
                        app.Muted = false;
                        row.Muted = false;
                        Guid g = Guid.Empty;
                        foreach (var sv in app.Vols)
                        {
                            try { sv.SetMasterVolume(val / 100f, ref g); sv.SetMute(false, ref g); } catch { }
                        }
                    };
                    row.IconClicked = () =>
                    {
                        app.Muted = !app.Muted;
                        row.Muted = app.Muted;
                        Guid g = Guid.Empty;
                        foreach (var sv in app.Vols)
                        {
                            try { sv.SetMute(app.Muted, ref g); } catch { }
                        }
                    };
                    pnlMixerList.Controls.Add(row);
                }
            }
            pnlMixerList.ResumeLayout();
        }

        internal static string CleanBtDeviceName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string n = raw.Trim();
            string[] suffixes = { " Hands-Free AG", " Hands-Free HF", " Avrcp Transport", " A2DP SNK", " Stereo" };
            foreach (var sf in suffixes)
                if (n.EndsWith(sf, StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - sf.Length).Trim();
            string[] ignore =
            {
                "Generic ", "Service Discovery", "Device Information", "Device Identification",
                "Bluetooth LE Generic", "Bluetooth Low Energy", "Bluetooth HID", "Standard Serial over Bluetooth",
                "Personal Area Network", "Phonebook Access", "MAP ", "AAP ", "Wireless iAP", "GATT",
                "Intel(", "Realtek", "MediaTek", "Qualcomm", "Microsoft Bluetooth"
            };
            foreach (var ig in ignore)
                if (n.StartsWith(ig, StringComparison.OrdinalIgnoreCase)) return "";
            if (n.EndsWith("_ble", StringComparison.OrdinalIgnoreCase)) return "";
            return n;
        }

        static T WaitWinRt<T>(Windows.Foundation.IAsyncOperation<T> op, int maxMs)
        {
            int loops = Math.Max(1, maxMs / 40);
            for (int i = 0; i < loops && op.Status == Windows.Foundation.AsyncStatus.Started; i++) Thread.Sleep(40);
            return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
        }

        static bool GetRadioOn(RadioKind kind, bool fallback)
        {
            try
            {
                var list = WaitWinRt(Radio.GetRadiosAsync(), 2000);
                if (list != null)
                    foreach (var r in list)
                        if (r.Kind == kind) return r.State == RadioState.On;
            }
            catch { }
            return fallback;
        }

        static bool SetRadioOn(RadioKind kind, bool turnOn)
        {
            try
            {
                WaitWinRt(Radio.RequestAccessAsync(), 2000);
                var list = WaitWinRt(Radio.GetRadiosAsync(), 2000);
                if (list != null)
                {
                    bool ok = false;
                    foreach (var r in list)
                    {
                        if (r.Kind == kind)
                        {
                            var st = WaitWinRt(r.SetStateAsync(turnOn ? RadioState.On : RadioState.Off), 3500);
                            if (st == RadioAccessStatus.Allowed) ok = true;
                        }
                    }
                    if (ok) return true;
                }
            }
            catch { }
            return false;
        }

        static List<BtDevItem> ScanAllBluetooth()
        {
            var connected = ScanConnectedBluetooth();
            var byName = new Dictionary<string, BtDevItem>(StringComparer.OrdinalIgnoreCase);
            byte[] buf = new byte[512];
            var sb = new StringBuilder(260);
            foreach (string en in new[] { "BTHENUM", "BTHLE" })
            {
                IntPtr h = SetupDiGetClassDevs(IntPtr.Zero, en, IntPtr.Zero, 0x04); // DIGCF_ALLCLASSES (all paired)
                if (h == IntPtr.Zero || h == new IntPtr(-1)) continue;
                try
                {
                    var di = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    for (uint i = 0; SetupDiEnumDeviceInfo(h, i, ref di); i++)
                    {
                        int reqId;
                        sb.Length = 0;
                        if (!SetupDiGetDeviceInstanceId(h, ref di, sb, sb.Capacity, out reqId)) continue;
                        string instId = sb.ToString();
                        int devIdx = instId.IndexOf("DEV_", StringComparison.OrdinalIgnoreCase);
                        if (devIdx < 0) continue;
                        ulong mac = 0;
                        if (devIdx + 16 <= instId.Length)
                            ulong.TryParse(instId.Substring(devIdx + 4, 12), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mac);

                        uint regType, req;
                        string rawName = "";
                        if (SetupDiGetDeviceRegistryProperty(h, ref di, 0x0C, out regType, buf, (uint)buf.Length, out req) && req > 2)
                            rawName = Encoding.Unicode.GetString(buf, 0, (int)req - 2).TrimEnd('\0');
                        else if (SetupDiGetDeviceRegistryProperty(h, ref di, 0x00, out regType, buf, (uint)buf.Length, out req) && req > 2)
                            rawName = Encoding.Unicode.GetString(buf, 0, (int)req - 2).TrimEnd('\0');

                        string name = CleanBtDeviceName(rawName);
                        if (name.Length == 0) continue;

                        BtDevItem item;
                        if (!byName.TryGetValue(name, out item))
                        {
                            int bat;
                            bool isConn = connected.TryGetValue(name, out bat);
                            item = new BtDevItem { Name = name, Mac = en == "BTHENUM" ? mac : 0UL, Connected = isConn, Battery = isConn ? bat : -1 };
                            byName[name] = item;
                        }
                        else if (item.Mac == 0 && en == "BTHENUM" && mac != 0)
                        {
                            item.Mac = mac;
                        }
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(h); }
            }
            foreach (var kv in connected)
            {
                if (!byName.ContainsKey(kv.Key))
                    byName[kv.Key] = new BtDevItem { Name = kv.Key, Connected = true, Battery = kv.Value };
            }
            return byName.Values
                .OrderByDescending(x => x.Connected)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // shortcut: bthprops BluetoothSetServiceState handles classic audio (A2DP/HFP); BLE-only peripherals fall back to ms-settings:bluetooth.
        static bool ToggleBtAudioServices(ulong mac, bool enable)
        {
            if (mac == 0) return false;
            var bdi = new BLUETOOTH_DEVICE_INFO { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO)), Address = mac };
            Guid[] svcs =
            {
                new Guid("0000110B-0000-1000-8000-00805F9B34FB"), // AudioSink (A2DP)
                new Guid("0000111E-0000-1000-8000-00805F9B34FB")  // HandsFree (HFP)
            };
            bool anyOk = false;
            for (int i = 0; i < svcs.Length; i++)
            {
                Guid g = svcs[i];
                try
                {
                    if (BluetoothSetServiceState(IntPtr.Zero, ref bdi, ref g, enable ? 1u : 0u) == 0)
                        anyOk = true;
                }
                catch { }
            }
            return anyOk;
        }

        static Dictionary<string, int> ScanConnectedBluetooth()
        {
            var res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var batKey = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
            var connKey = new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };
            byte[] buf = new byte[512];
            foreach (string en in new[] { "BTHENUM", "BTHLE" })
            {
                IntPtr h = SetupDiGetClassDevs(IntPtr.Zero, en, IntPtr.Zero, 0x06); // DIGCF_PRESENT | DIGCF_ALLCLASSES
                if (h == IntPtr.Zero || h == new IntPtr(-1)) continue;
                try
                {
                    var di = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    for (uint i = 0; SetupDiEnumDeviceInfo(h, i, ref di); i++)
                    {
                        uint pt, req;
                        if (SetupDiGetDevicePropertyW(h, ref di, ref connKey, out pt, buf, 4, out req, 0) && req >= 1 && buf[0] == 0)
                            continue;

                        uint regType;
                        string rawName = "";
                        if (SetupDiGetDeviceRegistryProperty(h, ref di, 0x0C, out regType, buf, (uint)buf.Length, out req) && req > 2)
                            rawName = Encoding.Unicode.GetString(buf, 0, (int)req - 2).TrimEnd('\0');
                        else if (SetupDiGetDeviceRegistryProperty(h, ref di, 0x00, out regType, buf, (uint)buf.Length, out req) && req > 2)
                            rawName = Encoding.Unicode.GetString(buf, 0, (int)req - 2).TrimEnd('\0');

                        string name = CleanBtDeviceName(rawName);
                        if (name.Length == 0) continue;

                        int bat = -1;
                        if (SetupDiGetDevicePropertyW(h, ref di, ref batKey, out pt, buf, 4, out req, 0) && req >= 1 && buf[0] <= 100)
                            bat = buf[0];

                        int prev;
                        if (!res.TryGetValue(name, out prev) || (bat >= 0 && prev < 0))
                            res[name] = bat;
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(h); }
            }
            return res;
        }

        void OnBtTimerTick(object sender, EventArgs e)
        {
            btTimer.Stop();
            try
            {
                var cur = ScanConnectedBluetooth();
                string newlyConnected = null;
                int newlyBat = -1;
                foreach (var kv in cur)
                {
                    if (!btConnected.Contains(kv.Key))
                    {
                        newlyConnected = kv.Key;
                        newlyBat = kv.Value;
                        break;
                    }
                }
                if (newlyConnected == null && btPendingFollowup != null && cur.ContainsKey(btPendingFollowup) && cur[btPendingFollowup] >= 0)
                {
                    newlyConnected = btPendingFollowup;
                    newlyBat = cur[btPendingFollowup];
                    btPendingFollowup = null;
                }
                btConnected.Clear();
                foreach (var kv in cur) btConnected.Add(kv.Key);

                if (newlyConnected != null)
                {
                    InitAudioWatcher(); // rebind default audio endpoint if headset took over
                    string label = newlyBat >= 0 ? (newlyConnected + " · " + newlyBat + "%") : (newlyConnected + " · Terhubung");
                    TriggerHud("bt", label, newlyBat, 3500);
                    if (newlyBat < 0 && btPendingFollowup == null)
                    {
                        btPendingFollowup = newlyConnected;
                        btTimer.Interval = 1600;
                        btTimer.Start();
                    }
                    else btTimer.Interval = 1100;
                }
                else
                {
                    btPendingFollowup = null;
                    btTimer.Interval = 1100;
                }
            }
            catch { }
        }

        void CleanupWatchers()
        {
            ClearMixerComObjects();
            if (clipListenerAdded && IsHandleCreated) { try { RemoveClipboardFormatListener(Handle); } catch { } clipListenerAdded = false; }
            if (audioVol != null && audioCb != null) { try { audioVol.UnregisterControlChangeNotify(audioCb); } catch { } audioVol = null; }
            if (briWatcher != null) { try { briWatcher.Stop(); briWatcher.Dispose(); } catch { } briWatcher = null; }
            if (ssWatcher != null) { ssWatcher.Dispose(); ssWatcher = null; }
        }

        // ---------- save / tray / exit ----------
        void SaveNow()
        {
            if (noSave) return;
            try { Core.Save(state, statePath); }
            catch (Exception ex)
            {
                if (tray != null) tray.ShowBalloonTip(3000, "Pegboard Notch", "Gagal menyimpan: " + ex.Message, ToolTipIcon.Warning);
            }
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(16, 16))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var bg = new SolidBrush(ColorTranslator.FromHtml("#22242A"))) g.FillRectangle(bg, 1, 1, 14, 14);
                    using (var p = new Pen(ColorTranslator.FromHtml("#EA580C"), 2))
                    {
                        g.DrawArc(p, 4, 4, 8, 8, -60, 300);
                        g.DrawLine(p, 8, 3, 8, 8);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        void BuildTray()
        {
            tray = new NotifyIcon { Icon = MakeIcon(), Text = "Pegboard Notch", Visible = true };
            var menu = new ContextMenu();
            menu.MenuItems.Add("Tampilkan / Sembunyikan", (s, e) => ToggleVisible());
            menu.MenuItems.Add("Keluar (0 MB)", (s, e) => ExitApp());
            tray.ContextMenu = menu;
            tray.DoubleClick += (s, e) => ToggleVisible();
        }

        void ToggleVisible()
        {
            if (Visible) { userHidden = true; Hide(); }
            else { userHidden = false; hiddenByFull = false; Show(); }
        }

        void ExitApp()
        {
            saveDebounce.Stop();
            SaveNow();
            foreach (var b in iconCache.Values) if (b != null) b.Dispose();
            iconCache.Clear();
            CleanupWatchers();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            saveDebounce.Stop();
            SaveNow();
            foreach (var b in iconCache.Values) if (b != null) b.Dispose();
            iconCache.Clear();
            CleanupWatchers();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (shotArgs == null) return;
            BeginInvoke((Action)(() =>
            {
                string view = shotArgs[1];
                if (view == "matikan-aktif") { shutdownAt = DateTime.Now.AddMinutes(29).AddSeconds(41); view = "matikan"; }
                if (view == "catatan-kosong") { txtNote.Text = ""; view = "catatan"; }
                if (view == "compact-idle") { state.Tasks.Clear(); state.Files.Clear(); state.ShowNetSpeed = false; shutdownAt = DateTime.MinValue; view = "compact"; }
                if (view == "compact-timer") { state.ShowNetSpeed = false; shutdownAt = DateTime.Now.AddMinutes(44).AddSeconds(59); view = "compact"; }
                if (view == "compact-timer-only") { state.Tasks.Clear(); state.Files.Clear(); state.ShowNetSpeed = false; shutdownAt = DateTime.Now.AddMinutes(44).AddSeconds(59); view = "compact"; }
                if (view == "compact-net") { netDown = 1480000; netUp = 94208; state.ShowNetSpeed = true; view = "compact"; }
                if (view == "compact-island") { state.FloatingIsland = true; netDown = 840000; netUp = 32768; view = "compact"; }
                string ctrlSub = "";
                if (view == "mixer" || view == "wifi" || view == "wifi-off" || view == "bt" || view == "bt-off")
                {
                    ctrlSub = view;
                    view = "kontrol";
                }
                int idx = Array.IndexOf(new[] { "kontrol", "matikan", "tugas", "catatan", "file", "clip", "ss" }, view);
                if (idx >= 0) Expand(idx);
                else if (view == "line") SetSlimLine();
                else if (view == "hud-vol") TriggerHud("vol", "Volume 68%", 68, 5000);
                else if (view == "hud-bri") TriggerHud("bri", "Layar 40%", 40, 5000);
                else if (view == "hud-bt") TriggerHud("bt", "AirPods Hafiz · 85%", 85, 5000);
                else Collapse();
                if (idx == CtrlTab)
                {
                    ctrlWifiSub = "Studio 5G · 88%";
                    ctrlBtSub = "AirPods Hafiz · 85%";
                    sldBri.Value = 82;
                    sldVol.Value = 74;
                    pnlWifiCard.Invalidate();
                    pnlBtCard.Invalidate();
                    if (ctrlSub == "mixer") { ShowCtrlSubView("mixer"); PopulateMixerApps(true); }
                    else if (ctrlSub == "wifi")
                    {
                        ShowCtrlSubView("wifi");
                        PopulateWifiUI(true, new List<WifiNetItem>
                        {
                            new WifiNetItem { Ssid = "Studio 5G", Signal = 88, Secured = true, Saved = true, Connected = true },
                            new WifiNetItem { Ssid = "KopiKenangan_Free", Signal = 74, Secured = false, Saved = true },
                            new WifiNetItem { Ssid = "Rumah Lt 2", Signal = 61, Secured = true },
                            new WifiNetItem { Ssid = "Tetangga_5G", Signal = 38, Secured = true }
                        });
                    }
                    else if (ctrlSub == "wifi-off") { ShowCtrlSubView("wifi"); PopulateWifiUI(false, null); }
                    else if (ctrlSub == "bt")
                    {
                        ShowCtrlSubView("bt");
                        PopulateBtUI(true, new List<BtDevItem>
                        {
                            new BtDevItem { Name = "AirPods Hafiz", Connected = true, Battery = 85 },
                            new BtDevItem { Name = "Moondrop Space Travel" },
                            new BtDevItem { Name = "SOUNDPEATS Clear" },
                            new BtDevItem { Name = "Wireless Controller" }
                        });
                    }
                    else if (ctrlSub == "bt-off") { ShowCtrlSubView("bt"); PopulateBtUI(false, null); }
                }
                if (idx == OffTab) OffStatus(shutdownAt > DateTime.Now ? "Timer jalan! Laptop mati jam " + shutdownAt.ToString("HH:mm") + " (30 menit lagi)." : lblOffStatus.Text, false);
                if (idx == SsTab)
                {
                    var bmpSample = new Bitmap(280, 140);
                    using (var sg = Graphics.FromImage(bmpSample))
                    {
                        sg.Clear(pal.Inset);
                        using (var sb = new SolidBrush(pal.Accent)) sg.FillRectangle(sb, 16, 18, 80, 20);
                        TextRenderer.DrawText(sg, "Screenshot Preview", fTitle, new Point(16, 52), pal.Text);
                    }
                    picSsPreview.Image = bmpSample;
                    ssLoading = true;
                    try { txtSsName.Text = "Screenshot 2026-12-03 181500"; }
                    finally { ssLoading = false; }
                    ssCurrent = "sample.png";
                    ssRemSec = 14;
                    state.SsPresets.Add(@"C:\Users\hafiz\Pictures\Work");
                    state.SsPresets.Add(@"C:\Users\hafiz\Pictures\Kuliah");
                    RefreshSsPresets();
                    lblSsStatus.Text = SsDestHint();
                    UpdateSsButtons();
                }
                Application.DoEvents();
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(shotArgs[2], System.Drawing.Imaging.ImageFormat.Png);
                }
                Close();
            }));
        }
    }

    static class Program
    {
        static bool Throws(Action a)
        {
            try { a(); return false; } catch { return true; }
        }

        static int SelfTest()
        {
            int fails = 0;
            Action<bool, string> check = (ok, name) => { if (!ok) { fails++; Console.WriteLine("FAIL: " + name); } };

            check(Core.ParseMinutesToSeconds("15") == 900, "15 menit");
            check(Core.ParseMinutesToSeconds("120") == 7200, "2 jam");
            check(Core.ParseMinutesToSeconds(" 1 ") == 60, "trim");
            check(Throws(() => Core.ParseMinutesToSeconds("0")), "nol ditolak");
            check(Throws(() => Core.ParseMinutesToSeconds("-5")), "negatif ditolak");
            check(Throws(() => Core.ParseMinutesToSeconds("abc")), "huruf ditolak");

            var now = new DateTime(2026, 11, 29, 12, 30, 0);
            DateTime t;
            int s1 = Core.TargetDelaySeconds("14:00", now, out t);
            check(s1 == 5400 && t == new DateTime(2026, 11, 29, 14, 0, 0), "jam hari ini");
            int s2 = Core.TargetDelaySeconds("01.15", now, out t);
            check(s2 == 45900 && t == new DateTime(2026, 11, 30, 1, 15, 0), "lewat tengah malam + titik");
            check(Throws(() => { DateTime x; Core.TargetDelaySeconds("25:99", now, out x); }), "jam salah ditolak");
            check(Core.FormatHms(TimeSpan.FromSeconds(3725)) == "01:02:05", "format HMS");

            string tmp = Path.Combine(Path.GetTempPath(), "pn_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var st = new NotchState { Theme = "retro", Pet = "bot", Notes = "halo\r\n\"kutip\" & <tag>", AutoHideLine = false, Pinned = true };
                st.Tasks.Add(new TaskItem { Text = "A", Done = true });
                st.Tasks.Add(new TaskItem { Text = "B" });
                st.Files.Add(@"C:\x\a.txt");
                Core.Save(st, tmp);
                Core.Save(st, tmp); // second save exercises the replace path
                var ld = Core.Load(tmp);
                check(ld.Theme == "retro" && ld.Pet == "bot" && ld.AutoHideLine == false && ld.Pinned && ld.Notes == st.Notes && ld.Tasks.Count == 2 && ld.Tasks[0].Done && ld.Files[0] == @"C:\x\a.txt", "simpan/muat JSON");
                check(Core.ClearDone(ld) == 1 && ld.Tasks.Count == 1 && ld.Tasks[0].Text == "B", "hapus tugas selesai");
                check(Core.AddFile(ld, @"C:\x\b.txt") && !Core.AddFile(ld, @"c:\X\B.TXT") && ld.Files.Count == 2, "file tidak dobel");
                File.WriteAllText(tmp, "{rusak");
                var bad = Core.Load(tmp);
                check(bad.Tasks.Count == 0 && File.Exists(tmp + ".rusak.json"), "file rusak dibackup");
                var junk = new NotchState { Theme = "neon", Pet = "naga", Notes = null, Tasks = null, Files = null };
                Core.Normalize(junk);
                check(junk.Theme == "industrial" && junk.Pet == "calico" && junk.Notes == "" && junk.Tasks != null && junk.Files != null, "normalisasi state");
                foreach (var th in Core.Themes)
                {
                    var ts = new NotchState { Theme = th };
                    Core.Normalize(ts);
                    check(ts.Theme == th && Pal.For(th).Board != Color.Empty, "tema " + th);
                }

                check(Core.IsImageFile("a.PNG") && !Core.IsImageFile("a.txt"), "cek ekstensi gambar");
                check(Core.SanitizeFileName("test:file*?") == "testfile", "sanitasi nama file");
                check(!string.IsNullOrEmpty(Core.DefaultSsWatchDir()), "default folder SS");
                check(NotchForm.IsShellOverlay("MultitaskingViewFrame", IntPtr.Zero) && !NotchForm.IsShellOverlay("Chrome_WidgetWin_1", IntPtr.Zero), "deteksi overlay shell");
                string cTimer, cTask, cFile;
                var cs = new NotchState();
                NotchForm.GetCompactParts(cs, DateTime.MinValue, now, out cTimer, out cTask, out cFile);
                check(cTimer == "" && cTask == "" && cFile == "", "compact idle kosong");
                cs.Tasks.Add(new TaskItem { Text = "Selesai", Done = true });
                NotchForm.GetCompactParts(cs, DateTime.MinValue, now, out cTimer, out cTask, out cFile);
                check(cTimer == "" && cTask == "" && cFile == "", "compact sembunyikan nol");
                cs.Tasks.Add(new TaskItem { Text = "Belajar besok" });
                cs.Files.Add(@"C:\x\a.txt");
                cs.Files.Add(@"C:\x\b.txt");
                NotchForm.GetCompactParts(cs, now.AddMinutes(44).AddSeconds(59), now, out cTimer, out cTask, out cFile);
                check(cTimer == "⏳ 44:59" && cTask == "• Belajar besok" && cFile == " · 2 file", "compact 1 tugas + file");
                cs.Tasks.Add(new TaskItem { Text = "Tugas 2" });
                cs.Tasks.Add(new TaskItem { Text = "Tugas 3" });
                cs.Tasks.Add(new TaskItem { Text = "Tugas 4" });
                NotchForm.GetCompactParts(cs, DateTime.MinValue, now, out cTimer, out cTask, out cFile);
                check(cTimer == "" && cTask == "• Belajar besok" && cFile == " (+3) · 2 file", "compact multi tugas + file");
                var clipSt = new NotchState();
                for (int ci = 1; ci <= 18; ci++) Core.AddClip(clipSt, "teks " + ci);
                Core.AddClip(clipSt, "teks 10");
                check(clipSt.ClipHistory.Count == 15 && clipSt.ClipHistory[0] == "teks 10" && !Core.AddClip(clipSt, "teks 10") && !Core.AddClip(clipSt, "   "), "clipboard history dedup + batas 15");
                check(Core.FormatSpeed(0) == "0K" && Core.FormatSpeed(500) == "1K" && Core.FormatSpeed(49152) == "48K" && Core.FormatSpeed(1572864) == "1.5M", "format kecepatan internet");
                check(NotchForm.CleanBtDeviceName("AirPods Hafiz Hands-Free AG") == "AirPods Hafiz" && NotchForm.CleanBtDeviceName("Generic Attribute Profile") == "", "filter nama bluetooth");
                check(Core.ParseWlanStatus("    State : connected\r\n    SSID : Rasya fadilah\r\n    Signal : 73%") == "Rasya fadilah · 73%" && Core.ParseWlanStatus("State : disconnected") == "", "parse status wifi");
                var profs = Core.ParseWlanProfiles("User profiles\r\n    All User Profile     : Studio 5G\r\n    All User Profile     : Kampus_WiFi\r\n");
                check(profs.Contains("Studio 5G") && profs.Contains("Kampus_WiFi") && profs.Count == 2, "parse profil wifi");
                var nets = Core.ParseWlanNetworks(
                    "SSID 1 : Tetangga\r\n    Authentication : WPA2-Personal\r\n    Signal : 95%\r\nSSID 2 : Kampus_WiFi\r\n    Authentication : Open\r\n    Signal : 50%\r\n    Signal : 68%\r\nSSID 3 : Studio 5G\r\n    Authentication : WPA2-Personal\r\n    Signal : 80%\r\n",
                    "Studio 5G", 82, profs);
                check(nets.Count == 3 && nets[0].Ssid == "Studio 5G" && nets[0].Connected && nets[1].Ssid == "Kampus_WiFi" && nets[1].Saved && !nets[1].Secured && nets[1].Signal == 68 && nets[2].Ssid == "Tetangga" && nets[2].Secured, "parse & urutkan daftar wifi");
                check(!Throws(() => NotchForm.ProbeAudioSessionNames()), "enumerasi sesi audio per-app COM");
                using (var iw = NotchForm.LoadShellIcon("doc.docx", false))
                using (var ip = NotchForm.LoadShellIcon("file.pdf", false))
                using (var id = NotchForm.LoadShellIcon("folder", true))
                    check(iw != null && iw.Width == 16 && ip != null && ip.Width == 16 && id != null && id.Width == 16, "ikon shell file & folder");
                string ssDir = Path.Combine(Path.GetTempPath(), "pn_ss_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(ssDir);
                try
                {
                    File.WriteAllText(Path.Combine(ssDir, "cap.png"), "x");
                    string uniq = Core.UniqueDestPath(ssDir, "cap", ".png");
                    check(Path.GetFileName(uniq) == "cap (1).png", "hindari timpa file SS");
                }
                finally { Directory.Delete(ssDir, true); }
            }
            finally
            {
                foreach (var f in new[] { tmp, tmp + ".rusak.json", tmp + ".tmp" })
                    try { File.Delete(f); } catch { }
            }

            Console.WriteLine(fails == 0 ? "ALL CHECKS PASSED" : fails + " CHECK(S) FAILED");
            return fails == 0 ? 0 : 1;
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest();
            bool screenshot = args.Length > 0 && args[0] == "--screenshot";

            bool created;
            using (var mx = new Mutex(true, "PegboardNotch_SingleInstance", out created))
            {
                if (!created && !screenshot) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new NotchForm(args));
            }
            return 0;
        }
    }
}
