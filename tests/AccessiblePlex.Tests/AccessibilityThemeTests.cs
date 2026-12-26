using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml.Linq;
using Xunit;

namespace AccessiblePlex.Tests;

public class AccessibilityThemeTests
{
    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AccessiblePlex.sln")))
            {
                dir = dir.Parent;
            }
            return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate AccessiblePlex.sln.");
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "STA WPF test timed out.");
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static ResourceDictionary LoadDarkTheme()
    {
        var path = Path.Combine(RepoRoot, "src", "AccessiblePlex", "Themes", "DarkTheme.xaml");
        using var fs = File.OpenRead(path);
        return (ResourceDictionary)XamlReader.Load(fs);
    }

    private static Window CreateSettingsLikeWindow(out TabControl tabs, out TabItem audioTab, out ComboBox deviceCombo)
    {
        var dict = LoadDarkTheme();
        var win = new Window
        {
            Width = 700,
            Height = 640,
            Left = -3200,
            Top = -3200,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
            ShowActivated = false
        };
        win.Resources.MergedDictionaries.Add(dict);

        const string xaml = """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                  xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <Grid.RowDefinitions>
                    <RowDefinition Height="*" />
                    <RowDefinition Height="Auto" />
                </Grid.RowDefinitions>
                <TabControl x:Name="Tabs" Grid.Row="0">
                    <TabItem x:Name="AudioTab" Header="_Audio &amp; Atmos">
                        <ScrollViewer VerticalScrollBarVisibility="Auto" Focusable="False">
                            <StackPanel>
                                <ComboBox x:Name="DeviceCombo" AutomationProperties.Name="Movie and Dolby Atmos output device">
                                    <ComboBoxItem Content="System Default" IsSelected="True" />
                                    <ComboBoxItem Content="HDMI AVR" />
                                </ComboBox>
                                <CheckBox x:Name="PassthroughChk" Content="Enable raw passthrough" />
                                <RadioButton x:Name="ModeLeave" GroupName="SoundMode" Content="Leave sound as is" />
                                <RadioButton x:Name="ModeRelease" GroupName="SoundMode" Content="Release exclusive sound when paused" IsChecked="True" />
                                <Slider x:Name="EarconSlider" Minimum="0.05" Maximum="1.0" Value="0.5" AutomationProperties.Name="Earcon volume" />
                                <Button x:Name="TestBtn" Content="_Test Earcon &amp; Speech" />
                            </StackPanel>
                        </ScrollViewer>
                    </TabItem>
                    <TabItem x:Name="AdTab" Header="Audio _Description &amp; AI">
                        <ScrollViewer VerticalScrollBarVisibility="Auto" Focusable="False">
                            <StackPanel>
                                <CheckBox Content="Prefer embedded Audio Description" />
                            </StackPanel>
                        </ScrollViewer>
                    </TabItem>
                </TabControl>
                <StackPanel Grid.Row="1" Orientation="Horizontal">
                    <Button x:Name="CancelBtn" Content="_Cancel" />
                    <Button x:Name="SaveBtn" Content="_Save Settings" />
                </StackPanel>
            </Grid>
            """;

        var root = (Grid)XamlReader.Parse(xaml);
        win.Content = root;
        tabs = (TabControl)root.FindName("Tabs")!;
        audioTab = (TabItem)root.FindName("AudioTab")!;
        deviceCombo = (ComboBox)root.FindName("DeviceCombo")!;
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static List<AutomationControlType> CollectControlTypes(AutomationPeer peer)
    {
        var result = new List<AutomationControlType> { peer.GetAutomationControlType() };
        var children = peer.GetChildren();
        if (children is null) return result;
        foreach (var child in children)
        {
            result.AddRange(CollectControlTypes(child));
        }
        return result;
    }

    [Fact]
    public void TabControl_TemplateExposesRequiredParts_AndUiaExposesTabChildren()
    {
        RunOnSta(() =>
        {
            var win = CreateSettingsLikeWindow(out var tabs, out _, out _);
            try
            {
                Assert.NotNull(tabs.Template.FindName("PART_SelectedContentHost", tabs));
                Assert.NotNull(tabs.Template.FindName("HeaderPanel", tabs));
                Assert.NotNull(tabs.Template.FindName("ContentPanel", tabs));

                var peer = UIElementAutomationPeer.CreatePeerForElement(tabs);
                Assert.NotNull(peer);
                var types = CollectControlTypes(peer);

                Assert.Contains(AutomationControlType.TabItem, types);
                Assert.Contains(AutomationControlType.ComboBox, types);
                Assert.Contains(AutomationControlType.CheckBox, types);
                Assert.Contains(AutomationControlType.RadioButton, types);
                Assert.Contains(AutomationControlType.Slider, types);
                Assert.Contains(AutomationControlType.Button, types);
            }
            finally
            {
                win.Close();
            }
        });
    }

    [Fact]
    public void AudioAtmosTab_KeyboardTraversal_StepsThroughAllOptionsWithoutStalling()
    {
        RunOnSta(() =>
        {
            var win = CreateSettingsLikeWindow(out _, out var audioTab, out _);
            try
            {
                // Use FocusManager logical focus + MoveFocus so this works even when the test runner window isn't foreground.
                FocusManager.SetFocusedElement(win, audioTab);
                var current = audioTab as UIElement;
                Assert.NotNull(current);

                var visited = new List<string>();
                for (var i = 0; i < 9; i++)
                {
                    var moved = current!.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                    Assert.True(moved, $"MoveFocus stalled at step {i} from {current.GetType().Name}.");
                    current = FocusManager.GetFocusedElement(win) as UIElement;
                    Assert.NotNull(current);
                    visited.Add((current as FrameworkElement)?.Name ?? current!.GetType().Name);
                }

                Assert.Equal(
                    ["DeviceCombo", "PassthroughChk", "ModeLeave", "ModeRelease", "EarconSlider", "TestBtn", "CancelBtn", "SaveBtn", "AudioTab"],
                    visited);
            }
            finally
            {
                win.Close();
            }
        });
    }

    [Fact]
    public void ComboBox_TemplateExposesRequiredPopupAndItemsPresenter()
    {
        RunOnSta(() =>
        {
            var win = CreateSettingsLikeWindow(out _, out _, out var deviceCombo);
            try
            {
                var popup = deviceCombo.Template.FindName("PART_Popup", deviceCombo) as Popup;
                var scrollViewer = deviceCombo.Template.FindName("DropDownScrollViewer", deviceCombo) as ScrollViewer;
                var itemsPresenter = deviceCombo.Template.FindName("ItemsPresenter", deviceCombo) as ItemsPresenter;

                Assert.NotNull(popup);
                Assert.NotNull(scrollViewer);
                Assert.False(scrollViewer!.Focusable);
                Assert.NotNull(itemsPresenter);
            }
            finally
            {
                win.Close();
            }
        });
    }

    [Fact]
    public void SettingsViewAndDarkTheme_HaveAccessibleLabelsAccessKeysAndNonFocusableScrollViewers()
    {
        var settingsPath = Path.Combine(RepoRoot, "src", "AccessiblePlex", "Views", "SettingsView.xaml");
        var themePath = Path.Combine(RepoRoot, "src", "AccessiblePlex", "Themes", "DarkTheme.xaml");

        var settingsDoc = XDocument.Load(settingsPath);
        XNamespace wpfn = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        var sliders = settingsDoc.Descendants(wpfn + "Slider").ToList();
        Assert.Equal(7, sliders.Count);
        foreach (var slider in sliders)
        {
            var nameAttr = slider.Attribute("AutomationProperties.Name")?.Value;
            Assert.False(string.IsNullOrWhiteSpace(nameAttr), "Every Slider in SettingsView.xaml must have AutomationProperties.Name.");
        }

        var tabScrollViewers = settingsDoc.Descendants(wpfn + "TabItem")
            .SelectMany(ti => ti.Descendants(wpfn + "ScrollViewer"))
            .ToList();
        Assert.Equal(5, tabScrollViewers.Count);
        foreach (var sv in tabScrollViewers)
        {
            Assert.Equal("False", sv.Attribute("Focusable")?.Value);
        }

        var themeText = File.ReadAllText(themePath);
        var accessKeyMatches = System.Text.RegularExpressions.Regex.Matches(themeText, "RecognizesAccessKey=\"True\"");
        Assert.True(accessKeyMatches.Count >= 3, $"Expected >= 3 RecognizesAccessKey=\"True\" entries in DarkTheme.xaml, found {accessKeyMatches.Count}.");
    }

    [Fact]
    public void MainWindow_EmbedsSettingsInline_InsteadOfOpeningSeparateWindow()
    {
        var mainXamlPath = Path.Combine(RepoRoot, "src", "AccessiblePlex", "Views", "MainWindow.xaml");
        var mainCsPath = Path.Combine(RepoRoot, "src", "AccessiblePlex", "Views", "MainWindow.xaml.cs");

        var mainXaml = File.ReadAllText(mainXamlPath);
        var mainCs = File.ReadAllText(mainCsPath);

        Assert.Contains("x:Name=\"InlineSettingsView\"", mainXaml);
        Assert.Contains("IsShowingSettings", mainXaml);
        Assert.Contains("OpenInlineSettings()", mainCs);
        Assert.DoesNotContain("new SettingsWindow(", mainCs);
    }
}
