using System.Windows;
using RouteNm.App.Services;
using RouteNm.App.ViewModels;

namespace RouteNm.App.Views;

public partial class UpdateWindow : Window
{
    public UpdateWindow(
        ReleaseUpdateInfo release,
        IUpdateService updateService,
        Action shutdownAction)
    {
        InitializeComponent();

        var localAnnouncer = new WpfAccessibilityAnnouncer();
        localAnnouncer.Attach(PoliteLiveRegion, AssertiveLiveRegion);

        var vm = new UpdateViewModel(release, updateService, localAnnouncer, shutdownAction);
        vm.RequestClose += (_, _) => Close();
        DataContext = vm;
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e) => Close();
}
