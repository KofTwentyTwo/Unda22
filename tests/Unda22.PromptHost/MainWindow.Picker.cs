/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;


namespace Unda22;

public sealed partial class MainWindow
{
   /// <summary>Reopen the same native flyout after resizing. Never switch the user's display.</summary>
   private async Task CheckFlyoutAsync(string report)
   {
      ((OverlappedPresenter)AppWindow.Presenter).SetBorderAndTitleBar(false, false);
      int changes = 0;
      Flyout picker = VisualPicker.Create(() => (PlayerScene.Spectrum, DisplayArea.Primary), (_, _) => ++changes);
      VisualsButton.Flyout = picker;
      var results = new List<string>();
      foreach(string sample in new[] { "tall", "compact", "large", "restored" })
      {
         bool compact = sample is "compact" or "large";
         ResizeOverlay(compact ? 320 : 740, compact ? 340 : 850);
         await Task.Delay(150);
         await SetChooserOpenAsync(picker, true);
         var list = (StackPanel)picker.Content;
         ComboBox location = list.Children.OfType<ComboBox>().Single();
         if(sample is "large")
         {
            EnlargePicker(list, location);
            await Task.Delay(120);
         }
         FlyoutPresenter host = PickerHost(list);
         CheckChooserBounds(host, compact);
         if(location.SelectedIndex <= 0 || !ReferenceEquals(FocusManager.GetFocusedElement(PlayerRoot.XamlRoot), location))
         {
            throw new InvalidOperationException("Visuals must open on the active full-screen destination.");
         }
         await CheckChooserFocusAsync(host, location);
         await CaptureChooserAsync(sample);
         foreach(Button choice in list.Children.OfType<Button>())
         {
            if(!choice.IsTabStop || !choice.Focus(FocusState.Keyboard))
            {
               throw new InvalidOperationException("Visual choice missing from keyboard navigation.");
            }
            await CheckChooserFocusAsync(host, choice);
         }
         await CaptureChooserAsync(sample + "-end");
         await SetChooserOpenAsync(picker, false);
         if(changes != 0 || !ReferenceEquals(FocusManager.GetFocusedElement(PlayerRoot.XamlRoot), VisualsButton))
         {
            throw new InvalidOperationException("Dismissal must preserve the scene and return focus to Visuals.");
         }
         results.Add(sample);
      }
      File.WriteAllLines(report, results);
   }



   /// <summary>Wait for the actual popup transition even when Windows animations are disabled.</summary>
   private async Task SetChooserOpenAsync(Flyout picker, bool open)
   {
      var transition = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      void Completed(object? sender, object args) => transition.TrySetResult();
      try
      {
         if(open)
         {
            picker.Opened += Completed;
            VisualsButton.Focus(FocusState.Keyboard);
            picker.ShowAt(VisualsButton);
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



   private async Task CaptureChooserAsync(string name)
   {
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 })
      {
         using Windows.Graphics.Imaging.SoftwareBitmap image = await WindowFrame.ReadAsync(this);
         await SaveAsync(image, "visuals-" + name);
      }
   }



   private static FlyoutPresenter PickerHost(DependencyObject parent)
   {
      while(parent is not FlyoutPresenter)
      {
         parent = VisualTreeHelper.GetParent(parent) ?? throw new InvalidOperationException("Missing presenter.");
      }
      return (FlyoutPresenter)parent;
   }
}
