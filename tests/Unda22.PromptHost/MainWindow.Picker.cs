/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;


namespace Unda22;

/// <summary>Check scene choices under constrained layouts.</summary>
public sealed partial class MainWindow
{
   /// <summary>Reopen the same native flyout after resizing. Never switch the user's display.</summary>
   private async Task CheckFlyoutAsync(string report)
   {
      ((OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      CheckVisualRecovery();
      int changes = 0;
      Flyout picker = VisualPicker.Create(() => (PlayerScene.Spectrum, DisplayArea.Primary), (_, _) => ++changes);
      // Opened can fire while the popup is still transparent. Only freeze the transition for stills.
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 })
      {
         picker.AreOpenCloseAnimationsEnabled = false;
      }
      VisualsButton.Flyout = picker;
      var results = new List<string>();
      foreach(string sample in new[] { "tall", "compact", "large", "restored" })
      {
         bool compact = sample is "compact" or "large";
         ResizeOverlay(compact ? 320 : 740, compact ? 340 : 850);
         await Task.Delay(150);
         await SetFlyoutOpenAsync(VisualsButton, picker, true);
         var list = (StackPanel)picker.Content;
         ComboBox location = list.Children.OfType<ComboBox>().Single();
         if(sample is "large")
         {
            EnlargePicker(list, location);
            await Task.Delay(120);
         }
         FlyoutPresenter host = GetFlyoutPresenter(list);
         CheckChooserBounds(host, compact);
         if(location.SelectedIndex <= 0 || !ReferenceEquals(FocusManager.GetFocusedElement(PlayerRoot.XamlRoot), location))
         {
            throw new InvalidOperationException("Visuals must open on the active full-screen destination.");
         }
         await CheckChooserFocusAsync(host, location);
         await CaptureFlyoutAsync("visuals-" + sample);
         foreach(Button choice in list.Children.OfType<Button>())
         {
            if(!choice.IsTabStop || !choice.Focus(FocusState.Keyboard))
            {
               throw new InvalidOperationException("Visual choice missing from keyboard navigation.");
            }
            await CheckChooserFocusAsync(host, choice);
         }
         await CaptureFlyoutAsync("visuals-" + sample + "-end");
         await SetFlyoutOpenAsync(VisualsButton, picker, false);
         if(changes != 0 || !ReferenceEquals(FocusManager.GetFocusedElement(PlayerRoot.XamlRoot), VisualsButton))
         {
            throw new InvalidOperationException("Dismissal must preserve the scene and return focus to Visuals.");
         }
         results.Add(sample);
      }
      VisualsButton.Flyout = null;
      await CheckFullScreenControlsAsync(picker, results);
      if(changes != 0)
      {
         throw new InvalidOperationException("Resizing the full-screen controls changed the scene.");
      }
      File.WriteAllLines(report, results);
   }



   /// <summary>A failed scene has already stopped when the listener chooses Off.</summary>
   private void CheckVisualRecovery()
   {
      ExplainPlayer();
      AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(VisualsButton);
      string original = peer.GetHelpText();
      const string Warning = "Display unavailable. Select a display to retry.";
      ReportSceneFailure(Warning);
      string advice = peer.GetHelpText();
      string hover = VisualHint();
      if(SceneNotice.Visibility != Visibility.Visible || SceneNotice.Text is not Warning)
      {
         throw new InvalidOperationException("Missing visual recovery notice.");
      }
      ClearSceneFailure();
      if(advice is not Warning || hover is not Warning || SceneNotice.Visibility != Visibility.Collapsed || SceneNotice.Text.Length != 0 ||
         string.IsNullOrWhiteSpace(original) || !string.Equals(peer.GetHelpText(), original, StringComparison.Ordinal) ||
         !string.Equals(VisualHint(), original, StringComparison.Ordinal))
      {
         throw new InvalidOperationException($"Visuals help on failure '{advice}', hover '{hover}'. After Off '{peer.GetHelpText()}', hover '{VisualHint()}'.");
      }

      /////////////////////////////////////////////////////////////
      // Identify the active visual through its accessible hint. //
      /////////////////////////////////////////////////////////////
      string VisualHint() => ToolTipService.GetToolTip(VisualsButton) is
         ToolTip { Content: TextBlock { TextWrapping: TextWrapping.Wrap } text } ? text.Text : string.Empty;
   }



   /// <summary>Use the actual scene controls in one window as both text and available space change.</summary>
   private async Task CheckFullScreenControlsAsync(Flyout picker, List<string> results)
   {
      var controls = new FullScreenControls(picker);
      var scene = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black), RequestedTheme = ElementTheme.Dark };
      Grid.SetRowSpan(scene, 2);
      scene.Children.Add(controls);
      PlayerRoot.Children.Add(scene);
      double normal = controls.Exit.FontSize;
      foreach(string sample in new[] { "normal", "large", "wide", "restored" })
      {
         bool large = sample is "large" or "wide";
         controls.Visuals.FontSize = controls.Exit.FontSize = normal * (large ? 2 : 1);
         ResizeOverlay(sample is "wide" ? 740 : 320, 340);
         if(!controls.Exit.Focus(FocusState.Keyboard) || AutomationProperties.GetAcceleratorKey(controls.Exit) is not "Esc")
         {
            throw new InvalidOperationException("Exit full screen must be focusable and advertise Escape.");
         }
         await Task.Delay(150);
         await CaptureFlyoutAsync("visuals-controls-" + sample);
         CheckActionLayout(scene, controls, stacked: sample is "large");
         if(sample is "large")
         {
            await SetFlyoutOpenAsync(controls.Visuals, picker, true);
            CheckChooserBounds(GetFlyoutPresenter((StackPanel)picker.Content), compact: true);
            await SetFlyoutOpenAsync(controls.Visuals, picker, false);
            if(!ReferenceEquals(FocusManager.GetFocusedElement(scene.XamlRoot), controls.Visuals))
            {
               throw new InvalidOperationException("The full-screen picker did not return focus to Visuals.");
            }
         }
         if(sample is "wide")
         {
            CheckActionThreshold(scene, controls);
         }
         results.Add("controls-" + sample);
      }
   }



   /// <summary>Resize while hidden, reveal just below the measured row width, then widen past it.</summary>
   private void CheckActionThreshold(Grid scene, FullScreenControls controls)
   {
      int threshold = (int)Math.Ceiling(controls.ActualWidth + controls.Margin.Left + controls.Margin.Right);
      controls.Visibility = Visibility.Collapsed;
      ResizeOverlay(threshold - 2, 340);
      controls.Visibility = Visibility.Visible;
      PlayerRoot.UpdateLayout();
      CheckActionLayout(scene, controls, stacked: true);
      ResizeOverlay(threshold + 2, 340);
      CheckActionLayout(scene, controls, stacked: false);
   }



   /// <summary>Measure actions after the picker changes the available space.</summary>
   private static void CheckActionLayout(Grid scene, FullScreenControls controls, bool stacked)
   {
      Rect visuals = CheckActionBounds(scene, controls.Visuals);
      Rect exit = CheckActionBounds(scene, controls.Exit);
      bool aligned = stacked
         ? visuals.Bottom + 6 <= exit.Top && Math.Abs(visuals.Right - exit.Right) <= 1
         : visuals.Right + 6 <= exit.Left && Math.Abs(visuals.Top - exit.Top) <= 1;
      if(!aligned)
      {
         throw new InvalidOperationException($"Unexpected layout at {scene.ActualWidth}. Expected stacked {stacked}. Visuals {visuals}, Exit {exit}.");
      }
   }



   /// <summary>Check the boundaries of each realized action.</summary>
   private static Rect CheckActionBounds(Grid scene, Button action)
   {
      Rect bounds = action.TransformToVisual(scene).TransformBounds(new Rect(0, 0, action.ActualWidth, action.ActualHeight));
      if(!action.IsTabStop || bounds.Width <= 0 || bounds.Height <= 0 || bounds.Left < 4 || bounds.Top < 4 ||
         bounds.Right > scene.ActualWidth - 4 || bounds.Bottom > scene.ActualHeight - 4 ||
         Descendants(action).OfType<TextBlock>().Any(text => text.IsTextTrimmed))
      {
         throw new InvalidOperationException($"{AutomationProperties.GetAutomationId(action)} clipped at {bounds} in {scene.ActualWidth} × {scene.ActualHeight}.");
      }
      return bounds;
   }



   /// <summary>Wait for the actual popup transition even when Windows animations are disabled.</summary>
   private static async Task SetFlyoutOpenAsync(Button anchor, Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase picker, bool open)
   {
      var transition = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      ////////////////////////////////////////////////////
      // Signal completion after the flyout transition. //
      ////////////////////////////////////////////////////
      void Completed(object? sender, object args) => transition.TrySetResult();
      try
      {
         if(open)
         {
            picker.Opened += Completed;
            anchor.Focus(FocusState.Keyboard);
            picker.ShowAt(anchor);
         }
         else
         {
            picker.Closed += Completed;
            picker.Hide();
         }
         await transition.Task.WaitAsync(TimeSpan.FromSeconds(3));
      }
      finally
      {
         picker.Opened -= Completed;
         picker.Closed -= Completed;
      }
   }



   /// <summary>Exercise a long destination even on a single screen, without changing Windows text size.</summary>
   private static void EnlargePicker(StackPanel list, ComboBox location)
   {
      TextBlock name = Descendants(location).OfType<TextBlock>().Single(text => text.Text.StartsWith("Full screen", StringComparison.Ordinal));
      name.Text = "Full screen · Display 12 · Primary · 5120 × 2160";
      foreach(TextBlock text in Descendants(list).OfType<TextBlock>())
      {
         text.FontSize *= 2;
      }
      list.UpdateLayout();
   }



   /// <summary>Require room to dismiss, one scroll region and readable text, including after reopening.</summary>
   private static void CheckChooserBounds(FlyoutPresenter host, bool compact)
   {
      Windows.Foundation.Point origin = host.TransformToVisual(null).TransformPoint(default);
      Windows.Foundation.Size size = host.XamlRoot.Size;
      double margin = compact ? 8 : -1;
      if(origin.X < margin || origin.Y < margin || origin.X + host.ActualWidth > size.Width - margin ||
         origin.Y + host.ActualHeight > size.Height - margin)
      {
         throw new InvalidOperationException($"Chooser at {origin} measures {host.ActualWidth} × {host.ActualHeight} in {size}.");
      }
      ScrollViewer scroll = Descendants(host).OfType<ScrollViewer>().Single();
      Button[] buttons = [.. Descendants(host).OfType<Button>()];
      string[] labels = ["Blue Hour", "Hi-Fi Spectrum", "Stereo VU", "Off"];
      if(scroll.ScrollableWidth > 1 || Descendants(host).OfType<TextBlock>().Any(text => text.IsTextTrimmed) ||
         !buttons.Select(AutomationProperties.GetName).SequenceEqual(labels, StringComparer.Ordinal) ||
         AutomationProperties.GetItemStatus(buttons[1]) is not "Selected")
      {
         throw new InvalidOperationException("Missing, clipped or incorrectly marked visual choices.");
      }
   }



   /// <summary>Wait for keyboard scrolling, including clearance for the focus outline.</summary>
   private static async Task CheckChooserFocusAsync(FlyoutPresenter host, Control control)
   {
      for(int i = 0; i < 50; ++i)
      {
         await Task.Delay(16);
         Windows.Foundation.Point point = control.TransformToVisual(host).TransformPoint(default);
         if(control.ActualWidth > 0 && control.ActualHeight > 0 && ReferenceEquals(FocusManager.GetFocusedElement(host.XamlRoot), control) &&
            point.X >= 4 && point.Y >= 4 && point.X + control.ActualWidth <= host.ActualWidth - 4 &&
            point.Y + control.ActualHeight <= host.ActualHeight - 4)
         {
            return;
         }
      }
      throw new InvalidOperationException($"Keyboard focus missing or clipped on {AutomationProperties.GetName(control)}.");
   }



   /// <summary>Capture the realized popup while it remains open.</summary>
   private async Task CaptureFlyoutAsync(string name)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 })
      {
         using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
         await WaitForPresentationAsync(timeout.Token);
         using Windows.Graphics.Imaging.SoftwareBitmap image = await WindowFrame.ReadAsync(this);
         await SaveAsync(image, name);
      }
   }



   /// <summary>Find the presenter created outside the player visual tree.</summary>
   private static FlyoutPresenter GetFlyoutPresenter(DependencyObject parent)
   {
      while(parent is not FlyoutPresenter)
      {
         parent = VisualTreeHelper.GetParent(parent) ?? throw new InvalidOperationException("Missing presenter.");
      }
      return (FlyoutPresenter)parent;
   }
}
