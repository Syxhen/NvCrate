using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NvCrate.App.Controls;

public sealed partial class SyncProgressCard : UserControl
{
    public static readonly DependencyProperty StageTextProperty = DependencyProperty.Register(
        nameof(StageText), typeof(string), typeof(SyncProgressCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ProgressPercentProperty = DependencyProperty.Register(
        nameof(ProgressPercent), typeof(double), typeof(SyncProgressCard), new PropertyMetadata(0d));

    public static readonly DependencyProperty CancelCommandProperty = DependencyProperty.Register(
        nameof(CancelCommand), typeof(ICommand), typeof(SyncProgressCard), new PropertyMetadata(null));

    public string StageText
    {
        get => (string)GetValue(StageTextProperty);
        set => SetValue(StageTextProperty, value);
    }

    public double ProgressPercent
    {
        get => (double)GetValue(ProgressPercentProperty);
        set => SetValue(ProgressPercentProperty, value);
    }

    public ICommand? CancelCommand
    {
        get => (ICommand?)GetValue(CancelCommandProperty);
        set => SetValue(CancelCommandProperty, value);
    }

    public SyncProgressCard()
    {
        InitializeComponent();
    }
}

