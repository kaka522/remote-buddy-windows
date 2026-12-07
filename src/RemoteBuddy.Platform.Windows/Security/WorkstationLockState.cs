// Copyright (C) 2026 Remote Buddy Contributors
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Text;

namespace RemoteBuddy.Platform.Windows.Security;

/// <summary>
/// 判断当前会话是否处于锁屏 / 安全桌面状态。
/// 依据：能否打开"输入桌面"，以及该桌面是否就是 Winlogon 安全桌面。
/// </summary>
public static class WorkstationLockState
{
    private const uint DESKTOP_READOBJECTS = 0x0001;
    private const int UOI_NAME = 2;

    public static bool IsLocked()
    {
        IntPtr desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
        if (desktop == IntPtr.Zero)
        {
            // 普通桌面下打开输入桌面应该成功；打不开说明输入已经交给安全桌面。
            return true;
        }

        try
        {
            var buffer = new StringBuilder(64);
            if (!GetUserObjectInformation(desktop, UOI_NAME, buffer, buffer.Capacity * sizeof(char), out _))
            {
                return true;
            }

            string name = buffer.ToString();
            return !string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, StringBuilder pvInfo, int nLength, out int lpnLengthNeeded);
}