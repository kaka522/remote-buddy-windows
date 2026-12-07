// Copyright (C) 2026 Remote Buddy Contributors
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using RemoteBuddy.Core.Diagnostics;
using RemoteBuddy.Platform.Windows.Input;

namespace RemoteBuddy.Platform.Windows.Security;

/// <summary>
/// 在锁屏（Winlogon 安全桌面）上输入解锁密码。
/// 必须由一个独立线程执行：SetThreadDesktop 要求线程还没有创建任何窗口或钩子。
/// </summary>
public static class UnlockTyper
{
    private const uint DESKTOP_READOBJECTS = 0x0001;
    private const uint DESKTOP_WRITEOBJECTS = 0x0080;
    private const uint DESKTOP_SWITCHDESKTOP = 0x0100;
    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_RETURN = 0x0D;

    public static int ExitOk = 0;
    public static int ExitNotLocked = 2;
    public static int ExitNoPassword = 3;
    public static int ExitNoDesktop = 4;
    public static int ExitDesktopSwitch = 5;
    public static int ExitSendFailed = 6;

    /// <summary>同步执行一次"切到安全桌面 + 输入密码 + 回车"。</summary>
    public static int Run(Action<int>? charDelay = null)
    {
        // 双保险：即使被单独执行，也只在真正锁屏时才输入密码
        if (!WorkstationLockState.IsLocked())
        {
            AppLogger.Warn("Unlock typer refused: session is not locked.", "UnlockTyper");
            return ExitNotLocked;
        }

        string? password = UnlockSecretStore.Read();
        if (string.IsNullOrEmpty(password))
        {
            AppLogger.Warn("Unlock requested but no password is stored.", "UnlockTyper");
            return ExitNoPassword;
        }

        int exitCode = ExitOk;
        var worker = new Thread(() => exitCode = InjectOnSecureDesktop(password, charDelay))
        {
            IsBackground = false,
            Name = "RemoteBuddy.UnlockTyper"
        };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        worker.Join(TimeSpan.FromSeconds(20));
        return exitCode;
    }

    private static int InjectOnSecureDesktop(string password, Action<int>? charDelay)
    {
        IntPtr desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS | DESKTOP_WRITEOBJECTS | DESKTOP_SWITCHDESKTOP);
        if (desktop == IntPtr.Zero)
        {
            AppLogger.Warn($"OpenInputDesktop failed: {Marshal.GetLastWin32Error()}", "UnlockTyper");
            return ExitNoDesktop;
        }

        try
        {
            // 把本线程挂到当前输入桌面上，SendInput 才会落到锁屏界面
            if (!SetThreadDesktop(desktop))
            {
                AppLogger.Warn($"SetThreadDesktop failed: {Marshal.GetLastWin32Error()}", "UnlockTyper");
                return ExitDesktopSwitch;
            }

            Thread.Sleep(250);

            // 先按一下 Ctrl 唤醒锁屏界面（不产生任何字符），密码框才会出现
            NativeInputSender.SendKey(VK_CONTROL, false);
            NativeInputSender.SendKey(VK_CONTROL, true);
            Thread.Sleep(400);

            bool allSent = true;
            int perCharDelay = 25;
            foreach (char c in password)
            {
                allSent &= NativeInputSender.SendUnicodeText(c.ToString());
                charDelay?.Invoke(perCharDelay);
                if (charDelay == null) Thread.Sleep(perCharDelay);
            }

            Thread.Sleep(120);
            allSent &= NativeInputSender.SendKey(VK_RETURN, false);
            allSent &= NativeInputSender.SendKey(VK_RETURN, true);

            AppLogger.Info($"Unlock keystrokes dispatched ({password.Length} chars), success={allSent}.", "UnlockTyper");
            return allSent ? ExitOk : ExitSendFailed;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Unlock keystroke injection failed", ex, "UnlockTyper");
            return ExitSendFailed;
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr hDesktop);
}