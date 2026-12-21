using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NvCrate.Core.Models;

namespace NvCrate.App.Controls;

public sealed partial class StatusBadge : UserControl
{
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(NgxModelStatus), typeof(StatusBadge),
        new PropertyMetadata(NgxModelStatus.LocalOnly, OnStatusChanged));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(StatusBadge), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(StatusBadge), new PropertyMetadata("\uE946"));

    public NgxModelStatus Status
    {
        get => (NgxModelStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public StatusBadge()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyVisualState();
    }

    private static void OnStatusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is StatusBadge badge)
        {
            badge.ApplyVisualState();
        }
    }

    private void ApplyVisualState()
    {
        string stateName = Status switch
        {
            NgxModelStatus.UpToDate => "UpToDate",
            NgxModelStatus.UpdateAvailable => "UpdateAvailable",
            NgxModelStatus.MissingLocally => "MissingLocally",
            NgxModelStatus.CorruptOrEmpty or NgxModelStatus.Incomplete => "Critical",
            _ => "Neutral"
        };

        VisualStateManager.GoToState(this, stateName, false);
    }
}

