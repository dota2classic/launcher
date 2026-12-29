using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using d2c_launcher.Util;

namespace d2c_launcher.Services;

public sealed class ToastNotificationService : IToastNotificationService
{
    private const string LaunchGameArg = "d2c://game";
    private readonly Dictionary<string, Window> _openByTag = new(StringComparer.Ordinal);

    public void ShowMatchFound(string roomId) =>
        ShowPopup(
            I18n.T("toast.matchFound.title"),
            I18n.T("toast.matchFound.body"),
            tag: $"room-{roomId}",
            launchArg: LaunchGameArg,
            buttons:
            [
                (I18n.T("common.accept"), $"d2c://ready-check/{roomId}/accept"),
                (I18n.T("common.decline"), $"d2c://ready-check/{roomId}/decline"),
            ]);

    public void ShowPartyInvite(string inviteId, string inviterName) =>
        ShowPopup(
            I18n.T("toast.partyInvite.title"),
            I18n.T("toast.partyInvite.body", ("name", inviterName)),
            tag: $"party-invite-{inviteId}",
            launchArg: LaunchGameArg,
            buttons:
            [
                (I18n.T("common.accept"), $"d2c://party-invite/{inviteId}/accept"),
                (I18n.T("common.decline"), $"d2c://party-invite/{inviteId}/decline"),
            ]);

    public void ShowGameUpdateAvailable() =>
        ShowPopup(
            I18n.T("toast.gameUpdate.title"),
            I18n.T("toast.gameUpdate.body"),
            tag: "game-update",
            launchArg: LaunchGameArg,
            buttons:
            [
                (I18n.T("toast.gameUpdate.installButton"), LaunchGameArg),
            ]);

    public void Show(string title, string body, string? tag = null, string? launchArg = null) =>
        ShowPopup(title, body, tag, launchArg, buttons: []);

    public void ShowGoQueue(string title, string body, int modeId) =>
        ShowPopup(
            title,
            body,
            tag: "go-queue",
            launchArg: LaunchGameArg,
            buttons:
            [
                (I18n.T("toast.goQueue.enterQueueButton"), $"d2c://enter-queue/{modeId}"),
            ]);

    private void ShowPopup(
        string title,
        string body,
        string? tag,
        string? launchArg,
        (string Label, string Arg)[] buttons)
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (tag != null && _openByTag.Remove(tag, out var existing))
                    existing.Close();

                var actionRow = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                };

                Window? popup = null;
                foreach (var (label, arg) in buttons)
                {
                    var btn = new Button { Content = label };
                    btn.Click += (_, _) =>
                    {
                        TriggerArg(arg);
                        popup?.Close();
                    };
                    actionRow.Children.Add(btn);
                }

                var panel = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = body, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap },
                    }
                };

                if (buttons.Length > 0)
                    panel.Children.Add(actionRow);

                var card = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1E222A")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#3A404D")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(14, 12),
                    Child = panel,
                };

                if (launchArg != null)
                {
                    card.PointerPressed += (_, e) =>
                    {
                        if (e.Source is Button) return;
                        TriggerArg(launchArg);
                        popup?.Close();
                    };
                }

                popup = new Window
                {
                    Width = 340,
                    SizeToContent = SizeToContent.Height,
                    SystemDecorations = SystemDecorations.None,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Topmost = true,
                    CanResize = false,
                    Background = Brushes.Transparent,
                    Content = card,
                };

                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    popup.Close();
                };
                popup.Closed += (_, _) =>
                {
                    timer.Stop();
                    if (tag != null && _openByTag.TryGetValue(tag, out var cur) && ReferenceEquals(cur, popup))
                        _openByTag.Remove(tag);
                };

                if (tag != null)
                    _openByTag[tag] = popup;

                popup.Show();
                var workArea = popup.Screens.Primary?.WorkingArea;
                if (workArea is { } wa)
                {
                    var scale = popup.DesktopScaling;
                    var x = wa.Right - (int)Math.Ceiling((popup.Bounds.Width + 16) * scale);
                    var y = wa.Bottom - (int)Math.Ceiling((popup.Bounds.Height + 16) * scale);
                    popup.Position = new PixelPoint(x, y);
                }

                timer.Start();
            }
            catch (Exception ex)
            {
                AppLog.Error("Failed to show toast notification.", ex);
            }
        });
    }

    private static void TriggerArg(string arg)
    {
        if (App.OnToastActivated is { } handler)
        {
            handler(arg);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Error($"Failed to dispatch toast action '{arg}'.", ex);
        }
    }
}
