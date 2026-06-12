using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MyKeys
{
    public partial class Form1 : Form
    {
        #region 字段与属性

        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private bool isPaused = false; // 暂停状态
        private ToolStripMenuItem hotkeyMenuItem;
        private ToolStripMenuItem autoStartMenuItem;
        private ToolStripMenuItem pauseMenuItem;
        private ToolStripMenuItem exitMenuItem;
        private IntPtr _hookID = IntPtr.Zero;
        private LowLevelKeyboardProc _proc;
        private Keys? pressedFunctionKey = null;

        #endregion

        #region 构造与初始化

        public Form1()
        {
            InitializeComponent();

            // 初始化托盘菜单
            trayMenu = new ContextMenuStrip();

            // “打开”菜单项
            string appTitle = $"{Application.ProductName} {Application.ProductVersion.Split('+')[0]}";
            Clipboard.SetText(Application.ProductVersion);
            this.Text = LangUtil.GetLang(appTitle);
            var cms1 = trayMenu.Items.Add(this.Text, null, OnOpen);
            cms1.Image = Properties.Resources.favicon;

            // 添加分割线
            trayMenu.Items.Add(new ToolStripSeparator());

            // 动态生成“快捷键”菜单
            hotkeyMenuItem = new ToolStripMenuItem(LangUtil.GetLang("HotKeys"));
            for (int i = 1; i <= 12; i++)
            {
                string funcKey = $"F{i}";
                string funcFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, funcKey);
                if (Directory.Exists(funcFolder))
                {
                    var funcMenu = new ToolStripMenuItem(funcKey);
                    var lnkFiles = Directory.GetFiles(funcFolder, "*.*");
                    foreach (var lnk in lnkFiles)
                    {
                        string name = Path.GetFileNameWithoutExtension(lnk);
                        var shortcutMenu = new ToolStripMenuItem(name);
                        shortcutMenu.Tag = lnk;
                        shortcutMenu.Click += (s, e) =>
                        {
                            try { Process.Start(lnk); } catch { }
                        };
                        funcMenu.DropDownItems.Add(shortcutMenu);
                    }
                    if (funcMenu.DropDownItems.Count > 0)
                        hotkeyMenuItem.DropDownItems.Add(funcMenu);
                }
            }
            trayMenu.Items.Add(hotkeyMenuItem);

            // “开机自启”菜单项
            autoStartMenuItem = new ToolStripMenuItem(LangUtil.GetLang("Auto Start"), null, OnAutoStartToggle);
            autoStartMenuItem.Checked = IsAutoStartEnabled();
            trayMenu.Items.Add(autoStartMenuItem);

            pauseMenuItem = new ToolStripMenuItem(LangUtil.GetLang("Pause"), null, OnPauseResume); // Save reference
            trayMenu.Items.Add(pauseMenuItem);

            exitMenuItem = new ToolStripMenuItem(LangUtil.GetLang("Exit"), null, OnExit);
            trayMenu.Items.Add(exitMenuItem);

            // 语言菜单（最后创建，但插入到“打开”菜单项后，分割线前）
            var langMenu = new ToolStripMenuItem(LangUtil.GetLang("Language"));
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string langDir = Path.Combine(exeDir, "lang");
            if (System.IO.Directory.Exists(langDir))
            {
                var langFiles = System.IO.Directory.GetFiles(langDir, "lang.*.txt");
                // 获取保存的相对路径
                string savedLang = LangUtil.LoadLangSetting();
                foreach (var file in langFiles)
                {
                    // relPath 和 savedLang 都以 CurrentDomain.BaseDirectory 为基准
                    string relPath = file.StartsWith(exeDir) ? file.Substring(exeDir.Length).TrimStart('\\', '/') : file;
                    string fileName = System.IO.Path.GetFileName(file);
                    string langName = fileName.Replace("lang.", "").Replace(".txt", "");
                    var langItem = new ToolStripMenuItem(langName)
                    {
                        Tag = file,
                        Checked = relPath == savedLang
                    };
                    langItem.Click += OnLangMenuClick;
                    langMenu.DropDownItems.Add(langItem);
                    // 如果是已保存的语言，自动加载
                    if (relPath == savedLang)
                    {
                        LangUtil.LoadLangFile(file);
                        ApplyLanguage();
                    }
                }
            }
            langMenu.Enabled = langMenu.DropDownItems.Count > 0; // 如果没有语言文件，则禁用菜单
            // 插入到“打开”菜单项后，分割线前（即索引1）
            trayMenu.Items.Insert(1, langMenu);

            // 初始化托盘图标
            trayIcon = new NotifyIcon();
            trayIcon.Text = "MyKeys";
            trayIcon.Icon = this.Icon;
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += TrayIcon_DoubleClick;

            label1.Text = GetUsageDescription();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            // 隐藏窗口，不在任务栏显示
            this.ShowInTaskbar = false;
            this.Visible = false;

            var workingArea = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(
                workingArea.Right - this.Width,
                workingArea.Bottom - this.Height
            );

            _proc = HookCallback;
            _hookID = SetHook(_proc);
        }

        #endregion

        #region 语言相关

        private string GetUsageDescription()
        {
            return LangUtil.GetLang("Usage:") + "\n\n" +
                LangUtil.GetLang("Create a new F* folder (e.g., F1) in the folder where the software is located, drag the shortcuts of other software (e.g., Word.lnk) into this folder, and press F*+W (e.g., F1+W) to open the Word software. Pressing F*+Enter (e.g., F1+Enter) will open the F* folder (e.g., F1 folder) in the software directory.") +
                "\n\n" +
                LangUtil.GetLang("For more information, please visit: https://github.com/planefly");
        }

        private void OnLangMenuClick(object sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem item && item.Tag is string filePath)
            {
                // 取消所有勾选，仅勾选当前
                foreach (ToolStripMenuItem mi in ((ToolStripMenuItem)item.OwnerItem).DropDownItems)
                    mi.Checked = false;
                item.Checked = true;

                LangUtil.LoadLangFile(filePath);
                LangUtil.SaveLangSetting(filePath);

                ApplyLanguage();
            }
        }

        // 应用语言
        private void ApplyLanguage()
        {
            if (!LangUtil.HasLang) return;

            label1.Text = GetUsageDescription();

            hotkeyMenuItem.Text = LangUtil.GetLang("HotKeys");
            autoStartMenuItem.Text = LangUtil.GetLang("Auto Start");
            pauseMenuItem.Text = LangUtil.GetLang("Pause");
            exitMenuItem.Text = LangUtil.GetLang("Exit");
        }

        #endregion

        #region 托盘菜单与控件事件

        // “打开”菜单项事件处理
        private void OnOpen(object sender, EventArgs e)
        {
            this.Visible = true;
        }

        private void TrayIcon_DoubleClick(object sender, EventArgs e)
        {
            this.Visible = true;
        }

        private void Button1_Click(object sender, EventArgs e)
        {
            OnPauseResume(sender, e);
        }

        // 托盘菜单暂停/恢复切换
        private void OnPauseResume(object sender, EventArgs e)
        {
            isPaused = !isPaused;
            if (pauseMenuItem != null)
            {
                pauseMenuItem.Text = isPaused
                    ? LangUtil.GetLang("Resume")
                    : LangUtil.GetLang("Pause");
            }
            Debug.WriteLine(isPaused ? "Hotkey listening paused" : "Hotkey listening resumed");
        }

        private void OnExit(object sender, EventArgs e)
        {
            trayIcon.Visible = false;
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 关闭时隐藏窗体，并取消关闭事件
            this.Hide();
            e.Cancel = true;
        }

        #endregion

        #region 热键钩子

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;

        private IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                return SetWindowsHookEx(WH_KEYBOARD_LL, proc,
                    GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (isPaused)
            {
                // 暂停时不处理热键，直接传递
                return CallNextHookEx(_hookID, nCode, wParam, lParam);
            }
            if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN)
            {
                int vkCode = Marshal.ReadInt32(lParam);
                Keys key = (Keys)vkCode;

                // 判断是否为F1~F12
                if (key >= Keys.F1 && key <= Keys.F12)
                {
                    pressedFunctionKey = key;
                }
                // 判断是否为字母或数字键
                else if (pressedFunctionKey != null &&
                         ((key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9)))
                {
                    string funcKeyName = pressedFunctionKey.ToString(); // 例如 F1
                    string keyName = key.ToString(); // 例如 Q 或 D1

                    // 数字键去掉'D'前缀用于文件匹配
                    string searchPrefix = keyName;
                    if (key >= Keys.D0 && key <= Keys.D9)
                    {
                        searchPrefix = keyName.Substring(1); // "D1" -> "1"
                    }

                    Debug.WriteLine($"{funcKeyName} + {searchPrefix} 被按下！");
                    // 获取当前目录
                    string currentDir = AppDomain.CurrentDomain.BaseDirectory;
                    // 构建F1/F2/...文件夹路径
                    string funcFolder = System.IO.Path.Combine(currentDir, funcKeyName);
                    if (System.IO.Directory.Exists(funcFolder))
                    {
                        // 查找以该字母或数字开头的文件
                        var files = System.IO.Directory.GetFiles(funcFolder, searchPrefix + "*.*");
                        if (files.Length > 0)
                        {
                            try
                            {
                                Process.Start(files[0]);
                            }
                            catch (Exception ex)
                            {
                                Debug.WriteLine($"启动快捷方式失败: {ex.Message}");
                            }
                        }
                        else
                        {
                            Debug.WriteLine($"未找到以{searchPrefix}开头的快捷方式。");
                        }
                    }
                    else
                    {
                        Debug.WriteLine($"{funcKeyName} 文件夹不存在。");
                    }

                    return (IntPtr)1; // 拦截字母或数字键
                }
                // F*+回车，打开/创建F*文件夹
                else if (pressedFunctionKey != null && key == Keys.Enter)
                {
                    string funcKeyName = pressedFunctionKey.ToString(); // 例如 F1
                    string currentDir = AppDomain.CurrentDomain.BaseDirectory;
                    string funcFolder = System.IO.Path.Combine(currentDir, funcKeyName);
                    try
                    {
                        if (!System.IO.Directory.Exists(funcFolder))
                        {
                            System.IO.Directory.CreateDirectory(funcFolder);
                            Debug.WriteLine($"{funcKeyName} 文件夹已创建。");
                        }
                        Process.Start("explorer.exe", funcFolder);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"打开或创建文件夹失败: {ex.Message}");
                    }
                }
            }

            // 检测按键释放，重置状态
            if (nCode >= 0 && wParam.ToInt32() == 0x0101) // WM_KEYUP
            {
                int vkCode = Marshal.ReadInt32(lParam);
                Keys key = (Keys)vkCode;
                if (key >= Keys.F1 && key <= Keys.F12)
                {
                    pressedFunctionKey = null;
                }
            }

            return CallNextHookEx(_hookID, nCode, wParam, lParam);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_hookID != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookID);
                _hookID = IntPtr.Zero;
            }
            base.OnFormClosed(e);
        }

        #endregion

        #region 系统自启

        private bool IsAutoStartEnabled()
        {
            string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runKey, false))
            {
                if (key == null) return false;
                return key.GetValue(Application.ProductName) != null;
            }
        }

        private void OnAutoStartToggle(object sender, EventArgs e)
        {
            string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runKey, true))
            {
                if (autoStartMenuItem.Checked)
                {
                    // 取消自启
                    key.DeleteValue(Application.ProductName, false);
                    autoStartMenuItem.Checked = false;
                }
                else
                {
                    // 设置自启
                    key.SetValue(Application.ProductName, Application.ExecutablePath);
                    autoStartMenuItem.Checked = true;
                }
            }
        }

        #endregion

        #region WinAPI声明

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        #endregion

        #region 辅助方法

        private void Form1_DoubleClick(object sender, EventArgs e)
        {
            this.Visible = false;
        }

        private void LinkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            // 打开GitHub链接
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/planefly",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"打开链接失败: {ex.Message}");
            }
        }

        #endregion
    }
}
