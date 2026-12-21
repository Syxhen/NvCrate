using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.App.ViewModels;

namespace NvCrate.App.Views;

public sealed partial class BackupsPage : Page
{
    public BackupsViewModel ViewModel { get; }
    private readonly IDialogService _dialogs;
    private readonly IElevationCoordinator _elevationCoordinator;

    public BackupsPage()
    {
        ViewModel = App.Services.GetRequiredService<BackupsViewModel>();
        _dialogs = App.Services.GetRequiredService<IDialogService>();
        _elevationCoordinator = App.Services.GetRequiredService<IElevationCoordinator>();
        InitializeComponent();
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string backupId })
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync())
        {
            return;
        }

        if (await _dialogs.ConfirmRestoreBackupAsync(backupId))
        {
            await ViewModel.Store.RestoreBackupAsync(backupId);
        }
    }

    private async void DeleteBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string backupId })
        {
            await ViewModel.DeleteCommand.ExecuteAsync(backupId);
        }
    }
}
