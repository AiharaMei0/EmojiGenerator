using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal struct HotkeyBinding
    {
        internal Keys Key { get; private set; }
        internal Keys Modifiers { get; private set; }

        private HotkeyBinding(Keys key, Keys modifiers) : this()
        {
            Key = key;
            Modifiers = modifiers;
        }

        internal static bool TryCreate(Keys keyData, out HotkeyBinding binding, out string error)
        {
            binding = new HotkeyBinding();
            Keys key = keyData & Keys.KeyCode;
            Keys modifiers = keyData & Keys.Modifiers;
            bool letter = key >= Keys.A && key <= Keys.Z;
            bool number = key >= Keys.D0 && key <= Keys.D9;
            bool function = key >= Keys.F1 && key <= Keys.F11;
            if (!letter && !number && !function)
                error = "主键可选字母 A–Z、主键盘数字 0–9 或 F1–F11。";
            else if (modifiers == Keys.None || (modifiers & ~(Keys.Control | Keys.Alt | Keys.Shift)) != 0)
                error = "请搭配 Ctrl、Alt 或 Shift 使用。";
            else if (modifiers == Keys.Shift && !function)
                error = "这组按键用于输入字符，请再加 Ctrl 或 Alt。";
            else if ((modifiers == Keys.Control && letter && "ACXVZYFS".IndexOf((char)key) >= 0) ||
                ((modifiers == Keys.Control || modifiers == Keys.Alt) && key == Keys.F4) ||
                (modifiers == Keys.Shift && key == Keys.F10))
                error = "这是常用的编辑或系统快捷键，请换一组。";
            else
            {
                binding = new HotkeyBinding(key, modifiers);
                error = "";
                return true;
            }
            return false;
        }

        internal static HotkeyBinding Automatic(Keys key)
        {
            return new HotkeyBinding(key, Keys.Control | Keys.Alt);
        }

        internal uint NativeModifiers
        {
            get
            {
                uint mask = 0;
                if ((Modifiers & Keys.Alt) != 0) mask |= 1;
                if ((Modifiers & Keys.Control) != 0) mask |= 2;
                if ((Modifiers & Keys.Shift) != 0) mask |= 4;
                return mask;
            }
        }

        public override string ToString()
        {
            string name = Key >= Keys.D0 && Key <= Keys.D9
                ? ((int)Key - (int)Keys.D0).ToString(CultureInfo.InvariantCulture) : Key.ToString();
            return ((Modifiers & Keys.Control) != 0 ? "Ctrl+" : "") +
                   ((Modifiers & Keys.Alt) != 0 ? "Alt+" : "") +
                   ((Modifiers & Keys.Shift) != 0 ? "Shift+" : "") + name;
        }
    }

    internal sealed class HotkeyRegistration
    {
        private static readonly HotkeyBinding[] Defaults = { HotkeyBinding.Automatic(Keys.A), HotkeyBinding.Automatic(Keys.G) };
        private readonly string file;
        private IntPtr handle;
        private int activeId;
        private string loadNotice = "";
        internal HotkeyBinding? Active { get; private set; }
        internal HotkeyBinding? Preferred { get; private set; }
        internal string Notice { get; private set; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        internal HotkeyRegistration(string dataDirectory)
        {
            file = Path.Combine(dataDirectory, "shortcut.txt");
            try
            {
                string value = File.ReadAllText(file).Trim();
                if (value != "auto")
                {
                    int parsed;
                    HotkeyBinding binding;
                    string error;
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) &&
                        HotkeyBinding.TryCreate((Keys)parsed, out binding, out error))
                        Preferred = binding;
                    else
                        loadNotice = "已保存的快捷键格式无效，本次使用自动模式。";
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { loadNotice = "无法读取快捷键设置，本次使用自动模式。"; }
            catch (UnauthorizedAccessException) { loadNotice = "无法读取快捷键设置，本次使用自动模式。"; }
            Notice = loadNotice;
        }

        internal void Attach(IntPtr window)
        {
            if (window == IntPtr.Zero) throw new ArgumentException("主窗口句柄无效。", "window");
            if (handle == window) return;
            if (handle != IntPtr.Zero) Detach(handle);
            handle = window;
            Notice = loadNotice;
            HotkeyBinding selected;
            int id;
            string error;
            if (!TryReserve(Preferred, out selected, out id, out error))
            {
                if (!Preferred.HasValue)
                {
                    Notice += error;
                    return;
                }
                Notice += error;
                if (!TryReserve(null, out selected, out id, out error))
                {
                    Notice += error;
                    return;
                }
                Notice += "本次临时使用 " + selected + "。";
            }
            activeId = id;
            Active = selected;
        }

        internal void Detach(IntPtr window)
        {
            if (handle != window) return;
            if (Active.HasValue) UnregisterHotKey(handle, activeId);
            handle = IntPtr.Zero;
            activeId = 0;
            Active = null;
        }

        internal bool IsCurrentMessage(Message message)
        {
            if (!Active.HasValue || message.Msg != 0x0312 || message.HWnd != handle ||
                message.WParam.ToInt64() != activeId) return false;
            long packed = message.LParam.ToInt64();
            return ((packed >> 16) & 0xffff) == (int)Active.Value.Key &&
                (packed & 0xbfff) == Active.Value.NativeModifiers;
        }

        // Reserve a second registration while the old chord is still available.
        private bool TryReserve(HotkeyBinding? preferred, out HotkeyBinding selected, out int id, out string error)
        {
            HotkeyBinding[] choices = preferred.HasValue ? new[] { preferred.Value } : Defaults;
            id = activeId == 1 ? 2 : 1;
            foreach (HotkeyBinding candidate in choices)
            {
                if (Active.HasValue && Active.Value.Equals(candidate))
                {
                    selected = candidate;
                    id = activeId;
                    error = "";
                    return true;
                }
                if (RegisterHotKey(handle, id, candidate.NativeModifiers | 0x4000, (uint)candidate.Key))
                {
                    selected = candidate;
                    error = "";
                    return true;
                }
                int code = Marshal.GetLastWin32Error();
                if (code != 1409)
                {
                    selected = default(HotkeyBinding);
                    error = "Windows 无法注册 " + candidate + "（错误 " + code + "）。";
                    return false;
                }
            }
            selected = default(HotkeyBinding);
            error = preferred.HasValue ? preferred.Value + " 已被占用。" : "自动快捷键 Ctrl+Alt+A 和 Ctrl+Alt+G 均已被占用。";
            return false;
        }

        internal bool TryApply(IntPtr window, HotkeyBinding? preferred, out string error)
        {
            if (!CheckWindow(window, out error)) return false;
            if (preferred.HasValue)
            {
                HotkeyBinding valid;
                if (!HotkeyBinding.TryCreate(preferred.Value.Key | preferred.Value.Modifiers, out valid, out error))
                    return false;
            }
            HotkeyBinding selected;
            int id;
            if (!TryReserve(preferred, out selected, out id, out error)) return false;
            if ((!Nullable.Equals(Preferred, preferred) || loadNotice.Length != 0) && !Save(preferred, out error))
            {
                if (id != activeId) UnregisterHotKey(handle, id);
                return false;
            }
            if (Active.HasValue && activeId != id) UnregisterHotKey(handle, activeId);
            Active = selected;
            activeId = id;
            Preferred = preferred;
            loadNotice = "";
            Notice = "";
            return true;
        }

        internal bool CanApply(IntPtr window, HotkeyBinding candidate, out string error)
        {
            if (!CheckWindow(window, out error)) return false;
            HotkeyBinding valid;
            if (!HotkeyBinding.TryCreate(candidate.Key | candidate.Modifiers, out valid, out error))
                return false;
            if (Active.HasValue && Active.Value.Equals(candidate)) return true;
            const int probeId = 3;
            if (!RegisterHotKey(handle, probeId, candidate.NativeModifiers | 0x4000, (uint)candidate.Key))
            {
                int code = Marshal.GetLastWin32Error();
                error = code == 1409 ? candidate + " 已被占用。" : "Windows 无法注册 " + candidate + "（错误 " + code + "）。";
                return false;
            }
            UnregisterHotKey(handle, probeId);
            return true;
        }

        private bool CheckWindow(IntPtr window, out string error)
        {
            error = window == IntPtr.Zero || window != handle ? "主窗口尚未就绪，请重新打开设置。" : "";
            return error.Length == 0;
        }

        private bool Save(HotkeyBinding? preferred, out string error)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string value = preferred.HasValue
                    ? ((int)(preferred.Value.Modifiers | preferred.Value.Key)).ToString(CultureInfo.InvariantCulture) : "auto";
                File.WriteAllText(temp, value);
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
                error = "";
                return true;
            }
            catch (IOException e) { error = "无法保存快捷键设置。" + e.Message; }
            catch (UnauthorizedAccessException e) { error = "没有保存快捷键设置的权限。" + e.Message; }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return false;
        }
    }
}
