using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NvCrate.App.Services;

public interface IDialogService
{
    void Initialize(Func<XamlRoot?> xamlRootProvider);
    Task<bool> ConfirmAsync(string title, string content, string primaryButton, string closeButton);
    Task ShowMarkdownAsync(string title, string markdown, string closeButton);
    Task<bool> ConfirmElevationRestartAsync(string ngxRootPath);
    Task<bool> ConfirmRestoreBackupAsync(string backupId);
}

public sealed class DialogService : IDialogService
{
    private readonly ILocalizationService _loc;
    private Func<XamlRoot?>? _xamlRootProvider;

    public DialogService(ILocalizationService loc)
    {
        _loc = loc;
    }

    public void Initialize(Func<XamlRoot?> xamlRootProvider)
    {
        _xamlRootProvider = xamlRootProvider;
    }

    public Task<bool> ConfirmAsync(string title, string content, string primaryButton, string closeButton) =>
        ShowConfirmAsync(title, content, primaryButton, closeButton);

    public async Task ShowMarkdownAsync(string title, string markdown, string closeButton)
    {
        XamlRoot? root = _xamlRootProvider?.Invoke();
        if (root is null)
        {
            return;
        }

        var viewer = new ScrollViewer
        {
            MaxHeight = 460,
            Padding = new Thickness(0, 0, 12, 0),
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = MarkdownDialogRenderer.Render(markdown, title)
        };

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = viewer,
            CloseButtonText = closeButton,
            DefaultButton = ContentDialogButton.Close
        };

        await dialog.ShowAsync();
    }

    public Task<bool> ConfirmElevationRestartAsync(string ngxRootPath) => ShowConfirmAsync(
        _loc.GetString("DialogElevationRequiredTitle"),
        _loc.Format("DialogElevationRequiredMessageFormat", ngxRootPath),
        _loc.GetString("DialogRestartAdminPrimary"),
        _loc.GetString("DialogCancel"));

    public Task<bool> ConfirmRestoreBackupAsync(string backupId) => ShowConfirmAsync(
        _loc.GetString("DialogRestoreTitle"),
        _loc.Format("DialogRestoreMessage", backupId),
        _loc.GetString("DialogRestorePrimary"),
        _loc.GetString("DialogCancel"));

    private async Task<bool> ShowConfirmAsync(string title, string content, string primaryButton, string closeButton)
    {
        XamlRoot? root = _xamlRootProvider?.Invoke();
        if (root is null)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = content,
            PrimaryButtonText = primaryButton,
            CloseButtonText = closeButton,
            DefaultButton = ContentDialogButton.Primary
        };

        ContentDialogResult result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary;
    }
}
