/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;


namespace Unda22;

/// <summary>Share an in-window, shader-backed identity across startup and About.</summary>
public sealed partial class BlueHourOverlay : UserControl, IDisposable
{
   /// <summary>Cancel outstanding overlay work on dismissal.</summary>
   private readonly CancellationTokenSource _lifetime = new();



   /// <summary>Read playback without owning the audio session.</summary>
   private readonly Func<PlaybackInfo> _snapshot;



   /// <summary>Avoid drawing over a hidden surface.</summary>
   private readonly Func<bool> _visible;



   /// <summary>Report overlay failures through the application log.</summary>
   private readonly IActivityLog _log;



   /// <summary>Time allowed before automatic dismissal.</summary>
   private readonly int _duration;



   /// <summary>Own the scene only while the overlay is loaded.</summary>
   private OverlayScene? _animation;



   /// <summary>Prevent a second dismissal during teardown.</summary>
   private bool _closed;



   /// <summary>Use one host for the startup and About views, with the player owning browser and dialog lifetime.</summary>
   internal BlueHourOverlay(PlayerBuild build, int duration, Func<PlaybackInfo> snapshot, Func<bool> visible,
      IActivityLog log, Func<Uri, Task> openLink)
   {
      InitializeComponent();
      _snapshot = snapshot;
      _visible = visible;
      _log = log;
      _duration = duration;
      AppInfo app = build.Product;
      Build.Text = build.Label;
      AutomationProperties.SetAutomationId(this, duration == 0 ? "AboutOverlay" : "StartupSplash");
      AutomationProperties.SetName(this, duration == 0 ? "About " + app.DisplayName : "Starting " + app.DisplayName);
      if(duration == 0)
      {
         ShowCredits(app, openLink);
      }
      DismissButton.Click += (_, _) => Dispose();
      var escape = new KeyboardAccelerator { Key = VirtualKey.Escape };
      escape.Invoked += (_, args) =>
      {
         args.Handled = true;
         Dispose();
      };
      KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
      KeyboardAccelerators.Add(escape);
      Wordmark.SizeChanged += FitHeaderAndFooter;
      ConsoleArea.SizeChanged += ShadeText;
      Footer.SizeChanged += ShadeText;
      SizeChanged += Resize;
      Loaded += Start;
      Unloaded += OnUnloaded;
   }



   /// <summary>Let the host restore focus when the overlay closes.</summary>
   internal event EventHandler? Dismissed;



   /// <summary>Let Windows wrap the byline as text while each name remains an independent keyboard target.</summary>
   private void ShowCreator(AppInfo app, Func<Uri, Task> openLink)
   {
      Uri site = app.Website!;
      Creator.Inlines.Add(new Run { Text = "Created by " });
      AddName(app.Author, "AboutAuthor", new Uri(site, "about"));
      Creator.Inlines.Add(new Run { Text = "  ·  " });
      AddName("KofTwentyTwo", "AboutBrand", site);
      Creator.Visibility = Visibility.Visible;

      // Keep navigation in the player so Windows launch failures offer the address for copying.
      //////////////////////////////////////////////////////////////////////
      // Make a credit independently focusable and link it to its source. //
      //////////////////////////////////////////////////////////////////////
      void AddName(string name, string id, Uri address)
      {
         var link = new Hyperlink { Foreground = (Brush)Sky.Resources["Gold"], IsTabStop = true };
         link.Inlines.Add(new Run { Text = name });
         AutomationProperties.SetAutomationId(link, id);
         AutomationProperties.SetName(link, name);
         AutomationProperties.SetHelpText(link, address.AbsoluteUri);
         link.Click += async (_, _) => await openLink(address);
         Creator.Inlines.Add(link);
      }
   }



   /// <summary>Keep the project and license actions separate from the creator’s personal links.</summary>
   private void ShowCredits(AppInfo app, Func<Uri, Task> openLink)
   {
      Stage.Text = app.Id is "unda22-nightly" ? "ABOUT UNDA22  ·  NIGHTLY" : app.Id is "unda22-dev" ? "ABOUT UNDA22  ·  DEV" : "ABOUT UNDA22  ·  STABLE";
      Modules.Text = app.Tagline;
      ShowCreator(app, openLink);
      Progress.Visibility = Visibility.Collapsed;
      DismissLabel.Text = "Close";
      AutomationProperties.SetName(DismissButton, "Close About. Escape");
      AutomationProperties.SetAutomationId(DismissButton, "CloseAbout");
      AutomationProperties.SetAutomationId(Details, "AboutCredits");
      Details.VerticalScrollMode = ScrollMode.Disabled;
      Details.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
      Rows.Children.Add(Caption(app.Description));
      var links = new Grid { ColumnSpacing = 16 };
      links.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      links.ColumnDefinitions.Add(new ColumnDefinition());
      var gold = (Brush)Sky.Resources["Gold"];
      var project = new HyperlinkButton { Content = "Project  ↗", Padding = default, Foreground = gold };
      AutomationProperties.SetName(project, "Project");
      AutomationProperties.SetHelpText(project, app.RepositoryUrl!.AbsoluteUri);
      project.Click += async (_, _) => await openLink(app.RepositoryUrl);
      links.Children.Add(project);
      var licenses = new Button
      {
         Content = new TextBlock { Text = "Credits and licenses", TextWrapping = TextWrapping.Wrap },
         Style = DismissButton.Style,
         Foreground = gold,
         Padding = default,
         Flyout = LicenseFlyout(app),
      };
      AutomationProperties.SetAutomationId(licenses, "Credits");
      Grid.SetColumn(licenses, 1);
      links.Children.Add(licenses);
      Rows.Children.Add(links);
   }



   /// <summary>Keep the license list in a single keyboard viewport, including in compact About windows.</summary>
   private Flyout LicenseFlyout(AppInfo app)
   {
      var credits = new StackPanel { Spacing = 8 };
      credits.Children.Add(Caption(app.Copyright + "\n" + app.License));
      TextBlock heading = Caption("Open source components");
      heading.Margin = new Thickness(0, 6, 0, 0);
      heading.Foreground = (Brush)Sky.Resources["Gold"];
      heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
      credits.Children.Add(heading);
      foreach(Attribution credit in app.Attributions)
      {
         credits.Children.Add(Caption(credit.Name + "  ·\u00A0" + credit.License));
      }
      // The presenter has its own scroll viewer. Constrain the inner sheet before it measures the text.
      var scroll = new ScrollViewer
      {
         Content = credits,
         IsTabStop = true,
         UseSystemFocusVisuals = true,
         HorizontalScrollMode = ScrollMode.Disabled,
         HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
         CornerRadius = new CornerRadius(6),
         Padding = new Thickness(10, 6, 16, 6),
         Width = 256,
         MaxHeight = 244,
      };
      AutomationProperties.SetName(scroll, "Credits and licenses");
      AutomationProperties.SetHelpText(scroll, "Use the arrow keys or Page Up and Page Down to scroll. Press Escape to return to About.");
      var style = new Style(typeof(FlyoutPresenter));
      style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 292.0));
      style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 280.0));
      style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(10)));
      style.Setters.Add(new Setter(Control.BackgroundProperty, Sky.Background));
      style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12)));
      var flyout = new Flyout { Content = scroll, FlyoutPresenterStyle = style };
      // During a page animation the scroll viewer can consume Escape before light dismissal.
      scroll.PreviewKeyDown += (_, args) =>
      {
         if(args.Key == VirtualKey.Escape)
         {
            args.Handled = true;
            flyout.Hide();
         }
      };
      flyout.Opening += (_, _) =>
      {
         flyout.Placement = ActualWidth < 450 || ActualHeight < 560 ? FlyoutPlacementMode.Full : FlyoutPlacementMode.Top;
      };
      return flyout;
   }



   /// <summary>Share caption styling across the overlay.</summary>
   private TextBlock Caption(string text) => new()
   {
      Text = text,
      Foreground = (Brush)Sky.Resources["Mist"],
      FontSize = 14,
      TextWrapping = TextWrapping.Wrap,
   };



   /// <summary>Adapt the overlay to the available size.</summary>
   private void Resize(object sender, SizeChangedEventArgs args)
   {
      double w = args.NewSize.Width;
      double h = args.NewSize.Height;
      bool compact = h < 405 || w < 450;
      int inset = compact ? 16 : w < 650 || h < 560 ? 24 : 40;
      Wordmark.FontSize = compact ? 22 : h < 560 ? 28 : 38;
      Mark.Width = Mark.Height = Wordmark.FontSize * 1.2;
      ConsoleArea.Margin = new Thickness(inset, 0, inset, 0);
      Footer.Margin = new Thickness(inset, 0, inset, compact ? 6 : inset * 0.55);
      FitHeaderAndFooter(sender, args);
      Stage.CharacterSpacing = compact ? 65 : 175;
      Scene.Height = h * (compact ? 0.78 : h < 560 ? 0.81 : 0.89);
      Details.Height = _duration == 0 ? double.NaN : compact ? 44 : h < 570 ? 88 : 110;
      Details.MaxHeight = _duration == 0 ? double.PositiveInfinity : 132;
      Modules.FontSize = compact ? 13 : 16;
      Creator.FontSize = compact ? 12 : 14;
      Rows.Spacing = _duration == 0 ? compact ? 1 : 6 : 3;
      ShadeText(sender, args);
      Details.Margin = new Thickness(0, compact ? 4 : 10, 0, 4);
   }



   /// <summary>Make room for the published date at large text sizes without shrinking the action target.</summary>
   private void FitHeaderAndFooter(object sender, SizeChangedEventArgs args)
   {
      bool compact = ActualWidth < 450 || ActualHeight < 405;
      bool iconOnly = ActualWidth < 450 && Wordmark.ActualHeight > 40;

      // A long release label can occupy four lines. Keep the last device inside the outer viewport.
      bool tight = iconOnly && _duration > 0;
      double inset = ConsoleArea.Margin.Left;
      Brand.Margin = new Thickness(inset, tight ? 2 : compact ? 10 : inset * 0.75, 0, 0);
      int gap = tight ? 2 : 6;
      Progress.Margin = new Thickness(0, gap, 0, gap);
      DismissButton.Padding = compact ? new Thickness(5) : new Thickness(12, 5, 12, 5);
      DismissLabel.Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
      Arrow.Visibility = !compact || iconOnly ? Visibility.Visible : Visibility.Collapsed;
      Arrow.Glyph = iconOnly && _duration == 0 ? "\uE711" : "\uE72A";
      ToolTipService.SetToolTip(DismissButton, iconOnly ? AutomationProperties.GetName(DismissButton) : null);
   }



   /// <summary>Keep enlarged text legible even when it rises above the lake into the bright corona.</summary>
   private void ShadeText(object sender, SizeChangedEventArgs args)
   {
      double start = 1 - (ConsoleArea.ActualHeight + Footer.ActualHeight + Footer.Margin.Bottom) / Math.Max(1, ActualHeight);
      ReadingShade.Offset = Math.Clamp(start, 0.08, 0.72);
      ClearSky.Offset = Math.Max(0, ReadingShade.Offset - 0.24);
   }



   /// <summary>Start rendering only after the overlay is loaded.</summary>
   private void Start(object sender, RoutedEventArgs args)
   {
      Loaded -= Start;
      if(_closed)
      {
         return;
      }
      try
      {
         _animation = new OverlayScene(Scene, _snapshot, _visible, () => GraphicsReady(true), () => GraphicsReady(false), _log);
      }
      catch(Exception error) when(error is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException or DllNotFoundException)
      {
         GraphicsReady(false);
      }
      if(_duration > 0)
      {
         _ = DiscoverAsync(_lifetime.Token);
      }
   }



   /// <summary>Keep the overlay usable when graphics initialization fails.</summary>
   private void GraphicsReady(bool success)
   {
      if(_closed)
      {
         return;
      }
      if(success)
      {
         _log.Info("Visuals · Blue Hour eclipse presented in " + (_duration == 0 ? "About." : "the splash."));
      }
      else
      {
         _animation?.Dispose();
         _animation = null;
         Scene.Visibility = Visibility.Collapsed;
         _log.Warning("Visuals · Eclipse unavailable. Using the in-window fallback.");
      }
      if(_duration > 0)
      {
         Modules.Text = EngineName() + (success ? "  ·  Blue Hour visuals" : "  ·  Visuals unavailable");
         Progress.Value += 1;
      }
   }



   /// <summary>Release the presentation when its XAML owner goes away.</summary>
   private void OnUnloaded(object sender, RoutedEventArgs args) => Dispose();



   /// <summary>Stop rendering before releasing the overlay resources.</summary>
   public void Dispose()
   {
      if(_closed)
      {
         return;
      }
      _closed = true;
      _lifetime.Cancel();
      _lifetime.Dispose();
      _animation?.Dispose();
      _animation = null;
      Wordmark.SizeChanged -= FitHeaderAndFooter;
      ConsoleArea.SizeChanged -= ShadeText;
      Footer.SizeChanged -= ShadeText;
      SizeChanged -= Resize;
      Loaded -= Start;
      Unloaded -= OnUnloaded;
      Dismissed?.Invoke(this, EventArgs.Empty);
      Dismissed = null;
   }
}
