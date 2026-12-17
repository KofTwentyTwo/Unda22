/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

public sealed partial class MainWindow
{
   private bool _compact;



   /// <summary>Reflow when either the available space or the measured text size changes.</summary>
   private void ObserveLayout()
   {
      PlayerRoot.SizeChanged += OnPlayerSizeChanged;
      Deck.SizeChanged += FitVolume;
      Transport.SizeChanged += FitVolume;
      Readout.SizeChanged += FitVolume;
   }



   /// <summary>Use the actual client area in effective pixels, including during a monitor change.</summary>
   private void OnPlayerSizeChanged(object sender, SizeChangedEventArgs args)
   {
      bool compact = args.NewSize.Width < 440 || args.NewSize.Height < 398;
      if(_compact == compact)
      {
         return;
      }
      _compact = compact;
      Surface.Margin = compact ? new Thickness(16, 2, 16, 12) : new Thickness(36, 8, 36, 28);
      Heading.FontSize = compact ? 34 : 51;
      Feedback.Margin = compact ? new Thickness(0, 8, 0, 3) : new Thickness(0, 21, 0, 8);
      Divider.Margin = compact ? new Thickness(0, 4, 0, 10) : new Thickness(0, 8, 0, 22);
      FormatLine.Margin = compact ? new Thickness(0, 1, 0, -7) : new Thickness(0, 13, 0, -7);
      Deck.ColumnSpacing = Gain.ColumnSpacing = compact ? 4 : 10;
      Transport.MinWidth = compact ? 105 : 128;
      Transport.MinHeight = compact ? 44 : 52;
   }



   /// <summary>Keep a usable slider when enlarged labels compete for the same row.</summary>
   private void FitVolume(object sender, SizeChangedEventArgs args)
   {
      const int MuteWidth = 40;
      const int MinimumSliderWidth = 76;
      double required = Transport.ActualWidth + MuteWidth + Readout.ActualWidth + 3 * Deck.ColumnSpacing + MinimumSliderWidth;
      bool stacked = Deck.ActualWidth < required;
      if(stacked == (Grid.GetRow(Gain) == 1))
      {
         return;
      }
      Grid.SetRow(Gain, stacked ? 1 : 0);
      Grid.SetColumn(Gain, stacked ? 0 : 1);
      Grid.SetColumnSpan(Gain, stacked ? 2 : 1);
      Gain.Margin = stacked ? new Thickness(0, 6, 0, 0) : new Thickness(0);
   }
}
