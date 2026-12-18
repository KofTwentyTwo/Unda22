/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;


namespace Unda22;

/// <summary>Use the production placement and bindings on an offscreen window with a simulated output.</summary>
public sealed partial class MiniPlayer
{
   /// <summary>Inspect the tray controls while both windows follow the same simulated endpoint.</summary>
   internal (Button Stay, Button Move) Directions => (Stay, MoveButton);



   /// <summary>Verify control layout and both directions of the shared volume binding.</summary>
   internal async Task CheckDeckAsync(Func<RenderTargetBitmap, string, Task> capture)
   {
      foreach(ElementTheme theme in new[] { ElementTheme.Dark, ElementTheme.Light })
      {
         Root.RequestedTheme = theme;
         Place(new RectInt32(-12000, -12000, 1200, 900), new PointInt32(-10800, -11100));
         AppWindow.Show(activateWindow: false);
         var bitmap = new RenderTargetBitmap();
         for(int i = 0; i < 20 && (!Root.IsLoaded || Deck.ActualHeight > Root.ActualHeight + 1); ++i)
         {
            await Task.Delay(16);
         }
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
         AppWindow.Hide();
      }
   }
}
