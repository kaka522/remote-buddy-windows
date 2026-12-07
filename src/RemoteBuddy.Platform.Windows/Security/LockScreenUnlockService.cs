// Copyright (C) 2026 Remote Buddy Contributors
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using RemoteBuddy.Core.Diagnostics;

namespace RemoteBuddy.Platform.Windows.Security;

public enum UnlockAttemptResult
{
    /// <summary>当前没有锁屏，不输入密码（避免把密码打进文档）。</summary>
    NotLocked,
    /// <summary>没有配置解锁密码。</summary>
    NoPassword,
    /// <summary>已启动输入线程并完成投递。</summary>
    Dispatched,
    /// <summary>投递失败。</summary>
    Failed
}

/// <summary>
/// 遥控器电源键触发时的入口：确认已锁屏且有密码，然后拉起一个独立进程去安全桌面输入密码。
/// 独立进程（--unlock-typer）才能把线程干净地切到 Winlogon 桌面。
/// </summary>
public static class LockScreenUnlockService
{
    private static readonly object Gate = new();
    private static DateTime _lastAttemptUtc = DateTime.MinValue;

    public static UnlockAttemptResult TryUnlock(out string detail)
    {
        detail = string.Empty;

        lock (Gate)
        {
            // 防抖：1.5 秒内的重复触发直接忽略，避免连按导致密码被输入两次
            if ((DateTime.UtcNow - _lastAttemptUtc).TotalMilliseconds < 1500)
            {
                detail = "debounced";
                return UnlockAttemptResult.Dispatched;
            }
            _lastAttemptUtc = DateTime.UtcNow;
        }

        if (!WorkstationLockState.IsLocked())
        {
            detail = "not-locked";
            return UnlockAttemptResult.NotLocked;
        }

        if (!UnlockSecretStore.HasPassword)
        {
            detail = "no-password";
            return UnlockAttemptResult.NoPassword;
        }

        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath))
        {
            detail = "no-executable-path";
            return UnlockAttemptResult.Failed;
        }

        try
        {
            var startInfo = new ProcessStartInfo(processPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("--unlock-typer");

            using var helper = Process.Start(startInfo);
            if (helper == null)
            {
                detail = "start-failed";
                return UnlockAttemptResult.Failed;
            }

            if (!helper.WaitForExit(15000))
            {
                try { helper.Kill(entireProcessTree: true); } catch { /* ignore */ }
                detail = "timeout";
                return UnlockAttemptResult.Failed;
            }

            detail = $"exit={helper.ExitCode}";
            if (helper.ExitCode == UnlockTyper.ExitOk) return UnlockAttemptResult.Dispatched;

            AppLogger.Warn($"Unlock helper exited with code {helper.ExitCode}.", "UnlockService");
            return UnlockAttemptResult.Failed;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            AppLogger.Error("Failed to launch unlock helper", ex, "UnlockService");
            return UnlockAttemptResult.Failed;
        }
    }
}