using Avalonia.Controls;

namespace TrayAccordion;

public partial class NoticeWindow : Window
{
    public NoticeWindow()
    {
        InitializeComponent();
        Title = Strings.LocationNoticeTitle;
        Headline.Text = Strings.LocationNoticeTitle;
        BodyText.Text = Strings.LocationNoticeBody;
        OkButton.Content = Strings.GotIt;
        OkButton.Click += (_, _) => Close();
    }
}
