// Copyright (C) 2026 Remote Buddy Contributors
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Text;
using RemoteBuddy.Core.Diagnostics;

namespace RemoteBuddy.Platform.Windows.Security;

/// <summary>
/// 把锁屏解锁密码保存在 Windows 凭据管理器（Generic 凭据，LocalMachine 持久化）里。
/// 不写入 config.json，也不落明文文件；只有当前用户在该机器上能读回。
/// </summary>
public static class UnlockSecretStore
{
    private const string TargetName = "RemoteBuddy/UnlockPassword";
    private const string UserName = "RemoteBuddy";
    private const uint CRED_TYPE_GENERIC = 1;
    private const uint CRED_PERSIST_LOCAL_MACHINE = 2;
    private const int ERROR_NOT_FOUND = 1168;

    public static bool HasPassword => !string.IsNullOrEmpty(Read());

    /// <summary>写入（或覆盖）解锁密码。空字符串等同于清除。</summary>
    public static bool TrySave(string? password, out string? error)
    {
        error = null;
        if (string.IsNullOrEmpty(password))
        {
            Clear();
            return true;
        }

        IntPtr blobPtr = IntPtr.Zero;
        IntPtr targetPtr = IntPtr.Zero;
        IntPtr userPtr = IntPtr.Zero;
        IntPtr commentPtr = IntPtr.Zero;
        try
        {
            byte[] blob = Encoding.Unicode.GetBytes(password);
            blobPtr = Marshal.AllocHGlobal(blob.Length);
            Marshal.Copy(blob, 0, blobPtr, blob.Length);

            targetPtr = Marshal.StringToCoTaskMemUni(TargetName);
            userPtr = Marshal.StringToCoTaskMemUni(UserName);
            commentPtr = Marshal.StringToCoTaskMemUni("Remote Buddy 锁屏自动解锁密码");

            var credential = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = targetPtr,
                Comment = commentPtr,
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = blobPtr,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
                UserName = userPtr
            };

            if (!CredWrite(ref credential, 0))
            {
                int code = Marshal.GetLastWin32Error();
                error = $"CredWrite 失败，错误码 {code}";
                AppLogger.Warn($"Failed to store unlock password: {error}", "UnlockSecret");
                return false;
            }

            AppLogger.Info("Unlock password stored in Windows Credential Manager.", "UnlockSecret");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            AppLogger.Warn($"Failed to store unlock password: {ex.Message}", "UnlockSecret");
            return false;
        }
        finally
        {
            if (blobPtr != IntPtr.Zero)
            {
                // 先清零再释放，避免密码残留在堆里
                for (int i = 0; i < CRED_MAX_BLOB_BYTES && i < 512; i++)
                {
                    Marshal.WriteByte(blobPtr, i, 0);
                }
                Marshal.FreeHGlobal(blobPtr);
            }
            if (targetPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(targetPtr);
            if (userPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(userPtr);
            if (commentPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(commentPtr);
        }
    }

    /// <summary>读回解锁密码；不存在时返回 null。</summary>
    public static string? Read()
    {
        if (!CredRead(TargetName, CRED_TYPE_GENERIC, 0, out IntPtr credPtr)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0) return null;
            return Marshal.PtrToStringUni(credential.CredentialBlob, (int)credential.CredentialBlobSize / 2);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to read unlock password: {ex.Message}", "UnlockSecret");
            return null;
        }
        finally
        {
            CredFree(credPtr);
        }
    }

    /// <summary>删除已保存的解锁密码。</summary>
    public static bool Clear()
    {
        try
        {
            if (CredDelete(TargetName, CRED_TYPE_GENERIC, 0))
            {
                AppLogger.Info("Unlock password cleared.", "UnlockSecret");
                return true;
            }

            int code = Marshal.GetLastWin32Error();
            if (code == ERROR_NOT_FOUND) return true;
            AppLogger.Warn($"CredDelete failed with {code}", "UnlockSecret");
            return false;
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Failed to clear unlock password: {ex.Message}", "UnlockSecret");
            return false;
        }
    }

    private const int CRED_MAX_BLOB_BYTES = 5 * 512;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite([In] ref CREDENTIAL userCredential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree([In] IntPtr cred);
}