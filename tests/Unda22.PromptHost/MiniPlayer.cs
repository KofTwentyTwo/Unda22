/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;


namespace Unda22;

/// <summary>Use the production placement and bindings on an offscreen window with a simulated output.</summary>
public sealed partial class MiniPlayer
{
   /// <summary>Inspect the tray controls while both windows follow the same simulated endpoint.</summary>
   internal (Button Stay, Button Move) Directions => (Stay, MoveButton);



   /// <summary>Verify control layout and both directions of the shared volume binding.</summary>
   internal async Task CheckDeckAsync(Func<RenderTargetBitmap, string, Task> capture, Action<MiniPlayer> checkDirections)
   {
      foreach(ElementTheme theme in new[] { ElementTheme.Dark, ElementTheme.Light })
      {
         Root.RequestedTheme = theme;
         Place(new RectInt32(-12000, -12000, 2400, 2400), new PointInt32(-9600, -9600));
         AppWindow.Show(activateWindow: false);
         var bitmap = new RenderTargetBitmap();
         await WaitForFitAsync();
         // Allow the theme brush transition to finish before saving the reference image.
         await Task.Delay(200);
         await bitmap.RenderAsync(Root);
         await capture(bitmap, $"mini-{theme}");
         if(Deck.ActualHeight < 160 || Deck.ActualHeight > Root.ActualHeight + 1 || Deck.ActualWidth > Root.ActualWidth + 1
            || !ReferenceEquals(Transport.Command, Model.ToggleCommand) || !ReferenceEquals(Stay.Command, Model.StayCommand)
            || !ReferenceEquals(MoveButton.Command, Model.MoveCommand) || !string.Equals(AutomationProperties.GetName(MoveButton), Model.MoveLabel, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Invalid mini player {theme} deck {Deck.ActualSize} in {Root.ActualSize}.");
         }
         double saved = Model.Volume;
         Volume.Value = 43;
         if(Model.Volume != 43)
         {
            throw new InvalidOperationException("Tray volume did not reach the player.");
         }
         Model.Volume = saved;
         if(Volume.Value != saved)
         {
            throw new InvalidOperationException("Tray volume missed a player change.");
         }
         await CheckTextSizesAsync(bitmap, theme, capture, checkDirections);
         Model.Volume = saved;
         AppWindow.Hide();
      }
      CheckDismissal(WindowActivationState.PointerActivated);
      CheckDismissal(WindowActivationState.CodeActivated);
   }



   /// <summary>Replay a denied raise and then a real focus transfer without taking over the desktop.</summary>
   private void CheckDismissal(WindowActivationState activation)
   {
      AppWindow.Show(activateWindow: false);
      UpdateActivation(WindowActivationState.Deactivated);
      if(!AppWindow.IsVisible)
      {
         throw new InvalidOperationException("A deactivation without foreground focus dismissed the mini player.");
      }
      UpdateActivation(activation);
      UpdateActivation(WindowActivationState.Deactivated);
      if(AppWindow.IsVisible)
      {
         throw new InvalidOperationException($"Mini player stayed open after losing {activation} focus.");
      }
   }



   /// <summary>Wait for the resized tool window to fit its final row, including when the listener reduces text size.</summary>
   private async Task WaitForFitAsync()
   {
      double bottom = 0;
      for(int i = 0; i < 30; ++i)
      {
         await Task.Delay(16);
         Root.UpdateLayout();
         bottom = Stay.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, Stay.ActualHeight)).Y + Deck.Padding.Bottom;
         if(Root.IsLoaded && Stay.ActualHeight > 0 && Math.Abs(bottom - Root.ActualHeight) <= 1)
         {
            return;
         }
      }
      throw new InvalidOperationException($"Expected the tray to end at {bottom}. Window height {Root.ActualHeight}, deck {Deck.ActualHeight}.");
   }



   /// <summary>Exercise the mini player at larger text sizes without changing the desktop.</summary>
   private async Task CheckTextSizesAsync(RenderTargetBitmap bitmap, ElementTheme theme, Func<RenderTargetBitmap, string, Task> capture, Action<MiniPlayer> checkDirections)
   {
      (TextBlock Label, double Size)[] labels = [.. MainWindow.Descendants(Deck).OfType<TextBlock>()
         .Where(text => VisualTreeHelper.GetParent(text) is not FontIcon).Select(text => (text, text.FontSize))];
      foreach(int percent in new[] { 100, 150, 200 })
      {
         foreach((TextBlock text, double size) in labels)
         {
            text.FontSize = size * percent / 100;
         }
         await WaitForFitAsync();
         await bitmap.RenderAsync(Root);
         if(percent > 100)
         {
            await capture(bitmap, $"mini-{theme}-{percent}");
         }
         var clock = new TextBlockAutomationPeer(Elapsed);
         if(Elapsed.IsTextTrimmed || Elapsed.Text is not "25:01:01" || clock.GetLiveSetting() != AutomationLiveSetting.Off ||
            !string.Equals(clock.GetName(), "Elapsed listening time 25:01:01", StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Invalid tray clock '{clock.GetName()}' at {percent}% text.");
         }
         await MainWindow.CheckSliderAsync(bitmap, Root, Volume, VolumeReadout, Deck, Transport, Readout, Stay, MoveButton, Elapsed);
         checkDirections(this);
      }
      foreach((TextBlock text, double size) in labels)
      {
         text.FontSize = size;
      }
      await WaitForFitAsync();
   }
}
