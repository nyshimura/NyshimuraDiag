using System.Diagnostics;
using System.Windows;
using Wpf.Ui.Controls;

namespace NyshimuraDiag.App.Views;

public partial class AboutWindow : FluentWindow
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    private void OpenKofiBtn_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://ko-fi.com/rafaelnishimura") { UseShellExecute = true });
    }

    private void OpenSiteBtn_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://nyshimura.pe.hu") { UseShellExecute = true });
    }

    private void OpenGithubBtn_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://github.com/nyshimura/NyshimuraDiag") { UseShellExecute = true });
    }
}
