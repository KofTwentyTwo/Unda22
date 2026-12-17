/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using System.Reflection;
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;


namespace Unda22;

/// <summary>Share an in-window, shader-backed identity across startup and About.</summary>
public sealed partial class BlueHourOverlay : UserControl, IDisposable
{
   private readonly CancellationTokenSource _lifetime = new();
   private readonly Func<PlaybackInfo> _snapshot;
   private readonly Func<bool> _visible;
   private readonly IActivityLog _log;
   private readonly int _duration;
   private OverlayScene? _animation;
   private bool _closed;



   internal BlueHourOverlay(AppInfo app, int duration, Func<PlaybackInfo> snapshot, Func<bool> visible, IActivityLog log)
   {
      InitializeComponent();
      _snapshot = snapshot;
      _visible = visible;
      _log = log;
      _duration = duration;
      Build.Text = BuildDetails();
      AutomationProperties.SetAutomationId(this, duration == 0 ? "AboutOverlay" : "StartupSplash");
      AutomationProperties.SetName(this, duration == 0 ? "About " + app.DisplayName : "Starting " + app.DisplayName);
      if(duration == 0)
      {
         ShowCredits(app);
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
      SizeChanged += Resize;
      Loaded += Start;
      Unloaded += OnUnloaded;
   }



   internal event EventHandler? Dismissed;



   private static string BuildDetails()
   {
      Assembly assembly = typeof(BlueHourOverlay).Assembly;
      string identity = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
      string[] parts = identity.Split('+', 2);
      string revision = parts.Length == 2 ? parts[1][..Math.Min(9, parts[1].Length)] : "local";
      string? date = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(field => field.Key is "UndaPublishDate")?.Value;
      string publication = date is null ? "Unpublished" : "Published " + date;
      return $"Version {parts[0]}  ·  Build {revision}\n{publication}";
   }



   private void ShowCredits(AppInfo app)
   {
      Stage.Text = "ABOUT UNDA22";
      Modules.Text = app.Tagline;
      Creator.Text = $"Created by {app.Author}  ·  KofTwentyTwo";
      Creator.Visibility = Visibility.Visible;
      Progress.Visibility = Visibility.Collapsed;
      DismissLabel.Text = "Close";
      AutomationProperties.SetName(DismissButton, "Close About. Escape");
      AutomationProperties.SetAutomationId(DismissButton, "CloseAbout");
      AutomationProperties.SetAutomationId(Details, "AboutCredits");
      Rows.Spacing = 8;
      Rows.Children.Add(Caption(app.Description));
      var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
      var gold = (Brush)Sky.Resources["Gold"];
      links.Children.Add(new HyperlinkButton { Content = "Project  ↗", NavigateUri = app.RepositoryUrl, Padding = default, Foreground = gold });
      var credits = new StackPanel { Spacing = 8, RequestedTheme = ElementTheme.Dark, MaxWidth = 260 };
      credits.Children.Add(Caption(app.Copyright + "  ·  " + app.License));
      credits.Children.Add(Caption("Open source components"));
      foreach(Attribution credit in app.Attributions)
      {
         credits.Children.Add(Caption(credit.Name + "  ·  " + credit.License));
      }
      var licenses = new Button
      {
         Content = "Credits and licenses",
         Style = DismissButton.Style,
         Foreground = gold,
         Padding = default,
         Flyout = new Flyout { Content = new ScrollViewer { Content = credits, MaxHeight = 225, RequestedTheme = ElementTheme.Dark } },
      };
      AutomationProperties.SetAutomationId(licenses, "Credits");
      links.Children.Add(licenses);
      Rows.Children.Add(links);
   }



   private TextBlock Caption(string text) => new()
   {
      Text = text,
      Foreground = (Brush)Sky.Resources["Mist"],
      FontSize = 14,
      TextWrapping = TextWrapping.Wrap,
   };



   private void Resize(object sender, SizeChangedEventArgs args)
   {
      double w = args.NewSize.Width;
      double h = args.NewSize.Height;
      bool compact = h < 405 || w < 450;
      int inset = compact ? 16 : w < 650 || h < 560 ? 24 : 40;
      Wordmark.FontSize = compact ? 22 : h < 560 ? 28 : 38;
      Mark.Width = Mark.Height = Wordmark.FontSize * 1.2;
      Brand.Margin = new Thickness(inset, compact ? 10 : inset * 0.75, 0, 0);
      ConsoleArea.Margin = new Thickness(inset, 0, inset, compact ? 6 : inset * 0.55);
      Scene.Height = h * (compact ? 0.78 : h < 560 ? 0.81 : 0.89);
      Details.Height = _duration == 0 ? double.NaN : compact ? 44 : h < 570 ? 88 : 110;
      Details.MaxHeight = _duration == 0 ? Math.Clamp(h * 0.29, 78, 140) : 132;
      Modules.FontSize = compact ? 13 : 16;
      Creator.FontSize = compact ? 12 : 14;
      Rows.Spacing = _duration == 0 ? compact ? 1 : 6 : 3;
      Details.Margin = new Thickness(0, compact ? 4 : 10, 0, 4);
   }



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



   private void OnUnloaded(object sender, RoutedEventArgs args) => Dispose();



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
      SizeChanged -= Resize;
      Loaded -= Start;
      Unloaded -= OnUnloaded;
      Dismissed?.Invoke(this, EventArgs.Empty);
      Dismissed = null;
   }
}
