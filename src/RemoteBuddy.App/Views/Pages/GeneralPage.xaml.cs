// Copyright (C) 2026 Remote Buddy Contributors
// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Controls;
using RemoteBuddy.Core.Localization;
using RemoteBuddy.Platform.Windows.Security;

namespace RemoteBuddy.App.Views.Pages;

public partial class GeneralPage : UserControl
{
    public GeneralPage()
    {
        InitializeComponent();
        RefreshUnlockPasswordStatus();
    }

    private void OnSaveUnlockPasswordClick(object sender, RoutedEventArgs e)
    {
        string password = UnlockPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            UnlockPasswordStatus.Text = AppLocalization.Get("General_Unlock_Status_Empty");
            return;
        }

        if (UnlockSecretStore.TrySave(password, out string? error))
        {
            UnlockPasswordBox.Clear();
            UnlockPasswordStatus.Text = AppLocalization.Get("General_Unlock_Status_Saved");
        }
        else
        {
            UnlockPasswordStatus.Text = AppLocalization.Format("General_Unlock_Status_Failed", error ?? "unknown");
        }
    }

    private void OnClearUnlockPasswordClick(object sender, RoutedEventArgs e)
    {
        UnlockSecretStore.Clear();
        UnlockPasswordBox.Clear();
        RefreshUnlockPasswordStatus();
    }

    private void RefreshUnlockPasswordStatus()
    {
        UnlockPasswordStatus.Text = UnlockSecretStore.HasPassword
            ? AppLocalization.Get("General_Unlock_Status_Set")
            : AppLocalization.Get("General_Unlock_Status_None");
    }
}