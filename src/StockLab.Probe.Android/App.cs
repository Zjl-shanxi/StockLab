using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;

namespace JaSeqProbe;

public class App : Avalonia.Application
{
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            single.MainView = new Border
            {
                Padding = new Thickness(24),
                Child = new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "JaSeq 探针 OK",
                            FontSize = 24,
                            FontWeight = FontWeight.SemiBold,
                        },
                        new TextBlock
                        {
                            Text = "看到这行字说明 Avalonia 在卓易通里能跑。\n"
                                 + "Android: " + global::Android.OS.Build.VERSION.Release
                                 + " (API " + (int)global::Android.OS.Build.VERSION.SdkInt + ")",
                            FontSize = 14,
                            TextWrapping = TextWrapping.Wrap,
                        },
                    },
                },
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
