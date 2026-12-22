using Microsoft.UI.Xaml.Controls;

namespace BeamRoom.Views;

/// <summary>BeamRoom logo and name on the left, room name or clock on the right.</summary>
public sealed partial class BrandHeader : UserControl
{
    public BrandHeader()
    {
        InitializeComponent();
    }

    public string RightText
    {
        get => RightTextBlock.Text;
        set => RightTextBlock.Text = value;
    }

    public string Title
    {
        get => TitleText.Text;
        set => TitleText.Text = value;
    }
}
