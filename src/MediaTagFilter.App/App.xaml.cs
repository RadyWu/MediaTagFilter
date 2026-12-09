using MediaTagFilter.Core;

namespace MediaTagFilter;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                "程序出现错误。已经写好的标签文件不会因此被清空。\n\n" + args.Exception.Message,
                "MediaTagFilter",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true;
        };

        try
        {
            var dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
            var store = TagStore.Open(dataDirectory);
            var window = new MainWindow(store);
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "MediaTagFilter 无法启动", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
