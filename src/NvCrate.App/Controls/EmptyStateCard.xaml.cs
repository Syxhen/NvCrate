using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace NvCrate.App.Controls;

public enum EmptyStateTone
{
    Accent,
    Success,
    Muted
}

public sealed partial class EmptyStateCard : UserControl
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(EmptyStateCard), new PropertyMetadata("\uE946"));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(EmptyStateCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(EmptyStateCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(EmptyStateTone), typeof(EmptyStateCard),
        new PropertyMetadata(EmptyStateTone.Accent, OnToneChanged));

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public EmptyStateTone Tone
    {
        get => (EmptyStateTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public EmptyStateCard()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyTone();
    }

    private static void OnToneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EmptyStateCard card)
        {
            card.ApplyTone();
        }
    }

    private void ApplyTone()
    {
        string state = Tone switch
        {
            EmptyStateTone.Success => "SuccessTone",
            EmptyStateTone.Muted => "MutedTone",
            _ => "AccentTone"
        };

        VisualStateManager.GoToState(this, state, false);
    }
}

