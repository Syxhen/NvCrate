using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using NvCrate.App.Services;
using NvCrate.Core.Models;
using NvCrate.Core.Services;

namespace NvCrate.App.ViewModels;

public sealed record PresetOptionItem(DlssPresetChoice Preset, string Label);

public sealed partial class OverridesViewModel : ObservableObject
{
    private readonly IDlssOverrideService _overrideService;
    private readonly IElevationCoordinator _elevationCoordinator;
    private readonly IDialogService _dialogService;
    private readonly ILocalizationService _loc;
    private readonly NgxWorkspaceStore _store;
    private bool _isLoading;

    public List<PresetOptionItem> SrPresetOptions { get; }
    public List<PresetOptionItem> RrPresetOptions { get; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsIndicatorEnabled { get; set; }

    [ObservableProperty]
    public partial string IndicatorStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDrsAvailable { get; set; }

    [ObservableProperty]
    public partial string DrsUnavailableMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool SrModelOverrideEnabled { get; set; }

    [ObservableProperty]
    public partial PresetOptionItem? SelectedSrPreset { get; set; }

    [ObservableProperty]
    public partial bool RrModelOverrideEnabled { get; set; }

    [ObservableProperty]
    public partial PresetOptionItem? SelectedRrPreset { get; set; }

    [ObservableProperty]
    public partial bool FgModelOverrideEnabled { get; set; }

    public string RegistryPathCaption { get; } =
        @"HKLM\" + WindowsDlssIndicatorRegistryStore.NgxCoreRegistrySubKey + @"\" + WindowsDlssIndicatorRegistryStore.ShowDlssIndicatorValueName;

    public OverridesViewModel(
        IDlssOverrideService overrideService,
        IElevationCoordinator elevationCoordinator,
        IDialogService dialogService,
        ILocalizationService loc,
        NgxWorkspaceStore store)
    {
        _overrideService = overrideService;
        _elevationCoordinator = elevationCoordinator;
        _dialogService = dialogService;
        _loc = loc;
        _store = store;

        SrPresetOptions =
        [
            new(DlssPresetChoice.Default, loc.GetString("PresetDefault")),
            new(DlssPresetChoice.Latest, loc.GetString("PresetLatest")),
            new(DlssPresetChoice.PresetM, loc.GetString("PresetM")),
            new(DlssPresetChoice.PresetL, loc.GetString("PresetL")),
            new(DlssPresetChoice.PresetK, loc.GetString("PresetK")),
            new(DlssPresetChoice.PresetJ, loc.GetString("PresetJ")),
            new(DlssPresetChoice.PresetF, loc.GetString("PresetF")),
            new(DlssPresetChoice.PresetE, loc.GetString("PresetE")),
            new(DlssPresetChoice.PresetD, loc.GetString("PresetD")),
            new(DlssPresetChoice.PresetC, loc.GetString("PresetC"))
        ];

        RrPresetOptions =
        [
            new(DlssPresetChoice.Default, loc.GetString("PresetDefault")),
            new(DlssPresetChoice.Latest, loc.GetString("PresetLatest")),
            new(DlssPresetChoice.PresetE, loc.GetString("PresetRrE")),
            new(DlssPresetChoice.PresetD, loc.GetString("PresetRrD"))
        ];

        SelectedSrPreset = SrPresetOptions[0];
        SelectedRrPreset = RrPresetOptions[0];
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        _isLoading = true;
        try
        {
            DlssOverrideState state = await _overrideService.ReadStateAsync();
            IsIndicatorEnabled = state.IndicatorMode != DlssIndicatorMode.Off;
            IndicatorStatusText = state.IndicatorMode switch
            {
                DlssIndicatorMode.On => _loc.GetString("IndicatorStatusOn"),
                DlssIndicatorMode.Custom => _loc.Format("IndicatorStatusCustomFormat", state.RawIndicatorValue),
                _ => _loc.GetString("IndicatorStatusOff")
            };

            IsDrsAvailable = state.IsDrsAvailable;
            DrsUnavailableMessage = state.DrsStatusMessage ?? string.Empty;

            SrModelOverrideEnabled = state.SrModelOverrideEnabled;
            SelectedSrPreset = SrPresetOptions.FirstOrDefault(p => p.Preset == state.SrPreset) ?? SrPresetOptions[0];
            RrModelOverrideEnabled = state.RrModelOverrideEnabled;
            SelectedRrPreset = RrPresetOptions.FirstOrDefault(p => p.Preset == state.RrPreset) ?? RrPresetOptions[0];
            FgModelOverrideEnabled = state.FgModelOverrideEnabled;
        }
        finally
        {
            _isLoading = false;
            IsBusy = false;
        }
    }

    public async Task ToggleIndicatorAsync(bool desiredState)
    {
        if (_isLoading)
        {
            return;
        }

        if (!await _elevationCoordinator.EnsureElevatedAsync(RegistryPathCaption))
        {
            _isLoading = true;
            IsIndicatorEnabled = !desiredState;
            _isLoading = false;
            return;
        }

        IsBusy = true;
        try
        {
            await _overrideService.SetIndicatorEnabledAsync(desiredState);
            _store.ShowBanner(
                desiredState
                    ? _loc.GetString("IndicatorEnabledBanner")
                    : _loc.GetString("IndicatorDisabledBanner"),
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private async Task ApplyDrsOverridesAsync()
    {
        if (IsBusy || !IsDrsAvailable)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var request = new DlssDrsOverrideRequest(
                SrModelOverrideEnabled,
                SelectedSrPreset?.Preset ?? DlssPresetChoice.Default,
                RrModelOverrideEnabled,
                SelectedRrPreset?.Preset ?? DlssPresetChoice.Default,
                FgModelOverrideEnabled);

            await _overrideService.ApplyGlobalDrsOverridesAsync(request);
            _store.ShowBanner(_loc.GetString("OverridesSavedBanner"), InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private async Task ResetDrsOverridesAsync()
    {
        if (IsBusy || !IsDrsAvailable)
        {
            return;
        }

        bool confirmed = await _dialogService.ConfirmAsync(
            _loc.GetString("OverridesResetConfirmTitle"),
            _loc.GetString("OverridesResetConfirmMessage"),
            _loc.GetString("OverridesResetConfirmAction"),
            _loc.GetString("DialogCancel"));
        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _overrideService.ResetGlobalDrsOverridesAsync();
            _store.ShowBanner(_loc.GetString("OverridesResetBanner"), InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _store.ShowBanner(ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
    }
}
