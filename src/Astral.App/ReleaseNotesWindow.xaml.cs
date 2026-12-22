using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace Astral.App;

public partial class ReleaseNotesWindow : Window
{
    private readonly Uri _releaseUri;

    public ReleaseNotesWindow(Uri releaseUri)
    {
        _releaseUri = releaseUri ?? throw new ArgumentNullException(nameof(releaseUri));
        InitializeComponent();
    }

    private void OpenReleasePage_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _releaseUri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
            when (exception is Win32Exception or InvalidOperationException)
        {
            // Varsayılan tarayıcı yoksa pencere çökmez; adres gösterilir.
            System.Windows.MessageBox.Show(
                "Tarayıcı açılamadı. Adres: " + _releaseUri.AbsoluteUri,
                "Astral",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
